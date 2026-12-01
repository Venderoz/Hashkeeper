using System.Security.Cryptography;
using Hashkeeper.Crypto;

namespace Hashkeeper.KdfLab;

/// <summary>
/// What an attacker gets from a stolen vault: the salt and the wrapped Vault Key (docs/crypto.md §4.3 and §6).
/// The Wrap Key chain is the real one: KDF(password, salt) → HKDF → Wrap Key; only the KDF varies.
/// </summary>
internal sealed class SyntheticVault
{
    private readonly Kdf _kdf;
    private readonly byte[] _salt;
    private readonly byte[] _wrappedVaultKey;

    private SyntheticVault(Kdf kdf, byte[] salt, byte[] wrappedVaultKey)
    {
        _kdf = kdf;
        _salt = salt;
        _wrappedVaultKey = wrappedVaultKey;
    }

    public static SyntheticVault Create(Kdf kdf, string password)
    {
        var salt = Argon2idMasterKeyDeriver.GenerateSalt();
        var wrapKey = HkdfSubkeyDeriver.DeriveWrapKey(kdf.Derive(password, salt));
        var wrapped = VaultKeyWrapper.Wrap(VaultKeyWrapper.GenerateVaultKey(), wrapKey);
        return new SyntheticVault(kdf, salt, wrapped);
    }

    /// <summary>Tries each candidate in order, the way an offline attacker would.</summary>
    /// <returns>The password that unwraps the Vault Key, or null, and how many guesses were made.</returns>
    public (string? Found, int Guesses) Attack(IEnumerable<string> candidates)
    {
        var guesses = 0;
        foreach (var candidate in candidates)
        {
            guesses++;
            var wrapKey = HkdfSubkeyDeriver.DeriveWrapKey(_kdf.Derive(candidate, _salt));
            try
            {
                VaultKeyWrapper.Unwrap(_wrappedVaultKey, wrapKey);
                return (candidate, guesses);
            }
            catch (CryptographicException)
            {
                // Wrong guess: the Poly1305 tag did not verify.
            }
        }

        return (null, guesses);
    }
}
