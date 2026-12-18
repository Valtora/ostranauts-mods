using System;
using System.Collections.Generic;
using System.Text;
using Ostranauts.Condowner;

namespace ShipsWater
{
    // Makes the shower the crew's preferred way to clean up, and removes the sink's water-wash.
    //
    // Ostranauts drives autonomous hygiene through a *learned* interaction scorer
    // (CondOwner.GetMove2): when StatHygiene becomes a priority, it walks the character's
    // mapIAHist["StatHygiene"] and picks an interaction to satisfy it. Two facts from the decompiled
    // GetMove2 shape everything here:
    //
    //   1. A candidate is only ever considered if it already has a NEGATIVE-average entry in that
    //      history (fAverage < 0), is a bOpener, is NOT bHumanOnly, and its CTTestUs passes. A
    //      brand-new interaction (SeekShower) with no history is structurally unselectable - there
    //      is no exploration path (the random-trainer block is dead code). So the shower can only be
    //      auto-chosen if we SEED it. Vanilla crew never sink-wash for exactly this reason:
    //      SeekHygieneWater is absent from the shipped human profile ("Abner"); only the wipe
    //      (SeekHygiene) is present.
    //
    //   2. GetMove2 commits to the FIRST candidate in its list that has a reachable target, then
    //      breaks. That list is NOT the history dictionary's order: each entry is inserted at the
    //      FRONT when its average is <= the current head (and otherwise only appended, on a 20%
    //      roll), so the head is always the MOST NEGATIVE entry, with a tie going to whichever was
    //      seeded last. Preference is therefore decided by magnitude first and seeding order only
    //      as the tie-break. Seeding the shower first but LESS negative than the wipe - which is
    //      what this did until v0.15.0 - put the wipe (and any learned entry more negative still,
    //      such as ACTSeekHygieneAllowTrash at circa -45) ahead of it, so crew reached for a wipe
    //      whenever one was to hand and only showered when no wipe target qualified: the exact
    //      inverse of the intent, and the likely cause of the long-standing "crew keep wiping"
    //      reports. SeedHygiene now gives BOTH openers the same average, pinned strictly more
    //      negative than every other learned hygiene entry, and seeds the shower LAST, which
    //      resolves the candidate list to [SeekShower, SeekHygiene, ...] deterministically: the
    //      shower is chosen whenever it has a usable target, and the wipe is still in the list as
    //      the guaranteed fallback when it does not (dry tanks / no shower / unreachable).
    //      GetCOScore contributes 0 for a seeded entry (empty mapScores), so the selection score is
    //      exactly the average we set. Both the tie-break and the surviving fallback rely on
    //      Dictionary<> iterating a freshly-built, append-only map in insertion order, which Mono
    //      does in practice; verify in-game after a game/Unity update.
    //
    // Every new human clones the "Abner" profile (PersonSpec.MakeCondOwner, a deep CondHistory.Clone
    // per stat), so seeding that profile gives new crew the right initial state; a per-tick pass then
    // RE-ASSERTS the policy on every living crew member (covering loaded saves, and stopping the
    // engine's own reinforcement from eventually inverting the shower/wipe order - see SeedPerson).
    // Both are cheap.
    //
    // Balance > Crew Prefer Shower (default on) switches both off, live. Off puts the profile's
    // StatHygiene history back exactly as it was loaded (captured per profile instance before the
    // first seed; nothing else ever writes to it, because crew get deep clones), so crew created
    // afterwards start as in the base game. Crew already aboard the player's ships are unpinned once:
    // the per-tick pass removes our SeekShower entry and puts the profile's own SeekHygiene back
    // (UnpinPerson), and from then on the engine's normal learning runs untouched. The sink
    // water-wash strip is a separate behaviour and runs either way.
    internal static class Hygiene
    {
        private const string Personality = "Abner";                 // the single shipped human AI profile new crew clone
        private const string StatHygiene = "StatHygiene";
        private const string SeekShower = "SeekShower";             // our shower opener (preferred)
        private const string SeekHygiene = "SeekHygiene";          // the wipe's opener (kept as the fallback)
        private const string SeekHygieneWater = "SeekHygieneWater"; // the sink water-wash we remove
        private const string SinkCT = "TIsSink01Installed";

        // Read-only condtrig/cond names the opt-in diagnostic (Diagnose) uses to explain, in a live
        // test, why a dirty crew member did or did not have the shower as a usable option.
        private const string ShowerInstalledCT = "TIsShower01Installed";
        private const string ShowerReadyCond = "IsShowerReady";
        private const string NotGoodHygieneCT = "THasNotGoodHygiene"; // fires when StatHygiene >= 24 (no DcHygiene01)

