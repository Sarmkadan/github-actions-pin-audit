using GithubActionsPinAudit.Pinning;

namespace GithubActionsPinAudit.Tests;

public class LockFileResolverBehaviourTests
{
    [Fact]
    public void Resolve_RepositoryCaseInsensitive_RefCaseSensitive()
    {
        var resolver = new LockFileResolver(new Dictionary<string, string> { ["actions/checkout@v4"] = Scan.Sha });

        Assert.Equal(Scan.Sha, resolver.Resolve("Actions/Checkout", "v4"));
        Assert.Null(resolver.Resolve("actions/checkout", "V4"));
    }

    [Fact]
    public void Resolve_UppercaseShaIsLowercased()
    {
        var resolver = new LockFileResolver(new Dictionary<string, string> { ["actions/checkout@v4"] = Scan.Sha.ToUpperInvariant() });

        Assert.Equal(Scan.Sha, resolver.Resolve("actions/checkout", "v4"));
    }

    [Fact]
    public void Resolve_WhitespaceAroundArgumentsTrimmed()
    {
        var resolver = new LockFileResolver(new Dictionary<string, string> { ["actions/checkout@v4"] = Scan.Sha });

        Assert.Equal(Scan.Sha, resolver.Resolve("  Actions/Checkout \t", "  v4\n"));
    }

    [Fact]
    public void Resolve_UnknownReturnsNull()
    {
        var resolver = new LockFileResolver(new Dictionary<string, string> { ["actions/checkout@v4"] = Scan.Sha });

        Assert.Null(resolver.Resolve("actions/setup-dotnet", "v4"));
        Assert.Null(resolver.Resolve("actions/checkout", "v5"));
        Assert.Null(resolver.Resolve("actions/checkout", ""));
    }

    [Fact]
    public void Constructor_DuplicateKeysDifferingOnlyByRepositoryCaseWithSameSha_CollapseToOne()
    {
        var entries = new Dictionary<string, string>
        {
            ["actions/checkout@v4"] = Scan.Sha,
            ["Actions/Checkout@v4"] = Scan.Sha.ToUpperInvariant(),
        };

        var resolver = new LockFileResolver(entries);

        Assert.Equal(1, resolver.Count);
        Assert.Equal(Scan.Sha, resolver.Resolve("actions/checkout", "v4"));
    }

    [Fact]
    public void Constructor_DuplicateKeysDifferingOnlyByRepositoryCaseWithDifferentSha_Throws()
    {
        // Deliberate: two different SHAs for the same action are rejected rather than last-wins.
        var entries = new Dictionary<string, string>
        {
            ["actions/checkout@v4"] = Scan.Sha,
            ["Actions/Checkout@v4"] = Scan.Sha2,
        };

        var ex = Assert.Throws<FormatException>(() => new LockFileResolver(entries));

        Assert.Contains("conflicts", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Constructor_KeyWithMultipleAtSigns_SplitsAtLast()
    {
        var resolver = new LockFileResolver(new Dictionary<string, string> { ["org/repo@feature@v1"] = Scan.Sha });

        Assert.Equal(1, resolver.Count);
        Assert.Equal(Scan.Sha, resolver.Resolve("org/repo@feature", "v1"));
        Assert.Null(resolver.Resolve("org/repo", "feature"));
    }

    [Fact]
    public void Constructor_ShaWithNonHex_Throws()
    {
        var sha = "g" + Scan.Sha[1..];
        Assert.Equal(40, sha.Length);

        Assert.Throws<FormatException>(() => new LockFileResolver(new Dictionary<string, string> { ["actions/checkout@v4"] = sha }));
    }

    [Theory]
    [InlineData(39)]
    [InlineData(41)]
    public void Constructor_ShaWrongLength_Throws(int length)
    {
        var sha = length < 40 ? Scan.Sha[..length] : Scan.Sha + "a";
        Assert.Equal(length, sha.Length);

        Assert.Throws<FormatException>(() => new LockFileResolver(new Dictionary<string, string> { ["actions/checkout@v4"] = sha }));
    }

    [Fact]
    public void Constructor_EmptyEntries_CountZero()
    {
        var resolver = new LockFileResolver(new Dictionary<string, string>());

        Assert.Equal(0, resolver.Count);
        Assert.Null(resolver.Resolve("actions/checkout", "v4"));
    }

    [Fact]
    public void Constructor_Null_ThrowsArgumentNull()
    {
        Assert.Throws<ArgumentNullException>(() => new LockFileResolver(null!));
    }

    [Fact]
    public void Resolve_SubPathKeyResolvesByRepository()
    {
        // The constructor maps owner/repo/path@ref keys to owner/repo@ref, as its inline comment states.
        var resolver = new LockFileResolver(new Dictionary<string, string> { ["github/codeql-action/init@v3"] = Scan.Sha });

        Assert.Equal(Scan.Sha, resolver.Resolve("github/codeql-action", "v3"));
        Assert.Null(resolver.Resolve("github/codeql-action/init", "v3"));
    }
}
