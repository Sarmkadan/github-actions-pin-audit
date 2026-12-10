using System.Text;
using GithubActionsPinAudit.Cli;
using GithubActionsPinAudit.Pinning;

namespace GithubActionsPinAudit.Tests;

public class WorkflowPinnerTests
{
    [Fact]
    public void Pin_ResolvedTag_RewritesWithVersionComment()
    {
        var pinner = new WorkflowPinner(new FakeShaResolver().Add("actions/checkout", "v4", Scan.Sha));
        const string yaml = "jobs:\n  a:\n    steps:\n      - uses: actions/checkout@v4\n      - run: echo ok\n";

        var result = pinner.Pin("wf.yml", yaml);

        Assert.Equal($"jobs:\n  a:\n    steps:\n      - uses: actions/checkout@{Scan.Sha} # v4\n      - run: echo ok\n", result.Text);
        Assert.True(Assert.Single(result.Changes).Resolved);
    }

    [Fact]
    public void Pin_ExistingComment_IsReplaced()
    {
        var pinner = new WorkflowPinner(new FakeShaResolver().Add("actions/setup-dotnet", "v4", Scan.Sha2));

        var result = pinner.Pin("wf.yml", "jobs:\n  a:\n    steps:\n      - uses: actions/setup-dotnet@v4   # old note\n");

        Assert.Equal($"jobs:\n  a:\n    steps:\n      - uses: actions/setup-dotnet@{Scan.Sha2} # v4\n", result.Text);
    }

