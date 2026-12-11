using System.Globalization;
using System.Text;

namespace GithubActionsPinAudit.Output;

/// <summary>
/// Makes untrusted text safe to print on a single terminal or log line.
/// </summary>
internal static class TerminalText
{
    /// <summary>
    /// Replaces line breaks, tabs, control characters and U+2028/U+2029 with visible escape sequences.
    /// Returns <paramref name="value"/> itself when nothing needs escaping.
    /// </summary>
    internal static string Escape(string value)
    {
        ArgumentNullException.ThrowIfNull(value);

        StringBuilder? sb = null;
        for (var i = 0; i < value.Length; i++)
        {
            var c = value[i];
            if (!NeedsEscape(c))
            {
                sb?.Append(c);
                continue;
            }

            sb ??= new StringBuilder(value.Length + 16).Append(value, 0, i);
            switch (c)
            {
                case '\n':
                    sb.Append("\\n");
                    break;
                case '\r':
                    sb.Append("\\r");
                    break;
                case '\t':
                    sb.Append("\\t");
                    break;
                default:
                    sb.Append("\\u").Append(((int)c).ToString("X4", CultureInfo.InvariantCulture));
                    break;
            }
        }

        return sb is null ? value : sb.ToString();
    }

    private static bool NeedsEscape(char c) =>
        c is '\n' or '\r' or '\t' or '\u2028' or '\u2029' || char.IsControl(c);
}
