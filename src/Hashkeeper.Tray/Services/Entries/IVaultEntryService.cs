namespace Hashkeeper.Tray.Services.Entries;

/// <summary>
/// Adds, changes, deletes and lists the entries of the unlocked vault (HK-39).
/// The only place that encrypts, decrypts and parses entries.
/// </summary>
/// <remarks>
/// Every method needs an unlocked vault and throws <see cref="InvalidOperationException"/> otherwise.
/// Methods are synchronous; view models call them from a background thread.
/// </remarks>
public interface IVaultEntryService
{
    /// <summary>Raised after an entry was added, changed or deleted. May be raised on a background thread.</summary>
    event EventHandler? EntriesChanged;

    /// <summary>All entries without secrets, ordered by name. Entries that cannot be decrypted are skipped.</summary>
    IReadOnlyList<VaultEntrySummary> List();

    /// <summary>One decrypted entry, or <see langword="null"/> if it does not exist or was deleted.</summary>
    /// <exception cref="System.Security.Cryptography.CryptographicException">The stored entry is corrupted.</exception>
    VaultEntry? Get(Guid id);

    /// <summary>Encrypts and saves a new entry (version 1).</summary>
    /// <exception cref="ArgumentException">The name is empty.</exception>
    VaultEntry Add(EntryDraft draft);

    /// <summary>Replaces the fields of an entry, keeping unknown payload fields; the version goes up by one.</summary>
    /// <exception cref="ArgumentException">The name is empty.</exception>
    /// <exception cref="KeyNotFoundException">The entry does not exist or was deleted.</exception>
    VaultEntry Update(Guid id, EntryDraft draft);

    /// <summary>Deletes an entry: it stays as a tombstone without data, so the deletion can sync later.</summary>
    /// <exception cref="KeyNotFoundException">The entry does not exist or was already deleted.</exception>
    void Delete(Guid id);
}
