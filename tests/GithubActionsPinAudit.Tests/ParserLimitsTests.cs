using GithubActionsPinAudit.Model;
using GithubActionsPinAudit.Rules;

namespace GithubActionsPinAudit.Tests;

public class ParserLimitsTests
{
    [Fact]
    public void Parse_DeepFlowSequence_ThrowsParseException()
    {
        var source = "a: " + new string('[', 100_000);

        var ex = Assert.Throws<WorkflowParseException>(() => WorkflowParser.Parse("x.yml", source));

        Assert.Contains("nested deeper", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Parse_DeepBlockMapping_ThrowsParseException()
    {
        var source = string.Join('\n', Enumerable.Range(0, 150).Select(i => new string(' ', i) + "k:"));

        var ex = Assert.Throws<WorkflowParseException>(() => WorkflowParser.Parse("x.yml", source));

        Assert.Contains("nested deeper", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Parse_DepthAtLimit_Succeeds()
    {
        var source = string.Join('\n', Enumerable.Range(0, 50).Select(i => new string(' ', i) + "k:"));

        var doc = WorkflowParser.Parse("x.yml", source);

        Assert.NotNull(doc);
    }

    [Fact]
    public void Parse_OversizedSource_ThrowsOnLineOne()
    {
        var source = string.Concat(Enumerable.Repeat("# x\n", WorkflowParser.MaxSourceLength / 4 + 1));

        var ex = Assert.Throws<WorkflowParseException>(() => WorkflowParser.Parse("x.yml", source));

        Assert.Equal(1, ex.Line);
        Assert.Contains("larger than", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ScanText_DeepNesting_ReturnsGha000()
    {
        var source = "a: " + new string('[', 100_000);

        var findings = new RuleRunner(RuleRunner.DefaultRules()).ScanText("x.yml", source);

        var finding = Assert.Single(findings);
        Assert.Equal("GHA000", finding.RuleId);
    }

    [Fact]
    public void Parse_RealisticWorkflow_Unaffected()
    {
        const string yaml = """
            name: CI
            on: [push, pull_request]
            permissions:
              contents: read
            jobs:
              build:
                runs-on: ubuntu-latest
                steps:
                  - name: Checkout
                    uses: actions/checkout@v4
                    with:
                      fetch-depth: 0
                  - run: echo hi
            """;

        var doc = WorkflowParser.Parse("ci.yml", yaml);

        var job = Assert.Single(doc.Jobs);
        Assert.Equal(2, job.Steps.Count);
    }
}
