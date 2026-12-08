using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using Xunit;
using Hashkeeper.Tray.Services.Search;
using Hashkeeper.Tray.Tests;

namespace Hashkeeper.Tray.Tests.Search;

public sealed class SearchIndexServiceTests
{
    [Fact]
    public async Task BuildsIndexAfterUnlock_AndSearchesByNameAndUrlCaseInsensitively()
    {
        using var session = FakeVaultSession.CreateUnlocked();
        var store = new FakeLocalVaultStore();

        var netflix = FakeCredentialFactory.CreateEncryptedEntry(
            session,
            "Netflix",
            "https://www.netflix.com");
        var github = FakeCredentialFactory.CreateEncryptedEntry(
            session,
            "GitHub",
            "https://github.com");

        store.SaveEntry(netflix);
        store.SaveEntry(github);

        using var sut = new SearchIndexService(store, session);

        await sut.EnsureReadyAsync();

        Assert.True(sut.HasEntries);
        Assert.Contains(sut.Search("NETFLIX"), entry => entry.Id == netflix.Id.ToString("D"));
        Assert.Contains(sut.Search("GITHUB.COM"), entry => entry.Id == github.Id.ToString("D"));
    }

    [Fact]
    public async Task BuildsIndexWhenVaultIsUnlockedAfterServiceConstruction()
    {
        using var session = FakeVaultSession.CreateUnlocked();
        var store = new FakeLocalVaultStore();
        var entry = FakeCredentialFactory.CreateEncryptedEntry(
            session,
            "GitHub",
            "https://github.com");
        store.SaveEntry(entry);

        session.Lock();
        using var sut = new SearchIndexService(store, session);

        Assert.False(sut.HasEntries);

        session.SetUnlocked(true);
        await sut.EnsureReadyAsync();

        Assert.True(sut.HasEntries);
        Assert.Single(sut.Search("github"));
    }

    [Fact]
    public async Task EmptyQueryReturnsAllActiveEntriesSortedByName()
    {
        using var session = FakeVaultSession.CreateUnlocked();
        var store = new FakeLocalVaultStore();
        store.SaveEntry(FakeCredentialFactory.CreateEncryptedEntry(
            session, "Netflix", "https://netflix.com"));
        store.SaveEntry(FakeCredentialFactory.CreateEncryptedEntry(
            session, "GitHub", "https://github.com"));

        using var sut = new SearchIndexService(store, session);
        await sut.EnsureReadyAsync();

        var results = sut.Search("  ");

        Assert.Equal(2, results.Count);
        Assert.Equal(new[] { "GitHub", "Netflix" }, results.Select(entry => entry.Name));
    }

    [Fact]
    public async Task DoesNotIndexDeletedEntries()
    {
        using var session = FakeVaultSession.CreateUnlocked();
        var store = new FakeLocalVaultStore();
        store.SaveEntry(FakeCredentialFactory.CreateEncryptedEntry(
            session,
            "Active entry",
            "https://active.example.test"));
        store.SaveEntry(FakeCredentialFactory.CreateEncryptedEntry(
            session,
            "Deleted entry",
            "https://deleted.example.test",
            isDeleted: true));

        using var sut = new SearchIndexService(store, session);
        await sut.EnsureReadyAsync();

        var results = sut.Search(null);

        Assert.Single(results);
        Assert.Equal("Active entry", results[0].Name);
    }

    [Fact]
    public async Task ClearsIndexAndRejectsSearchWhenVaultIsLocked()
    {
        using var session = FakeVaultSession.CreateUnlocked();
        var store = new FakeLocalVaultStore();
        store.SaveEntry(FakeCredentialFactory.CreateEncryptedEntry(
            session, "Netflix", "https://netflix.com"));

        using var sut = new SearchIndexService(store, session);
        await sut.EnsureReadyAsync();
        Assert.True(sut.HasEntries);

        session.Lock();

        Assert.False(sut.HasEntries);
        Assert.Throws<InvalidOperationException>(() => sut.Search("netflix"));
    }

    [Fact]
    public async Task ReportsIndexBuildFailureForMalformedCredentialPayload()
    {
        using var session = FakeVaultSession.CreateUnlocked();
        var store = new FakeLocalVaultStore();
        byte[] malformedPayload = Encoding.UTF8.GetBytes("{\"websiteUrl\":\"https://example.test\"}");
        try
        {
            store.SaveEntry(FakeCredentialFactory.CreateEncryptedEntryWithRawPayload(
                session,
                malformedPayload));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(malformedPayload);
        }

        using var sut = new SearchIndexService(store, session);

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => sut.EnsureReadyAsync());

        Assert.Contains("search index could not be built", exception.Message.ToLowerInvariant());
        Assert.IsType<InvalidDataException>(exception.InnerException);
        Assert.False(sut.HasEntries);
    }

    [Fact]
    public async Task SearchResultsContainOnlyDisplayMetadata()
    {
        using var session = FakeVaultSession.CreateUnlocked();
        var store = new FakeLocalVaultStore();
        store.SaveEntry(FakeCredentialFactory.CreateEncryptedEntry(
            session, "Netflix", "https://netflix.com", "private-login", "private-password"));

        using var sut = new SearchIndexService(store, session);
        await sut.EnsureReadyAsync();

        var result = Assert.Single(sut.Search("netflix"));

        Assert.Equal("Netflix", result.Name);
        Assert.Equal("https://netflix.com", result.WebsiteUrl);
        Assert.Null(typeof(Hashkeeper.Tray.Models.SearchBarEntry).GetProperty("Login"));
        Assert.Null(typeof(Hashkeeper.Tray.Models.SearchBarEntry).GetProperty("Password"));
    }
}
