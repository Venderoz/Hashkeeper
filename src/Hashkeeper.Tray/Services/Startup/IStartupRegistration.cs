using Microsoft.Win32;

namespace Hashkeeper.Tray.Services.Startup;

/// <summary>Whether Hashkeeper starts when the user signs in to Windows.</summary>
public interface IStartupRegistration
{
    bool IsEnabled { get; }

    /// <exception cref="UnauthorizedAccessException">Windows refused the change (e.g. a policy).</exception>
    void SetEnabled(bool enabled);
}

/// <summary>
/// Registers the app under <c>HKCU\Software\Microsoft\Windows\CurrentVersion\Run</c>: per user, no admin
/// rights. Started from there, the app gets <see cref="AutoStartArgument"/> and stays in the tray, locked,
/// instead of asking for the Master Password right after sign-in.
/// </summary>
public sealed class RegistryStartupRegistration : IStartupRegistration
{
    public const string AutoStartArgument = "--autostart";

    internal const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    internal const string DefaultValueName = "Hashkeeper";

    private readonly string _keyPath;
    private readonly string _valueName;
    private readonly string _command;

    public RegistryStartupRegistration()
        : this(RunKeyPath, DefaultValueName, BuildCommand(Environment.ProcessPath))
    {
    }

    /// <summary>For tests: another key, so the real Run key is never touched.</summary>
    internal RegistryStartupRegistration(string keyPath, string valueName, string command)
    {
        _keyPath = keyPath;
        _valueName = valueName;
        _command = command;
    }

    public bool IsEnabled
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(_keyPath);
            return key?.GetValue(_valueName) is string;
        }
    }

    public void SetEnabled(bool enabled)
    {
        if (enabled)
        {
            using var key = Registry.CurrentUser.CreateSubKey(_keyPath, writable: true);
            key.SetValue(_valueName, _command, RegistryValueKind.String);
        }
        else
        {
            using var key = Registry.CurrentUser.OpenSubKey(_keyPath, writable: true);
            key?.DeleteValue(_valueName, throwOnMissingValue: false);
        }
    }

    /// <summary>The command Windows runs at sign-in: the quoted path of this exe plus <see cref="AutoStartArgument"/>.</summary>
    internal static string BuildCommand(string? exePath)
    {
        if (string.IsNullOrEmpty(exePath))
        {
            throw new InvalidOperationException("The path of the Hashkeeper executable is unknown.");
        }

        return $"\"{exePath}\" {AutoStartArgument}";
    }
}
