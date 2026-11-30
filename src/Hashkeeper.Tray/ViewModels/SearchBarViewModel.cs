using CommunityToolkit.Mvvm.ComponentModel;

namespace Hashkeeper.Tray.ViewModels;

/// <summary>State of the search bar opened by the global hotkey (HK-19).</summary>
/// <remarks>Filtering entries by <see cref="Query"/> comes with HK-40.</remarks>
public sealed partial class SearchBarViewModel : ObservableObject
{
    [ObservableProperty]
    private string _query = "";

    /// <summary>Starts a new search; called each time the bar is shown.</summary>
    public void Reset() => Query = "";
}
