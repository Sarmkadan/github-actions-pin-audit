using GithubActionsPinAudit.Model;

namespace GithubActionsPinAudit.Rules;

/// <summary>
/// Discovers workflow files, parses them and runs every rule.
/// </summary>
public sealed class RuleRunner
{
    /// <summary>Rule id reported for files that fail to parse.</summary>
    public const string ParseErrorRuleId = "GHA000";

    /// <summary>Creates a runner with the given rules.</summary>
    public RuleRunner(IEnumerable<IRule> rules)
    {
        ArgumentNullException.ThrowIfNull(rules);
        Rules = rules.ToList();
    }

    /// <summary>Rules executed by this runner.</summary>
    public IReadOnlyList<IRule> Rules { get; }

    /// <summary>All built-in v0.1 rules.</summary>
    public static IReadOnlyList<IRule> DefaultRules() =>
    [
        new UnpinnedActionRule(),
        new MissingPermissionsRule(),
        new WriteAllPermissionsRule(),
        new InvalidPermissionsRule(),
        new PullRequestTargetCheckoutRule(),
        new ScriptInjectionRule(),
    ];

    /// <summary>
    /// Finds workflow files. Prefers <c>.github/workflows</c> under <paramref name="root"/>;
    /// otherwise scans every <c>.yml</c>/<c>.yaml</c> file below it.
    /// </summary>
    public static IReadOnlyList<string> DiscoverWorkflows(string root)
    {
        if (!Directory.Exists(root))
        {
            throw new DirectoryNotFoundException($"Directory not found: {root}");
        }

        var workflowsDir = Path.Combine(root, ".github", "workflows");
        var (dir, option) = Directory.Exists(workflowsDir)
            ? (workflowsDir, SearchOption.TopDirectoryOnly)
            : (root, SearchOption.AllDirectories);
        return Directory.EnumerateFiles(dir, "*.*", option)
            .Where(f => f.EndsWith(".yml", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".yaml", StringComparison.OrdinalIgnoreCase))
            .Order(StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>Scans a directory and returns findings sorted by file, line and rule.</summary>
    public IReadOnlyList<Finding> ScanDirectory(string root)
    {
        var findings = new List<Finding>();
        foreach (var path in DiscoverWorkflows(root))
        {
            var relative = Path.GetRelativePath(root, path).Replace('\\', '/');
            findings.AddRange(ScanText(relative, File.ReadAllText(path)));
        }

        return Sort(findings);
    }

    /// <summary>Parses and evaluates a single workflow text.</summary>
    public IReadOnlyList<Finding> ScanText(string file, string source)
    {
        WorkflowDocument document;
        try
        {
            document = WorkflowParser.Parse(file, source);
        }
        catch (WorkflowParseException ex)
        {
            return [new Finding(ParseErrorRuleId, Severity.High, file, ex.Line, ex.Message, "Fix the YAML syntax so the workflow can be audited.")];
        }

        return Sort(Rules.SelectMany(r => r.Evaluate(document)));
    }

    private static List<Finding> Sort(IEnumerable<Finding> findings) =>
        findings.OrderBy(f => f.File, StringComparer.Ordinal)
            .ThenBy(f => f.Line)
            .ThenBy(f => f.RuleId, StringComparer.Ordinal)
            .ToList();
}
