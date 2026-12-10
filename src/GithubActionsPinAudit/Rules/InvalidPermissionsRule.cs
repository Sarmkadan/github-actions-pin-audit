using GithubActionsPinAudit.Model;

namespace GithubActionsPinAudit.Rules;

/// <summary>
/// GHA006: a <c>permissions:</c> block at workflow or job level that is neither <c>read-all</c>,
/// <c>write-all</c> nor a scope map, for example a misspelled <c>writeall</c>, an empty value or a sequence.
/// GitHub rejects such a workflow, so the restriction the author intended is not applied.
/// </summary>
public sealed class InvalidPermissionsRule : IRule
{
    /// <inheritdoc />
    public string Id => "GHA006";

    /// <inheritdoc />
    public string Name => "invalid-permissions";

    /// <inheritdoc />
    public string Description => "permissions value is not 'read-all', 'write-all' or a scope map.";

    /// <inheritdoc />
    public Severity DefaultSeverity => Severity.Medium;

    /// <inheritdoc />
    public IEnumerable<Finding> Evaluate(WorkflowDocument document)
    {
        const string Fix = "Use 'permissions: read-all', 'permissions: write-all' or a scope map such as 'contents: read'.";
        if (document.Permissions is { Kind: PermissionKind.Unknown } top)
        {
            yield return new Finding(Id, DefaultSeverity, document.File, top.Line,
                "Top-level 'permissions' has a value that is not 'read-all', 'write-all' or a scope map.", Fix);
        }

        foreach (var job in document.Jobs)
        {
            if (job.Permissions is { Kind: PermissionKind.Unknown } perms)
            {
                yield return new Finding(Id, DefaultSeverity, document.File, perms.Line,
                    $"Job '{job.Id}' has a 'permissions' value that is not 'read-all', 'write-all' or a scope map.", Fix);
            }
        }
    }
}
