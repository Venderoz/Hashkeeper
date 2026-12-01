using System.Diagnostics;
using System.Security.Cryptography;
using Hashkeeper.Crypto;
using Hashkeeper.Tray.Models;
using Hashkeeper.Tray.Services.Storage;
using Hashkeeper.Tray.Services.Vault;

namespace Hashkeeper.Tray.Services.Search;

/// <summary>
/// Builds and maintains an in-memory search index for the currently unlocked vault.
/// The index contains only entry ID, name and website URL.
/// </summary>
public sealed class SearchIndexService : ISearchIndexService, IDisposable
{
    private readonly ILocalVaultStore _store;
    private readonly IVaultSession _session;
    private readonly object _gate = new();

    private SearchBarEntry[] _entries = Array.Empty<SearchBarEntry>();
    private CancellationTokenSource? _buildCancellation;
    private TaskCompletionSource<bool>? _readySignal;
    private Exception? _buildError;
    private long _generation;
    private bool _isReady;
    private bool _disposed;

    public SearchIndexService(ILocalVaultStore store, IVaultSession session)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _session = session ?? throw new ArgumentNullException(nameof(session));

        // The service is created eagerly by TrayIconViewModel so it observes the
        // unlock event before the user first opens the search window.
        _session.LockStateChanged += OnLockStateChanged;

