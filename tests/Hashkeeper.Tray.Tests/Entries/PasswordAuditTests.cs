using Hashkeeper.Tray.Services.Entries;

namespace Hashkeeper.Tray.Tests.Entries;

public class PasswordAuditTests
{
    [Theory]
    [InlineData("")]
    [InlineData("Sh0rt!")]                 // too short
    [InlineData("alllowercaseletters")]    // one kind of character
    [InlineData("lowercaseand12345")]      // two kinds
    public void Weak(string password) => Assert.True(PasswordAudit.IsWeak(password));

    [Theory]
    [InlineData("Lowercase-and-UPPER")]    // lower, upper, symbol
    [InlineData("lowercase-and-12345")]    // lower, digit, symbol
    [InlineData("Correct horse 1 battery")]
    public void NotWeak(string password) => Assert.False(PasswordAudit.IsWeak(password));
}
