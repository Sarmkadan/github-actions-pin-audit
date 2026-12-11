using System.Text.Json;
using System.Xml.Linq;
using GithubActionsPinAudit.Cli;

namespace GithubActionsPinAudit.Tests;

public class VersionTests
{
    private static readonly string RepoRoot = FindRepoRoot();

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "github-actions-pin-audit.slnx")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException($"Repository root not found above {AppContext.BaseDirectory}.");
    }

    private static XDocument LoadCsproj() =>
        XDocument.Load(Path.Combine(RepoRoot, "src", "GithubActionsPinAudit", "GithubActionsPinAudit.csproj"));

    [Fact]
    public void Version_MatchesCsprojVersion()
    {
        var csprojVersion = LoadCsproj().Descendants("Version").Single().Value.Trim();

        Assert.Equal(csprojVersion, CliApp.Version);
    }

    [Fact]
    public void Version_HasNoBuildMetadata()
    {
        Assert.DoesNotContain("+", CliApp.Version, StringComparison.Ordinal);
        Assert.Matches(@"^\d+\.\d+\.\d+(-[0-9A-Za-z.-]+)?$", CliApp.Version);
    }

    [Fact]
    public void VersionFlag_PrintsSameValue()
    {
        var stdout = new StringWriter();

        var code = CliApp.Run(["--version"], stdout, new StringWriter());

        Assert.Equal(0, code);
        Assert.Equal(CliApp.Version, stdout.ToString().Trim());
    }

    [Fact]
    public void Sarif_FromCli_ReportsSameVersion()
    {
        var stdout = new StringWriter();

        var code = CliApp.Run(["scan", Scan.Fixture("secure"), "--format", "sarif"], stdout, new StringWriter());

        Assert.Equal(0, code);
        using var doc = JsonDocument.Parse(stdout.ToString());
        var version = doc.RootElement
            .GetProperty("runs")[0]
            .GetProperty("tool")
            .GetProperty("driver")
            .GetProperty("version")
            .GetString();
        Assert.Equal(CliApp.Version, version);
    }

    [Fact]
    public void Csproj_HasRepositoryMetadata()
    {
        var csproj = LoadCsproj();

        foreach (var element in new[] { "RepositoryUrl", "PackageProjectUrl", "RollForward" })
        {
            var value = csproj.Descendants(element).SingleOrDefault()?.Value.Trim();
            Assert.False(string.IsNullOrEmpty(value), $"<{element}> is missing or empty in the csproj.");
        }
    }
}
