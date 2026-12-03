using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace SimplePlanetEditor
{
    /// <summary>
    /// Makes ring zones work as science biomes in space, using Harmony:
    /// - the biome of the active vessel becomes the ring zone while it flies through a ring;
    /// - experiments in space care about biomes while inside a ring zone;
    /// - science from a ring zone is multiplied by the zone multiplier (x2 by default);
    /// - the zone shows its own name in the science dialog.
    /// </summary>
    [KSPAddon(KSPAddon.Startup.Instantly, true)]
    public class SciencePatches : MonoBehaviour
    {
        private void Awake()
        {
            DontDestroyOnLoad(this);
            try
            {
                Harmony harmony = new Harmony("SimplePlanetEditor.RingZones");
                int count = 0;
                count += Patch(harmony, typeof(ScienceUtil), "GetExperimentBiome", "BiomePostfix");
                count += Patch(harmony, typeof(ScienceUtil), "GetExperimentBiomeLocalized", "BiomeLocalizedPostfix");
                count += Patch(harmony, typeof(ScienceExperiment), "BiomeIsRelevantWhile", "RelevantPostfix");
                count += Patch(harmony, typeof(ResearchAndDevelopment), "GetExperimentSubject", "SubjectPostfix");
                count += Patch(harmony, typeof(ScienceUtil), "GetBiomedisplayName", "DisplayNamePostfix");
                Debug.Log("[SPE] Ring science patches applied: " + count);
            }
            catch (Exception ex)
            {
                Debug.LogError("[SPE] Could not apply ring science patches (is Harmony installed?): " + ex);
            }
        }

        private static int Patch(Harmony harmony, Type type, string method, string postfix)
        {
            MethodInfo post = typeof(SciencePatches).GetMethod(postfix, BindingFlags.Static | BindingFlags.NonPublic);
            int count = 0;
            foreach (MethodInfo m in type.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            {
                if (m.Name != method || m.IsGenericMethodDefinition) continue;
                try
                {
                    harmony.Patch(m, postfix: new HarmonyMethod(post));
                    count++;
                }
                catch (Exception ex)
                {
                    Debug.LogError("[SPE] Could not patch " + type.Name + "." + method + ": " + ex.Message);
                }
            }
            if (count == 0) Debug.LogWarning("[SPE] Method not found: " + type.Name + "." + method);
            return count;
        }

        private static T Arg<T>(object[] args) where T : class
        {
            if (args == null) return null;
            foreach (object a in args)
            {
                T t = a as T;
                if (t != null) return t;
            }
            return null;
        }

        // ---- biome of the active vessel ----
        private static void BiomePostfix(object[] __args, ref string __result)
        {
            try
            {
                CelestialBody body = Arg<CelestialBody>(__args);
                RingZone zone = RingZones.ActiveVesselZone(body);
                if (zone != null) __result = zone.Id;
            }
            catch (Exception ex) { Debug.LogError("[SPE] BiomePostfix: " + ex.Message); }
        }

        private static void BiomeLocalizedPostfix(object[] __args, ref string __result)
        {
            try
            {
                CelestialBody body = Arg<CelestialBody>(__args);
                RingZone zone = RingZones.ActiveVesselZone(body);
                if (zone != null) __result = zone.DisplayName;
            }
            catch (Exception ex) { Debug.LogError("[SPE] BiomeLocalizedPostfix: " + ex.Message); }
        }

        // ---- experiments in space use biomes inside ring zones ----
        private static void RelevantPostfix(object[] __args, ref bool __result)
        {
            try
            {
                if (__result || __args == null || __args.Length == 0 || !(__args[0] is ExperimentSituations)) return;
                ExperimentSituations sit = (ExperimentSituations)__args[0];
                if (sit != ExperimentSituations.InSpaceLow && sit != ExperimentSituations.InSpaceHigh) return;
                Vessel v = FlightGlobals.ActiveVessel;
                if (v != null && RingZones.ZoneOf(v) != null) __result = true;
            }
            catch (Exception ex) { Debug.LogError("[SPE] RelevantPostfix: " + ex.Message); }
        }

        // ---- science value of ring zones ----
        private static void SubjectPostfix(object[] __args, ScienceSubject __result)
        {
            try
            {
                if (__result == null || __args == null) return;
                ScienceExperiment exp = Arg<ScienceExperiment>(__args);
                CelestialBody body = null;
                ExperimentSituations sit = ExperimentSituations.InSpaceHigh;
                bool hasSit = false;
                string biome = null;
                foreach (object a in __args)
                {
                    if (a is ExperimentSituations) { sit = (ExperimentSituations)a; hasSit = true; }
                    else if (a is CelestialBody) body = (CelestialBody)a;
                    else if (body != null && biome == null && a is string) biome = (string)a;
                }
                if (exp == null || body == null || !hasSit) return;
                RingZone zone = RingZones.Get(body, biome);
                if (zone == null) return;

                // set (not multiply) so calling this many times never stacks
                __result.subjectValue = (float)(RingZones.SituationValue(body, sit) * zone.ScienceMult);
                __result.scienceCap = exp.scienceCap * __result.subjectValue;
            }
            catch (Exception ex) { Debug.LogError("[SPE] SubjectPostfix: " + ex.Message); }
        }

        // ---- the zone's name in the science dialog ----
        private static void DisplayNamePostfix(object[] __args, ref string __result)
        {
            try
            {
                CelestialBody body = Arg<CelestialBody>(__args);
                string biome = null;
                if (__args != null)
                    foreach (object a in __args)
                        if (a is string) { biome = (string)a; break; }
                RingZone zone = RingZones.Get(body, biome);
                if (zone != null) __result = zone.DisplayName;
            }
            catch (Exception ex) { Debug.LogError("[SPE] DisplayNamePostfix: " + ex.Message); }
        }
    }
}
