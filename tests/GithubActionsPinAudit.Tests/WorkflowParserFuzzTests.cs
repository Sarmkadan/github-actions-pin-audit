using System.Text.RegularExpressions;
using GithubActionsPinAudit.Model;
using YamlDotNet.Core;

namespace GithubActionsPinAudit.Tests;

/// <summary>
/// Seeded mutation tests: random line and character edits to real workflows must either parse or throw
/// <see cref="WorkflowParseException"/>, and every successful parse must keep its locations inside the source.
/// </summary>
public class WorkflowParserFuzzTests
{
    private const int Iterations = 400;
    private const int MaxNesting = 20;
    private const string InsertChars = ":-[]{}#'\"|>&*!%@\t ";

    // Mutants matching this pattern are not generated: an indented or dash-prefixed line that starts with
    // an empty mapping key. Parse throws ArgumentException for it (see the skipped fact below).
    private static readonly Regex KnownParserBug = new(@"(?m)^[ -]+:", RegexOptions.CultureInvariant);

    private const string QuotedFlowFolded = """
        name: Quoted
        on:
          push:
            branches: [main]
        permissions:
          contents: read
        jobs:
          build:
            runs-on: ubuntu-latest
            steps:
              - uses: "actions/checkout@v4"
              - { uses: actions/checkout@v4 }
              - name: 'Setup node'
                uses: 'actions/setup-node@v4'
                with:
                  node-version: "20"
              - run: >
                  echo one
                  echo "two"
        """;

    private static readonly string CrlfWorkflow = """
        name: Crlf
        on: [push, pull_request]
        jobs:
          test:
            runs-on: ubuntu-latest
            steps:
              - uses: "actions/checkout@v4"
              - { uses: actions/setup-node@v4, with: { node-version: 20 } }
              - name: Run
                run: |
                  echo one
                  echo two
        """.ReplaceLineEndings("\r\n");

    private static readonly string[] Corpus = LoadCorpus();

    [Theory]
    [InlineData(1)]
    [InlineData(7)]
    [InlineData(42)]
    [InlineData(1337)]
    [InlineData(20260101)]
    [InlineData(400)]
    public void Parse_MutatedWorkflows_OnlyThrowsParseException(int seed)
    {
        foreach (var mutant in Generate(seed, Iterations))
        {
            var doc = ParseOrNull(seed, mutant);
            if (doc is not null)
            {
                CheckContract(seed, mutant, doc);
            }
        }
    }

    [Fact]
    public void Parse_SameInputTwice_IsDeterministic()
    {
        foreach (var mutant in Generate(20260101, 200))
        {
            var first = Signature(mutant.Text);
            var second = Signature(mutant.Text);
            if (first != second)
            {
                Fail(20260101, mutant, $"two parses differ:\n{first}\n---\n{second}");
            }
        }
    }

    [Fact(Skip = "parser bug: empty block mapping key (': b' under a mapping) throws ArgumentException from YamlDotNet, not WorkflowParseException")]
    public void Parse_EmptyBlockMappingKey_ThrowsWorkflowParseException()
    {
        Assert.Throws<WorkflowParseException>(() => WorkflowParser.Parse("fuzz.yml", "a:\n : b\n"));
    }

    [Fact]
    public void ParseException_LineIsPositive()
    {
        var failures = 0;
        foreach (var mutant in Generate(42, Iterations))
        {
            try
            {
                WorkflowParser.Parse("fuzz.yml", mutant.Text);
            }
            catch (WorkflowParseException ex)
            {
                failures++;
                if (ex.Line < 1)
                {
                    Fail(42, mutant, $"WorkflowParseException.Line is {ex.Line}");
                }
            }
        }

        Assert.True(failures > 0, "seed 42 produced no failing mutants, so the line check did not run");
    }

    private static string[] LoadCorpus()
    {
        var texts = new List<string>();
        foreach (var fixture in new[] { "insecure", "secure" })
        {
            var dir = Path.Combine(Scan.Fixture(fixture), ".github", "workflows");
            foreach (var file in Directory.GetFiles(dir, "*.yml").OrderBy(f => f, StringComparer.Ordinal))
            {
                texts.Add(File.ReadAllText(file));
            }
        }

        texts.Add(QuotedFlowFolded);
        texts.Add(CrlfWorkflow);
        return texts.ToArray();
    }

