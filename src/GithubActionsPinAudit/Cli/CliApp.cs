using System.Reflection;
using System.Text;
using GithubActionsPinAudit.Model;
using GithubActionsPinAudit.Output;
using GithubActionsPinAudit.Pinning;
using GithubActionsPinAudit.Rules;

namespace GithubActionsPinAudit.Cli;

/// <summary>
/// Entry point logic, separated from <c>Main</c> for testing. Exit codes: 0 ok, 1 findings at or
/// above <c>--fail-on</c> (or unresolved pins), 2 usage or input error, 3 unexpected internal error
/// (set <c>GHA_AUDIT_DEBUG=1</c> to include the exception stack trace on stderr).
/// </summary>
public static class CliApp
{
    /// <summary>
    /// Tool version reported by <c>--version</c> and in SARIF <c>tool.driver.version</c>. Taken from the assembly's
    /// informational version with the <c>+</c> source revision suffix removed, falling back to the assembly version
    /// (three components) and then <c>0.0.0</c>.
    /// </summary>
    public static string Version { get; } = ReadVersion();

    /// <summary>Usage text.</summary>
    public const string Usage = """
        gha-audit - audit GitHub Actions workflows for supply-chain risks

        Usage:
          gha-audit scan <dir> [--format text|json|sarif] [--fail-on <severity>] [--output <file>]
          gha-audit pin <dir> [--resolver offline-lockfile] [--lockfile <path>] [--dry-run]

        Severities: note, low, medium, high, critical (or none)
        """;

    /// <summary>Runs the tool.</summary>
    /// <remarks>
    /// Cancellation is checked before any output is written and between workflow files; a cancelled run exits with 130
    /// and leaves an existing <c>--output</c> file unchanged.
    /// </remarks>
    public static int Run(IReadOnlyList<string> args, TextWriter stdout, TextWriter stderr, IShaResolver? resolverOverride = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(stdout);
        ArgumentNullException.ThrowIfNull(stderr);

        var beforeEndOfOptions = args.TakeWhile(a => a != "--");
        if ((args.Count == 1 && args[0] == "help") || beforeEndOfOptions.Any(a => a is "-h" or "--help"))
        {
            stdout.WriteLine(Usage);
            return 0;
        }

        if (args.Count == 1 && args[0] is "--version")
        {
            stdout.WriteLine(Version);
            return 0;
        }

        CliOptions options;
        try
        {
            options = CliParser.Parse(args);
        }
        catch (CliUsageException ex)
        {
            stderr.WriteLine($"error: {ex.Message}");
            stderr.WriteLine(Usage);
            return 2;
        }

        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            return options.Command == "scan"
                ? Scan(options, stdout, stderr, cancellationToken)
                : Pin(options, stdout, stderr, resolverOverride, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            stderr.WriteLine("error: cancelled");
            return 130;
        }
        catch (Exception ex) when (ex is DirectoryNotFoundException or FileNotFoundException or FormatException or IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            stderr.WriteLine($"error: {ex.Message}");
            return 2;
        }
        catch (Exception ex)
        {
            stderr.WriteLine($"internal error: {ex.GetType().Name}: {ex.Message}");
            if (Environment.GetEnvironmentVariable("GHA_AUDIT_DEBUG") == "1")
            {
                stderr.WriteLine(ex.ToString());
            }

            return 3;
        }
    }

    private static int Scan(CliOptions options, TextWriter stdout, TextWriter stderr, CancellationToken cancellationToken)
    {
        if (options.Output is { } outputPath && Directory.Exists(Path.GetFullPath(outputPath)))
        {
            throw new IOException($"Output path is a directory: {outputPath}");
        }

        var runner = new RuleRunner(RuleRunner.DefaultRules());
        var files = RuleRunner.DiscoverWorkflows(options.Directory);
        var findings = new List<Finding>();
        foreach (var path in files)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var relative = Path.GetRelativePath(options.Directory, path).Replace('\\', '/');
            findings.AddRange(runner.ScanText(relative, File.ReadAllText(path)));
        }

