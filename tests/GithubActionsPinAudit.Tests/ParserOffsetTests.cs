using GithubActionsPinAudit.Model;
using GithubActionsPinAudit.Pinning;

namespace GithubActionsPinAudit.Tests;

public class ParserOffsetTests
{
    private const string Uses = "actions/checkout@v4";

    [Fact]
    public void Offsets_AfterEmojiInName()
    {
        const string source = "name: Build \U0001F680\njobs:\n  a:\n    steps:\n      - uses: actions/checkout@v4\n";

        var v = FirstUses(source);

        Assert.Equal(Uses, source.Substring(v.StartIndex, v.EndIndex - v.StartIndex));
    }

    [Fact]
    public void Offsets_WithLeadingBom()
    {
        const string source = "\uFEFFname: build\njobs:\n  a:\n    steps:\n      - uses: actions/checkout@v4\n";

        var v = FirstUses(source);

        Assert.Equal(Uses, source.Substring(v.StartIndex, v.EndIndex - v.StartIndex));
    }

    [Fact]
    public void Offsets_CrlfLineEndings()
    {
        const string source = "name: build\r\njobs:\r\n  a:\r\n    steps:\r\n      - uses: actions/checkout@v4\r\n";

        var v = FirstUses(source);

        Assert.Equal(Uses, source.Substring(v.StartIndex, v.EndIndex - v.StartIndex));
    }

    [Fact]
    public void Offsets_TabInsideComment()
    {
        const string source = "name: build\njobs:\n  a:\n    steps:\n      - uses: actions/checkout@v4 # \tnote\n";

        var v = FirstUses(source);

        Assert.Equal(Uses, source.Substring(v.StartIndex, v.EndIndex - v.StartIndex));
    }

    [Fact]
    public void Offsets_QuotedScalarIncludesQuotes()
    {
        const string source = "name: build\njobs:\n  a:\n    steps:\n      - uses: \"actions/checkout@v4\"\n";

        var v = FirstUses(source);

        Assert.Equal("\"actions/checkout@v4\"", source.Substring(v.StartIndex, v.EndIndex - v.StartIndex));
    }

    [Fact]
    public void Pin_AfterEmoji_RewritesOnlyUsesScalar()
    {
        var pinner = new WorkflowPinner(new FakeShaResolver().Add("actions/checkout", "v4", Scan.Sha));
        const string source = "name: Build \U0001F680\njobs:\n  a:\n    steps:\n      - uses: actions/checkout@v4\n        with:\n          fetch-depth: 0\n";

        var result = pinner.Pin("wf.yml", source);

        Assert.Equal(source.Replace("actions/checkout@v4", $"actions/checkout@{Scan.Sha} # v4"), result.Text);
    }

    private static YamlValue FirstUses(string source) =>
        WorkflowParser.Parse("wf.yml", source).Jobs[0].Steps[0].Uses!;
}
