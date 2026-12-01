
using Hashkeeper.Tray.Models;

namespace Hashkeeper.Tray.Services.Search;

/// <summary>
/// Temporary implementation used until the real local vault
/// search service is implemented.
/// </summary>
public sealed class EmptySearchBarVaultService : ISearchBarVaultService
{
    public Task<bool> HasEntriesAsync(
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(false);
    }

    public Task<IReadOnlyList<SearchBarEntry>> SearchAsync(
        string? query,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        return Task.FromResult<IReadOnlyList<SearchBarEntry>>(
            Array.Empty<SearchBarEntry>());
    }

    public Task<string?> GetLoginAsync(
        string entryId,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult<string?>(null);
    }

    public Task<string?> GetPasswordAsync(
        string entryId,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult<string?>(null);
    }
}
