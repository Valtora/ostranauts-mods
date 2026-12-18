using System;
using System.Collections.Generic;
using System.Globalization;
using BepInEx.Configuration;
using UnityEngine;

namespace ShipsWater
{
    // Keeps the numbers quoted in item descriptions and interaction tooltips in step with the config.
    //
    // The prose lives in the JSON and quotes each value at its shipped default ("holding 75 L",
    // "about 6 L per wash", "about 98% of what it processes", "about 130 L of waste water"), so a
    // no-BepInEx install still reads
    // correctly. With the plugin present, each rule below swaps the default's formatted text for the
    // live value's. The JSON stays the single source of the wording; only the number is ours.
    //
    // Three places carry the text, and each is re-stamped:
    //   - DataHandler.dictCOs / dictInteractions templates. CondOwner.SetData and new Interaction()
    //     copy strDesc / strTooltip from these, so anything spawned or loaded from a save afterwards
    //     gets the live number.
    //   - Live CondOwners in DataHandler.mapCOs. Their strDesc was copied at spawn and is what the
    //     mega tooltip's ItemModule prints, so a slider moved mid-game has to reach them directly.
    //
    // The originals are captured on every LoadComplete (a data reload rebuilds the templates from
    // JSON) and every apply substitutes from them, so repeated applies never compound.
    internal static class Descriptions
    {
        private sealed class Rule
        {
            internal ConfigEntryBase Entry;
            internal Func<float> Live;
            internal Func<float, string> Format;
            internal string[] COs;
            internal string[] Interactions;
        }

        // Built in Install, not a field initializer: the rules capture the config entries, and a type
        // without a static constructor may be initialised as early as the JIT of Plugin.Awake, before
        // a single entry is bound.
        private static Rule[] Rules = new Rule[0];

        private static Rule[] BuildRules() => new[]
        {
            TankRule(Plugin.SmallTankLitres, "ItmWaterTankSmall"),
            TankRule(Plugin.MediumTankLitres, "ItmWaterTankMedium"),
            TankRule(Plugin.LargeTankLitres, "ItmWaterTankLarge"),
            TankRule(Plugin.WasteTankLitres, "ItmWaterTankWaste"),
            TankRule(Plugin.MediumWasteTankLitres, "ItmWaterTankWasteMedium"),
            TankRule(Plugin.SmallWasteTankLitres, "ItmWaterTankWasteSmall"),
            new Rule
            {
                Entry = Plugin.ShowerWaterLitres,
                Live = Balance.ShowerLitres,
                Format = Litres,
                COs = Variants("ItmShower01"),
                Interactions = new[] { "SeekShower", "SeekShowerLowNeed" },
            },
            new Rule
            {
                Entry = Plugin.RecyclerRecovery,
                Live = () => Plugin.RecyclerRecovery.Value,
                Format = v => Mathf.RoundToInt(v * 100f).ToString(CultureInfo.InvariantCulture) + "%",
                COs = new[] { "ItmWaterRecycler", "ItmWaterRecyclerLoose" },
                Interactions = new string[0],
            },
            new Rule
            {
                Entry = Plugin.WaterFilterLife,
                Live = Balance.FilterLifeLitres,
                Format = Litres,
                COs = new[] { "ItmWaterFilterWater", "ItmWaterFilterWaterDmg" },
                Interactions = new string[0],
            },
        };

        private static readonly Dictionary<string, string> OriginalDesc = new Dictionary<string, string>();
        private static readonly Dictionary<string, string> OriginalTooltip = new Dictionary<string, string>();

        internal static void Install()
        {
            Rules = BuildRules();
            DataHandler.LoadComplete = (Action)Delegate.Combine(DataHandler.LoadComplete, new Action(OnLoadComplete));
            if (DataHandler.bLoaded)
            {
                OnLoadComplete();
            }
        }

