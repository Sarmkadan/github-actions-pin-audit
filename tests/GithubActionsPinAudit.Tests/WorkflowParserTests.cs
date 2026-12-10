using GithubActionsPinAudit.Model;

namespace GithubActionsPinAudit.Tests;

public class WorkflowParserTests
{
    [Fact]
    public void Parse_FullWorkflow_ExtractsJobsStepsAndLines()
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

        Assert.Equal(["push", "pull_request"], doc.Triggers);
        Assert.Equal(PermissionKind.Scoped, doc.Permissions!.Kind);
        Assert.Equal("read", doc.Permissions.Scopes["contents"]);
        var job = Assert.Single(doc.Jobs);
        Assert.Equal("build", job.Id);
        Assert.Equal(6, job.Line);
        Assert.Equal(2, job.Steps.Count);
        Assert.Equal("Checkout", job.Steps[0].Name);
        Assert.Equal(10, job.Steps[0].Uses!.Line);
        Assert.Equal("0", job.Steps[0].With["fetch-depth"].Value);
        Assert.Equal(13, job.Steps[1].Run!.Line);
    }

    [Fact]
    public void Parse_OnAsMapping_ReturnsEventNames()
    {
        var doc = WorkflowParser.Parse("x.yml", "on:\n  pull_request_target:\n  workflow_dispatch:\njobs: {}\n");

        Assert.Equal(["pull_request_target", "workflow_dispatch"], doc.Triggers);
        Assert.Equal(1, doc.TriggersLine);
    }

    [Fact]
    public void Parse_WriteAllScalar_IsWriteAllKind()
    {
        var doc = WorkflowParser.Parse("x.yml", "on: push\npermissions: write-all\njobs: {}\n");

        Assert.Equal(PermissionKind.WriteAll, doc.Permissions!.Kind);
        Assert.Equal(2, doc.Permissions.Line);
    }

    [Fact]
    public void Parse_InvalidYaml_ThrowsWithLine()
    {
        var ex = Assert.Throws<WorkflowParseException>(() =>
            WorkflowParser.Parse("x.yml", "on: push\njobs:\n  a: [unclosed\n  b: 1\n"));

        Assert.True(ex.Line >= 3);
    }

    [Fact]
    public void Parse_ScalarRoot_Throws()
    {
        Assert.Throws<WorkflowParseException>(() => WorkflowParser.Parse("x.yml", "just text"));
    }

    [Fact]
    public void Parse_EmptyDocument_ReturnsEmptyModel()
    {
        var doc = WorkflowParser.Parse("x.yml", "");

        Assert.Empty(doc.Jobs);
        Assert.Null(doc.Permissions);
    }

    [Fact]
    public void Parse_LiteralBlockRun_MapsContentLinesToSource()
    {
        var doc = WorkflowParser.Parse("x.yml", "jobs:\n  a:\n    steps:\n      - run: |\n          one\n          two\n");

        var run = doc.Jobs[0].Steps[0].Run!;
        Assert.Equal(4, run.Line);
        Assert.Equal(6, run.TryFindLine(doc.Source, "two", run.StartIndex, out _));
    }

    [Fact]
    public void TryFindLine_FoldedRun_ReturnsSourceLineOfJoinedText()
    {
        var doc = WorkflowParser.Parse("x.yml", "jobs:\n  a:\n    steps:\n      - run: >\n          one\n          two\n");

        var run = doc.Jobs[0].Steps[0].Run!;
        Assert.Equal(5, run.TryFindLine(doc.Source, "one", run.StartIndex, out _));
        Assert.Equal(6, run.TryFindLine(doc.Source, "two", run.StartIndex, out _));
    }

    [Fact]
    public void TryFindLine_CrlfSource_CountsLinesByLineFeed()
    {
        var doc = WorkflowParser.Parse("x.yml", "jobs:\r\n  a:\r\n    steps:\r\n      - run: |\r\n          one\r\n          two\r\n");

        var run = doc.Jobs[0].Steps[0].Run!;
        Assert.Equal(6, run.TryFindLine(doc.Source, "two", run.StartIndex, out _));
    }

    [Fact]
    public void TryFindLine_RepeatedText_AdvancesWithMatchEnd()
    {
        var doc = WorkflowParser.Parse("x.yml", "jobs:\n  a:\n    steps:\n      - run: >\n          same\n          same\n");

        var run = doc.Jobs[0].Steps[0].Run!;
        var first = run.TryFindLine(doc.Source, "same", run.StartIndex, out var end);
        var second = run.TryFindLine(doc.Source, "same", end, out _);

        Assert.Equal([5, 6], [first, second]);
    }

    [Fact]
    public void TryFindLine_TextOutsideScalar_ReturnsNull()
    {
        var doc = WorkflowParser.Parse("x.yml", "jobs:\n  a:\n    steps:\n      - name: other\n        run: echo one\n");

        var run = doc.Jobs[0].Steps[0].Run!;
        Assert.Null(run.TryFindLine(doc.Source, "other", run.StartIndex, out _));
    }
}
