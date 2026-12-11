using GithubActionsPinAudit.Rules;

namespace GithubActionsPinAudit.Tests;

public class ActionRefTests
{
    private const string Alphanumeric = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789";
    private const string NameChars = Alphanumeric + "-_.";
    private const string HexChars = "0123456789abcdef";

    [Theory]
    [InlineData("actions/checkout@v4", "actions", "checkout", "", "v4")]
    [InlineData("  actions/checkout@v4  ", "actions", "checkout", "", "v4")]
    [InlineData("github/codeql-action/init@v3", "github", "codeql-action", "init", "v3")]
    [InlineData("org/repo/.github/workflows/build.yml@main", "org", "repo", ".github/workflows/build.yml", "main")]
    [InlineData("actions/checkout", "actions", "checkout", "", "")]
    [InlineData("actions/checkout@", "actions", "checkout", "", "")]
    [InlineData("actions/checkout@refs/heads/main", "actions", "checkout", "", "refs/heads/main")]
    [InlineData("owner/repo/dir@with@v1", "owner", "repo", "dir@with", "v1")]
    [InlineData("owner/repo/@v1", "owner", "repo", "", "v1")]
    public void TryParse_Valid_SplitsParts(string input, string owner, string repo, string path, string gitRef)
    {
        Assert.True(ActionRef.TryParse(input, out var r));

        Assert.NotNull(r);
        Assert.Equal(owner, r.Owner);
        Assert.Equal(repo, r.Repo);
        Assert.Equal(path, r.Path);
        Assert.Equal(gitRef, r.Ref);
    }

    [Theory]
    [InlineData("./local")]
    [InlineData("./.github/actions/setup")]
    [InlineData("docker://alpine:3.19")]
    [InlineData("checkout@v4")]
    [InlineData("/repo@v1")]
    [InlineData("owner//path@v1")]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("@v1")]
    public void TryParse_Rejected_ReturnsFalseAndNull(string input)
    {
        Assert.False(ActionRef.TryParse(input, out var r));
        Assert.Null(r);
    }

    [Theory]
    [InlineData("actions/checkout@v4", "actions/checkout", "actions/checkout")]
    [InlineData("github/codeql-action/init@v3", "github/codeql-action", "github/codeql-action/init")]
    public void Repository_And_Target(string input, string repository, string target)
    {
        Assert.True(ActionRef.TryParse(input, out var r));

        Assert.NotNull(r);
        Assert.Equal(repository, r.Repository);
        Assert.Equal(target, r.Target);
    }

    [Theory]
    [InlineData("0123456789abcdef0123456789abcdef01234567", true)]
    [InlineData("0123456789ABCDEF0123456789ABCDEF01234567", true)]
    [InlineData("v4", false)]
    [InlineData("11bd719", false)]
    [InlineData("main", false)]
    [InlineData("", false)]
    public void IsPinned(string gitRef, bool expected)
    {
        var r = new ActionRef("owner", "repo", string.Empty, gitRef);

        Assert.Equal(expected, r.IsPinned);
    }

    [Fact]
    public void TryParse_RoundTrips_TargetAtRef()
    {
        var random = new Random(12345);

        for (var i = 0; i < 500; i++)
        {
            var owner = RandomName(random);
            var repo = RandomName(random);
            var segments = random.Next(0, 4);
            var path = string.Join('/', Enumerable.Range(0, segments).Select(_ => RandomName(random)));
            var gitRef = RandomRef(random);
            var text = segments == 0
                ? $"{owner}/{repo}@{gitRef}"
                : $"{owner}/{repo}/{path}@{gitRef}";

            Assert.True(ActionRef.TryParse(text, out var r), $"TryParse failed for '{text}'");
            Assert.NotNull(r);
            Assert.Equal($"{r.Target}@{r.Ref}", text);
            Assert.Equal($"{owner}/{repo}", r.Repository);
        }
    }

    [Fact]
    public void TryParse_NeverThrows()
    {
        var random = new Random(12345);
        const string alphabet = "a/@.:- \t#${}";

        for (var i = 0; i < 1000; i++)
        {
            var length = random.Next(0, 41);
            var chars = new char[length];
            for (var j = 0; j < length; j++)
            {
                chars[j] = alphabet[random.Next(alphabet.Length)];
            }

            var input = new string(chars);
            var ex = Record.Exception(() => ActionRef.TryParse(input, out _));

            Assert.Null(ex);
        }
    }

    private static string RandomName(Random random)
    {
        var length = random.Next(1, 13);
        return new string(Enumerable.Range(0, length).Select(_ => NameChars[random.Next(NameChars.Length)]).ToArray());
    }

    private static string RandomRef(Random random)
    {
        switch (random.Next(3))
        {
            case 0:
                return $"v{random.Next(0, 10)}.{random.Next(0, 10)}.{random.Next(0, 10)}";
            case 1:
                return $"{RandomName(random)}/{RandomName(random)}";
            default:
                return new string(Enumerable.Range(0, 40).Select(_ => HexChars[random.Next(HexChars.Length)]).ToArray());
        }
    }
}