    [Fact]
    public void Pin_QuotedScalar_KeepsQuotes()
    {
        var pinner = new WorkflowPinner(new FakeShaResolver().Add("actions/checkout", "v4", Scan.Sha));

        var result = pinner.Pin("wf.yml", "jobs:\n  a:\n    steps:\n      - uses: \"actions/checkout@v4\"\n");

        Assert.Contains($"uses: \"actions/checkout@{Scan.Sha}\" # v4", result.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void Pin_SubPathAndReusableWorkflow_KeepPathAndResolveByRepository()
    {
        var resolver = new FakeShaResolver().Add("github/codeql-action", "v3", Scan.Sha).Add("org/shared", "main", Scan.Sha2);
        const string yaml = "jobs:\n  a:\n    steps:\n      - uses: github/codeql-action/init@v3\n  b:\n    uses: org/shared/.github/workflows/ci.yml@main\n";

        var result = new WorkflowPinner(resolver).Pin("wf.yml", yaml);

        Assert.Contains($"github/codeql-action/init@{Scan.Sha} # v3", result.Text, StringComparison.Ordinal);
        Assert.Contains($"org/shared/.github/workflows/ci.yml@{Scan.Sha2} # main", result.Text, StringComparison.Ordinal);
        Assert.Equal([4, 6], result.Changes.Select(c => c.Line));
    }

    [Fact]
    public void Pin_UnknownRef_LeftUntouchedAndReported()
    {
        const string yaml = "jobs:\n  a:\n    steps:\n      - uses: actions/cache@v4\n";

        var result = new WorkflowPinner(new FakeShaResolver()).Pin("wf.yml", yaml);

        Assert.Equal(yaml, result.Text);
        Assert.False(Assert.Single(result.Changes).Resolved);
    }

    [Fact]
    public void Pin_AlreadyPinnedAndLocal_NotTouched()
    {
        var resolver = new FakeShaResolver();
        var yaml = $"jobs:\n  a:\n    steps:\n      - uses: actions/checkout@{Scan.Sha} # v4\n      - uses: ./local\n";

        var result = new WorkflowPinner(resolver).Pin("wf.yml", yaml);

        Assert.Equal(yaml, result.Text);
        Assert.Empty(resolver.Calls);
    }

    [Fact]
    public void Pin_FlowMapping_KeepsClosingBrace()
    {
        var pinner = new WorkflowPinner(new FakeShaResolver().Add("actions/checkout", "v4", Scan.Sha));

        var result = pinner.Pin("wf.yml", "jobs:\n  a:\n    steps:\n      - { uses: actions/checkout@v4 }\n");

        Assert.Contains($"{{ uses: actions/checkout@{Scan.Sha} }}", result.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void Pin_Utf8Bom_IsKeptAndUsesRewritten()
    {
        var pinner = new WorkflowPinner(new FakeShaResolver().Add("actions/checkout", "v4", Scan.Sha));
        const string body = "jobs:\n  a:\n    steps:\n      - uses: actions/checkout@v4\n";

        var result = pinner.Pin("wf.yml", "\uFEFF" + body);

        Assert.Equal($"\uFEFFjobs:\n  a:\n    steps:\n      - uses: actions/checkout@{Scan.Sha} # v4\n", result.Text);
        Assert.Equal(4, Assert.Single(result.Changes).Line);
    }

    [Fact]
    public void Pin_CrlfLineEndings_CommentIsInsertedBeforeCarriageReturn()
    {
        var resolver = new FakeShaResolver().Add("actions/checkout", "v4", Scan.Sha).Add("actions/setup-dotnet", "v4", Scan.Sha2);
        const string yaml = "jobs:\r\n  a:\r\n    steps:\r\n      - uses: actions/checkout@v4\r\n      - uses: actions/setup-dotnet@v4   # old note\r\n      - run: echo ok\r\n";

        var result = new WorkflowPinner(resolver).Pin("wf.yml", yaml);

        Assert.Equal(
            $"jobs:\r\n  a:\r\n    steps:\r\n      - uses: actions/checkout@{Scan.Sha} # v4\r\n      - uses: actions/setup-dotnet@{Scan.Sha2} # v4\r\n      - run: echo ok\r\n",
            result.Text);
    }

    [Fact]
    public void Pin_NonAsciiBeforeUses_RewritesExactSpan()
    {
        var pinner = new WorkflowPinner(new FakeShaResolver().Add("actions/checkout", "v4", Scan.Sha));
        const string yaml = "jobs:\n  a:\n    steps:\n      - name: Caf\u00E9 \U0001F600 \u4F60\u597D build\n        uses: actions/checkout@v4 # \u00FCn\u00EFcode\n      - name: \u00E9\n        uses: actions/checkout@v4\n";

        var result = pinner.Pin("wf.yml", yaml);

        Assert.Equal(
            $"jobs:\n  a:\n    steps:\n      - name: Caf\u00E9 \U0001F600 \u4F60\u597D build\n        uses: actions/checkout@{Scan.Sha} # v4\n      - name: \u00E9\n        uses: actions/checkout@{Scan.Sha} # v4\n",
            result.Text);
        Assert.Equal([5, 7], result.Changes.Select(c => c.Line));
    }

    [Fact]
    public void Pin_MultiDocumentStream_RewritesEveryDocument()
    {
        var resolver = new FakeShaResolver().Add("actions/checkout", "v4", Scan.Sha).Add("actions/cache", "v4", Scan.Sha2);
        const string yaml = "jobs:\n  a:\n    steps:\n      - uses: actions/checkout@v4\n---\njobs:\n  b:\n    steps:\n      - uses: actions/cache@v4\n";

        var result = new WorkflowPinner(resolver).Pin("wf.yml", yaml);

        Assert.Equal(
            $"jobs:\n  a:\n    steps:\n      - uses: actions/checkout@{Scan.Sha} # v4\n---\njobs:\n  b:\n    steps:\n      - uses: actions/cache@{Scan.Sha2} # v4\n",
            result.Text);
        Assert.Equal([4, 9], result.Changes.Select(c => c.Line));
    }

    [Fact]
    public void Pin_AliasedValue_RewritesAnchorOnceAndKeepsAlias()
    {
        var resolver = new FakeShaResolver().Add("actions/checkout", "v4", Scan.Sha);
        const string yaml = "jobs:\n  a:\n    steps:\n      - uses: &ck actions/checkout@v4\n      - uses: *ck\n";

        var result = new WorkflowPinner(resolver).Pin("wf.yml", yaml);

        Assert.Equal($"jobs:\n  a:\n    steps:\n      - uses: &ck actions/checkout@{Scan.Sha} # v4\n      - uses: *ck\n", result.Text);
        Assert.Equal(4, Assert.Single(result.Changes).Line);
        Assert.Single(resolver.Calls);
    }

    [Fact]
    public void Pin_AliasedStep_RewritesAnchorOnceAndKeepsAlias()
    {
        var resolver = new FakeShaResolver().Add("actions/checkout", "v4", Scan.Sha);
        const string yaml = "jobs:\n  a:\n    steps:\n      - &ck\n        uses: actions/checkout@v4\n      - *ck\n";

        var result = new WorkflowPinner(resolver).Pin("wf.yml", yaml);

        Assert.Equal($"jobs:\n  a:\n    steps:\n      - &ck\n        uses: actions/checkout@{Scan.Sha} # v4\n      - *ck\n", result.Text);
        Assert.Single(result.Changes);
        Assert.Single(resolver.Calls);
    }

    [Fact]
    public void Pin_BlockScalarUses_BecomesPlainValueAndKeepsFollowingKeys()
    {
        var resolver = new FakeShaResolver().Add("actions/checkout", "v4", Scan.Sha).Add("actions/setup-dotnet", "v4", Scan.Sha2);
        const string yaml = "jobs:\n  a:\n    steps:\n      - uses: |-\n          actions/checkout@v4\n        with:\n          fetch-depth: 0\n      - uses: >\n          actions/setup-dotnet@v4\n      - run: echo ok\n";

        var result = new WorkflowPinner(resolver).Pin("wf.yml", yaml);

        Assert.Equal(
            $"jobs:\n  a:\n    steps:\n      - uses: actions/checkout@{Scan.Sha} # v4\n        with:\n          fetch-depth: 0\n      - uses: actions/setup-dotnet@{Scan.Sha2} # v4\n      - run: echo ok\n",
            result.Text);
        Assert.Equal([4, 8], result.Changes.Select(c => c.Line));
    }
}

public class LockFileResolverTests
{
    [Fact]
    public void Load_ValidFile_ResolvesCaseInsensitiveRepository()
    {
        using var dir = new TempDir();
        var path = dir.Write("lock.json", $"{{ \"actions/checkout@v4\": \"{Scan.Sha.ToUpperInvariant()}\" }}");

        var resolver = LockFileResolver.Load(path);

        Assert.Equal(Scan.Sha, resolver.Resolve("Actions/Checkout", "v4"));
        Assert.Null(resolver.Resolve("actions/checkout", "V4"));
    }

    [Fact]
    public void Constructor_InvalidSha_Throws()
    {
        Assert.Throws<FormatException>(() => new LockFileResolver(new Dictionary<string, string> { ["a/b@v1"] = "abc" }));
    }

    [Fact]
    public void Constructor_KeyWithoutRef_Throws()
    {
        Assert.Throws<FormatException>(() => new LockFileResolver(new Dictionary<string, string> { ["a/b"] = Scan.Sha }));
    }

    [Fact]
    public void Load_MalformedJson_ThrowsFormatException()
    {
        using var dir = new TempDir();
        Assert.Throws<FormatException>(() => LockFileResolver.Load(dir.Write("lock.json", "[1,2]")));
    }

    [Fact]
    public void Load_MissingFile_Throws()
    {
        Assert.Throws<FileNotFoundException>(() => LockFileResolver.Load("/nonexistent/lock.json"));
    }
}

public class PinFileEncodingTests
{
    private const string Body = "jobs:\r\n  a:\r\n    steps:\r\n      - uses: actions/checkout@v4\r\n";

    private static string Expected(string sha) =>
        $"jobs:\r\n  a:\r\n    steps:\r\n      - uses: actions/checkout@{sha} # v4\r\n";

    [Fact]
    public void Pin_Command_KeepsUtf8BomAndCrlf()
    {
        using var dir = new TempDir();
        var workflow = System.IO.Path.Combine(dir.Path, ".github", "workflows", "ci.yml");
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(workflow)!);
        File.WriteAllBytes(workflow, [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(Body)]);
        var lockPath = dir.Write("lock.json", $"{{ \"actions/checkout@v4\": \"{Scan.Sha}\" }}");

        var code = CliApp.Run(["pin", dir.Path, "--lockfile", lockPath], new StringWriter(), new StringWriter());

        Assert.Equal(0, code);
        Assert.Equal([.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(Expected(Scan.Sha))], File.ReadAllBytes(workflow));
    }

    [Fact]
    public void Pin_Command_KeepsUtf16LeBom()
    {
        using var dir = new TempDir();
        var workflow = System.IO.Path.Combine(dir.Path, ".github", "workflows", "ci.yml");
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(workflow)!);
        File.WriteAllBytes(workflow, [.. Encoding.Unicode.GetPreamble(), .. Encoding.Unicode.GetBytes(Body)]);
        var lockPath = dir.Write("lock.json", $"{{ \"actions/checkout@v4\": \"{Scan.Sha}\" }}");

        var code = CliApp.Run(["pin", dir.Path, "--lockfile", lockPath], new StringWriter(), new StringWriter());

        Assert.Equal(0, code);
        Assert.Equal([.. Encoding.Unicode.GetPreamble(), .. Encoding.Unicode.GetBytes(Expected(Scan.Sha))], File.ReadAllBytes(workflow));
    }
}
