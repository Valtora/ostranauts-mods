# ModTools — central deploy tool for this Ostranauts modding workspace

One script, [deploy.ps1](deploy.ps1), replaces the copy-pasted per-mod deploy
scripts that had drifted apart (the ConduitToggle "deployed but invisible on
the MODS screen" incident was caused by registration being gated behind a
`-Workshop` flag in one of those copies). Every mod keeps a thin `deploy.ps1`
shim so the habit is unchanged.

## Notes that apply across the mods

Each mod repo documents itself. What spans several of them lives in [docs/](docs/):

- [mods.md](docs/mods.md): which mods exist, the game install and version, the
  `strGameVersion` rule, and why a plugin must switch off when its data is missing.
- [game-notes.md](docs/game-notes.md): how the game's data, power, crew AI, shops and
  Workshop upload behave, from decompiling it while building these mods.
- [item-lifecycle.md](docs/item-lifecycle.md): the install/repair/damage/destroy wiring
  traps. Read before adding or auditing any fixture.
- [game-updates.md](docs/game-updates.md): what a game update does to built plugins, and
  how to check and rebuild them, with [tools/RefCheck](tools/RefCheck), which resolves every
  mod DLL's references against the installed game.
- [terminology.md](docs/terminology.md): naming game concepts.
- [workshop-change-notes.md](docs/workshop-change-notes.md): writing `CHANGENOTES.bbcode`.

## Usage (from a mod folder, via its shim)

```powershell
.\deploy.ps1              # deploy: build, validate, sync, register
.\deploy.ps1 -Workshop    # + stage the Workshop upload package
.\deploy.ps1 -Status      # report table for this mod
.\deploy.ps1 -DryRun      # print planned actions, write nothing (composes with any mode)
.\deploy.ps1 -Undeploy    # remove Mods shell + plugin DLL + loading_order entry
```

Direct invocation and the workspace-wide report (from the workspace root):

```powershell
ModTools\deploy.ps1 -Mod <Name> [switches]
ModTools\deploy.ps1 -Status             # all mod repos in the workspace root
```

## Workspace layout

`ModTools\` and every mod are sibling folders at the root of the ostranauts-mods
repository, which is the **workspace root**. Don't confuse a mod folder with the
game's `Ostranauts_Data\Mods\` (the deploy target this tool writes into).
Ostrasort, the load-order analyzer the deploy script mentions, is a separate
project and optional.

```
ostranauts-mods\     <- workspace root
  ModTools\          <- this folder
  ShipsWater\        <- one folder per mod, each with a deploy.ps1 shim
  TileCounter\
  ConduitToggle\
