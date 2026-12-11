using YamlDotNet.Core;
using YamlDotNet.RepresentationModel;

namespace GithubActionsPinAudit.Model;

/// <summary>
/// Thrown when a workflow file cannot be parsed.
/// </summary>
public sealed class WorkflowParseException(string message, int line, Exception? inner = null)
    : Exception(message, inner)
{
    /// <summary>1-based line where parsing failed.</summary>
    public int Line { get; } = line;
}

/// <summary>
/// Builds <see cref="WorkflowDocument"/> instances from YAML text. Locations come from the
/// parser event marks, so every value keeps its exact line, column and character offsets.
/// </summary>
public static class WorkflowParser
{
    /// <summary>
    /// Maximum depth of nested mappings and sequences. Deeper input is rejected before the YAML
    /// tree is built, so hostile input cannot overflow the stack.
    /// </summary>
    public const int MaxNestingDepth = 100;

    /// <summary>
    /// Maximum source length in characters. Longer input is rejected by <see cref="Parse"/> before any parsing.
    /// </summary>
    public const int MaxSourceLength = 4 * 1024 * 1024;

    /// <summary>
    /// Parses workflow YAML.
    /// </summary>
    /// <exception cref="WorkflowParseException">The text is not valid YAML or not a mapping, is longer than <see cref="MaxSourceLength"/>, or nests deeper than <see cref="MaxNestingDepth"/>.</exception>
    public static WorkflowDocument Parse(string file, string source)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(source);

        if (source.Length > MaxSourceLength)
        {
            throw new WorkflowParseException($"Workflow is larger than {MaxSourceLength} characters and was not parsed.", 1);
        }

