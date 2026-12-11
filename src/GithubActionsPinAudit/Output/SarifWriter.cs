using GithubActionsPinAudit.Model;
using GithubActionsPinAudit.Rules;
using System.Text.Json;

namespace GithubActionsPinAudit.Output;

/// <summary>
/// Writes findings as a SARIF 2.1.0 log suitable for GitHub code scanning upload.
/// </summary>
public static class SarifWriter
{
    /// <summary>SARIF schema URI.</summary>
    public const string SchemaUri = "https://json.schemastore.org/sarif-2.1.0.json";

    /// <summary>Writes the log.</summary>
    public static void Write(TextWriter writer, IReadOnlyList<Finding> findings, IReadOnlyList<IRule> rules, string toolVersion)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(findings);
        ArgumentNullException.ThrowIfNull(rules);

        using var stream = new MemoryStream();
        using (var json = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true }))
        {
            json.WriteStartObject();
            json.WriteString("$schema", SchemaUri);
            json.WriteString("version", "2.1.0");
            json.WriteStartArray("runs");
            json.WriteStartObject();

            json.WriteStartObject("tool");
            json.WriteStartObject("driver");
            json.WriteString("name", "gha-audit");
            json.WriteString("version", toolVersion);
            json.WriteString("informationUri", "https://github.com/Sarmkadan/github-actions-pin-audit");
            json.WriteStartArray("rules");
            foreach (var rule in rules)
            {
                WriteRuleDescriptor(json, rule.Id, rule.Name, rule.Description, rule.DefaultSeverity);
            }

            // Parse errors are reported under GHA000, which is not part of the rule list; declare it when used.
            if (findings.Any(f => f.RuleId == RuleRunner.ParseErrorRuleId) && !rules.Any(r => r.Id == RuleRunner.ParseErrorRuleId))
            {
                WriteRuleDescriptor(json, RuleRunner.ParseErrorRuleId, "parse-error", "Workflow file that is not valid YAML.", Severity.High);
            }

            json.WriteEndArray();
            json.WriteEndObject();
            json.WriteEndObject();

            json.WriteStartArray("results");
            foreach (var f in findings)
            {
                json.WriteStartObject();
                json.WriteString("ruleId", f.RuleId);
                json.WriteString("level", ToLevel(f.Severity));
                json.WriteStartObject("message");
                json.WriteString("text", $"{f.Message} Fix: {f.Fix}");
                json.WriteEndObject();
                json.WriteStartArray("locations");
                json.WriteStartObject();
                json.WriteStartObject("physicalLocation");
                json.WriteStartObject("artifactLocation");
                json.WriteString("uri", f.File);
                json.WriteEndObject();
                json.WriteStartObject("region");
                json.WriteNumber("startLine", Math.Max(1, f.Line));
                json.WriteEndObject();
                json.WriteEndObject();
                json.WriteEndObject();
                json.WriteEndArray();
                json.WriteEndObject();
            }

            json.WriteEndArray();
            json.WriteEndObject();
            json.WriteEndArray();
            json.WriteEndObject();
        }

        writer.WriteLine(System.Text.Encoding.UTF8.GetString(stream.ToArray()));
    }

    private static void WriteRuleDescriptor(Utf8JsonWriter json, string id, string name, string description, Severity severity)
    {
        json.WriteStartObject();
        json.WriteString("id", id);
        json.WriteString("name", name);
        json.WriteStartObject("shortDescription");
        json.WriteString("text", description);
        json.WriteEndObject();
        json.WriteStartObject("defaultConfiguration");
        json.WriteString("level", ToLevel(severity));
        json.WriteEndObject();
        json.WriteStartObject("properties");
        json.WriteString("security-severity", SecuritySeverity(severity));
        json.WriteEndObject();
        json.WriteEndObject();
    }

    /// <summary>Maps a severity to a SARIF result level.</summary>
    public static string ToLevel(Severity severity) => severity switch
    {
        Severity.Critical or Severity.High => "error",
        Severity.Medium => "warning",
        _ => "note",
    };

    private static string SecuritySeverity(Severity severity) => severity switch
    {
        Severity.Critical => "9.5",
        Severity.High => "7.5",
        Severity.Medium => "5.0",
        Severity.Low => "3.0",
        _ => "1.0",
    };
}
