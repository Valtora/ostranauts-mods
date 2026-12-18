#Requires -Version 7.0
<#
Central deploy tool for every mod in this workspace. Each mod keeps a thin
deploy.ps1 shim that forwards here, so the per-mod habit is unchanged:

  .\deploy.ps1              deploy: build (if code), validate JSON, sync the
                            Mods shell, copy the DLL, register in
                            loading_order.json (ALWAYS - an unregistered
                            folder is invisible to the MODS screen)
  .\deploy.ps1 -Workshop    also stage the Workshop package (BepInEx plugin
                            bundled inside the Mods folder) for in-game upload;
                            once a bundle exists, EVERY deploy refreshes it
  .\deploy.ps1 -Status      report table; with no -Mod: all mod repos in ..\ (workspace root)
  .\deploy.ps1 -DryRun      print planned actions, write nothing
  .\deploy.ps1 -Undeploy    remove Mods shell + plugin DLL + loading_order entry

Direct invocation: ModTools\deploy.ps1 -Mod <path> [switches]

Conventions (derived from mod folder contents, no manifest):
  *.csproj at root or plugin\   -> code component: dotnet build -c Release,
                                   DLL -> BepInEx\plugins\<Name>\<Name>.dll
  data\ with real *.json        -> data component: mirrored into Mods\<Name>\data
  data\ empty or absent         -> metadata shell (mod_info + preview + data\.keep)
  mod_info.json top-level ARRAY -> game-loadable: gets a Mods shell + registration
  mod_info.json bare OBJECT     -> bookkeeping only: DLL-only deploy, no shell