```

## The shim (adopt this in each mod repo)

```powershell
# Thin shim - all logic lives in ..\ModTools\deploy.ps1 (central deploy tool).
#   .\deploy.ps1 [-Workshop] [-Status] [-DryRun] [-Undeploy]
& (Join-Path $PSScriptRoot '..\ModTools\deploy.ps1') -Mod $PSScriptRoot @args
exit $LASTEXITCODE
```

## Conventions (no per-mod config; behavior derives from folder contents)

| In the mod repo | Meaning | Deploy action |
|---|---|---|
| `*.csproj` at root or `plugin\` | code component | `dotnet build -c Release`; `bin\Release\<AssemblyName>.dll` → `BepInEx\plugins\<Name>\<Name>.dll` |
| `data\` containing real `*.json` | data component | mirrored into `Mods\<Name>\data` (with `images\`, `preview.png`, `mod_info.json`) |
| `data\` empty or absent | metadata shell | `mod_info.json` + `preview.png` + `data\.keep` staged, so the mod is listed on the MODS screen |
| `mod_info.json` is a top-level **array** | game-loadable | gets a Mods shell and a loading_order entry |
| `mod_info.json` is a bare **object** | bookkeeping only | DLL-only deploy — no shell, no registration |
| `WORKSHOP.bbcode` at root | description source | its text is synced verbatim into `mod_info.json` `strNotes` at the start of every deploy, so the Steam page copy and the in-game notes never drift (a game-loadable mod without one is warned) |

`<Name>` is always the mod's folder name and must match its loading_order entry.

## Deploy pipeline and the incidents it bakes in

1. **Game-running gate before any side effect.** A running game locks loaded
   plugin DLLs; the old scripts could half-deploy (data synced, DLL stale).
2. **WORKSHOP.bbcode → strNotes sync.** The description is authored once in
   `WORKSHOP.bbcode` and copied verbatim into `mod_info.json` `strNotes` on every
   deploy, before validation, so the file that gets validated and staged already
   carries the current notes. Raw-text swap of the one field (no JSON round-trip),
   so the repo file's formatting is untouched. A game-loadable mod with no
   `WORKSHOP.bbcode` is warned (its inline `strNotes` is left as-is).
3. **Strict JSON validation** of `mod_info.json` + everything under `data\`
   using System.Text.Json — it rejects the trailing commas that PowerShell's
   lenient `ConvertFrom-Json` accepts but the game load ERRORs on.
4. Build (fails fast, before anything is copied).
5. **strWorkshopID rescue**: the in-game uploader stamps the ID into the
   *staged* `mod_info.json` on first upload; it is copied back into the repo
   before being overwritten, otherwise the next upload creates a duplicate
   Workshop item.
6. Mods shell sync (robocopy `/MIR`; **exit codes 0–7 are success** and are
   handled per call — the script always ends `exit 0` on success).
7. DLL → `BepInEx\plugins\<Name>\` (loads from here regardless of loading_order).
8. **Unconditional registration** as `<Name>|edit` — the MODS screen only
   lists entries present in `aLoadOrder`, and `|edit` is also what arms the
   in-game Upload button. Fresh entries append at the END; existing entries
   are never repositioned (ordering intelligence lives in **Ostrasort**,
   `..\Ostrasort`).
9. `-Workshop`: plugin DLL additionally bundled at
   `Mods\<Name>\BepInEx\plugins\<Name>\` (how published BepInEx code mods
   ship); requires `preview.png` under 1 MB. **Once a bundle exists, every
   plain deploy refreshes it too.** This is a safety rail, not a convenience:
   the in-game Upload button publishes the staged folder as-is, and step 6
   keeps `mod_info`/`data` current on every deploy, so a bundle that only
   updated under `-Workshop` meant every upload since the last `-Workshop`
   run shipped current metadata with a stale DLL. That exact failure shipped
   a v0.8.2 ShipsWater plugin under 0.9.x/0.10.x metadata for four releases
   ("the 0.8.2 incident") — invisible locally, because local play loads the
   live-deployed DLL from step 7, never the bundled copy.
10. Post-deploy verification: deployed DLL hash matches the build, **staged
    bundle DLL hash matches the build** (mismatch warns `DO NOT upload`),
    shell present, entry registered. Plus a warning when `strGameVersion`
    differs from the installed game version (read from
    `Ostranauts_Data\globalgamemanagers`, which holds the same string as the
    main menu / Player.log's "Early Access Build" line). On a beta install
    that warning is expected: declare the oldest supported build, never the
    beta (see [docs/mods.md](docs/mods.md)).

### loading_order.json handling (fragile — treat with respect)

The file **must stay a top-level JSON array**; if it becomes a bare object the
game silently drops ALL local mods and regenerates it. Every write here goes
through one ritual: `ConvertFrom-Json -NoEnumerate` on read (PS7 otherwise
unwraps the 1-element array), **no** `-AsArray` on write, the serialized text
must start with `[`, a strict re-parse round-trip check, and the previous file
content is saved to `loading_order.json.bak` first. Workshop entries (absolute
paths) are never touched; only the exact `<Name>` / `<Name>|edit` string is
ever added or removed.

## -Status columns

| Column | Values |
|---|---|
| Built | `ok` / `STALE` (a source file is newer than the DLL) / `NOT BUILT` |
| DLL | deployed copy vs build: `ok` / `STALE` / `MISSING` |
| Shell | `ok` / `DIFFERS` (pending robocopy or mod_info changes) / `MISSING` |
| Registered | `position/total` + `|edit`, or `NOT REGISTERED` |
| WorkshopID | the ID, `(none)`, or `RESCUE <id>` (staged has an ID the repo lacks — deploy rescues it) |
| Stage | Workshop bundle DLL: `ok` / `STALE` / `none` |
| GameVer | `ok` / `LAGS (x.y.z.w)` vs the installed game |
| BadJson | count of files failing strict JSON validation |

The header also reports the installed game version, whether Ostranauts is
running, and loading_order.json health (top-level array, entry count, dead
absolute paths from unsubscribed Workshop items).

## Relationship to Ostrasort

deploy.ps1 owns **per-mod correctness** (build, validate, sync, register,
stage). [Ostrasort](../Ostrasort) owns **whole-list intelligence**: analyzing
all local + Workshop mods for data collisions and suggesting a load order.
Deploy appends fresh registrations at the end and never reorders — run
Ostrasort when order matters.

## Requirements

PowerShell 7+ (`#Requires -Version 7.0` — Windows PowerShell 5.1 lacks
`ConvertFrom-Json -NoEnumerate` and would corrupt loading_order.json).
.NET SDK for code mods. Game paths are set at the top of deploy.ps1.
