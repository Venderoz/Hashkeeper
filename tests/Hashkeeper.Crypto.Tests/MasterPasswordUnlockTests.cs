using System.Security.Cryptography;

namespace Hashkeeper.Crypto.Tests;

/// <summary>
/// The whole unlock chain from docs/crypto.md §4–§6: Master Password → Argon2id → HKDF → Wrap Key → Vault Key.
/// These are the checks an offline attacker relies on, so they must hold for the right and the wrong password.
/// </summary>
public class MasterPasswordUnlockTests
{
    private const string Password = "Gliwice2026!";

    private static (byte[] Salt, byte[] VaultKey, byte[] Wrapped) CreateVault(string password)
    {
        var salt = Argon2idMasterKeyDeriver.GenerateSalt();
        var vaultKey = VaultKeyWrapper.GenerateVaultKey();
        var wrapKey = HkdfSubkeyDeriver.DeriveWrapKey(Argon2idMasterKeyDeriver.DeriveMasterKey(password, salt));
        return (salt, vaultKey, VaultKeyWrapper.Wrap(vaultKey, wrapKey));
    }

    private static byte[] Unlock(
        string password,
        byte[] salt,
        byte[] wrapped,
        int iterations = Argon2idMasterKeyDeriver.DefaultIterations,
        int memoryKiB = Argon2idMasterKeyDeriver.DefaultMemoryKiB) =>
        VaultKeyWrapper.Unwrap(
            wrapped,
            HkdfSubkeyDeriver.DeriveWrapKey(Argon2idMasterKeyDeriver.DeriveMasterKey(password, salt, iterations, memoryKiB)));

    [Fact]
    public void Unlock_WithTheRightPassword_ReturnsTheVaultKey()
    {
        var (salt, vaultKey, wrapped) = CreateVault(Password);

        Assert.Equal(vaultKey, Unlock(Password, salt, wrapped));
    }

    [Theory]
    [InlineData("Gliwice2026")]
    [InlineData("gliwice2026!")]
    [InlineData("Gliwice2026! ")]
    [InlineData("")]
    public void Unlock_WithAWrongPassword_Fails(string wrongPassword)
    {
        var (salt, _, wrapped) = CreateVault(Password);

        Assert.Throws<CryptographicException>(() => Unlock(wrongPassword, salt, wrapped));
    }

    [Fact]
    public void Unlock_WithTheRightPasswordButAnotherSalt_Fails()
    {
        var (_, _, wrapped) = CreateVault(Password);

        Assert.Throws<CryptographicException>(() => Unlock(Password, Argon2idMasterKeyDeriver.GenerateSalt(), wrapped));
    }

    [Fact]
    public void Unlock_WithHigherStoredCostThanUsedAtCreation_Fails()
    {
        // The stored parameters are part of the key: deriving with other ones does not open the vault.
        var (salt, _, wrapped) = CreateVault(Password);

        var higherCost = Argon2idMasterKeyDeriver.DefaultIterations + 1;

        Assert.Throws<CryptographicException>(() => Unlock(Password, salt, wrapped, iterations: higherCost));
    }

    [Theory]
    [InlineData(1, 65536)]
    [InlineData(3, 8192)]
    [InlineData(1, 1024)]
    public void Unlock_WithDowngradedParameters_IsRejectedBeforeHashing(int iterations, int memoryKiB)
    {
        var (salt, _, wrapped) = CreateVault(Password);

        Assert.Throws<ArgumentOutOfRangeException>(() => Unlock(Password, salt, wrapped, iterations, memoryKiB));
    }
}
