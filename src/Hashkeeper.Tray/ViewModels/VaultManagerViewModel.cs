using System.Collections.ObjectModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Hashkeeper.Tray.Services.Clipboard;
using Hashkeeper.Tray.Services.Entries;
using Hashkeeper.Tray.Services.Settings;
using Hashkeeper.Tray.Services.Passwords;
using Microsoft.Data.Sqlite;

namespace Hashkeeper.Tray.ViewModels;

/// <summary>Which entries the Vault Manager list shows (local audit, HK-47).</summary>
public enum EntryFilter
{
    All,
    Weak,
    Reused,
}

/// <summary>
/// Vault Manager: list, search, edit and delete entries (HK-45, HK-46) with weak/reused filters (HK-47).
/// </summary>
/// <remarks>
/// The list holds summaries without secrets; only the selected entry is decrypted, for editing.
/// Changes made elsewhere (Quick Add) reload the list through <see cref="IVaultEntryService.EntriesChanged"/>.
/// </remarks>
public sealed partial class VaultManagerViewModel : ObservableObject, IDisposable
{
    private readonly IVaultEntryService _entries;
    private readonly IClipboardService _clipboard;
    private readonly IPasswordGenerator _generator;
    private readonly IEntryWindowService _windows;
    private readonly SynchronizationContext? _uiContext;
    private IReadOnlyList<VaultEntrySummary> _all = [];
    private VaultEntry? _loaded;
    private Guid? _selectAfterLoad;

    private readonly ISettingsWindowService? _settingsWindow;

    public VaultManagerViewModel(
        IVaultEntryService entries,
        IClipboardService clipboard,
        IPasswordGenerator generator,
        IEntryWindowService windows,
        ISettingsWindowService? settingsWindow = null)
    {
        _settingsWindow = settingsWindow;
        _entries = entries;
        _clipboard = clipboard;
        _generator = generator;
        _windows = windows;

        // Created on the UI thread; EntriesChanged may come from a background thread.
        _uiContext = SynchronizationContext.Current;
        _entries.EntriesChanged += OnEntriesChanged;
    }

    /// <summary>Raised when the view model replaced <see cref="EditPassword"/>, so the password box can show it.</summary>
    public event EventHandler? PasswordReplaced;

    public ObservableCollection<VaultEntrySummary> Items { get; } = [];

    [ObservableProperty]
    private string _searchText = "";

    [ObservableProperty]
    private EntryFilter _filter = EntryFilter.All;

    [ObservableProperty]
    private int _allCount;

    [ObservableProperty]
    private int _weakCount;

