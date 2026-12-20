using System.IO;
using System.Security.Cryptography;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Hashkeeper.Crypto;
using Hashkeeper.Tray.Services.Entries;

namespace Hashkeeper.Tray.Services.ExportImport;

/// <summary>Outcome of an import.</summary>
/// <param name="PasswordAccepted"><see langword="false"/> if the password is wrong (or the file was tampered with).</param>
/// <param name="Added">Entries added to the vault.</param>
/// <param name="Skipped">Entries already in the vault with the same values, or without a name.</param>
public sealed record ImportResult(bool PasswordAccepted, int Added, int Skipped)
{
    public static ImportResult WrongPassword { get; } = new(false, 0, 0);
}

/// <summary>Encrypted export and import of all entries (HK-52, docs/crypto.md §10.1).</summary>
public interface IVaultBackupService
{
    /// <summary>File extension of export files, with the dot.</summary>
    const string FileExtension = ".hkexport";

    /// <summary>Writes every entry to <paramref name="filePath"/>, encrypted with <paramref name="exportPassword"/>.</summary>
    /// <returns>The number of entries exported.</returns>
    /// <exception cref="ArgumentException">The password is shorter than 12 characters.</exception>
    /// <exception cref="InvalidOperationException">The vault is locked.</exception>
    /// <exception cref="IOException">The file could not be written.</exception>
    int Export(string filePath, string exportPassword);

    /// <summary>Adds the entries of an export file to the vault, skipping ones that are already there.</summary>
    /// <exception cref="InvalidDataException">The file is not a Hashkeeper export (or uses unsupported parameters).</exception>
    /// <exception cref="InvalidOperationException">The vault is locked.</exception>
    /// <exception cref="IOException">The file could not be read.</exception>
    ImportResult Import(string filePath, string exportPassword);
}

/// <summary>Default <see cref="IVaultBackupService"/>; entries go through <see cref="IVaultEntryService"/> only.</summary>
public sealed class VaultBackupService(IVaultEntryService entries, TimeProvider timeProvider) : IVaultBackupService
{
    public const int MinimumPasswordLength = 12;

    internal const string FormatName = "hashkeeper-export";
    internal const int FormatVersion = 1;
    internal const string KdfName = "argon2id";

    // Base64 keeps its '+' instead of "\u002B"; the file is never embedded in HTML.
    private static readonly JsonSerializerOptions FileJsonOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public int Export(string filePath, string exportPassword)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        ArgumentNullException.ThrowIfNull(exportPassword);
        if (exportPassword.Length < MinimumPasswordLength)
        {
            throw new ArgumentException($"The export password must be at least {MinimumPasswordLength} characters long.", nameof(exportPassword));
        }

        var all = entries.List().Select(summary => entries.Get(summary.Id)).OfType<VaultEntry>().ToList();
        var payload = new JsonObject
        {
            ["exportedAt"] = timeProvider.GetUtcNow().ToString("O"),
            ["entries"] = new JsonArray(all.Select(e => (JsonNode)new JsonObject
            {
                ["name"] = e.Name,
                ["websiteUrl"] = e.WebsiteUrl,
                ["login"] = e.Login,
                ["password"] = e.Password,
                ["notes"] = e.Notes,
            }).ToArray()),
        };

