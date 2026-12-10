#!/usr/bin/env bash
# Cases for extraction-gate.sh: bash .claude/hooks/test.sh
#
# Hook input is piped to the gate in a temporary repository. A stub named dotnet, first on the PATH, gives the exit code
# and text of the check. Exit 0 when every case is met.

gate=$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)/extraction-gate.sh
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
unset EXTRACTION_GATE CLAUDE_PROJECT_DIR

native() { if command -v cygpath >/dev/null; then cygpath -m "$1"; else printf '%s' "$1"; fi; }

work=$(native "$work")
repo=$work/repo
tree=$work/tree
export STUB=$work/stub
unixwork=$(cd "$work" && pwd)
export FELLOWSHIP_INSTALL=$work/game
missed=0 met=0

mkdir -p "$STUB" "$work/bin" "$work/game"
cat >"$work/bin/dotnet" <<'EOF'
#!/usr/bin/env bash
printf '%s\n' "$PWD" >>"$STUB/runs"
cat "$STUB/text"
exit "$(cat "$STUB/code")"
EOF
chmod +x "$work/bin/dotnet"
PATH=$unixwork/bin:$PATH

answer() { printf '%s\n' "$1" >"$STUB/code"; printf '%s\n' "$2" >"$STUB/text"; : >"$STUB/runs"; }
pass() { answer 0 'PASS: no new text.'; }
fail() { answer 1 $'FAIL: this checkout adds text.\n  /effect/1869 "by {value}"'; }
broken() { answer 2 'COULD NOT RUN: error CS1002'; }

fill() { # the files of a checkout
    mkdir -p "$1"/src/{FellowshipExtractor,FellowshipExtractor.Tests,Fellowship.SDK,Fellowship.Codex/Styles} \
        "$1"/{output/export-2,mappings,tools,docs}
    for each in src/FellowshipExtractor/A.cs src/FellowshipExtractor.Tests/T.cs src/Fellowship.SDK/B.cs \
        src/Fellowship.Codex/C.cs output/export-2/entities.jsonl mappings/m.usmap tools/check-not-in-the-build.cs docs/d.md; do
        echo a >"$1/$each"
    done
    printf '*.css\nbin/\n' >"$1/.gitignore"
}

fresh() { # a new repository, with a linked worktree made by hand
    rm -rf "$repo" "$tree"
    fill "$repo"
    git -C "$repo" init -q
    git -C "$repo" -c core.autocrlf=false add -A
    git -C "$repo" -c user.name=t -c user.email=t@t commit -qm a 2>/dev/null
    mkdir -p "$repo/.git/worktrees/tree"
    fill "$tree"
    printf 'gitdir: %s\n' "$repo/.git/worktrees/tree" >"$tree/.git"
    printf '%s\n' "$tree/.git" >"$repo/.git/worktrees/tree/gitdir"
    printf '../..\n' >"$repo/.git/worktrees/tree/commondir"
    cp "$repo/.git/HEAD" "$repo/.git/index" "$repo/.git/worktrees/tree/"
    state=$repo/.git/extraction-gate
    pass
}

