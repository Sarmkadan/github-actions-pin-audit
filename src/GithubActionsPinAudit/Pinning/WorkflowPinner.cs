using System.Text;
using GithubActionsPinAudit.Model;
using GithubActionsPinAudit.Rules;

namespace GithubActionsPinAudit.Pinning;

/// <summary>Outcome for one <c>uses:</c> reference.</summary>
/// <param name="File">Workflow path.</param>
/// <param name="Line">1-based line.</param>
/// <param name="Original">Reference before rewriting.</param>
/// <param name="Replacement">New reference, or <c>null</c> when unresolved.</param>
public sealed record PinChange(string File, int Line, string Original, string? Replacement)
{
    /// <summary>True when the reference was rewritten.</summary>
    public bool Resolved => Replacement is not null;
}

/// <summary>Result of pinning one workflow.</summary>
/// <param name="Text">Rewritten source.</param>
/// <param name="Changes">Every unpinned reference encountered.</param>
public sealed record PinResult(string Text, IReadOnlyList<PinChange> Changes);

/// <summary>
/// Rewrites <c>uses: owner/repo@tag</c> to <c>uses: owner/repo@&lt;sha&gt; # tag</c> while
/// preserving every other byte of the file, using the exact scalar offsets from the parser.
/// </summary>
public sealed class WorkflowPinner(IShaResolver resolver)
{
    private readonly IShaResolver _resolver = resolver ?? throw new ArgumentNullException(nameof(resolver));

    /// <summary>Pins a workflow given as text.</summary>
    public PinResult Pin(string file, string source)
    {
        // A leading BOM is not part of the YAML text; the parser would read it as part of the first key.
        var bom = source.StartsWith('\uFEFF') ? "\uFEFF" : string.Empty;
        var body = source[bom.Length..];

        // Aliases share the anchored node, so the same scalar can be reached more than once.
        var usesValues = WorkflowParser.ParseAll(file, body)
            .SelectMany(d => d.Jobs)
            .SelectMany(j => j.Steps.Select(s => s.Uses).Prepend(j.Uses))
            .OfType<YamlValue>()
            .DistinctBy(v => v.StartIndex)
            .OrderByDescending(v => v.StartIndex)
            .ToList();

        var text = new StringBuilder(body);
        var changes = new List<PinChange>();
        foreach (var uses in usesValues)
        {
            var original = uses.Value.Trim();
            if (!ActionRef.TryParse(original, out var action) || action is null || action.IsPinned || action.Ref.Length == 0)
            {
                continue;
            }

            var sha = _resolver.Resolve(action.Repository, action.Ref);
            if (sha is null)
            {
                changes.Add(new PinChange(file, uses.Line, original, null));
                continue;
            }

            var replacement = $"{action.Target}@{sha.ToLowerInvariant()}";
            changes.Add(new PinChange(file, uses.Line, original, replacement));
            ReplaceScalar(text, uses, replacement, action.Ref);
        }

        changes.Reverse();
        return new PinResult(bom + text, changes);
    }

    private static void ReplaceScalar(StringBuilder text, YamlValue uses, string replacement, string version)
    {
        // The scalar span starts at any anchor or tag ("&a", "!!str"); those must survive so aliases still resolve.
        var start = SkipNodeProperties(text, uses.StartIndex);

        if (uses.Style is YamlDotNet.Core.ScalarStyle.Literal or YamlDotNet.Core.ScalarStyle.Folded)
        {
            // Block content cannot carry a trailing comment, so the value becomes a plain one-line scalar.
            // The span ends after the content's last line break; keep exactly that break so the next key stays intact.
            var span = text.ToString(start, uses.EndIndex - start);
            var lineBreak = span.EndsWith("\r\n", StringComparison.Ordinal) ? "\r\n"
                : span.EndsWith('\n') ? "\n"
                : string.Empty;
            text.Remove(start, uses.EndIndex - start);
            text.Insert(start, $"{replacement} # {version}{lineBreak}");
            return;
        }

        var lineEnd = uses.EndIndex;
        while (lineEnd < text.Length && text[lineEnd] != '\n' && text[lineEnd] != '\r')
        {
            lineEnd++;
        }

        var tail = text.ToString(uses.EndIndex, lineEnd - uses.EndIndex);
        var trimmedTail = tail.TrimStart();

        // Keep flow-mapping punctuation like "}" or "," intact; only replace whitespace or a trailing comment.
        var replaceTail = trimmedTail.Length == 0 || trimmedTail.StartsWith('#');
        var quote = uses.Style switch
        {
            YamlDotNet.Core.ScalarStyle.SingleQuoted => "'",
            YamlDotNet.Core.ScalarStyle.DoubleQuoted => "\"",
            _ => string.Empty,
        };

        var newScalar = quote + replacement + quote;
        if (replaceTail)
        {
            text.Remove(start, lineEnd - start);
            text.Insert(start, $"{newScalar} # {version}");
        }
        else
        {
            text.Remove(start, uses.EndIndex - start);
            text.Insert(start, newScalar);
        }
    }

    private static int SkipNodeProperties(StringBuilder text, int index)
    {
        var i = index;
        while (i < text.Length && text[i] is '&' or '!')
        {
            while (i < text.Length && !char.IsWhiteSpace(text[i]))
            {
                i++;
            }

            while (i < text.Length && char.IsWhiteSpace(text[i]))
            {
                i++;
            }
        }

        return i;
    }
}
