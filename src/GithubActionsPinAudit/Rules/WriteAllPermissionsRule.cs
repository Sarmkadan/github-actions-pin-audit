using GithubActionsPinAudit.Model;

namespace GithubActionsPinAudit.Rules;

/// <summary>
/// GHA003: <c>write</c> grants to <c>GITHUB_TOKEN</c> at workflow or job level.
/// <list type="bullet">
/// <item>High: <c>permissions: write-all</c>.</item>
/// <item>High: a scope map that grants <c>write</c> to a high-risk scope (contents, packages, actions,
/// id-token, security-events, pull-requests) in a workflow triggered by <c>pull_request_target</c> or
/// <c>issue_comment</c>, where code from forks or comments can use the token.</item>
/// <item>Low: any other <c>write</c> grant in a scope map.</item>
/// </list>
/// A scope map yields at most one finding per block, listing all of its <c>write</c> scopes.
/// </summary>
public sealed class WriteAllPermissionsRule : IRule
{
    private static readonly string[] HighRiskScopes =
        ["contents", "packages", "actions", "id-token", "security-events", "pull-requests"];

    private static readonly string[] RiskyTriggers = ["pull_request_target", "issue_comment"];

    /// <inheritdoc />
    public string Id => "GHA003";

    /// <inheritdoc />
    public string Name => "write-all-permissions";

    /// <inheritdoc />
    public string Description => "GITHUB_TOKEN is granted write access to every scope, or to a high-risk scope in a workflow that runs untrusted code.";

    /// <inheritdoc />
    public Severity DefaultSeverity => Severity.High;

    /// <inheritdoc />
    public IEnumerable<Finding> Evaluate(WorkflowDocument document)
    {
        const string Fix = "Replace 'write-all' with the minimal scopes needed, e.g. 'contents: read'.";
        if (document.Permissions is { Kind: PermissionKind.WriteAll } top)
        {
            yield return new Finding(Id, DefaultSeverity, document.File, top.Line,
                "Top-level 'permissions: write-all' gives every job a token that can push code, publish releases and edit settings.", Fix);
        }

        var riskyTriggers = document.Triggers.Where(t => RiskyTriggers.Contains(t, StringComparer.Ordinal)).ToList();
        if (document.Permissions is { Kind: PermissionKind.Scoped } topScopes
            && EvaluateScopes(document, topScopes, "Top-level 'permissions'", riskyTriggers) is { } topFinding)
        {
            yield return topFinding;
        }

        foreach (var job in document.Jobs)
        {
            if (job.Permissions is { Kind: PermissionKind.WriteAll } perms)
            {
                yield return new Finding(Id, DefaultSeverity, document.File, perms.Line,
                    $"Job '{job.Id}' sets 'permissions: write-all'.", Fix);
            }
            else if (job.Permissions is { Kind: PermissionKind.Scoped } jobScopes
                     && EvaluateScopes(document, jobScopes, $"Job '{job.Id}'", riskyTriggers) is { } jobFinding)
            {
                yield return jobFinding;
            }
        }
    }

    private Finding? EvaluateScopes(WorkflowDocument document, PermissionSpec spec, string subject, List<string> riskyTriggers)
    {
        var writes = spec.Scopes.Where(s => s.Value == "write").Select(s => s.Key).Order(StringComparer.Ordinal).ToList();
        if (writes.Count == 0)
        {
            return null;
        }

        var highRisk = writes.Where(s => HighRiskScopes.Contains(s, StringComparer.Ordinal)).ToList();
        if (highRisk.Count > 0 && riskyTriggers.Count > 0)
        {
            return new Finding(Id, Severity.High, document.File, spec.Line,
                $"{subject} grants 'write' to {Quote(writes)}, including high-risk {Quote(highRisk)}, in a {Quote(riskyTriggers)} workflow; code from forks or comments can use that token to push code or publish packages.",
                "Set these scopes to 'read' or 'none', or move the write into a job that never checks out or runs untrusted code.");
        }

        return new Finding(Id, Severity.Low, document.File, spec.Line,
            $"{subject} grants 'write' to {Quote(writes)}.",
            "Use 'read' or 'none' for each scope unless the job needs to write it.");
    }

    private static string Quote(IEnumerable<string> items) => string.Join(", ", items.Select(i => $"'{i}'"));
}
