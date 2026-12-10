namespace GithubActionsPinAudit.Model;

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
