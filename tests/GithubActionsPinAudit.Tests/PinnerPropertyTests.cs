using GithubActionsPinAudit.Model;
using GithubActionsPinAudit.Pinning;
using GithubActionsPinAudit.Rules;

namespace GithubActionsPinAudit.Tests;

/// <summary>
/// Seeded property tests for the README promise that only the <c>uses:</c> scalar (and a trailing comment on
/// that line) changes, and that pinning is idempotent. Generated workflows use LF line endings and ASCII only.
/// </summary>
public class PinnerPropertyTests
{
    private const int WorkflowsPerSeed = 100;
    private const string SharedWorkflow = "org/shared/.github/workflows/ci.yml@main";

    // Refs the resolver knows; each one is rewritten to a SHA when it appears as a step or reusable call.
    private static readonly string[] UnpinnedRefs =
    [
        "actions/checkout@v4",
        "actions/setup-dotnet@v4",
        "github/codeql-action/init@v3",
        "actions/cache@main",
    ];

    // Refs that must never be counted as unpinned remote references.
    private static readonly string[] OtherRefs =
    [
        $"actions/checkout@{Scan.Sha}",
        "./local-action",
        "docker://alpine:3.19",
    ];

    private sealed record GeneratedWorkflow(string Text, int Unpinned, int Docker, IReadOnlySet<int> UsesLines);

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(99)]
    [InlineData(2026)]
    [InlineData(100)]
    public void Pin_Generated_Properties(int seed)
    {
        var rng = new Random(seed);
        var pinner = new WorkflowPinner(KnownResolver());

        for (var i = 0; i < WorkflowsPerSeed; i++)
        {
            var wf = Generate(rng);
            var context = $"seed {seed}, workflow {i}\n--- input ---\n{wf.Text}";

            var r1 = pinner.Pin("wf.yml", wf.Text);
            var r2 = pinner.Pin("wf.yml", r1.Text);

            // (a) every unpinned remote reference is reported and resolved.
            Assert.True(r1.Changes.Count == wf.Unpinned, $"{context}\nexpected {wf.Unpinned} changes, got {r1.Changes.Count}");
            Assert.True(r1.Changes.All(c => c.Resolved), $"{context}\nunresolved change reported");

            // (b) pinning is idempotent.
            Assert.True(r2.Text == r1.Text, $"{context}\nsecond pass changed text:\n{r2.Text}");
            Assert.True(r2.Changes.Count == 0, $"{context}\nsecond pass reported {r2.Changes.Count} changes");

            // (c) line count is preserved.
            var before = wf.Text.Split('\n');
            var after = r1.Text.Split('\n');
            Assert.True(after.Length == before.Length, $"{context}\nline count {before.Length} became {after.Length}");

            // (d) lines without a uses: scalar outside a run block are byte-identical.
            // (e) lines holding a uses: scalar keep their leading whitespace and text up to "uses:".
            for (var line = 0; line < before.Length; line++)
            {
                if (!wf.UsesLines.Contains(line))
                {
                    Assert.True(after[line] == before[line], $"{context}\nline {line + 1} changed:\n{after[line]}");
                    continue;
                }

                var prefix = before[line][..before[line].IndexOf("uses:", StringComparison.Ordinal)];
                Assert.True(after[line].StartsWith(prefix + "uses:", StringComparison.Ordinal),
                    $"{context}\nline {line + 1} lost its prefix:\n{after[line]}");
            }

            // (f) the rewritten text still parses, with the same jobs and step counts.
            var parsedIn = WorkflowParser.Parse("wf.yml", wf.Text);
            var parsedOut = WorkflowParser.Parse("wf.yml", r1.Text);
            Assert.Equal(parsedIn.Jobs.Select(j => j.Id), parsedOut.Jobs.Select(j => j.Id));
            Assert.Equal(parsedIn.Jobs.Select(j => j.Steps.Count), parsedOut.Jobs.Select(j => j.Steps.Count));

            // (g) the only remaining unpinned finding is the docker:// image references.
            var findings = new RuleRunner([new UnpinnedActionRule()]).ScanText("wf.yml", r1.Text);
            Assert.True(findings.Count == wf.Docker, $"{context}\nexpected {wf.Docker} docker findings, got {findings.Count}");
            Assert.True(findings.All(f => f.Message.Contains("docker://", StringComparison.Ordinal)),
                $"{context}\nnon-docker finding remains");

            // (h) changes are ordered by ascending line, and each one points at a uses: line.
            var lines = r1.Changes.Select(c => c.Line).ToList();
            Assert.True(lines.SequenceEqual(lines.OrderBy(l => l)), $"{context}\nchanges not ordered by line");
            Assert.True(r1.Changes.All(c => wf.UsesLines.Contains(c.Line - 1)), $"{context}\nchange on a non-uses line");
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(99)]
    [InlineData(2026)]
    [InlineData(100)]
    public void Pin_EmptyResolver_LeavesTextUntouched(int seed)
    {
        var rng = new Random(seed);
        var pinner = new WorkflowPinner(new FakeShaResolver());

        for (var i = 0; i < WorkflowsPerSeed; i++)
        {
            var wf = Generate(rng);
            var context = $"seed {seed}, workflow {i}\n--- input ---\n{wf.Text}";

            var result = pinner.Pin("wf.yml", wf.Text);

            Assert.True(result.Text == wf.Text, $"{context}\ntext changed without a resolver hit");
            Assert.True(result.Changes.All(c => !c.Resolved), $"{context}\na change was marked resolved");
        }
    }

    [Fact]
    public void Pin_RunBlockMentioningUses_NotRewritten()
    {
        var pinner = new WorkflowPinner(new FakeShaResolver().Add("actions/checkout", "v4", Scan.Sha));
        const string yaml = "jobs:\n  a:\n    steps:\n      - run: |\n          uses: actions/checkout@v4\n      - uses: actions/checkout@v4\n";

        var result = pinner.Pin("wf.yml", yaml);

        Assert.Equal(
            $"jobs:\n  a:\n    steps:\n      - run: |\n          uses: actions/checkout@v4\n      - uses: actions/checkout@{Scan.Sha} # v4\n",
            result.Text);
        Assert.Equal(6, Assert.Single(result.Changes).Line);
    }

    private static FakeShaResolver KnownResolver() => new FakeShaResolver()
        .Add("actions/checkout", "v4", Scan.Sha)
        .Add("actions/setup-dotnet", "v4", Scan.Sha2)
        .Add("github/codeql-action", "v3", Scan.Sha2)
        .Add("actions/cache", "main", Scan.Sha)
        .Add("org/shared", "main", Scan.Sha2);

    private static GeneratedWorkflow Generate(Random rng)
    {
        var lines = new List<string>
        {
            "name: Generated",
            "on: push",
            "permissions:",
            "  contents: read",
            "jobs:",
        };
        var usesLines = new HashSet<int>();
        var unpinned = 0;
        var docker = 0;
        var pool = UnpinnedRefs.Concat(OtherRefs).ToArray();

        var jobCount = rng.Next(1, 5);
        var addReusable = rng.Next(2) == 0;
        var total = jobCount + (addReusable ? 1 : 0);
        var reusableSlot = addReusable ? rng.Next(total) : -1;

        for (var slot = 0; slot < total; slot++)
        {
            if (slot == reusableSlot)
            {
                lines.Add("  shared:");
                lines.Add($"    uses: {SharedWorkflow}");
                usesLines.Add(lines.Count - 1);
                unpinned++;
                continue;
            }

            lines.Add($"  job{slot}:");
            lines.Add("    runs-on: ubuntu-latest");
            lines.Add("    steps:");

            var steps = rng.Next(1, 9);
            for (var step = 0; step < steps; step++)
            {
                var uses = pool[rng.Next(pool.Length)];
                var hasUses = true;
                switch (rng.Next(8))
                {
                    case 0:
                        lines.Add($"      - uses: {uses}");
                        break;
                    case 1:
                        lines.Add($"      - name: step {step}");
                        lines.Add($"        uses: {uses}");
                        break;
                    case 2:
                        lines.Add($"      - uses: \"{uses}\"");
                        break;
                    case 3:
                        lines.Add($"      - uses: '{uses}'");
                        break;
                    case 4:
                        lines.Add($"      - uses: {uses}   # some note");
                        break;
                    case 5:
                        lines.Add($"      - {{ uses: {uses} }}");
                        break;
                    case 6:
                        lines.Add("      - run: echo hi");
                        hasUses = false;
                        break;
                    default:
                        lines.Add("      - run: |");
                        lines.Add("          echo before");
                        lines.Add("          uses: actions/checkout@v4");
                        hasUses = false;
                        break;
                }

                if (hasUses)
                {
                    // The uses: scalar is always the last line added for this step.
                    usesLines.Add(lines.Count - 1);
                    unpinned += UnpinnedRefs.Contains(uses) ? 1 : 0;
                    docker += uses.StartsWith("docker://", StringComparison.Ordinal) ? 1 : 0;
                }
            }
        }

        return new GeneratedWorkflow(string.Join('\n', lines) + "\n", unpinned, docker, usesLines);
    }
}
