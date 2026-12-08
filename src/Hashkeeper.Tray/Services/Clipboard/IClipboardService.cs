namespace Hashkeeper.Tray.Services.Clipboard;

public interface IClipboardService
{
    /// <summary>
    /// Copies sensitive text and schedules clipboard clearing after the configured timeout,
    /// provided that another application has not changed the clipboard in the meantime.
    /// </summary>
    Task CopySensitiveTextAsync(
        string text,
        CancellationToken cancellationToken = default);
}
