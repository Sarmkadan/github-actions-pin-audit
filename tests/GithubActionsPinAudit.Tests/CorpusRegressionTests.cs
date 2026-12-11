using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using GithubActionsPinAudit.Model;
using GithubActionsPinAudit.Output;
using GithubActionsPinAudit.Rules;

namespace GithubActionsPinAudit.Tests;

/// <summary>
/// Regression corpus: every <c>Fixtures/corpus/&lt;name&gt;.yml</c> is scanned as a repository workflow, and its
/// findings (rule id, severity, line) must equal <c>&lt;name&gt;.expected.json</c>.
/// </summary>
/// <remarks>
/// Regenerate expected files after an intentional rule or parser change with the test-only environment variable
/// <c>GHA_AUDIT_UPDATE_CORPUS=1</c>, for example <c>GHA_AUDIT_UPDATE_CORPUS=1 dotnet test</c>. Files are written into
/// the source tree, not the build output. Regeneration checks nothing, so review every changed finding in the diff.
/// </remarks>
public class CorpusRegressionTests
{
    private const string UpdateVariable = "GHA_AUDIT_UPDATE_CORPUS";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
    };

    public static IEnumerable<object[]> Workflows() =>
        Directory.EnumerateFiles(BuildCorpusDirectory(), "*.yml")
            .Select(p => (object[])[Path.GetFileNameWithoutExtension(p)])
            .OrderBy(row => (string)row[0], StringComparer.Ordinal);

    [Theory]
    [MemberData(nameof(Workflows))]
    public void Workflow_FindingsMatchExpectedFile(string name)
    {
        var expectedName = name + ".expected.json";

        using var dir = new TempDir();
        dir.Write(Path.Combine(".github", "workflows", name + ".yml"),
            File.ReadAllText(Path.Combine(BuildCorpusDirectory(), name + ".yml")));
        var actual = ToCorpusFindings(new RuleRunner(RuleRunner.DefaultRules()).ScanDirectory(dir.Path));

        if (Environment.GetEnvironmentVariable(UpdateVariable) == "1")
        {
            File.WriteAllText(Path.Combine(SourceCorpusDirectory(), expectedName),
                JsonSerializer.Serialize(actual, JsonOptions) + "\n");
            return;
        }

        var expectedPath = Path.Combine(BuildCorpusDirectory(), expectedName);
        Assert.True(File.Exists(expectedPath), $"{expectedName} is missing; create it with {UpdateVariable}=1.");
        var expected = JsonSerializer.Deserialize<List<CorpusFinding>>(File.ReadAllText(expectedPath), JsonOptions) ?? [];

        var diff = RenderDiff(expected.Select(Format).ToList(), actual.Select(Format).ToList());
        Assert.True(diff.Length == 0, $"{name}.yml findings differ from {expectedName} (- expected, + actual):\n{diff}");
    }

    // The findings go through JsonReportWriter, so the corpus also pins the JSON report shape.
    private static List<CorpusFinding> ToCorpusFindings(IReadOnlyList<Finding> findings)
    {
        var writer = new StringWriter();
        JsonReportWriter.Write(writer, findings);
        using var doc = JsonDocument.Parse(writer.ToString());
        return doc.RootElement.EnumerateArray()
            .Select(e => new CorpusFinding(
                e.GetProperty("ruleId").GetString()!,
                e.GetProperty("severity").GetString()!,
                e.GetProperty("line").GetInt32()))
            .ToList();
    }

    private static string Format(CorpusFinding f) => $"{f.RuleId} {f.Severity} line {f.Line}";

    // Line-based LCS diff: unchanged lines are prefixed with two spaces, "-" marks expected-only and "+" actual-only.
    // Returns an empty string when the sequences are equal.
    private static string RenderDiff(List<string> expected, List<string> actual)
    {
        var n = expected.Count;
        var m = actual.Count;
        if (n == 0 && m == 0)
        {
            return string.Empty;
        }

        var lcs = new int[n + 1, m + 1];
        for (var i = n - 1; i >= 0; i--)
        {
            for (var j = m - 1; j >= 0; j--)
            {
                lcs[i, j] = expected[i] == actual[j]
                    ? lcs[i + 1, j + 1] + 1
                    : Math.Max(lcs[i + 1, j], lcs[i, j + 1]);
            }
        }

        if (lcs[0, 0] == n && n == m)
        {
            return string.Empty;
        }

        var sb = new StringBuilder();
        var a = 0;
        var b = 0;
        while (a < n || b < m)
        {
            if (a < n && b < m && expected[a] == actual[b])
            {
                sb.Append("  ").AppendLine(expected[a]);
                a++;
                b++;
            }
            else if (b < m && (a == n || lcs[a, b + 1] >= lcs[a + 1, b]))
            {
                sb.Append("+ ").AppendLine(actual[b]);
                b++;
            }
            else
            {
                sb.Append("- ").AppendLine(expected[a]);
                a++;
            }
        }

        return sb.ToString();
    }

    private static string BuildCorpusDirectory() => Path.Combine(AppContext.BaseDirectory, "Fixtures", "corpus");

    private static string SourceCorpusDirectory([CallerFilePath] string testFile = "") =>
        Path.Combine(Path.GetDirectoryName(testFile)!, "Fixtures", "corpus");

    internal sealed record CorpusFinding(string RuleId, string Severity, int Line);
}
