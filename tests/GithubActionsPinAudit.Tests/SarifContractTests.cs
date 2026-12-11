using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using GithubActionsPinAudit.Output;
using GithubActionsPinAudit.Rules;

namespace GithubActionsPinAudit.Tests;

public class SarifContractTests
{
    private static readonly Regex DriveLetter = new(@"^[A-Za-z]:", RegexOptions.CultureInvariant);

    private static readonly string[] AllowedLevels = ["error", "warning", "note"];

    private static SarifDoc Generate(string fixture)
    {
        var runner = new RuleRunner(RuleRunner.DefaultRules());
        var findings = runner.ScanDirectory(fixture);
        var sw = new StringWriter();
        SarifWriter.Write(sw, findings, runner.Rules, "0.1.0");
        return new SarifDoc(sw.ToString());
    }

    [Fact]
    public void Root_HasSchemaVersionAndSingleRun()
    {
        using var doc = Generate(Scan.Fixture("insecure"));

        Assert.Equal(SarifWriter.SchemaUri, doc.Root.GetProperty("$schema").GetString());
        Assert.Equal("2.1.0", doc.Root.GetProperty("version").GetString());
        Assert.Equal(JsonValueKind.Array, doc.Root.GetProperty("runs").ValueKind);
        Assert.Equal(1, doc.Root.GetProperty("runs").GetArrayLength());
    }

    [Fact]
    public void Driver_RuleIdsAreUniqueAndMatchRuleList()
    {
        using var doc = Generate(Scan.Fixture("insecure"));

        var ids = doc.Rules.EnumerateArray().Select(r => r.GetProperty("id").GetString()!).ToList();

        Assert.Equal(ids.Distinct(StringComparer.Ordinal).Count(), ids.Count);
        Assert.Equal(RuleRunner.DefaultRules().Select(r => r.Id), ids);
    }

    [Fact]
    public void EveryResultRuleId_ExistsInDriverRules()
    {
        using var doc = Generate(Scan.Fixture("insecure"));

        var declared = doc.Rules.EnumerateArray().Select(r => r.GetProperty("id").GetString()).ToHashSet(StringComparer.Ordinal);
        foreach (var result in doc.Results.EnumerateArray())
        {
            Assert.Contains(result.GetProperty("ruleId").GetString(), declared);
        }
    }

    [Fact]
    public void EveryResultRuleId_ExistsInDriverRules_ForParseErrors()
    {
        using var dir = new TempDir();
        var workflows = Path.Combine(dir.Path, ".github", "workflows");
        Directory.CreateDirectory(workflows);
        File.WriteAllText(Path.Combine(workflows, "broken.yml"), "on: [push\njobs: {\n");

        using var doc = Generate(dir.Path);

        var results = doc.Results.EnumerateArray().ToList();
        Assert.Single(results);
        Assert.Equal(RuleRunner.ParseErrorRuleId, results[0].GetProperty("ruleId").GetString());

        var declared = doc.Rules.EnumerateArray().Select(r => r.GetProperty("id").GetString()).ToHashSet(StringComparer.Ordinal);
        Assert.Contains(RuleRunner.ParseErrorRuleId, declared);
    }

    [Fact]
    public void Results_HaveRequiredLocationFields()
    {
        using var doc = Generate(Scan.Fixture("insecure"));

        var results = doc.Results.EnumerateArray().ToList();
        Assert.NotEmpty(results);
        foreach (var result in results)
        {
            var locations = result.GetProperty("locations");
            Assert.True(locations.GetArrayLength() >= 1);
            var physical = locations[0].GetProperty("physicalLocation");

            var uri = physical.GetProperty("artifactLocation").GetProperty("uri").GetString();
            Assert.False(string.IsNullOrEmpty(uri));
            Assert.DoesNotContain('\\', uri);

            Assert.True(physical.GetProperty("region").GetProperty("startLine").GetInt32() >= 1);
        }
    }

    [Fact]
    public void Levels_AreOnlyErrorWarningNote()
    {
        using var doc = Generate(Scan.Fixture("insecure"));

        var levels = doc.Results.EnumerateArray().Select(r => r.GetProperty("level").GetString())
            .Concat(doc.Rules.EnumerateArray().Select(r => r.GetProperty("defaultConfiguration").GetProperty("level").GetString()))
            .ToList();

        Assert.NotEmpty(levels);
        Assert.All(levels, level => Assert.Contains(level, AllowedLevels));
    }

    [Fact]
    public void SecuritySeverity_IsNumericStringBetween0And10()
    {
        using var doc = Generate(Scan.Fixture("insecure"));

        foreach (var rule in doc.Rules.EnumerateArray())
        {
            var text = rule.GetProperty("properties").GetProperty("security-severity").GetString();
            Assert.True(double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value), text);
            Assert.InRange(value, 0.0, 10.0);
        }
    }

    [Fact]
    public void Uri_IsRelativeAndNotAbsolutePath()
    {
        using var doc = Generate(Scan.Fixture("insecure"));

        foreach (var result in doc.Results.EnumerateArray())
        {
            var uri = result.GetProperty("locations")[0].GetProperty("physicalLocation")
                .GetProperty("artifactLocation").GetProperty("uri").GetString()!;

            Assert.False(uri.StartsWith('/'), uri);
            Assert.False(DriveLetter.IsMatch(uri), uri);
            Assert.DoesNotContain("://", uri, StringComparison.Ordinal);
            Assert.DoesNotContain("..", uri.Split('/'), StringComparer.Ordinal);
        }
    }

    [Fact]
    public void Output_IsDeterministic()
    {
        using var first = Generate(Scan.Fixture("insecure"));
        using var second = Generate(Scan.Fixture("insecure"));

        Assert.Equal(first.Raw, second.Raw);
    }

    [Fact]
    public void Output_EndsWithSingleNewline()
    {
        using var doc = Generate(Scan.Fixture("insecure"));

        var normalized = doc.Raw.Replace("\r\n", "\n", StringComparison.Ordinal);
        Assert.EndsWith("}\n", normalized, StringComparison.Ordinal);
        Assert.False(normalized.EndsWith("\n\n", StringComparison.Ordinal));
    }

    /// <summary>A generated SARIF log parsed for structural assertions.</summary>
    private sealed class SarifDoc : IDisposable
    {
        public SarifDoc(string raw)
        {
            Raw = raw;
            Document = JsonDocument.Parse(raw);
        }

        public string Raw { get; }

        private JsonDocument Document { get; }

        public JsonElement Root => Document.RootElement;

        public JsonElement Rules => Root.GetProperty("runs")[0].GetProperty("tool").GetProperty("driver").GetProperty("rules");

        public JsonElement Results => Root.GetProperty("runs")[0].GetProperty("results");

        public void Dispose() => Document.Dispose();
    }
}
