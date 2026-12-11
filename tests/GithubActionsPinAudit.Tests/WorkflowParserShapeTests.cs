using GithubActionsPinAudit.Model;

namespace GithubActionsPinAudit.Tests;

public class WorkflowParserShapeTests
{
    [Fact]
    public void Triggers_ScalarOn_SingleEvent()
    {
        var doc = WorkflowParser.Parse("wf.yml", "on: push\njobs: {}\n");

        Assert.Equal(["push"], doc.Triggers);
        Assert.Equal(1, doc.TriggersLine);
    }

    [Fact]
    public void Triggers_SequenceOn_KeepsSourceOrder()
    {
        var doc = WorkflowParser.Parse("wf.yml", "on: [push, pull_request, workflow_dispatch]\njobs: {}\n");

        Assert.Equal(["push", "pull_request", "workflow_dispatch"], doc.Triggers);
    }

    [Fact]
    public void Triggers_QuotedOnKey_IsRecognised()
    {
        var doc = WorkflowParser.Parse("wf.yml", "\"on\": push\njobs: {}\n");

        Assert.Equal(["push"], doc.Triggers);
        Assert.Equal(1, doc.TriggersLine);
    }

    [Fact]
    public void Triggers_TrueKey_IsRecognisedAsYaml11On()
    {
        var doc = WorkflowParser.Parse("wf.yml", "true: push\njobs: {}\n");

        Assert.Equal(["push"], doc.Triggers);
        Assert.Equal(1, doc.TriggersLine);
    }

    [Fact]
    public void Triggers_Missing_DefaultsToEmptyAndLine1()
    {
        var doc = WorkflowParser.Parse("wf.yml", "name: CI\njobs: {}\n");

        Assert.Empty(doc.Triggers);
        Assert.Equal(1, doc.TriggersLine);
    }

    [Fact]
    public void Triggers_EmptyValue_IsEmptyAndKeepsKeyLine()
    {
        var doc = WorkflowParser.Parse("wf.yml", "name: CI\non:\njobs: {}\n");

        Assert.Empty(doc.Triggers);
        Assert.Equal(2, doc.TriggersLine);
    }

    [Fact]
    public void Triggers_MappingWithNullValues_ReturnsKeys()
    {
        var doc = WorkflowParser.Parse("wf.yml", "on:\n  push:\n  pull_request:\njobs: {}\n");

        Assert.Equal(["push", "pull_request"], doc.Triggers);
    }

    [Fact]
    public void TriggersLine_PointsAtOnKey()
    {
        var doc = WorkflowParser.Parse("wf.yml", "name: CI\n\n# comment\non:\n  push:\njobs: {}\n");

        Assert.Equal(4, doc.TriggersLine);
    }

    [Fact]
    public void Permissions_ReadAll_IsReadAllKind()
    {
        var doc = WorkflowParser.Parse("wf.yml", "on: push\npermissions: read-all\njobs: {}\n");

        Assert.Equal(PermissionKind.ReadAll, doc.Permissions!.Kind);
        Assert.Empty(doc.Permissions.Scopes);
    }

    [Fact]
    public void Permissions_EmptyFlowMap_IsScopedWithNoScopes()
    {
        var doc = WorkflowParser.Parse("wf.yml", "on: push\npermissions: {}\njobs: {}\n");

        Assert.Equal(PermissionKind.Scoped, doc.Permissions!.Kind);
        Assert.Empty(doc.Permissions.Scopes);
    }

    [Fact]
    public void Permissions_NullValue_IsUnknownKindWithNoScopes()
    {
        // A bare "permissions:" is an empty scalar, not a mapping, so it falls into the scalar branch.
        var doc = WorkflowParser.Parse("wf.yml", "on: push\npermissions:\njobs: {}\n");

        Assert.Equal(PermissionKind.Unknown, doc.Permissions!.Kind);
        Assert.Equal(2, doc.Permissions.Line);
        Assert.Empty(doc.Permissions.Scopes);
    }

    [Fact]
    public void Permissions_ScopedMapping_ReadsLevels()
    {
        var doc = WorkflowParser.Parse("wf.yml", "on: push\npermissions:\n  contents: read\n  id-token: write\njobs: {}\n");

        Assert.Equal(PermissionKind.Scoped, doc.Permissions!.Kind);
        Assert.Equal(2, doc.Permissions.Scopes.Count);
        Assert.Equal("read", doc.Permissions.Scopes["contents"]);
        Assert.Equal("write", doc.Permissions.Scopes["id-token"]);
    }

    [Fact]
    public void Permissions_JobLevelAndTopLevelIndependent()
    {
        const string yaml = """
            on: push
            permissions: write-all
            jobs:
              build:
                permissions:
                  contents: read
                steps: []
              release:
                steps: []
            """;

        var doc = WorkflowParser.Parse("wf.yml", yaml);

        Assert.Equal(PermissionKind.WriteAll, doc.Permissions!.Kind);
        Assert.Equal(PermissionKind.Scoped, doc.Jobs[0].Permissions!.Kind);
        Assert.Equal("read", doc.Jobs[0].Permissions!.Scopes["contents"]);
        Assert.Null(doc.Jobs[1].Permissions);
    }

    [Fact]
    public void Permissions_UnknownScalar_IsUnknownKind()
    {
        var doc = WorkflowParser.Parse("wf.yml", "on: push\npermissions: maybe\njobs: {}\n");

        Assert.Equal(PermissionKind.Unknown, doc.Permissions!.Kind);
        Assert.Empty(doc.Permissions.Scopes);
    }

    [Fact]
    public void Jobs_NonMappingJobValue_Skipped()
    {
        var doc = WorkflowParser.Parse("wf.yml", "on: push\njobs:\n  a: null\n  b: {steps: []}\n");

        var job = Assert.Single(doc.Jobs);
        Assert.Equal("b", job.Id);
    }

    [Fact]
    public void Steps_NonMappingItems_Skipped()
    {
        const string yaml = """
            on: push
            jobs:
              a:
                steps:
                  - run: one
                  - just text
                  - 5
                  - run: two
            """;

        var job = Assert.Single(WorkflowParser.Parse("wf.yml", yaml).Jobs);

        Assert.Equal(["one", "two"], job.Steps.Select(s => s.Run!.Value));
    }

    [Fact]
    public void Step_IndexSkipsNonMappingEntries()
    {
        const string yaml = """
            on: push
            jobs:
              a:
                steps:
                  - run: one
                  - just text
                  - run: two
            """;

        var job = Assert.Single(WorkflowParser.Parse("wf.yml", yaml).Jobs);

        Assert.Equal([0, 1], job.Steps.Select(s => s.Index));
    }

    [Fact]
    public void Step_LabelFallbacks_NameThenUsesThenStepNumber()
    {
        const string yaml = """
            on: push
            jobs:
              a:
                steps:
                  - name: Named
                    uses: actions/checkout@v4
                  - uses: actions/setup-node@v4
                  - run: echo hi
                  - run: echo again
            """;

        var steps = Assert.Single(WorkflowParser.Parse("wf.yml", yaml).Jobs).Steps;

        Assert.Equal("Named", steps[0].Label);
        Assert.Equal("actions/setup-node@v4", steps[1].Label);
        Assert.Equal("step #3", steps[2].Label);
        Assert.Equal("step #4", steps[3].Label);
    }
}
