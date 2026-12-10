using System.Text.RegularExpressions;
using YamlDotNet.Core;

namespace GithubActionsPinAudit.Model;

/// <summary>
/// A scalar value together with its exact location in the source text.
/// </summary>
/// <param name="Value">Scalar text after YAML unescaping.</param>
/// <param name="Line">1-based line of the scalar start.</param>
/// <param name="Column">1-based column of the scalar start.</param>
/// <param name="StartIndex">Character offset of the scalar start in the source.</param>
/// <param name="EndIndex">Character offset just past the scalar end in the source.</param>
/// <param name="Style">Scalar style used in the source.</param>
public sealed record YamlValue(string Value, int Line, int Column, int StartIndex, int EndIndex, ScalarStyle Style)
{
    /// <summary>
    /// Finds <paramref name="text"/> in the raw source span of this scalar and returns the 1-based source line
    /// of its first character. Any whitespace run in <paramref name="text"/> matches any whitespace run in the
    /// source, so text joined by folding or by a multi-line plain or quoted scalar still matches.
    /// </summary>
    /// <param name="source">The full source text the scalar was parsed from (<see cref="WorkflowDocument.Source"/>).</param>
    /// <param name="text">Text to locate, such as a <c>${{ ... }}</c> expression taken from <see cref="Value"/>.</param>
    /// <param name="searchFrom">Source offset to start searching at; <see cref="StartIndex"/> for the first search.
    /// Must lie within the span.</param>
    /// <param name="matchEnd">Source offset just past the match when found, otherwise <paramref name="searchFrom"/>.
    /// Pass it as the next <paramref name="searchFrom"/> to locate repeated occurrences in order.</param>
    /// <returns>The line of the match, or <c>null</c> when <paramref name="text"/> is not in the span.</returns>
    public int? TryFindLine(string source, string text, int searchFrom, out int matchEnd)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(text);

        matchEnd = searchFrom;
        var words = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0 || searchFrom < StartIndex || searchFrom > EndIndex || EndIndex > source.Length)
        {
            return null;
        }

        var pattern = string.Join(@"\s+", words.Select(Regex.Escape));
        var match = new Regex(pattern, RegexOptions.CultureInvariant).Match(source, searchFrom, EndIndex - searchFrom);
        if (!match.Success)
        {
            return null;
        }

        matchEnd = match.Index + match.Length;
        return source.AsSpan(0, match.Index).Count('\n') + 1;
    }
}