Safety rails (each one was a real incident):
  - game-running check BEFORE any side effect; never half-deploys
  - strict JSON validation (System.Text.Json - catches trailing commas that
    PowerShell's lenient parser lets through and the game chokes on)
  - loading_order.json ritual: .bak of the original first, ConvertFrom-Json
    -NoEnumerate on read, no -AsArray on write, serialized text must start
    with '[', re-parse round-trip check. The file MUST stay a top-level JSON
    array or the game silently drops ALL local mods and regenerates it.
  - registration appends at the END and never repositions existing entries;
    run Ostrasort (..\Ostrasort) for load-order analysis
  - strWorkshopID rescue: the in-game uploader stamps the ID into the STAGED
    mod_info.json; it is copied back into the repo before being overwritten
  - staged plugin bundle refresh + hash verify: the Upload button publishes
    the staged folder as-is, so a bundle refreshed only under -Workshop let
    four ShipsWater releases ship a 0.8.2 DLL under current metadata; now
    every deploy refreshes an existing bundle and verify hash-checks it
  - robocopy exit codes 0-7 are success and must not leak: checked per call,
    script always ends with exit 0 on success
#>
param(
    [string]$Mod,
    [switch]$Workshop,
    [switch]$Status,
    [switch]$Undeploy,
    [switch]$DryRun
)
$ErrorActionPreference = 'Stop'

$Game        = 'C:\Program Files (x86)\Steam\steamapps\common\Ostranauts'
$ModsDir     = "$Game\Ostranauts_Data\Mods"     # the game's Mods folder (deploy target)
$PluginsDir  = "$Game\BepInEx\plugins"
$LoadOrder   = "$ModsDir\loading_order.json"
$ModRepos    = Split-Path $PSScriptRoot -Parent   # workspace root: mod repos are dev siblings after flatten

# ---------------------------------------------------------------- helpers ---

function Test-GameRunning { [bool](Get-Process -Name Ostranauts -ErrorAction SilentlyContinue) }

function Get-InstalledGameVersion {
    # Application.version lives as a plain ASCII string inside globalgamemanagers
    # (verified identical to Player.log's "Early Access Build:" line). Updates
    # with the install, not with the last run.
    $ggm = "$Game\Ostranauts_Data\globalgamemanagers"
    if (-not (Test-Path $ggm)) { return $null }
    $text = [System.Text.Encoding]::ASCII.GetString([System.IO.File]::ReadAllBytes($ggm))
    if ($text -match '[0-9]+\.[0-9]+\.[0-9]+\.[0-9]+') { return $Matches[0] }
    return $null
}

function Test-StrictJson([string]$path) {
    # System.Text.Json in strict mode: rejects the trailing commas that
    # ConvertFrom-Json (Newtonsoft-based) silently accepts but the game does not.
    try {
        $doc = [System.Text.Json.JsonDocument]::Parse([System.IO.File]::ReadAllText($path))
        $doc.Dispose()
        return $null
    } catch { return $_.Exception.Message }
}

function Get-ModJsonErrors([hashtable]$ctx) {
    $targets = @($ctx.ModInfoPath)
    if (Test-Path "$($ctx.Path)\data") {
        $targets += @(Get-ChildItem "$($ctx.Path)\data" -Recurse -File -Filter *.json | ForEach-Object FullName)
    }
    $errors = @()
    foreach ($t in $targets) {
        $err = Test-StrictJson $t
        if ($err) { $errors += [pscustomobject]@{ File = $t; Error = $err } }
    }
    return $errors
}

function Get-ModContext([string]$modPath) {
    $modPath = (Resolve-Path $modPath).Path
    $name = Split-Path $modPath -Leaf
    $modInfo = Join-Path $modPath 'mod_info.json'
    if (-not (Test-Path $modInfo)) { throw "$name has no mod_info.json - not a mod folder." }

    # game-loadable mod_info is a top-level array; a bare object means the mod
    # is bookkeeping-only (no Mods shell, no loading_order entry)
    $doc = [System.Text.Json.JsonDocument]::Parse([System.IO.File]::ReadAllText($modInfo))
    $shellable = $doc.RootElement.ValueKind -eq [System.Text.Json.JsonValueKind]::Array
    $doc.Dispose()

    $csproj = @(Get-ChildItem $modPath -File -Filter *.csproj) +
              @(Get-ChildItem (Join-Path $modPath 'plugin') -File -Filter *.csproj -ErrorAction SilentlyContinue) |
              Select-Object -First 1
    $assembly = $null
    if ($csproj) {
        $assembly = ([xml](Get-Content $csproj.FullName -Raw)).Project.PropertyGroup.AssemblyName |
                    Where-Object { $_ } | Select-Object -First 1
        if (-not $assembly) { $assembly = $csproj.BaseName }
    }

    $dataDir  = Join-Path $modPath 'data'
    $hasData  = (Test-Path $dataDir) -and @(Get-ChildItem $dataDir -Recurse -File -Filter *.json).Count -gt 0

    return @{
        Name        = $name
        Path        = $modPath
        ModInfoPath = $modInfo
        Shellable   = $shellable
        Csproj      = if ($csproj) { $csproj.FullName } else { $null }
        Assembly    = $assembly
        Dll         = if ($csproj) { Join-Path $csproj.DirectoryName "bin\Release\$assembly.dll" } else { $null }
        HasData     = $hasData
        HasImages   = Test-Path (Join-Path $modPath 'images')
        Preview     = if (Test-Path (Join-Path $modPath 'preview.png')) { Join-Path $modPath 'preview.png' } else { $null }
        Stage       = Join-Path $ModsDir $name
        PluginDest  = Join-Path $PluginsDir $name
    }
}

function Invoke-Robocopy([string]$src, [string]$dst, [switch]$ListOnly) {
    $flags = @('/MIR', '/NFL', '/NDL', '/NJH', '/NJS', '/NP')
    if ($ListOnly) { $flags += '/L' }
    robocopy $src $dst @flags | Out-Null
    $code = $LASTEXITCODE
    if ($code -ge 8) { throw "robocopy $src -> $dst failed with exit code $code." }
    return $code   # 0 = already in sync; 1-7 = copied/extra (success)
}

function Read-LoadingOrder {
    if (-not (Test-Path $LoadOrder)) { return $null }
    $raw = Get-Content $LoadOrder -Raw
    if (-not $raw.TrimStart().StartsWith('[')) {
        throw ("loading_order.json is NOT a top-level JSON array - the game may have " +
               "regenerated it after a corruption. Refusing to touch it; inspect $LoadOrder manually.")
    }
    $lo = $raw | ConvertFrom-Json -NoEnumerate
    return @{ Raw = $raw; Obj = $lo; Order = @($lo[0].aLoadOrder) }
}

function Write-LoadingOrder($state, [string[]]$newOrder) {
    $state.Obj[0].aLoadOrder = $newOrder
    $json = ConvertTo-Json -InputObject $state.Obj -Depth 8
    if (-not $json.TrimStart().StartsWith('[')) {
        throw 'Refusing to write loading_order.json: serialized result is not a top-level JSON array.'
    }
    # round-trip check: strict re-parse, root must be an array, entry count must match
    $doc = [System.Text.Json.JsonDocument]::Parse($json)
    try {
        if ($doc.RootElement.ValueKind -ne [System.Text.Json.JsonValueKind]::Array) {
            throw 'Round-trip check failed: root is not an array.'
        }
        $count = $doc.RootElement[0].GetProperty('aLoadOrder').GetArrayLength()
        if ($count -ne $newOrder.Count) { throw "Round-trip check failed: $count entries serialized, expected $($newOrder.Count)." }
    } finally { $doc.Dispose() }
    Set-Content "$LoadOrder.bak" $state.Raw -NoNewline   # original text, before this write
    Set-Content $LoadOrder $json
}

function Get-RegistrationEntry([hashtable]$ctx, $state) {
    if (-not $state) { return $null }
    return $state.Order | Where-Object { $_ -eq $ctx.Name -or $_ -eq "$($ctx.Name)|edit" } | Select-Object -First 1
}

function Step([string]$msg) { if ($DryRun) { Write-Host "[DRY] $msg" } else { Write-Host $msg } }

function Sync-WorkshopNotes([hashtable]$ctx) {
    # WORKSHOP.bbcode is the single source of truth for a mod's description: its text
    # is copied verbatim into mod_info.json strNotes on EVERY deploy, so the Steam
    # page copy and the in-game notes can never drift. This is a standard step, not
    # opt-in - a game-loadable mod that lacks the file is warned (its strNotes is left
    # as authored inline), so the convention stays visible instead of silently off.
    #
    # Raw-text edit on purpose, exactly like the strWorkshopID rescue below: no
    # ConvertFrom/ConvertTo-Json round-trip of the repo file, so its hand-formatting
    # and field order survive - only the strNotes token is swapped.
    #
    # Only game-loadable (top-level array) mod_info carries strNotes; bookkeeping-only
    # (bare object) mods have none, so they are skipped without a warning.
    if (-not $ctx.Shellable) { return }
    $bbcode = Join-Path $ctx.Path 'WORKSHOP.bbcode'
    if (-not (Test-Path $bbcode)) {
        Write-Warning "$($ctx.Name): no WORKSHOP.bbcode - strNotes left as authored inline in mod_info.json. Add one to keep the description a single source of truth."
        return
    }

    # Normalise to LF so strNotes uses \n regardless of the file's line endings, and
    # drop a trailing newline so it doesn't leak into the description.
    $text = ([System.IO.File]::ReadAllText($bbcode) -replace "`r`n", "`n" -replace "`r", "`n").TrimEnd("`n")
    # ConvertTo-Json of a bare string yields a correctly-escaped JSON string literal
    # (quotes, backslashes, \n) and keeps non-ASCII (the × and — the notes use) literal.
    $encoded = ConvertTo-Json -InputObject $text -Compress

    $raw = Get-Content $ctx.ModInfoPath -Raw
    # Group 1 = the "strNotes" : prefix (whatever its spacing); the rest is one JSON
    # string token, honouring \" and \\ escapes. Keeping the prefix makes the
    # in-sync check independent of the file's spacing.
    $rx = [regex]::new('("strNotes"\s*:\s*)"(?:[^"\\]|\\.)*"', [System.Text.RegularExpressions.RegexOptions]::Singleline)
    $m = $rx.Match($raw)
    if (-not $m.Success) {
        Write-Warning 'WORKSHOP.bbcode present but mod_info.json has no strNotes field - skipping notes sync.'
        return
    }
    if ($m.Value.Substring($m.Groups[1].Length) -ceq $encoded) { Step 'strNotes already matches WORKSHOP.bbcode.'; return }
    if ($DryRun) { Step 'would sync strNotes from WORKSHOP.bbcode into mod_info.json'; return }
    # MatchEvaluator, not a replacement string: the encoded notes contain $ and \ that
    # $-substitution would mangle. Replace only the first (only) match; keep its prefix.
    $updated = $rx.Replace($raw, [System.Text.RegularExpressions.MatchEvaluator] { param($mm) $mm.Groups[1].Value + $encoded }, 1)
    Set-Content $ctx.ModInfoPath $updated -NoNewline
    Step 'Synced strNotes from WORKSHOP.bbcode into mod_info.json.'
}

# ------------------------------------------------------------------ deploy ---

function Invoke-Deploy([hashtable]$ctx) {
    # 1. game-running gate, before ANY side effect (a running game locks loaded
    #    plugin DLLs; a partial deploy is worse than no deploy)
    if (Test-GameRunning) {
        if ($DryRun) { Write-Warning 'Ostranauts is RUNNING - a real deploy would stop here.' }
        else { throw 'Ostranauts is running. Close the game and re-run - nothing was deployed.' }
    }

    # 2. sync strNotes from WORKSHOP.bbcode BEFORE validation, so the synced file is
    #    what gets validated and staged (always runs; warns if a shellable mod lacks one)
    Sync-WorkshopNotes $ctx

    # 3. strict JSON validation before touching anything
    $errors = Get-ModJsonErrors $ctx
    if ($errors) {
        $errors | ForEach-Object { Write-Host "  INVALID: $($_.File)`n    $($_.Error)" -ForegroundColor Red }
        throw "$($errors.Count) invalid JSON file(s) - fix before deploying (the game load would ERROR)."
    }
    Step 'JSON validation passed.'

    # 4. build
    if ($ctx.Csproj) {
        if ($DryRun) { Step "would build $($ctx.Csproj) (-c Release)" }
        else {
            dotnet build $ctx.Csproj -c Release --nologo
            if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }
            if (-not (Test-Path $ctx.Dll)) { throw "Build succeeded but $($ctx.Dll) not found." }
        }
    }

    # 5. strWorkshopID rescue BEFORE overwriting the staged mod_info.json
    $stagedInfo = Join-Path $ctx.Stage 'mod_info.json'
    if ((Test-Path $stagedInfo) -and $ctx.Shellable) {
        $stagedID = (Get-Content $stagedInfo -Raw | ConvertFrom-Json -NoEnumerate)[0].strWorkshopID
        $repoRaw  = Get-Content $ctx.ModInfoPath -Raw
        if ($stagedID -and $repoRaw -match '"strWorkshopID"\s*:\s*""') {
            if ($DryRun) { Step "would rescue strWorkshopID $stagedID from staged mod_info.json into the repo" }
            else {
                # raw-text edit on purpose - no JSON round-trip of the repo file
                $repoRaw -replace '"strWorkshopID"\s*:\s*""', "`"strWorkshopID`": `"$stagedID`"" |
                    Set-Content $ctx.ModInfoPath -NoNewline
                Step "Rescued strWorkshopID $stagedID into the repo's mod_info.json."
            }
        }
    }

    # 6. sync the Mods shell (only game-loadable mods get one)
    if ($ctx.Shellable) {
        if ($DryRun) {
            Step "would sync Mods shell -> $($ctx.Stage)"
        } else {
            New-Item -ItemType Directory -Force $ctx.Stage | Out-Null
            Copy-Item $ctx.ModInfoPath (Join-Path $ctx.Stage 'mod_info.json') -Force
            if ($ctx.HasData -or (Test-Path (Join-Path $ctx.Path 'data'))) {
                Invoke-Robocopy (Join-Path $ctx.Path 'data') (Join-Path $ctx.Stage 'data') | Out-Null
            } else {
                # metadata shell: published code mods ship an empty data\.keep
                New-Item -ItemType Directory -Force (Join-Path $ctx.Stage 'data') | Out-Null
                $keep = Join-Path $ctx.Stage 'data\.keep'
                if (-not (Test-Path $keep)) { New-Item -ItemType File $keep | Out-Null }
            }
            if ($ctx.HasImages) { Invoke-Robocopy (Join-Path $ctx.Path 'images') (Join-Path $ctx.Stage 'images') | Out-Null }
            if ($ctx.Preview)   { Copy-Item $ctx.Preview (Join-Path $ctx.Stage 'preview.png') -Force }
            Step "Synced Mods shell -> Mods\$($ctx.Name)."
            # Keep the staged folder runtime-only: the Workshop uploads this whole folder, so prune any
            # stray root-level items (README/CHANGELOG, source, tools) that a pre-ModTools hand-deploy
            # may have left behind. Only sync targets + the Workshop plugin bundle are allowed.
            $allow = @('mod_info.json', 'preview.png', 'data', 'images', 'BepInEx')
            foreach ($stray in @(Get-ChildItem $ctx.Stage -Force -ErrorAction SilentlyContinue | Where-Object { $_.Name -notin $allow })) {
                Remove-Item $stray.FullName -Recurse -Force
                Step "Pruned stray '$($stray.Name)' from the staged Workshop folder (not a runtime file)."
            }
        }
    }

    # 7. plugin DLL (BepInEx loads it from here regardless of loading_order.json)
    if ($ctx.Csproj) {
        if ($DryRun) { Step "would copy DLL -> $($ctx.PluginDest)\$($ctx.Name).dll" }
        else {
            New-Item -ItemType Directory -Force $ctx.PluginDest | Out-Null
            Copy-Item $ctx.Dll (Join-Path $ctx.PluginDest "$($ctx.Name).dll") -Force
            Step "Deployed DLL -> BepInEx\plugins\$($ctx.Name)."
        }
    }

    # 8. registration - UNCONDITIONAL. The MODS screen only lists entries present
    #    in aLoadOrder; an unregistered folder under Mods\ is invisible. "|edit"
    #    lists the mod AND arms its Upload button. Fresh entries append at the
    #    END; existing entries are never repositioned (that is Ostrasort's job).
    if ($ctx.Shellable) {
        $state = Read-LoadingOrder
        if (-not $state) {
            Write-Warning 'loading_order.json not found - launch the game once to generate it, then redeploy.'
        } else {
            $entry = Get-RegistrationEntry $ctx $state
            if ($entry) {
                Step "'$entry' already registered (position $([array]::IndexOf($state.Order, $entry) + 1)/$($state.Order.Count)); left untouched."
            } elseif ($DryRun) {
                Step "would append '$($ctx.Name)|edit' at the end of loading_order.json (with .bak)"
            } else {
                Write-LoadingOrder $state ($state.Order + "$($ctx.Name)|edit")
                Step "Registered '$($ctx.Name)|edit' at the end of loading_order.json (.bak written)."
            }
        }
    }

    # 9. Workshop staging. -Workshop creates the plugin bundle (with the upload
    #    prechecks); a PLAIN deploy refreshes an existing bundle unconditionally.
    #    The refresh is a safety rail, not a convenience: the in-game Upload
    #    button publishes the staged folder as-is, and step 6 keeps mod_info +
    #    data current on every deploy, so a bundle that only updated under
    #    -Workshop meant every upload since the last -Workshop run shipped
    #    current data with a stale DLL (the ShipsWater 0.8.2 incident: four
    #    releases published a 0.8.2 plugin under 0.9.x/0.10.x metadata).
    $bundleDll = Join-Path $ctx.Stage "BepInEx\plugins\$($ctx.Name)\$($ctx.Name).dll"
    if ($Workshop) {
        if (-not $ctx.Shellable) { throw "$($ctx.Name) has a bookkeeping-only mod_info.json (bare object) - it cannot be Workshop-staged." }
        if (-not $ctx.Preview) { throw 'preview.png is required for Workshop upload and is missing from the repo.' }
        $previewKB = [math]::Round((Get-Item $ctx.Preview).Length / 1KB)
        if ($previewKB -ge 1024) { throw "preview.png is $previewKB KB - the Workshop uploader requires < 1 MB." }
        if ($ctx.Csproj) {
            if ($DryRun) { Step "would stage plugin bundle -> $bundleDll" }
            else {
                New-Item -ItemType Directory -Force (Split-Path $bundleDll -Parent) | Out-Null
                Copy-Item $ctx.Dll $bundleDll -Force
                Step "Workshop package staged at Mods\$($ctx.Name) - upload from the in-game MODS menu."
            }
        }
    } elseif ($ctx.Csproj -and $ctx.Shellable -and (Test-Path $bundleDll)) {
        if ($DryRun) { Step "would refresh the staged Workshop plugin bundle -> $bundleDll" }
        else {
            Copy-Item $ctx.Dll $bundleDll -Force
            Step 'Refreshed the staged Workshop plugin bundle (upload package stays current).'
        }
    }

    # 10. post-deploy verification
    if (-not $DryRun) {
        $ok = $true
        if ($ctx.Csproj) {
            $deployed = Join-Path $ctx.PluginDest "$($ctx.Name).dll"
            if ((Get-FileHash $ctx.Dll).Hash -ne (Get-FileHash $deployed).Hash) { $ok = $false; Write-Warning 'VERIFY: deployed DLL does not match the build!' }
            # The staged bundle is what the in-game Upload button publishes: a
            # mismatch here means the NEXT Workshop upload ships a stale DLL.
            if ((Test-Path $bundleDll) -and ((Get-FileHash $ctx.Dll).Hash -ne (Get-FileHash $bundleDll).Hash)) {
                $ok = $false; Write-Warning 'VERIFY: staged Workshop bundle DLL does not match the build - DO NOT upload; re-run deploy.'
            }
        }
        if ($ctx.Shellable) {
            if (-not (Test-Path (Join-Path $ctx.Stage 'mod_info.json'))) { $ok = $false; Write-Warning 'VERIFY: staged mod_info.json missing!' }
            $entry = Get-RegistrationEntry $ctx (Read-LoadingOrder)
            if (-not $entry) { $ok = $false; Write-Warning 'VERIFY: not registered in loading_order.json!' }
        }
        if ($ok) { Write-Host "Verified: $($ctx.Name) deployed and registered." -ForegroundColor Green }
    }

    $installed = Get-InstalledGameVersion
    if ($installed -and $ctx.Shellable) {
        $declared = (Get-Content $ctx.ModInfoPath -Raw | ConvertFrom-Json -NoEnumerate)[0].strGameVersion
        if ($declared -and $declared -ne $installed) {
            Write-Warning "mod_info strGameVersion '$declared' != installed game '$installed'. Expected on a beta install: declare the oldest build the mod runs on, never a newer or beta one (docs/mods.md)."
        }
    }
    Write-Host 'Tip: run Ostrasort (workspace root) to analyze load-order health.' -ForegroundColor DarkGray
}

