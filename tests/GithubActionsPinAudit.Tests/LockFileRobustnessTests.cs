using GithubActionsPinAudit.Cli;
using GithubActionsPinAudit.Pinning;

namespace GithubActionsPinAudit.Tests;

public class LockFileRobustnessTests
{
    [Fact]
    public void Load_NullSha_ThrowsFormatException()
    {
        using var dir = new TempDir();
        var path = dir.Write("lock.json", "{ \"a/b@v1\": null }");

        var ex = Assert.Throws<FormatException>(() => LockFileResolver.Load(path));

        Assert.Contains("a/b@v1", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Constructor_SubPathKey_ResolvesByRepository()
    {
        var resolver = new LockFileResolver(new Dictionary<string, string> { ["github/codeql-action/init@v3"] = Scan.Sha });

        Assert.Equal(Scan.Sha, resolver.Resolve("github/codeql-action", "v3"));
        Assert.Equal(1, resolver.Count);
    }

    [Theory]
    [InlineData("checkout@v4")]
    [InlineData("/repo@v1")]
    [InlineData("owner/@v1")]
    public void Constructor_KeyWithoutOwner_Throws(string key)
    {
        Assert.Throws<FormatException>(() => new LockFileResolver(new Dictionary<string, string> { [key] = Scan.Sha }));
    }

    [Fact]
    public void Constructor_ConflictingCaseDuplicates_Throws()
    {
        var entries = new Dictionary<string, string>
        {
            ["Scan/Sha@v1"] = Scan.Sha,
            ["scan/sha@v1"] = Scan.Sha2,
        };

        var ex = Assert.Throws<FormatException>(() => new LockFileResolver(entries));

        Assert.Contains(Scan.Sha, ex.Message, StringComparison.Ordinal);
        Assert.Contains(Scan.Sha2, ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Constructor_IdenticalDuplicates_Allowed()
    {
        var entries = new Dictionary<string, string>
        {
            ["Actions/Checkout@v4"] = Scan.Sha,
            ["actions/checkout@v4"] = Scan.Sha.ToUpperInvariant(),
        };

        var resolver = new LockFileResolver(entries);

        Assert.Equal(Scan.Sha, resolver.Resolve("actions/checkout", "v4"));
        Assert.Equal(1, resolver.Count);
    }

    [Fact]
    public void Load_CommentsAndTrailingComma_Accepted()
    {
        using var dir = new TempDir();
        var path = dir.Write("lock.json", $"{{\n  // reviewed\n  \"a/b@v1\": \"{Scan.Sha}\",\n}}");

        var resolver = LockFileResolver.Load(path);

        Assert.Equal(Scan.Sha, resolver.Resolve("a/b", "v1"));
    }

    [Fact]
    public void Cli_PinWithNullShaLockFile_ExitsTwo()
    {
        using var dir = TempDir.CopyOf("insecure");
        dir.Write(".github/actions-lock.json", "{ \"actions/checkout@v4\": null }");
        var stdout = new StringWriter();
        var stderr = new StringWriter();

        var code = CliApp.Run(["pin", dir.Path], stdout, stderr);

        Assert.Equal(2, code);
        Assert.StartsWith("error:", stderr.ToString(), StringComparison.Ordinal);
    }
}
