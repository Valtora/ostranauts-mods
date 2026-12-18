# Writing Steam Workshop change notes

Player-facing mod text uses **in-game vocabulary, never code or tooling vocabulary**, and
runs about half the length an engineer's instinct produces.

The reader is a player, not a maintainer. A term they have never seen on screen reads as a
different game to the one they are playing, and it costs them the sentence it sits in. Length
compounds the same problem: change notes are skimmed in a Steam overlay, so a paragraph of
mechanism buys nothing that the first clause did not already deliver.

- Use the words the game's own UI uses. "Install" and "uninstall", not the tool that
  performs them (`mortorq` is a code and item term, not something a player says, see
  [terminology.md](terminology.md)). "Bash" is the in-game action for damaging an item, so
  use it rather than "wreck", "beat on" or "attack".
- Say what changed for the player first. Mechanism goes in a single following sentence if
  it earns one, and often it does not.
- Keep the explanation of *why the bug existed* to one sentence. "Repair jobs attach to one
  specific version of an item, and the safe pump only had one for the damaged unit while it
  was still bolted to a deck" is the whole of it. The engine's chain of ACT to mode switch
  to loot belongs in [item-lifecycle.md](item-lifecycle.md) and the repo CHANGELOG, not here.
- Credit the reporter by name, on the line about their bug, in a short "Thanks to X for
  that one."
- Drop the extra scaffolding: no "Already have one stuck in a locker?" style FAQ section,
  no restating the workaround players no longer need.
- Title is the version and a plain noun phrase naming the fix, for example
  "0.3.2 - Damaged State Repair Fix".

The repo `CHANGELOG.md` is the opposite document and keeps the full mechanism, the internal
names, and the reasoning. Do not let the two converge: `CHANGENOTES.bbcode` is written for
Steam and is allowed to say much less.

The author's edit of the 0.3.2 notes for TestudoSafePump is the reference sample. Match its
density before publishing any other mod's notes.