        // Per-crew last-logged diagnostic signature, so Hygiene AI Debug logs only when a crew member's
        // shower situation actually changes - not every tick as their hygiene level drifts.
        private static readonly Dictionary<string, string> _lastDiag = new Dictionary<string, string>();

        // How far below the crew member's most negative OTHER learned hygiene entry the two pinned
        // openers sit (see note 2). A fixed pair of magnitudes cannot work: the engine keeps
        // reinforcing whatever the crew actually do, so a learned entry drifts arbitrarily negative
        // (ACTSeekHygieneAllowTrash is routinely circa -45) and would overtake any constant we chose.
        // The pin is therefore computed per crew member, every tick, from what they have actually
        // learned. The margin only has to be non-zero; 10 keeps the logged numbers legible.
        private const float PinMargin = 10f;

        // The profile's StatHygiene history as loaded, tied to the profile instance it was read from so
        // a data reload (a new instance) is recaptured and our own seed never is. _profileOriginal is
        // null when the loaded profile had no StatHygiene history at all.
        private static JsonAIPersonality _profile;
        private static CondHistory _profileOriginal;
        private static string _lastProfileNote;

        internal static bool Enabled => Plugin.CrewPreferShower == null || Plugin.CrewPreferShower.Value;

        internal static void Install()
        {
            DataHandler.LoadComplete = (Action)Delegate.Combine(DataHandler.LoadComplete, new Action(ApplyProfile));
            if (DataHandler.bLoaded)
            {
                ApplyProfile();
            }
        }

        // Seed the shared "Abner" human profile so every crew member made afterwards inherits the
        // shower preference through MakeCondOwner's clone, or, with Crew Prefer Shower off, put the
        // profile back as it was loaded. Idempotent, so it doubles as the setting's live handler.
        internal static void ApplyProfile()
        {
            if (!ModData.Loaded)
            {
                return;
            }
            try
            {
                JsonAIPersonality abner;
                if (DataHandler.dictAIPersonalities == null
                    || !DataHandler.dictAIPersonalities.TryGetValue(Personality, out abner)
                    || abner == null || abner.mapIAHist2 == null)
                {
                    Plugin.Log.LogWarning("Hygiene: AI profile '" + Personality + "' missing; shower preference not seeded for new crew.");
                    return;
                }
                if (!ReferenceEquals(abner, _profile))
                {
                    CondHistory loaded;
                    abner.mapIAHist2.TryGetValue(StatHygiene, out loaded);
                    _profile = abner;
                    _profileOriginal = loaded;
                }

                string note;
                if (Enabled)
                {
                    SeedHygiene(abner.mapIAHist2);
                    note = "Hygiene: seeded the shower into the '" + Personality + "' profile (new crew will prefer it over wipes).";
                }
                else
                {
                    if (_profileOriginal != null)
                    {
                        abner.mapIAHist2[StatHygiene] = _profileOriginal;
                    }
                    else
                    {
                        abner.mapIAHist2.Remove(StatHygiene);
                    }
                    note = "Hygiene: Crew Prefer Shower is off; the '" + Personality + "' profile is as loaded, and crew "
                        + "aboard your ships are unpinned on the next plumbing update.";
                }
                if (note != _lastProfileNote)
                {
                    _lastProfileNote = note;
                    Plugin.Log.LogInfo(note);
                }
            }
            catch (Exception e)
            {
                Plugin.Log.LogError("Hygiene: failed to update the AI profile: " + e);
            }
        }

        // Per tick: re-assert the shower policy on the captain and every human aboard the player's
        // ships (PlayerShips; covers save-loaded crew, and pins the policy against the engine's
        // reinforcement - see SeedPerson), and strip the water-wash option from those ships' sinks.
        // With Crew Prefer Shower off the same pass unpins each of them once instead (UnpinPerson).
        // Cheap: a handful of crew, tiny per-stat maps.
        internal static void Run()
        {
            try
            {
                List<Ship> ships = PlayerShips.Loaded();
                if (ships.Count == 0)
                {
                    return;
                }

                bool pin = Enabled;
                ApplyPolicy(CrewSim.coPlayer, pin);
                CondTrigger sinkCT = ModData.Trigger(SinkCT);
                bool debug = Plugin.HygieneDebug != null && Plugin.HygieneDebug.Value;
                foreach (Ship ship in ships)
                {
                    // Per ship, so one ship that throws cannot leave the others' crew unpinned.
                    try
                    {
                        RunShip(ship, sinkCT, debug, pin);
                    }
                    catch (Exception e)
                    {
                        Plugin.Log.LogError("Hygiene tick failed on " + ship.strRegID + ": " + e);
                    }
                }
            }
            catch (Exception e)
            {
                Plugin.Log.LogError("Hygiene tick failed: " + e);
            }
        }

