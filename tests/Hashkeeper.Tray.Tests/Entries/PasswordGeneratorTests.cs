using Hashkeeper.Tray.Services.Entries;
using Hashkeeper.Tray.Services.Passwords;

namespace Hashkeeper.Tray.Tests.Entries;

public class PasswordGeneratorTests
{
    private readonly PasswordGenerator _generator = new();

    [Theory]
    [InlineData(8)]
    [InlineData(20)]
    [InlineData(64)]
    public void HasTheRequestedLength(int length) =>
        Assert.Equal(length, _generator.Generate(new PasswordOptions(length)).Length);

    [Fact]
    public void ContainsEverySelectedKindOfCharacter()
    {
        for (var i = 0; i < 200; i++)
        {
            var password = _generator.Generate(new PasswordOptions(8));

            Assert.Contains(password, c => PasswordGenerator.Lowercase.Contains(c));
            Assert.Contains(password, c => PasswordGenerator.Uppercase.Contains(c));
            Assert.Contains(password, c => PasswordGenerator.Digits.Contains(c));
            Assert.Contains(password, c => PasswordGenerator.Symbols.Contains(c));
        }
    }

    [Fact]
    public void UsesOnlyTheSelectedKinds()
    {
        var password = _generator.Generate(new PasswordOptions(64, Uppercase: false, Digits: true, Symbols: false));

        Assert.All(password, c => Assert.True(PasswordGenerator.Lowercase.Contains(c) || PasswordGenerator.Digits.Contains(c)));
    }

    [Fact]
    public void LeavesOutLookAlikeCharacters()
    {
        var password = string.Concat(Enumerable.Range(0, 50).Select(_ => _generator.Generate(new PasswordOptions(64))));

        Assert.DoesNotContain(password, c => "lIO01".Contains(c));
    }

    [Fact]
    public void DefaultPasswordsAreNotWeakAndDiffer()
    {
        var first = _generator.Generate(new PasswordOptions());
        var second = _generator.Generate(new PasswordOptions());

        Assert.False(PasswordAudit.IsWeak(first));
        Assert.NotEqual(first, second);
    }

    [Theory]
    [InlineData(7)]
    [InlineData(65)]
    public void RejectsLengthsOutOfRange(int length) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => _generator.Generate(new PasswordOptions(length)));
}
