using GithubActionsPinAudit.Model;

namespace GithubActionsPinAudit.Rules;

/// <summary>
/// GHA004: a <c>pull_request_target</c> workflow checks out the untrusted pull request head,
/// which lets fork code run with a privileged token and secrets ("pwn request").
/// </summary>
public sealed class PullRequestTargetCheckoutRule : IRule
{
    private static readonly string[] CheckoutInputs = ["ref", "repository"];

    private static readonly string[] HeadRefMarkers =
    [
        "github.event.pull_request.head.sha",
        "github.event.pull_request.head.ref",
        "github.event.pull_request.head.repo",
        "github.event.pull_request.merge_commit_sha",
        "github.head_ref",
        "refs/pull/",
    ];

    /// <inheritdoc />
    public string Id => "GHA004";

    /// <inheritdoc />
    public string Name => "pull-request-target-checkout";

    /// <inheritdoc />
    public string Description => "pull_request_target workflow checks out untrusted pull request code.";

    /// <inheritdoc />
    public Severity DefaultSeverity => Severity.Critical;

    /// <inheritdoc />
    public IEnumerable<Finding> Evaluate(WorkflowDocument document)
    {
        if (!document.Triggers.Contains("pull_request_target", StringComparer.Ordinal))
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
                    .FirstOrDefault(v => v is not null && HeadRefMarkers.Any(m => v.Value.Contains(m, StringComparison.Ordinal)));
                if (hit is null)
                {
                    continue;
                }

                yield return new Finding(Id, DefaultSeverity, document.File, hit.Line,
                    $"Job '{job.Id}' checks out the pull request head ('{hit.Value.Trim()}') in a pull_request_target workflow; fork code runs with secrets and a write token.",
                    "Use the 'pull_request' trigger for untrusted code, or split into a pull_request build and a workflow_run job that never executes PR code.");
            }
        }
    }
}
