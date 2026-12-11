using GithubActionsPinAudit.Cli;
using GithubActionsPinAudit.Model;

namespace GithubActionsPinAudit.Tests;

public class CliParserSyntaxTests
{
    [Theory]
    [InlineData("text,sarif")]
    [InlineData("json,sarif")]
    [InlineData("text,text")]
    [InlineData("2")]
    public void Format_CommaList_Throws(string format)
    {
        Assert.Throws<CliUsageException>(() => CliParser.Parse(["scan", "d", "--format", format]));
    }

    [Fact]
    public void Format_EqualsSyntax_Parsed()
    {
        var o = CliParser.Parse(["scan", "d", "--format=SARIF", "--fail-on=medium", "--output=r.sarif"]);

        Assert.Equal((OutputFormat.Sarif, Severity.Medium, "r.sarif"), (o.Format, o.FailOn, o.Output));
    }

    [Fact]
    public void Output_EqualsWithEqualsInValue_KeepsRest()
    {
        var o = CliParser.Parse(["scan", "d", "--output=a=b.json"]);

        Assert.Equal("a=b.json", o.Output);
    }

    [Fact]
    public void Pin_LockfileEquals_Parsed()
    {
        var o = CliParser.Parse(["pin", "d", "--lockfile=lock/actions.json"]);

        Assert.Equal("lock/actions.json", o.LockFile);
    }

    [Fact]
    public void DryRun_WithInlineValue_Throws()
    {
        var ex = Assert.Throws<CliUsageException>(() => CliParser.Parse(["pin", "d", "--dry-run=true"]));

        Assert.Equal("Option '--dry-run' does not take a value.", ex.Message);
    }

    [Fact]
    public void DoubleDash_AllowsDashDirectory()
    {
        var o = CliParser.Parse(["scan", "--", "-weird"]);

        Assert.Equal("-weird", o.Directory);
    }

    [Fact]
    public void DoubleDash_SecondPositional_Throws()
    {
        Assert.Throws<CliUsageException>(() => CliParser.Parse(["scan", "d", "--", "e"]));
    }

    [Fact]
    public void UnknownFormat_MessageListsFormats()
    {
        var ex = Assert.Throws<CliUsageException>(() => CliParser.Parse(["scan", "d", "--format", "xml"]));

        Assert.Equal("Unknown format 'xml'. Use text, json or sarif.", ex.Message);
    }
}
