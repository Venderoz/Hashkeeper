using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Hashkeeper.Tray.Services.Vault;
using Microsoft.Data.Sqlite;

namespace Hashkeeper.Tray.ViewModels;

/// <summary>Changes the Master Password (HK-53): the current one, then the new one twice.</summary>
public sealed partial class ChangePasswordViewModel(IVaultSession session) : ObservableObject
{
    internal const string WrongPasswordMessage = "The current Master Password is wrong. Nothing was changed.";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ValidationMessage))]
    [NotifyCanExecuteChangedFor(nameof(ChangeCommand))]
    private string _currentPassword = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ValidationMessage))]
    [NotifyCanExecuteChangedFor(nameof(ChangeCommand))]
    private string _newPassword = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ValidationMessage))]
    [NotifyCanExecuteChangedFor(nameof(ChangeCommand))]
    private string _confirmation = "";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ChangeCommand))]
    private bool _isBusy;

    [ObservableProperty]
    private string? _errorMessage;

    /// <summary>Raised on the UI thread once the password is changed.</summary>
    public event EventHandler? Completed;

    /// <summary>Raised when the current password was wrong, so the view can clear and refocus that field.</summary>
    public event EventHandler? CurrentPasswordRejected;

    public int MinimumPasswordLength => IVaultSession.MinimumPasswordLength;

    /// <summary>What is still wrong with the new password, or <see langword="null"/> when it can be submitted.</summary>
    public string? ValidationMessage
    {
        get
        {
            if (NewPassword.Length == 0)
            {
                return null;
            }

            if (NewPassword.Length < MinimumPasswordLength)
            {
                return $"Use at least {MinimumPasswordLength} characters.";
            }

            if (NewPassword == CurrentPassword)
            {
                return "The new password is the same as the current one.";
            }

            if (Confirmation.Length > 0 && Confirmation != NewPassword)
            {
                return "The new passwords do not match.";
            }

            return null;
        }
    }

    private bool CanChange() =>
        !IsBusy && CurrentPassword.Length > 0 && NewPassword.Length > 0
        && ValidationMessage is null && Confirmation == NewPassword;

    [RelayCommand(CanExecute = nameof(CanChange))]
    private async Task ChangeAsync()
    {
        IsBusy = true;
        ErrorMessage = null;
        var current = CurrentPassword;
        var replacement = NewPassword;
        try
        {
            // Two Argon2id runs (check the old password, derive from the new one); keep the window responsive.
            if (await Task.Run(() => session.ChangeMasterPassword(current, replacement)))
            {
                Completed?.Invoke(this, EventArgs.Empty);
                return;
            }

            ErrorMessage = WrongPasswordMessage;
            CurrentPassword = "";
            CurrentPasswordRejected?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException or SqliteException)
        {
            ErrorMessage = $"The Master Password could not be changed: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }
}
