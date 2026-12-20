using Microsoft.Win32;

namespace Hashkeeper.Tray.Services.ExportImport;

/// <summary>Asks the user for a file; keeps view models free of WPF dialogs, so they can be unit-tested.</summary>
public interface IFileDialogService
{
    /// <summary>Where to save an export, or <see langword="null"/> if the user cancelled.</summary>
    string? PickExportFile(string suggestedName);

    /// <summary>Which export file to import, or <see langword="null"/> if the user cancelled.</summary>
    string? PickImportFile();
}

/// <summary>The standard Windows Save and Open dialogs.</summary>
public sealed class WpfFileDialogService : IFileDialogService
{
    private const string Filter = "Hashkeeper export (*.hkexport)|*.hkexport|All files (*.*)|*.*";

    public string? PickExportFile(string suggestedName)
    {
        var dialog = new SaveFileDialog
        {
            Title = "Export vault",
            FileName = suggestedName,
            DefaultExt = IVaultBackupService.FileExtension,
            Filter = Filter,
            AddExtension = true,
            OverwritePrompt = true,
        };
        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }

    public string? PickImportFile()
    {
        var dialog = new OpenFileDialog
        {
            Title = "Import entries",
            Filter = Filter,
            CheckFileExists = true,
        };
        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }
}
