---
name: fellowship-new-build
description: Takes a new Fellowship Steam build from extraction to a squash-merged PR. A build whose patch changes nothing ends at step 4, with no commit and no PR. Runs only when a person or the daily build watch types /fellowship-new-build followed by the Steam build id.
disable-model-invocation: true
argument-hint: <steam build id>
---

# New Fellowship build

The argument is the Steam build id. `Watch-FellowshipBuild.ps1` beside this file starts the session in the `build-<id>`
worktrunk worktree, branched from `origin/master`, once the Steam update has finished. A session started by hand creates
the worktree first with `wt switch --create build-<id> --base origin/master` from the main checkout, and works there.

Every command below runs from the root of that worktree, and every path is relative to it. Step 8 alone names the main
checkout, `<main>`: the parent folder of the path `git rev-parse --path-format=absolute --git-common-dir` prints.

The run is unattended. Never ask a question and never wait for a reply. A blocker ends the run at step 9.

The repository `CLAUDE.md` applies in full and makes extraction work a standing approval. Every PR is squash-merged. No
file gets a code comment. Commits and the PR have no attribution lines.

The `extracting-fellowship-data` skill says how to extract, read and trace a value. Load it before step 2.

## 1. Resume

```bash
git fetch origin
gh pr list --head build-<id> --state all --json number,url,isDraft,state,body
git log --oneline origin/master..HEAD
```

A closed, unmerged PR ends the run with no change.

An open PR means an earlier run stopped part way. Continue from the first step its commits and checks have not completed.
A draft PR with a `## Blocked` section names the blocker. Try that blocker again before anything else.
An open PR with a `## Held` section ends the run with no change.

## 2. Extract

```bash
dotnet run --project src/FellowshipExtractor -- --usmap
```

This writes `mappings/fellowship-<id>.usmap`, then `output/export-<id>/`, `output/ui/` and
`src/Fellowship.SDK/settings.json`. A usmap reported short stops the run before the export. Recover the mappings from the
evidence the skill names.

The export is complete when `output/export-<id>/` has both `entities.jsonl` and `settings.json`.

## 3. Reconcile against the previous build

The previous build is the highest other `output/export-*` folder with both files.

```bash
dotnet run tools/compare-builds.cs -- <previous> <id>
git status --short output/ui src/Fellowship.SDK/settings.json
```

`output/export-<id>/patch-notes.jsonl` has the added, removed and changed entities. Record them by name for the PR.

An empty patch is 0 added, 0 removed and 0 changed in every type, and 0 notes in `patch-notes.jsonl`. Record whether the
patch is empty for the end of step 4.

A regression is any of these:

- a type with fewer entities and no matching removal in the game's tag tables
- a field present across a type in the previous build and empty or absent in this one
- a reader exception or warning in the extractor output

Fix a regression in `src/FellowshipExtractor/Extraction/`. Add a test in `src/FellowshipExtractor.Tests` for the fix, in
the shape of `StringTableTests`. Then run steps 2 and 3 again.

## 4. The `not in the build` gate

```bash
dotnet run tools/check-not-in-the-build.cs
```

Step 5 starts after exit 0.

- Exit 1 lists each page and line with new text. For each one, run `dotnet run tools/trace.cs -- <type> <id>`, follow its
  candidates, fix the reader and add a test. Then run steps 2 to 4 again.
- Exit 2, or exit 1 with no page list, means the check could not run. Fix the cause in its error and run it again.

This run resolves a failing check by itself. Every later change to the extractor, the codex or the export passes this gate
again before its push.

An empty patch from step 3 continues to step 5 only with a justification, one of these:

- an extraction fix from step 3 or step 4, in the `## Extraction` section
- a `settings.json` member changed, `buildDate` excepted
- a texture in `output/ui/` added, removed or changed

An empty patch with no justification is no new build. The run ends here with no commit, no push and no PR. The worktree
removal is the last command, as in step 8:

```bash
cd "<main>" && wt remove -f -D build-<id>
```

`Watch-FellowshipBuild.ps1` records the build as unchanged once the session exits with no PR for `build-<id>`.

## 5. Test

```bash
dotnet test src/FellowshipExtractor.Tests
dotnet test src/Fellowship.Codex.Tests
```

A test pinning a previous-build value is updated when the patch changed that value. Name the entity and both values in the
PR. Any other failure is a defect to fix.

## 6. Commit and open the PR

Stage `mappings/`, `output/` and the changed `src/` files. Leave `output/dump/` unstaged. The commit title is `Build <id>`,
extended with the extraction fixes, as in `Build 25348094 and string-table text`.

```bash
git push -u origin build-<id>
gh pr create --base master --head build-<id> --title "<commit title>" --body-file <file>
```

The body has these sections, in the shape of PR #19:

- `## Build <id>`: the new export and usmap paths, and the patch's changes, by entity name. State an unchanged
  `settings.json` or texture set.
- `## Extraction`: each reader fix and the regression it closes. Include this section only when a fix was made.
- `## On merge`: `deploy.yml` publishes every export pair to the bucket and redeploys the codex.
- `## Verification`: the test counts from step 5, the check's result from step 4, and the reconciled entity counts from
  step 3.

## 7. CI and review

```bash
gh pr checks <number> --watch --fail-fast
```

Run it with the Bash timeout at 600000 and repeat it until every check has finished. Fix a failed check, push, and watch
again.

Then read the review state:

```bash
gh pr view <number> --json reviewDecision,reviews,comments
```

Load `addressing-pr-review-comments` for any unresolved thread, and watch the checks again after each push.

## 8. Merge and clean up

```bash
gh pr merge <number> --squash
git push origin --delete build-<id> || true
git -C "<main>" fetch origin
```

When `git -C "<main>" branch --show-current` prints `master`, fast-forward the main checkout. Uncommitted changes there
are no obstacle, because git refuses the merge and changes nothing when one overlaps:

```bash
git -C "<main>" merge --ff-only origin/master
```

After a successful fast-forward, republish the codex MCP server from this worktree, so the binary has merged code alone.
The script publishes to the folder of the user-scope `fellowship-codex` server's binary:

```bash
pwsh -File deploy/mcp/publish.ps1
```

When the main checkout is on another branch or git refuses the merge, skip the publish, give the reason in the final
message, and continue with the worktree removal.

A running server loads `output/export-<id>/` within 30 seconds of the fast-forward. A server started after the publish
reads it with the binary built against its documents.

The worktree removal is the last command, because it deletes the session's working directory:

```bash
cd "<main>" && wt remove -D build-<id>
```

## 9. Blocked

A blocker is one of these failures, after steps 3, 5 and 7 cannot fix it:

- mappings that stay short
- a regression from step 3 without a found cause
- a failing test or CI check, other than the `not in the build` check

Commit the work done, push it, and open the PR as a draft, or convert the open PR with `gh pr ready <number> --undo`. Add a
`## Blocked` section to the body with the failing command, its error, and each fix tried. Stop there. The worktree stays for
the next run or for a person.
