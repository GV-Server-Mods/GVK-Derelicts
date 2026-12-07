<#
.SYNOPSIS
Runs the Kharak scenarios that need the real game (setk live test), with setk-live.ini.

.DESCRIPTION
Takes over the screen while it runs: the game starts in a small window and comes forward for each shot. The scenarios take about
2 minutes of game time (D6 46 s, A8 20 s in the engine); the rest is the game starting and loading Kharak.
Build GVK_Derelicts in Release first: the run tests the deployed Mods\GVK_Derelicts.
The game compiles the test commands, so its script whitelist applies: this copies commands\*.cs, except the
engine-only MesTargets.cs and StoreBuy.cs (both use reflection), to out\live-commands, which setk-live.ini names.
Shots land in out\setk\<name>.png.

.EXAMPLE
pwsh tests\kharak\Test-Live.ps1
pwsh tests\kharak\Test-Live.ps1 turret-post-live
#>
param([string[]] $Scenarios = @('turret-post-live', 'convoy-contracts-live'))

$here = $PSScriptRoot
$commands = Join-Path $here 'out\live-commands'
if (Test-Path -LiteralPath $commands) { Remove-Item -LiteralPath $commands -Recurse -Force }
New-Item -ItemType Directory -Force $commands | Out-Null
[IO.File]::WriteAllText((Join-Path $here 'out\.gitignore'), "*`r`n")
Get-ChildItem -LiteralPath (Join-Path $here 'commands') -Filter *.cs |
    Where-Object Name -notin 'MesTargets.cs', 'StoreBuy.cs' |
    Copy-Item -Destination $commands

$env:SETK_CONFIG = Join-Path $here 'setk-live.ini'
Push-Location $here
try {
    setk live test @Scenarios
    $failed = $LASTEXITCODE
    # Stops the game, so the screen is free again, and takes the test code out of the copy
    setk live down
    # setk removes the copy only while it matches what it deployed, and the game writes a .sbcB5 cache beside each prefab it
    # spawns, so the copy is removed here: this exact folder only, never GVK_Derelicts itself
    $copy = Join-Path $env:APPDATA 'SpaceEngineers\Mods\LTGVK_Derelicts'
    if ((Split-Path -Leaf $copy) -eq 'LTGVK_Derelicts' -and (Test-Path -LiteralPath $copy -PathType Container)) {
        Remove-Item -LiteralPath $copy -Recurse -Force -Confirm:$false
    }
    exit $failed
}
finally {
    Pop-Location
    Remove-Item Env:SETK_CONFIG
}
