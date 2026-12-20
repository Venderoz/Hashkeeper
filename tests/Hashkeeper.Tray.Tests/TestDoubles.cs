using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Hashkeeper.Crypto;
using Hashkeeper.Tray.Models;
using Hashkeeper.Tray.Services;
using Hashkeeper.Tray.Services.ExportImport;
using Hashkeeper.Tray.Services.Clipboard;
using Hashkeeper.Tray.Services.Entries;
using Hashkeeper.Tray.Services.Search;
using Hashkeeper.Tray.Services.SearchBar;
using Hashkeeper.Tray.Services.Hotkeys;
using Hashkeeper.Tray.Services.Settings;
using Hashkeeper.Tray.Services.Startup;
using Hashkeeper.Tray.Services.Storage;
using Hashkeeper.Tray.Services.Sync;
using Hashkeeper.Tray.Services.Vault;

namespace Hashkeeper.Tray.Tests;

internal sealed class FakeSearchIndexService : ISearchIndexService
{
    public bool HasEntries { get; set; }

    public int EnsureBuildStartedCalls { get; private set; }

    public int EnsureReadyCalls { get; private set; }

    public string? LastQuery { get; private set; }

    public IReadOnlyList<SearchBarEntry> Results { get; set; } =
        Array.Empty<SearchBarEntry>();

    public Exception? EnsureReadyException { get; set; }

    public Exception? SearchException { get; set; }

    public void EnsureBuildStarted() => EnsureBuildStartedCalls++;

    public Task EnsureReadyAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        EnsureReadyCalls++;

        return EnsureReadyException is null
            ? Task.CompletedTask
            : Task.FromException(EnsureReadyException);
    }

    public IReadOnlyList<SearchBarEntry> Search(string? query)
    {
        LastQuery = query;

        if (SearchException is not null)
        {
            throw SearchException;
        }

        if (string.IsNullOrWhiteSpace(query))
        {
            return Results;
        }

        return Results
            .Where(entry =>
                entry.Name.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                (entry.WebsiteUrl?.Contains(query, StringComparison.OrdinalIgnoreCase) ?? false))
            .ToArray();
    }
}

internal sealed class FakeShutdownService : IShutdownService
{
    public int ShutdownCalls { get; private set; }

    public void Shutdown() => ShutdownCalls++;
}

internal sealed class FakeVaultWindowService : IVaultWindowService
{
    public int ShowCalls { get; private set; }

    public void ShowCreateOrUnlock() => ShowCalls++;

    public int DeleteCalls { get; private set; }

    public void ShowDeleteVault() => DeleteCalls++;

    public int ChangePasswordCalls { get; private set; }

    public void ShowChangePassword() => ChangePasswordCalls++;
}

internal sealed class FakeEntryWindowService : IEntryWindowService
{
    public List<string?> QuickAddNames { get; } = [];

    public List<Guid?> VaultManagerEntries { get; } = [];

    public void ShowQuickAdd(string? name = null) => QuickAddNames.Add(name);

    public void ShowVaultManager(Guid? entryId = null) => VaultManagerEntries.Add(entryId);
}

internal sealed class FakeSearchBarWindowService : ISearchBarWindowService
{
    public int ShowCalls { get; private set; }

    public int ToggleCalls { get; private set; }

    public void Show() => ShowCalls++;

    public void Toggle() => ToggleCalls++;
}

/// <summary>
/// In-memory vault session for tests. The fixed test key allows test entries to be
/// encrypted and decrypted with the real CredentialEncryptor without creating a real vault.
/// </summary>
internal sealed class FakeVaultSession : IVaultSession, IDisposable
{
    private readonly object _gate = new();
    private readonly byte[] _vaultKey = new byte[32];
    private string? _password;
    private bool _isUnlocked;
    private bool _disposed;

    public event EventHandler? LockStateChanged;

    public bool VaultExists
    {
        get
        {
            lock (_gate)
            {
                return _password is not null;
            }
        }
    }