        if (_session.IsUnlocked)
        {
            EnsureBuildStarted();
        }
    }

    public bool HasEntries
    {
        get
        {
            lock (_gate)
            {
                return _entries.Length > 0;
            }
        }
    }

    /// <inheritdoc />
    public void EnsureBuildStarted()
    {
        CancellationTokenSource cancellation;
        TaskCompletionSource<bool> readySignal;
        long generation;

        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            if (!_session.IsUnlocked || _isReady ||
                _buildCancellation is not null || _readySignal is not null)
            {
                return;
            }

            _entries = Array.Empty<SearchBarEntry>();
            _buildError = null;
            _isReady = false;

            generation = ++_generation;
            cancellation = new CancellationTokenSource();
            readySignal = new TaskCompletionSource<bool>(
                TaskCreationOptions.RunContinuationsAsynchronously);

            _buildCancellation = cancellation;
            _readySignal = readySignal;
        }

        // Never block the thread that handled LockStateChanged (unlock may happen
        // on a worker thread, but the service must not depend on that detail).
        _ = BuildIndexAsync(generation, cancellation, readySignal);
    }

    /// <inheritdoc />
    public async Task EnsureReadyAsync(CancellationToken cancellationToken = default)
    {
        while (true)
        {
            EnsureBuildStarted();

            Task readyTask;
            long generation;
            lock (_gate)
            {
                ObjectDisposedException.ThrowIf(_disposed, this);

                if (!_session.IsUnlocked)
                {
                    throw new InvalidOperationException("The vault is locked.");
                }

                if (_isReady)
                {
                    return;
                }

                readyTask = _readySignal?.Task
                    ?? throw new InvalidOperationException(
                        "The search index has not been started for the unlocked vault.");
                generation = _generation;
            }

            await readyTask.WaitAsync(cancellationToken).ConfigureAwait(false);

            lock (_gate)
            {
                ObjectDisposedException.ThrowIf(_disposed, this);

                if (!_session.IsUnlocked)
                {
                    throw new InvalidOperationException("The vault was locked while the search index was being built.");
                }

                // If the vault was locked and unlocked again while we waited,
                // wait for the newer generation rather than using the old signal.
                if (generation != _generation)
                {
                    continue;
                }

                if (_buildError is not null)
                {
                    throw new InvalidOperationException(
                        "The search index could not be built. Check the encrypted entries and their payload format.",
                        _buildError);
                }

                if (_isReady)
                {
                    return;
                }

                throw new InvalidOperationException("The search index is not ready.");
            }
        }
    }

    /// <inheritdoc />
    public IReadOnlyList<SearchBarEntry> Search(string? query)
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            if (!_session.IsUnlocked)
            {
                throw new InvalidOperationException("The vault is locked.");
            }

            if (!_isReady)
            {
                throw new InvalidOperationException("The search index is not ready.");
            }

            var normalizedQuery = query?.Trim();
            if (string.IsNullOrEmpty(normalizedQuery))
            {
                return _entries.ToArray();
            }

            return _entries
                .Where(entry =>
                    entry.Name.Contains(normalizedQuery, StringComparison.OrdinalIgnoreCase) ||
                    (entry.WebsiteUrl?.Contains(
                        normalizedQuery,
                        StringComparison.OrdinalIgnoreCase) ?? false))
                .ToArray();
        }
    }

    private void OnLockStateChanged(object? sender, EventArgs e)
    {
        if (_session.IsUnlocked)
        {
            EnsureBuildStarted();
        }
        else
        {
            ClearIndex();
        }
    }

    private async Task BuildIndexAsync(
        long generation,
        CancellationTokenSource cancellation,
        TaskCompletionSource<bool> readySignal)
    {
        try
        {
            var builtEntries = await Task.Run(
                () => BuildSnapshot(cancellation.Token),
                cancellation.Token).ConfigureAwait(false);

            lock (_gate)
            {
                // A lock/unlock transition may have invalidated this build while
                // it was decrypting. Never publish a stale index.
                if (!_disposed && generation == _generation && _session.IsUnlocked)
                {
                    _entries = builtEntries;
                    _buildError = null;
                    _isReady = true;
                }
            }
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            // Expected when the vault is locked while indexing.
        }
        catch (Exception ex)
        {
            lock (_gate)
            {
                if (!_disposed && generation == _generation)
                {
                    _entries = Array.Empty<SearchBarEntry>();
                    _buildError = ex;
                    _isReady = false;
                }
            }

            // Do not write credential contents or decrypted values to diagnostics.
            Debug.WriteLine($"[Hashkeeper] Search index build failed: {ex.GetType().Name}.");
        }
        finally
        {
            lock (_gate)
            {
                if (ReferenceEquals(_buildCancellation, cancellation))
                {
                    _buildCancellation = null;
                }
            }

            // Use a successful signal and store any error separately. This avoids
            // an unobserved faulted Task if the popup is not opened after unlock.
            readySignal.TrySetResult(true);
            cancellation.Dispose();
        }
    }

    private SearchBarEntry[] BuildSnapshot(CancellationToken cancellationToken)
    {
    #if DEBUG
        DebugSampleDataSeeder.SeedIfEmpty(_store, _session);
    #endif

        var storedEntries = _store.LoadEntries();
        var indexedEntries = new List<SearchBarEntry>(storedEntries.Count);

        foreach (var storedEntry in storedEntries)
        {
            cancellationToken.ThrowIfCancellationRequested();

            // LoadEntries() normally excludes tombstones. Keep this check as a
            // defensive safeguard for alternate ILocalVaultStore implementations.
            if (storedEntry.IsDeleted)
            {
                continue;
            }

            if (!_session.IsUnlocked)
            {
                throw new OperationCanceledException(
                    "The vault was locked during index construction.",
                    cancellationToken);
            }

            byte[] plaintext = _session.WithVaultKey(vaultKey =>
                CredentialEncryptor.Decrypt(
                    storedEntry.EncryptedData,
                    vaultKey,
                    storedEntry.Id.ToString("D")));

            try
            {
                cancellationToken.ThrowIfCancellationRequested();

                // Only Name and WebsiteUrl are extracted. Login and Password are
                // deliberately not materialized as strings while building the index.
                var fields = CredentialPayloadJson.ReadSearchFields(plaintext);
                indexedEntries.Add(new SearchBarEntry(
                    storedEntry.Id.ToString("D"),
                    fields.Name,
                    fields.WebsiteUrl));
            }
            finally
            {
                CryptographicOperations.ZeroMemory(plaintext);
            }
        }

        return indexedEntries
            .OrderBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    private void ClearIndex()
    {
        CancellationTokenSource? cancellation;
        TaskCompletionSource<bool>? readySignal;

        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            ++_generation;
            _entries = Array.Empty<SearchBarEntry>();
            _buildError = null;
            _isReady = false;

            cancellation = _buildCancellation;
            _buildCancellation = null;

            readySignal = _readySignal;
            _readySignal = null;
        }

        // Signal waiting SearchBar initialization; EnsureReadyAsync will then
        // notice that the session is locked and fail closed.
        readySignal?.TrySetResult(true);
        cancellation?.Cancel();
    }

    public void Dispose()
    {
        _session.LockStateChanged -= OnLockStateChanged;

        CancellationTokenSource? cancellation;
        TaskCompletionSource<bool>? readySignal;

        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            ++_generation;
            _entries = Array.Empty<SearchBarEntry>();
            _buildError = null;
            _isReady = false;

            cancellation = _buildCancellation;
            _buildCancellation = null;

            readySignal = _readySignal;
            _readySignal = null;
        }

        readySignal?.TrySetResult(true);
        cancellation?.Cancel();
    }
}
