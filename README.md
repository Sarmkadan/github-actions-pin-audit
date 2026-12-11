# github-actions-pin-audit

`gha-audit` is a .NET command-line tool that audits GitHub Actions workflows for common
supply-chain weaknesses and pins actions to immutable commit SHAs.

## Why

A workflow step such as `uses: some/action@v4` runs whatever code the tag points to *today*.
Tags can be moved, and a compromised maintainer account can retag a release, as happened with
`tj-actions/changed-files` in 2025. Broad `GITHUB_TOKEN` permissions and untrusted event data
expanded into shell scripts turn such a compromise, or a crafted pull request title, into
code execution with write access to your repository. `gha-audit` finds these issues with exact
line numbers and can rewrite mutable refs to SHAs from a reviewed lock file - fully offline.

## Rules (v0.1)

| Id     | Severity | What it finds |
|--------|----------|---------------|
| GHA001 | high     | `uses:` with a tag, branch, short SHA or no ref (steps, reusable workflows, `docker://` without digest) |
| GHA002 | medium   | No top-level `permissions:` while some job has none either |
| GHA003 | high / low | `permissions: write-all` at workflow or job level (high); a scope map granting `write` to high-risk scopes (contents, packages, actions, id-token, security-events, pull-requests) in a `pull_request_target` or `issue_comment` workflow (high); any other `write` grant (low) |
| GHA006 | medium   | `permissions:` value that is not `read-all`, `write-all` or a scope map (e.g. `writeall`, `read`, empty) |
| GHA004 | critical | Privileged `pull_request_target` or `workflow_run` workflow that checks out the untrusted PR head (`ref`/`repository` from `github.event.pull_request.head.*`, `github.head_ref`, `github.event.workflow_run.head_*`); matching ignores case, whitespace and `['key']` index syntax |
| GHA005 | high / medium / low | Untrusted value interpolated directly in a `run:` script: known-tainted `github.event` fields (title, body, message, ref, …) and `github.head_ref` (high); other `github.event` fields not on the known-safe list (medium); `inputs.*` on `workflow_dispatch`/`workflow_call` workflows (low) |
| GHA000 | high     | Workflow file that is not valid YAML |

## Install

Requires the .NET 10 SDK.

```bash
git clone https://github.com/Sarmkadan/github-actions-pin-audit.git
cd github-actions-pin-audit
dotnet pack src/GithubActionsPinAudit -c Release -o ./nupkg
dotnet tool install --tool-path ./tools --add-source ./nupkg GithubActionsPinAudit
./tools/gha-audit --help
```

Or run straight from source: `dotnet run --project src/GithubActionsPinAudit -- scan .`

## Quick start

```bash
# Text report for the repository in the current directory
gha-audit scan .

# Fail CI on anything high or critical, and upload SARIF to code scanning
gha-audit scan . --format sarif --output gha-audit.sarif --fail-on high

# JSON for scripting
gha-audit scan . --format json
```

`scan` looks in `<dir>/.github/workflows`; if that folder does not exist it scans every
`.yml`/`.yaml` file below `<dir>`.

Exit codes: `0` success, `1` findings at or above `--fail-on` (or unresolved pins or unparseable workflows in `pin`), `2` usage or input error, `3` unexpected internal error (set `GHA_AUDIT_DEBUG=1` to print the stack trace to stderr).

### Pinning

Create a reviewed lock file at `.github/actions-lock.json`:

```json
{
  "actions/checkout@v4": "11bd71901bbe5b1630ceea73d27597364c9af683",
  "actions/setup-dotnet@v4": "3e891b0cb619bf60e2c25674b222b8940e2c1c25"
}
```

```bash
gha-audit pin . --resolver offline-lockfile --dry-run   # preview
gha-audit pin . --resolver offline-lockfile             # rewrite
gha-audit pin . --lockfile ci/actions-lock.json          # custom lock file location
```

```yaml
- uses: actions/checkout@v4
# becomes
- uses: actions/checkout@11bd71901bbe5b1630ceea73d27597364c9af683 # v4
```

Only the `uses:` scalar (and a trailing comment on that line) is changed; quoting, indentation
and every other byte of the file stay as they were. Sub-path actions such as
`github/codeql-action/init@v3` are resolved by repository (`github/codeql-action@v3`).

## Build and test

```bash
dotnet build
dotnet test
```

Tests use fixture workflows and a fake SHA resolver; they need no network access.

## Roadmap

- v0.2: optional `--resolver github-api` for live tag-to-SHA resolution, lock file generation
  and update (`gha-audit lock`), inline suppressions (`# gha-audit: ignore GHA001`), a config
  file for per-rule severity and allow-lists, more injection sources (`inputs.*` in composite
  actions, `env` contexts built from event data).
- Later: reusable-workflow call graph analysis, composite `action.yml` scanning, GitLab CI and
  Azure Pipelines support.

## License

MIT - see [LICENSE](LICENSE).