# ---------------------------------------------------------------- undeploy ---

function Invoke-Undeploy([hashtable]$ctx) {
    if (Test-GameRunning) {
        if ($DryRun) { Write-Warning 'Ostranauts is RUNNING - a real undeploy would stop here.' }
        else { throw 'Ostranauts is running. Close the game and re-run - nothing was removed.' }
    }
    if (Test-Path $ctx.PluginDest) {
        if ($DryRun) { Step "would remove $($ctx.PluginDest)" }
        else { Remove-Item $ctx.PluginDest -Recurse -Force; Step "Removed BepInEx\plugins\$($ctx.Name)." }
    }
    if (Test-Path $ctx.Stage) {
        if ($DryRun) { Step "would remove $($ctx.Stage)" }
        else { Remove-Item $ctx.Stage -Recurse -Force; Step "Removed Mods\$($ctx.Name)." }
    }
    $state = Read-LoadingOrder
    if ($state) {
        $entry = Get-RegistrationEntry $ctx $state
        if ($entry) {
            if ($DryRun) { Step "would remove '$entry' from loading_order.json (with .bak)" }
            else {
                Write-LoadingOrder $state ($state.Order | Where-Object { $_ -ne $entry })
                Step "Removed '$entry' from loading_order.json (.bak written)."
            }
        }
    }
    if (-not $DryRun) { Write-Host "Undeployed $($ctx.Name). The repo in the workspace Mods\ is untouched." -ForegroundColor Green }
}

