using System.Security.Cryptography;

namespace Hashkeeper.Crypto;

/// <summary>
/// Encrypts the contents of an export file (HK-52, docs/crypto.md §10.1) with a key derived from the export
/// password: <c>0x01 || nonce (24) || ciphertext || tag (16)</c>, associated data <c>hashkeeper:export:v1</c>.
/// </summary>
/// <remarks>
/// The associated data differs from the entry and Vault Key formats, so ciphertext of one kind can never be
/// passed off as another, even under the same key.
/// </remarks>
public static class ExportEncryptor
{
    private const byte FormatVersion = 1;

    private static readonly byte[] AssociatedData = "hashkeeper:export:v1"u8.ToArray();

    /// <exception cref="ArgumentException">The key is not 32 bytes long.</exception>
    public static byte[] Encrypt(ReadOnlySpan<byte> plaintext, ReadOnlySpan<byte> exportKey)
    {
        var encrypted = XChaCha20Poly1305Cipher.Encrypt(plaintext, exportKey, AssociatedData);
        var result = new byte[1 + encrypted.Length];
        result[0] = FormatVersion;
        encrypted.CopyTo(result, 1);
        return result;
    }

    /// <exception cref="ArgumentException">The key is not 32 bytes long.</exception>
    /// <exception cref="CryptographicException">Unknown version, too short, wrong key or tampered data.</exception>
    public static byte[] Decrypt(ReadOnlySpan<byte> encrypted, ReadOnlySpan<byte> exportKey)
    {
        if (encrypted.IsEmpty || encrypted[0] != FormatVersion)
        {
            throw new CryptographicException("The export data has an unsupported format.");
        }

        return XChaCha20Poly1305Cipher.Decrypt(encrypted[1..], exportKey, AssociatedData);
    }
}
