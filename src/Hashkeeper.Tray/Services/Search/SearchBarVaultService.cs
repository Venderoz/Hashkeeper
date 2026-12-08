using System.Security.Cryptography;
using Hashkeeper.Crypto;
using Hashkeeper.Tray.Models;
using Hashkeeper.Tray.Services.Storage;
using Hashkeeper.Tray.Services.Vault;

namespace Hashkeeper.Tray.Services.Search;

/// <summary>
/// Connects the SearchBar to the local SQLite vault and the in-memory search index.
/// No backend calls are made by this service.
/// </summary>
public sealed class SearchBarVaultService : ISearchBarVaultService
{
    private readonly ILocalVaultStore _store;
    private readonly IVaultSession _session;
    private readonly ISearchIndexService _searchIndex;

    public SearchBarVaultService(
        ILocalVaultStore store,
        IVaultSession session,
        ISearchIndexService searchIndex)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _session = session ?? throw new ArgumentNullException(nameof(session));
        _searchIndex = searchIndex ?? throw new ArgumentNullException(nameof(searchIndex));
    }

    public async Task<bool> HasEntriesAsync(CancellationToken cancellationToken = default)
    {
        await _searchIndex.EnsureReadyAsync(cancellationToken).ConfigureAwait(false);
        return _searchIndex.HasEntries;
    }

    public async Task<IReadOnlyList<SearchBarEntry>> SearchAsync(
        string? query,
        CancellationToken cancellationToken = default)
    {
        await _searchIndex.EnsureReadyAsync(cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        return _searchIndex.Search(query);
    }

    public Task<string?> GetLoginAsync(
        string entryId,
        CancellationToken cancellationToken = default) =>
        GetCredentialValueAsync(
            entryId,
            CredentialPayloadJson.LoginProperty,
            cancellationToken);

    public Task<string?> GetPasswordAsync(
        string entryId,
        CancellationToken cancellationToken = default) =>
        GetCredentialValueAsync(
            entryId,
            CredentialPayloadJson.PasswordProperty,
            cancellationToken);

    private async Task<string?> GetCredentialValueAsync(
        string entryId,
        string propertyName,
        CancellationToken cancellationToken)
    {
        if (!Guid.TryParseExact(entryId, "D", out var id) || id == Guid.Empty)
        {
            throw new ArgumentException("The entry ID is invalid.", nameof(entryId));
        }

        return await Task.Run(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (!_session.IsUnlocked)
            {
                throw new InvalidOperationException("The vault is locked.");
            }

            var storedEntry = _store.LoadEntry(id);
            if (storedEntry is null || storedEntry.IsDeleted)
            {
                return null;
            }

            byte[] plaintext = _session.WithVaultKey(vaultKey =>
                CredentialEncryptor.Decrypt(
                    storedEntry.EncryptedData,
                    vaultKey,
                    storedEntry.Id.ToString("D")));

            try
            {
                cancellationToken.ThrowIfCancellationRequested();

                if (!_session.IsUnlocked)
                {
                    throw new InvalidOperationException("The vault was locked during credential retrieval.");
                }

                // The selected value is returned only for the explicit copy action.
                // The decrypted byte buffer is always cleared after parsing.
                var value = CredentialPayloadJson.ReadOptionalStringProperty(
                    plaintext,
                    propertyName);

                if (!_session.IsUnlocked)
                {
                    throw new InvalidOperationException("The vault was locked during credential retrieval.");
                }

                return value;
            }
            finally
            {
                CryptographicOperations.ZeroMemory(plaintext);
            }
        }, cancellationToken).ConfigureAwait(false);
    }
}
