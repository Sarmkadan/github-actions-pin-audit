using GithubActionsPinAudit.Cli;
using GithubActionsPinAudit.Model;

namespace GithubActionsPinAudit.Tests;

public class CliTests
{
    private static (int Code, string Out, string Err) Run(params string[] args)
    {
        var stdout = new StringWriter();
        var stderr = new StringWriter();
        var code = CliApp.Run(args, stdout, stderr);
        return (code, stdout.ToString(), stderr.ToString());
    }

    [Fact]
    public void Parser_ScanOptions_Parsed()
    {
        var o = CliParser.Parse(["scan", "repo", "--format", "SARIF", "--fail-on", "medium"]);

        Assert.Equal(("scan", "repo", OutputFormat.Sarif, Severity.Medium), (o.Command, o.Directory, o.Format, o.FailOn));
    }

    [Theory]
    [InlineData("scan")]
    [InlineData("scan", "d", "--format", "xml")]
    [InlineData("scan", "d", "--fail-on", "severe")]
    [InlineData("pin", "d", "--resolver", "github-api")]
    [InlineData("scan", "d", "--lockfile", "x")]
    [InlineData("deploy", "d")]
    public void Parser_InvalidArgs_Throw(params string[] args)
    {
        Assert.Throws<CliUsageException>(() => CliParser.Parse(args));
    }

    [Fact]
    public void Scan_FailOnHigh_WithHighFindings_ExitsOne()
    {
        var (code, output, _) = Run("scan", Scan.Fixture("insecure"), "--fail-on", "high");

        Assert.Equal(1, code);
        Assert.Contains("GHA004", output, StringComparison.Ordinal);
    }

    [Fact]
    public void Scan_WithoutFailOn_ExitsZero()
    {
        Assert.Equal(0, Run("scan", Scan.Fixture("insecure")).Code);
    }

    [Fact]
    public void Scan_SecureFixtureWithFailOnLow_ExitsZero()
    {
        var (code, output, _) = Run("scan", Scan.Fixture("secure"), "--fail-on", "low", "--format", "json");

        Assert.Equal(0, code);
        Assert.Equal("[]", output.Trim());
    }

    [Fact]
    public void Scan_MissingDirectory_ExitsTwo()
    {
        var (code, _, err) = Run("scan", "/nonexistent/" + Guid.NewGuid());

        Assert.Equal(2, code);
        Assert.Contains("not found", err, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Pin_WithLockFile_RewritesWorkflowsAndThenScanIsPinned()
    {
        using var dir = TempDir.CopyOf("insecure");
        dir.Write(".github/actions-lock.json",
            $"{{ \"actions/checkout@v4\": \"{Scan.Sha}\", \"actions/setup-dotnet@v4\": \"{Scan.Sha2}\" }}");

        var (code, output, _) = Run("pin", dir.Path, "--resolver", "offline-lockfile");

        Assert.Equal(0, code);
        Assert.Contains("2 reference(s) pinned", output, StringComparison.Ordinal);
        var ci = File.ReadAllText(Path.Combine(dir.Path, ".github", "workflows", "ci.yml"));
        Assert.Contains($"actions/setup-dotnet@{Scan.Sha2} # v4", ci, StringComparison.Ordinal);
        var rescan = new Rules.RuleRunner([new Rules.UnpinnedActionRule()]).ScanDirectory(dir.Path);
        Assert.Empty(rescan);
    }

    [Fact]
    public void Pin_DryRun_DoesNotWrite()
    {
        using var dir = TempDir.CopyOf("insecure");
        var path = Path.Combine(dir.Path, ".github", "workflows", "ci.yml");
        var before = File.ReadAllText(path);
        dir.Write("lock.json", $"{{ \"actions/checkout@v4\": \"{Scan.Sha}\" }}");

        var (code, _, err) = Run("pin", dir.Path, "--lockfile", Path.Combine(dir.Path, "lock.json"), "--dry-run");

        Assert.Equal(1, code);
        Assert.Contains("no lock entry for 'actions/setup-dotnet@v4'", err, StringComparison.Ordinal);
        Assert.Equal(before, File.ReadAllText(path));
    }

    [Fact]
    public void Pin_MissingLockFile_ExitsTwo()
    {
        using var dir = TempDir.CopyOf("insecure");

        Assert.Equal(2, Run("pin", dir.Path).Code);
    }
}
