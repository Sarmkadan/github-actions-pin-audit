using System.Text.Json;
using GithubActionsPinAudit.Cli;
using GithubActionsPinAudit.Model;
using GithubActionsPinAudit.Pinning;

namespace GithubActionsPinAudit.Tests;

public class CliBehaviourTests
{
    private static (int Code, string Out, string Err) Run(params string[] args)
    {
        var stdout = new StringWriter();
        var stderr = new StringWriter();
        var code = CliApp.Run(args, stdout, stderr);
        return (code, stdout.ToString(), stderr.ToString());
    }

    private static (int Code, string Out, string Err) RunWithResolver(IShaResolver resolver, params string[] args)
    {
        var stdout = new StringWriter();
        var stderr = new StringWriter();
        var code = CliApp.Run(args, stdout, stderr, resolver);
        return (code, stdout.ToString(), stderr.ToString());
    }

    [Theory]
    [InlineData("--help")]
    [InlineData("-h")]
    [InlineData("help")]
    public void Help_Variants_PrintUsageToStdout(string flag)
    {
        var (code, output, err) = Run(flag);

        Assert.Equal(0, code);
        Assert.Contains("Usage:", output, StringComparison.Ordinal);
        Assert.Contains("gha-audit scan <dir>", output, StringComparison.Ordinal);
        Assert.Empty(err);
    }

    [Fact]
    public void Version_PrintsCliAppVersion()
    {
        var (code, output, _) = Run("--version");

        Assert.Equal(0, code);
        Assert.Equal(CliApp.Version, output.Trim());
    }

    [Fact]
    public void NoArgs_ExitsTwoWithUsageOnStderr()
    {
        var (code, output, err) = Run();

        Assert.Equal(2, code);
        Assert.Contains("error: Missing command.", err, StringComparison.Ordinal);
        Assert.Contains("Usage:", err, StringComparison.Ordinal);
        Assert.Empty(output);
    }

    [Theory]
    [InlineData("Option '--format' needs a value.", "scan", "d", "--format")]
    [InlineData("Unexpected argument 'b'.", "scan", "a", "b")]
    [InlineData("Unknown option '--format' for 'pin'.", "pin", "d", "--format", "json")]
    [InlineData("Unknown option '--dry-run' for 'scan'.", "scan", "d", "--dry-run")]
    [InlineData("'scan' needs a directory argument.", "scan")]
    public void Parser_Messages(string expected, params string[] args)
    {
        var ex = Assert.Throws<CliUsageException>(() => CliParser.Parse(args));

        Assert.Equal(expected, ex.Message);
    }

    [Fact]
    public void Parser_FailOnNone_IsNull()
    {
        var o = CliParser.Parse(["scan", "d", "--fail-on", "none"]);

        Assert.Null(o.FailOn);
    }

    [Fact]
    public void Parser_ShortOutputAlias_Parsed()
    {
        var o = CliParser.Parse(["scan", "d", "-o", "x"]);

        Assert.Equal("x", o.Output);
    }

    [Fact]
    public void Scan_OutputFile_WritesReportAndKeepsStdoutEmpty()
    {
        using var dir = new TempDir();
        var outputPath = Path.Combine(dir.Path, "r.sarif");

        var (code, output, _) = Run("scan", Scan.Fixture("insecure"), "--format", "sarif", "--output", outputPath);

        Assert.Equal(0, code);
        Assert.Empty(output);
        using var doc = JsonDocument.Parse(File.ReadAllText(outputPath));
        Assert.True(doc.RootElement.GetProperty("runs")[0].GetProperty("results").GetArrayLength() > 0);
    }

    [Fact]
    public void Scan_OutputIntoMissingDirectory_CreatesDirectoryAndExitsZero()
    {
        using var dir = new TempDir();
        var outputPath = Path.Combine(dir.Path, "missing", "r.sarif");

        var (code, _, _) = Run("scan", Scan.Fixture("insecure"), "--output", outputPath);

        Assert.Equal(0, code);
        Assert.True(File.Exists(outputPath));
    }

