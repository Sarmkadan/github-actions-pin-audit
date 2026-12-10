namespace GithubActionsPinAudit.Model;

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
