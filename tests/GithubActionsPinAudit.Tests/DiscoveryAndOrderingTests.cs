using GithubActionsPinAudit.Model;
using GithubActionsPinAudit.Rules;

namespace GithubActionsPinAudit.Tests;

public class DiscoveryAndOrderingTests
{
    [Fact]
    public void Discover_WorkflowsFolderPresent_IgnoresOtherYaml()
    {
        using var dir = new TempDir();
        dir.Write(".github/workflows/ci.yml", "on: push\njobs: {}\n");
        dir.Write("docker-compose.yml", "services: {}\n");
        dir.Write("charts/values.yaml", "replicas: 1\n");

        var found = RuleRunner.DiscoverWorkflows(dir.Path);

        Assert.Equal(["ci.yml"], FileNames(found));
    }

    [Fact]
    public void Discover_WorkflowsFolder_IsNotRecursive()
    {
        using var dir = new TempDir();
        dir.Write(".github/workflows/sub/nested.yml", "on: push\njobs: {}\n");
        dir.Write(".github/workflows/top.yaml", "on: push\njobs: {}\n");

        var found = RuleRunner.DiscoverWorkflows(dir.Path);

        Assert.Equal(["top.yaml"], FileNames(found));
    }

    [Fact]
    public void Discover_ExtensionIsCaseInsensitive()
    {
        using var dir = new TempDir();
        dir.Write(".github/workflows/A.YML", "on: push\njobs: {}\n");
        dir.Write(".github/workflows/b.Yaml", "on: push\njobs: {}\n");

        var found = RuleRunner.DiscoverWorkflows(dir.Path);

        Assert.Equal(["A.YML", "b.Yaml"], FileNames(found));
    }

    [Fact]
    public void Discover_LookAlikeExtensionsIgnored()
    {
        using var dir = new TempDir();
        dir.Write(".github/workflows/ci.yml.bak", "on: push\njobs: {}\n");
        dir.Write(".github/workflows/ci.yml~", "on: push\njobs: {}\n");
        dir.Write(".github/workflows/notes.yamlx", "on: push\njobs: {}\n");
        dir.Write(".github/workflows/yml", "on: push\njobs: {}\n");

        var found = RuleRunner.DiscoverWorkflows(dir.Path);

        Assert.Empty(found);
    }

    [Fact]
    public void Discover_OrderIsOrdinal()
    {
        using var dir = new TempDir();
        foreach (var name in new[] { "b.yml", "B.yml", "a.yml", "10.yml", "2.yml" })
        {
            dir.Write(".github/workflows/" + name, "on: push\njobs: {}\n");
        }

        var found = RuleRunner.DiscoverWorkflows(dir.Path);

        Assert.Equal(["10.yml", "2.yml", "B.yml", "a.yml", "b.yml"], FileNames(found));
    }

    [Fact]
    public void Discover_EmptyDirectory_ReturnsEmpty()
    {
        using var dir = new TempDir();

        Assert.Empty(RuleRunner.DiscoverWorkflows(dir.Path));
    }

    [Fact]
    public void Discover_EmptyWorkflowsFolder_DoesNotFallBackToRecursive()
    {
        using var dir = new TempDir();
        Directory.CreateDirectory(Path.Combine(dir.Path, ".github", "workflows"));
        dir.Write("x.yml", "on: push\njobs: {}\n");

        Assert.Empty(RuleRunner.DiscoverWorkflows(dir.Path));
    }

    [Fact]
    public void ScanText_SameLine_OrderedByRuleId()
    {
        var runner = new RuleRunner([new FakeRule("ZZZ", 3), new FakeRule("AAA", 3)]);

        var findings = runner.ScanText("wf.yml", SimpleWorkflow);

        Assert.Equal(["AAA", "ZZZ"], findings.Select(f => f.RuleId));
    }

    [Fact]
    public void ScanText_OrdersByLineBeforeRuleId()
    {
        var runner = new RuleRunner([new FakeRule("AAA", 9), new FakeRule("ZZZ", 2)]);

        var findings = runner.ScanText("wf.yml", SimpleWorkflow);

        Assert.Equal([2, 9], findings.Select(f => f.Line));
        Assert.Equal(["ZZZ", "AAA"], findings.Select(f => f.RuleId));
    }

    [Fact]
    public void ScanText_NoRules_ReturnsEmpty()
    {
        var runner = new RuleRunner([]);

        Assert.Empty(runner.ScanText("wf.yml", SimpleWorkflow));
    }

    [Fact]
    public void ScanText_InvalidYaml_FindingShape()
    {
        var runner = new RuleRunner([]);

        var f = Assert.Single(runner.ScanText("broken.yml", "jobs: [\n"));

        Assert.Equal("GHA000", f.RuleId);
        Assert.Equal(Severity.High, f.Severity);
        Assert.Equal("broken.yml", f.File);
        Assert.True(f.Line >= 1);
        Assert.Equal("Fix the YAML syntax so the workflow can be audited.", f.Fix);
    }

    [Fact]
    public void ScanText_CustomRule_ReceivesParsedDocument()
    {
        var rule = new FakeRule("ZZZ");
        var runner = new RuleRunner([rule]);

        runner.ScanText("wf.yml", "on: push\njobs:\n  build:\n    steps: []\n  test:\n    steps: []\n");

        var document = Assert.Single(rule.Documents);
        Assert.Equal("wf.yml", document.File);
        Assert.Equal(["build", "test"], document.Jobs.Select(j => j.Id));
    }

    [Fact]
    public void Constructor_NullRules_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => new RuleRunner(null!));
    }

    private const string SimpleWorkflow = "on: push\njobs:\n  build:\n    steps: []\n";

    private static List<string> FileNames(IEnumerable<string> paths) =>
        paths.Select(p => Path.GetFileName(p)!).ToList();

    private sealed class FakeRule(string id, params int[] lines) : IRule
    {
        public List<WorkflowDocument> Documents { get; } = [];

        public string Id { get; } = id;

        public string Name => "fake-rule";

        public string Description => "Test double that reports one finding per configured line.";

        public Severity DefaultSeverity => Severity.Low;

        public IEnumerable<Finding> Evaluate(WorkflowDocument document)
        {
            Documents.Add(document);
            return lines.Select(line => new Finding(Id, Severity.Low, document.File, line, "fake", "none")).ToList();
        }
    }
}
