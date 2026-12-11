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

    private static readonly JsonSerializerOptions ReadOptions = new()
    {
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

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

            // Keys copied from a workflow may name a sub-path action (owner/repo/path@ref); the lookup is by owner/repo.
            var segments = key[..at].Split('/');
            if (segments.Length < 2 || string.IsNullOrWhiteSpace(segments[0]) || string.IsNullOrWhiteSpace(segments[1]))
            {
                throw new FormatException($"Lock file key '{key}' must look like owner/repo@ref.");
            }

            if (string.IsNullOrEmpty(sha))
            {
                throw new FormatException($"Lock file entry '{key}' has no SHA.");
            }

            if (!ActionRef.IsFullSha(sha))
            {
                throw new FormatException($"Lock file entry '{key}' has '{sha}', which is not a 40-character commit SHA.");
            }

            var normalized = Normalize($"{segments[0]}/{segments[1]}", key[(at + 1)..]);
            var lowered = sha.ToLowerInvariant();
            if (_entries.TryGetValue(normalized, out var existing) && existing != lowered)
            {
                throw new FormatException($"Lock file key '{key}' conflicts with an earlier entry for the same action: '{existing}' and '{lowered}'.");
            }

            _entries[normalized] = lowered;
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
            entries = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path), ReadOptions);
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
