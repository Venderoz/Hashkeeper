using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Hashkeeper.Tray.Models;
using Hashkeeper.Tray.Services.Clipboard;
using Hashkeeper.Tray.Services.Entries;
using Hashkeeper.Tray.Services.Settings;
using Hashkeeper.Tray.Services.Search;
using System.Runtime.InteropServices;

namespace Hashkeeper.Tray.ViewModels;

/// <summary>
/// ViewModel for SearchBarWindow. Credential values are requested only
/// after an explicit copy and are never exposed as bindable properties.
/// </summary>
/// <remarks>
/// Keyboard (HK-40, HK-41): the arrow keys move <see cref="SelectedEntry"/>, Enter copies its password,
/// Ctrl+Enter its login, and the bar closes after a successful copy (<see cref="CloseRequested"/>).
/// </remarks>
public sealed partial class SearchBarViewModel : ObservableObject, IDisposable
{
    private readonly ISearchBarVaultService _vaultService;
    private readonly IClipboardService _clipboardService;
    private readonly IEntryWindowService _entryWindows;

    private CancellationTokenSource? _searchCancellation;
    private bool _isInitialized;
    private bool _isDisposed;
    private int _searchVersion;

    private string _searchText = string.Empty;
    private bool _hasEntries;
    private bool _hasSearchResults;
    private bool _isBusy;
    private string? _statusMessage;
    private string? _errorMessage;
    private SearchBarEntry? _selectedEntry;

    private readonly ISettingsWindowService? _settingsWindow;

    public SearchBarViewModel(
        ISearchBarVaultService vaultService,
        IClipboardService clipboardService,
        IEntryWindowService entryWindows,
        ISettingsWindowService? settingsWindow = null)
    {
        _settingsWindow = settingsWindow;
        _vaultService = vaultService ?? throw new ArgumentNullException(nameof(vaultService));
        _clipboardService = clipboardService ?? throw new ArgumentNullException(nameof(clipboardService));
        _entryWindows = entryWindows ?? throw new ArgumentNullException(nameof(entryWindows));

        CopyLoginCommand = new AsyncRelayCommand<SearchBarEntry>(CopyLoginAsync);
        CopyPasswordCommand = new AsyncRelayCommand<SearchBarEntry>(CopyPasswordAsync);
        EditCommand = new RelayCommand<SearchBarEntry>(Edit);
        AddNewCommand = new RelayCommand(AddNew);
    }

    /// <summary>Raised when the bar should hide, e.g. after a copy or when another window opens.</summary>
    public event EventHandler? CloseRequested;

    public ObservableCollection<SearchBarEntry> FilteredEntries { get; } = new();

    public IAsyncRelayCommand<SearchBarEntry> CopyLoginCommand { get; }

    public IAsyncRelayCommand<SearchBarEntry> CopyPasswordCommand { get; }

    /// <summary>Opens the entry in the Vault Manager.</summary>
    public IRelayCommand<SearchBarEntry> EditCommand { get; }

    /// <summary>Opens Quick Add with the typed text as the name.</summary>
    public IRelayCommand AddNewCommand { get; }

    /// <summary>The highlighted result; Enter and Ctrl+Enter copy from it.</summary>
    public SearchBarEntry? SelectedEntry
    {
        get => _selectedEntry;
        set => SetProperty(ref _selectedEntry, value);
    }

    /// <summary>Text of the "add" suggestion shown when nothing matches.</summary>
    public string AddNewText => string.IsNullOrWhiteSpace(SearchText)
        ? "Add a new entry"
        : $"Add “{SearchText.Trim()}” as a new entry";

    public string SearchText
    {
        get => _searchText;
        set
        {
            if (SetProperty(ref _searchText, value ?? string.Empty))
            {
                OnPropertyChanged(nameof(AddNewText));
                ScheduleSearch();
            }
        }
    }

    public bool HasEntries
    {
        get => _hasEntries;
        private set => SetProperty(ref _hasEntries, value);
    }

    public bool HasSearchResults
    {
        get => _hasSearchResults;
        private set => SetProperty(ref _hasSearchResults, value);
    }

    public bool IsBusy
    {
        get => _isBusy;
        private set => SetProperty(ref _isBusy, value);
    }

    public string? StatusMessage
    {
        get => _statusMessage;
        private set => SetProperty(ref _statusMessage, value);
    }

    public string? ErrorMessage
    {
        get => _errorMessage;
        private set => SetProperty(ref _errorMessage, value);
    }

