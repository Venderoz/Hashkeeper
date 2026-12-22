using System.Security.Cryptography;
using System.Text;
using Hashkeeper.Crypto;

namespace Hashkeeper.KdfLab;

/// <summary>A way of turning a password and a salt into a 32-byte Master Key.</summary>
internal sealed record Kdf(string Name, string Parameters, Func<string, byte[], byte[]> Derive)
{
    public const int Pbkdf2Iterations = 600_000;

    /// <summary>No key stretching: a single SHA-256 over salt and password. The "no protection" baseline.</summary>
    public static Kdf Sha256 { get; } = new(
        "SHA-256",
        "1 hash, salt 16 B",
        (password, salt) => SHA256.HashData([.. salt, .. PasswordBytes(password)]));

    /// <summary>PBKDF2-HMAC-SHA256 with the OWASP 2023 iteration count. The main alternative to Argon2id.</summary>
    public static Kdf Pbkdf2 { get; } = new(
        "PBKDF2-HMAC-SHA256",
        $"{Pbkdf2Iterations:N0} iterations",
        (password, salt) => Rfc2898DeriveBytes.Pbkdf2(
            PasswordBytes(password), salt, Pbkdf2Iterations, HashAlgorithmName.SHA256, Argon2idMasterKeyDeriver.KeySize));

    /// <summary>Argon2id exactly as Hashkeeper uses it (docs/crypto.md §4), with the given cost.</summary>
    public static Kdf Argon2id(int iterations, int memoryKiB) => new(
        "Argon2id",
        $"t = {iterations}, m = {memoryKiB / 1024} MiB, p = 1",
        (password, salt) => Argon2idMasterKeyDeriver.DeriveMasterKey(password, salt, iterations, memoryKiB));

    public static Kdf HashkeeperDefault { get; } =
        Argon2id(Argon2idMasterKeyDeriver.DefaultIterations, Argon2idMasterKeyDeriver.DefaultMemoryKiB);

    public override string ToString() => $"{Name} ({Parameters})";

    private static byte[] PasswordBytes(string password) =>
        Encoding.UTF8.GetBytes(password.Normalize(NormalizationForm.FormKC));
}
