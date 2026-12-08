using Hashkeeper.Tray.Services.Entries;
using System;
using System.Linq;
using System.Security.Cryptography;
using System.Threading.Tasks;
using Xunit;
using Hashkeeper.Tray.Services.Search;
using Hashkeeper.Tray.Tests;

namespace Hashkeeper.Tray.Tests.Search;

public sealed class SearchBarVaultServiceTests
{
    private static string CreateTestPassword()
    {
        return $"{Guid.NewGuid():N}";
    }

    [Fact]
    public async Task HasEntriesAndSearchDelegateToSearchIndex()
    {
        using var session = FakeVaultSession.CreateUnlocked();
        var store = new FakeLocalVaultStore();
        var index = new FakeSearchIndexService
        {
            HasEntries = true,
            Results =
            [
                new Hashkeeper.Tray.Models.SearchBarEntry(
                    Guid.NewGuid().ToString("D"),
                    "Netflix",
                    "https://netflix.com")
            ]
        };
        var sut = new SearchBarVaultService(new VaultEntryService(store, session), session, index);

        Assert.True(await sut.HasEntriesAsync());
        var results = await sut.SearchAsync("netflix");

        Assert.Equal(2, index.EnsureReadyCalls);
        Assert.Equal("netflix", index.LastQuery);
        Assert.Single(results);
        Assert.Equal("Netflix", results[0].Name);
    }

    [Fact]
    public async Task GetLoginDecryptsAndReturnsOnlyLoginValue()
    {
        var unrelatedPassword = CreateTestPassword();
        var unrelatedLogin = CreateTestPassword();
        using var session = FakeVaultSession.CreateUnlocked();
        var store = new FakeLocalVaultStore();
        var entry = FakeCredentialFactory.CreateEncryptedEntry(
            session,
            "GitHub",
            "https://github.com",
            login: unrelatedLogin,
            password: unrelatedPassword);
        store.SaveEntry(entry);
        var sut = new SearchBarVaultService(new VaultEntryService(store, session), session, new FakeSearchIndexService());

        var login = await sut.GetLoginAsync(entry.Id.ToString("D"));

        Assert.Equal(unrelatedLogin, login);
    }

    [Fact]
    public async Task GetPasswordDecryptsAndReturnsOnlyPasswordValue()
    {
        using var session = FakeVaultSession.CreateUnlocked();

        var store = new FakeLocalVaultStore();

        var expectedPassword = CreateTestPassword();
        var expectedLogin = CreateTestPassword();

        var entry = FakeCredentialFactory.CreateEncryptedEntry(
            session,
            "GitHub",
            "https://github.com",
            login: expectedLogin,
            password: expectedPassword);

        store.SaveEntry(entry);

        var sut = new SearchBarVaultService(
            new VaultEntryService(store, session),
            session,
            new FakeSearchIndexService());

        var password = await sut.GetPasswordAsync(entry.Id.ToString("D"));

        Assert.Equal(expectedPassword, password);
    }

    [Fact]
    public async Task RejectsInvalidEntryId()
    {
        using var session = FakeVaultSession.CreateUnlocked();
        var sut = new SearchBarVaultService(
            new VaultEntryService(new FakeLocalVaultStore(), session),
            session,
            new FakeSearchIndexService());

        await Assert.ThrowsAsync<ArgumentException>(
            () => sut.GetPasswordAsync("not-a-guid"));
    }

    [Fact]
    public async Task ReturnsNullWhenEntryDoesNotExist()
    {
        using var session = FakeVaultSession.CreateUnlocked();
        var sut = new SearchBarVaultService(
            new VaultEntryService(new FakeLocalVaultStore(), session),
            session,
            new FakeSearchIndexService());

        var value = await sut.GetPasswordAsync(Guid.NewGuid().ToString("D"));

        Assert.Null(value);
    }

    [Fact]
    public async Task ReturnsNullForDeletedEntry()
    {
        using var session = FakeVaultSession.CreateUnlocked();
        var store = new FakeLocalVaultStore();
        var entry = FakeCredentialFactory.CreateEncryptedEntry(
            session,
            "Deleted",
            "https://deleted.example.test",
            isDeleted: true);
        store.SaveEntry(entry);
        var sut = new SearchBarVaultService(new VaultEntryService(store, session), session, new FakeSearchIndexService());

        var value = await sut.GetLoginAsync(entry.Id.ToString("D"));

        Assert.Null(value);
    }

    [Fact]
    public async Task RefusesToDecryptWhenVaultIsLocked()
    {
        using var session = FakeVaultSession.CreateUnlocked();
        var store = new FakeLocalVaultStore();
        var entry = FakeCredentialFactory.CreateEncryptedEntry(
            session, "Netflix", "https://netflix.com");
        store.SaveEntry(entry);
        session.Lock();

        var sut = new SearchBarVaultService(new VaultEntryService(store, session), session, new FakeSearchIndexService());

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => sut.GetPasswordAsync(entry.Id.ToString("D")));
    }

    [Fact]
    public async Task PropagatesCryptographicFailureForTamperedCiphertext()
    {
        using var session = FakeVaultSession.CreateUnlocked();
        var store = new FakeLocalVaultStore();
        var entry = FakeCredentialFactory.CreateEncryptedEntry(
            session, "Netflix", "https://netflix.com");
        var tampered = entry.EncryptedData.ToArray();
        tampered[^1] ^= 0x01;
        store.SaveEntry(entry with { EncryptedData = tampered });

        var sut = new SearchBarVaultService(new VaultEntryService(store, session), session, new FakeSearchIndexService());

        await Assert.ThrowsAsync<CryptographicException>(
            () => sut.GetPasswordAsync(entry.Id.ToString("D")));
    }

    [Fact]
    public async Task HonorsCancellationBeforeReadingCredential()
    {
        using var session = FakeVaultSession.CreateUnlocked();
        var store = new FakeLocalVaultStore();
        var entry = FakeCredentialFactory.CreateEncryptedEntry(
            session, "Netflix", "https://netflix.com");
        store.SaveEntry(entry);
        var sut = new SearchBarVaultService(new VaultEntryService(store, session), session, new FakeSearchIndexService());
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => sut.GetPasswordAsync(entry.Id.ToString("D"), cancellation.Token));
    }
}
