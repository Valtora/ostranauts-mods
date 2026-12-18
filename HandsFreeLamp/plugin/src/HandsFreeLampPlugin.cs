using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace HandsFreeLamp
{
    /// <summary>
    /// Owns the behaviour of a work lamp clipped into a suit's "beltlamp" slot. Any work lamp, not
    /// just the vanilla Phoebus: lamps are matched on the conditions the engine's own condtrigs use,
    /// so a lamp added by another mod works with no coordination between the two mods.
    ///
    /// The data mod supplies only new objects: the slot itself, the on-body sprites, the lit color,
    /// and the on-state repair job. Everything that has to reach an existing game object goes
    /// through DefPatch, and everything the feature needs at runtime is here:
    ///   - the belt light itself, derived from live belt state every frame (see the patch), which
    ///     structurally fixes the "light stays on after the lamp is unclipped" bug;
    ///   - a continuous, belt-only wear-and-tear model (the lamp takes condition damage while it is
    ///     clipped on and lit — abrasion from being worn), instead of the old per-clip proxy;
    ///   - optional extra battery drain while belted.
    ///
    /// The light uses the engine's own crew "ArmRLamp" sphere (unused by the base game), so there is
    /// no conflict with the EVA headlamp, hand lamps, or wrist-PDA glow. From Ostranauts 1.1 it is also
    /// exempted from the engine's lit-area switch-off, the way the hand lamps are, so a clipped lamp
    /// behaves like the same lamp held in a hand.
    /// </summary>
    [BepInPlugin(Guid, Name, Version)]
    public class HandsFreeLampPlugin : BaseUnityPlugin
    {
        public const string Guid = "com.taylan.ostranauts.handsfreelamp";
        public const string Name = "Hands Free Lamp";
        public const string Version = "0.9.1";

        internal static ManualLogSource Log;

        internal static ConfigEntry<float> LightRadius;
        internal static ConfigEntry<float> FalloffZ;
        internal static ConfigEntry<int> Falloff;
        internal static ConfigEntry<bool> EnableWear;
        internal static ConfigEntry<float> WearRate;
        internal static ConfigEntry<bool> EnableExtraDrain;
        internal static ConfigEntry<float> DrainPerSecond;

        private void Awake()
        {
            Log = Logger;

            LightRadius = Config.Bind("Light", "Radius", 18f,
                "Radius of the clip-on lamp's glow. 18 matches a work lamp set on the floor; lower " +
                "values reach less far and cast shorter shadows that shift less as you move.");

            // Falloff shape of the glow. The engine has no soft-shadow (penumbra) feature — shadow
            // edges are always hard — but flattening the falloff makes the light bleed outward
            // gradually instead of snapping to a hard bright rim, which reads much softer. These two
            // are hardcoded engine defaults (0.25 / 3) applied to the crew ArmRLamp light via
            // reflection; they only affect the belt light this mod drives, nothing else.
            FalloffZ = Config.Bind("Light", "FalloffZ", 0.5f,
                "Light 'height' — flattens the shading so the glow is more uniform and less stark. " +
                "The vanilla engine default is 0.25 (harsher); higher is softer. Try 0.25 (vanilla) " +
                "to 0.8 (very soft).");
            Falloff = Config.Bind("Light", "Falloff", 2,
                "How sharply the glow fades to its edge. The vanilla engine default is 3 (harder rim); " +
                "lower spreads the bleed wider and softer. Sensible range 1-4.");

            EnableWear = Config.Bind("Wear", "Enable", true,
                "Whether a clipped-on, lit lamp slowly takes condition damage (abrasion from being worn).");
            WearRate = Config.Bind("Wear", "WearRate", 1.0f,
                new ConfigDescription(
                    "How fast a clipped-on, lit lamp wears. 1 = default: a robust industrial lamp, so a " +
                    "fresh one lasts about 7 game-days of continuous lit use before it needs maintenance. " +
                    "2 is twice as fast, 0.5 is half. Drag to 0 for no wear. Tracks game time, so it " +
                    "accrues faster when you speed time up.",
                    new AcceptableValueRange<float>(0f, 10f)));

            EnableExtraDrain = Config.Bind("Battery", "ExtraDrainEnable", false,
                "Whether being clipped on drains extra battery (StatPower) on top of the lamp's normal draw.");
            DrainPerSecond = Config.Bind("Battery", "ExtraDrainPerSecond", 0.02f,
                "Extra StatPower drained per second while clipped on and lit (only if ExtraDrainEnable is true).");

            new Harmony(Guid).PatchAll();
            Log.LogInfo($"{Name} v{Version} loaded.");
        }
    }

    /// <summary>
    /// Runs after each crew member's frame update. Reads the wearer's belt slot live and mirrors the
    /// belt light to it, so the light can never linger after the lamp is removed or switched off.
    /// </summary>
    [HarmonyPatch(typeof(Crew), "Update")]
    internal static class Patch_Crew_Update
    {
        private const string BeltSlot = "beltlamp";
        // What the engine itself means by "a work lamp that is switched on": vanilla's TIsWorkLamp01On
        // condtrig requires IsWorkLamp01 and forbids IsOff, and CondTrigger counts a cond as present
        // only when its fCount is above zero. Matching on that rather than on a condowner name means
        // any mod's work lamp lights the suit, with no list of names to keep up to date.
        private const string LampCond = "IsWorkLamp01";
        private const string OffCond = "IsOff";
        private const float ApplyInterval = 1.0f; // batch wear/drain ~once per second
        // StatDamage/sec at WearRate 1.0: the lamp's StatDamageMax (5) spread over 7 game-days of
        // continuous lit use. Industrial lamps are robust; battery drain is the real upkeep hook.
        private const float WearBasePerSecond = 5f / (7f * 24f * 3600f);

        // per-lamp accumulated active seconds, applied in ~1s batches to avoid per-frame cond churn
        private static readonly Dictionary<string, float> Accum = new Dictionary<string, float>();

        // The belt light is the engine's crew "ArmRLamp" Visibility. Its falloff parameters are
        // private fields with hardcoded defaults, not exposed on the light def, so we soften them by
        // reflection. Cached once; null if the game internals ever change (then we just skip softening).
        private static readonly FieldInfo FiVisArmRLamp = AccessTools.Field(typeof(Crew), "visArmRLamp");
        private static readonly FieldInfo FiLightZ = AccessTools.Field(typeof(Visibility), "fLightZ");
        private static readonly FieldInfo FiLightFalloff = AccessTools.Field(typeof(Visibility), "nLightFalloff");

        // Sets the belt light's radius (0 = off). Up to 1.0.1.5 that is the Crew.ArmRLamp property;
        // 1.0.1.6 removed the per-lamp properties for Crew.SetVis(condName, value), keyed by the lamp's
        // cond. A direct call binds to one and throws MissingMethodException on the other, every frame,
        // so whichever exists is bound once into a delegate. Null if neither does (then no light).
        private const string ArmRLampCond = "IsCrewArmRLamp";
        private static readonly System.Action<Crew, double> SetBeltLight = BindBeltLight();

        // Ostranauts 1.1 added Crew.CheckLightVisibility: while any fixed light covers a crew member, it
        // switches off all of their body lamps except the two hand lamps, which it registers as exempt
        // (CrewDTO.SkipOverride in Crew._visDict). The belt light is a work lamp like one held in a hand,
        // so it gets the same exemption; without it the clipped lamp goes dark in any lit room while the
        // same lamp in a hand stays on. CrewDTO is a private nested type and every member here is new in
        // 1.1, so all of it is reflected: a direct reference would fail to JIT on older builds and take
        // the whole postfix down with it. Before 1.1 the handles are null and there is nothing to exempt.
        private static readonly FieldInfo FiLampRegistry = AccessTools.Field(typeof(Crew), "_visDict");
        private static readonly System.Type LampEntryType = AccessTools.Inner(typeof(Crew), "CrewDTO");
        private static readonly FieldInfo FiSkipOverride =
            LampEntryType != null ? AccessTools.Field(LampEntryType, "SkipOverride") : null;
        private static readonly FieldInfo FiForceDisabled = AccessTools.Field(typeof(Visibility), "ForceDisabled");
        private static readonly FieldInfo FiRedraw = AccessTools.Field(typeof(Visibility), "bRedraw");
        private static readonly FieldInfo FiSceneLights = AccessTools.Field(typeof(CrewSim), "aLights");

        private static System.Action<Crew, double> BindBeltLight()
        {
            MethodInfo setVis = typeof(Crew).GetMethod("SetVis", BindingFlags.Public | BindingFlags.Instance,
                null, new[] { typeof(string), typeof(double) }, null);
            if (setVis != null)
            {
                var call = (System.Action<Crew, string, double>)System.Delegate.CreateDelegate(
                    typeof(System.Action<Crew, string, double>), setVis);
                return (crew, radius) => call(crew, ArmRLampCond, radius);
            }
            MethodInfo setter = typeof(Crew).GetProperty("ArmRLamp", BindingFlags.Public | BindingFlags.Instance)?.GetSetMethod();
            if (setter != null && setter.GetParameters()[0].ParameterType == typeof(double))
                return (System.Action<Crew, double>)System.Delegate.CreateDelegate(typeof(System.Action<Crew, double>), setter);
            HandsFreeLampPlugin.Log.LogError("Neither Crew.SetVis nor Crew.ArmRLamp exists in this game version; the belt light cannot be lit.");
            return null;
        }

        private static void Postfix(Crew __instance)
        {
            CondOwner human = __instance != null ? __instance.GetComponent<CondOwner>() : null;
            if (human == null || human.compSlots == null)
                return;

            // GetSlot searches nested slots, so this reaches the belt slot on the worn suit.
            Slot belt = human.compSlots.GetSlot(BeltSlot);
            if (belt == null)
                return; // not wearing a suit that grants a belt slot — leave this crew alone

            ExemptFromLitAreaSwitchOff(__instance);

            CondOwner lamp = FirstCO(belt);
            bool lit = lamp != null &&
                       lamp.GetCondAmount(LampCond) > 0.0 &&
                       lamp.GetCondAmount(OffCond) <= 0.0;

            // The light is a pure function of live belt state. This is the bug fix: unclip or switch
            // off, and next frame lit==false, so the glow is set back to 0.
            SetBeltLight?.Invoke(__instance, lit ? HandsFreeLampPlugin.LightRadius.Value : 0.0);

            if (!lit)
                return;

            // Soften the belt light's falloff. Pushed live so config edits (or a restart) take effect;
            // these fields feed the shader every render, so no mesh rebuild is needed.
            ApplyFalloff(__instance);
            if (CrewSim.Paused)
                return;
            if (!HandsFreeLampPlugin.EnableWear.Value && !HandsFreeLampPlugin.EnableExtraDrain.Value)
                return;

            string key = lamp.strID;
            float acc = (Accum.TryGetValue(key, out float prev) ? prev : 0f) + Time.deltaTime;
            if (acc >= ApplyInterval)
            {
                if (HandsFreeLampPlugin.EnableWear.Value)
                    lamp.AddCondAmount("StatDamage", HandsFreeLampPlugin.WearRate.Value * WearBasePerSecond * acc);
                if (HandsFreeLampPlugin.EnableExtraDrain.Value)
                    lamp.AddCondAmount("StatPower", -HandsFreeLampPlugin.DrainPerSecond.Value * acc);
                acc = 0f;
            }
            Accum[key] = acc;
        }

        // Marks this crew member's belt light exempt from the 1.1 lit-area switch-off. The engine switches
        // off every non-exempt lamp the moment its crew member steps into light, worn or not, so a suit
        // put on in a lit room arrives with the belt light already off; that is undone here the way
        // CheckLightVisibility undoes it on leaving the light. The light sprite needs nothing, because
        // SetBeltLight sets it every frame. Read from the game every frame rather than remembered, so a
        // crew member whose lamps are rebuilt is exempted again; the cost is one lookup and a field read.
        private static void ExemptFromLitAreaSwitchOff(Crew crew)
        {
            if (FiLampRegistry == null || FiSkipOverride == null)
                return;
            if (!(FiLampRegistry.GetValue(crew) is IDictionary lamps) || !lamps.Contains(ArmRLampCond))
                return;
            object entry = lamps[ArmRLampCond];
            if (entry == null || (bool)FiSkipOverride.GetValue(entry))
                return;

            FiSkipOverride.SetValue(entry, true);

            if (FiForceDisabled == null || FiVisArmRLamp == null ||
                !(FiVisArmRLamp.GetValue(crew) is Visibility vis) || vis == null ||
                !(bool)FiForceDisabled.GetValue(vis))
                return;
            FiForceDisabled.SetValue(vis, false);
            FiRedraw?.SetValue(vis, true);
            if (FiSceneLights?.GetValue(null) is ICollection<Visibility> sceneLights && !sceneLights.Contains(vis))
                sceneLights.Add(vis);
        }

        // Reads the crew's private ArmRLamp Visibility and writes the softened falloff fields onto it.
        // All-or-nothing on the cached reflection handles; a missing handle just means no softening.
        private static void ApplyFalloff(Crew crew)
        {
            if (FiVisArmRLamp == null || FiLightZ == null || FiLightFalloff == null)
                return;
            if (!(FiVisArmRLamp.GetValue(crew) is Visibility vis) || vis == null)
                return;
            FiLightZ.SetValue(vis, HandsFreeLampPlugin.FalloffZ.Value);
            FiLightFalloff.SetValue(vis, HandsFreeLampPlugin.Falloff.Value);
        }

        private static CondOwner FirstCO(Slot s)
        {
            if (s == null || s.aCOs == null)
                return null;
            foreach (CondOwner co in s.aCOs)
                if (co != null)
                    return co;
            return null;
        }
    }
}