        internal static bool Quotes(ConfigEntryBase entry)
        {
            for (int i = 0; i < Rules.Length; i++)
            {
                if (Rules[i].Entry == entry)
                {
                    return true;
                }
            }
            return false;
        }

        private static void OnLoadComplete()
        {
            OriginalDesc.Clear();
            OriginalTooltip.Clear();
            Apply();
        }

        // Idempotent: always substitutes into the captured original, never into already-stamped text.
        internal static void Apply()
        {
            if (!ModData.Loaded || DataHandler.dictCOs == null)
            {
                return;
            }
            try
            {
                var stamped = new Dictionary<string, string>();
                foreach (Rule rule in Rules)
                {
                    string from = rule.Format((float)rule.Entry.DefaultValue);
                    string to = rule.Format(rule.Live());

                    foreach (string name in rule.COs)
                    {
                        JsonCondOwner jco;
                        if (!DataHandler.dictCOs.TryGetValue(name, out jco) || jco == null)
                        {
                            continue;
                        }
                        string text = Substitute(OriginalDesc, name, jco.strDesc, from, to);
                        if (text != null)
                        {
                            jco.strDesc = text;
                            stamped[name] = text;
                        }
                    }

                    foreach (string name in rule.Interactions)
                    {
                        JsonInteraction ji;
                        if (DataHandler.dictInteractions == null || !DataHandler.dictInteractions.TryGetValue(name, out ji) || ji == null)
                        {
                            continue;
                        }
                        string text = Substitute(OriginalTooltip, name, ji.strTooltip, from, to);
                        if (text != null)
                        {
                            ji.strTooltip = text;
                        }
                    }
                }

                // Live objects copied their description at spawn. strCODef is the template name they
                // were built from (it falls back to strName), so it keys straight into what we stamped.
                if (DataHandler.mapCOs != null && stamped.Count > 0)
                {
                    foreach (CondOwner co in DataHandler.mapCOs.Values)
                    {
                        string text;
                        if (co != null && co.strCODef != null && stamped.TryGetValue(co.strCODef, out text))
                        {
                            co.strDesc = text;
                        }
                    }
                }
            }
            catch (Exception e)
            {
                Plugin.Log.LogError("Descriptions: failed to update item descriptions: " + e);
            }
        }

        // Returns the original with the default's text replaced by the live value's, or null when the
        // entry has no text. A missing default token means the JSON and the config default have drifted
        // apart, which would otherwise leave a stale number on screen with nothing in the log.
        private static string Substitute(Dictionary<string, string> originals, string name, string current, string from, string to)
        {
            string original;
            if (!originals.TryGetValue(name, out original))
            {
                if (string.IsNullOrEmpty(current))
                {
                    return null;
                }
                original = current;
                originals[name] = original;
                if (original.IndexOf(from, StringComparison.Ordinal) < 0)
                {
                    Plugin.Log.LogWarning($"Descriptions: '{name}' does not quote the default '{from}'; its text is left as shipped.");
                }
            }
            int at = original.IndexOf(from, StringComparison.Ordinal);
            return at < 0 ? original : original.Substring(0, at) + to + original.Substring(at + from.Length);
        }

        private static Rule TankRule(ConfigEntry<float> entry, string baseName)
        {
            return new Rule
            {
                Entry = entry,
                Live = () => Mathf.Max(1f, entry.Value), // the same floor Balance.TankCapacity applies
                Format = Litres,
                COs = Variants(baseName),
                Interactions = new string[0],
            };
        }

        // Every fixture ships as installed, loose, damaged and damaged-loose templates, all quoting
        // the same description.
        private static string[] Variants(string baseName)
        {
            return new[] { baseName, baseName + "Loose", baseName + "Dmg", baseName + "DmgLoose" };
        }

        // Matches the JSON's own style: thousands separator, no trailing ".0" ("2,000 L", "35 L", "7.5 L").
        private static string Litres(float v)
        {
            return v.ToString("#,##0.#", CultureInfo.InvariantCulture) + " L";
        }
    }
}
