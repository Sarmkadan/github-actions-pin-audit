using GithubActionsPinAudit.Model;
using GithubActionsPinAudit.Rules;

namespace GithubActionsPinAudit.Tests;

public class RuleEdgeCaseTests
{
    private readonly UnpinnedActionRule _unpinned = new();
    private readonly MissingPermissionsRule _missing = new();

    [Fact]
    public void Unpinned_UppercaseFullSha_NotReported()
    {
        Assert.Empty(Scan.Text($"jobs:\n  a:\n    steps:\n      - uses: actions/checkout@{Scan.Sha.ToUpperInvariant()}\n", _unpinned));
    }

    [Fact]
    public void Unpinned_Message_ContainsRefAndJobAndStepLabel()
    {
        const string yaml = """
            jobs:
              build:
                steps:
                  - name: Checkout
                    uses: actions/checkout@v4
            """;

        var f = Assert.Single(Scan.Text(yaml, _unpinned));

        Assert.Contains("mutable ref 'v4'", f.Message, StringComparison.Ordinal);
        Assert.Contains("job 'build'", f.Message, StringComparison.Ordinal);
        Assert.Contains("step 'Checkout'", f.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Unpinned_Fix_SuggestsTargetWithSubPath()
    {
        var f = Assert.Single(Scan.Text("jobs:\n  a:\n    steps:\n      - uses: github/codeql-action/init@v3\n", _unpinned));

        Assert.Contains("github/codeql-action/init@<40-char-sha> # v3", f.Fix, StringComparison.Ordinal);
    }

    [Fact]
    public void Unpinned_NoRef_FixSaysVersionPlaceholder()
    {
        var f = Assert.Single(Scan.Text("jobs:\n  a:\n    steps:\n      - uses: actions/checkout\n", _unpinned));

        Assert.Contains("actions/checkout@<40-char-sha> # version", f.Fix, StringComparison.Ordinal);
    }

    [Fact]
    public void Unpinned_SameActionTwice_ReportedTwiceOnEachLine()
    {
        const string yaml = """
            jobs:
              a:
                steps:
                  - uses: actions/checkout@v4
                  - run: echo hi
                  - uses: actions/checkout@v4
            """;

        var findings = Scan.Text(yaml, _unpinned);

        Assert.Equal([4, 6], findings.Select(f => f.Line));
        Assert.All(findings, f => Assert.Contains("actions/checkout@v4", f.Message, StringComparison.Ordinal));
    }

    [Fact]
    public void Unpinned_BranchRefWithSlash_ReportedWithFullRef()
    {
        var f = Assert.Single(Scan.Text("jobs:\n  a:\n    steps:\n      - uses: actions/checkout@refs/heads/main\n", _unpinned));

        Assert.Contains("mutable ref 'refs/heads/main'", f.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Unpinned_StepInsideReusableJobAndStepsMixed_BothReported()
    {
        const string yaml = """
            on: push
            jobs:
              call:
                uses: org/repo/.github/workflows/build.yml@main
              a:
                steps:
                  - uses: actions/setup-node@v4
            """;

        var findings = Scan.Text(yaml, _unpinned);

        Assert.Equal([4, 7], findings.Select(f => f.Line));
        Assert.Contains("job 'call'", findings[0].Message, StringComparison.Ordinal);
        Assert.Contains("job 'a'", findings[1].Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Unpinned_DockerDigestWithoutDockerPrefix_NotApplicable()
    {
        // Without the docker:// prefix, the value has no '/', so ActionRef.TryParse rejects it.
        const string yaml = "jobs:\n  a:\n    steps:\n      - uses: alpine@sha256:4bcff63911fcb4448bd4fdacec207030997caf25e9bea4045fa6c8c44de311d1\n";

        Assert.Empty(Scan.Text(yaml, _unpinned));
    }

    [Fact]
    public void Unpinned_QuotedUses_StillReportedWithLine()
    {
        const string yaml = "jobs:\n  a:\n    steps:\n      - uses: \"actions/checkout@v4\"\n";

        var f = Assert.Single(Scan.Text(yaml, _unpinned));

        Assert.Equal(4, f.Line);
        Assert.Contains("'actions/checkout@v4'", f.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void MissingPermissions_NoJobs_NotReported()
    {
        Assert.Empty(Scan.Text("on: push\njobs: {}\n", _missing));
    }

    [Fact]
    public void MissingPermissions_OnlySomeJobsDeclare_ListsOnlyUncovered()
    {
        const string yaml = """
            on: push
            jobs:
              first:
                runs-on: x
              covered:
                permissions:
                  contents: read
                runs-on: x
              last:
                runs-on: x
            """;

        var f = Assert.Single(Scan.Text(yaml, _missing));

        Assert.Contains("job(s) 'first', 'last'", f.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("covered", f.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void MissingPermissions_Line_IsOne_DocumentedBehaviour()
    {
        // Reported on the 'on:' line; with no 'on:' key the rule falls back to line 1.
        var f = Assert.Single(Scan.Text("name: CI\njobs:\n  a:\n    runs-on: x\n", _missing));

        Assert.Equal(1, f.Line);
    }

    [Fact]
    public void MissingPermissions_ReusableWorkflowJobWithoutPermissions_Reported()
    {
        const string yaml = """
            on: push
            jobs:
              call:
                uses: org/repo/.github/workflows/build.yml@main
                with:
                  name: x
            """;

        var f = Assert.Single(Scan.Text(yaml, _missing));

        Assert.Equal("GHA002", f.RuleId);
        Assert.Contains("'call'", f.Message, StringComparison.Ordinal);
    }
}
