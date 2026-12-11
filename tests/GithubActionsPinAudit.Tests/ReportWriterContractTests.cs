using System.Globalization;
using System.Text.Json;
using GithubActionsPinAudit.Model;
using GithubActionsPinAudit.Output;
using GithubActionsPinAudit.Rules;

namespace GithubActionsPinAudit.Tests;

[Collection("culture")]
public class ReportWriterContractTests
{
    private const string File = ".github/workflows/ci.yml";

    [Fact]
    public void Text_NoFindings_PrintsOnlySummary()
    {
        var sw = new StringWriter();
        TextReportWriter.Write(sw, [], 2);

        Assert.Equal("0 finding(s) in 2 workflow file(s)." + Environment.NewLine, sw.ToString());
    }

    [Fact]
    public void Text_SummaryGroupsBySeverityDescending()
    {
        var findings = new[]
        {
            new Finding("GHA001", Severity.Low, File, 1, "msg", "fix"),
            new Finding("GHA002", Severity.Critical, File, 2, "msg", "fix"),
            new Finding("GHA003", Severity.High, File, 3, "msg", "fix"),
            new Finding("GHA004", Severity.High, File, 4, "msg", "fix"),
            new Finding("GHA005", Severity.Note, File, 5, "msg", "fix"),
        };
        var sw = new StringWriter();
        TextReportWriter.Write(sw, findings, 1);

        var lines = Lines(sw);
        Assert.EndsWith("(1 critical, 2 high, 1 low, 1 note).", lines[^1], StringComparison.Ordinal);
    }

    [Fact]
    public void Text_FixLineIsIndentedFourSpaces()
    {
        var sw = new StringWriter();
        TextReportWriter.Write(sw, [new Finding("GHA001", Severity.High, File, 7, "msg", "pin it")], 1);

        Assert.Equal("    fix: pin it", Lines(sw)[1]);
    }

    [Theory]
    [InlineData("tr-TR")]
    [InlineData("ar-SA")]
    [InlineData("de-DE")]
    public void Text_IsCultureInvariant(string cultureName)
    {
        RunInCulture(cultureName, () =>
        {
            var sw = new StringWriter();
            TextReportWriter.Write(sw, [new Finding("GHA004", Severity.Critical, File, 1234, "msg", "fix")], 1);

            Assert.StartsWith(".github/workflows/ci.yml:1234: critical GHA004", Lines(sw)[0], StringComparison.Ordinal);
        });
    }

    [Fact]
    public void Json_EmptyFindings_IsEmptyArray()
    {
        var sw = new StringWriter();
        JsonReportWriter.Write(sw, []);

        Assert.Equal("[]", sw.ToString().Trim());
    }

    [Fact]
    public void Json_PropertyNamesAndOrder()
    {
        var sw = new StringWriter();
        JsonReportWriter.Write(sw, [new Finding("GHA001", Severity.High, File, 7, "msg", "pin it")]);

        using var doc = JsonDocument.Parse(sw.ToString());
        var names = doc.RootElement[0].EnumerateObject().Select(p => p.Name).ToArray();
        Assert.Equal(["ruleId", "severity", "file", "line", "message", "fix"], names);
    }

    [Fact]
    public void Json_NonAsciiAndControlCharacters_RoundTrip()
    {
        const string message = "Grüße 中文 \n tab\t";
        var sw = new StringWriter();
        JsonReportWriter.Write(sw, [new Finding("GHA001", Severity.High, File, 7, message, "fix")]);

        using var doc = JsonDocument.Parse(sw.ToString());
        Assert.Equal(message, doc.RootElement[0].GetProperty("message").GetString());
    }

    [Theory]
    [InlineData(Severity.Note, "note")]
    [InlineData(Severity.Low, "low")]
    [InlineData(Severity.Medium, "medium")]
    [InlineData(Severity.High, "high")]
    [InlineData(Severity.Critical, "critical")]
    public void Json_SeverityIsLowerCaseUnderTurkishCulture(Severity severity, string expected)
    {
        RunInCulture("tr-TR", () =>
        {
            var sw = new StringWriter();
            JsonReportWriter.Write(sw, [new Finding("GHA001", severity, File, 1, "msg", "fix")]);

            using var doc = JsonDocument.Parse(sw.ToString());
            Assert.Equal(expected, doc.RootElement[0].GetProperty("severity").GetString());
        });
    }

    [Fact]
    public void Sarif_EmptyFindings_HasEmptyResultsAndAllRules()
    {
        var rules = new IRule[] { new FakeRule("GHA901", Severity.High), new FakeRule("GHA902", Severity.Low) };
        var sw = new StringWriter();
        SarifWriter.Write(sw, [], rules, "1.0.0");

        using var doc = JsonDocument.Parse(sw.ToString());
        var run = doc.RootElement.GetProperty("runs")[0];
        Assert.Equal(0, run.GetProperty("results").GetArrayLength());
        Assert.Equal(rules.Length, run.GetProperty("tool").GetProperty("driver").GetProperty("rules").GetArrayLength());
    }

