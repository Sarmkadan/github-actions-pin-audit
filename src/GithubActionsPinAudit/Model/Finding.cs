namespace GithubActionsPinAudit.Model;

/// <summary>
/// A single problem reported by a rule.
/// </summary>
/// <param name="RuleId">Stable rule identifier, for example <c>GHA001</c>.</param>
/// <param name="Severity">How serious the problem is.</param>
/// <param name="File">Workflow path, relative to the scanned root.</param>
/// <param name="Line">1-based line number.</param>
/// <param name="Message">Human-readable description.</param>
/// <param name="Fix">Suggested remediation.</param>
public sealed record Finding(string RuleId, Severity Severity, string File, int Line, string Message, string Fix);

/// <summary>
/// Severity of a finding, ordered from least to most severe.
/// </summary>
public enum Severity
{
    Note = 0,
    Low = 1,
    Medium = 2,
    High = 3,
    Critical = 4,
}

/// <summary>
/// Parsing helpers for <see cref="Severity"/>.
/// </summary>
public static class SeverityParser
{
    /// <summary>
    /// Parses a case-insensitive severity name.
    /// </summary>
    public static bool TryParse(string? text, out Severity severity)
    {
        severity = Severity.Note;
        if (string.IsNullOrWhiteSpace(text) || int.TryParse(text, out _))
        {
            return false;
        }

        return Enum.TryParse(text.Trim(), ignoreCase: true, out severity) && Enum.IsDefined(severity);
    }
}
