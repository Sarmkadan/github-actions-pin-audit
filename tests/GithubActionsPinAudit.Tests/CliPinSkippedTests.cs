using GithubActionsPinAudit.Cli;

namespace GithubActionsPinAudit.Tests;

public class CliPinSkippedTests
{
    private const string GoodWorkflow = "jobs:\n  a:\n    steps:\n      - uses: actions/checkout@v4\n";
    private const string BadWorkflow = "jobs: [\n";

    private static FakeShaResolver Resolver() => new FakeShaResolver().Add("actions/checkout", "v4", Scan.Sha);

    [Fact]
    public void Pin_InvalidYamlFile_ExitsOneAndReportsSkipped()
    {
        using var dir = new TempDir();
        var goodPath = dir.Write(".github/workflows/good.yml", GoodWorkflow);
        var badPath = dir.Write(".github/workflows/bad.yml", BadWorkflow);
        var stdout = new StringWriter();
        var stderr = new StringWriter();

        var code = CliApp.Run(new[] { "pin", dir.Path }, stdout, stderr, Resolver());

        Assert.Equal(1, code);
        Assert.Contains("1 reference(s) pinned, 0 unresolved. 1 file(s) skipped (invalid YAML).", stdout.ToString());
        Assert.Contains(".github/workflows/bad.yml:", stderr.ToString());
        Assert.Contains("skipped", stderr.ToString());
        Assert.Contains(Scan.Sha, File.ReadAllText(goodPath));
        Assert.Equal(BadWorkflow, File.ReadAllText(badPath));
    }

    [Fact]
    public void Pin_AllFilesValid_SummaryUnchanged()
    {
        using var dir = new TempDir();
        dir.Write(".github/workflows/good.yml", GoodWorkflow);
        var stdout = new StringWriter();
        var stderr = new StringWriter();

        var code = CliApp.Run(new[] { "pin", dir.Path }, stdout, stderr, Resolver());

        Assert.Equal(0, code);
        Assert.EndsWith("1 reference(s) pinned, 0 unresolved." + Environment.NewLine, stdout.ToString());
    }
}
