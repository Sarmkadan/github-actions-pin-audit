using GithubActionsPinAudit.Model;
using GithubActionsPinAudit.Rules;

namespace GithubActionsPinAudit.Tests;

public class SourceLineMappingTests
{
    private const string Tainted = "${{ github.event.issue.title }}";

    [Fact]
    public void Plain_SingleLine_UsesKeyLine()
    {
        var doc = WorkflowParser.Parse("x.yml", "jobs:\n  a:\n    steps:\n      - run: echo one two\n");

        var run = FirstRun(doc);
        Assert.Equal(4, run.Line);
        Assert.Equal(4, run.TryFindLine(doc.Source, "two", run.StartIndex, out _));
    }

    [Fact]
    public void DoubleQuoted_SingleLine_ReportsKeyLine()
    {
        var yaml = $"jobs:\n  a:\n    steps:\n      - run: \"echo {Tainted}\"\n";

        Assert.Equal([4], FindingLines(yaml));
    }

    [Fact]
    public void SingleQuoted_SingleLine_ReportsKeyLine()
    {
        var yaml = $"jobs:\n  a:\n    steps:\n      - run: 'echo {Tainted}'\n";

        Assert.Equal([4], FindingLines(yaml));
    }

    [Fact]
    public void LiteralStrip_ReportsContentLine()
    {
        var yaml = $"jobs:\n  a:\n    steps:\n      - run: |-\n          one\n          {Tainted}\n";

        Assert.Equal([6], FindingLines(yaml));
    }

    [Fact]
    public void LiteralKeep_TrailingBlankLines_ReportsContentLine()
    {
        var yaml = $"jobs:\n  a:\n    steps:\n      - run: |+\n          one\n          {Tainted}\n\n\n";

        Assert.Equal([6], FindingLines(yaml));
    }

    [Fact]
    public void LiteralWithIndentIndicator_ReportsContentLine()
    {
        var yaml = $"jobs:\n  a:\n    steps:\n      - run: |2\n          one\n            {Tainted}\n";

        var doc = WorkflowParser.Parse("x.yml", yaml);
        Assert.Equal([6], FindingLines(yaml));
        Assert.Equal(5, FirstRun(doc).TryFindLine(doc.Source, "one", FirstRun(doc).StartIndex, out _));
    }

    [Fact]
    public void LiteralFirstLineBlank_ContentStartsOnLaterLine()
    {
        var yaml = $"jobs:\n  a:\n    steps:\n      - run: |\n\n          one\n          {Tainted}\n";

        var doc = WorkflowParser.Parse("x.yml", yaml);
        var run = FirstRun(doc);
        Assert.Equal(6, run.TryFindLine(doc.Source, "one", run.StartIndex, out _));
        Assert.Equal([7], FindingLines(yaml));
    }

    [Fact]
    public void Literal_CrLfLineEndings_ReportsContentLine()
    {
        var yaml = $"jobs:\r\n  a:\r\n    steps:\r\n      - run: |\r\n          one\r\n          {Tainted}\r\n";

        var doc = WorkflowParser.Parse("x.yml", yaml);
        var run = FirstRun(doc);
        Assert.DoesNotContain('\r', run.Value);
        Assert.Equal([6], FindingLines(yaml));
    }

    [Fact]
    public void Literal_InsideSecondJobSecondStep_ReportsFarFromFileStart()
    {
        var yaml = $"""
            name: x
            on: push
            jobs:
              first:
                runs-on: ubuntu-latest
                steps:
                  - run: echo ok
              second:
                runs-on: ubuntu-latest
                steps:
                  - uses: actions/checkout@v4
                  - name: Greet
                    run: |
                      echo start
                      echo "{Tainted}"
            """;

        var doc = WorkflowParser.Parse("x.yml", yaml);
        Assert.Equal(13, doc.Jobs[1].Steps[1].Run!.Line);
        Assert.Equal([15], Rule().Evaluate(doc).Select(f => f.Line).ToList());
    }

    [Fact]
    public void Plain_MultiLineContinuation_ReportsFirstLine()
    {
        var yaml = $"jobs:\n  a:\n    steps:\n      - run: echo {Tainted}\n          && echo done\n";

        var findings = Rule().Evaluate(WorkflowParser.Parse("x.yml", yaml)).ToList();
        Assert.Equal([4], findings.Select(f => f.Line));
    }

    [Fact]
    public void Plain_MultiLineContinuation_ExpressionOnContinuationLine()
    {
        var yaml = $"jobs:\n  a:\n    steps:\n      - run: echo one\n          && echo {Tainted}\n";

        Assert.Equal([5], FindingLines(yaml));
    }

    [Fact]
    public void DoubleQuotedMultiline_EscapedNewline_ReportsPhysicalLine()
    {
        // The value holds a real LF, but the source is one physical line, so the expression is on line 4.
        var yaml = $"jobs:\n  a:\n    steps:\n      - run: \"echo one\\necho \\\"{Tainted}\\\"\"\n";

        var doc = WorkflowParser.Parse("x.yml", yaml);
        Assert.Contains('\n', FirstRun(doc).Value);
        Assert.Equal([4], FindingLines(yaml));
    }

    [Fact]
    public void DoubleQuotedMultiline_PhysicalLineBreak_ReportsContinuationLine()
    {
        var yaml = $"jobs:\n  a:\n    steps:\n      - run: \"echo one\n          echo {Tainted}\"\n";

        Assert.Equal([5], FindingLines(yaml));
    }

    private static ScriptInjectionRule Rule() => new();

    private static YamlValue FirstRun(WorkflowDocument doc) => doc.Jobs[0].Steps[0].Run!;

    private static List<int> FindingLines(string yaml) =>
        Rule().Evaluate(WorkflowParser.Parse("x.yml", yaml)).Select(f => f.Line).ToList();
}
