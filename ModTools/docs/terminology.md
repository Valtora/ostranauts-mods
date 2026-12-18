# Naming game concepts

Do not coin terms or jargon for anything in Ostranauts. If a word does not appear in the
game, in the game's data or decompiled code, or in the author's own usage, do not use it.
Where the right term is unclear, describe the thing plainly and generically instead of naming
it.

An invented name reads as authoritative and then propagates into commit messages, docs,
changelog entries and user-facing text, where players and modders have to reconcile it
against a game that never used it. It also hides the fact that the writer was guessing.

Grep the data under `Ostranauts_Data\StreamingAssets\data` and the decompile before naming
anything. Then keep the two vocabularies apart and say which is which:

- **What players see.** `MTT` is the game's "mega tool tip". This is the register for
  changelog entries, release notes and anything in an application's UI.
- **What the code calls it.** `Mortorq` is the internal name for an action needing a
  screwdriver or drill, and never appears in game. Fine in code comments and internals
  docs, wrong in anything a player reads, where it is "requires a screwdriver or drill".

Applies to every Ostranauts repository: the [mods](mods.md), this tool, and the standalone
applications Ostraplan and Ostrasort.
