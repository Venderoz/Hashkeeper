using System.Text.Json;

namespace Hashkeeper.Crypto.Tests;

/// <summary>
/// Checks Hashkeeper.Crypto against the shared test vectors in tests/crypto-vectors (HK-17).
/// </summary>
/// <remarks>
/// The vectors were produced by an implementation that shares no code with NSec or libsodium
/// (generate.mjs: Node.js / OpenSSL), so these tests prove that our output matches docs/crypto.md
/// byte for byte, not just that our code agrees with itself. The TypeScript implementation (HK-37,
/// HK-38) must pass the same file.
/// </remarks>
public class CryptoVectorTests
{
    private static readonly JsonElement Vectors = LoadVectors();

    public static TheoryData<int> MasterKeyCases => Indexes("masterKey");

    public static TheoryData<int> SubkeyCases => Indexes("subkeys");

    public static TheoryData<int> VaultKeyWrapCases => Indexes("vaultKeyWrap");

    public static TheoryData<int> EntryCases => Indexes("entry");

    [Theory]
    [MemberData(nameof(MasterKeyCases))]
    public void MasterKey_MatchesVector(int index)
    {
        var v = Vector("masterKey", index);

        var masterKey = Argon2idMasterKeyDeriver.DeriveMasterKey(
            v.GetProperty("password").GetString()!,
            Hex(v, "salt"),
            v.GetProperty("iterations").GetInt32(),
            v.GetProperty("memoryKiB").GetInt32());

        Assert.Equal(Hex(v, "masterKey"), masterKey);
    }

    [Theory]
    [MemberData(nameof(SubkeyCases))]
    public void Subkeys_MatchVector(int index)
    {
        var v = Vector("subkeys", index);
        var masterKey = Hex(v, "masterKey");

        Assert.Equal(Hex(v, "authHash"), HkdfSubkeyDeriver.DeriveAuthHash(masterKey));
        Assert.Equal(Hex(v, "wrapKey"), HkdfSubkeyDeriver.DeriveWrapKey(masterKey));
    }

    [Theory]
    [MemberData(nameof(VaultKeyWrapCases))]
    public void VaultKeyWrap_WithFixedNonce_MatchesVector(int index)
    {
        var v = Vector("vaultKeyWrap", index);

        var wrapped = VaultKeyWrapper.WrapWithNonce(Hex(v, "vaultKey"), Hex(v, "wrapKey"), Hex(v, "nonce"));

        Assert.Equal(Hex(v, "wrapped"), wrapped);
    }

    [Theory]
    [MemberData(nameof(VaultKeyWrapCases))]
    public void VaultKeyUnwrap_OfVector_ReturnsTheVaultKey(int index)
    {
        var v = Vector("vaultKeyWrap", index);

        Assert.Equal(Hex(v, "vaultKey"), VaultKeyWrapper.Unwrap(Hex(v, "wrapped"), Hex(v, "wrapKey")));
    }

    [Theory]
    [MemberData(nameof(EntryCases))]
    public void EntryEncrypt_WithFixedNonce_MatchesVector(int index)
    {
        var v = Vector("entry", index);

        var encrypted = CredentialEncryptor.EncryptWithNonce(
            Hex(v, "plaintext"), Hex(v, "vaultKey"), v.GetProperty("entryId").GetString()!, Hex(v, "nonce"));

        Assert.Equal(Hex(v, "encrypted"), encrypted);
    }

    [Theory]
    [MemberData(nameof(EntryCases))]
    public void EntryDecrypt_OfVector_ReturnsThePlaintext(int index)
    {
        var v = Vector("entry", index);

        var plaintext = CredentialEncryptor.Decrypt(
            Hex(v, "encrypted"), Hex(v, "vaultKey"), v.GetProperty("entryId").GetString()!);

        Assert.Equal(Hex(v, "plaintext"), plaintext);
    }

    [Fact]
    public void Vectors_CoverNfkcAndEdgeCases()
    {
        var masterKeys = Vectors.GetProperty("masterKey").EnumerateArray().ToList();
        var entries = Vectors.GetProperty("entry").EnumerateArray().ToList();

        // Pairs of passwords that differ only in Unicode form must give the same key (docs/crypto.md §4.1).
        Assert.Contains(masterKeys, a => masterKeys.Any(b =>
            a.GetProperty("password").GetString() != b.GetProperty("password").GetString()
            && a.GetProperty("salt").GetString() == b.GetProperty("salt").GetString()
            && a.GetProperty("masterKey").GetString() == b.GetProperty("masterKey").GetString()));
        Assert.Contains(masterKeys, v => v.GetProperty("password").GetString() == "");
        Assert.Contains(entries, v => v.GetProperty("plaintext").GetString() == "");
    }

    private static JsonElement LoadVectors()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "crypto-vectors.json");
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        return document.RootElement.Clone();
    }

    private static TheoryData<int> Indexes(string section)
    {
        var data = new TheoryData<int>();
        for (var i = 0; i < Vectors.GetProperty(section).GetArrayLength(); i++)
        {
            data.Add(i);
        }

        return data;
    }

    private static JsonElement Vector(string section, int index) => Vectors.GetProperty(section)[index];

    private static byte[] Hex(JsonElement vector, string property) =>
        Convert.FromHexString(vector.GetProperty(property).GetString()!);
}
