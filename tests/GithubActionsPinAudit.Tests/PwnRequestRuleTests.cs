using GithubActionsPinAudit.Model;
using GithubActionsPinAudit.Rules;

namespace GithubActionsPinAudit.Tests;

public class PwnRequestRuleTests
{
    private static string CheckoutWorkflow(string trigger, string value) =>
        $"on: {trigger}\njobs:\n  t:\n    steps:\n      - uses: actions/checkout@v4\n        with:\n          ref: {value}\n";

    [Theory]
    [InlineData("${{ GitHub.Event.Pull_Request.Head.SHA }}")]
    [InlineData("${{ github['head_ref'] }}")]
    [InlineData("${{ github.event.pull_request['head'][\"sha\"] }}")]
    [InlineData("${{ github . head_ref }}")]
    public void PullRequestTarget_ObfuscatedHeadRef_Reported(string value)
    {
        var f = Assert.Single(Scan.Text(CheckoutWorkflow("pull_request_target", value), new PullRequestTargetCheckoutRule()));
        Assert.Equal(Severity.Critical, f.Severity);
        Assert.Equal(7, f.Line);
    }

    [Theory]
    [InlineData("${{ github.event.workflow_run.head_sha }}")]
    [InlineData("${{ github.event.workflow_run.head_branch }}")]
    public void WorkflowRun_HeadCheckout_Reported(string value)
    {
        var f = Assert.Single(Scan.Text(CheckoutWorkflow("workflow_run", value), new PullRequestTargetCheckoutRule()));
        Assert.Equal(Severity.Critical, f.Severity);
        Assert.Contains("workflow_run", f.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Push_WithWorkflowRunMarker_NotReported()
    {
        Assert.Empty(Scan.Text(CheckoutWorkflow("push", "${{ github.event.workflow_run.head_sha }}"), new PullRequestTargetCheckoutRule()));
    }

    [Fact]
    public void WorkflowRun_DefaultCheckout_NotReported()
    {
        Assert.Empty(Scan.Text("on: workflow_run\njobs:\n  t:\n    steps:\n      - uses: actions/checkout@v4\n", new PullRequestTargetCheckoutRule()));
    }

    [Fact]
    public void Message_KeepsOriginalCasing()
    {
        var f = Assert.Single(Scan.Text(CheckoutWorkflow("pull_request_target", "${{ GitHub.Event.Pull_Request.Head.SHA }}"), new PullRequestTargetCheckoutRule()));
        Assert.Contains("GitHub.Event.Pull_Request.Head.SHA", f.Message, StringComparison.Ordinal);
    }
}
