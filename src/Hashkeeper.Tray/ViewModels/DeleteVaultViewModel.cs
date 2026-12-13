using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Hashkeeper.Tray.Services.Entries;
using Hashkeeper.Tray.Services.Vault;
using Microsoft.Data.Sqlite;

namespace Hashkeeper.Tray.ViewModels;

/// <summary>Deletes the local vault after the Master Password is entered again (HK-73).</summary>
public sealed partial class DeleteVaultViewModel : ObservableObject
{
    internal const string WrongPasswordMessage = "Wrong Master Password. Nothing was deleted.";

    private readonly IVaultSession _session;

    public DeleteVaultViewModel(IVaultSession session, IVaultEntryService entries)
    {
        _session = session;

        // The window opens only while the vault is unlocked; count the entries that will be lost.
        var count = session.IsUnlocked ? entries.List().Count : 0;
        Warning = count switch
        {
            0 => "This permanently deletes your vault. There is no undo.",
            1 => "This permanently deletes your vault and its 1 entry. There is no undo.",
            _ => $"This permanently deletes your vault and its {count} entries. There is no undo.",
        };
    }

    /// <summary>What will be lost, shown above the password field.</summary>
    public string Warning { get; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(DeleteCommand))]
    private string _password = "";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(DeleteCommand))]
    private bool _isBusy;

    [ObservableProperty]
    private string? _errorMessage;

    /// <summary>Raised on the UI thread once the vault is deleted.</summary>
    public event EventHandler? Completed;

    /// <summary>Raised when the password was rejected, so the view can clear and refocus its input.</summary>
    public event EventHandler? PasswordRejected;

    private bool CanDelete() => !IsBusy && Password.Length > 0;

    [RelayCommand(CanExecute = nameof(CanDelete))]
    private async Task DeleteAsync()
    {
        IsBusy = true;
        ErrorMessage = null;
        var password = Password;
        try
        {
            // Checking the password runs Argon2id; keep the window responsive.
            if (await Task.Run(() => _session.DeleteVault(password)))
            {
                Completed?.Invoke(this, EventArgs.Empty);
                return;
            }

            ErrorMessage = WrongPasswordMessage;
            Password = "";
            PasswordRejected?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException or SqliteException)
        {
            ErrorMessage = $"The vault could not be deleted: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }
}