    [Theory]
    [InlineData(Severity.Critical, "9.5")]
    [InlineData(Severity.High, "7.5")]
    [InlineData(Severity.Medium, "5.0")]
    [InlineData(Severity.Low, "3.0")]
    [InlineData(Severity.Note, "1.0")]
    public void Sarif_SecuritySeverityPerRule(Severity severity, string securitySeverity)
    {
        var sw = new StringWriter();
        SarifWriter.Write(sw, [], [new FakeRule("GHA900", severity)], "1.0.0");

        using var doc = JsonDocument.Parse(sw.ToString());
        var rule = doc.RootElement.GetProperty("runs")[0].GetProperty("tool").GetProperty("driver").GetProperty("rules")[0];
        Assert.Equal(securitySeverity, rule.GetProperty("properties").GetProperty("security-severity").GetString());
        Assert.Equal(SarifWriter.ToLevel(severity), rule.GetProperty("defaultConfiguration").GetProperty("level").GetString());
    }

    [Fact]
    public void Sarif_LineZero_ClampedToOne()
    {
        var sw = new StringWriter();
        SarifWriter.Write(sw, [new Finding("GHA001", Severity.High, File, 0, "msg", "fix")], [], "1.0.0");

        using var doc = JsonDocument.Parse(sw.ToString());
        var region = doc.RootElement.GetProperty("runs")[0].GetProperty("results")[0]
            .GetProperty("locations")[0].GetProperty("physicalLocation").GetProperty("region");
        Assert.Equal(1, region.GetProperty("startLine").GetInt32());
    }

    [Fact]
    public void Sarif_MessageCombinesMessageAndFix()
    {
        var sw = new StringWriter();
        SarifWriter.Write(sw, [new Finding("GHA001", Severity.High, File, 1, "msg", "pin it")], [], "1.0.0");

        using var doc = JsonDocument.Parse(sw.ToString());
        var text = doc.RootElement.GetProperty("runs")[0].GetProperty("results")[0]
            .GetProperty("message").GetProperty("text").GetString();
        Assert.Equal("msg Fix: pin it", text);
    }

    [Fact]
    public void Sarif_SchemaAndToolMetadata()
    {
        var sw = new StringWriter();
        SarifWriter.Write(sw, [], [], "9.9.9-test");

        using var doc = JsonDocument.Parse(sw.ToString());
        Assert.Equal(SarifWriter.SchemaUri, doc.RootElement.GetProperty("$schema").GetString());
        var driver = doc.RootElement.GetProperty("runs")[0].GetProperty("tool").GetProperty("driver");
        Assert.Equal("gha-audit", driver.GetProperty("name").GetString());
        Assert.Equal("9.9.9-test", driver.GetProperty("version").GetString());
    }

    [Fact]
    public void Writers_NullArguments_Throw()
    {
        var writer = new StringWriter();

        Assert.Throws<ArgumentNullException>(() => TextReportWriter.Write(null!, [], 0));
        Assert.Throws<ArgumentNullException>(() => TextReportWriter.Write(writer, null!, 0));

        Assert.Throws<ArgumentNullException>(() => JsonReportWriter.Write(null!, []));
        Assert.Throws<ArgumentNullException>(() => JsonReportWriter.Write(writer, null!));

        Assert.Throws<ArgumentNullException>(() => SarifWriter.Write(null!, [], [], "1.0.0"));
        Assert.Throws<ArgumentNullException>(() => SarifWriter.Write(writer, null!, [], "1.0.0"));
        Assert.Throws<ArgumentNullException>(() => SarifWriter.Write(writer, [], null!, "1.0.0"));
    }

    private static string[] Lines(StringWriter sw) =>
        sw.ToString().Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);

    private static void RunInCulture(string cultureName, Action action)
    {
        var previousCulture = CultureInfo.CurrentCulture;
        var previousUiCulture = CultureInfo.CurrentUICulture;
        try
        {
            var culture = new CultureInfo(cultureName);
            CultureInfo.CurrentCulture = culture;
            CultureInfo.CurrentUICulture = culture;
            action();
        }
        finally
        {
            CultureInfo.CurrentCulture = previousCulture;
            CultureInfo.CurrentUICulture = previousUiCulture;
        }
    }

    private sealed class FakeRule(string id, Severity severity) : IRule
    {
        public string Id => id;

        public string Name => "fake-rule";

        public string Description => "Fake rule for writer tests.";

        public Severity DefaultSeverity => severity;

        public IEnumerable<Finding> Evaluate(WorkflowDocument document) => [];
    }
}