        findings = findings.OrderBy(f => f.File, StringComparer.Ordinal)
            .ThenBy(f => f.Line)
            .ThenBy(f => f.RuleId, StringComparer.Ordinal)
            .ToList();

        void WriteReport(TextWriter writer)
        {
            switch (options.Format)
            {
                case OutputFormat.Json:
                    JsonReportWriter.Write(writer, findings);
                    break;
                case OutputFormat.Sarif:
                    SarifWriter.Write(writer, findings, runner.Rules, Version);
                    break;
                default:
                    TextReportWriter.Write(writer, findings, files.Count);
                    break;
            }
        }

        if (options.Output is null)
        {
            WriteReport(stdout);
        }
        else
        {
            AtomicFileWriter.Write(options.Output, WriteReport);
        }

        if (options.FailOn is { } threshold && findings.Any(f => f.Severity >= threshold))
        {
            stderr.WriteLine($"Failing: findings at or above '{threshold.ToString().ToLowerInvariant()}'.");
            return 1;
        }

        return 0;
    }

    private static int Pin(CliOptions options, TextWriter stdout, TextWriter stderr, IShaResolver? resolverOverride, CancellationToken cancellationToken)
    {
        var resolver = resolverOverride ?? LockFileResolver.Load(
            options.LockFile ?? Path.Combine(options.Directory, LockFileResolver.DefaultFileName));
        var pinner = new WorkflowPinner(resolver);

        var pinned = 0;
        var unresolved = 0;
        var skipped = 0;
        foreach (var path in RuleRunner.DiscoverWorkflows(options.Directory))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var relative = Path.GetRelativePath(options.Directory, path).Replace('\\', '/');
            var bytes = File.ReadAllBytes(path);
            var (source, encoding, preamble) = DecodeText(bytes);
            PinResult result;
            try
            {
                result = pinner.Pin(relative, source);
            }
            catch (WorkflowParseException ex)
            {
                skipped++;
                stderr.WriteLine($"{relative}:{ex.Line}: skipped, {ex.Message}");
                continue;
            }

            foreach (var change in result.Changes)
            {
                if (change.Resolved)
                {
                    pinned++;
                    stdout.WriteLine($"{change.File}:{change.Line}: {change.Original} -> {change.Replacement}");
                }
                else
                {
                    unresolved++;
                    stderr.WriteLine($"{change.File}:{change.Line}: no lock entry for '{change.Original}'");
                }
            }

            if (!options.DryRun && !string.Equals(result.Text, source, StringComparison.Ordinal))
            {
                File.WriteAllBytes(path, [.. preamble, .. encoding.GetBytes(result.Text)]);
            }
        }

        stdout.WriteLine($"{pinned} reference(s) pinned{(options.DryRun ? " (dry run)" : string.Empty)}, {unresolved} unresolved.{(skipped > 0 ? $" {skipped} file(s) skipped (invalid YAML)." : string.Empty)}");
        return unresolved > 0 || skipped > 0 ? 1 : 0;
    }

    private static string ReadVersion()
    {
        var assembly = typeof(CliApp).Assembly;
        var informational = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        var withoutRevision = informational?.Split('+')[0];
        if (!string.IsNullOrWhiteSpace(withoutRevision))
        {
            return withoutRevision;
        }

        var assemblyVersion = assembly.GetName().Version;
        return assemblyVersion is null ? "0.0.0" : assemblyVersion.ToString(3);
    }

    /// <summary>
    /// Decodes a file the way it was written: the encoding comes from its byte order mark (UTF-8 when there is none),
    /// and the BOM bytes are returned separately so they can be written back unchanged.
    /// </summary>
    private static (string Text, Encoding Encoding, byte[] Preamble) DecodeText(byte[] bytes)
    {
        using var reader = new StreamReader(new MemoryStream(bytes), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false), detectEncodingFromByteOrderMarks: true);
        var text = reader.ReadToEnd();
        var encoding = reader.CurrentEncoding;
        var bom = encoding.GetPreamble();
        var preamble = bom.Length > 0 && bytes.AsSpan().StartsWith(bom) ? bom : [];
        return (text, encoding, preamble);
    }
}
