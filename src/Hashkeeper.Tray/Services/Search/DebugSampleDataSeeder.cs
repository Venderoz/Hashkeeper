
#if DEBUG

using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using Hashkeeper.Crypto;
using Hashkeeper.Tray.Services.Storage;
using Hashkeeper.Tray.Services.Vault;

namespace Hashkeeper.Tray.Services.Search;

/// <summary>
/// Creates temporary encrypted sample credentials for Debug builds.
/// Does nothing when the vault already contains active entries.
/// Remove this file after testing.
/// </summary>
internal static class DebugSampleDataSeeder
{
    private sealed record SampleCredential(
        string Name,
        string WebsiteUrl,
        string Login,
        string Password);

    private static readonly SampleCredential[] Samples =
    [
        new(
            "Netflix",
            "https://www.netflix.com",
            "netflix.demo@example.test",
            $"test-{Guid.NewGuid():N}"),

        new(
            "GitHub",
            "https://github.com",
            "hashkeeper-demo",
            $"test-{Guid.NewGuid():N}"),

        new(
            "Google",
            "https://accounts.google.com",
            "google.demo@example.test",
            $"test-{Guid.NewGuid():N}")
    ];

    public static int SeedIfEmpty(
        ILocalVaultStore store,
        IVaultSession session)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(session);

        if (!session.IsUnlocked)
        {
            throw new InvalidOperationException(
                "The vault must be unlocked before inserting sample entries.");
        }

        // Do not add demo data to a vault that already has active entries.
        if (store.LoadEntries().Count > 0)
        {
            return 0;
        }

        var insertedCount = 0;

        foreach (var sample in Samples)
        {
            var id = Guid.NewGuid();

            // Property names intentionally match CredentialPayloadJson.
            byte[] plaintext = JsonSerializer.SerializeToUtf8Bytes(new
            {
                name = sample.Name,
                websiteUrl = sample.WebsiteUrl,
                login = sample.Login,
                password = sample.Password
            });

            try
            {
                byte[] encryptedData = session.WithVaultKey(vaultKey =>
                    CredentialEncryptor.Encrypt(
                        plaintext,
                        vaultKey,
                        id.ToString("D")));

                store.SaveEntry(new StoredEntry(
                    Id: id,
                    Version: 1,
                    UpdatedAt: DateTimeOffset.UtcNow,
                    IsDeleted: false,
                    EncryptedData: encryptedData));

                insertedCount++;
            }
            finally
            {
                // Remove the serialized plaintext buffer from memory.
                CryptographicOperations.ZeroMemory(plaintext);
            }
        }

        Debug.WriteLine(
            $"[Hashkeeper] DEBUG: Inserted {insertedCount} sample entries.");

        return insertedCount;
    }
}

#endif
