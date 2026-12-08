using System;
using System.Linq;
using System.Threading.Tasks;
using Hashkeeper.Tray.Models;
using Xunit;
using Hashkeeper.Tray.ViewModels;
using Hashkeeper.Tray.Tests;

namespace Hashkeeper.Tray.Tests.Search;

public sealed class SearchBarViewModelTests
{
    [Fact]
    public async Task InitializeLoadsEntriesAndInitialSearchResults()
    {
        var entry = CreateEntry("Netflix", "https://netflix.com");
        var vault = new FakeSearchBarVaultService
        {
            HasEntries = true,
            Entries = [entry]
        };
        var clipboard = new FakeClipboardService();
        using var sut = new SearchBarViewModel(vault, clipboard, new FakeEntryWindowService());

        await sut.InitializeAsync();

        Assert.True(sut.HasEntries);
        Assert.True(sut.HasSearchResults);
        Assert.False(sut.IsBusy);
        Assert.Single(sut.FilteredEntries);
        Assert.Equal("Netflix", sut.FilteredEntries[0].Name);
        Assert.Null(sut.ErrorMessage);
    }

    [Fact]
    public async Task InitializeShowsEmptyStateWhenVaultHasNoEntries()
    {
        var vault = new FakeSearchBarVaultService
        {
            HasEntries = false,
            Entries = Array.Empty<SearchBarEntry>()
        };
        using var sut = new SearchBarViewModel(vault, new FakeClipboardService(), new FakeEntryWindowService());

        await sut.InitializeAsync();

        Assert.False(sut.HasEntries);
        Assert.False(sut.HasSearchResults);
        Assert.Empty(sut.FilteredEntries);
    }

    [Fact]
    public async Task SearchTextFiltersResultsAfterDebounce()
    {
        var netflix = CreateEntry("Netflix", "https://netflix.com");
        var github = CreateEntry("GitHub", "https://github.com");
        var vault = new FakeSearchBarVaultService
        {
            Entries = [netflix, github]
        };
        using var sut = new SearchBarViewModel(vault, new FakeClipboardService(), new FakeEntryWindowService());

        await sut.InitializeAsync();
        sut.SearchText = "GITHUB.COM";

        await WaitUntilAsync(
            () => sut.FilteredEntries.Count == 1 &&
                  sut.FilteredEntries[0].Id == github.Id,
            TimeSpan.FromSeconds(3));

        Assert.True(sut.HasSearchResults);
        Assert.Equal("GITHUB.COM", vault.SearchQueries.Last());
    }

    [Fact]
    public async Task CopyLoginCommandRequestsLoginAndCopiesIt()
    {
        var entry = CreateEntry("GitHub", "https://github.com");
        var vault = new FakeSearchBarVaultService
        {
            Entries = [entry],
            LoginValue = "developer@example.test"
        };
        var clipboard = new FakeClipboardService();
        using var sut = new SearchBarViewModel(vault, clipboard, new FakeEntryWindowService());
        await sut.InitializeAsync();

        await sut.CopyLoginCommand.ExecuteAsync(entry);

        Assert.Equal(1, vault.GetLoginCalls);
        Assert.Equal(0, vault.GetPasswordCalls);
        Assert.Equal("developer@example.test", clipboard.LastCopiedText);
        Assert.Equal(1, clipboard.CopyCalls);
        Assert.Contains("Login copied", sut.StatusMessage);
        Assert.Null(sut.ErrorMessage);
    }

    [Fact]
    public async Task CopyPasswordCommandRequestsPasswordAndCopiesIt()
    {
        var entry = CreateEntry("GitHub", "https://github.com");
        var vault = new FakeSearchBarVaultService
        {
            Entries = [entry],
            PasswordValue = "Demo-Password-123!"
        };
        var clipboard = new FakeClipboardService();
        using var sut = new SearchBarViewModel(vault, clipboard, new FakeEntryWindowService());
        await sut.InitializeAsync();

        await sut.CopyPasswordCommand.ExecuteAsync(entry);

        Assert.Equal(0, vault.GetLoginCalls);
        Assert.Equal(1, vault.GetPasswordCalls);
        Assert.Equal("Demo-Password-123!", clipboard.LastCopiedText);
        Assert.Equal(1, clipboard.CopyCalls);
        Assert.Contains("Password copied", sut.StatusMessage);
        Assert.Null(sut.ErrorMessage);
    }

    [Fact]
    public async Task DoesNotCopyWhenRequestedCredentialIsEmpty()
    {
        var entry = CreateEntry("GitHub", "https://github.com");
        var vault = new FakeSearchBarVaultService
        {
            Entries = [entry],
            PasswordValue = null
        };
        var clipboard = new FakeClipboardService();
        using var sut = new SearchBarViewModel(vault, clipboard, new FakeEntryWindowService());
        await sut.InitializeAsync();

        await sut.CopyPasswordCommand.ExecuteAsync(entry);

        Assert.Equal(0, clipboard.CopyCalls);
        Assert.Equal("This entry has no password.", sut.StatusMessage);
    }

    [Fact]
    public async Task ShowsErrorWhenClipboardCopyFails()
    {
        var entry = CreateEntry("GitHub", "https://github.com");
        var vault = new FakeSearchBarVaultService { Entries = [entry] };
        var clipboard = new FakeClipboardService
        {
            ExceptionToThrow = new InvalidOperationException("Clipboard busy.")
        };
        using var sut = new SearchBarViewModel(vault, clipboard, new FakeEntryWindowService());
        await sut.InitializeAsync();

        await sut.CopyPasswordCommand.ExecuteAsync(entry);

        Assert.Contains("The password could not be copied", sut.ErrorMessage);
        Assert.Null(sut.StatusMessage);
    }

    [Fact]
    public async Task ShowsErrorWhenInitialVaultReadFails()
    {
        var vault = new FakeSearchBarVaultService
        {
            HasEntriesException = new InvalidOperationException("Vault unavailable.")
        };
        using var sut = new SearchBarViewModel(vault, new FakeClipboardService(), new FakeEntryWindowService());

        await sut.InitializeAsync();

        Assert.Equal(
            "The entries could not be read from the vault.",
            sut.ErrorMessage);
        Assert.Empty(sut.FilteredEntries);
        Assert.False(sut.HasSearchResults);
    }

    [Fact]
    public async Task DisposeClearsDisplayedEntriesAndRejectsFurtherInitialization()
    {
        var entry = CreateEntry("Netflix", "https://netflix.com");
        var vault = new FakeSearchBarVaultService { Entries = [entry] };
        var sut = new SearchBarViewModel(vault, new FakeClipboardService(), new FakeEntryWindowService());
        await sut.InitializeAsync();

        sut.Dispose();

        Assert.Empty(sut.FilteredEntries);
        Assert.False(sut.HasEntries);
        Assert.False(sut.HasSearchResults);
        await Assert.ThrowsAsync<ObjectDisposedException>(() => sut.InitializeAsync());
    }

    private static SearchBarEntry CreateEntry(string name, string? url) =>
        new(Guid.NewGuid().ToString("D"), name, url);

    private static async Task WaitUntilAsync(
        Func<bool> condition,
        TimeSpan timeout)
    {
        var start = DateTime.UtcNow;
        while (!condition())
        {
            if (DateTime.UtcNow - start > timeout)
            {
                throw new TimeoutException("The expected asynchronous condition was not reached.");
            }

            await Task.Delay(20);
        }
    }
}
