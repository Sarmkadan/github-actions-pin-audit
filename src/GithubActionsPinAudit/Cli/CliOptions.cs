using GithubActionsPinAudit.Model;

namespace GithubActionsPinAudit.Cli;

/// <summary>Report formats supported by <c>scan</c>.</summary>
public enum OutputFormat
{
    Text,
    Json,
    Sarif,
}

/// <summary>Parsed command line.</summary>
public sealed record CliOptions
{
    /// <summary><c>scan</c> or <c>pin</c>.</summary>
    public required string Command { get; init; }

    /// <summary>Directory to process.</summary>
    public required string Directory { get; init; }

    /// <summary>Report format for <c>scan</c>.</summary>
    public OutputFormat Format { get; init; } = OutputFormat.Text;

    /// <summary>Minimum severity that makes <c>scan</c> exit with code 1; <c>null</c> never fails.</summary>
    public Severity? FailOn { get; init; }

    /// <summary>Resolver name for <c>pin</c>.</summary>
    public string Resolver { get; init; } = "offline-lockfile";

    /// <summary>Lock file path for <c>pin</c>; defaults to <c>.github/actions-lock.json</c> under the directory.</summary>
    public string? LockFile { get; init; }

    /// <summary>When true, <c>pin</c> reports changes without writing files.</summary>
    public bool DryRun { get; init; }

    /// <summary>Optional report output file for <c>scan</c>.</summary>
    public string? Output { get; init; }
}

/// <summary>Thrown for invalid command lines.</summary>
public sealed class CliUsageException(string message) : Exception(message);

/// <summary>Minimal dependency-free argument parser.</summary>
public static class CliParser
{
    /// <summary>Parses arguments.</summary>
    /// <exception cref="CliUsageException">Arguments are invalid.</exception>
    public static CliOptions Parse(IReadOnlyList<string> args)
    {
        ArgumentNullException.ThrowIfNull(args);
        if (args.Count == 0)
        {
            throw new CliUsageException("Missing command.");
        }

        var command = args[0];
        if (command is not ("scan" or "pin"))
        {
            throw new CliUsageException($"Unknown command '{command}'.");
        }

        string? directory = null;
        var format = OutputFormat.Text;
        Severity? failOn = null;
        var resolver = "offline-lockfile";
        string? lockFile = null;
        string? output = null;
        var dryRun = false;

        for (var i = 1; i < args.Count; i++)
        {
            var arg = args[i];
            switch (arg)
            {
                case "--format" when command == "scan":
                    var f = Value(args, ref i, arg);
                    if (!Enum.TryParse(f, ignoreCase: true, out format) || int.TryParse(f, out _))
                    {
                        throw new CliUsageException($"Unknown format '{f}'. Use text, json or sarif.");
                    }

                    break;
                case "--fail-on" when command == "scan":
                    var s = Value(args, ref i, arg);
                    if (string.Equals(s, "none", StringComparison.OrdinalIgnoreCase))
                    {
                        failOn = null;
                    }
                    else if (SeverityParser.TryParse(s, out var sev))
                    {
                        failOn = sev;
                    }
                    else
                    {
                        throw new CliUsageException($"Unknown severity '{s}'. Use note, low, medium, high, critical or none.");
                    }

                    break;
                case "--output" or "-o" when command == "scan":
                    output = Value(args, ref i, arg);
                    break;
                case "--resolver" when command == "pin":
                    resolver = Value(args, ref i, arg);
                    if (resolver != "offline-lockfile")
                    {
                        throw new CliUsageException($"Unknown resolver '{resolver}'. v0.1 supports only offline-lockfile.");
                    }

                    break;
                case "--lockfile" when command == "pin":
                    lockFile = Value(args, ref i, arg);
                    break;
                case "--dry-run" when command == "pin":
                    dryRun = true;
                    break;
                default:
                    if (arg.StartsWith('-'))
                    {
                        throw new CliUsageException($"Unknown option '{arg}' for '{command}'.");
                    }

                    if (directory is not null)
                    {
                        throw new CliUsageException($"Unexpected argument '{arg}'.");
                    }

                    directory = arg;
                    break;
            }
        }

        return new CliOptions
        {
            Command = command,
            Directory = directory ?? throw new CliUsageException($"'{command}' needs a directory argument."),
            Format = format,
            FailOn = failOn,
            Resolver = resolver,
            LockFile = lockFile,
            DryRun = dryRun,
            Output = output,
        };
    }

    private static string Value(IReadOnlyList<string> args, ref int i, string name)
    {
        if (i + 1 >= args.Count)
        {
            throw new CliUsageException($"Option '{name}' needs a value.");
        }

        return args[++i];
    }
}