    public bool IsUnlocked
    {
        get
        {
            lock (_gate)
            {
                return _isUnlocked;
            }
        }
    }

    /// <summary>When set, CreateVault and TryUnlock throw it, e.g. to simulate a disk error.</summary>
    public Exception? FailWith { get; set; }

    public List<string> UnlockAttempts { get; } = [];

    public static FakeVaultSession WithVault(string password) =>
        new() { _password = password };

    public static FakeVaultSession CreateUnlocked(string password = "test-master-password")
    {
        var session = WithVault(password);
        if (!session.TryUnlock(password))
        {
            session.Dispose();
            throw new InvalidOperationException("Could not unlock the fake test vault.");
        }

        return session;
    }

    public void CreateVault(string masterPassword)
    {
        if (FailWith is not null)
        {
            throw FailWith;
        }

        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            _password = masterPassword;
        }

        SetUnlocked(true);
    }

    public bool TryUnlock(string masterPassword)
    {
        if (FailWith is not null)
        {
            throw FailWith;
        }

        UnlockAttempts.Add(masterPassword);

        bool matches;
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            matches = masterPassword == _password;
        }

        if (matches)
        {
            SetUnlocked(true);
        }

        return matches;
    }

    public void Lock() => SetUnlocked(false);

    public bool ChangeMasterPassword(string currentPassword, string newPassword)
    {
        if (FailWith is not null)
        {
            throw FailWith;
        }

        if (newPassword.Length < IVaultSession.MinimumPasswordLength)
        {
            throw new ArgumentException("Too short.", nameof(newPassword));
        }

        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_password is null)
            {
                throw new InvalidOperationException("No vault exists.");
            }

            if (currentPassword != _password)
            {
                return false;
            }

            _password = newPassword;
            return true;
        }
    }

    public bool DeleteVault(string masterPassword)
    {
        if (FailWith is not null)
        {
            throw FailWith;
        }

        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_password is null)
            {
                throw new InvalidOperationException("No vault exists.");
            }

            if (masterPassword != _password)
            {
                return false;
            }

            _password = null;
        }

        SetUnlocked(false);
        return true;
    }

    /// <summary>Allows a test to simulate a lock/unlock transition and raise the session event.</summary>
    public void SetUnlocked(bool value)
    {
        bool changed;
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            changed = _isUnlocked != value;
            _isUnlocked = value;
        }

        if (changed)
        {
            LockStateChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public T WithVaultKey<T>(VaultKeyFunc<T> action)
    {
        ArgumentNullException.ThrowIfNull(action);

        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            if (!_isUnlocked)
            {
                throw new InvalidOperationException("The vault is locked.");
            }

            return action(_vaultKey);
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _isUnlocked = false;
            CryptographicOperations.ZeroMemory(_vaultKey);
            _disposed = true;
        }

        LockStateChanged = null;
    }
}

/// <summary>In-memory ILocalVaultStore implementation. No SQLite file is created or modified.</summary>
internal sealed class FakeLocalVaultStore : ILocalVaultStore
{
    private readonly object _gate = new();
    private readonly Dictionary<Guid, StoredEntry> _entries = new();

    public string FilePath => "fake-vault.db";

    public bool VaultExists() => true;

    public VaultMetadata? LoadMetadata() => null;

    public void SaveMetadata(VaultMetadata metadata) =>
        throw new NotSupportedException("Vault metadata is not used by these tests.");

    public StoredEntry? LoadEntry(Guid id)
    {
        lock (_gate)
        {
            return _entries.TryGetValue(id, out var entry) ? entry : null;
        }
    }

    public IReadOnlyList<StoredEntry> LoadEntries(bool includeDeleted = false)
    {
        lock (_gate)
        {
            return _entries.Values
                .Where(entry => includeDeleted || !entry.IsDeleted)
                .OrderBy(entry => entry.Id)
                .ToArray();
        }
    }

    public void SaveEntry(StoredEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);

        lock (_gate)
        {
            _entries[entry.Id] = entry;
        }
    }

    public void DeleteVault()
    {
        lock (_gate)
        {
            _entries.Clear();
        }
    }
}