    [Fact]
    public void Scan_FailOnCritical_WritesFailingLineToStderr()
    {
        var (code, _, err) = Run("scan", Scan.Fixture("insecure"), "--fail-on", "critical");

        Assert.Equal(1, code);
        Assert.Contains("Failing: findings at or above 'critical'.", err, StringComparison.Ordinal);
    }

    [Fact]
    public void Scan_FailOnCritical_OnlyHighFindings_ExitsZero()
    {
        using var dir = new TempDir();
        dir.Write(".github/workflows/ci.yml", "jobs:\n  a:\n    steps:\n      - uses: actions/checkout@v4\n");

        var (code, _, _) = Run("scan", dir.Path, "--fail-on", "critical");

        Assert.Equal(0, code);
    }

    [Fact]
    public void Scan_InvalidYaml_ReportsGha000AndFailsOnHigh()
    {
        using var dir = new TempDir();
        dir.Write(".github/workflows/bad.yml", "jobs: [\n");

        var (code, output, _) = Run("scan", dir.Path, "--fail-on", "high");

        Assert.Equal(1, code);
        Assert.Contains("GHA000", output, StringComparison.Ordinal);
    }

    [Fact]
    public void Scan_EmptyDirectory_ReportsZeroFiles()
    {
        using var dir = new TempDir();

        var (code, output, _) = Run("scan", dir.Path);

        Assert.Equal(0, code);
        Assert.Contains("0 finding(s) in 0 workflow file(s).", output, StringComparison.Ordinal);
    }

    [Fact]
    public void Pin_ResolverOverride_NeedsNoLockFile()
    {
        using var dir = TempDir.CopyOf("insecure");
        var resolver = new FakeShaResolver()
            .Add("actions/checkout", "v4", Scan.Sha)
            .Add("actions/setup-dotnet", "v4", Scan.Sha2);

        var (code, output, _) = RunWithResolver(resolver, "pin", dir.Path);

        Assert.Equal(0, code);
        Assert.Contains(".github/workflows/ci.yml:7: actions/checkout@v4 -> actions/checkout@" + Scan.Sha, output, StringComparison.Ordinal);
    }

    [Fact]
    public void Pin_NothingResolvable_ExitsOneWithSummary()
    {
        using var dir = TempDir.CopyOf("insecure");

        var (code, output, _) = RunWithResolver(new FakeShaResolver(), "pin", dir.Path);

        Assert.Equal(1, code);
        Assert.Contains("0 reference(s) pinned, 2 unresolved.", output, StringComparison.Ordinal);
    }

    [Fact]
    public void Pin_DryRun_SummaryMentionsDryRun()
    {
        using var dir = TempDir.CopyOf("insecure");
        dir.Write("lock.json", $"{{ \"actions/checkout@v4\": \"{Scan.Sha}\", \"actions/setup-dotnet@v4\": \"{Scan.Sha2}\" }}");

        var (_, output, _) = Run("pin", dir.Path, "--lockfile", Path.Combine(dir.Path, "lock.json"), "--dry-run");

        Assert.Contains("(dry run)", output, StringComparison.Ordinal);
    }

    [Fact]
    public void Pin_MalformedLockFile_ExitsTwoWithReason()
    {
        using var dir = TempDir.CopyOf("insecure");
        dir.Write(".github/actions-lock.json", "[1,2]");

        var (code, _, err) = Run("pin", dir.Path);

        Assert.Equal(2, code);
        Assert.Contains("not a JSON object", err, StringComparison.Ordinal);
    }

    [Fact]
    public void Pin_LockFileWithShortSha_ExitsTwo()
    {
        using var dir = TempDir.CopyOf("insecure");
        dir.Write(".github/actions-lock.json", "{ \"actions/checkout@v4\": \"11bd719\" }");

        var (code, _, err) = Run("pin", dir.Path);

        Assert.Equal(2, code);
        Assert.Contains("not a 40-character commit SHA", err, StringComparison.Ordinal);
    }
}
