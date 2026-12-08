using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using Hashkeeper.Crypto;
using Hashkeeper.Tray.Services.Storage;
using Hashkeeper.Tray.Services.Vault;

namespace Hashkeeper.Tray.Services.Entries;

/// <summary>
/// Default <see cref="IVaultEntryService"/>: entry → JSON (<see cref="EntryPayload"/>) →
/// <see cref="CredentialEncryptor"/> with the Vault Key → <see cref="ILocalVaultStore"/>.
/// </summary>
/// <remarks>
/// Decrypted JSON buffers are cleared right after parsing. Strings (names, passwords) cannot be
/// cleared in .NET (docs/crypto.md §11), so <see cref="List"/> never returns secrets.
/// </remarks>
public sealed class VaultEntryService(ILocalVaultStore store, IVaultSession session, TimeProvider time) : IVaultEntryService
{
    public VaultEntryService(ILocalVaultStore store, IVaultSession session)
        : this(store, session, TimeProvider.System)
    {
    }

    public event EventHandler? EntriesChanged;

    public IReadOnlyList<VaultEntrySummary> List()
    {
        EnsureUnlocked();

        var decrypted = new List<(StoredEntry Stored, EntryPayload.Fields Fields)>();
        foreach (var stored in store.LoadEntries())
        {
            if (stored.IsDeleted)
            {
                continue;
            }

            try
            {
                decrypted.Add((stored, Decrypt(stored)));
            }
            catch (Exception ex) when (ex is CryptographicException or InvalidDataException)
            {
                // A corrupted entry must not hide the others (docs/crypto.md §7.3). Never log its contents.
                Debug.WriteLine($"[Hashkeeper] Skipped unreadable entry {stored.Id}: {ex.GetType().Name}.");
            }
        }

        // Reuse is detected on SHA-256 hashes, so the comparison does not keep a set of passwords.
        var passwordCounts = decrypted
            .Where(e => !string.IsNullOrEmpty(e.Fields.Password))
            .GroupBy(e => HashPassword(e.Fields.Password!))
            .ToDictionary(g => g.Key, g => g.Count());

        return decrypted
            .Select(e =>
            {
                var password = e.Fields.Password;
                var hasPassword = !string.IsNullOrEmpty(password);
                return new VaultEntrySummary(
                    e.Stored.Id,
                    e.Fields.Name,
                    e.Fields.WebsiteUrl,
                    e.Stored.UpdatedAt,
                    hasPassword,
                    IsWeak: hasPassword && PasswordAudit.IsWeak(password!),
                    IsReused: hasPassword && passwordCounts[HashPassword(password!)] > 1);
            })
            .OrderBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    public VaultEntry? Get(Guid id)
    {
        EnsureUnlocked();

        var stored = store.LoadEntry(id);
        if (stored is null || stored.IsDeleted)
        {
            return null;
        }

        return ToEntry(stored, Decrypt(stored));
    }

    public VaultEntry Add(EntryDraft draft)
    {
        var clean = Validate(draft);
        EnsureUnlocked();

        var stored = Save(Guid.NewGuid(), version: 1, clean, extra: null);
        EntriesChanged?.Invoke(this, EventArgs.Empty);
        return ToEntry(stored, clean, extra: null);
    }

    public VaultEntry Update(Guid id, EntryDraft draft)
    {
        var clean = Validate(draft);
        EnsureUnlocked();

        var existing = LoadLive(id);
        var extra = Decrypt(existing).Extra;
        var stored = Save(id, existing.Version + 1, clean, extra);
        EntriesChanged?.Invoke(this, EventArgs.Empty);
        return ToEntry(stored, clean, extra);
    }

    public void Delete(Guid id)
    {
        EnsureUnlocked();

        var existing = LoadLive(id);
        store.SaveEntry(new StoredEntry(id, existing.Version + 1, time.GetUtcNow(), IsDeleted: true, EncryptedData: []));
        EntriesChanged?.Invoke(this, EventArgs.Empty);
    }

    private StoredEntry Save(Guid id, long version, EntryDraft draft, JsonObject? extra)
    {
        var plaintext = EntryPayload.Write(draft, extra);
        try
        {
            var encrypted = session.WithVaultKey(key => CredentialEncryptor.Encrypt(plaintext, key, id.ToString("D")));
            var stored = new StoredEntry(id, version, time.GetUtcNow(), IsDeleted: false, encrypted);
            store.SaveEntry(stored);
            return stored;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plaintext);
        }
    }

    private EntryPayload.Fields Decrypt(StoredEntry stored)
    {
        var plaintext = session.WithVaultKey(key => CredentialEncryptor.Decrypt(stored.EncryptedData, key, stored.Id.ToString("D")));
        try
        {
            return EntryPayload.Read(plaintext);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plaintext);
        }
    }

    private StoredEntry LoadLive(Guid id)
    {
        var stored = store.LoadEntry(id);
        if (stored is null || stored.IsDeleted)
        {
            throw new KeyNotFoundException($"The entry {id} does not exist.");
        }

        return stored;
    }

    private void EnsureUnlocked()
    {
        if (!session.IsUnlocked)
        {
            throw new InvalidOperationException("The vault is locked.");
        }
    }

    // Trims the single-line fields; the password and notes are kept exactly as typed.
    private static EntryDraft Validate(EntryDraft draft)
    {
        ArgumentNullException.ThrowIfNull(draft);
        if (string.IsNullOrWhiteSpace(draft.Name))
        {
            throw new ArgumentException("The entry needs a name.", nameof(draft));
        }

        return draft with
        {
            Name = draft.Name.Trim(),
            WebsiteUrl = NullIfBlank(draft.WebsiteUrl?.Trim()),
            Login = NullIfBlank(draft.Login?.Trim()),
            Password = string.IsNullOrEmpty(draft.Password) ? null : draft.Password,
            Notes = string.IsNullOrWhiteSpace(draft.Notes) ? null : draft.Notes,
        };
    }

    private static string? NullIfBlank(string? value) => string.IsNullOrEmpty(value) ? null : value;

    private static string HashPassword(string password) =>
        Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(password)));

    private static VaultEntry ToEntry(StoredEntry stored, EntryPayload.Fields fields) =>
        new(stored.Id, fields.Name, fields.WebsiteUrl, fields.Login, fields.Password, fields.Notes, stored.Version, stored.UpdatedAt)
        {
            ExtraFields = fields.Extra,
        };

    private static VaultEntry ToEntry(StoredEntry stored, EntryDraft draft, JsonObject? extra) =>
        new(stored.Id, draft.Name, draft.WebsiteUrl, draft.Login, draft.Password, draft.Notes, stored.Version, stored.UpdatedAt)
        {
            ExtraFields = extra,
        };
}
