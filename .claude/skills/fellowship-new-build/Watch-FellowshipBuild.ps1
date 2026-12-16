param(
    [switch]$DryRun,
    [string]$Repo,
    [string]$Install = $env:FELLOWSHIP_INSTALL,
    [int]$DownloadTimeoutMinutes = 360,
    [int]$StallMinutes = 15
)

$ErrorActionPreference = 'Stop'
$logDir = Join-Path $env:LOCALAPPDATA 'FellowshipBuildWatch'
New-Item -ItemType Directory -Force $logDir | Out-Null
$log = Join-Path $logDir ('{0:yyyy-MM-dd_HHmmss}.log' -f (Get-Date))

function Write-Log([string]$Message) {
    $line = '{0:HH:mm:ss} {1}' -f (Get-Date), $Message
    Add-Content -LiteralPath $log -Value $line
    Write-Host $line
}

function Find-Repo {
    $gitDir = & git -C $PSScriptRoot rev-parse --path-format=absolute --git-common-dir 2>$null
    if ($LASTEXITCODE -ne 0) { throw "$PSScriptRoot is outside a git checkout. Pass -Repo with the checkout's folder." }
    Split-Path $gitDir
}

function Find-Install {
    $roots = @(
        (Get-ItemProperty 'HKCU:\Software\Valve\Steam' -ErrorAction SilentlyContinue).SteamPath
        (Get-ItemProperty 'HKLM:\SOFTWARE\WOW6432Node\Valve\Steam' -ErrorAction SilentlyContinue).InstallPath
    ) | Where-Object { $_ }
    foreach ($root in $roots) {
        $libraries = @($root)
        $folders = Join-Path $root 'steamapps\libraryfolders.vdf'
        if (Test-Path -LiteralPath $folders) {
            $libraries += [regex]::Matches((Get-Content -LiteralPath $folders -Raw), '"path"\s+"([^"]*)"') |
                ForEach-Object { $_.Groups[1].Value.Replace('\\', '\') }
        }
        foreach ($library in $libraries) {
            $steamapps = [IO.Path]::Combine($library, 'steamapps')
            if (-not (Test-Path -LiteralPath $steamapps)) { continue }
            foreach ($file in Get-ChildItem -LiteralPath $steamapps -Filter 'appmanifest_*.acf') {
                if ((Get-Content -LiteralPath $file.FullName -Raw) -notmatch '"installdir"\s+"Fellowship"') { continue }
                $game = [IO.Path]::Combine($steamapps, 'common', 'Fellowship')
                if (Test-Path -LiteralPath $game) { return [IO.Path]::GetFullPath($game) }
            }
        }
    }
    throw 'No Steam library has Fellowship installed. Set FELLOWSHIP_INSTALL or pass -Install with the game''s install folder.'
}

function Read-Manifest {
    $library = Split-Path (Split-Path $Install)
    $installDir = Split-Path $Install -Leaf
    foreach ($file in Get-ChildItem -LiteralPath $library -Filter 'appmanifest_*.acf') {
        $text = Get-Content -LiteralPath $file.FullName -Raw
        if ($text -notmatch '"installdir"\s+"([^"]+)"' -or $Matches[1] -ne $installDir) { continue }
        $values = [ordered]@{}
        foreach ($key in 'appid', 'buildid', 'TargetBuildID', 'StateFlags', 'BytesToDownload', 'BytesDownloaded', 'BytesToStage', 'BytesStaged') {
            $values[$key] = if ($text -match "`"$key`"\s+`"(\d+)`"") { [long]$Matches[1] } else { 0L }
        }
        return [pscustomobject]$values
    }
    throw "No appmanifest in $library declares installdir $installDir."
}

function Test-Pending($m) {
    ($m.TargetBuildID -ne 0 -and $m.TargetBuildID -ne $m.buildid) -or
    $m.StateFlags -ne 4 -or
    $m.BytesDownloaded -lt $m.BytesToDownload -or
    $m.BytesStaged -lt $m.BytesToStage
}

function Format-Manifest($m) {
    "build $($m.buildid) target $($m.TargetBuildID) flags $($m.StateFlags) downloaded $($m.BytesDownloaded)/$($m.BytesToDownload) staged $($m.BytesStaged)/$($m.BytesToStage)"
}

function Invoke-Git {
    $output = & git -C $Repo @args 2>&1
    if ($LASTEXITCODE -ne 0) { throw "git $($args -join ' ') failed: $output" }
    $output
}

try {
    $missing = 'claude', 'wt', 'gh', 'git', 'jq', 'dotnet' | Where-Object { -not (Get-Command $_ -ErrorAction SilentlyContinue) }
    if ($missing) { throw "Not on PATH: $($missing -join ', ')." }

    if (-not $Repo) { $Repo = Find-Repo }
    if (-not $Install) { $Install = Find-Install }
    Write-Log "Checkout: $Repo. Install: $Install."

    if (-not (Get-Process steam -ErrorAction SilentlyContinue)) {
        $steam = (Get-ItemProperty 'HKCU:\Software\Valve\Steam').SteamExe
        Write-Log "Steam is not running. Starting $steam."
        if (-not $DryRun) {
            Start-Process $steam -ArgumentList '-silent'
            Start-Sleep -Seconds 120
        }
    }

    $manifest = Read-Manifest
    Write-Log "Appmanifest: $(Format-Manifest $manifest)"

    if (Test-Pending $manifest) {
        if ($DryRun) {
            Write-Log 'Dry run: a Steam update is pending. A live run waits for it and starts a validate if it stalls.'
        }
        else {
            $deadline = (Get-Date).AddMinutes($DownloadTimeoutMinutes)
            $lastProgress = Get-Date
            $lastBytes = $manifest.BytesDownloaded + $manifest.BytesStaged
            $validated = $false
            while (Test-Pending $manifest) {
                if ((Get-Date) -gt $deadline) { throw "The Steam update did not finish within $DownloadTimeoutMinutes minutes. $(Format-Manifest $manifest)" }
                if (-not $validated -and ((Get-Date) - $lastProgress).TotalMinutes -ge $StallMinutes) {
                    Write-Log "No download progress in $StallMinutes minutes. Starting steam://validate/$($manifest.appid)."
                    Start-Process "steam://validate/$($manifest.appid)"
                    $validated = $true
                }
                Start-Sleep -Seconds 60
                $manifest = Read-Manifest
                $bytes = $manifest.BytesDownloaded + $manifest.BytesStaged
                if ($bytes -ne $lastBytes) { $lastBytes = $bytes; $lastProgress = Get-Date }
            }
            Write-Log "Steam update finished: $(Format-Manifest $manifest)"
        }
    }

    $build = $manifest.buildid
    Invoke-Git fetch origin --prune | Out-Null

    $exported = Invoke-Git ls-tree --name-only origin/master output/ |
        Where-Object { $_ -match '^output/export-(\d+)$' } |
        ForEach-Object { [long]($_ -replace '^output/export-', '') } |
        Where-Object {
            & git -C $Repo cat-file -e "origin/master:output/export-$_/entities.jsonl" 2>$null
            $hasEntities = $LASTEXITCODE -eq 0
            & git -C $Repo cat-file -e "origin/master:output/export-$_/settings.json" 2>$null
            $hasEntities -and $LASTEXITCODE -eq 0
        } |
        Sort-Object | Select-Object -Last 1
    Write-Log "Highest export on origin/master: $exported. Installed build: $build."

    $branch = (Invoke-Git branch --show-current) -join ''
    $dirty = Invoke-Git status --porcelain
    if ($branch -ne 'master') {
        Write-Log "The main checkout is on '$branch'. It stays as it is, and the worktree branches from origin/master."
    }
    elseif ($DryRun) {
        Write-Log "Dry run: the main checkout is on master with $(@($dirty).Count) changed paths. A live run fast-forwards it unless a changed path overlaps."
    }
    else {
        try {
            Invoke-Git merge --ff-only origin/master | Out-Null
            Write-Log 'The main checkout is at origin/master.'
        }
        catch { Write-Log "The main checkout stays as it is: $($_.Exception.Message)" }
    }

    if ($build -le $exported) {
        Write-Log "Build $build already has an export on master."
        return
    }

    $unchanged = Join-Path $logDir 'unchanged-builds.txt'
    if ((Test-Path -LiteralPath $unchanged) -and (Get-Content -LiteralPath $unchanged) -contains "$build") {
        Write-Log "Build $build has an empty patch against build $exported. It is no new build."
        return
    }

    $name = "build-$build"
    $repoSlug = (Invoke-Git remote get-url origin) -replace '^https://github\.com/|^git@github\.com:|\.git$', ''
    $merged = gh pr list --repo $repoSlug --head $name --state merged --json number --jq 'length'
    if ($LASTEXITCODE -ne 0) { throw "gh pr list for $name failed." }
    if ([int]$merged -gt 0) {
        Write-Log "A merged PR for $name exists. The export is on master after the next fetch."
        return
    }

    $held = gh pr list --repo $repoSlug --head $name --state all --json state,body --jq '[.[] | select(.state == "CLOSED" or (.state == "OPEN" and (.body | contains("## Held"))))] | length'
    if ($LASTEXITCODE -ne 0) { throw "gh pr list for $name failed." }
    if ([int]$held -gt 0) {
        Write-Log "The PR for $name is held or closed. A person merges or closes a held PR."
        return
    }

    $worktree = (Invoke-Git worktree list --porcelain) -join "`n" -split "`n`n" |
        Where-Object { $_ -match "(?m)^branch refs/heads/$([regex]::Escape($name))$" } |
        ForEach-Object { if ($_ -match '(?m)^worktree (.+)$') { $Matches[1] } } |
        Select-Object -First 1

    if ($DryRun) {
        $where = if ($worktree) { "resumes in $worktree" } else { "creates worktree $name from origin/master" }
        Write-Log "Dry run: build $build is new. A live run $where and launches /fellowship-new-build $build."
        return
    }

    if (-not $worktree) {
        Push-Location $Repo
        try {
            & git show-ref --quiet "refs/heads/$name"
            $local = $LASTEXITCODE -eq 0
            & git show-ref --quiet "refs/remotes/origin/$name"
            $remote = $LASTEXITCODE -eq 0
            $switch = if ($local -or $remote) { @('switch', $name) } else { @('switch', '--create', $name, '--base', 'origin/master') }
            $json = & wt @switch --no-cd --yes --format json
            if ($LASTEXITCODE -ne 0) { throw "wt $($switch -join ' ') failed." }
            $worktree = ($json | ConvertFrom-Json).path
        }
        finally { Pop-Location }
        Write-Log "Worktree $name is at $worktree."
    }

    Push-Location $worktree
    try {
        Write-Log "Launching Claude for build $build."
        & claude -p "/fellowship-new-build $build" `
            --permission-mode auto `
            --allowedTools 'Bash(git *)' 'Bash(gh *)' 'Bash(dotnet *)' 'Bash(wt *)' 'Bash(jq *)' 'Read' 'Edit' 'Write' 'Glob' 'Grep' 'Skill' `
            --output-format stream-json --verbose *>> $log
        $code = $LASTEXITCODE
        Write-Log "Claude exited with code $code."
    }
    finally { Pop-Location }

    if ($code -eq 0) {
        $prs = gh pr list --repo $repoSlug --head $name --state all --json number --jq 'length'
        if ($LASTEXITCODE -ne 0) { throw "gh pr list for $name failed." }
        if ([int]$prs -eq 0) {
            Add-Content -LiteralPath $unchanged -Value "$build"
            Write-Log "Build $build has an empty patch against build $exported and no PR. It is recorded in $unchanged."
        }
    }
    exit $code
}
catch {
    Write-Log "Failed: $($_.Exception.Message)"
    exit 1
}
