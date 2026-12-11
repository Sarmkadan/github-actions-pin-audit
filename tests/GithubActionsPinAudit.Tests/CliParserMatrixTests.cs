using GithubActionsPinAudit.Cli;
using GithubActionsPinAudit.Model;

namespace GithubActionsPinAudit.Tests;

public class CliParserMatrixTests
{
    private static (int Code, string Out, string Err) Run(params string[] args)
    {
        var stdout = new StringWriter();
        var stderr = new StringWriter();
        var code = CliApp.Run(args, stdout, stderr);
        return (code, stdout.ToString(), stderr.ToString());
    }

    [Fact]
    public void Pin_Options_Parsed()
    {
        var o = CliParser.Parse(["pin", "d", "--lockfile", "l.json", "--dry-run", "--resolver", "offline-lockfile"]);

        Assert.Equal(("pin", "d", "l.json", true, "offline-lockfile"), (o.Command, o.Directory, o.LockFile, o.DryRun, o.Resolver));
    }

    [Fact]
    public void Scan_ShortOutputFlag_SetsOutput()
    {
        var o = CliParser.Parse(["scan", "d", "-o", "out.txt"]);

        Assert.Equal("out.txt", o.Output);
    }

    [Fact]
    public void Output_MissingValue_Throws()
    {
        var ex = Assert.Throws<CliUsageException>(() => CliParser.Parse(["scan", "d", "--output"]));

        Assert.Contains("needs a value", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void LockFile_MissingValue_Throws()
    {
        var ex = Assert.Throws<CliUsageException>(() => CliParser.Parse(["pin", "d", "--lockfile"]));

        Assert.Contains("needs a value", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Scan_TwoDirectories_Throws()
    {
        var ex = Assert.Throws<CliUsageException>(() => CliParser.Parse(["scan", "a", "b"]));

        Assert.Contains("Unexpected argument", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Scan_DirectoryAfterOptions_Parsed()
    {
        var o = CliParser.Parse(["scan", "--fail-on", "high", "d"]);

        Assert.Equal(("d", Severity.High), (o.Directory, o.FailOn));
    }

    [Fact]
    public void Scan_OptionValueLooksLikeOption_TakenAsValue()
    {
        // Current behaviour: the value of --output is consumed verbatim, even when it starts with "--".
        // "--format" therefore becomes the output file name and --format keeps its default.
        var o = CliParser.Parse(["scan", "d", "--output", "--format"]);

        Assert.Equal(("d", "--format", OutputFormat.Text), (o.Directory, o.Output, o.Format));
    }

    [Fact]
    public void Pin_ScanOnlyOptionRejected()
    {
        var ex = Assert.Throws<CliUsageException>(() => CliParser.Parse(["pin", "d", "--format", "json"]));

        Assert.Contains("Unknown option", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Scan_PinOnlyOptionRejected()
    {
        var ex = Assert.Throws<CliUsageException>(() => CliParser.Parse(["scan", "d", "--dry-run"]));

        Assert.Contains("Unknown option", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void NoArgs_Throws_MissingCommand()
    {
        var ex = Assert.Throws<CliUsageException>(() => CliParser.Parse([]));

        Assert.Equal("Missing command.", ex.Message);
    }

    [Fact]
    public void UnknownShortOption_Throws()
    {
        var ex = Assert.Throws<CliUsageException>(() => CliParser.Parse(["scan", "d", "-x"]));

        Assert.Contains("Unknown option '-x'", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void DirectoryNamedLikeCommand_TreatedAsDirectory()
    {
        var o = CliParser.Parse(["scan", "pin"]);

        Assert.Equal(("scan", "pin"), (o.Command, o.Directory));
    }

    [Fact]
    public void DashAlone_IsOptionError()
    {
        var ex = Assert.Throws<CliUsageException>(() => CliParser.Parse(["scan", "-"]));

        Assert.Contains("Unknown option '-'", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Defaults_Text_NoFailOn_OfflineResolver()
    {
        var o = CliParser.Parse(["scan", "d"]);

        Assert.Equal(
            (OutputFormat.Text, (Severity?)null, "offline-lockfile", (string?)null, false, (string?)null),
            (o.Format, o.FailOn, o.Resolver, o.LockFile, o.DryRun, o.Output));
    }

    [Fact]
    public void FailOnNone_Parsed_AsNull_EvenAfterEarlierSeverity()
    {
        var o = CliParser.Parse(["scan", "d", "--fail-on", "high", "--fail-on", "none"]);

        Assert.Null(o.FailOn);
    }

    [Theory]
    [InlineData("--help")]
    [InlineData("help")]
    public void CliApp_HelpAndVersion_ExitZeroWithText(string flag)
    {
        var (code, output, err) = Run(flag);

        Assert.Equal(0, code);
        Assert.Contains("Usage:", output, StringComparison.Ordinal);
        Assert.Empty(err);
    }

    [Fact]
    public void CliApp_Version_ExitZeroWithText()
    {
        var (code, output, err) = Run("--version");

        Assert.Equal(0, code);
        Assert.Equal("0.1.0", output.Trim());
        Assert.Empty(err);
    }

    [Fact]
    public void CliApp_HelpWithExtraArgs_ParserRejectsHelpAsCommand()
    {
        var ex = Assert.Throws<CliUsageException>(() => CliParser.Parse(["--help", "scan"]));

        Assert.Equal("Unknown command '--help'.", ex.Message);
    }

    [Fact]
    public void CliApp_HelpWithExtraArgs_StillPrintsUsageWithExitZero()
    {
        // Current behaviour: CliApp checks for --help before parsing, so it wins over the extra arguments.
        // This differs from the parser, which rejects "--help" as a command name.
        var (code, output, err) = Run("--help", "scan");

        Assert.Equal(0, code);
        Assert.Contains("Usage:", output, StringComparison.Ordinal);
        Assert.Empty(err);
    }
}
