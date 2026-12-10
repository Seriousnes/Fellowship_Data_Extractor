param(
    [string]$Destination
)

$ErrorActionPreference = 'Stop'

if (-not $Destination) {
    $config = Join-Path ($env:CLAUDE_CONFIG_DIR ? $env:CLAUDE_CONFIG_DIR : $HOME) '.claude.json'
    $command = if (Test-Path -LiteralPath $config) {
        (Get-Content -LiteralPath $config -Raw | ConvertFrom-Json -AsHashtable)['mcpServers']?['fellowship-codex']?['command']
    }

    if (-not $command) {
        Write-Host "$config names no user-scope fellowship-codex server. Nothing to publish."
        exit 0
    }

    if (-not [IO.Path]::IsPathFullyQualified($command) -or [IO.Path]::GetFileNameWithoutExtension($command) -ne 'Fellowship.Codex.Mcp') {
        throw "The user-scope fellowship-codex server runs '$command', which is not a published Fellowship.Codex.Mcp binary. Pass -Destination."
    }

    $Destination = Split-Path $command
    Write-Host "Publishing to $Destination."
}

$repository = Resolve-Path (Join-Path $PSScriptRoot '../..')
$staging = Join-Path ([IO.Path]::GetTempPath()) "fellowship-codex-mcp-$PID"

dotnet publish (Join-Path $repository 'src/Fellowship.Codex.Mcp') -c Release -o $staging
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

New-Item -ItemType Directory -Force $Destination | Out-Null

Get-ChildItem $Destination -Recurse -File -Filter '*.replaced' | ForEach-Object {
    try { Remove-Item $_.FullName -Force -ErrorAction Stop } catch {}
}

$published = Get-ChildItem $staging -Recurse -File |
    ForEach-Object { [IO.Path]::GetRelativePath($staging, $_.FullName) }

foreach ($stale in Get-ChildItem $Destination -Recurse -File) {
    $relative = [IO.Path]::GetRelativePath($Destination, $stale.FullName)
    if ($stale.Name.EndsWith('.replaced') -or $published -contains $relative) { continue }

    try {
        Remove-Item $stale.FullName -Force -ErrorAction Stop
    }
    catch [IO.IOException] {
        Move-Item $stale.FullName "$($stale.FullName).$([guid]::NewGuid().ToString('N')).replaced" -Force
    }
}

Get-ChildItem $Destination -Recurse -Directory |
    Sort-Object { $_.FullName.Length } -Descending |
    Where-Object { -not (Get-ChildItem $_.FullName -Force) } |
    Remove-Item

foreach ($source in Get-ChildItem $staging -Recurse -File) {
    $target = Join-Path $Destination ([IO.Path]::GetRelativePath($staging, $source.FullName))
    New-Item -ItemType Directory -Force (Split-Path $target) | Out-Null

    try {
        Copy-Item $source.FullName $target -Force -ErrorAction Stop
    }
    catch [IO.IOException] {
        Move-Item $target "$target.$([guid]::NewGuid().ToString('N')).replaced" -Force
        Copy-Item $source.FullName $target -Force
    }
}

Remove-Item $staging -Recurse -Force
