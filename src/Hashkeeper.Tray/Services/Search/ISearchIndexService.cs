using Hashkeeper.Tray.Models;

namespace Hashkeeper.Tray.Services.Search;

/// <summary>
/// Holds a searchable, in-memory projection of the currently unlocked local vault.
/// The index contains only entry IDs, names and website URLs; it never contains
/// login or password values.
/// </summary>
public interface ISearchIndexService
{
    /// <summary>
    /// Starts index construction when the vault is unlocked and no build is active.
    /// Safe to call repeatedly.
    /// </summary>
    void EnsureBuildStarted();

    /// <summary>Waits until the current unlocked vault has been indexed.</summary>
    Task EnsureReadyAsync(CancellationToken cancellationToken = default);

    /// <summary>Whether the ready index contains at least one active entry.</summary>
    bool HasEntries { get; }

    /// <summary>Returns a snapshot of entries matching name or website URL.</summary>
    IReadOnlyList<SearchBarEntry> Search(string? query);
}
