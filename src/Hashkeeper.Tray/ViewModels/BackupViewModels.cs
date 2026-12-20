using System.Globalization;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Hashkeeper.Tray.Services.ExportImport;
using Microsoft.Data.Sqlite;

namespace Hashkeeper.Tray.ViewModels;

/// <summary>Exports all entries to a file protected with a password the user chooses (HK-52).</summary>
public sealed partial class ExportViewModel(IVaultBackupService backup, IFileDialogService dialogs, TimeProvider timeProvider) : ObservableObject
{
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ExportCommand))]
    private string _filePath = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ValidationMessage))]
    [NotifyCanExecuteChangedFor(nameof(ExportCommand))]
    private string _password = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ValidationMessage))]
    [NotifyCanExecuteChangedFor(nameof(ExportCommand))]
    private string _confirmation = "";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ExportCommand))]
    private bool _isBusy;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ExportCommand))]
    [NotifyPropertyChangedFor(nameof(CloseText))]
    private bool _isDone;

    [ObservableProperty]
    private string? _errorMessage;

    [ObservableProperty]
    private string? _resultMessage;

    /// <summary>"Cancel" before the export, "Close" after it.</summary>
    public string CloseText => IsDone ? "Close" : "Cancel";

    public string? ValidationMessage
    {
        get
        {
            if (Password.Length > 0 && Password.Length < VaultBackupService.MinimumPasswordLength)
            {
                return $"Use at least {VaultBackupService.MinimumPasswordLength} characters.";
            }

            if (Confirmation.Length > 0 && Confirmation != Password)
            {
                return "The passwords do not match.";
            }

            return null;
        }
    }

    [RelayCommand]
    private void ChooseFile()
    {
        var name = $"hashkeeper-export-{timeProvider.GetLocalNow():yyyy-MM-dd}{IVaultBackupService.FileExtension}";
        if (dialogs.PickExportFile(name) is { } path)
        {
            FilePath = path;
        }
    }

    private bool CanExport() =>
        !IsBusy && !IsDone && FilePath.Length > 0
        && Password.Length >= VaultBackupService.MinimumPasswordLength && Confirmation == Password;

    [RelayCommand(CanExecute = nameof(CanExport))]
    private async Task ExportAsync()
    {
        IsBusy = true;
        ErrorMessage = null;
        var path = FilePath;
        var password = Password;
        try
        {
            // Argon2id runs here; keep the window responsive.
            var count = await Task.Run(() => backup.Export(path, password));
            ResultMessage = count == 1
                ? $"Exported 1 entry to {Path.GetFileName(path)}."
                : string.Create(CultureInfo.InvariantCulture, $"Exported {count} entries to {Path.GetFileName(path)}.");
            IsDone = true;
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException or SqliteException)
        {
            ErrorMessage = $"The export failed: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }
}

/// <summary>Adds the entries of an export file to the vault (HK-52).</summary>
public sealed partial class ImportViewModel(IVaultBackupService backup, IFileDialogService dialogs) : ObservableObject
{
    internal const string WrongPasswordMessage = "Wrong export password, or the file was changed. Nothing was imported.";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ImportCommand))]
    private string _filePath = "";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ImportCommand))]
    private string _password = "";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ImportCommand))]
    private bool _isBusy;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ImportCommand))]
    [NotifyPropertyChangedFor(nameof(CloseText))]
    private bool _isDone;

    [ObservableProperty]
    private string? _errorMessage;

    [ObservableProperty]
    private string? _resultMessage;

    /// <summary>Raised when the password was rejected, so the view can clear and refocus its input.</summary>
    public event EventHandler? PasswordRejected;

    public string CloseText => IsDone ? "Close" : "Cancel";

    [RelayCommand]
    private void ChooseFile()
    {
        if (dialogs.PickImportFile() is { } path)
        {
            FilePath = path;
        }
    }

    private bool CanImport() => !IsBusy && !IsDone && FilePath.Length > 0 && Password.Length > 0;

    [RelayCommand(CanExecute = nameof(CanImport))]
    private async Task ImportAsync()
    {
        IsBusy = true;
        ErrorMessage = null;
        var path = FilePath;
        var password = Password;
        try
        {
            var result = await Task.Run(() => backup.Import(path, password));
            if (!result.PasswordAccepted)
            {
                ErrorMessage = WrongPasswordMessage;
                Password = "";
                PasswordRejected?.Invoke(this, EventArgs.Empty);
                return;
            }

            var added = result.Added == 1 ? "1 entry" : $"{result.Added} entries";
            ResultMessage = result.Skipped == 0
                ? $"Imported {added}."
                : $"Imported {added}; skipped {result.Skipped} already in the vault.";
            IsDone = true;
        }
        catch (Exception ex) when (ex is InvalidDataException or InvalidOperationException or IOException or UnauthorizedAccessException or SqliteException)
        {
            ErrorMessage = $"The import failed: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }
}