        private static void RunShip(Ship ship, CondTrigger sinkCT, bool debug, bool pin)
        {
            List<CondOwner> people = ship.GetPeople(false);
            if (people != null)
            {
                foreach (CondOwner p in people)
                {
                    ApplyPolicy(p, pin);
                }
            }

            if (sinkCT != null)
            {
                // bSubObjects:false - installed sinks are top-level; no need to walk every container.
                List<CondOwner> sinks = ship.GetICOs1(sinkCT, false, false, true);
                if (sinks != null)
                {
                    foreach (CondOwner sink in sinks)
                    {
                        StripSinkWash(sink);
                    }
                }
            }

            if (debug)
            {
                Diagnose(ship, people);
            }
        }

        // Opt-in ("Hygiene AI Debug"). For each DIRTY player-ship human, log one line explaining whether
        // the shower was actually a usable option the moment we looked, and their learned hygiene
        // preference order - so a live test turns a vague "crew keep wiping" report into a precise cause.
        //
        // GetMove2 picks the FIRST hygiene interaction (in the candidate order PrefOrder replays) that
        // has a valid, non-busy, reachable target, so the wipe wins ONLY when the shower is not that.
        // This reports the four
        // causes we can read without disturbing anything: no shower built, no shower water-ready (tanks
        // below one wash), every shower busy (in use), or on the Work shift (self-care is deferred to
        // off-duty hours - not a mod fault). Everything here is READ-ONLY: HasCond / bBusy / GetCondAmount
        // / a logOutcome:false condtrig test. It deliberately does NOT call CheckWalk or Interaction.
        // Triggered - both mutate state (CheckWalk queues a Walk and moves the crew; Triggered can reserve
        // items), which would make merely observing the crew change their behaviour. Reachability and the
        // 60s recently-tried bench are therefore the "ready+free but still wiped" residual, called out as
        // such. If the printed order does NOT start with SeekShower, that is a real ordering fault.
        private static void Diagnose(Ship ship, List<CondOwner> people)
        {
            CondTrigger dirtyCT = ModData.Trigger(NotGoodHygieneCT);
            if (dirtyCT == null)
            {
                return;
            }

            // Census the ship's showers once: how many are installed, water-ready, and free (not in use).
            CondTrigger showerCT = ModData.Trigger(ShowerInstalledCT);
            List<CondOwner> showers = showerCT != null ? ship.GetICOs1(showerCT, false, false, true) : null;
            int installed = showers != null ? showers.Count : 0;
            int ready = 0;
            int free = 0;
            if (showers != null)
            {
                foreach (CondOwner s in showers)
                {
                    if (s == null || !s.HasCond(ShowerReadyCond))
                    {
                        continue;
                    }
                    ready++;
                    if (!s.bBusy)
                    {
                        free++;
                    }
                }
            }

            HashSet<string> seen = new HashSet<string>();
            List<CondOwner> all = new List<CondOwner>();
            // The captain only against the ship they are standing on, so with two player ships their
            // line is not logged against each ship's shower census in turn.
            if (CrewSim.coPlayer != null && CrewSim.coPlayer.ship == ship)
            {
                all.Add(CrewSim.coPlayer);
            }
            if (people != null)
            {
                all.AddRange(people);
            }

            foreach (CondOwner co in all)
            {
                if (co == null || co.mapIAHist == null || co.HasCond("IsRobot") || co.strID == null || !seen.Add(co.strID))
                {
                    continue;
                }
                if (!dirtyCT.Triggered(co, null, false))
                {
                    _lastDiag.Remove(co.strID); // clean now; next dirty episode logs fresh
                    continue;
                }

                int shift = co.jsShiftLast != null ? co.jsShiftLast.nID : 0;
                string shiftName = shift == 2 ? "WORK" : (shift == 1 ? "SLEEP" : "FREE");

                string verdict;
                if (installed == 0)
                {
                    verdict = "WIPE (no shower installed)";
                }
                else if (ready == 0)
                {
                    verdict = "WIPE (no shower water-ready: tanks below one wash)";
                }
                else if (free == 0)
                {
                    verdict = "WIPE (every shower busy / in use)";
                }
                else
                {
                    verdict = "SHOWER AVAILABLE (ready+free; if still wiping: target unreachable or benched 60s after a failed reach)";
                }
                if (shift == 2)
                {
                    verdict = "self-care deferred - on WORK shift (crew only auto-wash off-duty); " + verdict;
                }
                if (!Enabled)
                {
                    verdict = "Crew Prefer Shower is off (crew wash the vanilla way); " + verdict;
                }

                string pref = PrefOrder(co);
                string sig = shiftName + "|" + verdict + "|" + pref + "|" + installed + "/" + ready + "/" + free;
                string prev;
                if (_lastDiag.TryGetValue(co.strID, out prev) && prev == sig)
                {
                    continue; // unchanged since last log
                }
                _lastDiag[co.strID] = sig;

                double hyg = co.GetCondAmount("StatHygiene");
                Plugin.Log.LogInfo("Hygiene[" + Name(co) + "]: level=" + hyg.ToString("0.0")
                    + " shift=" + shiftName
                    + " | showers installed=" + installed + " ready=" + ready + " free=" + free
                    + " | " + verdict
                    + " | pref=[" + pref + "]");
            }
        }

