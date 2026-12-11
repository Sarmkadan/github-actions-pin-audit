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
        var name = text?.Trim();
        if (string.Equals(name, "note", StringComparison.OrdinalIgnoreCase))
        {
            severity = Severity.Note;
            return true;
        }

        if (string.Equals(name, "low", StringComparison.OrdinalIgnoreCase))
        {
            severity = Severity.Low;
            return true;
        }

        if (string.Equals(name, "medium", StringComparison.OrdinalIgnoreCase))
        {
            severity = Severity.Medium;
            return true;
        }

        if (string.Equals(name, "high", StringComparison.OrdinalIgnoreCase))
        {
            severity = Severity.High;
            return true;
        }

        if (string.Equals(name, "critical", StringComparison.OrdinalIgnoreCase))
        {
            severity = Severity.Critical;
            return true;
        }

        return false;
    }
}
