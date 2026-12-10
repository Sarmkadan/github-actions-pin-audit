using System.Text.Json;
using GithubActionsPinAudit.Rules;

namespace GithubActionsPinAudit.Pinning;

/// <summary>
/// Offline resolver backed by a JSON lock file mapping <c>owner/repo@ref</c> to a commit SHA:
/// <code>{ "actions/checkout@v4": "11bd71901bbe5b1630ceea73d27597364c9af683" }</code>
/// Keys are matched case-insensitively on the repository and exactly on the ref.
/// </summary>
public sealed class LockFileResolver : IShaResolver
{
    /// <summary>Default lock file location, relative to the scanned root.</summary>
    public const string DefaultFileName = ".github/actions-lock.json";

    private readonly Dictionary<string, string> _entries;

    /// <summary>Creates a resolver from in-memory entries.</summary>
    public LockFileResolver(IReadOnlyDictionary<string, string> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        _entries = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (key, sha) in entries)
        {
            var at = key.LastIndexOf('@');
            if (at <= 0 || at == key.Length - 1)
            {
                throw new FormatException($"Lock file key '{key}' must look like owner/repo@ref.");
            }

            if (!ActionRef.IsFullSha(sha))
            {
                throw new FormatException($"Lock file entry '{key}' has '{sha}', which is not a 40-character commit SHA.");
            }

            _entries[Normalize(key[..at], key[(at + 1)..])] = sha.ToLowerInvariant();
        }
    }

    /// <summary>Number of entries.</summary>
    public int Count => _entries.Count;

    /// <summary>Loads a lock file from disk.</summary>
    /// <exception cref="FileNotFoundException">The file does not exist.</exception>
    /// <exception cref="FormatException">The file is not a JSON object of string pairs.</exception>
    public static LockFileResolver Load(string path)
    {
        if (!File.Exists(path))
        {
            throw new FileNotFoundException($"Lock file not found: {path}", path);
        }

        Dictionary<string, string>? entries;
        try
        {
            entries = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path));
        }
        catch (JsonException ex)
        {
            throw new FormatException($"Lock file {path} is not a JSON object of \"owner/repo@ref\": \"sha\" pairs: {ex.Message}", ex);
        }

        return new LockFileResolver(entries ?? []);
    }

    /// <inheritdoc />
    public string? Resolve(string repository, string gitRef) =>
        _entries.GetValueOrDefault(Normalize(repository, gitRef));

    private static string Normalize(string repository, string gitRef) =>
        $"{repository.Trim().ToLowerInvariant()}@{gitRef.Trim()}";
}
