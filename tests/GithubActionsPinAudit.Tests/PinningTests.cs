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
