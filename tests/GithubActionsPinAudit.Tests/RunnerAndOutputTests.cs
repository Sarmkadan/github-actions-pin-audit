using System.Text.Json;
using GithubActionsPinAudit.Model;
using GithubActionsPinAudit.Output;
using GithubActionsPinAudit.Rules;

namespace GithubActionsPinAudit.Tests;

public class RuleRunnerTests
{
    private readonly RuleRunner _runner = new(RuleRunner.DefaultRules());

    [Fact]
    public void ScanDirectory_InsecureFixture_FindsEveryRule()
    {
        var findings = _runner.ScanDirectory(Scan.Fixture("insecure"));

        Assert.Equal(["GHA001", "GHA002", "GHA003", "GHA004", "GHA005"], findings.Select(f => f.RuleId).Distinct().Order());
        Assert.Contains(findings, f => f is { RuleId: "GHA005", File: ".github/workflows/ci.yml", Line: 14 });
        Assert.Contains(findings, f => f is { RuleId: "GHA004", File: ".github/workflows/prt.yml", Line: 12 });
    }

    [Fact]
    public void ScanDirectory_SecureFixture_IsClean()
    {
        Assert.Empty(_runner.ScanDirectory(Scan.Fixture("secure")));
    }

    [Fact]
    public void ScanDirectory_ResultsAreSortedByFileThenLine()
    {
        var findings = _runner.ScanDirectory(Scan.Fixture("insecure"));

        var sorted = findings.OrderBy(f => f.File, StringComparer.Ordinal).ThenBy(f => f.Line).ToList();
        Assert.Equal(sorted, findings);
    }

    [Fact]
    public void ScanText_InvalidYaml_ReturnsParseFinding()
    {
        var f = Assert.Single(_runner.ScanText("bad.yml", "jobs: [\n"));
        Assert.Equal(RuleRunner.ParseErrorRuleId, f.RuleId);
    }

    [Fact]
    public void DiscoverWorkflows_WithoutGithubDir_ScansYamlRecursively()
    {
        using var dir = new TempDir();
        dir.Write("a/one.yml", "on: push\njobs: {}\n");
        dir.Write("b/two.yaml", "on: push\njobs: {}\n");
        dir.Write("readme.txt", "x");

        Assert.Equal(2, RuleRunner.DiscoverWorkflows(dir.Path).Count);
    }

    [Fact]
    public void DiscoverWorkflows_MissingDir_Throws()
    {
        Assert.Throws<DirectoryNotFoundException>(() => RuleRunner.DiscoverWorkflows("/nonexistent/" + Guid.NewGuid()));
    }
}

public class OutputTests
{
    private static readonly Finding Sample = new("GHA001", Severity.High, ".github/workflows/ci.yml", 7, "msg \"quoted\"", "pin it");

    [Fact]
    public void Sarif_ContainsRulesResultsAndLocation()
    {
        var sw = new StringWriter();
        SarifWriter.Write(sw, [Sample], RuleRunner.DefaultRules(), "0.1.0");

        using var doc = JsonDocument.Parse(sw.ToString());
        var run = doc.RootElement.GetProperty("runs")[0];
        Assert.Equal("2.1.0", doc.RootElement.GetProperty("version").GetString());
        Assert.Equal(6, run.GetProperty("tool").GetProperty("driver").GetProperty("rules").GetArrayLength());
        var result = run.GetProperty("results")[0];
        Assert.Equal("error", result.GetProperty("level").GetString());
        var location = result.GetProperty("locations")[0].GetProperty("physicalLocation");
        Assert.Equal(".github/workflows/ci.yml", location.GetProperty("artifactLocation").GetProperty("uri").GetString());
        Assert.Equal(7, location.GetProperty("region").GetProperty("startLine").GetInt32());
    }

    [Theory]
    [InlineData(Severity.Critical, "error")]
    [InlineData(Severity.Medium, "warning")]
    [InlineData(Severity.Low, "note")]
    public void Sarif_LevelMapping(Severity severity, string level)
    {
        Assert.Equal(level, SarifWriter.ToLevel(severity));
    }

    [Fact]
    public void Json_RoundTripsFields()
    {
        var sw = new StringWriter();
        JsonReportWriter.Write(sw, [Sample]);

        using var doc = JsonDocument.Parse(sw.ToString());
        var item = doc.RootElement[0];
        Assert.Equal("high", item.GetProperty("severity").GetString());
        Assert.Equal("msg \"quoted\"", item.GetProperty("message").GetString());
        Assert.Equal(7, item.GetProperty("line").GetInt32());
    }

    [Fact]
    public void Text_IncludesLocationAndSummary()
    {
        var sw = new StringWriter();
        TextReportWriter.Write(sw, [Sample], 3);

        var text = sw.ToString();
        Assert.Contains(".github/workflows/ci.yml:7: high GHA001", text, StringComparison.Ordinal);
        Assert.Contains("1 finding(s) in 3 workflow file(s) (1 high).", text, StringComparison.Ordinal);
    }
}
