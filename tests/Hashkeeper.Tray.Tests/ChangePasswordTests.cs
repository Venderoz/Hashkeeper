using System.IO;
using Hashkeeper.Tray.Services.Entries;
using Hashkeeper.Tray.Services.Storage;
using Hashkeeper.Tray.Services.Vault;
using Hashkeeper.Tray.ViewModels;

namespace Hashkeeper.Tray.Tests;

/// <summary>HK-53: changing the Master Password re-wraps the same Vault Key (docs/crypto.md §10).</summary>
public sealed class ChangePasswordTests : IDisposable
{
    private const string OldPassword = "correct horse battery";
    private const string NewPassword = "a brand new passphrase";

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "hashkeeper-tests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    // ---- session, on a real vault file ----

    [Fact]
    public void Change_KeepsEntriesReadable_AndOnlyTheNewPasswordUnlocks()
    {
        var store = new LocalVaultStore(Path.Combine(_directory, "vault.db"));
        var session = new VaultSession(store);
        session.CreateVault(OldPassword);
        var entries = new VaultEntryService(store, session, TimeProvider.System);
        var id = entries.Add(new EntryDraft("Netflix", null, "user", "pw-netflix-123", null)).Id;
        var saltBefore = store.LoadMetadata()!.KdfSalt;

        Assert.True(session.ChangeMasterPassword(OldPassword, NewPassword));

        Assert.True(session.IsUnlocked);
        Assert.NotEqual(saltBefore, store.LoadMetadata()!.KdfSalt);

        var restarted = new VaultSession(store);
        Assert.False(restarted.TryUnlock(OldPassword));
        Assert.True(restarted.TryUnlock(NewPassword));
        Assert.Equal("pw-netflix-123", new VaultEntryService(store, restarted, TimeProvider.System).Get(id)!.Password);
    }

    [Fact]
    public void Change_WithWrongCurrentPassword_ChangesNothing()
    {
        var store = new LocalVaultStore(Path.Combine(_directory, "vault.db"));
        var session = new VaultSession(store);
        session.CreateVault(OldPassword);
        var before = store.LoadMetadata()!;

        Assert.False(session.ChangeMasterPassword("not the password", NewPassword));

        Assert.Equal(before.KdfSalt, store.LoadMetadata()!.KdfSalt);
        Assert.True(new VaultSession(store).TryUnlock(OldPassword));
    }

    [Fact]
    public void Change_ToAShortPassword_Throws()
    {
        var session = new VaultSession(new LocalVaultStore(Path.Combine(_directory, "vault.db")));
        session.CreateVault(OldPassword);

        Assert.Throws<ArgumentException>(() => session.ChangeMasterPassword(OldPassword, "short"));
    }

    // ---- view model ----

    [Fact]
    public void Validation_GuidesTheInput()
    {
        var viewModel = new ChangePasswordViewModel(FakeVaultSession.CreateUnlocked(OldPassword)) { CurrentPassword = OldPassword };

        viewModel.NewPassword = "short";
        Assert.Equal("Use at least 12 characters.", viewModel.ValidationMessage);

        viewModel.NewPassword = OldPassword;
        Assert.Equal("The new password is the same as the current one.", viewModel.ValidationMessage);

        viewModel.NewPassword = NewPassword;
        viewModel.Confirmation = "something else entirely";
        Assert.Equal("The new passwords do not match.", viewModel.ValidationMessage);
        Assert.False(viewModel.ChangeCommand.CanExecute(null));

        viewModel.Confirmation = NewPassword;
        Assert.Null(viewModel.ValidationMessage);
        Assert.True(viewModel.ChangeCommand.CanExecute(null));
    }

    [Fact]
    public async Task Change_Succeeds_AndCompletes()
    {
        using var session = FakeVaultSession.CreateUnlocked(OldPassword);
        var viewModel = new ChangePasswordViewModel(session)
        {
            CurrentPassword = OldPassword,
            NewPassword = NewPassword,
            Confirmation = NewPassword,
        };
        var completed = false;
        viewModel.Completed += (_, _) => completed = true;

        await viewModel.ChangeCommand.ExecuteAsync(null);

        Assert.True(completed);
        session.Lock();
        Assert.True(session.TryUnlock(NewPassword));
    }

    [Fact]
    public async Task WrongCurrentPassword_ClearsItAndAsksAgain()
    {
        using var session = FakeVaultSession.CreateUnlocked(OldPassword);
        var viewModel = new ChangePasswordViewModel(session)
        {
            CurrentPassword = "not the password",
            NewPassword = NewPassword,
            Confirmation = NewPassword,
        };
        var rejected = false;
        viewModel.CurrentPasswordRejected += (_, _) => rejected = true;

        await viewModel.ChangeCommand.ExecuteAsync(null);

        Assert.True(rejected);
        Assert.Equal(ChangePasswordViewModel.WrongPasswordMessage, viewModel.ErrorMessage);
        Assert.Equal("", viewModel.CurrentPassword);
    }
}
