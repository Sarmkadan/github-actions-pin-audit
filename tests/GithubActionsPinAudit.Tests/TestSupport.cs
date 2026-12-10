using GithubActionsPinAudit.Model;
using GithubActionsPinAudit.Pinning;
using GithubActionsPinAudit.Rules;

namespace GithubActionsPinAudit.Tests;

internal sealed class FakeShaResolver : IShaResolver
{
    private readonly Dictionary<string, string> _map = new(StringComparer.Ordinal);

    public List<string> Calls { get; } = [];

    public FakeShaResolver Add(string repository, string gitRef, string sha)
    {
        _map[$"{repository}@{gitRef}"] = sha;
        return this;
    }

    public string? Resolve(string repository, string gitRef)
    {
        Calls.Add($"{repository}@{gitRef}");
        return _map.GetValueOrDefault($"{repository}@{gitRef}");
    }
}

internal sealed class TempDir : IDisposable
{
    public TempDir()
    {
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "gha-audit-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path);
    }

    public string Path { get; }

    public string Write(string relative, string content)
    {
        var full = System.IO.Path.Combine(Path, relative);
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(full)!);
        File.WriteAllText(full, content);
        return full;
    }

    public static TempDir CopyOf(string fixture)
    {
        var dir = new TempDir();
        var source = System.IO.Path.Combine(AppContext.BaseDirectory, "Fixtures", fixture);
        foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            dir.Write(System.IO.Path.GetRelativePath(source, file), File.ReadAllText(file));
        }

        return dir;
    }

    public void Dispose()
    {
        if (Directory.Exists(Path))
        {
            Directory.Delete(Path, recursive: true);
        }
    }
}

internal static class Scan
{
    public static IReadOnlyList<Finding> Text(string yaml, IRule rule) =>
        new RuleRunner([rule]).ScanText("wf.yml", yaml);

    public static string Fixture(string name) => Path.Combine(AppContext.BaseDirectory, "Fixtures", name);

    public const string Sha = "11bd71901bbe5b1630ceea73d27597364c9af683";
    public const string Sha2 = "3e891b0cb619bf60e2c25674b222b8940e2c1c25";
}