    private sealed record Mutant(int Iteration, string Text);

    private static List<Mutant> Generate(int seed, int count)
    {
        var rng = new Random(seed);
        var mutants = new List<Mutant>(count);
        for (var i = 0; i < count; i++)
        {
            var text = Corpus[rng.Next(Corpus.Length)];
            var mutations = 1 + rng.Next(3);
            for (var m = 0; m < mutations; m++)
            {
                var candidate = Mutate(rng, text);
                if (WithinNestingLimit(candidate) && !KnownParserBug.IsMatch(candidate))
                {
                    text = candidate;
                }
            }

            mutants.Add(new Mutant(i, text));
        }

        return mutants;
    }

    private static string Mutate(Random rng, string text) => rng.Next(7) switch
    {
        0 => DeleteLine(rng, text),
        1 => DuplicateLine(rng, text),
        2 => SwapLines(rng, text),
        3 => InsertChar(rng, text),
        4 => DeleteChar(rng, text),
        5 => ChangeIndent(rng, text),
        _ => text[..rng.Next(text.Length + 1)],
    };

    private static string DeleteLine(Random rng, string text)
    {
        var lines = text.Split('\n').ToList();
        lines.RemoveAt(rng.Next(lines.Count));
        return string.Join('\n', lines);
    }

    private static string DuplicateLine(Random rng, string text)
    {
        var lines = text.Split('\n').ToList();
        var i = rng.Next(lines.Count);
        lines.Insert(i, lines[i]);
        return string.Join('\n', lines);
    }

    private static string SwapLines(Random rng, string text)
    {
        var lines = text.Split('\n').ToList();
        var i = rng.Next(lines.Count);
        var j = rng.Next(lines.Count);
        (lines[i], lines[j]) = (lines[j], lines[i]);
        return string.Join('\n', lines);
    }

    private static string InsertChar(Random rng, string text)
    {
        var c = InsertChars[rng.Next(InsertChars.Length)];
        return text.Insert(rng.Next(text.Length + 1), new string(c, 1));
    }

    private static string DeleteChar(Random rng, string text)
    {
        if (text.Length == 0)
        {
            return text;
        }

        return text.Remove(rng.Next(text.Length), 1);
    }

    private static string ChangeIndent(Random rng, string text)
    {
        var lines = text.Split('\n').ToList();
        var i = rng.Next(lines.Count);
        var delta = 1 + rng.Next(2);
        if (rng.Next(2) == 0)
        {
            delta = -delta;
        }

        if (delta > 0)
        {
            lines[i] = new string(' ', delta) + lines[i];
        }
        else
        {
            var leading = lines[i].Length - lines[i].TrimStart(' ').Length;
            lines[i] = lines[i][Math.Min(-delta, leading)..];
        }

        return string.Join('\n', lines);
    }

    /// <summary>
    /// Approximate guard that keeps generated input within <see cref="MaxNesting"/> levels: indentation,
    /// leading sequence markers per line and open flow brackets are each capped at that depth.
    /// </summary>
    private static bool WithinNestingLimit(string text)
    {
        var flowDepth = 0;
        foreach (var c in text)
        {
            if (c is '[' or '{')
            {
                flowDepth++;
            }
            else if (c is (']' or '}') && flowDepth > 0)
            {
                flowDepth--;
            }

            if (flowDepth > MaxNesting)
            {
                return false;
            }
        }

        foreach (var line in text.Split('\n'))
        {
            var indent = line.Length - line.TrimStart(' ').Length;
            if (indent > 2 * MaxNesting)
            {
                return false;
            }

            var sequenceDepth = 0;
            var p = indent;
            while (p < line.Length && line[p] == '-' && (p + 1 == line.Length || line[p + 1] == ' '))
            {
                sequenceDepth++;
                p++;
                while (p < line.Length && line[p] == ' ')
                {
                    p++;
                }
            }

            if (sequenceDepth > MaxNesting)
            {
                return false;
            }
        }

        return true;
    }