        // The crew member's StatHygiene interactions in the order GetMove2 will EVALUATE them, first
        // four with their averages. Not raw dictionary order: the engine front-inserts each entry
        // whose average is <= the current head, so this replays that rule over the history (only
        // entries with a negative average are candidates at all). The one thing it does not model is
        // the engine's 20% roll for appending a less negative entry, so a tail entry shown here may
        // be absent from a given evaluation; the head, which is what decides the choice, is exact.
        //
        // A correctly pinned crew reads "SeekShower(-55.5), SeekHygiene(-55.5), ..." - equal
        // magnitudes, shower first, and both below every other entry. Anything else at the head is
        // the ordering fault to chase.
        private static string PrefOrder(CondOwner co)
        {
            CondHistory ch;
            if (co.mapIAHist == null || !co.mapIAHist.TryGetValue(StatHygiene, out ch)
                || ch == null || ch.mapInteractions == null)
            {
                return "none";
            }
            List<InteractionHistory> order = new List<InteractionHistory>();
            foreach (KeyValuePair<string, InteractionHistory> kv in ch.mapInteractions)
            {
                if (kv.Value == null || kv.Value.fAverage >= 0f)
                {
                    continue; // GetMove2 only ever considers negative-average entries
                }
                if (order.Count == 0 || kv.Value.fAverage <= order[0].fAverage)
                {
                    order.Insert(0, kv.Value);
                }
                else
                {
                    order.Add(kv.Value);
                }
            }
            if (order.Count == 0)
            {
                return "none";
            }
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < order.Count && i < 4; i++)
            {
                if (i > 0)
                {
                    sb.Append(", ");
                }
                sb.Append(order[i].strName).Append("(").Append(order[i].fAverage.ToString("0.0")).Append(")");
            }
            return sb.ToString();
        }

        private static string Name(CondOwner co)
        {
            return !string.IsNullOrEmpty(co.strNameFriendly) ? co.strNameFriendly : co.strName;
        }

        // Re-assert the shower policy on one living human. We PIN rather than seed-once because the
        // engine reinforces whatever the crew actually do (RememberInteractionEffect): a shower cleans
        // far more than a wipe, so repeated showering would drive SeekShower's average below
        // SeekHygiene's, and GetMove2's non-increasing candidate filter would then drop the wipe from
        // the list entirely - losing the fallback for when no shower is available (dry tanks / none
        // built / unreachable). Re-asserting each tick keeps SeekShower first and LESS negative than
        // the wipe for good. Robots use the "Robot" profile and have no StatHygiene, so they are
        // skipped; no other stat or interaction is touched, so normal learning continues everywhere
        // else. Runs on the game's own (single) thread, so it never races GetMove2.
        private static void SeedPerson(CondOwner co)
        {
            if (co == null || co.mapIAHist == null || co.HasCond("IsRobot"))
            {
                return;
            }
            SeedHygiene(co.mapIAHist);
        }

        private static void ApplyPolicy(CondOwner co, bool pin)
        {
            if (pin)
            {
                SeedPerson(co);
            }
            else
            {
                UnpinPerson(co);
            }
        }

