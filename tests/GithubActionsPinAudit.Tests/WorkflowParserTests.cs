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
        Assert.Equal(6, run.SourceLineOf(1));
    }
}