json() { # a hook input: json <session> <cwd> <tool> <tool input>
    local cwd=$2
    [[ $cwd == ?:* ]] && cwd=${cwd//\//\\}
    jq -cn --arg s "$1" --arg c "$cwd" --arg t "$3" --argjson i "$4" \
        '{session_id:$s,transcript_path:"x",cwd:$c,hook_event_name:"e",tool_name:$t,tool_input:$i,tool_response:{stdout:"\"cwd\":\"/no\""},tool_use_id:"t1"}'
}

run() { out=$(bash "$gate" "$1"); code=$?; }

edit() { # edit <session> <cwd> <file>
    local file=$3 input
    [[ $file == ?:* ]] && file=${file//\//\\}
    input=$(json "$1" "$2" Edit "$(jq -cn --arg f "$file" '{file_path:$f,old_string:"a",new_string:"\"cwd\":\"x\""}')")
    run before <<<"$input"
    [[ $file == ?:* || $file == /* ]] && echo b >>"$3"
    run after <<<"$input"
}

shell() { # shell <session> <cwd> <command> <the change, evaluated> [event] [tool]
    local input
    input=$(json "$1" "$2" "${6:-Bash}" "$(jq -cn --arg c "$3" '{command:$c}')")
    run before <<<"$input"
    sleep 0.03
    eval "$4"
    run "${5:-after}" <<<"$input"
}

stop() { run stop < <(jq -cn --arg s "$1" --arg c "${2:-$repo}" --argjson b "${3:-[]}" \
    '{session_id:$s,cwd:$c,hook_event_name:"Stop",stop_hook_active:true,background_tasks:$b}'); }

ask() { run ask <<<"$(json "$1" "$repo" AskUserQuestion '{}')"; }

is() { # is <case> <condition, evaluated>
    if eval "$2"; then met=$((met + 1)); else
        missed=$((missed + 1))
        printf 'MISS  %s\n      %s\n      code %s, output: %s\n' "$1" "$2" "$code" "$out"
    fi
}

marked() { compgen -G "$state/sessions/$1/*/mark" >/dev/null; }
blocked() { [[ $code == 0 && $(jq -r .decision <<<"$out" 2>/dev/null) == block ]]; }
silent() { [[ $code == 0 && -z $out ]]; }
message() { [[ $code == 0 && -n $(jq -r '.systemMessage // empty' <<<"$out" 2>/dev/null) && $out != *decision* ]]; }
denied() { [[ $code == 0 && $(jq -r .hookSpecificOutput.permissionDecision <<<"$out" 2>/dev/null) == deny ]]; }
ran() { [[ -s $STUB/runs ]]; }

# 1. Marks
fresh; fail
stop a;                                                     is 'an unmarked session stops, with no check' 'silent && ! ran'
edit a "$repo" "$repo/docs/d.md";                           is 'an edit outside the watched paths' '! marked a'
edit a "$repo" "$repo/src/FellowshipExtractor.Tests/T.cs";  is 'an edit in a sibling of a watched path' '! marked a'
for each in src/FellowshipExtractor/A.cs src/Fellowship.SDK/B.cs src/Fellowship.Codex/C.cs output/export-2/entities.jsonl mappings/m.usmap; do
    edit "e-${each//\//-}" "$repo" "$repo/$each";           is "an edit of $each" "marked e-${each//\//-}"
done
edit sub "$work" "$repo/src/Fellowship.SDK/B.cs";           is 'an edit by path from a folder outside the checkout' 'marked sub'
[[ $repo == ?:* ]] && { low=${repo,}; edit low "$low" "$low/src/Fellowship.SDK/B.cs"; is 'a lower-case drive' 'marked low && [[ $(cat "$state"/sessions/low/*/top) == "$repo" ]]'; }
input=$(json ef "$repo" Edit "$(jq -cn --arg f "$repo/src/Fellowship.SDK/B.cs" '{file_path:$f}')")
run before <<<"$input"; run failed <<<"$input";             is 'a failed edit' '! marked ef && [[ ! -s $state/calls/ef~t1 ]]'

fresh
shell b "$repo" 'ls | head' :;                                     is 'a command with no change' '! marked b && silent'
shell r "$repo" 'ls -la src' 'echo b >>"$repo/src/Fellowship.SDK/B.cs"'; is 'a command that reads' '! marked r && [[ ! -e $state/calls/r~t1 ]]'
shell b "$repo" 'x' 'echo b >>"$repo/docs/d.md"';           is 'a command with a change outside' '! marked b'
shell b "$repo" 'dotnet build' 'mkdir -p "$repo/src/Fellowship.SDK/bin"; echo b >"$repo/src/Fellowship.SDK/bin/x"; echo b >"$repo/src/Fellowship.Codex/Styles/a.css"'
is 'build output and ignored files' '! marked b'
shell b "$repo" 'x' 'echo b >>"$repo/src/Fellowship.SDK/B.cs"'; is 'a command with a watched change' 'marked b'
shell c "$repo/docs" 'x' 'echo b >>"$repo/src/Fellowship.SDK/B.cs"' failed; is 'a failed command with a watched change' 'marked c'
shell d "$repo" 'x' 'rm "$repo/src/Fellowship.SDK/B.cs"' after PowerShell; is 'a deletion by PowerShell' 'marked d'
shell f "$repo" "cd ../tree && x" 'echo b >>"$tree/src/Fellowship.SDK/B.cs"'; is 'a change in another checkout that the command names' 'marked f && [[ $(cat "$state"/sessions/f/*/top) == "$tree" ]]'
is 'no call is left in progress' '[[ -z $(cat "$state"/calls/*) ]]'

input=$(json n "$repo" Bash '{"command":"ls"}'); run before <<<"$input"; stop n
is 'a denied call is forgotten at the stop' '! compgen -G "$state/calls/n~*" >/dev/null'

# 2. Two sessions in one checkout
fresh; fail
shell q "$repo" 'grep x src/Fellowship.SDK 2>/dev/null' 'edit w "$repo" "$repo/src/Fellowship.SDK/B.cs"'
is 'a question session is unmarked by an edit during its call' '! marked q && marked w'
stop q; is 'the question session stops, with no check' 'silent && ! ran'
stop w; is 'the editing session is blocked' 'blocked && ran'
shell q "$repo" 'ls src/FellowshipExtractor | head' 'run before <<<"$(json w "$repo" Bash "{\"command\":\"sed -i x src/Fellowship.SDK/B.cs\"}")"; echo b >>"$repo/src/Fellowship.SDK/B.cs"'
is 'a question session is unmarked by a command in progress' '! marked q'
shell q "$repo" 'cat src/Fellowship.SDK/B.cs | head' 'shell w2 "$repo" "sed -i x src/Fellowship.SDK/B.cs" "echo b >>\"\$repo/src/Fellowship.SDK/B.cs\""'
is 'a question session is unmarked by a command inside its call' '! marked q && marked w2'
shell x "$repo" 'dotnet run --project src/FellowshipExtractor' 'shell q "$repo" "git status | head" "echo b >>\"\$repo/output/export-2/entities.jsonl\""'
is 'an export is marked through another session'"'"'s call' '! marked q && marked x'

# 3. Verdicts
fresh; pass; edit a "$repo" "$repo/src/Fellowship.SDK/B.cs"
stop a; is 'a pass clears the mark' 'silent && ran && ! marked a'
fail; edit a "$repo" "$repo/src/Fellowship.SDK/B.cs"
for each in 1 2 3 4 5; do stop a; done
is 'a failure blocks every time' 'blocked && marked a'
is 'the reason has the list, the rerun, the trace and the order' '[[ $out == *effect/1869* && $out == *"dotnet run tools/check-not-in-the-build.cs"* && $out == *"tools/trace.cs -- <type> <id>"* && $out == *"without asking the user"* ]]'
ask a; is 'a question is denied after a failure' 'denied'
ask z; is 'a question from another session' 'silent'
pass; ask a; is 'a question is allowed once the check passes' 'silent'
stop a; is 'the stop after it' 'silent'
fail; edit a "$repo" "$repo/src/Fellowship.SDK/B.cs"; ask a; is 'a question before any verdict' 'silent && ! ran'

fresh; broken; edit a "$repo" "$repo/src/Fellowship.SDK/B.cs"
stop a; is 'exit 2 blocks once' 'blocked && [[ $out == *CS1002* ]]'
stop a; is 'exit 2 blocks twice' 'blocked'
stop a; is 'exit 2 allows the third stop, with a message' 'message && marked a'
fail; stop a; is 'a failure after it blocks' 'blocked'
broken; stop a; is 'the count starts again' 'blocked'
answer 1 'error CS1002: ; expected'; rm "$state/sessions/a/cannot-run"
stop a; stop a; stop a; is 'exit 1 with no FAIL line counts as exit 2' 'message'
answer 1 "FAIL: $(for ((i = 0; i < 2000; i++)); do echo "line $i \"quoted\" \\ é"; done)"
stop a; is 'a long list is cut to valid JSON' 'blocked && ((${#out} < 10000))'

# 4. The export
fresh; pass; edit a "$repo" "$repo/src/FellowshipExtractor/A.cs"
stop a; is 'an extractor change with no export blocks' 'blocked && [[ $out == *"Re-run the export"* ]] && ! ran'
FELLOWSHIP_INSTALL=$work/none stop a; is 'no game install' 'silent && ran'
fresh; pass; edit a "$repo" "$repo/src/FellowshipExtractor/A.cs"; sleep 0.03; echo c >"$repo/output/export-2/entities.jsonl"
stop a; is 'an export after the change' 'silent && ran && ! marked a'
fresh; shell a "$repo" 'x' 'echo b >>"$repo/src/FellowshipExtractor/A.cs"; sleep 0.03; echo c >"$repo/output/export-2/entities.jsonl"'
stop a; is 'an export in the same command as the change' 'silent && ran'
fresh; shell a "$repo" 'x' 'echo b >>"$repo/src/FellowshipExtractor/A.cs"'
stop a; is 'an extractor change by a command' 'blocked && [[ $out == *"Re-run the export"* ]]'
fresh; shell a "$repo" 'git pull' 'echo c >"$repo/output/export-2/entities.jsonl"; sleep 0.03; echo b >>"$repo/src/FellowshipExtractor/A.cs"'
stop a; is 'a pull that brings the source and its export' 'silent && ran'
fresh; find "$repo" -exec touch -d 2020-01-01 {} +; edit a "$repo" "$repo/src/Fellowship.SDK/B.cs"
stop a; is 'a checkout with one modified time' 'silent && ran'

# 5. Background work
fresh; fail; edit a "$repo" "$repo/src/Fellowship.SDK/B.cs"
stop a "$repo" '[{"id":"1","type":"subagent","status":"running"}]';  is 'a running subagent' 'silent && ! ran'
stop a "$repo" '[{"id":"1","type":"workflow","status":"running"}]';  is 'a running workflow' 'silent && ! ran'
for each in 'dotnet run --project src/FellowshipExtractor' 'dotnet test src/FellowshipExtractor.slnx' 'dotnet run tools/check-not-in-the-build.cs'; do
    stop a "$repo" "[{\"id\":\"1\",\"type\":\"shell\",\"status\":\"running\",\"command\":\"$each\"}]"; is "a running $each" 'silent && ! ran'
done
stop a "$repo" '[{"id":"1","type":"shell","status":"running","command":"dotnet run --project src/Fellowship.Codex"}]'; is 'a running codex' 'blocked'
stop a "$repo" '[{"id":"1","type":"subagent","status":"completed"}]'; is 'a completed subagent' 'blocked'

fresh; fail
run before <<<"$(json a "$repo" Bash '{"command":"dotnet run --project src/FellowshipExtractor","run_in_background":true}')"
run after <<<"$(json a "$repo" Bash '{"command":"dotnet run --project src/FellowshipExtractor","run_in_background":true}')"
is 'a background export that has written nothing' '! marked a'
sleep 0.03; edit w "$repo" "$repo/src/Fellowship.SDK/B.cs"; stop a; is 'it leaves out another session'"'"'s edit' 'silent && ! ran'
fresh; fail
run before <<<"$(json a "$repo" Bash '{"command":"dotnet run --project src/FellowshipExtractor","run_in_background":true}')"
run after <<<"$(json a "$repo" Bash '{"command":"dotnet run --project src/FellowshipExtractor","run_in_background":true}')"
sleep 0.03; echo c >"$repo/output/export-2/entities.jsonl"
stop a; is 'a background export that has written' 'blocked'

# 7. Worktrees
fresh; fail; edit a "$tree" "$tree/src/Fellowship.SDK/B.cs"
stop a "$tree"; is 'a worktree' 'blocked && [[ $(cat "$STUB/runs") == */tree ]]'
stop a "$repo"; is 'a worktree marked from the main checkout' 'blocked && [[ $(cat "$STUB/runs") == */tree* ]]'
CLAUDE_PROJECT_DIR=$repo stop a "$work"; is 'a session that left the repository' 'blocked'
rm -rf "$tree"; stop a "$repo"; is 'a removed worktree' 'silent && ! marked a'

# 8. Anything unexpected
fresh; fail; edit a "$repo" "$repo/src/Fellowship.SDK/B.cs"
run stop <<<'{not json'; is 'malformed input' 'message'
run stop </dev/null;     is 'empty input' 'message'
run stop <<<"{\"session_id\":\"a\",\"cwd\":\"$repo\",\"background_tasks\":["; is 'truncated input' 'message'
run before <<<'{not json'; is 'malformed input before a call' 'silent'
run after <<<'{not json';  is 'malformed input after a call' 'silent'
run ask <<<'{not json';    is 'malformed input at a question' 'silent'
jq -n --arg c "$repo" '{session_id:"a",cwd:$c,background_tasks:[]}' >"$work/pretty"
run stop <"$work/pretty"; is 'indented input' 'blocked'
run stop <<<"$(jq -cn --arg c "$work" '{session_id:"a",cwd:$c}')"; is 'a folder in no checkout' 'message'
: >"$STUB/runs"; rm "$repo/tools/check-not-in-the-build.cs"; stop a; is 'a branch with no check script' 'message && ! ran'
stop a; is 'the stop after it' 'silent'
fresh; fail; edit a "$repo" "$repo/src/Fellowship.SDK/B.cs"
mkdir -p "$work/few"
for each in bash cat rm mkdir touch find tail timeout; do
    printf '#!/bin/bash\nexec %q "$@"\n' "$(command -v $each)" >"$work/few/$each"; chmod +x "$work/few/$each"
done
out=$(jq -cn --arg c "$repo" '{session_id:"a",cwd:$c}' | PATH=$unixwork/few /bin/bash "$gate" stop); code=$?
is 'no jq' 'message && [[ $out == *jq* ]]'
printf '#!/bin/bash\nexec %q "$@"\n' "$(command -v jq)" >"$work/few/jq"; chmod +x "$work/few/jq"
out=$(jq -cn --arg c "$repo" '{session_id:"a",cwd:$c}' | PATH=$unixwork/few /bin/bash "$gate" stop); code=$?
is 'no dotnet' 'message && [[ $out == *dotnet* ]]'
EXTRACTION_GATE=off stop a; is 'EXTRACTION_GATE=off' 'silent && ! ran'

# State of a past session
mkdir -p "$state/sessions/old" "$state/calls"; : >"$state/calls/old~1"
find "$state/sessions/old" "$state/calls/old~1" -exec touch -d 2020-01-01 {} +
rm -f "$state/pruned"; stop a; is 'old state is pruned' '[[ ! -e $state/sessions/old && ! -e $state/calls/old~1 && -d $state/sessions/a ]]'

printf '%s met, %s missed\n' "$met" "$missed"
((missed == 0))
