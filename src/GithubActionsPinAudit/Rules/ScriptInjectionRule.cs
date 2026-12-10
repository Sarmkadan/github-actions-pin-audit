using System.Text.RegularExpressions;
using GithubActionsPinAudit.Model;

namespace GithubActionsPinAudit.Rules;

/// <summary>
/// GHA005: untrusted values interpolated directly into a <c>run:</c> script, where they become shell code.
/// Known-tainted <c>github.event</c> fields and <c>github.head_ref</c> are High; <c>github.event</c> fields
/// that are neither known-tainted nor known-safe are Medium; <c>inputs.*</c> of <c>workflow_dispatch</c>
/// and <c>workflow_call</c> workflows are Low.
/// </summary>
public sealed partial class ScriptInjectionRule : IRule
{
    // Event fields a pull request author, committer or other outside party can write. Matched against the
    // normalised, lower-cased path, so "ref" also covers pull_request.head.ref and push.ref.
    private static readonly string[] TaintedSuffixes =
    [
        "title", "body", "message", "ref", "head_branch", "head.label", "tag_name", "page_name", "label.name",
        "author.name", "author.email", "committer.name", "committer.email",
    ];

    // Event fields with a fixed shape: numbers, identifiers, SHAs, booleans, event vocabularies, logins and repository names.
    private static readonly string[] SafeSuffixes =
    [
        "id", "node_id", "number", "sha", "merge_commit_sha", "before", "after", "action", "state", "login", "full_name",
        "created_at", "updated_at", "closed_at", "merged_at", "draft", "merged", "forced", "created", "deleted",
    ];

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
        var workflowInputs = document.Triggers.Contains("workflow_dispatch", StringComparer.Ordinal)
            || document.Triggers.Contains("workflow_call", StringComparer.Ordinal);

        foreach (var job in document.Jobs)
        {
            foreach (var step in job.Steps)
            {
                if (step.Run is null)
                {
                    continue;
                }

                // Expressions are searched for in the raw source so the reported line is exact even when the
                // scalar is folded, multi-line, or has leading blank lines or an indentation indicator.
                var run = step.Run;
                var cursor = run.StartIndex;
                foreach (Match expr in ExpressionPattern().Matches(run.Value))
                {
                    var line = run.TryFindLine(document.Source, expr.Value, cursor, out var matchEnd) ?? run.Line;
                    cursor = matchEnd;

                    var source = ReferencesIn(expr.Groups["body"].Value, workflowInputs).MaxBy(s => s.Severity);
                    if (source is null)
                    {
                        continue;
                    }

                    yield return new Finding(Id, source.Severity, document.File, line,
                        $"'{expr.Value}' expands {source.Subject} into the shell script of job '{job.Id}' step '{step.Label}'. {source.Impact}",
                        $"Pass it through an environment variable: env: {source.EnvName}: {expr.Value} and use \"${source.EnvName}\" in the script.");
                }
            }
        }
    }

    // Every untrusted or unverified reference inside one ${{ ... }} body, including references wrapped in
    // functions such as toJSON() or format(). Known-safe event fields produce nothing.
    private static IEnumerable<Source> ReferencesIn(string body, bool workflowInputs)
    {
        if (HeadRefPattern().IsMatch(body))
        {
            yield return new Source(Severity.High, "untrusted 'github.head_ref'", TaintedImpact, "HEAD_REF");
        }

        foreach (Match match in EventPattern().Matches(body))
        {
            var segments = Segments(match.Groups["path"].Value);
            Source? source = segments.Count > 0 && segments[0] == "inputs" && workflowInputs
                ? InputSource(segments.Skip(1).ToList())
                : EventSource(segments);
            if (source is not null)
            {
                yield return source;
            }
        }

        if (workflowInputs)
        {
            foreach (Match match in InputsPattern().Matches(body))
            {
                yield return InputSource(Segments(match.Groups["path"].Value));
            }
        }
    }

    private static Source? EventSource(List<string> segments)
    {
        if (segments.Count == 0)
        {
            return new Source(Severity.High, "untrusted 'github.event' payload", TaintedImpact, "EVENT");
        }

        var path = string.Join('.', segments);
        var envName = EnvNameFor(segments[^1]);
        if (TaintedSuffixes.Any(s => EndsWithPath(path, s)))
        {
            return new Source(Severity.High, $"untrusted 'github.event.{path}'", TaintedImpact, envName);
        }

        if (SafeSuffixes.Any(s => EndsWithPath(path, s)))
        {
            return null;
        }

        return new Source(Severity.Medium, $"unverified 'github.event.{path}'",
            "Crafted input can execute commands if this field is attacker-controllable.", envName);
    }

    private static Source InputSource(List<string> fields)
    {
        if (fields.Count == 0)
        {
            return new Source(Severity.Low, "workflow input 'inputs'",
                "Crafted input can execute commands if the caller is untrusted.", "INPUTS");
        }

        return new Source(Severity.Low, $"workflow input 'inputs.{string.Join('.', fields)}'",
            "Crafted input can execute commands if the caller is untrusted.", EnvNameFor(fields[^1]));
    }

    // Turns "pull_request.head.ref" into the same string, and "commits[0].message" or "['commits'][*].message"
    // into "commits.message". Indexes and wildcards are dropped; property names are lower-cased because
    // expression property access is case-insensitive.
    private static List<string> Segments(string path)
    {
        var names = new List<string>();
        foreach (Match match in SegmentPattern().Matches(path))
        {
            if (match.Groups["dot"].Success)
            {
                names.Add(match.Groups["dot"].Value.ToLowerInvariant());
            }
            else if (match.Groups["key"].Success)
            {
                names.Add(match.Groups["key"].Value.ToLowerInvariant());
            }
        }

        return names;
    }

    private static bool EndsWithPath(string path, string suffix) =>
        path == suffix || path.EndsWith("." + suffix, StringComparison.Ordinal);

    private static string EnvNameFor(string name) => NonWord().Replace(name, "_").ToUpperInvariant();

    private const string TaintedImpact = "Crafted input can execute commands.";

    private sealed record Source(Severity Severity, string Subject, string Impact, string EnvName);

    [GeneratedRegex(@"\$\{\{(?<body>.*?)\}\}")]
    private static partial Regex ExpressionPattern();

    [GeneratedRegex(@"(?<![\w.])github\.event(?![\w-])(?<path>(?:\.[A-Za-z_][\w-]*|\[\s*(?:'[^']*'|\d+|\*)\s*\])*)")]
    private static partial Regex EventPattern();

    [GeneratedRegex(@"(?<![\w.])github\.head_ref(?![\w-])")]
    private static partial Regex HeadRefPattern();

    [GeneratedRegex(@"(?<![\w.])inputs(?![\w-])(?<path>(?:\.[A-Za-z_][\w-]*|\[\s*'[^']*'\s*\])+)")]
    private static partial Regex InputsPattern();

    [GeneratedRegex(@"\.(?<dot>[A-Za-z_][\w-]*)|\[\s*'(?<key>[^']*)'\s*\]|\[\s*(?:\d+|\*)\s*\]")]
    private static partial Regex SegmentPattern();

    [GeneratedRegex(@"[^A-Za-z0-9_]")]
    private static partial Regex NonWord();
}
