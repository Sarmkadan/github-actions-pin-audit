namespace GithubActionsPinAudit.Pinning;

/// <summary>
/// Resolves a mutable ref of a repository to a commit SHA.
/// </summary>
public interface IShaResolver
{
    /// <summary>
    /// Returns the 40-character commit SHA for <paramref name="gitRef"/> in
    /// <paramref name="repository"/> (<c>owner/repo</c>), or <c>null</c> when unknown.
    /// </summary>
    string? Resolve(string repository, string gitRef);
}
