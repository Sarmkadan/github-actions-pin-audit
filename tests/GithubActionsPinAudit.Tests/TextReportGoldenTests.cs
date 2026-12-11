using GithubActionsPinAudit.Output;
using GithubActionsPinAudit.Rules;

namespace GithubActionsPinAudit.Tests;

public class TextReportGoldenTests
{
    [Fact]
    public void Insecure_Fixture_MatchesSnapshot()
    {
        var runner = new RuleRunner(RuleRunner.DefaultRules());
        var findings = runner.ScanDirectory(Scan.Fixture("insecure"));
        var files = RuleRunner.DiscoverWorkflows(Scan.Fixture("insecure"));

        var sw = new StringWriter();
        TextReportWriter.Write(sw, findings, files.Count);

        var actual = sw.ToString().Replace("\r\n", "\n", StringComparison.Ordinal);
        var golden = Path.Combine(AppContext.BaseDirectory, "Fixtures", "golden", "insecure.txt");
        var expected = File.ReadAllText(golden).Replace("\r\n", "\n", StringComparison.Ordinal);
        Assert.Equal(expected, actual);
    }
}
