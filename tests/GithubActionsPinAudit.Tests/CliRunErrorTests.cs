using GithubActionsPinAudit.Cli;
using GithubActionsPinAudit.Pinning;

namespace GithubActionsPinAudit.Tests;

public class CliRunErrorTests
{
    private static (int Code, string Out, string Err) Run(IReadOnlyList<string> args, IShaResolver? resolver = null)
    {
        var stdout = new StringWriter();
        var stderr = new StringWriter();
        var code = CliApp.Run(args, stdout, stderr, resolver);
        return (code, stdout.ToString(), stderr.ToString());
    }

    [Fact]
    public void Help_AfterCommand_ExitsZero()
    {
        var scanHelp = Run(["scan", "--help"]);
        var pinHelp = Run(["pin", "x", "-h"]);

        Assert.Equal(0, scanHelp.Code);
        Assert.Contains("Usage:", scanHelp.Out, StringComparison.Ordinal);
        Assert.Empty(scanHelp.Err);

        Assert.Equal(0, pinHelp.Code);
        Assert.Contains("Usage:", pinHelp.Out, StringComparison.Ordinal);
        Assert.Empty(pinHelp.Err);
    }

    [Fact]
    public void Help_AfterDoubleDash_IsNotHelp()
    {
        var (code, _, _) = Run(["scan", "--", "--help"]);

        Assert.NotEqual(0, code);
    }

    [Fact]
    public void Output_PathWithNul_ExitsTwo()
    {
        using var dir = new TempDir();

        var (code, _, err) = Run(["scan", dir.Path, "--output", "a\0b"]);

        Assert.Equal(2, code);
        Assert.StartsWith("error:", err, StringComparison.Ordinal);
    }

    [Fact]
    public void Pin_ResolverThrows_ExitsThreeWithoutStackTrace()
    {
        using var dir = TempDir.CopyOf("insecure");

        var (code, _, err) = Run(["pin", dir.Path], new ThrowingResolver());

        Assert.Equal(3, code);
        Assert.Contains("internal error: InvalidOperationException: boom", err, StringComparison.Ordinal);
        Assert.DoesNotContain("   at ", err, StringComparison.Ordinal);
    }

    private sealed class ThrowingResolver : IShaResolver
    {
        public string? Resolve(string repository, string gitRef) => throw new InvalidOperationException("boom");
    }
}
