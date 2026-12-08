using Hashkeeper.Tray.Models;
using Hashkeeper.Tray.Services.Entries;
using Hashkeeper.Tray.Services.Vault;

namespace Hashkeeper.Tray.Services.Search;

/// <summary>
/// Connects the SearchBar to the local SQLite vault and the in-memory search index.
/// No backend calls are made by this service.
/// </summary>
public sealed class SearchBarVaultService : ISearchBarVaultService
{
    private readonly IVaultEntryService _entries;
    private readonly IVaultSession _session;
    private readonly ISearchIndexService _searchIndex;

    public SearchBarVaultService(
        IVaultEntryService entries,
        IVaultSession session,
        ISearchIndexService searchIndex)
    {
        _entries = entries ?? throw new ArgumentNullException(nameof(entries));
        _session = session ?? throw new ArgumentNullException(nameof(session));
        _searchIndex = searchIndex ?? throw new ArgumentNullException(nameof(searchIndex));
    }

    public async Task<bool> HasEntriesAsync(CancellationToken cancellationToken = default)
    {
        await _searchIndex.EnsureReadyAsync(cancellationToken).ConfigureAwait(false);
        return _searchIndex.HasEntries;
    }

    public async Task<IReadOnlyList<SearchBarEntry>> SearchAsync(
        string? query,
        CancellationToken cancellationToken = default)
    {
        await _searchIndex.EnsureReadyAsync(cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        return _searchIndex.Search(query);
    }

    public Task<string?> GetLoginAsync(string entryId, CancellationToken cancellationToken = default) =>
        GetCredentialValueAsync(entryId, entry => entry.Login, cancellationToken);

    public Task<string?> GetPasswordAsync(string entryId, CancellationToken cancellationToken = default) =>
        GetCredentialValueAsync(entryId, entry => entry.Password, cancellationToken);

    // The entry is decrypted only for the explicit copy action, through the entry service.
    private Task<string?> GetCredentialValueAsync(
        string entryId,
        Func<VaultEntry, string?> select,
        CancellationToken cancellationToken)
    {
        if (!Guid.TryParseExact(entryId, "D", out var id) || id == Guid.Empty)
        {
            throw new ArgumentException("The entry ID is invalid.", nameof(entryId));
        }

        return Task.Run(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (!_session.IsUnlocked)
            {
                throw new InvalidOperationException("The vault is locked.");
            }

            var entry = _entries.Get(id);
            return entry is null ? null : select(entry);
        }, cancellationToken);
    }
}