    [ObservableProperty]
    private int _reusedCount;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelection))]
    private VaultEntrySummary? _selectedItem;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsDirty))]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    private string _editName = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsDirty))]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    private string _editWebsiteUrl = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsDirty))]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    private string _editLogin = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsDirty))]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    private string _editPassword = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsDirty))]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    private string _editNotes = "";

    [ObservableProperty]
    private DateTimeOffset? _updatedAt;

    [ObservableProperty]
    private bool _isConfirmingDelete;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    private bool _isBusy;

    [ObservableProperty]
    private string? _statusMessage;

    [ObservableProperty]
    private string? _errorMessage;

    public bool HasSelection => SelectedItem is not null;

    public bool IsDirty => _loaded is not null && (
        EditName != _loaded.Name
        || EditWebsiteUrl != (_loaded.WebsiteUrl ?? "")
        || EditLogin != (_loaded.Login ?? "")
        || EditPassword != (_loaded.Password ?? "")
        || EditNotes != (_loaded.Notes ?? ""));

    /// <summary>Loads the list; selects <paramref name="entryId"/> if given, otherwise keeps the current selection.</summary>
    public async Task LoadAsync(Guid? entryId = null)
    {
        _selectAfterLoad = entryId ?? SelectedItem?.Id;
        ErrorMessage = null;
        try
        {
            _all = await Task.Run(_entries.List);
        }
        catch (InvalidOperationException)
        {
            // The vault was locked; the window is closing.
            return;
        }

        AllCount = _all.Count;
        WeakCount = _all.Count(e => e.IsWeak);
        ReusedCount = _all.Count(e => e.IsReused);
        ApplyFilter();
    }

    public void Dispose() => _entries.EntriesChanged -= OnEntriesChanged;

    partial void OnSearchTextChanged(string value) => ApplyFilter();

    partial void OnFilterChanged(EntryFilter value) => ApplyFilter();

    partial void OnSelectedItemChanged(VaultEntrySummary? value)
    {
        IsConfirmingDelete = false;
        StatusMessage = null;
        _ = LoadDetailAsync(value);
    }

    private void ApplyFilter()
    {
        var query = SearchText.Trim();
        var visible = _all.Where(e =>
                (Filter == EntryFilter.All
                 || (Filter == EntryFilter.Weak && e.IsWeak)
                 || (Filter == EntryFilter.Reused && e.IsReused))
                && (query.Length == 0
                    || e.Name.Contains(query, StringComparison.CurrentCultureIgnoreCase)
                    || (e.WebsiteUrl?.Contains(query, StringComparison.CurrentCultureIgnoreCase) ?? false)))
            .ToList();

        var keep = _selectAfterLoad ?? SelectedItem?.Id;
        _selectAfterLoad = null;

        Items.Clear();
        foreach (var item in visible)
        {
            Items.Add(item);
        }

        SelectedItem = Items.FirstOrDefault(i => i.Id == keep) ?? Items.FirstOrDefault();
    }

    private async Task LoadDetailAsync(VaultEntrySummary? summary)
    {
        if (summary is null)
        {
            ShowDetail(null);
            return;
        }

        try
        {
            var entry = await Task.Run(() => _entries.Get(summary.Id));
            if (SelectedItem?.Id == summary.Id)
            {
                ShowDetail(entry);
            }
        }
        catch (Exception ex) when (ex is CryptographicException or InvalidDataException)
        {
            ShowDetail(null);
            ErrorMessage = "This entry is corrupted and cannot be opened.";
        }
        catch (InvalidOperationException)
        {
            // The vault was locked; the window is closing.
        }
    }

    private void ShowDetail(VaultEntry? entry)
    {
        _loaded = entry;
        EditName = entry?.Name ?? "";
        EditWebsiteUrl = entry?.WebsiteUrl ?? "";
        EditLogin = entry?.Login ?? "";
        EditPassword = entry?.Password ?? "";
        EditNotes = entry?.Notes ?? "";
        UpdatedAt = entry?.UpdatedAt;
        OnPropertyChanged(nameof(IsDirty));
        SaveCommand.NotifyCanExecuteChanged();
        PasswordReplaced?.Invoke(this, EventArgs.Empty);
    }

    private void OnEntriesChanged(object? sender, EventArgs e)
    {
        if (_uiContext is null)
        {
            _ = LoadAsync();
        }
        else
        {
            _uiContext.Post(_ => _ = LoadAsync(), null);
        }
    }

    private bool CanSave() => !IsBusy && IsDirty && !string.IsNullOrWhiteSpace(EditName);

    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task SaveAsync()
    {
        if (_loaded is null)
        {
            return;
        }

        IsBusy = true;
        ErrorMessage = null;
        var id = _loaded.Id;
        var draft = new EntryDraft(EditName, EditWebsiteUrl, EditLogin, EditPassword, EditNotes);
        try
        {
            var saved = await Task.Run(() => _entries.Update(id, draft));
            _loaded = saved;
            OnPropertyChanged(nameof(IsDirty));
            StatusMessage = "Saved.";
        }
        catch (Exception ex) when (ex is InvalidOperationException or KeyNotFoundException or IOException or SqliteException)
        {
            ErrorMessage = $"The entry could not be saved: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private void Delete() => IsConfirmingDelete = HasSelection;

    [RelayCommand]
    private void CancelDelete() => IsConfirmingDelete = false;

    [RelayCommand]
    private async Task ConfirmDeleteAsync()
    {
        if (SelectedItem is not { } item)
        {
            return;
        }

        IsConfirmingDelete = false;
        ErrorMessage = null;
        try
        {
            await Task.Run(() => _entries.Delete(item.Id));
            StatusMessage = $"\"{item.Name}\" was deleted.";
        }
        catch (Exception ex) when (ex is InvalidOperationException or KeyNotFoundException or IOException or SqliteException)
        {
            ErrorMessage = $"The entry could not be deleted: {ex.Message}";
        }
    }

    [RelayCommand]
    private void GeneratePassword()
    {
        EditPassword = _generator.Generate(new PasswordOptions());
        PasswordReplaced?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand]
    private Task CopyLoginAsync() => CopyAsync(EditLogin, "Login");

    [RelayCommand]
    private Task CopyPasswordAsync() => CopyAsync(EditPassword, "Password");

    [RelayCommand]
    private void NewEntry() => _windows.ShowQuickAdd(SearchText.Trim().Length > 0 && Items.Count == 0 ? SearchText.Trim() : null);

    private async Task CopyAsync(string value, string what)
    {
        ErrorMessage = null;
        if (value.Length == 0)
        {
            StatusMessage = $"This entry has no {what.ToLowerInvariant()}.";
            return;
        }

        try
        {
            await _clipboard.CopySensitiveTextAsync(value);
            StatusMessage = $"{what} copied. The clipboard will be cleared in 15 seconds.";
        }
        catch (InvalidOperationException ex) when (ex.InnerException is ExternalException)
        {
            ErrorMessage = "The clipboard is in use by another app. Try again.";
        }
    }

    /// <summary>The gear in the top bar: opens Settings (HK-51).</summary>
    [RelayCommand]
    private void OpenSettings() => _settingsWindow?.Show();
}
