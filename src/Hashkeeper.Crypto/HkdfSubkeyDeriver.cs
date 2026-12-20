using System.Security.Cryptography;
using NSec.Cryptography;

namespace Hashkeeper.Crypto;

public static class HkdfSubkeyDeriver
{
    public const int KeySize = 32;

    private static readonly byte[] AuthHashInfo = "hashkeeper:v1:auth-hash"u8.ToArray();
    private static readonly byte[] WrapKeyInfo = "hashkeeper:v1:vault-key-wrap"u8.ToArray();
    private static readonly byte[] ExportKeyInfo = "hashkeeper:v1:export-key"u8.ToArray();

    private static readonly HkdfSha256 Hkdf = KeyDerivationAlgorithm.HkdfSha256;

    public static byte[] DeriveAuthHash(ReadOnlySpan<byte> masterKey) => Derive(masterKey, AuthHashInfo);

    public static byte[] DeriveWrapKey(ReadOnlySpan<byte> masterKey) => Derive(masterKey, WrapKeyInfo);

    /// <summary>Key of an encrypted export file (HK-52), from the Argon2id output of the export password (docs/crypto.md §10.1).</summary>
    public static byte[] DeriveExportKey(ReadOnlySpan<byte> passwordKey) => Derive(passwordKey, ExportKeyInfo);

    private static byte[] Derive(ReadOnlySpan<byte> masterKey, byte[] info)
    {
        if (masterKey.Length != KeySize)
        {
            throw new ArgumentException($"The Master Key must be {KeySize} bytes long.", nameof(masterKey));
        }

        return Hkdf.DeriveBytes(masterKey, ReadOnlySpan<byte>.Empty, info, KeySize);
    }
}