        // Crew Prefer Shower off: undo our pin on one human, once. Only a SeekShower entry that still
        // carries our pin's signature is removed: one iteration and no cond scores, which MakeHistory
        // writes and the engine's RememberInteractionEffect never leaves (its first AddCondScore adds a
        // score entry), and which a save keeps (JsonInteractionHistory writes mapScores). The wipe
        // goes back to the profile's own loaded entry, or is dropped if the loaded profile had none.
        // Every other learned hygiene entry is kept as it is. After this the entry no longer matches,
        // so later learning, a player-ordered shower included, is never touched.
        private static void UnpinPerson(CondOwner co)
        {
            if (co == null || co.mapIAHist == null || co.HasCond("IsRobot"))
            {
                return;
            }
            CondHistory ch;
            InteractionHistory shower;
            if (!co.mapIAHist.TryGetValue(StatHygiene, out ch) || ch == null || ch.mapInteractions == null
                || !ch.mapInteractions.TryGetValue(SeekShower, out shower) || !IsOurPin(shower))
            {
                return;
            }
            CondHistory rebuilt = new CondHistory(StatHygiene);
            foreach (KeyValuePair<string, InteractionHistory> kv in ch.mapInteractions)
            {
                if (kv.Key != SeekShower && kv.Key != SeekHygiene)
                {
                    rebuilt.mapInteractions[kv.Key] = kv.Value;
                }
            }
            InteractionHistory wipe;
            if (_profileOriginal != null && _profileOriginal.mapInteractions != null
                && _profileOriginal.mapInteractions.TryGetValue(SeekHygiene, out wipe) && wipe != null)
            {
                rebuilt.mapInteractions[SeekHygiene] = wipe.Clone();
            }
            co.mapIAHist[StatHygiene] = rebuilt;
            _lastDiag.Remove(co.strID ?? "");
            if (Plugin.HygieneDebug != null && Plugin.HygieneDebug.Value)
            {
                Plugin.Log.LogInfo("Hygiene[" + Name(co) + "]: Crew Prefer Shower is off; shower preference removed, pref=[" + PrefOrder(co) + "]");
            }
        }

        private static bool IsOurPin(InteractionHistory h)
        {
            return h != null && h.nIterations == 1 && (h.mapScores == null || h.mapScores.Count == 0);
        }

        // Rebuild the StatHygiene history so GetMove2's candidate list resolves to
        // [SeekShower, SeekHygiene, ...everything else] (see note 2), preserving every other learned
        // hygiene interaction untouched. Three things do that, and all three are load-bearing:
        //   - the other learned entries are seeded FIRST, so neither pinned opener can be displaced
        //     from the head by an entry the crew reinforced later;
        //   - both openers get the SAME average, PinMargin below the most negative of those others,
        //     so each in turn satisfies GetMove2's "<= the current head" front-insert;
        //   - the shower is seeded LAST, so it wins the resulting tie and ends up at the head.
        // Rebuilding a fresh dictionary is what pins the insertion order this depends on.
        private static void SeedHygiene(Dictionary<string, CondHistory> hist)
        {
            if (hist == null)
            {
                return;
            }
            CondHistory old;
            hist.TryGetValue(StatHygiene, out old);

            // Learned hygiene entries that are not ours, and how negative the most negative one is.
            // Their values are never rewritten: normal learning continues everywhere except on the
            // two openers we own, and the pin simply tracks whatever they drift to.
            List<KeyValuePair<string, InteractionHistory>> others = new List<KeyValuePair<string, InteractionHistory>>();
            float mostNegative = 0f;
            if (old != null && old.mapInteractions != null)
            {
                foreach (KeyValuePair<string, InteractionHistory> kv in old.mapInteractions)
                {
                    if (kv.Key == SeekShower || kv.Key == SeekHygiene)
                    {
                        continue; // ours, re-stamped below
                    }
                    others.Add(kv);
                    if (kv.Value != null && kv.Value.fAverage < mostNegative)
                    {
                        mostNegative = kv.Value.fAverage;
                    }
                }
            }
            float pin = mostNegative - PinMargin;

            CondHistory rebuilt = new CondHistory(StatHygiene);
            foreach (KeyValuePair<string, InteractionHistory> kv in others)
            {
                rebuilt.mapInteractions[kv.Key] = kv.Value;
            }
            rebuilt.mapInteractions[SeekHygiene] = MakeHistory(SeekHygiene, pin);
            rebuilt.mapInteractions[SeekShower] = MakeHistory(SeekShower, pin);
            hist[StatHygiene] = rebuilt;
        }

        // fAverage = fTotalValue / nIterations; nIterations = 1 makes the average exactly avg, and the
        // empty mapScores means GetCOScore adds nothing, so the selection score is precisely avg.
        private static InteractionHistory MakeHistory(string name, float avg)
        {
            return new InteractionHistory(name) { nIterations = 1, fTotalValue = avg };
        }

        private static void StripSinkWash(CondOwner sink)
        {
            if (sink == null || sink.aInteractions == null)
            {
                return;
            }
            sink.aInteractions.Remove(SeekHygieneWater); // idempotent: Remove no-ops when absent
        }
    }
}
