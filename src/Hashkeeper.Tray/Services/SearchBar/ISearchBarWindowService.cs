namespace Hashkeeper.Tray.Services.SearchBar;

/// <summary>Shows and hides the search bar window.</summary>
/// <remarks>Keeps callers free of WPF window types, so they can be unit-tested.</remarks>
public interface ISearchBarWindowService
{
    /// <summary>Shows the search bar with an empty, focused field, or hides it if it is visible.</summary>
    void Toggle();
}
