using GithubActionsPinAudit.Model;
using GithubActionsPinAudit.Output;
using GithubActionsPinAudit.Rules;

namespace GithubActionsPinAudit.Tests;

public class TextReportEscapingTests
{
    [Theory]
    [InlineData("a\nb", "a\\nb")]
    [InlineData("a\r\nb", "a\\r\\nb")]
    [InlineData("\u001b[31m", "\\u001B[31m")]
    [InlineData("x\u2028y", "x\\u2028y")]
    [InlineData("\u0085", "\\u0085")]
    public void Escape_ControlCharacters(string input, string expected)
    {
        Assert.Equal(expected, TerminalText.Escape(input));
    }

    [Theory]
    [InlineData("plain text")]
    [InlineData("naïve café Ünïcödé")]
    public void Escape_CleanText_ReturnsSameInstance(string input)
    {
        Assert.Same(input, TerminalText.Escape(input));
    }

    [Fact]
    public void Write_MessageWithNewlineAndWorkflowCommand_StaysOnOneLine()
    {
        var finding = new Finding("GHA001", Severity.High, "wf.yml", 3, "bad\n::error::forged", "do\rit");
        var sw = new StringWriter();

        TextReportWriter.Write(sw, [finding], 1);

        var lines = sw.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(3, lines.Length);
        Assert.DoesNotContain(lines, l => l.StartsWith("::", StringComparison.Ordinal));
    }

    [Fact]
    public void Scan_StepNameWithEscapedNewline_ReportIsTwoLinesPerFinding()
    {
        var findings = new RuleRunner([new ScriptInjectionRule()])
            .ScanText("wf.yml", "jobs:\n  a:\n    steps:\n      - name: \"x\\n::warning::pwned\"\n        run: echo ${{ github.head_ref }}\n");
        Assert.NotEmpty(findings);

        var sw = new StringWriter();
        TextReportWriter.Write(sw, findings, 1);

        var lines = sw.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(findings.Count * 2 + 1, lines.Length);
        Assert.DoesNotContain(lines, l => l.StartsWith("::warning", StringComparison.Ordinal));
    }
}