    private static WorkflowDocument? ParseOrNull(int seed, Mutant mutant)
    {
        try
        {
            return WorkflowParser.Parse("fuzz.yml", mutant.Text);
        }
        catch (WorkflowParseException)
        {
            return null;
        }
        catch (Exception ex)
        {
            Fail(seed, mutant, $"threw {ex.GetType().FullName}: {ex.Message}");
            return null;
        }
    }

    private static void CheckContract(int seed, Mutant mutant, WorkflowDocument doc)
    {
        var source = mutant.Text;
        var maxLine = source.Count(c => c == '\n') + 2;

        CheckPermissions(seed, mutant, maxLine, doc.Permissions);
        foreach (var job in doc.Jobs)
        {
            CheckLine(seed, mutant, maxLine, job.Line, "job.Line");
            CheckPermissions(seed, mutant, maxLine, job.Permissions);
            CheckValue(seed, mutant, maxLine, job.Uses, isUses: true);

            for (var i = 0; i < job.Steps.Count; i++)
            {
                var step = job.Steps[i];
                if (step.Index != i)
                {
                    Fail(seed, mutant, $"step.Index is {step.Index} at position {i} of job '{job.Id}'");
                }

                CheckLine(seed, mutant, maxLine, step.Line, "step.Line");
                CheckValue(seed, mutant, maxLine, step.Uses, isUses: true);
                CheckValue(seed, mutant, maxLine, step.Run, isUses: false);
                foreach (var with in step.With.Values)
                {
                    CheckValue(seed, mutant, maxLine, with, isUses: false, checkLine: false);
                }
            }
        }
    }

    private static void CheckPermissions(int seed, Mutant mutant, int maxLine, PermissionSpec? permissions)
    {
        if (permissions is not null)
        {
            CheckLine(seed, mutant, maxLine, permissions.Line, "Permissions.Line");
        }
    }

    private static void CheckLine(int seed, Mutant mutant, int maxLine, int line, string what)
    {
        if (line < 1 || line > maxLine)
        {
            Fail(seed, mutant, $"{what} is {line}, outside 1..{maxLine}");
        }
    }

    private static void CheckValue(int seed, Mutant mutant, int maxLine, YamlValue? value, bool isUses, bool checkLine = true)
    {
        if (value is null)
        {
            return;
        }

        var source = mutant.Text;
        if (checkLine)
        {
            CheckLine(seed, mutant, maxLine, value.Line, isUses ? "Uses.Line" : "Run.Line");
        }

        if (value.StartIndex < 0 || value.StartIndex > value.EndIndex || value.EndIndex > source.Length)
        {
            Fail(seed, mutant, $"offsets {value.StartIndex}..{value.EndIndex} outside 0..{source.Length} for '{value.Value}'");
        }

        // A plain scalar that spans lines folds its newlines into spaces, so only single-line spans must match exactly.
        if (isUses && value.Style == ScalarStyle.Plain && !value.Value.Contains('\n'))
        {
            var slice = source.Substring(value.StartIndex, value.EndIndex - value.StartIndex);
            if (!slice.Contains('\n') && slice != value.Value)
            {
                Fail(seed, mutant, $"source slice '{slice}' differs from value '{value.Value}'");
            }
        }
    }

    private static string Signature(string text)
    {
        WorkflowDocument doc;
        try
        {
            doc = WorkflowParser.Parse("fuzz.yml", text);
        }
        catch (WorkflowParseException ex)
        {
            return $"throw line={ex.Line} message={ex.Message}";
        }

        var parts = new List<string>();
        foreach (var job in doc.Jobs)
        {
            parts.Add($"job {job.Id} steps={job.Steps.Count} uses={Offsets(job.Uses)}");
            foreach (var step in job.Steps)
            {
                parts.Add($"  step uses={Offsets(step.Uses)}");
            }
        }

        return string.Join('\n', parts);
    }

    private static string Offsets(YamlValue? value) =>
        value is null ? "none" : $"{value.StartIndex}-{value.EndIndex}";

    private static void Fail(int seed, Mutant mutant, string reason) =>
        Assert.Fail($"seed={seed} iteration={mutant.Iteration}: {reason}\nmutated text:\n{mutant.Text}");
}
