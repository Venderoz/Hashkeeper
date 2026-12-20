
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Threading;
using WpfClipboard = System.Windows.Clipboard;

namespace Hashkeeper.Tray.Services.Clipboard;

/// <summary>
/// WPF clipboard implementation (HK-42).
/// Clears copied text after a delay (15 seconds by default, set in Settings), provided that
/// another application has not changed the clipboard.
/// </summary>
/// <remarks>
/// Copied secrets are also marked so that Windows keeps them out of the clipboard history (Win+V)
/// and does not sync them to other devices (cloud clipboard), and so that clipboard monitors ignore them.
/// </remarks>
public sealed class WpfClipboardService : IClipboardService
{
    private static readonly TimeSpan DefaultClearDelay =
        TimeSpan.FromSeconds(15);

    private const int MaxClipboardAttempts = 10;

    private const int ClipboardBusyHResult =
        unchecked((int)0x800401D0);

    // Clipboard formats documented by Windows for excluding content from history, cloud sync and monitors:
    // https://learn.microsoft.com/windows/win32/dataxchg/clipboard-formats#cloud-clipboard-and-clipboard-history-formats
    internal const string ExcludeFromMonitorsFormat = "ExcludeClipboardContentFromMonitorProcessing";
    internal const string CanIncludeInHistoryFormat = "CanIncludeInClipboardHistory";
    internal const string CanUploadToCloudFormat = "CanUploadToCloudClipboard";

    private readonly Dispatcher _dispatcher;
    private readonly Func<TimeSpan> _clearDelay;

    public WpfClipboardService()
        : this(
            Application.Current?.Dispatcher ?? Dispatcher.CurrentDispatcher,
            DefaultClearDelay)
    {
    }

    public WpfClipboardService(
        Dispatcher dispatcher,
        TimeSpan? clearDelay = null)
    {
        _dispatcher = dispatcher
            ?? throw new ArgumentNullException(nameof(dispatcher));

        var delay = clearDelay ?? DefaultClearDelay;
        if (delay < TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(clearDelay));
        }

        _clearDelay = () => delay;
    }

    /// <summary>Reads the delay at every copy, so a change in Settings applies to the next copy (HK-51).</summary>
    public WpfClipboardService(Dispatcher dispatcher, Func<TimeSpan> clearDelay)
    {
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
        _clearDelay = clearDelay ?? throw new ArgumentNullException(nameof(clearDelay));
    }

    public async Task CopySensitiveTextAsync(
        string text,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(text);

        // Clipboard access must happen on the WPF STA dispatcher.
        var sequenceNumber = await InvokeClipboardWithRetryAsync(
            () =>
            {
                WpfClipboard.SetDataObject(CreateSensitiveDataObject(text), copy: true);
                return GetClipboardSequenceNumber();
            },
            cancellationToken);

        // Schedule clipboard cleanup after successful copying.
        _ = ClearClipboardAfterDelayAsync(sequenceNumber, _clearDelay());
    }

    /// <summary>
    /// Executes a clipboard operation with retries when Windows
    /// reports that the clipboard is currently unavailable.
    /// </summary>
    private async Task<T> InvokeClipboardWithRetryAsync<T>(
        Func<T> operation,
        CancellationToken cancellationToken)
    {
        for (var attempt = 0; attempt < MaxClipboardAttempts; attempt++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            try
            {
                return await _dispatcher.InvokeAsync(
                    operation,
                    DispatcherPriority.Send,
                    cancellationToken).Task.ConfigureAwait(false);
            }
            catch (ExternalException ex)
                when (ex.ErrorCode == ClipboardBusyHResult)
            {
                if (attempt == MaxClipboardAttempts - 1)
                {
                    throw new InvalidOperationException(
                        "Windows clipboard is currently occupied " +
                        "by another application. Please try again.",
                        ex);
                }

                // Gradually increase the delay between attempts.
                var delayMilliseconds = Math.Min(
                    50 * (attempt + 1),
                    250);

                await Task.Delay(
                    TimeSpan.FromMilliseconds(delayMilliseconds),
                    cancellationToken).ConfigureAwait(false);
            }
        }

        throw new InvalidOperationException(
            "Unable to access the Windows clipboard.");
    }

    /// <summary>
    /// Clears the clipboard after the configured delay,
    /// but only if its contents have not changed.
    /// </summary>
    private async Task ClearClipboardAfterDelayAsync(
        uint expectedSequenceNumber,
        TimeSpan delay)
    {
        try
        {
            await Task.Delay(delay).ConfigureAwait(false);

            await InvokeClipboardWithRetryAsync(
                () =>
                {
                    // Do not remove content copied by another application.
                    if (GetClipboardSequenceNumber() == expectedSequenceNumber)
                    {
                        WpfClipboard.Clear();
                    }

                    return true;
                },
                CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception) when (
            _dispatcher.HasShutdownStarted ||
            _dispatcher.HasShutdownFinished)
        {
            // Application is shutting down.
        }
        catch (Exception)
        {
            // Clipboard cleanup is best-effort.
        }
    }

    /// <summary>The text plus the formats that keep it out of clipboard history and the cloud clipboard.</summary>
    internal static DataObject CreateSensitiveDataObject(string text)
    {
        var data = new DataObject();
        data.SetText(text, TextDataFormat.UnicodeText);

        // DWORD 0 = "no"; the monitor-exclusion format only needs to be present.
        data.SetData(CanIncludeInHistoryFormat, new MemoryStream(BitConverter.GetBytes(0)));
        data.SetData(CanUploadToCloudFormat, new MemoryStream(BitConverter.GetBytes(0)));
        data.SetData(ExcludeFromMonitorsFormat, new MemoryStream(BitConverter.GetBytes(0)));
        return data;
    }

    [DllImport("user32.dll", SetLastError = false)]
    private static extern uint GetClipboardSequenceNumber();
}
