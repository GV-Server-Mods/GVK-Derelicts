<#
.SYNOPSIS
    Finds stale references in the repo's Markdown docs and broken dialogue bank wiring.

.DESCRIPTION
    Flags any TODO/FIXME comment in Content/Data/Encounters (*.sbc) or ModScripts (*.cs).
    Checks the dialogue bank rules in README note 37: every DefeatedAndAttacked behavior has a bank (Research Lab
    excepted) named GVK-<Category>-<FACTION>-<Tier>.xml that exists and matches the factions its spawn groups use, each
    -<FACTION> behavior copy matches its original apart from the bank line, and each bank has the cues its
    faction can hear.
    Checks that no COALITION behavior uses a target profile that only accepts Enemies, and that COALITION behaviors that fight
    GAALSIEN use GVK-Universal-Target-Override-COALITION for forced targets; every other behavior that can force a target uses
    GVK-Universal-Target-Override.
    Checks that every Unit on a Patrol<Name> group has GVK-Unit-All-TriggerGroup-CombatKPL unless it spawns as COALITION,
    and exactly one of GVK-Unit-All-TriggerGroup-LeashGround/-LeashAir; and that every behavior spawning Defense waves,
    air support or Elite escorts has GVK-Universal-TriggerGroup-LeashBeacon.
    Checks that every aircraft (LeashAir) goes back to Patrol further out than it attacks, counting the range its target
    profile acquires and keeps a target at.
    Checks that every Unit whose Patrol<Name> group fights on FighterPlane has exactly one <Name>Dogfight group, and that it
    puts back the Unit's own Secondary autopilot; that every dogfight High copy matches its original apart from
    LimitPitchTurning; and that every Break autopilot matches its Dogfight profile apart from the run distances and a bank
    cap no lower than Dogfight's.
    Checks that every prefab of an installation spawn group has a <Behaviour>, and that its prefab has a block MES can run
    it from (a Remote Control, flight AI block or swappable cockpit).
    Checks that no behavior with a KOTH or Zone 0 despawn sends a chat on its spawn pass, before that despawn can stop it.
    Checks that no prefab or store prefab carries the Sections plugin's mod storage key (cd844fa4-...).
    Checks that no prefab that gets GVK loot carries a Keen container type (tools/Strip-WreckContainerTypes.py --check),
    and that every loot profile names a table from GVK-ContainerTypes.sbc.
    Checks that no prefab carries a hidden GVK_Suspension block or a track on another tread than its own
    (tools/Update-PrefabTracks.py --check).
    Checks that every [COAL] prefab and COALITION-style store prefab uses the S'jet palette (tools/Update-PrefabPaint.py --check).
    Checks every tracked .md file for:
      1. Backticked profile names (GVK-*, Unit-*, RAI-*), prefab names (NWS [COAL] ...) and repo paths
         that no longer exist in Content/ or the repo.
      2. Lines that call an upstream MES issue/PR open, pending or waiting while GitHub says it is
         merged or closed. GitHub results are cached in obj/ for 12 hours.

.PARAMETER Hook
    Print a one-line JSON systemMessage for a Claude Code hook instead of the full report.
