using Hashkeeper.Tray.Models;

namespace Hashkeeper.Tray.Services.Search;

/// <summary>
/// Local-only access to the currently unlocked vault for the search popup.
/// Search results contain only ID, name and website URL. Login and password
/// values are decrypted only after an explicit copy command.
/// </summary>
public interface ISearchBarVaultService
{
    /// <summary>Returns whether the unlocked local vault contains any active entries.</summary>
    Task<bool> HasEntriesAsync(CancellationToken cancellationToken = default);

    /// <summary>Searches the in-memory index by entry name and website URL.</summary>
    Task<IReadOnlyList<SearchBarEntry>> SearchAsync(
        string? query,
        CancellationToken cancellationToken = default);

    /// <summary>Gets one login on demand, only when the user clicks Copy.</summary>
    Task<string?> GetLoginAsync(string entryId, CancellationToken cancellationToken = default);

    /// <summary>Gets one password on demand, only when the user clicks Copy.</summary>
    Task<string?> GetPasswordAsync(string entryId, CancellationToken cancellationToken = default);
}
