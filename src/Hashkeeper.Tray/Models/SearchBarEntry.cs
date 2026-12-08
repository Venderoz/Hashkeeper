namespace Hashkeeper.Tray.Models;

/// <summary>
/// Safe projection of a vault entry for the search results list.
/// It deliberately contains no login or password values.
/// </summary>
public sealed record SearchBarEntry(
    string Id,
    string Name,
    string? WebsiteUrl);
