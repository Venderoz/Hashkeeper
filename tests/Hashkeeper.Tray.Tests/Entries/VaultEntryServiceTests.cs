using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Hashkeeper.Crypto;
using Hashkeeper.Tray.Services.Entries;
using Hashkeeper.Tray.Services.Storage;

namespace Hashkeeper.Tray.Tests.Entries;

public sealed class VaultEntryServiceTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 9, 10, 0, 0, TimeSpan.Zero);

    private readonly FakeVaultSession _session = FakeVaultSession.CreateUnlocked();
    private readonly FakeLocalVaultStore _store = new();
    private readonly FakeTime _time = new(Now);
    private readonly VaultEntryService _service;

    public VaultEntryServiceTests()
    {
        _service = new VaultEntryService(_store, _session, _time);
    }

    public void Dispose() => _session.Dispose();

    [Fact]
    public void Add_EncryptsAndStoresAVersion1Entry()
    {
        var entry = _service.Add(new EntryDraft("Netflix", "https://netflix.com", "user@example.test", "Corr3ct-Horse!", "family plan"));

        var stored = _store.LoadEntry(entry.Id)!;
        Assert.Equal(1, stored.Version);
        Assert.Equal(Now, stored.UpdatedAt);
        Assert.False(stored.IsDeleted);
        Assert.DoesNotContain("Corr3ct-Horse!", Encoding.UTF8.GetString(stored.EncryptedData));

        var payload = Decrypt(stored);
        Assert.Equal("Netflix", payload["name"]!.GetValue<string>());
        Assert.Equal("Corr3ct-Horse!", payload["password"]!.GetValue<string>());
        Assert.Equal("family plan", payload["notes"]!.GetValue<string>());
    }

    [Fact]
    public void Add_ThenGet_ReturnsAllFields()
    {
        var added = _service.Add(new EntryDraft("Netflix", "https://netflix.com", "user", "pw", "notes"));

        var entry = _service.Get(added.Id)!;

        Assert.Equal(("Netflix", "https://netflix.com", "user", "pw", "notes"), (entry.Name, entry.WebsiteUrl, entry.Login, entry.Password, entry.Notes));
        Assert.Equal(1, entry.Version);
    }

    [Fact]
    public void Add_TrimsSingleLineFieldsButKeepsThePasswordAsTyped()
    {
        var entry = _service.Add(new EntryDraft("  GitHub ", "  https://github.com ", "  dev ", " pass word ", "  "));

        var loaded = _service.Get(entry.Id)!;
        Assert.Equal("GitHub", loaded.Name);
        Assert.Equal("https://github.com", loaded.WebsiteUrl);
        Assert.Equal("dev", loaded.Login);
        Assert.Equal(" pass word ", loaded.Password);
        Assert.Null(loaded.Notes);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Add_WithoutName_Throws(string name)
    {
        Assert.Throws<ArgumentException>(() => _service.Add(new EntryDraft(name)));
        Assert.Empty(_store.LoadEntries(includeDeleted: true));
    }

    [Fact]
    public void Add_RaisesEntriesChanged()
    {
        var raised = 0;
        _service.EntriesChanged += (_, _) => raised++;

        _service.Add(new EntryDraft("Netflix"));

        Assert.Equal(1, raised);
    }

    [Fact]
    public void Update_ReplacesFieldsAndIncrementsVersion()
    {
        var entry = _service.Add(new EntryDraft("Netflix", Password: "old"));
        _time.Now = Now.AddHours(1);

        var updated = _service.Update(entry.Id, new EntryDraft("Netflix (family)", "https://netflix.com", "user", "new"));

        Assert.Equal(2, updated.Version);
        var loaded = _service.Get(entry.Id)!;
        Assert.Equal(("Netflix (family)", "new", 2L), (loaded.Name, loaded.Password, loaded.Version));
        Assert.Equal(Now.AddHours(1), loaded.UpdatedAt);
    }

    [Fact]
    public void Update_KeepsUnknownPayloadFields()
    {
        // An entry written by a newer version with a field this version does not know.
        var id = Guid.NewGuid();
        _store.SaveEntry(FakeCredentialFactory.CreateEncryptedEntryWithRawPayload(
            _session, Encoding.UTF8.GetBytes("""{"name":"Bank","password":"x","totpSecret":"JBSWY3DP"}"""), id));

        _service.Update(id, new EntryDraft("Bank", Password: "y"));

        var payload = Decrypt(_store.LoadEntry(id)!);
        Assert.Equal("JBSWY3DP", payload["totpSecret"]!.GetValue<string>());
        Assert.Equal("y", payload["password"]!.GetValue<string>());
    }

    [Fact]
    public void Update_UnknownOrDeletedEntry_Throws()
    {
        Assert.Throws<KeyNotFoundException>(() => _service.Update(Guid.NewGuid(), new EntryDraft("x")));

        var entry = _service.Add(new EntryDraft("Netflix"));
        _service.Delete(entry.Id);
        Assert.Throws<KeyNotFoundException>(() => _service.Update(entry.Id, new EntryDraft("x")));
    }

    [Fact]
    public void Delete_LeavesATombstoneWithoutData()
    {
        var entry = _service.Add(new EntryDraft("Netflix", Password: "secret"));
        _time.Now = Now.AddDays(1);

        _service.Delete(entry.Id);

        var stored = _store.LoadEntry(entry.Id)!;
        Assert.True(stored.IsDeleted);
        Assert.Empty(stored.EncryptedData);
        Assert.Equal(2, stored.Version);
        Assert.Equal(Now.AddDays(1), stored.UpdatedAt);
        Assert.Null(_service.Get(entry.Id));
        Assert.Empty(_service.List());
    }

    [Fact]
    public void Delete_Twice_Throws()
    {
        var entry = _service.Add(new EntryDraft("Netflix"));
        _service.Delete(entry.Id);

        Assert.Throws<KeyNotFoundException>(() => _service.Delete(entry.Id));
    }

    [Fact]
    public void List_ReturnsSummariesOrderedByName()
    {
        _service.Add(new EntryDraft("netflix", "https://netflix.com"));
        _service.Add(new EntryDraft("Bank"));
        _service.Add(new EntryDraft("GitHub"));

        Assert.Equal(["Bank", "GitHub", "netflix"], _service.List().Select(s => s.Name));
    }

    [Fact]
    public void List_FlagsWeakAndReusedPasswords()
    {
        var weak = _service.Add(new EntryDraft("Weak", Password: "short"));
        var reusedA = _service.Add(new EntryDraft("Reused A", Password: "Shared-Passw0rd!"));
        var reusedB = _service.Add(new EntryDraft("Reused B", Password: "Shared-Passw0rd!"));
        var strong = _service.Add(new EntryDraft("Strong", Password: "Un1que-and-l0ng!"));
        var none = _service.Add(new EntryDraft("No password"));

        var byId = _service.List().ToDictionary(s => s.Id);

        Assert.True(byId[weak.Id].IsWeak);
        Assert.False(byId[weak.Id].IsReused);
        Assert.True(byId[reusedA.Id].IsReused);
        Assert.True(byId[reusedB.Id].IsReused);
        Assert.False(byId[strong.Id].IsWeak || byId[strong.Id].IsReused);
        Assert.False(byId[none.Id].HasPassword || byId[none.Id].IsWeak || byId[none.Id].IsReused);
    }

    [Fact]
    public void List_SkipsAnEntryThatCannotBeDecrypted()
    {
        _service.Add(new EntryDraft("Readable"));
        var broken = _service.Add(new EntryDraft("Broken"));
        var stored = _store.LoadEntry(broken.Id)!;
        var tampered = stored.EncryptedData.ToArray();
        tampered[^1] ^= 0x01;
        _store.SaveEntry(stored with { EncryptedData = tampered });

        Assert.Equal("Readable", Assert.Single(_service.List()).Name);
        Assert.Throws<CryptographicException>(() => _service.Get(broken.Id));
    }

    [Fact]
    public void LockedVault_Throws()
    {
        var entry = _service.Add(new EntryDraft("Netflix"));
        _session.Lock();

        Assert.Throws<InvalidOperationException>(() => _service.List());
        Assert.Throws<InvalidOperationException>(() => _service.Get(entry.Id));
        Assert.Throws<InvalidOperationException>(() => _service.Add(new EntryDraft("x")));
        Assert.Throws<InvalidOperationException>(() => _service.Update(entry.Id, new EntryDraft("x")));
        Assert.Throws<InvalidOperationException>(() => _service.Delete(entry.Id));
    }

    [Fact]
    public void WorksWithTheSqliteStore()
    {
        var directory = Path.Combine(Path.GetTempPath(), "hashkeeper-tests", Guid.NewGuid().ToString("N"));
        try
        {
            var store = new LocalVaultStore(Path.Combine(directory, "vault.db"));
            var service = new VaultEntryService(store, _session);
            var entry = service.Add(new EntryDraft("Netflix", Password: "pw"));
            service.Update(entry.Id, new EntryDraft("Netflix", Password: "pw2"));

            var reopened = new VaultEntryService(new LocalVaultStore(Path.Combine(directory, "vault.db")), _session);

            Assert.Equal("pw2", reopened.Get(entry.Id)!.Password);
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }

    private JsonObject Decrypt(StoredEntry stored)
    {
        var bytes = _session.WithVaultKey(key => CredentialEncryptor.Decrypt(stored.EncryptedData, key, stored.Id.ToString("D")));
        return JsonNode.Parse(bytes)!.AsObject();
    }

    private sealed class FakeTime(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;

        public override DateTimeOffset GetUtcNow() => Now;
    }
}
