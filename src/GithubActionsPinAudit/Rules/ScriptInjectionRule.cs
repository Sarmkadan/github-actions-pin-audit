using System.Text.RegularExpressions;
using GithubActionsPinAudit.Model;

namespace GithubActionsPinAudit.Rules;

/// <summary>
/// GHA005: attacker-controlled <c>${{ github.event.* }}</c> (or <c>github.head_ref</c>) expressions
/// interpolated directly into a <c>run:</c> script, where they become shell code.
/// </summary>
public sealed partial class ScriptInjectionRule : IRule
{
    /// <inheritdoc />
    public string Id => "GHA005";

    /// <inheritdoc />
    public string Name => "script-injection";

    /// <inheritdoc />
    public string Description => "Untrusted event data is interpolated directly into a run script.";

    /// <inheritdoc />
    public Severity DefaultSeverity => Severity.High;

    /// <inheritdoc />
    public IEnumerable<Finding> Evaluate(WorkflowDocument document)
    {
        foreach (var job in document.Jobs)
        {
            foreach (var step in job.Steps)
            {
                if (step.Run is null)
                {
                    continue;
                }

                var lines = step.Run.Value.Split('\n');
                for (var i = 0; i < lines.Length; i++)
                {
                    foreach (Match expr in ExpressionPattern().Matches(lines[i]))
                    {
                        var body = expr.Groups["body"].Value;
                        var source = TaintedPattern().Match(body);
                        if (!source.Success)
                        {
                            continue;
                        }

                        var envName = EnvNameFor(source.Value);
                        yield return new Finding(Id, DefaultSeverity, document.File, step.Run.SourceLineOf(i),
                            $"'{expr.Value}' is expanded into the shell script of job '{job.Id}' step '{step.Label}'; crafted input can execute commands.",
                            $"Pass it through an environment variable: env: {envName}: {expr.Value} and use \"${envName}\" in the script.");
                    }
                }
            }
        }
    }

    private static string EnvNameFor(string expression)
    {
        var last = expression.Split('.').Last(p => p.Length > 0);
        return NonWord().Replace(last, "_").ToUpperInvariant();
    }

    [GeneratedRegex(@"\$\{\{(?<body>.*?)\}\}")]
    private static partial Regex ExpressionPattern();

    [GeneratedRegex(@"\b(github\.event\.[A-Za-z0-9_.\-\[\]'""*]+|github\.head_ref)\b")]
    private static partial Regex TaintedPattern();

    [GeneratedRegex(@"[^A-Za-z0-9_]")]
    private static partial Regex NonWord();
}
