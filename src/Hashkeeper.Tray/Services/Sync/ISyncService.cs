namespace Hashkeeper.Tray.Services.Sync;

/// <summary>Outcome of one sync run, shown to the user as is.</summary>
public sealed record SyncResult(bool Succeeded, string Message);

/// <summary>
/// Synchronizes the local vault with the backend (sync mode, opt-in). The UI only talks to this interface:
/// the "Sync now" menu item and the Settings button call <see cref="SyncNowAsync"/> and show its message.
/// </summary>
/// <remarks>
/// Until the backend and the sync client exist, <see cref="UnavailableSyncService"/> is registered; replacing it
/// in <c>ServiceCollectionExtensions</c> with the real client is the only change the UI needs.
/// </remarks>
public interface ISyncService
{
    /// <summary>Whether sync can run on this device (implemented, and set up by the user).</summary>
    bool IsAvailable { get; }

    /// <summary>One line for Settings, e.g. "Last synced 12:04" or why sync is off.</summary>
    string StatusText { get; }

    /// <summary>Raised when <see cref="StatusText"/> or <see cref="IsAvailable"/> changes.</summary>
    event EventHandler? StatusChanged;

    /// <summary>Pushes local changes and pulls remote ones. Never throws for expected failures (offline, server error).</summary>
    Task<SyncResult> SyncNowAsync(CancellationToken cancellationToken = default);
}

/// <summary>Placeholder until cloud sync is implemented: the buttons are there and say so.</summary>
public sealed class UnavailableSyncService : ISyncService
{
    internal const string NotAvailableMessage = "Cloud sync is coming soon. This button will start it once the server part is ready.";

    public bool IsAvailable => false;

    public string StatusText => "Cloud sync is not available yet. Your vault stays on this computer.";

    // Never raised: nothing changes until the real service replaces this one.
    public event EventHandler? StatusChanged
    {
        add { }
        remove { }
    }

    public Task<SyncResult> SyncNowAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(new SyncResult(false, NotAvailableMessage));
}
