using GithubActionsPinAudit.Pinning;
using GithubActionsPinAudit.Rules;

namespace GithubActionsPinAudit.Tests;

public class FullShaTests
{
    [Theory]
    [InlineData(Scan.Sha)]
    [InlineData("11BD71901BBE5B1630CEEA73D27597364C9AF683")]
    public void IsFullSha_Valid(string value)
    {
        Assert.True(ActionRef.IsFullSha(value));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("11bd71901bbe5b1630ceea73d27597364c9af68")]
    [InlineData("11bd71901bbe5b1630ceea73d27597364c9af6831")]
    [InlineData(Scan.Sha + "\n")]
    [InlineData("\n" + Scan.Sha)]
    [InlineData(Scan.Sha + " ")]
    [InlineData("11bd71901bbe5b1630ceea73d27597364c9af68g")]
    [InlineData("11bd71901bbe5b1630ceea73d27597364c9af68١")]
    public void IsFullSha_Invalid(string? value)
    {
        Assert.False(ActionRef.IsFullSha(value));
    }

    [Fact]
    public void LockFileResolver_ShaWithTrailingNewline_Throws()
    {
        Assert.Throws<FormatException>(() => new LockFileResolver(new Dictionary<string, string> { ["a/b@v1"] = Scan.Sha + "\n" }));
    }

    [Fact]
    public void IsPinned_RefWithTrailingNewline_False()
    {
        Assert.False(new ActionRef("a", "b", "", Scan.Sha + "\n").IsPinned);
    }
}
