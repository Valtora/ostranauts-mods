# What a game update does to built plugins

Read this when a game update lands, or when players report `MissingMethodException`,
`MissingFieldException` or `TypeLoadException` from a mod.

## A source-compatible change still breaks a built DLL

Ostranauts 1.0.1.3 (2026-09-15) changed `DataHandler.GetCondTrigger(string)` to
`GetCondTrigger(string strName, bool bClone = true)`. Every mod that called it still compiled
unchanged, because C# fills in an optional argument at the call site. But a DLL built against
the old game binds to the exact old signature, so it failed at runtime with
`Method not found: CondTrigger DataHandler.GetCondTrigger(string)`. Seven of the mods broke at
once, along with most third-party mods.

The same applies to any added optional parameter, changed return type, or member moved to a
base class. A player report of many mods failing together after a game update means this, not
a bug in one mod.

A field turned into a property breaks in both directions. 1.0.1.10 made `CondOwner.objCOParent`
a property, so a DLL built before it reads a field that no longer exists there, and one built on
it calls a getter that older builds lack. Rebuilding cannot serve both. Resolve the member at
runtime instead: ShipsWater's `DrinkPatch.Parent` binds a delegate to the getter or the field,
whichever the running game has.

## try/catch does not contain it

The exception is raised when the runtime JIT-compiles the method that makes the call, before
any of that method's body runs. It therefore surfaces in the caller, outside the calling
method's own try/catch. A player's stack trace names the caller one level up (ShipsWater's
trace named `Plugin.Update`, not the plumbing method that made the call).

When that caller is a Harmony prefix or postfix, the exception escapes into the game's patched
method. ShipsWater patches `CondOwner.ModeSwitch`, and a broken build there was the likely
cause of saves failing to load. So a binary break in a Harmony hook can break saves, not just
the mod's feature.

## The fix is a rebuild, and the check is mechanical

1. Let Steam finish the update. `steamapps\appmanifest_1022980.acf` with `StateFlags` 6 means
   an update is still pending, and `Assembly-CSharp.dll`'s date shows which build is installed.
   Read the version from `globalgamemanagers`, as in [mods.md](mods.md).
2. Rebuild every code mod against the new `Assembly-CSharp.dll`. A clean compile fixes every
   direct call whose source is still valid.
3. Check what the compiler cannot. Harmony targets given as strings, Harmony's
   parameter-name injection (a `Prefix(CondOwner co)` needs the target to have a parameter
   named `co`), and `AccessTools.Field` / `Type.GetField` names are all resolved at runtime.
   [tools/RefCheck](../tools/RefCheck) does this: it loads each built DLL with Mono.Cecil
   against the installed game assembly, calls `Resolve()` on every member reference into
   `Assembly-CSharp`, resolves each `[HarmonyPatch]` target and its injected parameter names,
   and lists every reflected name with what it finds on the game type. Run it on the old DLLs
   first to see exactly what broke, and on the new ones to prove the fix:

   ```powershell
   dotnet run -c Release --project ModTools\tools\RefCheck              # every deployed mod DLL
   dotnet run -c Release --project ModTools\tools\RefCheck -- <a.dll>   # specific builds
   ```

   It exits 1 on any unresolved reference or patch target. Its `REFLECT` lines need reading
   against the source, because a reflected name that is missing is a break only where the code
   has no fallback: HandsFreeLamp's `GetProperty("ArmRLamp")` is missing on purpose from
   1.0.1.6 on, behind a `SetVis` lookup that succeeds. Patches whose targets are chosen at
   runtime (`TargetMethods()`, ShipsWater's `DrinkPatch.Install`) are not covered; read those
   against the decompile.

   RefCheck proves a mod still binds. It cannot see the game change what a method does, so a
   clean run says nothing about behaviour. Read the new decompile of every method a mod patches,
   and of whatever those methods call, against what the mod assumes of it. HandsFreeLamp 0.9.0
   passed RefCheck on 1.1.0.0, and its belt light still went dark in lit rooms, because 1.1 added
   a step to the end of the very `Crew.Update` it postfixes (see the 1.1.0.4 section below).
4. Diff every vanilla entry a mod overrides against the new `StreamingAssets\data`. The mod's
   entry should still contain everything in the vanilla one apart from its own intended edits,
   or the mod reverts a change the developers made. ShipsWater's `ItmToilet01` override went
   without vanilla's 1.0.1.7 `IsNotValidDrop` until 0.16.11.
5. Diff the mods' installables against vanilla's for the same job type. Copied fields go stale
   the same way, and the progress loot sets how fast a job runs ([item-lifecycle.md](item-lifecycle.md),
   gap 3).
6. Bump the mod version, and deploy published mods with `-Workshop` so the staged upload
   bundle carries the rebuilt DLL. Raise `strGameVersion` only to the oldest build the new
   DLL supports, and only once that build is public: a version newer than a player's game
   makes FFU skip the mod's data ([mods.md](mods.md)).

No copy of the previous game build is kept on this machine, and Steam overwrites the install,
so the comparison runs forward: the new decompile and data against each mod's own record of
what it relied on. Steam rewrites only the files that changed, so `LastWriteTime` under
`StreamingAssets\data` lists what an update touched. `ilspycmd -p -o <dir> -r <Managed>
<Managed>\Assembly-CSharp.dll` gives a project-shaped decompile to read against.

## 1.1.0.0 (public_test, 2026-11-16)

RefCheck resolved every reference in all five mods. What changed for them was data and
behaviour: the suit line was replaced (HandsFreeLamp 0.9.0), the overhead lights joined
`TIsCeiling` (ConduitToggle 0.1.4), and every vanilla job moved onto faster progress loots,
which ShipsWater 0.16.11, TestudoSafePump 0.3.7 and HandsFreeLamp 0.9.0 now follow at load.
TileCounter needed nothing.

## 1.1.0.4 (public branch, installed 2026-11-20)

1.1 reached the public branch; players were reporting it from 2026-11-18. `Crew.cs` and
`Visibility.cs` are unchanged from 1.1.0.0, but one 1.1.0.0 behaviour change was missed then.
`Crew.Update` now ends with `CheckLightVisibility`: while any static light covers a crew member,
every crew lamp in `Crew._visDict` not marked `SkipOverride` is force-disabled, and only the two
hand lamps are marked. That takes out the suit headlamp, the wrist PDA glow and any mod light
built on a crew lamp, in vanilla as much as with mods. HandsFreeLamp 0.9.1 marks its
`IsCrewArmRLamp` belt light exempt.
