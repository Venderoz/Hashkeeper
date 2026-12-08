using System.Text.Json.Nodes;

namespace Hashkeeper.Tray.Services.Entries;

/// <summary>The fields a user fills in for an entry (Quick Add, Vault Manager).</summary>
/// <param name="Name">Required, e.g. "Netflix".</param>
/// <param name="WebsiteUrl">Optional address of the site.</param>
/// <param name="Login">Optional user name or e-mail.</param>
/// <param name="Password">Optional password.</param>
/// <param name="Notes">Optional free text.</param>
public sealed record EntryDraft(
    string Name,
    string? WebsiteUrl = null,
    string? Login = null,
    string? Password = null,
    string? Notes = null);

/// <summary>A decrypted entry. Holds secrets: keep it only as long as a window shows or edits it.</summary>
/// <remarks>
/// <see cref="ExtraFields"/> keeps JSON properties this version does not know, so saving the entry
/// does not drop data written by a newer version (docs/crypto.md §7.1).
/// </remarks>
public sealed record VaultEntry(
    Guid Id,
    string Name,
    string? WebsiteUrl,
    string? Login,
    string? Password,
    string? Notes,
    long Version,
    DateTimeOffset UpdatedAt)
{
    internal JsonObject? ExtraFields { get; init; }
}

/// <summary>An entry without secrets, for lists and search results.</summary>
/// <param name="IsWeak">The password is short or uses few kinds of characters (local audit, HK-47).</param>
/// <param name="IsReused">Another entry has the same password (local audit, HK-47).</param>
public sealed record VaultEntrySummary(
    Guid Id,
    string Name,
    string? WebsiteUrl,
    DateTimeOffset UpdatedAt,
    bool HasPassword,
    bool IsWeak,
    bool IsReused);
