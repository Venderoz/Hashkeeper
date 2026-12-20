using Hashkeeper.Tray.Services.Entries;
using Hashkeeper.Tray.Services.Passwords;
using Hashkeeper.Tray.ViewModels;

namespace Hashkeeper.Tray.Tests;

/// <summary>The gear buttons in the Vault Manager and the search bar open Settings (HK-51).</summary>
public sealed class GearButtonTests : IDisposable
{
    private readonly FakeVaultSession _session = FakeVaultSession.CreateUnlocked();
    private readonly FakeSettingsWindowService _settingsWindow = new();

    public void Dispose() => _session.Dispose();

    [Fact]
    public void VaultManagerGear_OpensSettings()
    {
        var entries = new VaultEntryService(new FakeLocalVaultStore(), _session, TimeProvider.System);
        using var viewModel = new VaultManagerViewModel(entries, new FakeClipboardService(), new PasswordGenerator(), new FakeEntryWindowService(), _settingsWindow);

        viewModel.OpenSettingsCommand.Execute(null);

        Assert.Equal(1, _settingsWindow.ShowCalls);
    }

    [Fact]
    public void SearchBarGear_HidesTheBarAndOpensSettings()
    {
        using var viewModel = new SearchBarViewModel(new FakeSearchBarVaultService(), new FakeClipboardService(), new FakeEntryWindowService(), _settingsWindow);
        var closed = false;
        viewModel.CloseRequested += (_, _) => closed = true;

        viewModel.OpenSettingsCommand.Execute(null);

        Assert.True(closed);
        Assert.Equal(1, _settingsWindow.ShowCalls);
    }
}
