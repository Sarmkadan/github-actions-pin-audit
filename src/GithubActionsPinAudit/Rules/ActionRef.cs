using System.Text.RegularExpressions;

namespace GithubActionsPinAudit.Rules;

/// <summary>
/// A parsed <c>uses:</c> reference such as <c>actions/checkout@v4</c> or
/// <c>org/repo/.github/workflows/build.yml@main</c>.
/// </summary>
/// <param name="Owner">Repository owner.</param>
/// <param name="Repo">Repository name.</param>
/// <param name="Path">Optional sub-path inside the repository (no leading slash), or empty.</param>
/// <param name="Ref">Git ref after <c>@</c>.</param>
public sealed partial record ActionRef(string Owner, string Repo, string Path, string Ref)
{
    /// <summary><c>owner/repo</c>.</summary>
    public string Repository => $"{Owner}/{Repo}";

    /// <summary><c>owner/repo[/path]</c> without the ref.</summary>
    public string Target => Path.Length == 0 ? Repository : $"{Repository}/{Path}";

    /// <summary>True when the ref is a full 40-character commit SHA.</summary>
    public bool IsPinned => IsFullSha(Ref);

    /// <summary>True when <paramref name="value"/> is a full lowercase or uppercase hex commit SHA.</summary>
    public static bool IsFullSha(string? value) => value is not null && ShaPattern().IsMatch(value);

    /// <summary>
    /// Parses a remote action reference. Local (<c>./</c>) and <c>docker://</c> references return false.
    /// </summary>
    public static bool TryParse(string uses, out ActionRef? actionRef)
    {
        actionRef = null;
        var text = uses.Trim();
        if (text.StartsWith("./", StringComparison.Ordinal) || text.StartsWith("docker://", StringComparison.Ordinal))
        {
            return false;
        }

        var at = text.LastIndexOf('@');
        var target = at < 0 ? text : text[..at];
        var gitRef = at < 0 ? string.Empty : text[(at + 1)..];
        var parts = target.Split('/', 3);
        if (parts.Length < 2 || parts[0].Length == 0 || parts[1].Length == 0)
        {
            return false;
        }

        actionRef = new ActionRef(parts[0], parts[1], parts.Length == 3 ? parts[2] : string.Empty, gitRef);
        return true;
    }

    [GeneratedRegex(@"\A[0-9a-fA-F]{40}\z")]
    private static partial Regex ShaPattern();
}
