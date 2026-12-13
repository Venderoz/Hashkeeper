using System.IO;
using Hashkeeper.Tray.Services.Entries;
using Hashkeeper.Tray.ViewModels;

namespace Hashkeeper.Tray.Tests;

/// <summary>HK-73: deleting the vault from the tray, confirmed with the Master Password.</summary>
public sealed class DeleteVaultViewModelTests : IDisposable
{
    private const string Password = "correct horse battery";

    private readonly FakeVaultSession _session = FakeVaultSession.CreateUnlocked(Password);
    private readonly VaultEntryService _entries;

    public DeleteVaultViewModelTests()
    {
        _entries = new VaultEntryService(new FakeLocalVaultStore(), _session, TimeProvider.System);
    }

    public void Dispose() => _session.Dispose();

    [Fact]
    public void Warning_CountsTheEntriesThatWillBeLost()
    {
        Assert.Equal("This permanently deletes your vault. There is no undo.", new DeleteVaultViewModel(_session, _entries).Warning);

        _entries.Add(new EntryDraft("Netflix", null, null, "pw-netflix-1", null));
        Assert.Contains("its 1 entry.", new DeleteVaultViewModel(_session, _entries).Warning);

        _entries.Add(new EntryDraft("Bank", null, null, "pw-bank-1", null));
        Assert.Contains("its 2 entries.", new DeleteVaultViewModel(_session, _entries).Warning);
    }

    [Fact]
    public void DeleteCommand_NeedsAPassword()
    {
        var viewModel = new DeleteVaultViewModel(_session, _entries);
        Assert.False(viewModel.DeleteCommand.CanExecute(null));

        viewModel.Password = "x";

        Assert.True(viewModel.DeleteCommand.CanExecute(null));
    }

    [Fact]
    public async Task RightPassword_DeletesTheVaultAndCompletes()
    {
        var viewModel = new DeleteVaultViewModel(_session, _entries) { Password = Password };
        var completed = false;
        viewModel.Completed += (_, _) => completed = true;

        await viewModel.DeleteCommand.ExecuteAsync(null);

        Assert.True(completed);
        Assert.False(_session.VaultExists);
        Assert.False(_session.IsUnlocked);
    }

    [Fact]
    public async Task WrongPassword_KeepsTheVaultAndAsksAgain()
    {
        var viewModel = new DeleteVaultViewModel(_session, _entries) { Password = "wrong password!" };
        var rejected = false;
        viewModel.PasswordRejected += (_, _) => rejected = true;

        await viewModel.DeleteCommand.ExecuteAsync(null);

        Assert.True(rejected);
        Assert.Equal(DeleteVaultViewModel.WrongPasswordMessage, viewModel.ErrorMessage);
        Assert.Equal("", viewModel.Password);
        Assert.True(_session.VaultExists);
        Assert.True(_session.IsUnlocked);
    }

    [Fact]
    public async Task DiskError_IsShownAndNothingCompletes()
    {
        var viewModel = new DeleteVaultViewModel(_session, _entries) { Password = Password };
        _session.FailWith = new IOException("file in use");
        var completed = false;
        viewModel.Completed += (_, _) => completed = true;

        await viewModel.DeleteCommand.ExecuteAsync(null);

        Assert.False(completed);
        Assert.Contains("file in use", viewModel.ErrorMessage);
        Assert.False(viewModel.IsBusy);
    }
}