/// <summary>Creates encrypted test records using the real Hashkeeper credential encryptor.</summary>
internal static class FakeCredentialFactory
{
    public static StoredEntry CreateEncryptedEntry(
        FakeVaultSession session,
        string name,
        string? websiteUrl,
        string? login = "demo@example.test",
        string? password = null,
        bool isDeleted = false,
        Guid? id = null)
    {
        ArgumentNullException.ThrowIfNull(session);
        password ??= $"test-{Guid.NewGuid():N}";

        var entryId = id ?? Guid.NewGuid();
        byte[] plaintext = JsonSerializer.SerializeToUtf8Bytes(new
        {
            name,
            websiteUrl,
            login,
            password
        });

        try
        {
            var encrypted = session.WithVaultKey(vaultKey =>
                CredentialEncryptor.Encrypt(
                    plaintext,
                    vaultKey,
                    entryId.ToString("D")));

            return new StoredEntry(
                entryId,
                Version: 1,
                UpdatedAt: DateTimeOffset.UtcNow,
                IsDeleted: isDeleted,
                EncryptedData: encrypted);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plaintext);
        }
    }

    public static StoredEntry CreateEncryptedEntryWithRawPayload(
        FakeVaultSession session,
        byte[] plaintext,
        Guid? id = null)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(plaintext);

        var entryId = id ?? Guid.NewGuid();
        var encrypted = session.WithVaultKey(vaultKey =>
            CredentialEncryptor.Encrypt(
                plaintext,
                vaultKey,
                entryId.ToString("D")));

        return new StoredEntry(
            entryId,
            Version: 1,
            UpdatedAt: DateTimeOffset.UtcNow,
            IsDeleted: false,
            EncryptedData: encrypted);
    }
}

/// <summary>Fake ISearchBarVaultService used by SearchBarViewModel tests.</summary>
internal sealed class FakeSearchBarVaultService : ISearchBarVaultService
{
    public bool HasEntries { get; set; } = true;

    public IReadOnlyList<SearchBarEntry> Entries { get; set; } =
        Array.Empty<SearchBarEntry>();

    public Func<string?, IReadOnlyList<SearchBarEntry>>? SearchHandler { get; set; }

    public string? LoginValue { get; set; } = "demo@example.test";

    public string? PasswordValue { get; set; } = $"test-{Guid.NewGuid():N}";

    public Exception? HasEntriesException { get; set; }

    public Exception? SearchException { get; set; }

    public Exception? GetLoginException { get; set; }

    public Exception? GetPasswordException { get; set; }

    public List<string?> SearchQueries { get; } = new();

    public int GetLoginCalls { get; private set; }

    public int GetPasswordCalls { get; private set; }

    public async Task<bool> HasEntriesAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await Task.Yield();

        if (HasEntriesException is not null)
        {
            throw HasEntriesException;
        }

        return HasEntries;
    }

    public async Task<IReadOnlyList<SearchBarEntry>> SearchAsync(
        string? query,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        SearchQueries.Add(query);
        await Task.Yield();

        if (SearchException is not null)
        {
            throw SearchException;
        }

        if (SearchHandler is not null)
        {
            return SearchHandler(query);
        }

        if (string.IsNullOrWhiteSpace(query))
        {
            return Entries;
        }

        return Entries
            .Where(entry =>
                entry.Name.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                (entry.WebsiteUrl?.Contains(query, StringComparison.OrdinalIgnoreCase) ?? false))
            .ToArray();
    }

    public Task<string?> GetLoginAsync(
        string entryId,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        GetLoginCalls++;

        return GetLoginException is null
            ? Task.FromResult(LoginValue)
            : Task.FromException<string?>(GetLoginException);
    }

    public Task<string?> GetPasswordAsync(
        string entryId,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        GetPasswordCalls++;

        return GetPasswordException is null
            ? Task.FromResult(PasswordValue)
            : Task.FromException<string?>(GetPasswordException);
    }
}