        var documents = ParseAll(file, source);
        return documents.Count == 0 ? new WorkflowDocument { File = file, Source = source } : documents[0];
    }

    /// <summary>
    /// Parses every mapping document in a multi-document stream, in source order. Offsets in each
    /// document refer to <paramref name="source"/>. Non-mapping documents after the first are skipped
    /// because they cannot hold jobs or steps.
    /// </summary>
    /// <exception cref="WorkflowParseException">The text is not valid YAML, or the first document is not a mapping.</exception>
    internal static IReadOnlyList<WorkflowDocument> ParseAll(string file, string source)
    {
        var stream = new YamlStream();
        using var reader = new StringReader(source);
        var parser = new TrackingParser(new Parser(reader));
        try
        {
            stream.Load(parser);
        }
        catch (YamlException ex)
        {
            throw new WorkflowParseException($"Invalid YAML: {ex.Message}", ToLine(ex.Start), ex);
        }
        catch (InvalidOperationException ex)
        {
            // Some malformed inputs make the scanner throw outside YamlException; report the
            // position just after the last event that parsed successfully.
            throw new WorkflowParseException("Invalid YAML: unexpected content.", parser.LastLine + 1, ex);
        }

        var documents = new List<WorkflowDocument>();
        for (var i = 0; i < stream.Documents.Count; i++)
        {
            var rootNode = stream.Documents[i].RootNode;
            if (rootNode is not YamlMappingNode root)
            {
                if (i == 0)
                {
                    throw new WorkflowParseException("Workflow root must be a mapping.", ToLine(rootNode.Start));
                }

                continue;
            }

            var (triggers, triggersLine) = ParseTriggers(root);
            documents.Add(new WorkflowDocument
            {
                File = file,
                Source = source,
                Triggers = triggers,
                TriggersLine = triggersLine,
                Permissions = ParsePermissions(root),
                Jobs = ParseJobs(root),
            });
        }

        return documents;
    }

    private static (List<string> Triggers, int Line) ParseTriggers(YamlMappingNode root)
    {
        // YAML 1.1 treats a bare "on" as boolean true; YamlDotNet keeps the text "on".
        var entry = FindEntry(root, "on") ?? FindEntry(root, "true");
        if (entry is null)
        {
            return ([], 1);
        }

        var (key, value) = entry.Value;
        var triggers = value switch
        {
            YamlScalarNode s when !string.IsNullOrEmpty(s.Value) => [s.Value],
            YamlSequenceNode seq => seq.Children.OfType<YamlScalarNode>().Select(s => s.Value ?? string.Empty).ToList(),
            YamlMappingNode map => Entries(map).Select(e => e.Key).OfType<YamlScalarNode>().Select(s => s.Value ?? string.Empty).ToList(),
            _ => new List<string>(),
        };
        return (triggers, ToLine(key.Start));
    }

    private static PermissionSpec? ParsePermissions(YamlMappingNode owner)
    {
        var entry = FindEntry(owner, "permissions");
        if (entry is null)
        {
            return null;
        }

        var (key, value) = entry.Value;
        var line = ToLine(key.Start);
        var empty = new Dictionary<string, string>();
        switch (value)
        {
            case YamlScalarNode scalar:
                var text = (scalar.Value ?? string.Empty).Trim();
                var kind = text switch
                {
                    "write-all" => PermissionKind.WriteAll,
                    "read-all" => PermissionKind.ReadAll,
                    _ => PermissionKind.Unknown,
                };
                return new PermissionSpec(kind, line, empty);
            case YamlMappingNode map:
                var scopes = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (var (k, v) in Entries(map))
                {
                    if (k is YamlScalarNode ks && v is YamlScalarNode vs && ks.Value is not null)
                    {
                        scopes[ks.Value] = vs.Value ?? string.Empty;
                    }
                }

                return new PermissionSpec(PermissionKind.Scoped, line, scopes);
            default:
                return new PermissionSpec(PermissionKind.Unknown, line, empty);
        }
    }

    private static List<WorkflowJob> ParseJobs(YamlMappingNode root)
    {
        var jobs = new List<WorkflowJob>();
        if (FindEntry(root, "jobs") is not { Value: YamlMappingNode jobsMap })
        {
            return jobs;
        }

        foreach (var (keyNode, valueNode) in Entries(jobsMap))
        {
            if (keyNode is not YamlScalarNode key || valueNode is not YamlMappingNode job)
            {
                continue;
            }

            var steps = new List<WorkflowStep>();
            if (FindEntry(job, "steps") is { Value: YamlSequenceNode stepSeq })
            {
                foreach (var stepNode in stepSeq.Children.OfType<YamlMappingNode>())
                {
                    steps.Add(ParseStep(stepNode, steps.Count));
                }
            }

            jobs.Add(new WorkflowJob
            {
                Id = key.Value ?? string.Empty,
                Line = ToLine(key.Start),
                Permissions = ParsePermissions(job),
                Uses = ScalarOf(job, "uses"),
                Steps = steps,
            });
        }

        return jobs;
    }

    private static WorkflowStep ParseStep(YamlMappingNode step, int index)
    {
        var with = new Dictionary<string, YamlValue>(StringComparer.Ordinal);
        if (FindEntry(step, "with") is { Value: YamlMappingNode withMap })
        {
            foreach (var (k, v) in Entries(withMap))
            {
                if (k is YamlScalarNode ks && ks.Value is not null && v is YamlScalarNode vs)
                {
                    with[ks.Value] = ToValue(vs);
                }
            }
        }

        return new WorkflowStep
        {
            Index = index,
            Line = ToLine(step.Start),
            Name = ScalarOf(step, "name")?.Value,
            Uses = ScalarOf(step, "uses"),
            Run = ScalarOf(step, "run"),
            With = with,
        };
    }

    private static YamlValue? ScalarOf(YamlMappingNode map, string key) =>
        FindEntry(map, key) is { Value: YamlScalarNode scalar } ? ToValue(scalar) : null;

    private static (YamlScalarNode Key, YamlNode Value)? FindEntry(YamlMappingNode map, string key)
    {
        foreach (var (k, v) in Entries(map))
        {
            if (k is YamlScalarNode scalar && string.Equals(scalar.Value, key, StringComparison.Ordinal))
            {
                return (scalar, v);
            }
        }

        return null;
    }

    /// <summary>
    /// Entries of a mapping with YAML merge keys (<c>&lt;&lt;: *anchor</c>) expanded. Explicit keys come first and
    /// hide merged keys of the same name; merged mappings contribute in source order, so an earlier one wins.
    /// </summary>
    private static List<(YamlNode Key, YamlNode Value)> Entries(YamlMappingNode map) =>
        Entries(map, new HashSet<YamlMappingNode>(ReferenceEqualityComparer.Instance), 0);

    private static List<(YamlNode Key, YamlNode Value)> Entries(YamlMappingNode map, HashSet<YamlMappingNode> visited, int depth)
    {
        var entries = new List<(YamlNode Key, YamlNode Value)>();
        if (!visited.Add(map))
        {
            // Cyclic or repeated merge: every key it could contribute is already present or already hidden.
            return entries;
        }

        if (depth > MaxNestingDepth)
        {
            throw new WorkflowParseException($"YAML merge keys nest deeper than {MaxNestingDepth} levels.", ToLine(map.Start));
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (k, v) in map.Children)
        {
            if (IsMergeKey(k))
            {
                continue;
            }

            entries.Add((k, v));
            if (k is YamlScalarNode { Value: not null } scalar)
            {
                seen.Add(scalar.Value);
            }
        }

        foreach (var source in MergeSources(map))
        {
            foreach (var (k, v) in Entries(source, visited, depth + 1))
            {
                if (k is not YamlScalarNode { Value: not null } scalar || seen.Add(scalar.Value))
                {
                    entries.Add((k, v));
                }
            }
        }

        return entries;
    }

    private static IEnumerable<YamlMappingNode> MergeSources(YamlMappingNode map)
    {
        foreach (var (k, v) in map.Children)
        {
            if (!IsMergeKey(k))
            {
                continue;
            }

            if (v is YamlMappingNode single)
            {
                yield return single;
            }
            else if (v is YamlSequenceNode seq)
            {
                foreach (var item in seq.Children.OfType<YamlMappingNode>())
                {
                    yield return item;
                }
            }
        }
    }

    // The merge key is the plain scalar "<<" (YAML 1.1 merge type); a quoted "<<" is an ordinary key.
    private static bool IsMergeKey(YamlNode key) => key is YamlScalarNode { Value: "<<", Style: ScalarStyle.Plain };

    private static YamlValue ToValue(YamlScalarNode node) => new(
        node.Value ?? string.Empty,
        ToLine(node.Start),
        (int)node.Start.Column,
        (int)node.Start.Index,
        (int)node.End.Index,
        node.Style);

    private static int ToLine(Mark mark) => (int)Math.Max(1, mark.Line);

    private sealed class TrackingParser(IParser inner) : IParser
    {
        private int _depth;

        public int LastLine { get; private set; }

        public YamlDotNet.Core.Events.ParsingEvent? Current => inner.Current;

        public bool MoveNext()
        {
            var moved = inner.MoveNext();
            if (moved && inner.Current is { } current)
            {
                LastLine = ToLine(current.End);
                switch (current)
                {
                    case YamlDotNet.Core.Events.MappingStart or YamlDotNet.Core.Events.SequenceStart:
                        if (++_depth > MaxNestingDepth)
                        {
                            // Thrown while the event is pulled, so YamlStream never recurses past the limit.
                            throw new WorkflowParseException($"YAML is nested deeper than {MaxNestingDepth} levels.", ToLine(current.Start));
                        }

                        break;
                    case YamlDotNet.Core.Events.MappingEnd or YamlDotNet.Core.Events.SequenceEnd:
                        _depth--;
                        break;
                }
            }

            return moved;
        }
    }
}
