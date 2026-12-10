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
