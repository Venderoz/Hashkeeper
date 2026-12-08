using Hashkeeper.Tray.Services.Entries;
using Hashkeeper.Tray.Services.Passwords;
using Hashkeeper.Tray.ViewModels;

namespace Hashkeeper.Tray.Tests.Entries;

public sealed class QuickAddViewModelTests : IDisposable
{
    private readonly FakeVaultSession _session = FakeVaultSession.CreateUnlocked();
    private readonly VaultEntryService _entries;
    private readonly QuickAddViewModel _sut;

    public QuickAddViewModelTests()
    {
        _entries = new VaultEntryService(new FakeLocalVaultStore(), _session);
        _sut = new QuickAddViewModel(_entries, new PasswordGenerator());
    }

    public void Dispose() => _session.Dispose();

    [Fact]
    public void NameAndPasswordAreRequired()
    {
        Assert.False(_sut.SaveCommand.CanExecute(null));

        _sut.Name = "Netflix";
        Assert.False(_sut.SaveCommand.CanExecute(null));

        _sut.Password = "pw";
        Assert.True(_sut.SaveCommand.CanExecute(null));
    }

    [Fact]
    public async Task Save_AddsTheEntryAndCompletes()
    {
        var completed = 0;
        _sut.Completed += (_, _) => completed++;
        _sut.Name = "Netflix";
        _sut.WebsiteUrl = "https://netflix.com";
        _sut.Login = "user";
        _sut.Password = "Corr3ct-Horse!";
        _sut.Notes = "family";

        await _sut.SaveCommand.ExecuteAsync(null);

        var saved = Assert.Single(_entries.List());
        var entry = _entries.Get(saved.Id)!;
        Assert.Equal(("Netflix", "https://netflix.com", "user", "Corr3ct-Horse!", "family"), (entry.Name, entry.WebsiteUrl, entry.Login, entry.Password, entry.Notes));
        Assert.Equal(1, completed);
    }

    [Fact]
    public async Task Save_WhenLocked_ShowsAnErrorAndStaysOpen()
    {
        var completed = 0;
        _sut.Completed += (_, _) => completed++;
        _sut.Name = "Netflix";
        _sut.Password = "pw";
        _session.Lock();

        await _sut.SaveCommand.ExecuteAsync(null);

        Assert.Equal(0, completed);
        Assert.Contains("could not be saved", _sut.ErrorMessage);
    }

    [Fact]
    public void Generate_UsesTheOptionsAndNotifiesThePasswordBox()
    {
        var replaced = 0;
        _sut.PasswordReplaced += (_, _) => replaced++;
        _sut.GeneratorLength = 32;
        _sut.GeneratorSymbols = false;

        _sut.GeneratePasswordCommand.Execute(null);

        Assert.Equal(32, _sut.Password.Length);
        Assert.DoesNotContain(_sut.Password, c => PasswordGenerator.Symbols.Contains(c));
        Assert.Equal(1, replaced);
        Assert.Null(_sut.PasswordHint);
    }

    [Fact]
    public void PasswordHint_WarnsAboutAWeakPassword()
    {
        _sut.Password = "short";

        Assert.StartsWith("Weak password", _sut.PasswordHint);
    }

    [Fact]
    public void Prefill_StartsANewEntryWithTheName()
    {
        _sut.Login = "old";
        _sut.Password = "old";

        _sut.Prefill("  Spotify ");

        Assert.Equal(("Spotify", "", ""), (_sut.Name, _sut.Login, _sut.Password));
    }
}
