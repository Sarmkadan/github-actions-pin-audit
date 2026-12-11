using System.Text.RegularExpressions;
using GithubActionsPinAudit.Model;

namespace GithubActionsPinAudit.Rules;

/// <summary>
/// GHA004: a <c>pull_request_target</c> or <c>workflow_run</c> workflow checks out the untrusted pull request head,
/// which lets fork code run with a privileged token and secrets ("pwn request").
/// </summary>
public sealed partial class PullRequestTargetCheckoutRule : IRule
{
    private static readonly string[] CheckoutInputs = ["ref", "repository"];

    private static readonly string[] PrivilegedTriggers = ["pull_request_target", "workflow_run"];

    // Lower-case, whitespace-free markers; candidate expressions are normalised before matching.
    private static readonly string[] HeadRefMarkers =
    [
        "github.event.pull_request.head.sha",
        "github.event.pull_request.head.ref",
        "github.event.pull_request.head.repo",
        "github.event.pull_request.merge_commit_sha",
        "github.event.workflow_run.head_sha",
        "github.event.workflow_run.head_branch",
        "github.event.workflow_run.head_repository",
        "github.event.workflow_run.head_commit",
        "github.head_ref",
        "refs/pull/",
    ];

    /// <inheritdoc />
    public string Id => "GHA004";

    /// <inheritdoc />
    public string Name => "pull-request-target-checkout";

    /// <inheritdoc />
    public string Description => "Privileged workflow (pull_request_target or workflow_run) checks out untrusted pull request code.";

    /// <inheritdoc />
    public Severity DefaultSeverity => Severity.Critical;

    /// <inheritdoc />
    public IEnumerable<Finding> Evaluate(WorkflowDocument document)
    {
        var trigger = document.Triggers.FirstOrDefault(t => PrivilegedTriggers.Contains(t, StringComparer.Ordinal));
        if (trigger is null)
        {
            yield break;
        }

        foreach (var job in document.Jobs)
        {
            foreach (var step in job.Steps)
            {
                if (step.Uses is null
                    || !ActionRef.TryParse(step.Uses.Value, out var action)
                    || action is null
                    || !string.Equals(action.Repository, "actions/checkout", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var hit = CheckoutInputs
                    .Select(k => step.With.GetValueOrDefault(k))
                    .FirstOrDefault(v => v is not null && IsHeadRef(v.Value));
                if (hit is null)
                {
                    continue;
                }

                yield return new Finding(Id, DefaultSeverity, document.File, hit.Line,
                    $"Job '{job.Id}' checks out the pull request head ('{hit.Value.Trim()}') in a {trigger} workflow; fork code runs with secrets and a write token.",
                    "Use the 'pull_request' trigger for untrusted code, or split into a pull_request build and a workflow_run job that never executes PR code.");
            }
        }
    }

    private static bool IsHeadRef(string value)
    {
        var normalized = Normalize(value);
        return HeadRefMarkers.Any(m => normalized.Contains(m, StringComparison.Ordinal));
    }

    /// <summary>
    /// Lower-cases the expression, drops whitespace and rewrites <c>['name']</c> / <c>["name"]</c> index
    /// accesses to <c>.name</c>, so that <c>github['head_ref']</c> matches the <c>github.head_ref</c> marker.
    /// </summary>
    private static string Normalize(string value)
    {
        var lower = WhitespaceRegex().Replace(value.ToLowerInvariant(), string.Empty);
        return IndexAccessRegex().Replace(lower, m => "." + (m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value));
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespaceRegex();

    [GeneratedRegex(@"\['([^']*)'\]|\[""([^""]*)""\]")]
    private static partial Regex IndexAccessRegex();
}