# ------------------------------------------------------------------ status ---

function Get-ModStatus([hashtable]$ctx, $state, [string]$installed) {
    $kind = if ($ctx.Csproj -and $ctx.HasData) { 'hybrid' }
            elseif ($ctx.Csproj -and $ctx.Shellable) { 'code+shell' }
            elseif ($ctx.Csproj) { 'code-only' }
            elseif ($ctx.HasData) { 'data' }
            else { 'shell' }

    $built = '-'; $deployed = '-'
    if ($ctx.Csproj) {
        if (Test-Path $ctx.Dll) {
            $dllTime = (Get-Item $ctx.Dll).LastWriteTime
            $newestSrc = Get-ChildItem $ctx.Path -Recurse -File -Include *.cs, *.csproj |
                         Where-Object FullName -notmatch '\\(bin|obj)\\' |
                         Sort-Object LastWriteTime -Descending | Select-Object -First 1
            $built = if ($newestSrc -and $newestSrc.LastWriteTime -gt $dllTime) { 'STALE' } else { 'ok' }
            $dep = Join-Path $ctx.PluginDest "$($ctx.Name).dll"
            $deployed = if (-not (Test-Path $dep)) { 'MISSING' }
                        elseif ((Get-FileHash $dep).Hash -eq (Get-FileHash $ctx.Dll).Hash) { 'ok' }
                        else { 'STALE' }
        } else { $built = 'NOT BUILT' }
    }

    $shell = '-'
    if ($ctx.Shellable) {
        if (-not (Test-Path $ctx.Stage)) { $shell = 'MISSING' }
        else {
            $pending = 0
            if (Test-Path (Join-Path $ctx.Path 'data'))   { $pending += Invoke-Robocopy (Join-Path $ctx.Path 'data') (Join-Path $ctx.Stage 'data') -ListOnly }
            if ($ctx.HasImages)                            { $pending += Invoke-Robocopy (Join-Path $ctx.Path 'images') (Join-Path $ctx.Stage 'images') -ListOnly }
            $stagedInfo = Join-Path $ctx.Stage 'mod_info.json'
            $infoDiff = -not (Test-Path $stagedInfo) -or
                        ((Get-FileHash $stagedInfo).Hash -ne (Get-FileHash $ctx.ModInfoPath).Hash)
            $shell = if ($pending -eq 0 -and -not $infoDiff) { 'ok' } else { 'DIFFERS' }
        }
    }

    $reg = '-'
    if ($ctx.Shellable) {
        $entry = Get-RegistrationEntry $ctx $state
        $reg = if (-not $state) { '?' }
               elseif ($entry) { "$([array]::IndexOf($state.Order, $entry) + 1)/$($state.Order.Count)$(if ($entry.EndsWith('|edit')) { ' |edit' })" }
               else { 'NOT REGISTERED' }
    }

    $stage = '-'
    if ($ctx.Csproj -and $ctx.Shellable) {
        $stagedDll = Join-Path $ctx.Stage "BepInEx\plugins\$($ctx.Name)\$($ctx.Name).dll"
        $stage = if (-not (Test-Path $stagedDll)) { 'none' }
                 elseif ((Test-Path $ctx.Dll) -and ((Get-FileHash $stagedDll).Hash -eq (Get-FileHash $ctx.Dll).Hash)) { 'ok' }
                 else { 'STALE' }
    }

    $wsid = '-'; $gv = '-'
    if ($ctx.Shellable) {
        $info = (Get-Content $ctx.ModInfoPath -Raw | ConvertFrom-Json -NoEnumerate)[0]
        $wsid = if ($info.strWorkshopID) { $info.strWorkshopID } else { '(none)' }
        $stagedInfo = Join-Path $ctx.Stage 'mod_info.json'
        if ((-not $info.strWorkshopID) -and (Test-Path $stagedInfo)) {
            $sid = (Get-Content $stagedInfo -Raw | ConvertFrom-Json -NoEnumerate)[0].strWorkshopID
            if ($sid) { $wsid = "RESCUE $sid" }
        }
        $gv = if (-not $info.strGameVersion) { '(unset)' }
              elseif ($installed -and $info.strGameVersion -ne $installed) { "LAGS ($($info.strGameVersion))" }
              else { 'ok' }
    }

    $json = (Get-ModJsonErrors $ctx).Count
    return [pscustomobject]@{
        Mod        = $ctx.Name
        Kind       = $kind
        Built      = $built
        DLL        = $deployed
        Shell      = $shell
        Registered = $reg
        WorkshopID = $wsid
        Stage      = $stage
        GameVer    = $gv
        BadJson    = if ($json) { $json } else { '' }
    }
}

