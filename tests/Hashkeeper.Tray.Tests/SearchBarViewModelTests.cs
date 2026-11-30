using Hashkeeper.Tray.ViewModels;

namespace Hashkeeper.Tray.Tests;

public class SearchBarViewModelTests
{
    [Fact]
    public void Query_StartsEmpty()
    {
        Assert.Equal("", new SearchBarViewModel().Query);
    }

    [Fact]
    public void Reset_ClearsQueryAndNotifies()
    {
        var viewModel = new SearchBarViewModel { Query = "net" };
        var changed = new List<string?>();
        viewModel.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        viewModel.Reset();

        Assert.Equal("", viewModel.Query);
        Assert.Contains(nameof(SearchBarViewModel.Query), changed);
    }
}
