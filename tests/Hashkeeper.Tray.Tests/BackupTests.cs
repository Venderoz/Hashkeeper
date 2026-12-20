using System.IO;
using System.Text.Json.Nodes;
using Hashkeeper.Tray.Services.ExportImport;
using Hashkeeper.Tray.Services.Entries;
using Hashkeeper.Tray.ViewModels;

namespace Hashkeeper.Tray.Tests;

/// <summary>HK-52: encrypted export and import (docs/crypto.md §10.1).</summary>
public sealed class BackupTests : IDisposable
{
    private const string ExportPassword = "export passphrase 1";

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "hashkeeper-tests", Guid.NewGuid().ToString("N"));
    private readonly FakeVaultSession _sourceSession = FakeVaultSession.CreateUnlocked();
    private readonly FakeVaultSession _targetSession = FakeVaultSession.CreateUnlocked();
    private readonly VaultEntryService _source;
    private readonly VaultEntryService _target;

    public BackupTests()
    {
        Directory.CreateDirectory(_directory);
        _source = new VaultEntryService(new FakeLocalVaultStore(), _sourceSession, TimeProvider.System);
        _target = new VaultEntryService(new FakeLocalVaultStore(), _targetSession, TimeProvider.System);
    }

    public void Dispose()
    {
        _sourceSession.Dispose();
        _targetSession.Dispose();
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    private string ExportPath => Path.Combine(_directory, "backup.hkexport");

    [Fact]
    public void ExportThenImport_CopiesAllEntriesIntoAnotherVault()
    {
        _source.Add(new EntryDraft("Netflix", "https://netflix.com", "user@example.test", "pw-netflix-123", "family plan"));
        _source.Add(new EntryDraft("Bank", null, null, "pw-bank-456", null));

        Assert.Equal(2, new VaultBackupService(_source, TimeProvider.System).Export(ExportPath, ExportPassword));
        var result = new VaultBackupService(_target, TimeProvider.System).Import(ExportPath, ExportPassword);

        Assert.Equal(new ImportResult(true, 2, 0), result);
        var imported = _target.List().Select(s => _target.Get(s.Id)!).OrderBy(e => e.Name).ToList();
        Assert.Equal(["Bank", "Netflix"], imported.Select(e => e.Name));
        Assert.Equal("pw-netflix-123", imported[1].Password);
        Assert.Equal("family plan", imported[1].Notes);
        Assert.Equal("https://netflix.com", imported[1].WebsiteUrl);
    }

    [Fact]
    public void ExportFile_HoldsNoPlaintext_AndDescribesItsKdf()
    {
        _source.Add(new EntryDraft("Netflix", "https://netflix.com", "user@example.test", "pw-netflix-123", null));

        new VaultBackupService(_source, TimeProvider.System).Export(ExportPath, ExportPassword);

        var text = File.ReadAllText(ExportPath);
        Assert.DoesNotContain("Netflix", text);
        Assert.DoesNotContain("pw-netflix-123", text);
        Assert.DoesNotContain("\\u002B", text);
        var file = JsonNode.Parse(text)!;
        Assert.Equal("hashkeeper-export", (string?)file["format"]);
        Assert.Equal(1, (int?)file["version"]);
        Assert.Equal("argon2id", (string?)file["kdf"]!["name"]);
        Assert.Equal(16, Convert.FromBase64String((string)file["kdf"]!["salt"]!).Length);
    }

    [Fact]
    public void ImportTwice_SkipsWhatIsAlreadyThere()
    {
        _source.Add(new EntryDraft("Netflix", null, "user", "pw-netflix-123", null));
        new VaultBackupService(_source, TimeProvider.System).Export(ExportPath, ExportPassword);
        var backup = new VaultBackupService(_target, TimeProvider.System);

        backup.Import(ExportPath, ExportPassword);
        var second = backup.Import(ExportPath, ExportPassword);

        Assert.Equal(new ImportResult(true, 0, 1), second);
        Assert.Single(_target.List());
    }

    [Fact]
    public void WrongPassword_ImportsNothing()
    {
        _source.Add(new EntryDraft("Netflix", null, null, "pw-netflix-123", null));
        new VaultBackupService(_source, TimeProvider.System).Export(ExportPath, ExportPassword);

        var result = new VaultBackupService(_target, TimeProvider.System).Import(ExportPath, "not the export password");

        Assert.Equal(ImportResult.WrongPassword, result);
        Assert.Empty(_target.List());
    }

    [Fact]
    public void TamperedData_LooksLikeAWrongPassword()
    {
        _source.Add(new EntryDraft("Netflix", null, null, "pw-netflix-123", null));
        new VaultBackupService(_source, TimeProvider.System).Export(ExportPath, ExportPassword);
        var file = JsonNode.Parse(File.ReadAllText(ExportPath))!;
        var data = Convert.FromBase64String((string)file["data"]!);
        data[^1] ^= 1;
        file["data"] = Convert.ToBase64String(data);
        File.WriteAllText(ExportPath, file.ToJsonString());

        Assert.Equal(ImportResult.WrongPassword, new VaultBackupService(_target, TimeProvider.System).Import(ExportPath, ExportPassword));
    }

    [Theory]
    [InlineData("not json at all")]
    [InlineData("""{"format":"something-else","version":1}""")]
    [InlineData("""{"format":"hashkeeper-export","version":2,"kdf":{"name":"argon2id","parallelism":1},"data":""}""")]
    [InlineData("""{"format":"hashkeeper-export","version":1,"kdf":{"name":"argon2id","iterations":1,"memoryKiB":8,"parallelism":1,"salt":"AAAAAAAAAAAAAAAAAAAAAA=="},"data":"AA=="}""")]
    public void NotAnExportFile_OrWeakParameters_IsRefused(string content)
    {
        File.WriteAllText(ExportPath, content);

        Assert.Throws<InvalidDataException>(() => new VaultBackupService(_target, TimeProvider.System).Import(ExportPath, ExportPassword));
    }

    [Fact]
    public void ShortExportPassword_IsRefused()
    {
        Assert.Throws<ArgumentException>(() => new VaultBackupService(_source, TimeProvider.System).Export(ExportPath, "short"));
    }

    // ---- view models ----

    [Fact]
    public async Task ExportViewModel_ChoosesAFile_ValidatesAndExports()
    {
        _source.Add(new EntryDraft("Netflix", null, null, "pw-netflix-123", null));
        var dialogs = new FakeFileDialogService { ExportPath = ExportPath };
        var viewModel = new ExportViewModel(new VaultBackupService(_source, TimeProvider.System), dialogs, TimeProvider.System);

        viewModel.ChooseFileCommand.Execute(null);
        Assert.Equal(ExportPath, viewModel.FilePath);
        Assert.EndsWith(".hkexport", dialogs.SuggestedName);

        viewModel.Password = "short";
        Assert.Equal("Use at least 12 characters.", viewModel.ValidationMessage);
        viewModel.Password = ExportPassword;
        viewModel.Confirmation = "different text here";
        Assert.False(viewModel.ExportCommand.CanExecute(null));
        viewModel.Confirmation = ExportPassword;
        Assert.True(viewModel.ExportCommand.CanExecute(null));

        await viewModel.ExportCommand.ExecuteAsync(null);

        Assert.True(viewModel.IsDone);
        Assert.Equal("Close", viewModel.CloseText);
        Assert.Equal("Exported 1 entry to backup.hkexport.", viewModel.ResultMessage);
        Assert.True(File.Exists(ExportPath));
    }

    [Fact]
    public async Task ImportViewModel_ReportsAddedAndSkipped_AndWrongPassword()
    {
        _source.Add(new EntryDraft("Netflix", null, null, "pw-netflix-123", null));
        _source.Add(new EntryDraft("Bank", null, null, "pw-bank-456", null));
        new VaultBackupService(_source, TimeProvider.System).Export(ExportPath, ExportPassword);
        _target.Add(new EntryDraft("Bank", null, null, "pw-bank-456", null));
        var dialogs = new FakeFileDialogService { ImportPath = ExportPath };
        var backup = new VaultBackupService(_target, TimeProvider.System);

        var wrong = new ImportViewModel(backup, dialogs);
        wrong.ChooseFileCommand.Execute(null);
        wrong.Password = "not the export password";
        await wrong.ImportCommand.ExecuteAsync(null);
        Assert.Equal(ImportViewModel.WrongPasswordMessage, wrong.ErrorMessage);
        Assert.Equal("", wrong.Password);

        var viewModel = new ImportViewModel(backup, dialogs);
        viewModel.ChooseFileCommand.Execute(null);
        viewModel.Password = ExportPassword;
        await viewModel.ImportCommand.ExecuteAsync(null);

        Assert.Equal("Imported 1 entry; skipped 1 already in the vault.", viewModel.ResultMessage);
        Assert.True(viewModel.IsDone);
    }

    [Fact]
    public async Task ImportViewModel_InvalidFile_ShowsAnError()
    {
        File.WriteAllText(ExportPath, "not json at all");
        var viewModel = new ImportViewModel(new VaultBackupService(_target, TimeProvider.System), new FakeFileDialogService { ImportPath = ExportPath });
        viewModel.ChooseFileCommand.Execute(null);
        viewModel.Password = ExportPassword;

        await viewModel.ImportCommand.ExecuteAsync(null);

        Assert.StartsWith("The import failed:", viewModel.ErrorMessage);
        Assert.False(viewModel.IsDone);
    }
}
