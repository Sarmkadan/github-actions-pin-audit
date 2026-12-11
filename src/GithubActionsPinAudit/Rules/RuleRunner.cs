using System.Text;
using System.Text.RegularExpressions;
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
        var files = Directory.Exists(workflowsDir)
            ? EnumerateWorkflowFiles(workflowsDir)
            : EnumerateFallbackFiles(root).Where(HasJobsKey);
        return files.Order(StringComparer.Ordinal).ToList();
    }

    private static readonly EnumerationOptions ListOptions = new()
    {
        RecurseSubdirectories = false,
        IgnoreInaccessible = true,
        AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.System,
    };

    private static readonly string[] ExcludedDirectoryNames = [".git", "node_modules", "bin", "obj", "vendor"];

    private static readonly Regex JobsKeyLine = new(@"^jobs:", RegexOptions.Multiline);

    private const int JobsProbeBytes = 64 * 1024;

    private static IEnumerable<string> EnumerateWorkflowFiles(string dir) =>
        Directory.EnumerateFiles(dir, "*.*", ListOptions)
            .Where(IsYamlFileName)
            .Where(f => new FileInfo(f).LinkTarget is null);

    private static IEnumerable<string> EnumerateFallbackFiles(string dir)
    {
        foreach (var file in Directory.EnumerateFiles(dir, "*.*", ListOptions))
        {
            if (IsYamlFileName(file))
            {
                yield return file;
            }
        }

        foreach (var sub in Directory.EnumerateDirectories(dir, "*", ListOptions))
        {
            if (ExcludedDirectoryNames.Contains(Path.GetFileName(sub), StringComparer.OrdinalIgnoreCase))
            {
                continue;
            }

            foreach (var file in EnumerateFallbackFiles(sub))
            {
                yield return file;
            }
        }
    }

    private static bool IsYamlFileName(string path) =>
        path.EndsWith(".yml", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".yaml", StringComparison.OrdinalIgnoreCase);

    private static bool HasJobsKey(string path)
    {
        try
        {
            using var stream = File.OpenRead(path);
            var buffer = new byte[JobsProbeBytes];
            var read = stream.ReadAtLeast(buffer, buffer.Length, throwOnEndOfStream: false);
            var text = Encoding.UTF8.GetString(buffer, 0, read).TrimStart('\uFEFF');
            return JobsKeyLine.IsMatch(text);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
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
