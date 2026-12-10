namespace GithubActionsPinAudit.Model;

/// <summary>
/// A parsed GitHub Actions workflow file.
/// </summary>
public sealed class WorkflowDocument
{
    /// <summary>Path relative to the scanned root, using forward slashes.</summary>
    public required string File { get; init; }

    /// <summary>Raw source text.</summary>
    public required string Source { get; init; }

    /// <summary>Event names from the <c>on:</c> key, in source order.</summary>
    public IReadOnlyList<string> Triggers { get; init; } = [];

    /// <summary>Line of the <c>on:</c> key, or 1 when missing.</summary>
    public int TriggersLine { get; init; } = 1;

    /// <summary>Top-level permissions, or <c>null</c> when the key is absent.</summary>
    public PermissionSpec? Permissions { get; init; }

    /// <summary>Jobs in source order.</summary>
    public IReadOnlyList<WorkflowJob> Jobs { get; init; } = [];
}

/// <summary>
/// A job inside a workflow.
/// </summary>
public sealed class WorkflowJob
{
    /// <summary>Job identifier (the mapping key).</summary>
    public required string Id { get; init; }

    /// <summary>Line of the job key.</summary>
    public required int Line { get; init; }

    /// <summary>Job-level permissions, or <c>null</c> when absent.</summary>
    public PermissionSpec? Permissions { get; init; }

    /// <summary>Reusable workflow reference (<c>jobs.&lt;id&gt;.uses</c>), if any.</summary>
    public YamlValue? Uses { get; init; }

    /// <summary>Steps in source order.</summary>
    public IReadOnlyList<WorkflowStep> Steps { get; init; } = [];
}

/// <summary>
/// A step inside a job.
/// </summary>
public sealed class WorkflowStep
{
    /// <summary>Zero-based position within the job.</summary>
    public required int Index { get; init; }

    /// <summary>Line where the step starts.</summary>
    public required int Line { get; init; }

    /// <summary>Optional step name.</summary>
    public string? Name { get; init; }

    /// <summary>The <c>uses:</c> value, if any.</summary>
    public YamlValue? Uses { get; init; }

    /// <summary>The <c>run:</c> script, if any.</summary>
    public YamlValue? Run { get; init; }

    /// <summary>Scalar inputs from the <c>with:</c> mapping.</summary>
    public IReadOnlyDictionary<string, YamlValue> With { get; init; } = new Dictionary<string, YamlValue>();

    /// <summary>Display label used in messages.</summary>
    public string Label => Name ?? (Uses is not null ? Uses.Value : $"step #{Index + 1}");
}

/// <summary>
/// Shape of a <c>permissions:</c> block.
/// </summary>
public enum PermissionKind
{
    /// <summary><c>permissions: read-all</c>.</summary>
    ReadAll,

    /// <summary><c>permissions: write-all</c>.</summary>
    WriteAll,

    /// <summary>A mapping of scopes to access levels (possibly empty: <c>{}</c>).</summary>
    Scoped,

    /// <summary>Any other scalar value.</summary>
    Unknown,
}

/// <summary>
/// A parsed <c>permissions:</c> block at workflow or job level.
/// </summary>
/// <param name="Kind">Overall shape.</param>
/// <param name="Line">1-based line of the <c>permissions</c> key.</param>
/// <param name="Scopes">Scope name to access level, for <see cref="PermissionKind.Scoped"/>.</param>
public sealed record PermissionSpec(PermissionKind Kind, int Line, IReadOnlyDictionary<string, string> Scopes);
