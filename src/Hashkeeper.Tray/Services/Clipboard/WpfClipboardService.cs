using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Threading;
using WpfClipboard = System.Windows.Clipboard;

namespace Hashkeeper.Tray.Services.Clipboard;

/// <summary>
/// WPF clipboard implementation. It clears copied text after 15 seconds,
/// but only if the clipboard has not been changed since this service copied it.
/// All clipboard calls are marshalled to the WPF dispatcher (STA thread).
/// </summary>
public sealed class WpfClipboardService : IClipboardService
{
    private static readonly TimeSpan DefaultClearDelay = TimeSpan.FromSeconds(15);
    private readonly Dispatcher _dispatcher;
    private readonly TimeSpan _clearDelay;

    public WpfClipboardService()
        : this(Application.Current?.Dispatcher ?? Dispatcher.CurrentDispatcher, DefaultClearDelay)
    {
    }

    public WpfClipboardService(Dispatcher dispatcher, TimeSpan? clearDelay = null)
    {
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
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

        uint sequenceNumber = 0;
        var copied = false;

        // The clipboard may briefly be locked by another process. Retry a few times.
        for (var attempt = 0; attempt < 5; attempt++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            try
            {
                sequenceNumber = await _dispatcher.InvokeAsync(
                    () =>
                    {
                        WpfClipboard.SetText(text, TextDataFormat.UnicodeText);
                        return GetClipboardSequenceNumber();
                    },
                    DispatcherPriority.Send,
                    cancellationToken).Task.ConfigureAwait(false);

                copied = true;
                break;
            }
            catch (ExternalException) when (attempt < 4)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(60), cancellationToken)
                    .ConfigureAwait(false);
            }
        }

        if (!copied)
        {
            throw new InvalidOperationException("Nie udało się skopiować danych do schowka.");
        }

        // Fire-and-forget by design; errors during delayed cleanup must not crash the app.
        _ = ClearClipboardAfterDelayAsync(sequenceNumber);
    }

    private async Task ClearClipboardAfterDelayAsync(uint expectedSequenceNumber)
    {
        try
        {
            await Task.Delay(_clearDelay).ConfigureAwait(false);

            await _dispatcher.InvokeAsync(
                () =>
                {
                    // Do not erase content copied by the user or another application afterwards.
                    if (GetClipboardSequenceNumber() == expectedSequenceNumber)
                    {
                        WpfClipboard.Clear();
                    }
                },
                DispatcherPriority.Background).Task.ConfigureAwait(false);
        }
        catch (Exception) when (_dispatcher.HasShutdownStarted || _dispatcher.HasShutdownFinished)
        {
            // The application is exiting; there is no dispatcher left to clear the clipboard.
        }
        catch (ExternalException)
        {
            // Clipboard cleanup is best-effort if another process currently owns the clipboard.
        }
    }

    [DllImport("user32.dll", SetLastError = false)]
    private static extern uint GetClipboardSequenceNumber();
}
