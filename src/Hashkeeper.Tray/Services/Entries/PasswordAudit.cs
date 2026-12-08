namespace Hashkeeper.Tray.Services.Entries;

/// <summary>Local password audit (HK-47): runs on decrypted passwords, never calls an external API.</summary>
public static class PasswordAudit
{
    /// <summary>Passwords shorter than this count as weak.</summary>
    public const int MinimumLength = 12;

    /// <summary>
    /// A password is weak when it is shorter than <see cref="MinimumLength"/> or uses fewer than
    /// three of: lowercase letters, uppercase letters, digits, other characters.
    /// </summary>
    public static bool IsWeak(string password)
    {
        ArgumentNullException.ThrowIfNull(password);

        if (password.Length < MinimumLength)
        {
            return true;
        }

        var classes = 0;
        classes += password.Any(char.IsLower) ? 1 : 0;
        classes += password.Any(char.IsUpper) ? 1 : 0;
        classes += password.Any(char.IsDigit) ? 1 : 0;
        classes += password.Any(c => !char.IsLetterOrDigit(c)) ? 1 : 0;
        return classes < 3;
    }
}
