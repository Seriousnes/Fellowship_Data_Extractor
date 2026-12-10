#!/usr/bin/env bash
# Keeps a session that changed extraction from ending its turn while tools/check-not-in-the-build.cs fails.
# .claude/settings.json names the events. test.sh beside this file has a case for each behavior.
#
#   before  PreToolUse on Edit, Write, Bash and PowerShell: the start time of the call
#   after   PostToolUse on the same tools, and a Bash or PowerShell call that failed: a mark for a watched change
#   failed  PostToolUseFailure
#   ask     PreToolUse on AskUserQuestion: denied while the last stop was blocked and the check still fails
#   stop    Stop: runs the check for each checkout the session marked
#
# State is under <git common dir>/extraction-gate:
#   calls/<session>~<call>            the checkouts a call in progress can change, empty after it
#   last/<session>                    the end time of the session's last call
#   claims/<path>                     the session whose Edit or Write last named the path
#   sessions/<session>/<checkout>/    a mark: top, mark, and extractor for a change to the extractor's source
#   sessions/<session>/pending~<call> a background command that can write watched files
#
# The common path runs on bash builtins, because each process start costs 50 ms on Windows.

LC_ALL=C
WATCHED=(src/FellowshipExtractor src/Fellowship.SDK src/Fellowship.Codex mappings)
CHECK=tools/check-not-in-the-build.cs
LIMIT=1140

FIND=/usr/bin/find
[[ -x $FIND ]] || FIND=find

# --- output -----------------------------------------------------------------------------------------------------------

