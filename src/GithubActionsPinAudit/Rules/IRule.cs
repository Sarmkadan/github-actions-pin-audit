using GithubActionsPinAudit.Model;

namespace GithubActionsPinAudit.Rules;

/// <summary>
/// A check that inspects one workflow and reports findings.
/// </summary>
public interface IRule
{
    /// <summary>Stable identifier, for example <c>GHA001</c>.</summary>
    string Id { get; }

    /// <summary>Short kebab-case name.</summary>
    string Name { get; }

    /// <summary>One-sentence description, used in SARIF rule metadata.</summary>
    string Description { get; }

    /// <summary>Default severity of findings from this rule.</summary>
    Severity DefaultSeverity { get; }

    /// <summary>Evaluates the workflow.</summary>
    IEnumerable<Finding> Evaluate(WorkflowDocument document);
}