#>
[CmdletBinding()]
param([switch]$Hook)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Push-Location $root
try {
    $docs = git ls-files '*.md' | Where-Object { $_ -notmatch '^(bin|obj)/' }

    # Known names: every SubtypeId, every SBC file name, every prefab file name.
    $known = New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::OrdinalIgnoreCase)
    foreach ($f in Get-ChildItem 'Content' -Recurse -Filter *.sbc) {
        [void]$known.Add($f.BaseName)
        foreach ($m in [regex]::Matches([IO.File]::ReadAllText($f.FullName), '<SubtypeId>([^<]+)</SubtypeId>|SubtypeId="([^"]+)"')) {
            [void]$known.Add(($m.Groups[1].Value + $m.Groups[2].Value).Trim())
        }
    }

    # Repo and mod names that look like profile names.
    'GVK-Derelicts', 'GVK-Settings', 'GVK-Weapons-Pack' | ForEach-Object { [void]$known.Add($_) }

    $warnings = New-Object System.Collections.Generic.List[string]
    $mesRefs = @{}

    # No TODO comments in our own SBC or scripts: open a GVK-Settings issue instead. (Prefabs are skipped:
    # embedded third-party PB scripts carry their own TODOs.)
    $sources = @(Get-ChildItem 'Content\Data\Encounters' -Recurse -Filter *.sbc) + @(Get-ChildItem 'ModScripts' -Recurse -Filter *.cs -ErrorAction SilentlyContinue)
    foreach ($f in $sources) {
        $n = 0
        foreach ($line in [IO.File]::ReadAllLines($f.FullName)) {
            $n++
            $rel = $f.FullName.Substring($root.Length + 1) -replace '\\', '/'
            if ($line -match '\b(TODO|FIXME)\b') {
                $warnings.Add("${rel}:${n}: TODO comment; move it to a GVK-Settings issue")
            }
            # Hidden TODOs: workaround/idea wording with no issue reference.
            elseif ($line -match '(?i)\b(for now|until (it is |it''s )?fixed|seems broken|appears to be broken|(is|are) (just )?broken|might be worth|revisit|right now)\b' -and $line -notmatch '#\d+') {
                $warnings.Add("${rel}:${n}: workaround/idea note without an issue link; add 'GVK-Settings#<n>' or move it to an issue")
            }
        }
    }

    # Dialogue banks (README note 37). MES never reports a bad bank: the NPC just goes silent or talks in the wrong voice.
    $profiles = @{}
    $spawnGroups = New-Object System.Collections.Generic.List[string]
    foreach ($f in Get-ChildItem 'Content\Data' -Recurse -Filter *.sbc | Where-Object { $_.FullName -notmatch '\\Prefabs\\' }) {
        $text = [IO.File]::ReadAllText($f.FullName)
        foreach ($m in [regex]::Matches($text, '(?s)<SubtypeId>([^<]+)</SubtypeId>\s*</Id>\s*<Description>(.*?)</Description>')) {
            $profiles[$m.Groups[1].Value.Trim()] = $m.Groups[2].Value
        }
        foreach ($m in [regex]::Matches($text, '(?s)<SpawnGroup>(.*?)</SpawnGroup>')) { $spawnGroups.Add($m.Groups[1].Value) }
    }
    # Factions each behavior spawns as, from its spawn groups' [FactionOwner:] and spawn condition profiles.
    $behaviorFactions = @{}
    foreach ($sg in $spawnGroups) {
        $factions = @([regex]::Matches($sg, '\[FactionOwner:([A-Z]+)\]') | ForEach-Object { $_.Groups[1].Value })
        foreach ($c in [regex]::Matches($sg, '\[SpawnConditionsProfiles:([^\]]+)\]')) {
            $cond = $profiles[$c.Groups[1].Value.Trim()]
            if ($cond) { $factions += @([regex]::Matches($cond, '\[FactionOwner:([A-Z]+)\]') | ForEach-Object { $_.Groups[1].Value }) }
        }
        foreach ($b in [regex]::Matches($sg, '<Behaviour>([^<]+)</Behaviour>')) {
            $name = $b.Groups[1].Value.Trim()
            if (-not $behaviorFactions[$name]) { $behaviorFactions[$name] = New-Object 'System.Collections.Generic.HashSet[string]' }
            $factions | ForEach-Object { [void]$behaviorFactions[$name].Add($_) }
        }
    }
    # Silent on purpose: small wrecks only get the blue Sensors lines. They must set GVK_NoLastWords at init, or their defeat goes unannounced.
    $noBankAllowed = 'GVK-Alliance-ResearchLab-Behavior', 'GVK-PlanetaryInstallation-Small-Behavior', 'GVK-PlanetaryInstallation-Small-Behavior-GAALSIEN'
    $hostileFactions = 'GAALSIEN', 'DERELICT'   # never neutral or friendly, so their banks skip those cues
    $bankDir = 'Content\Data\DialogueBanks'
    $checkedBanks = New-Object 'System.Collections.Generic.HashSet[string]'
    $stripBank = { param($d) ($d -replace '(?m)^\s*\[(DialogueBanks|//CopyOf):[^\]]*\]\s*$', '' -replace '(\[TargetData:[^\]]+?)-(GAALSIEN|DERELICT)\]', '$1]' -replace '\s+', ' ').Trim() }
    # Once a trigger uses up its MaxActions, MES still runs its else actions on the next pass (TriggerProfile.ActivateTrigger), so one with both must switch itself off in its own actions.
    foreach ($name in $profiles.Keys) {
        $td = [string]$profiles[$name]
        if ($td -notmatch '\[UseElseActions:true\]' -or $td -notmatch '\[MaxActions:(\d+)\]') { continue }
        $own = [regex]::Matches($td, '\[(Actions|ElseActions):([^\]]+)\]') | Where-Object { [string]$profiles[$_.Groups[2].Value.Trim()] -match ('\[DisableTriggerNames:' + [regex]::Escape($name) + '\]') }
        if (-not @($own).Count) { $warnings.Add("${name}: has UseElseActions and MaxActions, so MES runs its else actions after the last use; disable it by name in its own actions") }
    }
    foreach ($name in $profiles.Keys | Sort-Object) {
        $desc = $profiles[$name]
        if ($desc -notmatch '\[RivalAI Behavior\]') { continue }
        # The shared target profiles skip COALITION and DERELICT grids; GAALSIEN (fights both) and DERELICT (also skips SOBAN and KHAANEPH) use their own copies.
        $spawnedAs = $behaviorFactions[$name]
        if ($spawnedAs -and $desc -match '\[TargetData:([^\]]+)\]') {
            $target = $Matches[1].Trim()
            $base = $target -replace '-(GAALSIEN|DERELICT)$', ''
            foreach ($f in 'GAALSIEN', 'DERELICT') {
                if ($spawnedAs.Contains($f) -and $target -ne "$base-$f" -and $profiles.ContainsKey("$base-$f")) {
                    $warnings.Add("${name}: spawns as $f but targets with $target; use $base-$f")
                }
            }
        }
        # MES reads an NPC-vs-NPC relation from the target owner's reputation with this faction, which is COALITION's StartingReputation (500, Neutral)
        # for every other NPC, so a COALITION behavior on an Enemy-only profile never picks a GAALSIEN target. It needs a faction-based profile.
        # Admin test behaviors (GVK-Test-*) may use an Enemy-only profile on purpose, to show that relation in the log.
        if ($spawnedAs -and $spawnedAs.Contains('COALITION') -and $name -notlike 'GVK-Test-*' -and $desc -match '\[TargetData:([^\]]+)\]') {
            $coalTarget = $Matches[1].Trim()
            $tp = $profiles[$coalTarget]
            if ($tp -and $tp -match '\[MatchAllFilters:Relation\]' -and $tp -match '\[Relations:Enemy\]') {
                $warnings.Add("${name}: spawns as COALITION but targets with $coalTarget, which needs an Enemy relation it never gets from other NPCs; use GVK-Universal-Target-EnemyGAALSIENBeacon")
            }
            # Forced targets (attacker, turret target, a squadmate's target) use the override profile, and MES's default one is Enemy-only too.
            if ($tp -and $tp -match '\[FactionTargets:GAALSIEN\]' -and $desc -notmatch '\[OverrideTargetData:GVK-Universal-Target-Override-COALITION(-Ground)?\]') {
                $warnings.Add("${name}: spawns as COALITION and fights GAALSIEN but lacks [OverrideTargetData:GVK-Universal-Target-Override-COALITION], so it drops every forced GAALSIEN target")
            }
        }
        # Every behavior that can force a target ([SwitchToReceivedTarget:true]) sets a GVK override profile. MES's default one would let a grid
        # that KOTH shot for breaking the rules fire back at the KOTH structures. Ground Units use the -Ground copies, which also skip aircraft.
        $trigNames = @([regex]::Matches($desc, '\[Triggers:([^\]]+)\]') | ForEach-Object { $_.Groups[1].Value.Trim() })
        foreach ($g in [regex]::Matches($desc, '\[TriggerGroups:([^\]]+)\]')) {
            $gd = $profiles[$g.Groups[1].Value.Trim()]
            if ($gd) { $trigNames += @([regex]::Matches($gd, '\[Triggers:([^\]]+)\]') | ForEach-Object { $_.Groups[1].Value.Trim() }) }
        }
        $forcesTarget = $false
        foreach ($tn in $trigNames) {
            $td = $profiles[$tn]
            if (-not $td) { continue }
            foreach ($a in [regex]::Matches($td, '\[Actions:([^\]]+)\]')) {
                if ($profiles[$a.Groups[1].Value.Trim()] -match '\[SwitchToReceivedTarget:true\]') { $forcesTarget = $true }
            }
        }
        if ($forcesTarget -and $desc -notmatch '\[OverrideTargetData:GVK-Universal-Target-Override(-COALITION)?(-Ground)?\]') {
            $warnings.Add("${name}: can force a target but lacks [OverrideTargetData:GVK-Universal-Target-Override] (or -COALITION), so it would fire back at KOTH")
        }
        # A spawn chat waits for the KOTH and Zone 0 despawn checks (Docs/design/koth-despawn.md). MES checks every ready trigger before it runs
        # any action, so a chat sent on the spawn pass (an init, an early timer, or a manual trigger either one fires) goes out with the despawn.
        # Triggers with conditions are left out: they wait for something other than the spawn.
        $despawnsOnSpawn = $false
        $spawnChats = New-Object System.Collections.Generic.List[string]
        foreach ($tn in $trigNames) {
            $td = [string]$profiles[$tn]
            if (-not $td -or $td -match '\[UseTrigger:false\]') { continue }
            $acts = @([regex]::Matches($td, '\[Actions:([^\]]+)\]') | ForEach-Object { $_.Groups[1].Value.Trim() })
            if ($td -match '\[StartsReady:true\]' -and @($acts | Where-Object { [string]$profiles[$_] -match '\[SetBooleansTrue:GVK_DespawnedByRule\]' }).Count) { $despawnsOnSpawn = $true }
            $minCooldown = if ($td -match '\[MinCooldownMs:(\d+)\]') { [int]$Matches[1] } else { 0 }
            $onSpawnPass = $td -match '\[Type:Session\]' -or ($td -match '\[Type:Timer\]' -and ($td -match '\[StartsReady:true\]' -or $minCooldown -le 5000))
            if (-not $onSpawnPass -or $td -match '\[Conditions:') { continue }
            $seen = New-Object 'System.Collections.Generic.HashSet[string]'
            $queue = New-Object 'System.Collections.Generic.Queue[string]'
            $acts | ForEach-Object { $queue.Enqueue($_) }
            while ($queue.Count) {
                $an = $queue.Dequeue()
                if (-not $seen.Add($an)) { continue }
                $ad = [string]$profiles[$an]
                if ($ad -match '\[UseChatBroadcast:true\]') { $spawnChats.Add("$tn ($an)") }
                if ($ad -notmatch '\[ManuallyActivateTrigger:true\]') { continue }
                foreach ($mt in [regex]::Matches($ad, '\[ManuallyActivatedTriggerNames:([^\]]+)\]')) {
                    [regex]::Matches([string]$profiles[$mt.Groups[1].Value.Trim()], '\[Actions:([^\]]+)\]') | ForEach-Object { $queue.Enqueue($_.Groups[1].Value.Trim()) }
                }
            }
        }
        if ($despawnsOnSpawn) {
            foreach ($sc in $spawnChats) { $warnings.Add("${name}: $sc sends a chat on the spawn pass, before the KOTH/Zone 0 despawn can stop it; send it from a [UseTrigger:false] trigger the init switches on (Docs/design/koth-despawn.md)") }
        }
        # Every Unit on a Patrol<Name> group carries exactly one leash group; the leash is inert without a parent.
        if ($desc -match '\[TriggerGroups:GVK-Unit-All-TriggerGroup-Patrol\w+\]') {
            $leashes = [regex]::Matches($desc, '\[TriggerGroups:GVK-Unit-All-TriggerGroup-Leash(Ground|Air)\]').Count
            if ($leashes -ne 1) { $warnings.Add("${name}: has $leashes of GVK-Unit-All-TriggerGroup-LeashGround/-LeashAir; it needs exactly one") }
        }
        # An aircraft (LeashAir) goes back to Patrol only beyond where it attacks. Otherwise a target that pulls away drops it to
        # its Patrol altitude each time and it never catches a high target (GVK-Settings#764). Where it attacks is capped by the
        # range its target profile acquires at (MaxDistance), and where it lets go by the range it keeps one (MaxExistingTargetDistance).
        if ($desc -match '\[TriggerGroups:GVK-Unit-All-TriggerGroup-LeashAir\]' -and $desc -match '\[TriggerGroups:(GVK-Unit-All-TriggerGroup-Patrol\w+)\]') {
            $pg = $Matches[1]
            $gid = $pg -replace '^GVK-Unit-All-TriggerGroup-', 'GVK-Unit-All-'
            $near = if ([string]$profiles["$gid-Trigger-TargetNear"] -match '\[TargetDistance:(\d+)\]') { [double]$Matches[1] } else { 0 }
            $far = if ([string]$profiles["$gid-Trigger-TargetFar"] -match '\[TargetDistance:(\d+)\]') { [double]$Matches[1] } else { 0 }
            $tp = if ($desc -match '\[TargetData:([^\]]+)\]') { [string]$profiles[$Matches[1].Trim()] } else { '' }
            $acquire = if ($tp -match '\[MaxDistance:(\d+)\]') { [double]$Matches[1] } else { 0 }
            $keep = if ($tp -match '\[MaxExistingTargetDistance:(\d+)\]') { [double]$Matches[1] } else { $acquire }
            if ($near -and $far -and $acquire) {
                $in = [Math]::Min($near, $acquire); $out = [Math]::Min($far, $keep)
                if ($out -le $in) { $warnings.Add("${name}: aircraft on $pg attacks within $in m but goes back to Patrol beyond $out m; use a group whose TargetFar is above its TargetNear and within the target profile's MaxExistingTargetDistance") }
            }
        }
        # Every Unit whose Patrol<Name> group fights on FighterPlane carries one <Name>Dogfight group (tools/New-DogfightGroup.ps1), and that group
        # puts back the Unit's own Secondary autopilot. Without it, against an aircraft the attack runs climb with the target.
        foreach ($p in [regex]::Matches($desc, '\[TriggerGroups:(GVK-Unit-All-TriggerGroup-Patrol\w+)\]')) {
            if ([string]$profiles[$p.Groups[1].Value] -notmatch 'SwitchToFighterPlane\]') { continue }
            $dogfights = @([regex]::Matches($desc, '\[TriggerGroups:GVK-Unit-All-TriggerGroup-(\w+)Dogfight\]') | ForEach-Object { $_.Groups[1].Value })
            if ($dogfights.Count -ne 1) { $warnings.Add("${name}: fights on FighterPlane but has $($dogfights.Count) <Name>Dogfight groups; it needs exactly one (tools/New-DogfightGroup.ps1)"); continue }
            $attack = if ($desc -match '\[SecondaryAutopilotData:([^\]]+)\]') { $Matches[1].Trim() } else { '' }
            $reset = [string]$profiles["GVK-Unit-All-$($dogfights[0])Dogfight-Action-Reset"]
            if (-not $attack -or $reset -notmatch "\[OverwriteAutopilotId:$([regex]::Escape($attack))\]") {
                $warnings.Add("${name}: GVK-Unit-All-TriggerGroup-$($dogfights[0])Dogfight puts back a different attack-run profile than its Secondary autopilot ($attack)")
            }
        }
        # A behavior that spawns Units of its own side (Defense waves, air support, Elite escorts) sends their leash signal.
        $spawnsUnits = $desc -match '\[TriggerGroups:GVK-Universal-TriggerGroup-SpawnDefenses\]' -or $desc -match '\[Triggers:GVK-Unit-(All|Elite)-Trigger-Spawn(AirSupport|MediumEscorts)\]'
        if ($spawnsUnits -and $desc -notmatch '\[TriggerGroups:GVK-Universal-TriggerGroup-LeashBeacon\]') { $warnings.Add("${name}: spawns Units but lacks GVK-Universal-TriggerGroup-LeashBeacon") }
        # Every Unit on a Patrol<Name> group can create KPLs on engaging (only while it has no parent), except COALITION ones (they don't target players).
        if ($spawnedAs -and $desc -match '\[TriggerGroups:GVK-Unit-All-TriggerGroup-Patrol\w+\]') {
            $hasKpl = $desc -match '\[TriggerGroups:GVK-Unit-All-TriggerGroup-CombatKPL\]'
            if ($spawnedAs.Contains('COALITION') -and $hasKpl) { $warnings.Add("${name}: spawns as COALITION but has GVK-Unit-All-TriggerGroup-CombatKPL") }
            elseif (-not $spawnedAs.Contains('COALITION') -and -not $hasKpl) { $warnings.Add("${name}: spawns as $(@($spawnedAs) -join '/') but lacks GVK-Unit-All-TriggerGroup-CombatKPL") }
        }
        # A per-faction copy ([//CopyOf:X]) must match its original apart from the bank line and a -GAALSIEN/-DERELICT target profile.
        if ($desc -match '\[//CopyOf:([^\]]+)\]') {
            $original = $Matches[1].Trim()
            if (-not $profiles.ContainsKey($original)) { $warnings.Add("${name}: [//CopyOf:$original] names a missing behavior") }
            elseif ((& $stripBank $desc) -ne (& $stripBank $profiles[$original])) {
                $warnings.Add("${name}: differs from $original beyond the [DialogueBanks:] and [TargetData:] lines; edit both copies")
            }
        }
        $banks = @([regex]::Matches($desc, '\[DialogueBanks:([^\]]+)\]') | ForEach-Object { $_.Groups[1].Value.Trim() })
        if (-not $banks.Count) {
            if ($desc -match '\[TriggerGroups:GVK-Universal-TriggerGroup-DefeatedAndAttacked\]') {
                if ($name -notin $noBankAllowed) { $warnings.Add("${name}: no [DialogueBanks:] line; it will never play attacked chatter") }
                $setsNoLastWords = [regex]::Matches($desc, '\[Triggers:([^\]]+)\]') | ForEach-Object { [regex]::Matches([string]$profiles[$_.Groups[1].Value.Trim()], '\[Actions:([^\]]+)\]') } |
                    Where-Object { [string]$profiles[$_.Groups[1].Value.Trim()] -match '\[SetBooleansTrue:GVK_NoLastWords\]' }
                if (-not $setsNoLastWords) { $warnings.Add("${name}: no bank and no [SetBooleansTrue:GVK_NoLastWords] in an init action; its defeat would go unannounced") }
            }
            continue
        }
        foreach ($bank in $banks) {
            if ($bank -cnotmatch '^GVK-(Units|Travellers|Structures|Installations)-([A-Z]+)-(Small|Medium|Large)\.xml$') {
                $warnings.Add("${name}: bank $bank does not follow GVK-<Units|Travellers|Structures|Installations>-<FACTION>-<Small|Medium|Large>.xml")
                continue
            }
            $category, $bankFaction = $Matches[1], $Matches[2]
            $path = Join-Path $bankDir $bank
            if (-not (Test-Path $path)) { $warnings.Add("${name}: bank file $bank does not exist"); continue }
            $spawnedAs = $behaviorFactions[$name]
            if ($spawnedAs -and $spawnedAs.Count -gt 1) {
                $warnings.Add("${name}: spawns as $(@($spawnedAs) -join '/'), but a bank is fixed per behavior; make a -<FACTION> copy per faction")
            }
            elseif ($spawnedAs -and -not $spawnedAs.Contains($bankFaction)) {
                $warnings.Add("${name}: spawns as $(@($spawnedAs) -join '/') but uses the $bankFaction bank $bank")
            }
            if (-not $checkedBanks.Add($bank)) { continue }
            $cues = @([regex]::Matches([IO.File]::ReadAllText((Join-Path $root $path)), '<DialogueCueId>([^<]+)</DialogueCueId>') | ForEach-Object { $_.Groups[1].Value })
            $needed = @('EnemyAttacked')
            if (-not ($category -eq 'Units' -and $bank -like '*-Small.xml')) { $needed += 'Defeated' }   # Small Units have no last words
            if ($bankFaction -notin $hostileFactions) { $needed += 'NeutralAttacked', 'FriendlyFire' }
            if ($category -eq 'Units') {
                $needed += 'TargetAcquired', 'NoTargets', 'TargetStructure', 'TargetAircraft', 'TargetInfantry', 'TargetFastMover', 'TargetLongRange'
            }
            foreach ($cue in $needed | Where-Object { $_ -notin $cues }) { $warnings.Add("${bank}: missing the $cue cue") }
        }
    }
    # Banks are generated from Docs/dialogue/drafts; flag drafts or behaviors that changed without a rebuild.
    if (Get-Command python -ErrorAction SilentlyContinue) {
        $build = & python (Join-Path $root 'Docs\dialogue\scripts\build_banks.py') --check 2>&1
        if ($LASTEXITCODE -ne 0) {
            $build | Where-Object { $_ -match '^(WOULD|PROBLEM)' } | ForEach-Object { $warnings.Add("dialogue banks: $_ (run Docs/dialogue/scripts/build_banks.py)") }
        }
        # Line rules: counts, length, duplicates, the same line in two factions, unit-class self-reference.
        $draftCheck = & python (Join-Path $root 'Docs\dialogue\scripts\check_drafts.py') 2>&1
        if ($LASTEXITCODE -ne 0) {
            $voice = ''
            foreach ($l in $draftCheck) {
                if ($l -match '^(\S+): \d+ lines') { $voice = $Matches[1] }
                elseif ($l -match '^\s{4}(.+)$') { $warnings.Add("dialogue draft ${voice}: $($Matches[1])") }
            }
        }
    }

    # The dogfight High copies (tools/New-DogfightGroup.ps1) match their hand-written Dogfight or Break profile apart from
    # LimitPitchTurning; a copy left behind after editing the original flies the old values above 1000 m.
    foreach ($name in $profiles.Keys | Where-Object { $_ -match '^GVK-Unit-All-Autopilot-.+-(Dogfight|Break)High$' } | Sort-Object) {
        $original = $name -replace 'High$', ''
        if (-not $profiles.ContainsKey($original)) { $warnings.Add("${name}: its original $original is missing; rerun tools/New-DogfightGroup.ps1"); continue }
        if ($profiles[$name] -ne ($profiles[$original] -replace '\[LimitPitchTurning:true\]', '[LimitPitchTurning:false]')) {
            $warnings.Add("${name}: differs from $original beyond LimitPitchTurning; rerun tools/New-DogfightGroup.ps1")
        }
    }

    # Each Break profile is its Dogfight profile with the run distances changed and a bank cap at least as high (the break turn lasts
    # seconds; GVK-Settings#730). Tuning one without the other leaves the break turn on old values. Comments ([//...]) are ignored.
    $breakOnly = '^(AttackRunDistancePlanet|AttackRunBreakawayDistance|MaxBankAngle):'
    foreach ($name in $profiles.Keys | Where-Object { $_ -match '^GVK-Unit-All-Autopilot-.+-Break$' } | Sort-Object) {
        $dogfight = $name -replace 'Break$', 'Dogfight'
        if (-not $profiles.ContainsKey($dogfight)) { $warnings.Add("${name}: its Dogfight profile $dogfight is missing"); continue }
        $tags = @{}
        foreach ($p in $name, $dogfight) {
            $tags[$p] = @([regex]::Matches($profiles[$p], '\[([^\[\]]+)\]') | ForEach-Object { $_.Groups[1].Value.Trim() } | Where-Object { $_ -notmatch '^//' })
        }
        $shared = @{}
        foreach ($p in $name, $dogfight) { $shared[$p] = @($tags[$p] | Where-Object { $_ -notmatch $breakOnly }) }
        if (($shared[$name] -join "`n") -ne ($shared[$dogfight] -join "`n")) {
            $diff = @(Compare-Object $shared[$dogfight] $shared[$name] | ForEach-Object { if ($_.SideIndicator -eq '=>') { "Break [$($_.InputObject)]" } else { "Dogfight [$($_.InputObject)]" } })
            if (-not $diff) { $diff = @('the same tags in another order') }
            $warnings.Add("${name}: differs from $dogfight beyond the run distances and bank cap: $($diff -join ', ')")
        }
        $bank = @{}
        foreach ($p in $name, $dogfight) {
            $m = @($tags[$p] | Where-Object { $_ -match '^MaxBankAngle:' })
            $bank[$p] = if ($m.Count -eq 1) { [double]::Parse(($m[0] -replace '^MaxBankAngle:', ''), [Globalization.CultureInfo]::InvariantCulture) } else { $null }
        }
        if ($null -eq $bank[$name] -or $null -eq $bank[$dogfight]) { $warnings.Add("${name}: it and $dogfight need exactly one [MaxBankAngle:] each") }
        elseif ($bank[$name] -lt $bank[$dogfight]) { $warnings.Add("${name}: banks less ($($bank[$name])) than $dogfight ($($bank[$dogfight])); the break turn banks at least as hard") }
    }

    # MES only runs a [Type:DespawnMES] trigger when [DespawnTypeFromSpawner:] matches why the grid was removed; an empty type matches only
    # /MES.Debug.RemoveAllNpcs, so the trigger silently never fires (GVK-Settings#698). Use Any, which also covers the behavior's own despawn.
    # An explicit empty [DespawnTypeFromSpawner:] is allowed: it is how a trigger matches the no-source admin despawn on purpose (GVK-Settings#806).
    foreach ($name in $profiles.Keys | Sort-Object) {
        $desc = $profiles[$name]
        if ($desc -match '\[Type:DespawnMES\]' -and $desc -notmatch '\[DespawnTypeFromSpawner:[^\]]*\]') {
            $warnings.Add("${name}: [Type:DespawnMES] without [DespawnTypeFromSpawner:] never fires; add [DespawnTypeFromSpawner:Any]")
        }
    }

    # MES writes Editable and DestructibleBlocks from every manipulation profile it runs, in list order, and both default to true,
    # so the last profile decides them. A lock (false) from an earlier profile is undone at spawn (GVK-Settings#819): list it last.
    foreach ($sg in $spawnGroups) {
        $sgName = if ($sg -match '<SubtypeId>([^<]+)</SubtypeId>') { $Matches[1].Trim() } else { '?' }
        $manips = @([regex]::Matches($sg, '\[ManipulationProfiles:([^\]]+)\]') | ForEach-Object { $_.Groups[1].Value.Trim() })
        if ($manips.Count -lt 2) { continue }
        $last = [string]$profiles[$manips[-1]]
        foreach ($flag in 'GridsAreEditable', 'GridsAreDestructable') {
            $locks = @($manips | Where-Object { [string]$profiles[$_] -match "\[${flag}:false\]" })
            if ($locks.Count -and $last -notmatch "\[${flag}:false\]") {
                $warnings.Add("${sgName}: $($locks[0]) sets [${flag}:false] but $($manips[-1]) runs after it and resets it; list the lock profile last")
            }
        }
    }

    # Every prefab of an installation spawn group needs a <Behaviour>: MES despawns (KOTH, Zone 0, the player-distance timer) only the
    # grid that runs the behavior, so a piece without one stays behind (hub #727). MES also attaches a behavior only to a Remote Control,
    # a flight AI block or the two cockpits GVK-Replacer-LargeCockpitToRivalAI swaps (README note 39), and drops it silently otherwise.
    foreach ($sg in $spawnGroups) {
        $sgName = if ($sg -match '<SubtypeId>([^<]+)</SubtypeId>') { $Matches[1].Trim() } else { '?' }
        if ($sgName -notlike 'GVK-PlanetaryInstallation-SpawnGroup-*') { continue }
        foreach ($p in [regex]::Matches($sg, '(?s)<Prefab SubtypeId="([^"]+)">(.*?)</Prefab>')) {
            $prefab = $p.Groups[1].Value
            if ($p.Groups[2].Value -notmatch '<Behaviour>[^<]+</Behaviour>') {
                $warnings.Add("${sgName}: prefab '$prefab' has no <Behaviour>; a despawn would leave it behind (use GVK-PlanetaryInstallation-Large-Behavior-Chunk for a piece of a Large wreck)")
                continue
            }
            $file = "Content\Data\Prefabs\$prefab.sbc"
            if (-not (Test-Path -LiteralPath $file)) { continue }
            $prefabXml = [IO.File]::ReadAllText((Resolve-Path -LiteralPath $file).Path)
            if ($prefabXml -notmatch 'xsi:type="MyObjectBuilder_(RemoteControl|FlightMovementBlock)"|<SubtypeName>LargeBlockCockpit(Seat|Industrial)</SubtypeName>') {
                $warnings.Add("${sgName}: prefab '$prefab' has no Remote Control, flight AI block or swappable cockpit, so MES never applies its <Behaviour> (README note 39)")
            }
        }
    }

    # Planetary installations (drone-style Units included) must not spawn on Rock: roads, cliffs and rocky ground on the S11 planet.
    # InstallationTerrainValidation checks each spawn spot; UseTerrainTypeValidation reads the same lists around the player instead (README note 48).
    foreach ($name in $profiles.Keys | Sort-Object) {
        $desc = $profiles[$name]
        if ($desc -notmatch '\[PlanetaryInstallation:true\]') { continue }
        if ($desc -notmatch '\[InstallationTerrainValidation:true\]' -or $desc -notmatch '\[DisallowedTerrainTypes:[^\]]*\bRock\b') {
            $warnings.Add("${name}: planetary installation without [InstallationTerrainValidation:true] and [DisallowedTerrainTypes:Rock] can spawn on roads and cliffs")
        }
        if ($desc -match '\[UseTerrainTypeValidation:true\]') {
            $warnings.Add("${name}: [UseTerrainTypeValidation:true] checks the terrain around the player with the same lists, so a player on rock blocks the spawn")
        }
    }

    # Glossary words to avoid in prefab names, profile and spawn group IDs, and beacon text (GLOSSARY.md _Avoid_ lines).
    # "Outpost" belongs to alliance Outposts only; vanilla spawn group names are exempt.
    $avoidNames = [ordered]@{
        '(?i)turret ?station' = 'Turret Post (Coalition) or Turret (alliance)'
        '(?i)(cargo|ammo|loot) ?drop' = 'Cache'
        '(?i)outpost' = 'Outpost is only an alliance structure; KOTH Camp, Trade Station or a wreck name'
    }
    $vanillaNames = @(
        'P\d+_\w*Outpost\w*'                              # vanilla spawn group names
    )
    $names = @(Get-ChildItem 'Content\Data\Prefabs', 'Content\Data\StorePrefabs' -Filter *.sbc | ForEach-Object { $_.BaseName })
    $names += @($profiles.Keys)
    foreach ($f in Get-ChildItem 'Content\Data' -Recurse -Filter *.sbc | Where-Object { $_.FullName -notmatch '\\(Store)?Prefabs\\' }) {
        $t = [IO.File]::ReadAllText($f.FullName)
        $names += @([regex]::Matches($t, '<SpawnGroup>\s*<Id>\s*<TypeId>[^<]*</TypeId>\s*<SubtypeId>([^<]+)</SubtypeId>') | ForEach-Object { $_.Groups[1].Value })
        $names += @([regex]::Matches($t, '<BeaconText>([^<]+)</BeaconText>') | ForEach-Object { $_.Groups[1].Value })
    }
    foreach ($n in $names | Sort-Object -Unique) {
        if ($n -match 'Alliance|^NAS |^Outpost$' -or @($vanillaNames | Where-Object { $n -match "^$_$" }).Count) { continue }
        foreach ($p in $avoidNames.Keys) {
            if ($n -match $p) { $warnings.Add("name '$n' uses a word GLOSSARY.md avoids; use $($avoidNames[$p])") }
        }
    }

    # The Sections client plugin (Pulsar) tags blocks with its own mod storage key while the owner builds. No mod registers it,
    # so a game without the plugin logs a mod storage error for every tagged prefab (GVK-Settings#492). Strip it on import.
    $sectionsKey = 'cd844fa4-4ac0-4d9c-8a01-73416b225772'
    $tagged = Get-ChildItem 'Content\Data\Prefabs', 'Content\Data\StorePrefabs' -Filter *.sbc |
        Select-String -SimpleMatch -Pattern $sectionsKey -List
    foreach ($hit in $tagged) {
        $warnings.Add("$($hit.Filename): mod storage key $sectionsKey from the Sections plugin; strip the key and the storage sections it leaves empty")
    }

    # NPC crates that get GVK loot roll Kharak loot only, so a re-exported prefab must not bring back Keen's tables
    # (GVK-Settings#815). A crash of the check is a warning too, never a silent pass.
    if (Get-Command python -ErrorAction SilentlyContinue) {
        $loot = @(& python (Join-Path $root 'tools\Strip-WreckContainerTypes.py') --check 2>&1 | ForEach-Object { "$_" })
        if ($LASTEXITCODE -ne 0) {
            $hits = @($loot | Where-Object { $_ -match '^(.+\.sbc): (\d+)' })
            foreach ($h in $hits) {
                if ($h -match '^(.+\.sbc): (\d+)') {
                    $warnings.Add("$($Matches[1]): $($Matches[2]) Keen container type(s) on a prefab that gets GVK loot; run tools/Strip-WreckContainerTypes.py")
                }
            }
            if ($hits.Count -eq 0) {
                $warnings.Add("tools/Strip-WreckContainerTypes.py --check failed (exit $LASTEXITCODE): $($loot | Select-Object -Last 1)")
            }
        }
    }

    # Prefabs use only suspensions players can build, and each prefab's tread (Docs/design/prefab-tracks.md). A
    # re-exported prefab with a hidden GVK_Suspension block or another track design shows up here.
    if (Get-Command python -ErrorAction SilentlyContinue) {
        $tracks = @(& python (Join-Path $root 'tools\Update-PrefabTracks.py') --check 2>&1 | ForEach-Object { "$_" })
        if ($LASTEXITCODE -ne 0) {
            $hits = @($tracks | Where-Object { $_ -match '^(Prefabs|StorePrefabs)/.+\.sbc$' })
            foreach ($h in $hits) {
                $warnings.Add("${h}: hidden suspension blocks or a track on the wrong tread; run tools/Update-PrefabTracks.py")
            }
            if ($hits.Count -eq 0) {
                $warnings.Add("tools/Update-PrefabTracks.py --check failed (exit $LASTEXITCODE): $($tracks | Select-Object -Last 1)")
            }
        }

        # COALITION-style grids keep the S'jet palette (GVK-Settings#823), so a re-export can't bring an old shade back.
        $paint = @(& python (Join-Path $root 'tools\Update-PrefabPaint.py') --check 2>&1 | ForEach-Object { "$_" })
        if ($LASTEXITCODE -ne 0) {
            $hits = @($paint | Where-Object { $_ -match '^(Content/Data/(Store)?Prefabs/.+\.sbc): (\d+) block' })
            foreach ($h in $hits) {
                if ($h -match '^(.+\.sbc): (\d+) block') { $warnings.Add("$($Matches[1]): $($Matches[2]) block(s) off the S'jet palette; run tools/Update-PrefabPaint.py") }
            }
            if ($hits.Count -eq 0) {
                $warnings.Add("tools/Update-PrefabPaint.py --check failed (exit $LASTEXITCODE): $($paint | Select-Object -Last 1)")
            }
        }
    }

    # Every static encounter can always spawn (Docs/design/static-encounters.md): a spawn point bubble in the generated
    # zone, a remote-code distance no neighbour trips, and a place on every allow-list zone it sits in.
    if (Get-Command python -ErrorAction SilentlyContinue) {
        $statics = @(& python (Join-Path $root 'tools\Update-StaticSpawnPoints.py') --check 2>&1 | ForEach-Object { "$_" })
        if ($LASTEXITCODE -ne 0) {
            if ($statics.Count -eq 0) { $statics = @("tools/Update-StaticSpawnPoints.py --check failed (exit $LASTEXITCODE)") }
            foreach ($s in $statics) { $warnings.Add($s) }
        }
    }

    # Loot profiles name only GVK tables, so a Keen update can't change NPC loot; copy a Keen table rather than name it.
    $gvkTables = @([regex]::Matches((Get-Content -Raw 'Content\Data\GVK-ContainerTypes.sbc'), '<TypeId>ContainerTypeDefinition</TypeId>\s*<SubtypeId>([^<]+)</SubtypeId>') | ForEach-Object { $_.Groups[1].Value })
    foreach ($hit in Get-ChildItem 'Content\Data\Encounters' -Recurse -Filter *.sbc | Select-String -Pattern '\[ContainerTypes:([^\]]+)\]' -AllMatches) {
        foreach ($t in $hit.Matches.ForEach({ $_.Groups[1].Value -split ',' })) {
            if ($t.Trim() -and $gvkTables -notcontains $t.Trim()) {
                $warnings.Add("$($hit.Filename):$($hit.LineNumber): loot table $($t.Trim()) is not in GVK-ContainerTypes.sbc; copy it there under a GVK name")
            }
        }
    }

    foreach ($doc in $docs) {
        $lines = [IO.File]::ReadAllLines((Join-Path $root $doc))
        $inGenerated = $false
        for ($i = 0; $i -lt $lines.Count; $i++) {
            $line = $lines[$i]
            if ($line -match '<!-- GENERATED:') { $inGenerated = $true }
            if ($line -match '<!-- /GENERATED:') { $inGenerated = $false; continue }
            if ($inGenerated) { continue }
            $where = "${doc}:$($i + 1)"

            foreach ($m in [regex]::Matches($line, '`([^`]+)`')) {
                $token = $m.Groups[1].Value.Trim()
                if ($token -match '[*{}<>|$]|\.\.\.|\s=\s') { continue }   # patterns and placeholders
                $name = $token -replace '\.sbc$', ''
                if ($name -match '^(GVK|Drone|Unit|RAI)-[A-Za-z0-9-]+$') {
                    if (-not $known.Contains($name)) { $warnings.Add("${where}: unknown profile/file ``$token``") }
                }
                elseif ($name -match '^N[A-Z]{2} \[[A-Z]{4}\] .+$') {
                    if (-not $known.Contains($name)) { $warnings.Add("${where}: unknown prefab ``$token``") }
                }
                elseif ($token -match '^(Content|tools|Docs|ModScripts)/[^\s]+$') {
                    if (-not (Test-Path (Join-Path $root $token))) { $warnings.Add("${where}: missing path ``$token``") }
                }
            }

            if ($line -match '(?i)\b(open|pending|waiting|not yet|unmerged)\b') {
                foreach ($m in [regex]::Matches($line, '(?:MES (?:PR |issue )?#|Modular-Encounters-Systems#)(\d+)')) {
                    $mesRefs[$m.Groups[1].Value] += @($where)
                }
            }
        }
    }

    # Upstream state, cached.
    if ($mesRefs.Count) {
        $cacheFile = Join-Path $root 'obj\.doc-check-cache.json'
        $cache = @{}
        if ((Test-Path $cacheFile) -and ((Get-Item $cacheFile).LastWriteTime -gt (Get-Date).AddHours(-12))) {
            (Get-Content $cacheFile -Raw | ConvertFrom-Json).PSObject.Properties | ForEach-Object { $cache[$_.Name] = $_.Value }
        }
        foreach ($n in $mesRefs.Keys) {
            if (-not $cache.ContainsKey($n)) {
                $state = gh api "repos/MeridiusIX/Modular-Encounters-Systems/issues/$n" --jq 'if .pull_request.merged_at then "MERGED" else (.state | ascii_upcase) end' 2>$null
                $cache[$n] = if ($LASTEXITCODE -eq 0) { "$state".Trim() } else { 'UNKNOWN' }
            }
            if ($cache[$n] -in 'MERGED', 'CLOSED') {
                foreach ($w in $mesRefs[$n]) { $warnings.Add("${w}: says MES #$n is open/pending, but it is $($cache[$n].ToLower())") }
            }
        }
        New-Item -ItemType Directory -Force (Split-Path $cacheFile) | Out-Null
        $cache | ConvertTo-Json | Set-Content $cacheFile
    }
}
finally { Pop-Location }

if ($Hook) {
    if ($warnings.Count) {
        @{ systemMessage = "Doc check: $($warnings.Count) problem(s), e.g. $($warnings[0]). Run tools/Test-Docs.ps1 for the full list." } | ConvertTo-Json -Compress
    }
    exit 0
}
if ($warnings.Count) { $warnings | ForEach-Object { Write-Output $_ }; exit 1 }
Write-Output 'Docs OK: no stale references found.'
