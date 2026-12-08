using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Hashkeeper.Tray.Services.Entries;
using Hashkeeper.Tray.Services.Passwords;
using Microsoft.Data.Sqlite;

namespace Hashkeeper.Tray.ViewModels;

/// <summary>Quick Add window: a new entry with a generated password (HK-43, HK-44).</summary>
public sealed partial class QuickAddViewModel(IVaultEntryService entries, IPasswordGenerator generator) : ObservableObject
{
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    private string _name = "";

    [ObservableProperty]
    private string _websiteUrl = "";

    [ObservableProperty]
    private string _login = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PasswordHint))]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    private string _password = "";

    [ObservableProperty]
    private string _notes = "";

    [ObservableProperty]
    private bool _showNotes;

    [ObservableProperty]
    private bool _showGeneratorOptions;

    [ObservableProperty]
    private int _generatorLength = new PasswordOptions().Length;

    [ObservableProperty]
    private bool _generatorUppercase = true;

    [ObservableProperty]
    private bool _generatorDigits = true;

    [ObservableProperty]
    private bool _generatorSymbols = true;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    private bool _isBusy;

    [ObservableProperty]
    private string? _errorMessage;

    /// <summary>Raised after the entry is saved.</summary>
    public event EventHandler? Completed;

    /// <summary>Raised when the view model replaced <see cref="Password"/> (generated), so the password box can show it.</summary>
    public event EventHandler? PasswordReplaced;

    public int MinGeneratorLength => PasswordOptions.MinLength;

    public int MaxGeneratorLength => PasswordOptions.MaxLength;

    /// <summary>Warns about a weak password; empty when the password is fine or not typed yet.</summary>
    public string? PasswordHint => Password.Length > 0 && PasswordAudit.IsWeak(Password)
        ? $"Weak password: use at least {PasswordAudit.MinimumLength} characters and mix letters, digits and symbols."
        : null;

    /// <summary>Starts a new entry, e.g. with the text typed in the search bar as its name.</summary>
    public void Prefill(string? name)
    {
        Name = name?.Trim() ?? "";
        WebsiteUrl = "";
        Login = "";
        Notes = "";
        ShowNotes = false;
        ErrorMessage = null;
        Password = "";
        PasswordReplaced?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand]
    private void GeneratePassword()
    {
        Password = generator.Generate(new PasswordOptions(GeneratorLength, GeneratorUppercase, GeneratorDigits, GeneratorSymbols));
        PasswordReplaced?.Invoke(this, EventArgs.Empty);
    }

    // HK-43: name and password are required.
    private bool CanSave() => !IsBusy && !string.IsNullOrWhiteSpace(Name) && Password.Length > 0;

    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task SaveAsync()
    {
        IsBusy = true;
        ErrorMessage = null;
        var draft = new EntryDraft(Name, WebsiteUrl, Login, Password, Notes);
        try
        {
            await Task.Run(() => entries.Add(draft));
            Completed?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or SqliteException)
        {
            ErrorMessage = $"The entry could not be saved: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }
}
