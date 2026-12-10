using GithubActionsPinAudit.Model;

namespace GithubActionsPinAudit.Rules;

/// <summary>
/// GHA002: no top-level <c>permissions:</c> key, so jobs inherit the repository default token scope.
/// Jobs that all declare their own permissions are not flagged.
/// </summary>
public sealed class MissingPermissionsRule : IRule
{
    /// <inheritdoc />
    public string Id => "GHA002";

    /// <inheritdoc />
    public string Name => "missing-permissions";

    /// <inheritdoc />
    public string Description => "Workflow has no top-level permissions block, so GITHUB_TOKEN gets the repository default scope.";

    /// <inheritdoc />
    public Severity DefaultSeverity => Severity.Medium;

    /// <inheritdoc />
    public IEnumerable<Finding> Evaluate(WorkflowDocument document)
    {
        if (document.Permissions is not null || document.Jobs.Count == 0)
        {
            yield break;
        }

        var uncovered = document.Jobs.Where(j => j.Permissions is null).Select(j => j.Id).ToList();
        if (uncovered.Count == 0)
        {
            yield break;
        }

        yield return new Finding(Id, DefaultSeverity, document.File, 1,
            $"No top-level 'permissions' block; job(s) {string.Join(", ", uncovered.Select(j => $"'{j}'"))} inherit the repository default token scope.",
            "Add 'permissions: contents: read' at the top level and grant extra scopes per job.");
    }
}