function Invoke-Status([string[]]$modPaths) {
    $installed = Get-InstalledGameVersion
    Write-Host ("Installed game version: {0}   |   Ostranauts running: {1}" -f
        ($installed ?? 'unknown'), $(if (Test-GameRunning) { 'YES' } else { 'no' }))
    $state = $null
    try {
        $state = Read-LoadingOrder
        if ($state) {
            $dead = @($state.Order | Where-Object { $_ -match '^[A-Za-z]:\\' -and -not (Test-Path $_) })
            Write-Host ("loading_order.json: top-level array ok, {0} entries{1}" -f $state.Order.Count,
                $(if ($dead) { ", $($dead.Count) DEAD absolute path(s): $($dead -join ', ')" } else { '' }))
        } else { Write-Host 'loading_order.json: NOT FOUND' }
    } catch { Write-Warning $_.Exception.Message }
    Write-Host ''
    $rows = foreach ($p in $modPaths) { Get-ModStatus (Get-ModContext $p) $state $installed }
    $rows | Format-Table -AutoSize
}

# -------------------------------------------------------------------- main ---

try {
    if ($Workshop -and $Undeploy) { throw 'Pick one of -Workshop / -Undeploy.' }

    if (-not $Mod) {
        if (-not $Status) {
            throw "No -Mod given. Deploy via a mod's own deploy.ps1 shim, or: ModTools\deploy.ps1 -Mod <path> [-Workshop|-Undeploy|-Status] [-DryRun]"
        }
        # workspace-wide status: every sibling repo under ..\ with a mod_info.json
        $paths = Get-ChildItem $ModRepos -Directory |
                 Where-Object { Test-Path (Join-Path $_.FullName 'mod_info.json') } |
                 Select-Object -ExpandProperty FullName
        Invoke-Status $paths
        exit 0
    }

    $ctx = Get-ModContext $Mod
    if ($Status)       { Invoke-Status @($ctx.Path) }
    elseif ($Undeploy) { Invoke-Undeploy $ctx }
    else               { Invoke-Deploy $ctx }
    exit 0
} catch {
    Write-Error $_
    exit 1
}
