using GithubActionsPinAudit.Cli;
using GithubActionsPinAudit.Model;

namespace GithubActionsPinAudit.Tests;

public class SeverityParserTests
{
    [Theory]
    [InlineData("note", Severity.Note)]
    [InlineData("LOW", Severity.Low)]
    [InlineData(" Medium ", Severity.Medium)]
    [InlineData("high", Severity.High)]
    [InlineData("Critical", Severity.Critical)]
    public void TryParse_ValidNames_Parsed(string text, Severity expected)
    {
        var ok = SeverityParser.TryParse(text, out var severity);

        Assert.True(ok);
        Assert.Equal(expected, severity);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("low,medium")]
    [InlineData("note,low")]
    [InlineData("medium,medium")]
    [InlineData("3")]
    [InlineData("-1")]
    [InlineData("+2")]
    [InlineData("severe")]
    [InlineData("high ١")]
    public void TryParse_Invalid_ReturnsFalseAndNote(string? text)
    {
        var ok = SeverityParser.TryParse(text, out var severity);

        Assert.False(ok);
        Assert.Equal(Severity.Note, severity);
    }

    [Fact]
    public void CliParser_FailOnCommaList_Throws()
    {
        Assert.Throws<CliUsageException>(() => CliParser.Parse(["scan", "d", "--fail-on", "low,medium"]));
    }
}
