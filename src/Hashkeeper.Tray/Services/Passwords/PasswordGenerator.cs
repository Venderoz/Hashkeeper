using System.Security.Cryptography;

namespace Hashkeeper.Tray.Services.Passwords;

/// <summary>Options for <see cref="IPasswordGenerator"/>. Lowercase letters are always included.</summary>
public sealed record PasswordOptions(int Length = 20, bool Uppercase = true, bool Digits = true, bool Symbols = true)
{
    public const int MinLength = 8;
    public const int MaxLength = 64;
}

/// <summary>Generates random passwords (HK-44).</summary>
public interface IPasswordGenerator
{
    /// <exception cref="ArgumentOutOfRangeException">The length is outside 8–64.</exception>
    string Generate(PasswordOptions options);
}

/// <summary>
/// Cryptographically secure password generator: every character comes from
/// <see cref="RandomNumberGenerator"/>, and each selected kind of character appears at least once.
/// </summary>
public sealed class PasswordGenerator : IPasswordGenerator
{
    internal const string Lowercase = "abcdefghijkmnopqrstuvwxyz";
    internal const string Uppercase = "ABCDEFGHJKLMNPQRSTUVWXYZ";
    internal const string Digits = "23456789";
    internal const string Symbols = "!#$%&*+-=?@^_";

    // Look-alike characters (l, I, O, 0, 1) are left out, so a generated password can be read and typed.
    public string Generate(PasswordOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentOutOfRangeException.ThrowIfLessThan(options.Length, PasswordOptions.MinLength);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(options.Length, PasswordOptions.MaxLength);

        var sets = new List<string> { Lowercase };
        if (options.Uppercase)
        {
            sets.Add(Uppercase);
        }

        if (options.Digits)
        {
            sets.Add(Digits);
        }

        if (options.Symbols)
        {
            sets.Add(Symbols);
        }

        var all = string.Concat(sets);
        var chars = new char[options.Length];

        // One character from each selected set, the rest from all of them, then shuffle.
        for (var i = 0; i < chars.Length; i++)
        {
            var set = i < sets.Count ? sets[i] : all;
            chars[i] = set[RandomNumberGenerator.GetInt32(set.Length)];
        }

        for (var i = chars.Length - 1; i > 0; i--)
        {
            var j = RandomNumberGenerator.GetInt32(i + 1);
            (chars[i], chars[j]) = (chars[j], chars[i]);
        }

        return new string(chars);
    }
}
