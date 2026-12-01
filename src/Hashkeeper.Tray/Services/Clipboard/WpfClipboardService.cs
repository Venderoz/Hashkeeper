
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Threading;
using WpfClipboard = System.Windows.Clipboard;

namespace Hashkeeper.Tray.Services.Clipboard;

/// <summary>
/// WPF clipboard implementation.
/// Clears copied text after 15 seconds, provided that
/// another application has not changed the clipboard.
/// </summary>
public sealed class WpfClipboardService : IClipboardService
{
    private static readonly TimeSpan DefaultClearDelay =
        TimeSpan.FromSeconds(15);

    private const int MaxClipboardAttempts = 10;

    private const int ClipboardBusyHResult =
        unchecked((int)0x800401D0);

    private readonly Dispatcher _dispatcher;
    private readonly TimeSpan _clearDelay;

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

        _clearDelay = clearDelay ?? DefaultClearDelay;

        if (_clearDelay < TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(clearDelay));
        }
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
                WpfClipboard.SetText(
                    text,
                    TextDataFormat.UnicodeText);

                return GetClipboardSequenceNumber();
            },
            cancellationToken);

        // Schedule clipboard cleanup after successful copying.
        _ = ClearClipboardAfterDelayAsync(sequenceNumber);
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
        uint expectedSequenceNumber)
    {
        try
        {
            await Task.Delay(_clearDelay).ConfigureAwait(false);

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

    [DllImport("user32.dll", SetLastError = false)]
    private static extern uint GetClipboardSequenceNumber();
}
