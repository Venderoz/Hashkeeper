using Hashkeeper.Tray.Models;

namespace Hashkeeper.Tray.Services.Search;

/// <summary>
/// Local-only access to the currently unlocked vault for the search popup.
/// Implementations must never call the backend or return credential values
/// as part of SearchAsync results.
/// </summary>
public interface ISearchBarVaultService
{
    /// <summary>Returns whether the unlocked local vault contains any entries.</summary>
    Task<bool> HasEntriesAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Searches locally, including the entry name, URL and login.
    /// Only safe display metadata (ID, name and URL) is returned.
    /// </summary>
    Task<IReadOnlyList<SearchBarEntry>> SearchAsync(
        string? query,
        CancellationToken cancellationToken = default);

    /// <summary>Gets one login on demand, only when the user clicks Copy.</summary>
    Task<string?> GetLoginAsync(
        string entryId,
        CancellationToken cancellationToken = default);

    /// <summary>Gets one password on demand, only when the user clicks Copy.</summary>
    Task<string?> GetPasswordAsync(
        string entryId,
        CancellationToken cancellationToken = default);
}
