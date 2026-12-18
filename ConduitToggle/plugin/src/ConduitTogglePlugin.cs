using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace ConduitToggle
{
    /// <summary>
    /// One-key show/hide for installed power conduits. Press the toggle key (default CTRL+H) to
    /// hide every installed conduit; press it again to bring them back. Uses the game's own Vizor
    /// "Ceiling" mechanism (objects matching the TIsCeiling trigger are moved to the "Ship
    /// Offscreen" render layer), so it composes with the PDA Vizor app instead of fighting it.
    ///
    /// What the vanilla Vizor checkbox doesn't do, this does:
    ///   - the hidden state is persisted (BepInEx config) and survives game restarts;
    ///   - a background sweep re-hides conduits that the game re-shows (Vizor preset switches,
    ///     newly loaded/docked ships, freshly installed conduits);
    ///   - conduits auto-reveal while the PowerViz overlay is up (you're doing power work), then
    ///     re-hide when it closes;
    ///   - a conduit uninstalled while hidden is released back to the visible layer, so you never
    ///     end up with an invisible loose item (a quirk the vanilla toggle can cause);
    ///   - objects that match the trigger without being conduits (core data tags a battery-mode
    ///     reactor IsPowerConduit) are excluded, and kept visible even if the vanilla toggle hid
    ///     them.
    ///
    /// Harmony is only used for polish (classifying vanilla Vizor preset switches vs. direct
    /// CEILING-checkbox clicks, and keeping that checkbox visually in sync). If patching ever
    /// fails against a game update, the hotkey + sweep keep working without it.
    /// </summary>
    [BepInPlugin(PluginGuid, PluginName, PluginVersion)]
    public class ConduitTogglePlugin : BaseUnityPlugin
    {
        public const string PluginGuid = "com.taylan.ostranauts.conduittoggle";
        public const string PluginName = "Conduit Toggle";
        public const string PluginVersion = "0.1.4";

        internal static ManualLogSource Log;

        // ---- config ----
        private static ConfigEntry<KeyboardShortcut> _toggleKey;
        private static ConfigEntry<bool> _hiddenState;
        private static ConfigEntry<bool> _powerVizReveal;
        private static ConfigEntry<bool> _announce;
        private static ConfigEntry<float> _sweepInterval;
        private static ConfigEntry<string> _excludeConds;

        // ---- state ----
        // The user's choice (persisted). EffectiveHidden is what's actually applied right now,
        // which differs while the PowerViz overlay temporarily reveals conduits.
        internal static bool WantHidden;
        private static bool _powerRevealActive;
        internal static bool EffectiveHidden => WantHidden && !_powerRevealActive;

        // Everything we've put on the offscreen layer, so uninstalled conduits (no longer matching
        // the trigger) can be released instead of lingering invisible.
        private static readonly HashSet<CondOwner> Hidden = new HashSet<CondOwner>();

        // Parsed form of _excludeConds, rebuilt when the config string changes.
        private static string[] _excludeCache = new string[0];
        private static string _excludeCacheKey;

        private static int _layerDefault = -1;
        private static int _layerOffscreen = -1;
        private static bool _layersResolved;
        private static bool _layerWarningLogged;

        private float _timer;

        private void Awake()
        {
            Log = Logger;

            _toggleKey = Config.Bind(
                "General",
                "Toggle Key",
                new KeyboardShortcut(KeyCode.H, KeyCode.LeftControl),
                "Hotkey that hides/shows installed conduits. (Avoid ALT-based combos: ALT is the "
                + "game's interactable-highlight overlay.)");

            _hiddenState = Config.Bind(
                "General",
                "Conduits Hidden",
                false,
                "Current visibility state. Updated automatically when you use the hotkey (or the "
                + "Vizor CEILING checkbox) and persisted here so hidden conduits stay hidden "
                + "across sessions.");

            _powerVizReveal = Config.Bind(
                "General",
                "Reveal During PowerViz",
                false,
                "Temporarily show conduit sprites while the PowerViz overlay (moving power lines) "
                + "is active, then re-hide them when it closes. Off by default: the indicator "
                + "lines draw independently of the sprites, so power status stays readable over a "
                + "clean deck anyway.");

            _announce = Config.Bind(
                "General",
                "Announce In Message Log",
                true,
                "Post a short 'Conduits hidden/shown' line to the selected crew's message log on "
                + "toggle, so the current state is obvious even with no conduits on screen.");

            _sweepInterval = Config.Bind(
                "Advanced",
                "Sweep Interval Seconds",
                1.0f,
                new ConfigDescription(
                    "How often the background sweep re-applies the hidden state (catches ship "
                    + "loads, new installs and Vizor preset switches). Lower = snappier, higher = "
                    + "cheaper.",
                    new AcceptableValueRange<float>(0.25f, 10f)));

            _excludeConds = Config.Bind(
                "Advanced",
                "Exclude Conditions",
                "IsShipSpecialItem,IsPowerGen,IsCategoryFusionParts",
                "Comma-separated condition names. Anything the ceiling trigger matches that also "
                + "carries one of these is treated as 'not a conduit' and left visible. The default "
                + "covers reactors: core data tags a reactor in battery mode IsPowerConduit, which "
                + "makes the game's own ceiling mechanism (vanilla VIZOR CEILING included) hide the "
                + "reactor along with the cabling. Empty the value to hide everything the trigger "
                + "matches.");

            WantHidden = _hiddenState.Value;

            // Patching is polish, not a dependency: the hotkey + sweep must survive its failure.
            try
            {
                Harmony.CreateAndPatchAll(typeof(ConduitTogglePlugin).Assembly, PluginGuid);
            }
            catch (Exception e)
            {
                Log.LogWarning("Harmony patching failed (Vizor UI sync disabled, core toggle unaffected): " + e);
            }

            Log.LogInfo($"{PluginName} {PluginVersion} loaded. Toggle: {_toggleKey.Value}, start state: "
                        + (WantHidden ? "hidden" : "shown") + ".");
        }

        private void Update()
        {
            try
            {
                if (_toggleKey.Value.IsDown() && !IsTyping())
                {
                    ToggleFromHotkey();
                }

                // PowerViz auto-reveal: track the overlay and re-apply on transitions.
                bool reveal = _powerVizReveal.Value && CrewSim.PowerVizVisible;
                if (reveal != _powerRevealActive)
                {
                    _powerRevealActive = reveal;
                    if (WantHidden)
                    {
                        ApplyNow();
                    }
                }

                // Background sweep. While hidden this re-asserts the state (~once a second, the
                // same work as one vanilla checkbox click); while fully shown it's a no-op.
                _timer -= Time.unscaledDeltaTime;
                if (_timer <= 0f)
                {
                    _timer = Mathf.Max(0.25f, _sweepInterval.Value);
                    if (EffectiveHidden || Hidden.Count > 0)
                    {
                        Sweep();
                    }
                }
            }
            catch (Exception e)
            {
                Log.LogWarning("Update failed: " + e.Message);
            }
        }

        private static void ToggleFromHotkey()
        {
            WantHidden = !WantHidden;
            _hiddenState.Value = WantHidden; // BepInEx saves the config on set
            ApplyNow();
            Announce();
        }

        /// <summary>Adopt a state change made by clicking the vanilla Vizor CEILING checkbox.</summary>
        internal static void SetFromVizor(bool hidden)
        {
            if (WantHidden == hidden)
            {
                return;
            }
            WantHidden = hidden;
            _hiddenState.Value = hidden;
            ApplyNow();
            Announce();
        }

        /// <summary>Apply EffectiveHidden immediately and keep the Vizor checkbox display honest.</summary>
        internal static void ApplyNow()
        {
            Sweep();
            VizorPatches.SyncCeilingCheckbox();
        }

        // Mirrors PDAVisualisers.ToggleCeiling: swap the installed conduits among the TIsCeiling
        // matches between Default and "Ship Offscreen", minus the objects the exclusion list rules
        // out as non-conduits.
        private static void Sweep()
        {
            try
            {
                CrewSim sim = CrewSim.objInstance;
                if (sim == null || !sim.FinishedLoading || !ResolveLayers())
                {
                    return;
                }

                CondTrigger trigger = DataHandler.GetCondTrigger("TIsCeiling");
                if (trigger == null)
                {
                    return;
                }

                List<Ship> ships = CrewSim.GetAllLoadedShips();
                if (ships == null)
                {
                    return;
                }

                string[] excluded = ExcludedConds();
                var conduits = new List<CondOwner>();
                var strays = new List<CondOwner>();
                var fixtures = new List<CondOwner>();
                foreach (Ship ship in ships)
                {
                    if (ship == null)
                    {
                        continue;
                    }
                    List<CondOwner> cos = ship.GetCOs(trigger, bSubObjects: true, bAllowDocked: true, bAllowLocked: true);
                    if (cos == null)
                    {
                        continue;
                    }
                    foreach (CondOwner co in cos)
                    {
                        if (co == null)
                        {
                            continue;
                        }
                        if (HasAnyCond(co, excluded))
                        {
                            strays.Add(co);
                        }
                        else if (IsInstalledConduit(co))
                        {
                            conduits.Add(co);
                        }
                        else
                        {
                            fixtures.Add(co);
                        }
                    }
                }

                if (EffectiveHidden)
                {
                    foreach (CondOwner co in conduits)
                    {
                        co.gameObject.layer = _layerOffscreen;
                        Hidden.Add(co);
                    }
                    ReleaseStale(conduits);
                }
                else
                {
                    foreach (CondOwner co in conduits)
                    {
                        Reveal(co);
                    }
                    // Other ceiling objects are never hidden by this mod, but a direct click on the
                    // CEILING checkbox hides them through vanilla, and the click is adopted as this
                    // toggle. Showing the ceiling again brings them back too, so the checkbox state
                    // stays true to what is on screen. Not during a PowerViz reveal, which lifts the
                    // conduit hiding only for as long as the overlay is up.
                    if (!WantHidden)
                    {
                        foreach (CondOwner co in fixtures)
                        {
                            Reveal(co);
                        }
                    }
                    foreach (CondOwner co in Hidden)
                    {
                        Reveal(co);
                    }
                    Hidden.Clear();
                }

                // Excluded objects are never ours to hide, and the vanilla CEILING checkbox hides
                // them anyway (a battery-mode reactor matches the trigger), so pull them back to
                // the visible layer whichever way our own toggle is set.
                foreach (CondOwner co in strays)
                {
                    Reveal(co);
                }
            }
            catch (Exception e)
            {
                Log.LogWarning("Sweep failed (game state changing?): " + e.Message);
            }
        }

        // Anything we hid that no longer matches the trigger (e.g. a conduit uninstalled back to a
        // loose item) gets its visible layer back, then drops off the books. Dead refs drop too.
        private static void ReleaseStale(List<CondOwner> matches)
        {
            if (Hidden.Count == 0)
            {
                return;
            }
            var current = new HashSet<CondOwner>(matches);
            List<CondOwner> stale = null;
            foreach (CondOwner co in Hidden)
            {
                if (co == null)
                {
                    (stale ?? (stale = new List<CondOwner>())).Add(co);
                }
                else if (!current.Contains(co))
                {
                    Reveal(co);
                    (stale ?? (stale = new List<CondOwner>())).Add(co);
                }
            }
            if (stale != null)
            {
                foreach (CondOwner co in stale)
                {
                    Hidden.Remove(co);
                }
            }
        }

        private static void Reveal(CondOwner co)
        {
            if (co != null && co.gameObject.layer == _layerOffscreen)
            {
                co.gameObject.layer = _layerDefault;
            }
        }

        // TIsCeiling is "IsCeiling OR (IsPowerConduit AND IsInstalled)". Ostranauts 1.1.0.0 puts
        // IsCeiling on the overhead lights (ItmLitCeiling1x1*), loose ones included, so the trigger
        // alone would hide every overhead light, leave them unclickable, and turn a loose one on the
        // deck into invisible floor loot. This mod hides installed conduits only.
        private static bool IsInstalledConduit(CondOwner co)
        {
            return co.HasCond("IsPowerConduit") && co.HasCond("IsInstalled");
        }

        // Core data also hangs IsPowerConduit on more than cabling: all three battery-mode reactors
        // carry it, so both this mod and the vanilla CEILING checkbox would otherwise hide a running
        // reactor core. Rather than hard-code item names, disqualify the conditions no conduit has.
        private static bool HasAnyCond(CondOwner co, string[] conds)
        {
            for (int i = 0; i < conds.Length; i++)
            {
                if (co.HasCond(conds[i]))
                {
                    return true;
                }
            }
            return false;
        }

        private static string[] ExcludedConds()
        {
            string raw = _excludeConds.Value ?? string.Empty;
            if (raw == _excludeCacheKey)
            {
                return _excludeCache;
            }

            var parsed = new List<string>();
            foreach (string part in raw.Split(','))
            {
                string name = part.Trim();
                if (name.Length > 0)
                {
                    parsed.Add(name);
                }
            }
            _excludeCache = parsed.ToArray();
            _excludeCacheKey = raw;
            return _excludeCache;
        }

        private static bool ResolveLayers()
        {
            if (_layersResolved)
            {
                return true;
            }
            _layerDefault = LayerMask.NameToLayer("Default");
            _layerOffscreen = LayerMask.NameToLayer("Ship Offscreen");
            if (_layerDefault < 0 || _layerOffscreen < 0)
            {
                if (!_layerWarningLogged)
                {
                    _layerWarningLogged = true;
                    Log.LogError("Could not resolve render layers (Default="
                                 + _layerDefault + ", Ship Offscreen=" + _layerOffscreen
                                 + "); conduit hiding disabled.");
                }
                return false;
            }
            _layersResolved = true;
            return true;
        }

        private static bool IsTyping()
        {
            try
            {
                return CrewSim.Typing;
            }
            catch
            {
                return false;
            }
        }

        private static void Announce()
        {
            if (!_announce.Value)
            {
                return;
            }
            try
            {
                CondOwner crew = CrewSim.GetSelectedCrew();
                if (crew != null)
                {
                    crew.LogMessage(WantHidden ? "Conduits hidden." : "Conduits shown.", "Neutral", crew.strID);
                }
            }
            catch
            {
                // cosmetic only
            }
        }
    }

    /// <summary>
    /// Vizor UI integration. Two jobs:
    ///  1. Classify calls to PDAVisualisers.ToggleCeiling: preset switches / cartridge configs are
    ///     "programmatic" (the user's hidden choice must survive them), a bare call is a direct
    ///     click on the CEILING checkbox (adopt it as if the hotkey was pressed).
    ///  2. Keep the CEILING checkbox displaying the real state via SetToggleWithoutNotify.
    /// </summary>
    internal static class VizorPatches
    {
        private static PDAVisualisers _instance;
        private static readonly FieldInfo ToggleCeilingField =
            AccessTools.Field(typeof(PDAVisualisers), "_toggleCeiling");

        private static int _programmaticDepth;
        internal static bool Programmatic => _programmaticDepth > 0;

        internal static void Remember(PDAVisualisers instance)
        {
            if (instance != null)
            {
                _instance = instance;
            }
        }

        internal static void SyncCeilingCheckbox()
        {
            try
            {
                PDAVisualisers viz = _instance;
                if (viz == null)
                {
                    viz = UnityEngine.Object.FindAnyObjectByType<PDAVisualisers>(FindObjectsInactive.Include);
                    _instance = viz;
                }
                if (viz == null || ToggleCeilingField == null)
                {
                    return;
                }
                if (ToggleCeilingField.GetValue(viz) is Toggle chk)
                {
                    CrewSim.SetToggleWithoutNotify(chk, !ConduitTogglePlugin.EffectiveHidden);
                }
            }
            catch
            {
                // cosmetic only
            }
        }

        // Flag every code path that drives the ceiling toggle programmatically. The Unity Toggle
        // fires ToggleCeiling from inside these frames (presets assign _toggleCeiling.isOn), so a
        // depth counter cleanly separates them from direct user clicks.
        [HarmonyPatch]
        private static class ProgrammaticFlagPatch
        {
            private static IEnumerable<MethodBase> TargetMethods()
            {
                string[] names =
                {
                    "PresetSimple", "PresetDefault", "PresetPower", "PresetDamage",
                    "PresetMass", "PresetPrice", "PresetHeat", "PresetPressure",
                    "ResolveCustomInfo",
                };
                foreach (string name in names)
                {
                    MethodBase method = AccessTools.Method(typeof(PDAVisualisers), name);
                    if (method != null)
                    {
                        yield return method;
                    }
                    else
                    {
                        ConduitTogglePlugin.Log.LogWarning("PDAVisualisers." + name + " not found; skipping flag patch.");
                    }
                }
            }

            private static void Prefix(PDAVisualisers __instance)
            {
                Remember(__instance);
                _programmaticDepth++;
            }

            private static void Finalizer()
            {
                _programmaticDepth--;
            }
        }

        [HarmonyPatch(typeof(PDAVisualisers), nameof(PDAVisualisers.ToggleCeiling))]
        private static class ToggleCeilingPatch
        {
            private static void Postfix(PDAVisualisers __instance, bool value)
            {
                Remember(__instance);
                if (Programmatic)
                {
                    // A preset switch (or cartridge config) just re-shared/re-hid the ceiling
                    // layer wholesale; immediately re-assert the user's choice.
                    if (ConduitTogglePlugin.WantHidden && value)
                    {
                        ConduitTogglePlugin.ApplyNow();
                    }
                    return;
                }

                // Direct CEILING checkbox click. Ignore UI-init noise before the game is up.
                CrewSim sim = CrewSim.objInstance;
                if (sim == null || !sim.FinishedLoading)
                {
                    return;
                }
                ConduitTogglePlugin.SetFromVizor(!value);
            }
        }
    }
}
