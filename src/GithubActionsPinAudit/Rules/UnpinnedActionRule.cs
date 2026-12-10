using GithubActionsPinAudit.Model;

namespace GithubActionsPinAudit.Rules;

/// <summary>
/// GHA001: remote actions and reusable workflows referenced by a mutable tag or branch.
/// </summary>
public sealed class UnpinnedActionRule : IRule
{
    /// <inheritdoc />
    public string Id => "GHA001";

    /// <inheritdoc />
    public string Name => "unpinned-action";

    /// <inheritdoc />
    public string Description => "Action or reusable workflow is referenced by a mutable tag or branch instead of a full commit SHA.";

    /// <inheritdoc />
    public Severity DefaultSeverity => Severity.High;

    /// <inheritdoc />
    public IEnumerable<Finding> Evaluate(WorkflowDocument document)
    {
        foreach (var job in document.Jobs)
        {
            if (job.Uses is not null && Check(document, job.Uses, $"job '{job.Id}'") is { } jobFinding)
            {
                yield return jobFinding;
            }

            foreach (var step in job.Steps)
            {
                if (step.Uses is not null && Check(document, step.Uses, $"job '{job.Id}' step '{step.Label}'") is { } stepFinding)
                {
                    yield return stepFinding;
                }
            }
        }
    }

    private Finding? Check(WorkflowDocument document, YamlValue uses, string where)
    {
        var text = uses.Value.Trim();
        if (text.StartsWith("docker://", StringComparison.Ordinal))
        {
            if (text.Contains("@sha256:", StringComparison.Ordinal))
            {
                return null;
            }

            return new Finding(Id, DefaultSeverity, document.File, uses.Line,
                $"Docker image '{text}' in {where} is referenced by a mutable tag.",
                "Reference the image by digest: docker://image@sha256:<digest>.");
        }

        if (!ActionRef.TryParse(text, out var actionRef) || actionRef is null || actionRef.IsPinned)
        {
            return null;
        }

        var refText = actionRef.Ref.Length == 0 ? "no ref" : $"mutable ref '{actionRef.Ref}'";
        return new Finding(Id, DefaultSeverity, document.File, uses.Line,
            $"'{text}' in {where} uses {refText}; a moved tag or compromised branch changes the code that runs.",
            $"Pin to a full commit SHA: {actionRef.Target}@<40-char-sha> # {(actionRef.Ref.Length == 0 ? "version" : actionRef.Ref)} (try 'gha-audit pin').");
    }
}
