using Hashkeeper.Tray.Models;
using Hashkeeper.Tray.ViewModels;

namespace Hashkeeper.Tray.Tests.Search;

/// <summary>Keyboard and navigation behaviour of the search bar (HK-40, HK-41).</summary>
public sealed class SearchBarKeyboardTests
{
    private static readonly SearchBarEntry Netflix = new(Guid.NewGuid().ToString("D"), "Netflix", "https://netflix.com");
    private static readonly SearchBarEntry GitHub = new(Guid.NewGuid().ToString("D"), "GitHub", "https://github.com");

    private readonly FakeSearchBarVaultService _vault = new() { Entries = [Netflix, GitHub], PasswordValue = "pw-123", LoginValue = "user" };
    private readonly FakeClipboardService _clipboard = new();
    private readonly FakeEntryWindowService _windows = new();

    [Fact]
    public async Task FirstResultIsSelectedAfterLoading()
    {
        using var sut = await NewViewModelAsync();

        Assert.Same(Netflix, sut.SelectedEntry);
    }

    [Fact]
    public async Task MoveSelection_StaysWithinTheResults()
    {
        using var sut = await NewViewModelAsync();

        sut.MoveSelection(1);
        Assert.Same(GitHub, sut.SelectedEntry);
        sut.MoveSelection(1);
        Assert.Same(GitHub, sut.SelectedEntry);
        sut.MoveSelection(-5);
        Assert.Same(Netflix, sut.SelectedEntry);
    }

    [Fact]
    public async Task CopySelected_Password_CopiesAndRequestsClose()
    {
        using var sut = await NewViewModelAsync();
        var closed = 0;
        sut.CloseRequested += (_, _) => closed++;
        sut.MoveSelection(1);

        await sut.CopySelectedAsync(password: true);

        Assert.Equal("pw-123", _clipboard.LastCopiedText);
        Assert.Equal(1, closed);
    }

    [Fact]
    public async Task CopySelected_Login_CopiesTheLogin()
    {
        using var sut = await NewViewModelAsync();

        await sut.CopySelectedAsync(password: false);

        Assert.Equal("user", _clipboard.LastCopiedText);
    }

    [Fact]
    public async Task CopySelected_WhenCopyFails_KeepsTheBarOpen()
    {
        _clipboard.ExceptionToThrow = new InvalidOperationException("boom");
        using var sut = await NewViewModelAsync();
        var closed = 0;
        sut.CloseRequested += (_, _) => closed++;

        await sut.CopySelectedAsync(password: true);

        Assert.Equal(0, closed);
        Assert.NotNull(sut.ErrorMessage);
    }

    [Fact]
    public async Task AddNew_OpensQuickAddWithTheTypedNameAndCloses()
    {
        using var sut = await NewViewModelAsync();
        var closed = 0;
        sut.CloseRequested += (_, _) => closed++;
        sut.SearchText = "  Spotify ";

        sut.AddNewCommand.Execute(null);

        Assert.Equal(["Spotify"], _windows.QuickAddNames);
        Assert.Equal(1, closed);
        Assert.Equal("Add “Spotify” as a new entry", sut.AddNewText);
    }

    [Fact]
    public async Task Edit_OpensTheEntryInTheVaultManagerAndCloses()
    {
        using var sut = await NewViewModelAsync();
        var closed = 0;
        sut.CloseRequested += (_, _) => closed++;

        sut.EditCommand.Execute(GitHub);

        Assert.Equal([Guid.Parse(GitHub.Id)], _windows.VaultManagerEntries);
        Assert.Equal(1, closed);
    }

    [Fact]
    public async Task InitializeAgain_PicksUpEntriesAddedMeanwhile()
    {
        using var sut = await NewViewModelAsync();
        var spotify = new SearchBarEntry(Guid.NewGuid().ToString("D"), "Spotify", null);
        _vault.Entries = [Netflix, GitHub, spotify];

        await sut.InitializeAsync();

        Assert.Equal(3, sut.FilteredEntries.Count);
    }

    private async Task<SearchBarViewModel> NewViewModelAsync()
    {
        var sut = new SearchBarViewModel(_vault, _clipboard, _windows);
        await sut.InitializeAsync();
        return sut;
    }
}
