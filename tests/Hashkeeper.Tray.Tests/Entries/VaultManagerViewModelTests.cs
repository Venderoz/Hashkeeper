using Hashkeeper.Tray.Services.Entries;
using Hashkeeper.Tray.Services.Passwords;
using Hashkeeper.Tray.ViewModels;

namespace Hashkeeper.Tray.Tests.Entries;

public sealed class VaultManagerViewModelTests : IDisposable
{
    private readonly FakeVaultSession _session = FakeVaultSession.CreateUnlocked();
    private readonly VaultEntryService _entries;
    private readonly FakeClipboardService _clipboard = new();
    private readonly FakeEntryWindowService _windows = new();
    private readonly VaultManagerViewModel _sut;
    private readonly VaultEntry _netflix;
    private readonly VaultEntry _github;
    private readonly VaultEntry _bank;

    public VaultManagerViewModelTests()
    {
        _entries = new VaultEntryService(new FakeLocalVaultStore(), _session);
        _netflix = _entries.Add(new EntryDraft("Netflix", "https://netflix.com", "user", "short"));
        _github = _entries.Add(new EntryDraft("GitHub", "https://github.com", "dev", "Shared-Passw0rd!"));
        _bank = _entries.Add(new EntryDraft("Bank", null, "me", "Shared-Passw0rd!"));
        _sut = new VaultManagerViewModel(_entries, _clipboard, new PasswordGenerator(), _windows);
    }

    public void Dispose()
    {
        _sut.Dispose();
        _session.Dispose();
    }

    [Fact]
    public async Task Load_ListsEntriesWithAuditCountsAndSelectsTheFirst()
    {
        await _sut.LoadAsync();

        Assert.Equal(["Bank", "GitHub", "Netflix"], _sut.Items.Select(i => i.Name));
        Assert.Equal((3, 1, 2), (_sut.AllCount, _sut.WeakCount, _sut.ReusedCount));
        Assert.Equal(_bank.Id, _sut.SelectedItem?.Id);
    }

    [Fact]
    public async Task Load_WithAnEntryId_SelectsIt()
    {
        await _sut.LoadAsync(_netflix.Id);
        await WaitForDetailAsync("Netflix");

        Assert.Equal(_netflix.Id, _sut.SelectedItem?.Id);
        Assert.Equal(("user", "short"), (_sut.EditLogin, _sut.EditPassword));
    }

    [Theory]
    [InlineData(EntryFilter.Weak, new[] { "Netflix" })]
    [InlineData(EntryFilter.Reused, new[] { "Bank", "GitHub" })]
    [InlineData(EntryFilter.All, new[] { "Bank", "GitHub", "Netflix" })]
    public async Task Filter_ShowsOnlyMatchingEntries(EntryFilter filter, string[] expected)
    {
        await _sut.LoadAsync();

        _sut.Filter = filter;

        Assert.Equal(expected, _sut.Items.Select(i => i.Name));
    }

    [Fact]
    public async Task Search_FiltersByNameOrUrl()
    {
        await _sut.LoadAsync();

        _sut.SearchText = "hub";

        Assert.Equal(["GitHub"], _sut.Items.Select(i => i.Name));
    }

    [Fact]
    public async Task Edit_MarksDirtyAndSaveUpdatesTheEntry()
    {
        await _sut.LoadAsync(_netflix.Id);
        await WaitForDetailAsync("Netflix");
        Assert.False(_sut.IsDirty);

        _sut.EditPassword = "Brand-new-Passw0rd!";
        Assert.True(_sut.IsDirty);
        Assert.True(_sut.SaveCommand.CanExecute(null));

        await _sut.SaveCommand.ExecuteAsync(null);

        Assert.Equal("Brand-new-Passw0rd!", _entries.Get(_netflix.Id)!.Password);
        Assert.False(_sut.IsDirty);
        Assert.Equal("Saved.", _sut.StatusMessage);
    }

    [Fact]
    public async Task Save_IsDisabledWithoutAName()
    {
        await _sut.LoadAsync(_netflix.Id);
        await WaitForDetailAsync("Netflix");

        _sut.EditName = " ";

        Assert.False(_sut.SaveCommand.CanExecute(null));
    }

    [Fact]
    public async Task Delete_AsksFirstAndThenDeletes()
    {
        await _sut.LoadAsync(_netflix.Id);
        await WaitForDetailAsync("Netflix");

        _sut.DeleteCommand.Execute(null);
        Assert.True(_sut.IsConfirmingDelete);
        Assert.NotNull(_entries.Get(_netflix.Id));

        await _sut.ConfirmDeleteCommand.ExecuteAsync(null);

        Assert.Null(_entries.Get(_netflix.Id));
        Assert.False(_sut.IsConfirmingDelete);
    }

    [Fact]
    public async Task CancelDelete_KeepsTheEntry()
    {
        await _sut.LoadAsync(_netflix.Id);
        await WaitForDetailAsync("Netflix");

        _sut.DeleteCommand.Execute(null);
        _sut.CancelDeleteCommand.Execute(null);

        Assert.False(_sut.IsConfirmingDelete);
        Assert.NotNull(_entries.Get(_netflix.Id));
    }

    [Fact]
    public async Task CopyCommands_CopyLoginAndPassword()
    {
        await _sut.LoadAsync(_github.Id);
        await WaitForDetailAsync("GitHub");

        await _sut.CopyLoginCommand.ExecuteAsync(null);
        Assert.Equal("dev", _clipboard.LastCopiedText);

        await _sut.CopyPasswordCommand.ExecuteAsync(null);
        Assert.Equal("Shared-Passw0rd!", _clipboard.LastCopiedText);
    }

    [Fact]
    public async Task GeneratePassword_ReplacesThePasswordWithAStrongOne()
    {
        await _sut.LoadAsync(_netflix.Id);
        await WaitForDetailAsync("Netflix");
        var replaced = 0;
        _sut.PasswordReplaced += (_, _) => replaced++;

        _sut.GeneratePasswordCommand.Execute(null);

        Assert.False(PasswordAudit.IsWeak(_sut.EditPassword));
        Assert.True(_sut.IsDirty);
        Assert.Equal(1, replaced);
    }

    [Fact]
    public async Task EntryAddedElsewhere_ReloadsTheList()
    {
        await _sut.LoadAsync();

        _entries.Add(new EntryDraft("Spotify", Password: "Unique-Passw0rd!"));
        await WaitUntilAsync(() => _sut.Items.Count == 4);

        Assert.Contains(_sut.Items, i => i.Name == "Spotify");
    }

    [Fact]
    public void NewEntry_OpensQuickAdd()
    {
        _sut.NewEntryCommand.Execute(null);

        Assert.Single(_windows.QuickAddNames);
    }

    private Task WaitForDetailAsync(string name) => WaitUntilAsync(() => _sut.EditName == name);

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        for (var i = 0; i < 200 && !condition(); i++)
        {
            await Task.Delay(10);
        }

        Assert.True(condition());
    }
}
