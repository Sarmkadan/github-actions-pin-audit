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
        var document = WorkflowParser.Parse(file, source);
        var usesValues = document.Jobs
            .SelectMany(j => j.Steps.Select(s => s.Uses).Prepend(j.Uses))
            .OfType<YamlValue>()
            .OrderByDescending(v => v.StartIndex)
            .ToList();

        var text = new StringBuilder(source);
        var changes = new List<PinChange>();
        foreach (var uses in usesValues)
        {
            if (!ActionRef.TryParse(uses.Value, out var action) || action is null || action.IsPinned || action.Ref.Length == 0)
            {
                continue;
            }

            var sha = _resolver.Resolve(action.Repository, action.Ref);
            if (sha is null)
            {
                changes.Add(new PinChange(file, uses.Line, uses.Value, null));
                continue;
            }

            var replacement = $"{action.Target}@{sha.ToLowerInvariant()}";
            changes.Add(new PinChange(file, uses.Line, uses.Value, replacement));
            ReplaceScalar(text, uses, replacement, action.Ref);
        }

        changes.Reverse();
        return new PinResult(text.ToString(), changes);
    }

    private static void ReplaceScalar(StringBuilder text, YamlValue uses, string replacement, string version)
    {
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
            text.Remove(uses.StartIndex, lineEnd - uses.StartIndex);
            text.Insert(uses.StartIndex, $"{newScalar} # {version}");
        }
        else
        {
            text.Remove(uses.StartIndex, uses.EndIndex - uses.StartIndex);
            text.Insert(uses.StartIndex, newScalar);
        }
    }
}