/// <summary>Fake clipboard implementation used by ViewModel tests.</summary>
internal sealed class FakeClipboardService : IClipboardService
{
    public string? LastCopiedText { get; private set; }

    public int CopyCalls { get; private set; }

    public Exception? ExceptionToThrow { get; set; }

    public Task CopySensitiveTextAsync(
        string text,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (ExceptionToThrow is not null)
        {
            return Task.FromException(ExceptionToThrow);
        }

        LastCopiedText = text;
        CopyCalls++;
        return Task.CompletedTask;
    }
}

/// <summary>Records what the tray menu turns on and off, instead of writing to the registry.</summary>
internal sealed class FakeStartupRegistration : IStartupRegistration
{
    public bool IsEnabled { get; set; }

    /// <summary>When set, SetEnabled throws it, e.g. to simulate a policy that blocks the Run key.</summary>
    public Exception? FailWith { get; set; }

    public void SetEnabled(bool enabled)
    {
        if (FailWith is not null)
        {
            throw FailWith;
        }

        IsEnabled = enabled;
    }
}

/// <summary>Settings kept in memory; Save raises Changed like the real service.</summary>
internal sealed class FakeSettingsService : ISettingsService
{
    public AppSettings Current { get; private set; } = AppSettings.Default;

    public event EventHandler? Changed;

    public int SaveCalls { get; private set; }

    /// <summary>When set, Save throws it, e.g. to simulate a read-only folder.</summary>
    public Exception? FailWith { get; set; }

    public void Save(AppSettings settings)
    {
        if (FailWith is not null)
        {
            throw FailWith;
        }

        SaveCalls++;
        Current = settings.Normalized();
        Changed?.Invoke(this, EventArgs.Empty);
    }
}

internal sealed class FakeSettingsWindowService : ISettingsWindowService
{
    public int ShowCalls { get; private set; }

    public void Show() => ShowCalls++;
}

/// <summary>A global hotkey without Win32: combinations listed in Taken are "used by another app".</summary>
internal sealed class FakeGlobalHotkey : IGlobalHotkey
{
    public event EventHandler? Pressed;

    public HotkeyGesture? Registered { get; private set; }

    public HashSet<HotkeyGesture> Taken { get; } = [];

    public bool TryRegister(HotkeyGesture gesture)
    {
        Unregister();
        if (Taken.Contains(gesture))
        {
            return false;
        }

        Registered = gesture;
        return true;
    }

    public void Unregister() => Registered = null;

    public void Press() => Pressed?.Invoke(this, EventArgs.Empty);
}

internal sealed class FakeBackupWindowService : IBackupWindowService
{
    public int ExportCalls { get; private set; }

    public int ImportCalls { get; private set; }

    public void ShowExport() => ExportCalls++;

    public void ShowImport() => ImportCalls++;
}

/// <summary>Returns the configured paths instead of showing Windows file dialogs.</summary>
internal sealed class FakeFileDialogService : IFileDialogService
{
    public string? ExportPath { get; set; }

    public string? ImportPath { get; set; }

    public string? SuggestedName { get; private set; }

    public string? PickExportFile(string suggestedName)
    {
        SuggestedName = suggestedName;
        return ExportPath;
    }

    public string? PickImportFile() => ImportPath;
}

internal sealed class FakeSyncService : ISyncService
{
    public const string Status = "Sync status for tests.";
    public const string Message = "Sync result for tests.";

    public bool IsAvailable => false;

    public string StatusText => Status;

    public int SyncCalls { get; private set; }

    public event EventHandler? StatusChanged
    {
        add { }
        remove { }
    }

    public Task<SyncResult> SyncNowAsync(CancellationToken cancellationToken = default)
    {
        SyncCalls++;
        return Task.FromResult(new SyncResult(false, Message));
    }
}

internal sealed class FakeNotificationService : INotificationService
{
    public List<(string Message, bool IsWarning)> Shown { get; } = [];

    public void Show(string message, bool isWarning = false) => Shown.Add((message, isWarning));
}
