using System.Security.Cryptography;
using System.Text;

namespace Hashkeeper.Crypto.Tests;

/// <summary>HK-52: the export file format (docs/crypto.md §10.1).</summary>
public class ExportEncryptorTests
{
    private static readonly byte[] Key = RandomNumberGenerator.GetBytes(32);

    [Fact]
    public void EncryptThenDecrypt_ReturnsThePlaintext()
    {
        var plaintext = Encoding.UTF8.GetBytes("""{"entries":[{"name":"Zażółć"}]}""");

        var encrypted = ExportEncryptor.Encrypt(plaintext, Key);

        Assert.Equal(1, encrypted[0]);
        Assert.Equal(1 + 24 + plaintext.Length + 16, encrypted.Length);
        Assert.Equal(plaintext, ExportEncryptor.Decrypt(encrypted, Key));
    }

    [Fact]
    public void WrongKey_Fails()
    {
        var encrypted = ExportEncryptor.Encrypt("secret"u8, Key);

        Assert.ThrowsAny<CryptographicException>(() => ExportEncryptor.Decrypt(encrypted, RandomNumberGenerator.GetBytes(32)));
    }

    [Fact]
    public void TamperedData_Fails()
    {
        var encrypted = ExportEncryptor.Encrypt("secret"u8, Key);
        encrypted[^1] ^= 1;

        Assert.ThrowsAny<CryptographicException>(() => ExportEncryptor.Decrypt(encrypted, Key));
    }

    [Fact]
    public void UnknownVersion_Fails()
    {
        var encrypted = ExportEncryptor.Encrypt("secret"u8, Key);
        encrypted[0] = 2;

        Assert.ThrowsAny<CryptographicException>(() => ExportEncryptor.Decrypt(encrypted, Key));
    }

    [Fact]
    public void EntryCiphertext_IsNotAcceptedAsAnExport()
    {
        // Same key, same layout (version || nonce || ct || tag): only the associated data tells them apart.
        var entry = CredentialEncryptor.Encrypt("secret"u8, Key, Guid.NewGuid().ToString("D"));

        Assert.ThrowsAny<CryptographicException>(() => ExportEncryptor.Decrypt(entry, Key));
    }

    [Fact]
    public void ExportKey_DiffersFromTheOtherSubkeys()
    {
        var passwordKey = RandomNumberGenerator.GetBytes(32);

        var exportKey = HkdfSubkeyDeriver.DeriveExportKey(passwordKey);

        Assert.Equal(32, exportKey.Length);
        Assert.NotEqual(HkdfSubkeyDeriver.DeriveWrapKey(passwordKey), exportKey);
        Assert.NotEqual(HkdfSubkeyDeriver.DeriveAuthHash(passwordKey), exportKey);
    }
}
