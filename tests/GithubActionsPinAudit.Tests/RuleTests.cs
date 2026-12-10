using GithubActionsPinAudit.Model;
using GithubActionsPinAudit.Rules;

namespace GithubActionsPinAudit.Tests;

public class UnpinnedActionRuleTests
{
    private readonly UnpinnedActionRule _rule = new();

    [Fact]
    public void Evaluate_TagRef_ReportsHighOnUsesLine()
    {
        var findings = Scan.Text("jobs:\n  a:\n    steps:\n      - uses: actions/checkout@v4\n", _rule);

        var f = Assert.Single(findings);
        Assert.Equal("GHA001", f.RuleId);
        Assert.Equal(Severity.High, f.Severity);
        Assert.Equal(4, f.Line);
        Assert.Contains("actions/checkout@v4", f.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Evaluate_FullSha_NoFinding()
    {
        Assert.Empty(Scan.Text($"jobs:\n  a:\n    steps:\n      - uses: actions/checkout@{Scan.Sha}\n", _rule));
    }

    [Fact]
    public void Evaluate_ShortSha_IsStillUnpinned()
    {
        Assert.Single(Scan.Text("jobs:\n  a:\n    steps:\n      - uses: actions/checkout@11bd719\n", _rule));
    }

    [Fact]
    public void Evaluate_LocalAction_Ignored()
    {
        Assert.Empty(Scan.Text("jobs:\n  a:\n    steps:\n      - uses: ./.github/actions/setup\n", _rule));
    }

    [Theory]
    [InlineData("docker://alpine:3.19", 1)]
    [InlineData("docker://alpine@sha256:4bcff63911fcb4448bd4fdacec207030997caf25e9bea4045fa6c8c44de311d1", 0)]
    public void Evaluate_DockerRefs_RequireDigest(string uses, int expected)
    {
        Assert.Equal(expected, Scan.Text($"jobs:\n  a:\n    steps:\n      - uses: {uses}\n", _rule).Count);
    }

    [Fact]
    public void Evaluate_ReusableWorkflowOnJob_Reported()
    {
        var findings = Scan.Text("jobs:\n  call:\n    uses: org/repo/.github/workflows/build.yml@main\n", _rule);

        Assert.Equal(3, Assert.Single(findings).Line);
    }

    [Fact]
    public void Evaluate_NoRef_Reported()
    {
        var f = Assert.Single(Scan.Text("jobs:\n  a:\n    steps:\n      - uses: actions/checkout\n", _rule));
        Assert.Contains("no ref", f.Message, StringComparison.Ordinal);
    }
}

public class PermissionRuleTests
{
    [Fact]
    public void MissingPermissions_NoTopLevelBlock_Reported()
    {
        var f = Assert.Single(Scan.Text("on: push\njobs:\n  a:\n    runs-on: x\n", new MissingPermissionsRule()));

        Assert.Equal("GHA002", f.RuleId);
        Assert.Equal(Severity.Medium, f.Severity);
        Assert.Contains("'a'", f.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void MissingPermissions_AllJobsDeclare_NotReported()
    {
        Assert.Empty(Scan.Text("on: push\njobs:\n  a:\n    permissions: {}\n  b:\n    permissions:\n      contents: read\n", new MissingPermissionsRule()));
    }

    [Fact]
    public void MissingPermissions_EmptyTopLevelMap_NotReported()
    {
        Assert.Empty(Scan.Text("on: push\npermissions: {}\njobs:\n  a:\n    runs-on: x\n", new MissingPermissionsRule()));
    }

    [Fact]
    public void WriteAll_TopAndJobLevel_BothReported()
    {
        var findings = Scan.Text("on: push\npermissions: write-all\njobs:\n  a:\n    permissions: write-all\n", new WriteAllPermissionsRule());

        Assert.Equal([2, 5], findings.Select(f => f.Line));
        Assert.All(findings, f => Assert.Equal("GHA003", f.RuleId));
    }

    [Fact]
    public void WriteAll_ReadAll_NotReported()
    {
        Assert.Empty(Scan.Text("on: push\npermissions: read-all\njobs: {}\n", new WriteAllPermissionsRule()));
    }

    [Fact]
    public void MissingPermissions_ReportsOnTriggersLine()
    {
        var f = Assert.Single(Scan.Text("name: CI\non:\n  push:\njobs:\n  a:\n    runs-on: x\n", new MissingPermissionsRule()));

        Assert.Equal(2, f.Line);
    }

    [Fact]
    public void MissingPermissions_NoTriggersKey_ReportsLine1()
    {
        var f = Assert.Single(Scan.Text("jobs:\n  a:\n    runs-on: x\n", new MissingPermissionsRule()));

        Assert.Equal(1, f.Line);
    }

    [Fact]
    public void MissingPermissions_ReusableCallWithoutPermissions_Reported()
    {
        const string yaml = """
            on: push
            jobs:
              a:
                uses: org/repo/.github/workflows/b.yml@main
              b:
                uses: org/repo/.github/workflows/c.yml@main
                permissions:
                  contents: read
            """;

        var f = Assert.Single(Scan.Text(yaml, new MissingPermissionsRule()));
        Assert.Contains("'a'", f.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("'b'", f.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void MissingPermissions_ReusableCallWithJobPermissions_NotReported()
    {
        const string yaml = """
            on: push
            jobs:
              call:
                uses: org/repo/.github/workflows/b.yml@main
                permissions:
                  contents: read
            """;

        Assert.Empty(Scan.Text(yaml, new MissingPermissionsRule()));
    }

    [Theory]
    [InlineData("pull_request_target", "contents")]
    [InlineData("pull_request_target", "packages")]
    [InlineData("pull_request_target", "actions")]
    [InlineData("pull_request_target", "id-token")]
    [InlineData("pull_request_target", "security-events")]
    [InlineData("pull_request_target", "pull-requests")]
    [InlineData("issue_comment", "contents")]
    public void WriteScoped_HighRiskScopeInRiskyTrigger_High(string trigger, string scope)
    {
        var f = Assert.Single(Scan.Text($"on: {trigger}\npermissions:\n  {scope}: write\njobs: {{}}\n", new WriteAllPermissionsRule()));

        Assert.Equal(Severity.High, f.Severity);
        Assert.Equal(2, f.Line);
        Assert.Contains($"'{scope}'", f.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void WriteScoped_JobLevelHighRiskInRiskyTrigger_HighOnJobLine()
    {
        const string yaml = """
            on: pull_request_target
            jobs:
              a:
                permissions:
                  contents: write
                steps: []
            """;

        var f = Assert.Single(Scan.Text(yaml, new WriteAllPermissionsRule()));

        Assert.Equal(Severity.High, f.Severity);
        Assert.Equal(4, f.Line);
        Assert.Contains("Job 'a'", f.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void WriteScoped_HighRiskScopeInPushWorkflow_Low()
    {
        var f = Assert.Single(Scan.Text("on: push\npermissions:\n  contents: write\njobs: {}\n", new WriteAllPermissionsRule()));

        Assert.Equal(Severity.Low, f.Severity);
        Assert.Equal(2, f.Line);
    }

    [Fact]
    public void WriteScoped_LowRiskScopeInRiskyTrigger_Low()
    {
        var f = Assert.Single(Scan.Text("on: pull_request_target\npermissions:\n  issues: write\n  contents: read\njobs: {}\n", new WriteAllPermissionsRule()));

        Assert.Equal(Severity.Low, f.Severity);
        Assert.Equal(2, f.Line);
    }

    [Fact]
    public void WriteScoped_MixedWritesInRiskyTrigger_HighListsEveryWrite()
    {
        var f = Assert.Single(Scan.Text("on: pull_request_target\npermissions:\n  issues: write\n  contents: write\njobs: {}\n", new WriteAllPermissionsRule()));

        Assert.Equal(Severity.High, f.Severity);
        Assert.Contains("'issues'", f.Message, StringComparison.Ordinal);
        Assert.Contains("'contents'", f.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void WriteScoped_MultipleWritesOutsideRiskyTrigger_SingleLowFinding()
    {
        var f = Assert.Single(Scan.Text("on: push\npermissions:\n  issues: write\n  pull-requests: write\njobs: {}\n", new WriteAllPermissionsRule()));

        Assert.Equal(Severity.Low, f.Severity);
        Assert.Contains("'issues'", f.Message, StringComparison.Ordinal);
        Assert.Contains("'pull-requests'", f.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void WriteScoped_ReadAndNoneOnly_NotReported()
    {
        Assert.Empty(Scan.Text("on: pull_request_target\npermissions:\n  contents: read\n  issues: none\njobs: {}\n", new WriteAllPermissionsRule()));
    }
}

public class InvalidPermissionsRuleTests
{
    private readonly InvalidPermissionsRule _rule = new();

    [Theory]
    [InlineData("on: push\npermissions: writeall\njobs: {}\n")]
    [InlineData("on: push\npermissions: read\njobs: {}\n")]
    [InlineData("on: push\npermissions:\njobs: {}\n")]
    [InlineData("on: push\npermissions:\n  - contents\njobs: {}\n")]
    public void Evaluate_InvalidTopLevelValue_ReportsPermissionsLine(string yaml)
    {
        var f = Assert.Single(Scan.Text(yaml, _rule));

        Assert.Equal("GHA006", f.RuleId);
        Assert.Equal(Severity.Medium, f.Severity);
        Assert.Equal(2, f.Line);
    }

    [Fact]
    public void Evaluate_InvalidJobLevelValue_ReportsJobPermissionsLine()
    {
        var f = Assert.Single(Scan.Text("on: push\njobs:\n  a:\n    permissions: read\n    steps: []\n", _rule));

        Assert.Equal(4, f.Line);
        Assert.Contains("Job 'a'", f.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("on: push\npermissions: read-all\njobs: {}\n")]
    [InlineData("on: push\npermissions: write-all\njobs: {}\n")]
    [InlineData("on: push\npermissions: {}\njobs: {}\n")]
    [InlineData("on: push\npermissions:\n  contents: read\njobs: {}\n")]
    public void Evaluate_ValidValue_NotReported(string yaml)
    {
        Assert.Empty(Scan.Text(yaml, _rule));
    }

    [Fact]
    public void DefaultRules_IncludesGha006()
    {
        Assert.Contains(RuleRunner.DefaultRules(), r => r.Id == "GHA006");
    }
}

public class PullRequestTargetCheckoutRuleTests
{
    private readonly PullRequestTargetCheckoutRule _rule = new();

    [Fact]
    public void Evaluate_CheckoutOfHeadSha_ReportsCriticalOnRefLine()
    {
        const string yaml = """
            on: pull_request_target
            jobs:
              t:
                steps:
                  - uses: actions/checkout@v4
                    with:
                      ref: ${{ github.event.pull_request.head.sha }}
            """;

        var f = Assert.Single(Scan.Text(yaml, _rule));
        Assert.Equal(Severity.Critical, f.Severity);
        Assert.Equal(7, f.Line);
    }

    [Fact]
    public void Evaluate_PullRequestTrigger_NotReported()
    {
        const string yaml = "on: pull_request\njobs:\n  t:\n    steps:\n      - uses: actions/checkout@v4\n        with:\n          ref: ${{ github.event.pull_request.head.sha }}\n";

        Assert.Empty(Scan.Text(yaml, _rule));
    }

    [Fact]
    public void Evaluate_DefaultCheckout_NotReported()
    {
        Assert.Empty(Scan.Text("on: [pull_request_target]\njobs:\n  t:\n    steps:\n      - uses: actions/checkout@v4\n", _rule));
    }

    [Fact]
    public void Evaluate_HeadRepositoryInput_Reported()
    {
        const string yaml = "on:\n  pull_request_target:\njobs:\n  t:\n    steps:\n      - uses: actions/checkout@v4\n        with:\n          repository: ${{ github.event.pull_request.head.repo.full_name }}\n";

        Assert.Single(Scan.Text(yaml, _rule));
    }
}

public class ScriptInjectionRuleTests
{
    private readonly ScriptInjectionRule _rule = new();

    [Fact]
    public void Evaluate_EventInBlockScript_ReportsExactLine()
    {
        const string yaml = """
            jobs:
              a:
                steps:
                  - name: Greet
                    run: |
                      echo start
                      echo "${{ github.event.issue.title }}"
            """;

        var f = Assert.Single(Scan.Text(yaml, _rule));
        Assert.Equal(7, f.Line);
        Assert.Contains("TITLE", f.Fix, StringComparison.Ordinal);
    }

    [Fact]
    public void Evaluate_HeadRefInlineRun_Reported()
    {
        var f = Assert.Single(Scan.Text("jobs:\n  a:\n    steps:\n      - run: git checkout ${{ github.head_ref }}\n", _rule));
        Assert.Equal(4, f.Line);
    }

    [Fact]
    public void Evaluate_SafeContexts_NotReported()
    {
        Assert.Empty(Scan.Text("jobs:\n  a:\n    steps:\n      - run: echo ${{ github.sha }} ${{ matrix.os }} \"$TITLE\"\n", _rule));
    }

    [Fact]
    public void Evaluate_EventInEnvOnly_NotReported()
    {
        const string yaml = "jobs:\n  a:\n    steps:\n      - env:\n          T: ${{ github.event.issue.title }}\n        run: echo \"$T\"\n";

        Assert.Empty(Scan.Text(yaml, _rule));
    }

    [Fact]
    public void Evaluate_TwoExpressionsOnOneLine_ReportsBoth()
    {
        var findings = Scan.Text("jobs:\n  a:\n    steps:\n      - run: echo ${{ github.event.comment.body }} ${{ github.event.pull_request.title }}\n", _rule);

        Assert.Equal(2, findings.Count);
    }

    [Fact]
    public void Evaluate_FoldedRun_ReportsExpressionSourceLine()
    {
        const string yaml = """
            jobs:
              a:
                steps:
                  - run: >
                      echo one
                      echo two
                      echo "${{ github.event.issue.title }}"
            """;

        Assert.Equal(7, Assert.Single(Scan.Text(yaml, _rule)).Line);
    }

    [Fact]
    public void Evaluate_RepeatedExpressionInFoldedRun_ReportsEachSourceLine()
    {
        const string yaml = """
            jobs:
              a:
                steps:
                  - run: >
                      echo ${{ github.event.issue.title }}
                      echo ${{ github.event.issue.title }}
            """;

        var findings = Scan.Text(yaml, _rule);

        Assert.Equal([5, 6], findings.Select(f => f.Line));
    }

    [Fact]
    public void Evaluate_StripLiteralRun_ReportsExpressionSourceLine()
    {
        const string yaml = """
            jobs:
              a:
                steps:
                  - run: |-
                      echo one
                      echo "${{ github.event.issue.title }}"
            """;

        Assert.Equal(6, Assert.Single(Scan.Text(yaml, _rule)).Line);
    }

    [Fact]
    public void Evaluate_MultiLineDoubleQuotedRun_ReportsExpressionSourceLine()
    {
        const string yaml = """
            jobs:
              a:
                steps:
                  - run: "echo one
                      echo ${{ github.event.issue.title }}"
            """;

        Assert.Equal(5, Assert.Single(Scan.Text(yaml, _rule)).Line);
    }

    [Fact]
    public void Evaluate_CrlfLineEndings_ReportsExpressionSourceLine()
    {
        const string yaml = "jobs:\r\n  a:\r\n    steps:\r\n      - run: |\r\n          echo one\r\n          echo \"${{ github.event.issue.title }}\"\r\n";

        Assert.Equal(6, Assert.Single(Scan.Text(yaml, _rule)).Line);
    }

    [Fact]
    public void Evaluate_BlockWithLeadingEmptyLines_ReportsExpressionSourceLine()
    {
        const string yaml = "jobs:\n  a:\n    steps:\n      - run: |\n\n\n          echo one\n          echo \"${{ github.event.issue.title }}\"\n";

        Assert.Equal(8, Assert.Single(Scan.Text(yaml, _rule)).Line);
    }

    [Fact]
    public void Evaluate_BlockWithIndentationIndicatorAndLeadingEmptyLine_ReportsExpressionSourceLine()
    {
        const string yaml = "jobs:\n  a:\n    steps:\n      - run: |2\n\n          echo one\n          echo \"${{ github.event.issue.title }}\"\n";

        Assert.Equal(7, Assert.Single(Scan.Text(yaml, _rule)).Line);
    }

    [Theory]
    [InlineData("${{ github.event.issue.title }}", "High")]
    [InlineData("${{github.event.issue.title}}", "High")]
    [InlineData("${{  github.event.issue.title  }}", "High")]
    [InlineData("${{ github.event.pull_request.head.ref }}", "High")]
    [InlineData("${{ github.event.commits[0].message }}", "High")]
    [InlineData("${{ github.event.commits[*].author.email }}", "High")]
    [InlineData("${{ github.event['issue']['title'] }}", "High")]
    [InlineData("${{ github.event.label.name }}", "High")]
    [InlineData("${{ github.event.pages[0].page_name }}", "High")]
    [InlineData("${{ toJSON(github.event) }}", "High")]
    [InlineData("${{ format('{0}', github.event.issue.title) }}", "High")]
    [InlineData("${{ github.head_ref }}", "High")]
    [InlineData("${{ github.event.foo.bar }}", "Medium")]
    [InlineData("${{ github.event.pull_request.number }}", "None")]
    [InlineData("${{ github.event.repository.id }}", "None")]
    [InlineData("${{ github.event.pull_request.head.sha }}", "None")]
    [InlineData("${{ github.sha }}", "None")]
    [InlineData("${{ github.event.inputs.version }}", "Low")]
    [InlineData("${{ inputs.version }}", "Low")]
    [InlineData("${{ format('{0}', inputs.version) }}", "Low")]
    public void Evaluate_Expression_ReportsExpectedSeverity(string expression, string expected)
    {
        const string header = "on: workflow_dispatch\njobs:\n  a:\n    steps:\n      - run: |\n          echo ";
        var findings = Scan.Text(header + expression + "\n", _rule);

        if (expected == "None")
        {
            Assert.Empty(findings);
            return;
        }

        Assert.Equal(Enum.Parse<Severity>(expected), Assert.Single(findings).Severity);
    }

    [Fact]
    public void Evaluate_InputsOnPushWorkflow_NotReported()
    {
        Assert.Empty(Scan.Text("on: push\njobs:\n  a:\n    steps:\n      - run: echo ${{ inputs.version }}\n", _rule));
    }

    [Fact]
    public void Evaluate_IndexedPath_SuggestsEnvNameOfLastField()
    {
        var f = Assert.Single(Scan.Text("jobs:\n  a:\n    steps:\n      - run: echo ${{ github.event.commits[0].message }}\n", _rule));

        Assert.Contains("MESSAGE", f.Fix, StringComparison.Ordinal);
    }
}
