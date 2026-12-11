using GithubActionsPinAudit.Rules;

namespace GithubActionsPinAudit.Tests;

public class DiscoveryHardeningTests
{
    [Fact]
    public void Discover_Fallback_SkipsNodeModulesAndGit()
    {
        using var dir = new TempDir();
        dir.Write("node_modules/x/ci.yml", "jobs: {}\n");
        dir.Write(".git/y.yml", "jobs: {}\n");
        dir.Write("bin/z.yml", "jobs: {}\n");
        dir.Write("obj/z.yml", "jobs: {}\n");
        dir.Write("vendor/z.yml", "jobs: {}\n");
        var expected = dir.Write("ci/build.yml", "jobs: {}\n");

        var found = RuleRunner.DiscoverWorkflows(dir.Path);

        Assert.Equal([expected], found);
    }

    [Fact]
    public void Discover_Fallback_SkipsYamlWithoutJobsKey()
    {
        using var dir = new TempDir();
        dir.Write("docker-compose.yml", "services:\n  web:\n    image: nginx\n");
        var expected = dir.Write("ci/build.yml", "on: push\njobs:\n  build: {}\n");

        var found = RuleRunner.DiscoverWorkflows(dir.Path);

        Assert.Equal([expected], found);
    }

    [Fact]
    public void Discover_Symlink_NotFollowed()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        using var outside = new TempDir();
        var outsideFile = outside.Write("secret.yml", "jobs: {}\n");
        var outsideDir = Path.Combine(outside.Path, "linked-dir");
        outside.Write("linked-dir/ci.yml", "jobs: {}\n");

        using var dir = new TempDir();
        var expected = dir.Write("ci/build.yml", "jobs: {}\n");
        File.CreateSymbolicLink(Path.Combine(dir.Path, "link.yml"), outsideFile);
        Directory.CreateSymbolicLink(Path.Combine(dir.Path, "linked"), outsideDir);

        Assert.Equal([expected], RuleRunner.DiscoverWorkflows(dir.Path));

        Directory.CreateDirectory(Path.Combine(dir.Path, ".github", "workflows"));
        File.CreateSymbolicLink(Path.Combine(dir.Path, ".github", "workflows", "link.yml"), outsideFile);
        var workflow = dir.Write(".github/workflows/ci.yml", "jobs: {}\n");

        Assert.Equal([workflow], RuleRunner.DiscoverWorkflows(dir.Path));
    }

    [Fact]
    public void Discover_WorkflowsDir_KeepsAllYamlFiles()
    {
        using var dir = new TempDir();
        var reusable = dir.Write(".github/workflows/reusable.yml", "on: workflow_call\n");

        Assert.Equal([reusable], RuleRunner.DiscoverWorkflows(dir.Path));
    }
}