        var plaintext = JsonSerializer.SerializeToUtf8Bytes(payload);
        var salt = Argon2idMasterKeyDeriver.GenerateSalt();
        byte[]? passwordKey = null;
        byte[]? exportKey = null;
        byte[] data;
        try
        {
            passwordKey = Argon2idMasterKeyDeriver.DeriveMasterKey(exportPassword, salt);
            exportKey = HkdfSubkeyDeriver.DeriveExportKey(passwordKey);
            data = ExportEncryptor.Encrypt(plaintext, exportKey);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plaintext);
            ZeroIfNotNull(passwordKey);
            ZeroIfNotNull(exportKey);
        }

        var file = new JsonObject
        {
            ["format"] = FormatName,
            ["version"] = FormatVersion,
            ["kdf"] = new JsonObject
            {
                ["name"] = KdfName,
                ["iterations"] = Argon2idMasterKeyDeriver.DefaultIterations,
                ["memoryKiB"] = Argon2idMasterKeyDeriver.DefaultMemoryKiB,
                ["parallelism"] = 1,
                ["salt"] = Convert.ToBase64String(salt),
            },
            ["data"] = Convert.ToBase64String(data),
        };

        // Write next to the target first, so a failed write never leaves half a file behind.
        var fullPath = Path.GetFullPath(filePath);
        var temporary = fullPath + ".tmp";
        File.WriteAllText(temporary, file.ToJsonString(FileJsonOptions));
        File.Move(temporary, fullPath, overwrite: true);
        return all.Count;
    }

    public ImportResult Import(string filePath, string exportPassword)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        ArgumentNullException.ThrowIfNull(exportPassword);

        var (salt, iterations, memoryKiB, data) = ReadEnvelope(File.ReadAllText(filePath));

        byte[]? passwordKey = null;
        byte[]? exportKey = null;
        byte[] plaintext;
        try
        {
            passwordKey = Argon2idMasterKeyDeriver.DeriveMasterKey(exportPassword, salt, iterations, memoryKiB);
            exportKey = HkdfSubkeyDeriver.DeriveExportKey(passwordKey);
            plaintext = ExportEncryptor.Decrypt(data, exportKey);
        }
        catch (ArgumentException ex)
        {
            // KDF parameters out of the allowed range: refuse, like an unlock would (docs/crypto.md §4.2).
            throw new InvalidDataException("The export file uses unsupported key derivation parameters.", ex);
        }
        catch (CryptographicException)
        {
            // Wrong password or tampered file: deliberately the same answer.
            return ImportResult.WrongPassword;
        }
        finally
        {
            ZeroIfNotNull(passwordKey);
            ZeroIfNotNull(exportKey);
        }

        try
        {
            return AddEntries(plaintext);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plaintext);
        }
    }

    private ImportResult AddEntries(byte[] plaintext)
    {
        JsonArray? items;
        try
        {
            items = JsonNode.Parse(plaintext)?["entries"] as JsonArray;
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException("The export file contents are damaged.", ex);
        }

        if (items is null)
        {
            throw new InvalidDataException("The export file contains no entry list.");
        }

        var existing = entries.List()
            .Select(summary => entries.Get(summary.Id))
            .OfType<VaultEntry>()
            .Select(e => Key(e.Name, e.WebsiteUrl, e.Login, e.Password, e.Notes))
            .ToHashSet();

        int added = 0, skipped = 0;
        foreach (var item in items.OfType<JsonObject>())
        {
            var draft = new EntryDraft(
                Text(item, "name") ?? "",
                Text(item, "websiteUrl"),
                Text(item, "login"),
                Text(item, "password"),
                Text(item, "notes"));

            if (string.IsNullOrWhiteSpace(draft.Name)
                || !existing.Add(Key(draft.Name, draft.WebsiteUrl, draft.Login, draft.Password, draft.Notes)))
            {
                skipped++;
                continue;
            }

            entries.Add(draft);
            added++;
        }

        return new ImportResult(true, added, skipped);
    }

    private static (byte[] Salt, int Iterations, int MemoryKiB, byte[] Data) ReadEnvelope(string json)
    {
        try
        {
            var file = JsonNode.Parse(json) as JsonObject;
            var kdf = file?["kdf"] as JsonObject;
            if (file is null || kdf is null
                || (string?)file["format"] != FormatName
                || (int?)file["version"] != FormatVersion
                || (string?)kdf["name"] != KdfName
                || (int?)kdf["parallelism"] != 1)
            {
                throw new InvalidDataException("This is not a Hashkeeper export file, or it comes from a newer version.");
            }

            return (
                Convert.FromBase64String((string?)kdf["salt"] ?? ""),
                (int?)kdf["iterations"] ?? 0,
                (int?)kdf["memoryKiB"] ?? 0,
                Convert.FromBase64String((string?)file["data"] ?? ""));
        }
        catch (Exception ex) when (ex is JsonException or FormatException or InvalidOperationException)
        {
            throw new InvalidDataException("This is not a Hashkeeper export file.", ex);
        }
    }

    // Compared the way the entry service stores values: trimmed single-line fields, blank = none.
    private static (string, string?, string?, string?, string?) Key(string name, string? url, string? login, string? password, string? notes) =>
        (name.Trim(), Blank(url?.Trim()), Blank(login?.Trim()), Blank(password), string.IsNullOrWhiteSpace(notes) ? null : notes);

    private static string? Blank(string? value) => string.IsNullOrEmpty(value) ? null : value;

    private static string? Text(JsonObject item, string name) =>
        item[name] is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;

    private static void ZeroIfNotNull(byte[]? buffer)
    {
        if (buffer is not null)
        {
            CryptographicOperations.ZeroMemory(buffer);
        }
    }
}
