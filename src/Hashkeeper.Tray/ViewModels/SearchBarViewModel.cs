using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Hashkeeper.Tray.Models;
using Hashkeeper.Tray.Services.Clipboard;
using Hashkeeper.Tray.Services.Search;
using System.Runtime.InteropServices;

namespace Hashkeeper.Tray.ViewModels;

/// <summary>
/// ViewModel for SearchBarWindow. Credential values are requested only
/// after an explicit click and are never exposed as bindable properties.
/// </summary>
public sealed class SearchBarViewModel : ObservableObject, IDisposable
{
    private readonly ISearchBarVaultService _vaultService;
    private readonly IClipboardService _clipboardService;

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

    public SearchBarViewModel(
        ISearchBarVaultService vaultService,
        IClipboardService clipboardService)
    {
        _vaultService = vaultService ?? throw new ArgumentNullException(nameof(vaultService));
        _clipboardService = clipboardService ?? throw new ArgumentNullException(nameof(clipboardService));

        CopyLoginCommand = new AsyncRelayCommand<SearchBarEntry>(CopyLoginAsync);
        CopyPasswordCommand = new AsyncRelayCommand<SearchBarEntry>(CopyPasswordAsync);
    }

    public ObservableCollection<SearchBarEntry> FilteredEntries { get; } = new();

    public IAsyncRelayCommand<SearchBarEntry> CopyLoginCommand { get; }

    public IAsyncRelayCommand<SearchBarEntry> CopyPasswordCommand { get; }

    public string SearchText
    {
        get => _searchText;
        set
        {
            if (SetProperty(ref _searchText, value ?? string.Empty))
            {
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
    /// Called when the popup is first shown. Safe to call more than once.
    /// </summary>
    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_isDisposed, this);

        if (_isInitialized)
        {
            return;
        }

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
            ErrorMessage = "Nie udało się odczytać wpisów z odblokowanego sejfu.";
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
                ErrorMessage = "Wystąpił błąd podczas wyszukiwania wpisów.";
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
        }
        finally
        {
            if (currentVersion == Volatile.Read(ref _searchVersion))
            {
                IsBusy = false;
            }
        }
    }

    private Task CopyLoginAsync(SearchBarEntry? entry) =>
        CopyCredentialAsync(entry, isPassword: false);

    private Task CopyPasswordAsync(SearchBarEntry? entry) =>
        CopyCredentialAsync(entry, isPassword: true);

    private async Task CopyCredentialAsync(SearchBarEntry? entry, bool isPassword)
    {
        if (entry is null || _isDisposed)
        {
            return;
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
                    ? "Ten wpis nie zawiera hasła."
                    : "Ten wpis nie zawiera loginu.";
                return;
            }

            await _clipboardService.CopySensitiveTextAsync(value);

            StatusMessage = isPassword
                ? "Hasło skopiowano. Schowek zostanie wyczyszczony po 15 sekundach."
                : "Login skopiowano. Schowek zostanie wyczyszczony po 15 sekundach.";
        }
        catch (InvalidOperationException ex)
            when (ex.InnerException is ExternalException)
        {
            ErrorMessage = "Schowek jest zajęty przez inną aplikację. Spróbuj ponownie.";
        }
        catch (Exception)
        {
            ErrorMessage = isPassword
                ? "Nie udało się skopiować hasła. Sprawdź, czy sejf jest odblokowany."
                : "Nie udało się skopiować loginu. Sprawdź, czy sejf jest odblokowany.";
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
}
