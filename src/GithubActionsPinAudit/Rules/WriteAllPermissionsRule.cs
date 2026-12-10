using GithubActionsPinAudit.Model;

namespace GithubActionsPinAudit.Rules;

/// <summary>
/// GHA003: <c>permissions: write-all</c> at workflow or job level.
/// </summary>
public sealed class WriteAllPermissionsRule : IRule
{
    /// <inheritdoc />
    public string Id => "GHA003";

    /// <inheritdoc />
    public string Name => "write-all-permissions";

    /// <inheritdoc />
    public string Description => "GITHUB_TOKEN is granted write access to every scope.";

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

        foreach (var job in document.Jobs)
        {
            if (job.Permissions is { Kind: PermissionKind.WriteAll } perms)
            {
                yield return new Finding(Id, DefaultSeverity, document.File, perms.Line,
                    $"Job '{job.Id}' sets 'permissions: write-all'.", Fix);
            }
        }
    }
}