quote() { # REPLY = $1 as JSON string content
    REPLY=${1//\\/\\\\}
    REPLY=${REPLY//\"/\\\"}
    REPLY=${REPLY//$'\r'/}
    REPLY=${REPLY//$'\n'/\\n}
    REPLY=${REPLY//$'\t'/\\t}
    REPLY=${REPLY//[$'\001'-$'\037']/}
}

allow() { # allow the stop, with a message
    quote "Extraction gate: $1"
    printf '{"systemMessage":"%s"}\n' "$REPLY"
    exit 0
}

block() {
    quote "$1"
    printf '{"decision":"block","reason":"%s"}\n' "$REPLY"
    exit 0
}

deny() {
    quote "$1"
    printf '{"hookSpecificOutput":{"hookEventName":"PreToolUse","permissionDecision":"deny","permissionDecisionReason":"%s"}}\n' "$REPLY"
    exit 0
}

# --- input ------------------------------------------------------------------------------------------------------------

field() { # REPLY = the raw JSON string under the first key named $1
    REPLY=
    [[ $input == *"\"$1\":\""* ]] || return 1
    local rest=${input#*"\"$1\":\""}
    rest=${rest:0:8000}
    local text='^(([^"\\]|\\.)*)'
    [[ $rest =~ $text ]] && REPLY=${BASH_REMATCH[1]}
}

path() { # REPLY = $1, a raw JSON path, with forward slashes and an upper-case drive
    REPLY=${1//\\\\//}
    REPLY=${REPLY//\\//}
    [[ $OSTYPE == msys* && $REPLY =~ ^/([A-Za-z])(/.*)?$ ]] && REPLY=${BASH_REMATCH[1]}:${BASH_REMATCH[2]}
    [[ $REPLY =~ ^[a-z]: ]] && REPLY=${REPLY^}
    [[ $REPLY == ?*/ ]] && REPLY=${REPLY%/}
}

name() { # REPLY = $1 as a file name
    REPLY=${1//[^A-Za-z0-9.-]/_}
    REPLY=${REPLY,,}
    ((${#REPLY} <= 200)) || REPLY=${REPLY: -200}
}

read_input() { # input, sid, cwd, tool, call
    # A short input is read without a process start. /dev/stdin does not open on the pipe Claude Code gives on Windows.
    IFS= read -r -d '' -n 3000 input
    ((${#input} < 3000)) || input+=$(cat)
    if ! field session_id; then
        input=$(jq -c . 2>/dev/null <<<"$input")
        field session_id || return 1
    fi
    name "$REPLY"; sid=$REPLY
    field cwd; path "$REPLY"; cwd=$REPLY
    field tool_name; tool=$REPLY
    field tool_use_id; name "${REPLY:-call}"; call=$REPLY
    cmd=
    [[ $tool == Bash || $tool == PowerShell ]] && { field command; cmd=$REPLY; }
    [[ -n $cwd ]]
}

# --- checkout ---------------------------------------------------------------------------------------------------------

checkout() { # top and common of the checkout that contains $1, 1 outside a git checkout
    local at=$1 line
    until [[ -e $at/.git ]]; do
        [[ $at == */* ]] || return 1
        at=${at%/*}
    done
    top=$at
    common=$at/.git
    if [[ -f $at/.git ]]; then
        read -r line <"$at/.git"
        line=${line%$'\r'}
        path "${line#gitdir: }"; common=$REPLY
        [[ $common == /* || $common == ?:/* ]] || common=$top/$common
        if [[ -f $common/commondir ]]; then
            read -r line <"$common/commondir"
            line=${line%$'\r'}
            case $line in
                ../..) common=${common%/*/*} ;;
                /* | ?:*) path "$line"; common=$REPLY ;;
                *) common=$common/$line ;;
            esac
        fi
    fi
    state=$common/extraction-gate
    [[ -d $top/src/FellowshipExtractor ]]
}

off() { [[ $EXTRACTION_GATE == off ]]; } # set by the user before starting Claude Code

watched() { # $1, relative to a checkout, is a watched path
    local each found=1
    shopt -s nocasematch
    for each in "${WATCHED[@]}"; do [[ $1 == "$each"/* ]] && found=0; done
    [[ $1 == output/export-*/* ]] && found=0
    shopt -u nocasematch
    return $found
}

edited_file() { # file, top and rel of a watched Edit or Write
    field file_path || field notebook_path || return 1
    path "$REPLY"; file=$REPLY
    case ${file,,} in
        *src/fellowship* | *output/export-* | *mappings/*) ;;
        *) return 1 ;;
    esac
    [[ $file == /* || $file == ?:/* ]] || file=$cwd/$file
    checkout "${file%/*}" || return 1
    rel=${file#"$top"/}
    watched "$rel"
}

# --- marks ------------------------------------------------------------------------------------------------------------

mark() { # mark checkout $1 for the session. $2 is a changed extractor source file, or empty
    name "$1"
    local dir=$state/sessions/$sid/$REPLY
    [[ -d $dir ]] || mkdir -p "$dir" || return
    printf '%s\n' "$1" >"$dir/top"
    : >"$dir/mark"
    [[ -n $2 ]] || return
    if [[ $2 == now ]]; then
        : >"$dir/extractor"
    elif [[ ! $dir/extractor -nt $1/$2 ]]; then
        touch -r "$1/$2" "$dir/extractor"
    fi
}

extractor_source() { [[ $1 == src/FellowshipExtractor/* && $1 != *.md ]]; }

claim() { name "$top/$rel"; printf '%s\n' "$sid" >"$state/claims/$REPLY"; }

begin_call() {
    [[ -d $state/claims && -d $state/calls && -d $state/last ]] ||
        mkdir -p "$state/claims" "$state/calls" "$state/last" "$state/sessions" || exit 0
    stamp=$state/calls/$sid~$call
}

named_checkouts() { # the other checkouts of the repository that the command names
    local line other
    for line in "$common"/worktrees/*/gitdir "${common%/.git}/.git"; do
        [[ -e $line ]] || continue
        if [[ -f $line && $line == */gitdir ]]; then
            read -r other <"$line"
            path "${other%$'\r'}"; other=${REPLY%/.git}
        else
            other=${line%/.git}
        fi
        [[ $other == "$top" || ! -d $other/src ]] && continue
        [[ $cmd == *"${other##*/}" || $cmd == *"${other##*/}"[!A-Za-z0-9._-]* ]] && printf '%s\n' "$other"
    done
}

reads() { # the command plainly reads
    local reader='^(cd [^;&|<>$`()]+ && )?(ls|cat|head|tail|wc|grep|rg|pwd|echo|stat|file|which|jq|Get-Content|Get-ChildItem|Select-String|Test-Path|git (status|log|show|blame|ls-files|rev-parse)|gh (pr|issue|run) (view|list|checks)|wt list)( [^;&|<>$`()]*)?$'
    [[ $cmd =~ $reader && $cmd != *'\n'* && $cmd != *--output* ]]
}

before() {
    if [[ -z $cmd ]]; then
        edited_file || exit 0
        off && exit 0
        begin_call
        claim
        printf '%s\n' "$top" >"$stamp"
    else
        reads && exit 0
        checkout "$cwd" || exit 0
        off && exit 0
        begin_call
        { printf '%s\n' "$top"; named_checkouts; } >"$stamp"
    fi
}

moves_commits() { # the command takes its files from a commit
    local git='(^|[^A-Za-z])git( -[cC] [^ ]+)* (checkout|switch|merge|pull|reset|restore|rebase|cherry-pick|revert)'
    local wt='(^|[^A-Za-z])wt (merge|switch)'
    [[ $cmd =~ $git || $cmd =~ $wt ]]
}

writes() { # the command plainly writes watched files
    local verb='(^|[^A-Za-z-])(tee|cp|mv|rm|patch|Set-Content|Add-Content|Out-File|Copy-Item|Move-Item|Remove-Item|New-Item|WriteAllText)[^A-Za-z-]'
    local inplace='(^|[^A-Za-z-])(sed|perl)( -[A-Za-z]+)* -[A-Za-z]*i'
    local where='src[/\\]+Fellowship|output[/\\]+export|mappings[/\\]'
    local into='>[> ]*[^ &|;]*(src[/\\]+Fellowship|output[/\\]+export|mappings[/\\])'
    local export='dotnet run[^|;&]*FellowshipExtractor([^.]|$)|FellowshipExtractor\.(exe|dll)|dotnet format'
    local git='(^|[^A-Za-z])git (apply|am|mv|rm|clean)'
    local folder='^(src/Fellowship|output|mappings)'
    moves_commits && return 0
    [[ $cmd =~ $export || $cmd =~ $git || $cmd =~ $into ]] && return 0
    [[ ($cmd =~ $verb || $cmd =~ $inplace) && ($cmd =~ $where || ${cwd#"$top"/} =~ $folder) ]]
}

overlapped() { # another session ran a tool in this repository during the call
    local each
    for each in "$state"/calls/*; do [[ -s $each && ${each##*/} != "$sid"~* ]] && return 0; done
    for each in "$state"/last/*; do [[ ${each##*/} != "$sid" && $each -nt $stamp ]] && return 0; done
    return 1
}

mark_changes() { # mark checkout $1 for the watched files changed since $stamp
    local at=$1 kind each owner ignored files=() folders=() changed=
    cd "$at" 2>/dev/null || return
    while IFS=$'\t' read -r kind each; do
        if [[ $kind == d ]]; then folders+=("$each"); else files+=("$each"); fi
    done < <("$FIND" "${WATCHED[@]}" output/export-* \( -name bin -o -name obj \) -prune \
        -o -newer "$stamp" -printf '%y\t%p\n' 2>/dev/null)

    # A folder changes with a deletion inside it, and a build changes folders as well.
    if ((${#folders[@]})); then
        while IFS= read -r each; do
            for kind in "${folders[@]}"; do [[ ${each%/*} == "$kind" ]] && files+=("$each"); done
        done < <(git diff --name-only --diff-filter=D HEAD -- "${folders[@]}" 2>/dev/null)
    fi
    ((${#files[@]})) || return

    ((background)) || ! overlapped || writes || return
    ignored=$'\n'$(printf '%s\n' "${files[@]}" | git check-ignore --stdin 2>/dev/null)$'\n'

    for each in "${files[@]}"; do
        [[ $ignored == *$'\n'"$each"$'\n'* ]] && continue
        # A background export is credited with its output alone.
        ((background)) && [[ $cmd =~ dotnet\ run && $each == src/* && $each != src/Fellowship.SDK/settings.json ]] && continue
        name "$at/$each"
        if [[ $state/claims/$REPLY -nt $stamp ]]; then
            read -r owner <"$state/claims/$REPLY"
            [[ $owner == "$sid" ]] || continue
        fi
        changed=1
        if extractor_source "$each" && ! moves_commits; then
            [[ -e $each ]] || each=${each%/*}
            mark "$at" "$each"
        fi
    done
    [[ -n $changed ]] && mark "$at"
}

after() {
    background=0
    if [[ -z $cmd ]]; then
        edited_file || exit 0
        off && exit 0
        begin_call
        if [[ $mode == after ]]; then
            claim
            if extractor_source "$rel"; then mark "$top" now; else mark "$top"; fi
        fi
        : >"$state/last/$sid"
        : >"$stamp"
        return
    fi

    checkout "$cwd" || exit 0
    stamp=$state/calls/$sid~$call
    # The command can leave the session's folder in another checkout of the same repository.
    [[ -s $stamp ]] || exit 0
    local each tops
    : >"$state/last/$sid"
    mapfile -t tops <"$stamp"
    off && exit 0
    for each in "${tops[@]}"; do mark_changes "$each"; done

    if [[ $input == *'"run_in_background":true'* || $input == *'"backgroundTaskId":"'* ]] && writes; then
        [[ -d $state/sessions/$sid ]] || mkdir -p "$state/sessions/$sid"
        { printf '%s\n' "$cmd"; printf '%s\n' "${tops[@]}"; } >"$stamp.pending"
        touch -r "$stamp" "$stamp.pending"
        mv -f "$stamp.pending" "$state/sessions/$sid/pending~$call"
    fi
    : >"$stamp"
}

pending() { # mark the checkouts that the session's background commands changed
    local each tops
    background=1
    for each in "$state/sessions/$sid"/pending~*; do
        [[ -f $each ]] || continue
        mapfile -t tops <"$each"
        stamp=$each
        cmd=${tops[0]}
        for at in "${tops[@]:1}"; do mark_changes "$at"; done
        ((shells)) || rm -f "$each"
    done
}

# --- the check --------------------------------------------------------------------------------------------------------

game_installed() {
    local roots=() libraries each line
    if [[ -n $FELLOWSHIP_INSTALL ]]; then [[ -d $FELLOWSHIP_INSTALL ]]; return; fi
    if [[ $OSTYPE == msys* ]]; then
        line=$(reg.exe query 'HKCU\Software\Valve\Steam' //v SteamPath 2>/dev/null)
        line=${line//$'\r'/}
        [[ $line == *REG_SZ* ]] && { line=${line##*REG_SZ}; line=${line%%$'\n'*}; roots+=("${line#"${line%%[! ]*}"}"); }
        roots+=("$PROGRAMFILES/Steam" "${PROGRAMFILES} (x86)/Steam")
    else
        roots+=("$HOME/.steam/steam" "$HOME/.local/share/Steam" "$HOME/Library/Application Support/Steam")
    fi
    libraries=("${roots[@]}")
    for each in "${roots[@]}"; do
        [[ -f $each/steamapps/libraryfolders.vdf ]] || continue
        while IFS= read -r line; do
            [[ $line =~ \"path\"[[:space:]]+\"([^\"]*)\" ]] && { path "${BASH_REMATCH[1]}"; libraries+=("$REPLY"); }
        done <"$each/steamapps/libraryfolders.vdf"
    done
    for each in "${libraries[@]}"; do
        [[ -d $each/steamapps/common/Fellowship ]] &&
            grep -qiE '"installdir"[[:space:]]+"Fellowship"' "$each"/steamapps/appmanifest_*.acf 2>/dev/null && return 0
    done
    return 1
}

stale_export() { # the session changed the extractor and no export has run since
    local each
    [[ -f $1/extractor ]] || return 1
    for each in "$2"/output/export-*/entities.jsonl; do [[ $each -nt $1/extractor ]] && return 1; done
    game_installed
}

run_check() { # exit and text of the check in checkout $1
    local errors=$2/stderr left=$((LIMIT - SECONDS))
    ((left > 5)) || left=5
    text=$(cd "$1" && timeout -k 5 "$left" dotnet run "$CHECK" </dev/null 2>"$errors")
    exit=$?
    text=${text//$'\r'/}
    case $exit in
        0) ;;
        1) [[ $'\n'$text == *$'\nFAIL:'* ]] || exit=2 ;; # dotnet run exits 1 as well when the script does not compile
        124 | 137) exit=2; text+="The check was stopped after $left seconds." ;;
        *) exit=2 ;;
    esac
    if ((exit == 2)); then text+=$'\n'$(tail -n 15 "$errors" 2>/dev/null); fi
    if ((${#text} > 6500)); then
        text=${text:0:6500}
        text=${text%$'\n'*}$'\n[The list is longer. The rerun command prints all of it.]'
    fi
}

evaluate() { # failures, broken and notes over every checkout the session marked. A pass clears the mark.
    local dir at here
    failures= broken= notes=
    for dir in "$state/sessions/$sid"/*/; do
        dir=${dir%/}
        [[ -f $dir/top ]] || continue
        read -r at <"$dir/top"
        if [[ ! -d $at/src ]]; then rm -rf "$dir"; continue; fi
        if [[ ! -f $at/$CHECK ]]; then
            notes+="$at has no $CHECK, so its extraction changes are unchecked. "
            rm -rf "$dir"
            continue
        fi
        here="cd \"$at\" && "
        if stale_export "$dir" "$at"; then
            failures+="The extractor's source changed in this session and no export has run since. Re-run the export:
  ${here}dotnet run --project src/FellowshipExtractor
"
            continue
        fi
        : >"$dir/started"
        run_check "$at" "$dir"
        case $exit in
            0) [[ $dir/mark -nt $dir/started ]] || rm -rf "$dir" ;;
            1) failures+="$text
Rerun: ${here}dotnet run $CHECK
Run \`dotnet run tools/trace.cs -- <type> <id>\` for each entity listed.
" ;;
            *) broken+="$text
Rerun: ${here}dotnet run $CHECK
" ;;
        esac
    done
}

ORDER='Fix this now, without asking the user. The turn ends when the check passes.'

forget() { # remove the calls of a session that has none in progress
    [[ $input == *'"background_tasks":[]'* ]] && compgen -G "$state/calls/$sid~*" >/dev/null && rm -f "$state/calls/$sid"~*
}

stop() {
    local session count=0
    if ! read_input; then allow 'the hook could not read its input, so this turn ended unchecked.'; fi
    top=
    checkout "$cwd" && forget
    if [[ -z $top || ! -d $state/sessions/$sid ]]; then
        path "$CLAUDE_PROJECT_DIR"
        if [[ -n $REPLY ]] && checkout "$REPLY"; then :
        elif [[ -z $top ]]; then allow "$cwd is in no git checkout, so this turn ended unchecked."
        else exit 0; fi
    fi
    off && exit 0
    prune
    session=$state/sessions/$sid
    [[ -d $session ]] || exit 0

    command -v jq >/dev/null || allow 'jq is absent, so this turn ended unchecked.'
    command -v dotnet >/dev/null || allow 'dotnet is absent, so this turn ended unchecked.'
    local work
    work=$(jq -j '
        [.background_tasks[]? | select((.status // "running") | test("^(running|pending|queued|started|in_progress)$"; "i"))]
        | map((.type // "") as $type | ((.command // .description // "") | tostring) as $command
            | if ($type | test("agent|workflow"; "i")) then "gate"
              elif ($command | test("dotnet (test|run\\b.*FellowshipExtractor(?!\\.)|run\\b.*-not-in-the-build)|FellowshipExtractor\\.(exe|dll)")) then "gate"
              else "shell" end)
        | if any(. == "gate") then "gate" elif length > 0 then "shell" else "none" end' 2>/dev/null <<<"$input")
    case $work in
        gate) exit 0 ;;
        shell) shells=1 ;;
        none) shells=0 ;;
        *) allow 'the hook could not read the background tasks, so this turn ended unchecked.' ;;
    esac

    pending
    evaluate

    if [[ -n $failures ]]; then
        rm -f "$session/cannot-run"
        : >"$session/blocked"
        block "$failures${broken:+$'\n'$broken}
$ORDER"
    fi
    if [[ -n $broken ]]; then
        [[ -f $session/cannot-run ]] && read -r count <"$session/cannot-run"
        if [[ $count == [01] ]] && printf '%s\n' $((count + 1)) >"$session/cannot-run"; then
            : >"$session/blocked"
            block "The 'not in the build' check could not run.
$broken
$ORDER Another session's unfinished edit in this checkout can be the cause. Wait for that edit to build, and leave it alone."
        fi
        rm -f "$session/blocked"
        allow "the 'not in the build' check could not run, so this turn ended unchecked. ${notes}
$broken"
    fi
    rm -f "$session/cannot-run" "$session/blocked"
    [[ -z $notes ]] || allow "$notes"
    exit 0
}

ask() {
    read_input && checkout "$cwd" || exit 0
    off && exit 0
    [[ -f $state/sessions/$sid/blocked ]] || exit 0
    evaluate
    if [[ -z $failures$broken ]]; then
        rm -f "$state/sessions/$sid/blocked"
        exit 0
    fi
    deny "The extraction check fails, and the user is not to be asked about it.
$failures$broken
$ORDER"
}

prune() { # once a day
    local now last=0
    printf -v now '%(%s)T' -1
    [[ -f $state/pruned ]] && read -r last <"$state/pruned"
    [[ -d $state ]] && ((now - ${last:-0} > 86400)) || return
    printf '%s\n' "$now" >"$state/pruned"
    "$FIND" "$state/calls" "$state/claims" "$state/last" -type f -mmin +1440 -delete 2>/dev/null
    "$FIND" "$state/sessions" -mindepth 1 -maxdepth 1 -mtime +14 -exec rm -rf {} + 2>/dev/null
}

mode=$1
case $mode in
    before) read_input && before ;;
    after | failed) read_input && after ;;
    ask) ask ;;
    stop) stop ;;
esac
exit 0