    /// <summary>
    /// Called each time the popup is shown: loads whether the vault has entries and the results
    /// for the current text, so entries added since the last time appear.
    /// </summary>
    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_isDisposed, this);

        _isInitialized = true;
        IsBusy = true;
        ErrorMessage = null;

        try
        {
            HasEntries = await _vaultService.HasEntriesAsync(cancellationToken);
            await RefreshSearchAsync(SearchText, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception)
        {
            ErrorMessage = "The entries could not be read from the vault.";
            FilteredEntries.Clear();
            HasSearchResults = false;
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void ScheduleSearch()
    {
        if (!_isInitialized || _isDisposed)
        {
            return;
        }

        _searchCancellation?.Cancel();

        var cancellation = new CancellationTokenSource();
        _searchCancellation = cancellation;
        _ = SearchAfterDelayAsync(SearchText, cancellation);
    }

    private async Task SearchAfterDelayAsync(string query, CancellationTokenSource cancellation)
    {
        try
        {
            await Task.Delay(TimeSpan.FromMilliseconds(180), cancellation.Token);
            await RefreshSearchAsync(query, cancellation.Token);
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            // A newer query replaced this one.
        }
        catch (Exception)
        {
            if (!cancellation.IsCancellationRequested)
            {
                ErrorMessage = "Searching the entries failed.";
            }
        }
        finally
        {
            if (ReferenceEquals(_searchCancellation, cancellation))
            {
                _searchCancellation = null;
            }

            cancellation.Dispose();
        }
    }

    private async Task RefreshSearchAsync(string? query, CancellationToken cancellationToken)
    {
        var currentVersion = Interlocked.Increment(ref _searchVersion);
        IsBusy = true;
        ErrorMessage = null;
        StatusMessage = null;

        try
        {
            var results = await _vaultService.SearchAsync(query, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();

            // Ignore a result that belongs to an older query.
            if (currentVersion != Volatile.Read(ref _searchVersion))
            {
                return;
            }

            FilteredEntries.Clear();
            foreach (var entry in results)
            {
                FilteredEntries.Add(entry);
            }

            HasSearchResults = FilteredEntries.Count > 0;
            SelectedEntry = FilteredEntries.FirstOrDefault();
        }
        finally
        {
            if (currentVersion == Volatile.Read(ref _searchVersion))
            {
                IsBusy = false;
            }
        }
    }

    /// <summary>Moves the highlight by <paramref name="delta"/> rows (arrow keys), staying within the results.</summary>
    public void MoveSelection(int delta)
    {
        if (FilteredEntries.Count == 0)
        {
            return;
        }

        var index = SelectedEntry is null ? -1 : FilteredEntries.IndexOf(SelectedEntry);
        index = Math.Clamp(index + delta, 0, FilteredEntries.Count - 1);
        SelectedEntry = FilteredEntries[index];
    }

    /// <summary>Copies the password (Enter) or login (Ctrl+Enter) of the highlighted result and closes the bar.</summary>
    public async Task CopySelectedAsync(bool password)
    {
        if (await CopyCredentialAsync(SelectedEntry, password))
        {
            CloseRequested?.Invoke(this, EventArgs.Empty);
        }
    }

    private Task CopyLoginAsync(SearchBarEntry? entry) =>
        CopyCredentialAsync(entry, isPassword: false);

    private Task CopyPasswordAsync(SearchBarEntry? entry) =>
        CopyCredentialAsync(entry, isPassword: true);

    private void Edit(SearchBarEntry? entry)
    {
        if (entry is null || !Guid.TryParseExact(entry.Id, "D", out var id))
        {
            return;
        }

        CloseRequested?.Invoke(this, EventArgs.Empty);
        _entryWindows.ShowVaultManager(id);
    }

    private void AddNew()
    {
        var name = SearchText.Trim();
        CloseRequested?.Invoke(this, EventArgs.Empty);
        _entryWindows.ShowQuickAdd(name.Length > 0 ? name : null);
    }

    /// <returns>Whether the value was copied.</returns>
    private async Task<bool> CopyCredentialAsync(SearchBarEntry? entry, bool isPassword)
    {
        if (entry is null || _isDisposed)
        {
            return false;
        }

        ErrorMessage = null;
        StatusMessage = null;

        try
        {
            // Fetch plaintext only at the moment the user explicitly requests a copy.
            var value = isPassword
                ? await _vaultService.GetPasswordAsync(entry.Id)
                : await _vaultService.GetLoginAsync(entry.Id);

            if (string.IsNullOrEmpty(value))
            {
                StatusMessage = isPassword
                    ? "This entry has no password."
                    : "This entry has no login.";
                return false;
            }

            await _clipboardService.CopySensitiveTextAsync(value);

            StatusMessage = isPassword
                ? "Password copied. The clipboard will be cleared in 15 seconds."
                : "Login copied. The clipboard will be cleared in 15 seconds.";
            return true;
        }
        catch (InvalidOperationException ex)
            when (ex.InnerException is ExternalException)
        {
            ErrorMessage = "The clipboard is in use by another app. Try again.";
            return false;
        }
        catch (Exception)
        {
            ErrorMessage = isPassword
                ? "The password could not be copied. Check that the vault is unlocked."
                : "The login could not be copied. Check that the vault is unlocked.";
            return false;
        }
    }

    public void Dispose()
    {
        if (_isDisposed)
        {
            return;
        }

        _isDisposed = true;
        Interlocked.Increment(ref _searchVersion);
        _searchCancellation?.Cancel();

        // Drop the view's references to indexed display metadata when the vault locks.
        FilteredEntries.Clear();
        SearchText = string.Empty;
        HasSearchResults = false;
        HasEntries = false;
        StatusMessage = null;
        ErrorMessage = null;

        // The active search task disposes its own CancellationTokenSource in its finally block.
    }

    /// <summary>The gear next to the search field: hides the bar and opens Settings (HK-51).</summary>
    [RelayCommand]
    private void OpenSettings()
    {
        CloseRequested?.Invoke(this, EventArgs.Empty);
        _settingsWindow?.Show();
    }
}
