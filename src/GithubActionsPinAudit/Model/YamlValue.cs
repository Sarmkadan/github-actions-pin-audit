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
    /// Maps a line offset inside the scalar value to the source line number.
    /// Block scalars (<c>|</c> and <c>&gt;</c>) start their content on the line after the indicator.
    /// </summary>
    public int SourceLineOf(int lineOffsetInValue)
    {
        var isBlock = Style is ScalarStyle.Literal or ScalarStyle.Folded;
        return Line + lineOffsetInValue + (isBlock ? 1 : 0);
    }
}
