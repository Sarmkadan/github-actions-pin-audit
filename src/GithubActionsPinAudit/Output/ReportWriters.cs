using System.Globalization;
using System.Text.Json;
using GithubActionsPinAudit.Model;

namespace GithubActionsPinAudit.Output;

/// <summary>
/// Writes findings as human-readable text, one block per finding plus a summary line.
/// </summary>
public static class TextReportWriter
{
    /// <summary>Writes the report.</summary>
    public static void Write(TextWriter writer, IReadOnlyList<Finding> findings, int filesScanned)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(findings);
        foreach (var f in findings)
        {
            writer.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"{TerminalText.Escape(f.File)}:{f.Line}: {f.Severity.ToString().ToLowerInvariant()} {f.RuleId} {TerminalText.Escape(f.Message)}"));
            writer.WriteLine($"    fix: {TerminalText.Escape(f.Fix)}");
        }

        var bySeverity = findings.GroupBy(f => f.Severity)
            .OrderByDescending(g => g.Key)
            .Select(g => string.Create(CultureInfo.InvariantCulture, $"{g.Count()} {g.Key.ToString().ToLowerInvariant()}"));
        var detail = findings.Count == 0 ? string.Empty : $" ({string.Join(", ", bySeverity)})";
        writer.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"{findings.Count} finding(s) in {filesScanned} workflow file(s){detail}."));
    }
}

/// <summary>
/// Writes findings as a JSON array of objects.
/// </summary>
public static class JsonReportWriter
{
    /// <summary>Writes the report.</summary>
    public static void Write(TextWriter writer, IReadOnlyList<Finding> findings)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(findings);
        using var stream = new MemoryStream();
        using (var json = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true }))
        {
            json.WriteStartArray();
            foreach (var f in findings)
            {
                json.WriteStartObject();
                json.WriteString("ruleId", f.RuleId);
                json.WriteString("severity", f.Severity.ToString().ToLowerInvariant());
                json.WriteString("file", f.File);
                json.WriteNumber("line", f.Line);
                json.WriteString("message", f.Message);
                json.WriteString("fix", f.Fix);
                json.WriteEndObject();
            }

            json.WriteEndArray();
        }

        writer.WriteLine(System.Text.Encoding.UTF8.GetString(stream.ToArray()));
    }
}
