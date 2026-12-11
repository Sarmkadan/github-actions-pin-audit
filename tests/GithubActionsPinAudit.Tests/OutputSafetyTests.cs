using GithubActionsPinAudit.Cli;

namespace GithubActionsPinAudit.Tests;

public class OutputSafetyTests
{
    private static (int Code, string Out, string Err) Run(IReadOnlyList<string> args, CancellationToken token = default)
    {
        var stdout = new StringWriter();
        var stderr = new StringWriter();
        var code = CliApp.Run(args, stdout, stderr, cancellationToken: token);
        return (code, stdout.ToString(), stderr.ToString());
    }

    [Fact]
    public void Output_ParentDirectoryCreated()
    {
        using var dir = new TempDir();
        var output = Path.Combine(dir.Path, "reports", "nested", "out.sarif");

        var (code, _, err) = Run(["scan", Scan.Fixture("insecure"), "--format", "sarif", "--output", output]);

        Assert.Equal(0, code);
        Assert.Empty(err);
        Assert.True(File.Exists(output));
        Assert.Contains("\"version\"", File.ReadAllText(output), StringComparison.Ordinal);
    }

    [Fact]
    public void Output_ExistingFileKept_WhenScanFails()
    {
        using var dir = new TempDir();
        var output = Path.Combine(dir.Path, "gha-audit.sarif");
        File.WriteAllText(output, "previous good report");

        var ex = Assert.Throws<InvalidOperationException>(() =>
            AtomicFileWriter.Write(output, writer =>
            {
                writer.Write("{\"runs\":[{\"partial");
                throw new InvalidOperationException("boom");
            }));

        Assert.Equal("boom", ex.Message);
        Assert.Equal("previous good report", File.ReadAllText(output));
        Assert.Empty(Directory.EnumerateFiles(dir.Path, "*.tmp-*"));
    }

    [Fact]
    public void Output_IsDirectory_ExitsTwo()
    {
        using var dir = new TempDir();
        var target = Path.Combine(dir.Path, "as-dir");
        Directory.CreateDirectory(target);

        var (code, _, err) = Run(["scan", Scan.Fixture("insecure"), "--output", target]);

        Assert.Equal(2, code);
        Assert.StartsWith("error: Output path is a directory:", err, StringComparison.Ordinal);
        Assert.True(Directory.Exists(target));
    }

    [Fact]
    public void Run_PreCancelledToken_Returns130AndWritesNothing()
    {
        using var dir = new TempDir();
        var output = Path.Combine(dir.Path, "out.json");
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var (code, stdout, err) = Run(["scan", Scan.Fixture("insecure"), "--format", "json", "--output", output], cts.Token);

        Assert.Equal(130, code);
        Assert.Equal("error: cancelled", err.Trim());
        Assert.Empty(stdout);
        Assert.False(File.Exists(output));
        Assert.Empty(Directory.EnumerateFiles(dir.Path));
    }

    [Fact]
    public void Output_NoLeftoverTempFile_OnSuccess()
    {
        using var dir = new TempDir();
        var output = Path.Combine(dir.Path, "out.json");

        var (code, _, _) = Run(["scan", Scan.Fixture("insecure"), "--format", "json", "--output", output]);

        Assert.Equal(0, code);
        Assert.Equal([output], Directory.EnumerateFiles(dir.Path).ToArray());
    }
}
