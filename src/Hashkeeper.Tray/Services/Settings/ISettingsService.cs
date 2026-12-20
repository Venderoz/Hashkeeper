using System.IO;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using Hashkeeper.Tray.Services.Hotkeys;

namespace Hashkeeper.Tray.Services.Settings;

/// <summary>Loads, saves and announces the user settings (HK-51).</summary>
public interface ISettingsService
{
    /// <summary>The settings in effect.</summary>
    AppSettings Current { get; }

    /// <summary>Raised after <see cref="Save"/>, so running services apply the change without a restart.</summary>
    event EventHandler? Changed;

    /// <summary>Persists <paramref name="settings"/> and makes them <see cref="Current"/>.</summary>
    /// <exception cref="IOException">The file could not be written.</exception>
    void Save(AppSettings settings);
}

/// <summary>
/// <see cref="ISettingsService"/> backed by <c>settings.json</c> in the vault's folder, so a test vault
/// (<c>--VaultPath</c>) gets its own settings. A missing or unreadable file means the defaults.
/// </summary>
public sealed class JsonSettingsService : ISettingsService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,

        // Readable "Ctrl+Shift+Space" instead of "Ctrl\u002BShift..."; the file is never embedded in HTML.
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private readonly Lock _sync = new();
    private AppSettings? _current;

    public JsonSettingsService(string filePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        FilePath = Path.GetFullPath(filePath);
    }

    public string FilePath { get; }

    public event EventHandler? Changed;

    public AppSettings Current
    {
        get
        {
            lock (_sync)
            {
                return _current ??= Load();
            }
        }
    }

    public void Save(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var normalized = settings.Normalized();

        var file = new SettingsFile
        {
            Hotkey = normalized.Hotkey.ToString(),
            ClipboardClearSeconds = normalized.ClipboardClearSeconds,
            AutoLockMinutes = normalized.AutoLockMinutes,
        };

        lock (_sync)
        {
            var directory = Path.GetDirectoryName(FilePath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            // Write a temporary file first, so a crash never leaves a half-written settings file.
            var temporary = FilePath + ".tmp";
            File.WriteAllText(temporary, JsonSerializer.Serialize(file, JsonOptions));
            File.Move(temporary, FilePath, overwrite: true);
            _current = normalized;
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    private AppSettings Load()
    {
        try
        {
            if (!File.Exists(FilePath))
            {
                return AppSettings.Default;
            }

            var file = JsonSerializer.Deserialize<SettingsFile>(File.ReadAllText(FilePath), JsonOptions);
            if (file is null)
            {
                return AppSettings.Default;
            }

            var hotkey = HotkeyGesture.TryParse(file.Hotkey, out var parsed) ? parsed : AppSettings.Default.Hotkey;
            return new AppSettings(
                hotkey,
                file.ClipboardClearSeconds ?? AppSettings.Default.ClipboardClearSeconds,
                file.AutoLockMinutes ?? AppSettings.Default.AutoLockMinutes).Normalized();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            // A damaged or locked file must not stop the app; the defaults apply until the next save.
            return AppSettings.Default;
        }
    }

    private sealed class SettingsFile
    {
        public string? Hotkey { get; set; }

        public int? ClipboardClearSeconds { get; set; }

        public int? AutoLockMinutes { get; set; }

        [JsonExtensionData]
        public Dictionary<string, JsonElement>? Unknown { get; set; }
    }
}
