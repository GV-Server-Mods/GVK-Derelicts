<#
.SYNOPSIS
Runs the Kharak scenarios that need the real game (setk live test), with setk-live.ini.

.DESCRIPTION
Takes over the screen while it runs: the game starts in a small window and comes forward for each shot. The scenarios take about
2 minutes of game time (D6 46 s, A8 20 s in the engine); the rest is the game starting and loading Kharak.
It packs this repository with MDK2 into out\pack\GVK_Derelicts first, and the run tests that pack, never the deployed
Mods\GVK_Derelicts: a branch or workspace tests its own SBC. A pack from a workspace adds it to MDK2 Hub's project list;
remove that entry when the workspace goes.
The game compiles the test commands, so its script whitelist applies: this copies commands\*.cs, except the
engine-only Cliffs.cs, MesTargets.cs and StoreBuy.cs (all use reflection), to out\live-commands, which setk-live.ini names.
Shots land in out\setk\<name>.png.

.EXAMPLE
pwsh tests\kharak\Test-Live.ps1
pwsh tests\kharak\Test-Live.ps1 turret-post-live
pwsh tests\kharak\Test-Live.ps1 dune-waypoints-live rover-dunes-live
#>
param([Parameter(ValueFromRemainingArguments)] [string[]] $Scenarios = @('turret-post-live', 'convoy-contracts-live'))

$here = $PSScriptRoot
$commands = Join-Path $here 'out\live-commands'
if (Test-Path -LiteralPath $commands) { Remove-Item -LiteralPath $commands -Recurse -Force }
New-Item -ItemType Directory -Force $commands | Out-Null
[IO.File]::WriteAllText((Join-Path $here 'out\.gitignore'), "*`r`n")
Get-ChildItem -LiteralPath (Join-Path $here 'commands') -Filter *.cs |
    Where-Object Name -notin 'Cliffs.cs', 'MesTargets.cs', 'StoreBuy.cs' |
    Copy-Item -Destination $commands

# MDK2 deploys to <output>\GVK_Derelicts, so Mods\GVK_Derelicts stays as it is
$pack = Join-Path $here 'out\pack'
$env:MdkArguments = '-output "{0}"' -f $pack
try { $built = dotnet build (Join-Path $here '..\..\GVK_Derelicts.csproj') -c Release -p:MdkInteractive=no -nologo -v q 2>&1 }
finally { Remove-Item Env:MdkArguments }
if ($LASTEXITCODE -ne 0 -or -not (Test-Path -LiteralPath (Join-Path $pack 'GVK_Derelicts\Data'))) {
    $built | Select-String ' error ' | Select-Object -First 10 | ForEach-Object Line
    Write-Error "the MDK2 pack into $pack failed"
    exit 1
}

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
