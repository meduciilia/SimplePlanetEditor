using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace SimplePlanetEditor
{
    public class RingZone
    {
        public string Id;
        public string DisplayName;
        public double InnerAltKm;
        public double OuterAltKm;
        public double ScienceMult = 2;
    }

    public class RingZoneSet
    {
        public string Body;
        public double Tilt;
        public double Lan;
        public double ThicknessKm = 10;
        public List<RingZone> Zones = new List<RingZone>();
    }

    /// <summary>
    /// Ring science zones. They are read from SPE_RING_ZONES nodes, so they also work
    /// in planet packs made with SPE (the pack only needs SPE + Harmony installed).
    /// </summary>
    public static class RingZones
    {
        private static Dictionary<string, RingZoneSet> sets;
        private static readonly Dictionary<string, Transform> ringTransforms = new Dictionary<string, Transform>();

        private static double D(ConfigNode n, string key, double fallback)
        {
            double v;
            string s = n.GetValue(key);
            return s != null && double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : fallback;
        }

        private static void Load()
        {
            sets = new Dictionary<string, RingZoneSet>();
            if (GameDatabase.Instance == null) return;
            foreach (ConfigNode n in GameDatabase.Instance.GetConfigNodes("SPE_RING_ZONES"))
            {
                RingZoneSet set = new RingZoneSet();
                set.Body = n.GetValue("body");
                if (string.IsNullOrEmpty(set.Body)) continue;
                set.Tilt = D(n, "tilt", 0);
                set.Lan = D(n, "lan", 0);
                set.ThicknessKm = D(n, "thicknessKm", 10);
                foreach (ConfigNode z in n.GetNodes("ZONE"))
                {
                    RingZone zone = new RingZone();
                    zone.Id = z.GetValue("id");
                    if (string.IsNullOrEmpty(zone.Id)) continue;
                    zone.DisplayName = z.GetValue("displayName") ?? zone.Id;
                    zone.InnerAltKm = D(z, "innerAltKm", 0);
                    zone.OuterAltKm = D(z, "outerAltKm", 0);
                    zone.ScienceMult = D(z, "scienceMult", 2);
                    set.Zones.Add(zone);
                }
                sets[set.Body] = set;
            }
            Debug.Log("[SPE] Ring science zones loaded for " + sets.Count + " bodies");
        }

        public static RingZoneSet SetFor(CelestialBody body)
        {
            if (body == null) return null;
            if (sets == null) Load();
            RingZoneSet set;
            return sets.TryGetValue(body.bodyName, out set) ? set : null;
        }

        /// <summary>Zone with the given id on the body, or null.</summary>
        public static RingZone Get(CelestialBody body, string id)
        {
            RingZoneSet set = SetFor(body);
            if (set == null || string.IsNullOrEmpty(id)) return null;
            foreach (RingZone z in set.Zones)
                if (z.Id == id) return z;
            return null;
        }

        /// <summary>The ring zone the active vessel is flying through (in space), or null.</summary>
        public static RingZone ActiveVesselZone(CelestialBody body)
        {
            Vessel v = FlightGlobals.ActiveVessel;
            if (v == null || body == null || v.mainBody != body) return null;
            return ZoneOf(v);
        }

        public static RingZone ZoneOf(Vessel v)
        {
            if (v == null) return null;
            CelestialBody body = v.mainBody;
            RingZoneSet set = SetFor(body);
            if (set == null || set.Zones.Count == 0) return null;

            ExperimentSituations sit = ScienceUtil.GetExperimentSituation(v);
            if (sit != ExperimentSituations.InSpaceLow && sit != ExperimentSituations.InSpaceHigh) return null;

            Vector3d rel = v.GetWorldPos3D() - body.position;
            Vector3d normal = RingNormal(body, set);
            double height = Vector3d.Dot(rel, normal);
            if (Math.Abs(height) > set.ThicknessKm * 500.0) return null; // half the thickness, in metres

            double inPlane = (rel - normal * height).magnitude;
            double altKm = (inPlane - body.Radius) / 1000.0;
            foreach (RingZone z in set.Zones)
                if (altKm >= z.InnerAltKm && altKm <= z.OuterAltKm) return z;
            return null;
        }

        /// <summary>
        /// Direction "up" from the ring plane. Taken from the ring that Kopernicus drew,
        /// so the zone always matches what the player sees.
        /// </summary>
        private static Vector3d RingNormal(CelestialBody body, RingZoneSet set)
        {
            Transform ring;
            if (!ringTransforms.TryGetValue(body.bodyName, out ring) || ring == null)
            {
                ring = FindRingTransform(body);
                ringTransforms[body.bodyName] = ring;
            }
            if (ring != null) return V(ring.up).normalized;

            // fallback: tilt the body's axis by the ring angle
            Quaternion q = Quaternion.AngleAxis((float)set.Lan, body.transform.up)
                         * Quaternion.AngleAxis((float)set.Tilt, body.transform.right);
            return V(q * body.transform.up).normalized;
        }

        private static Vector3d V(Vector3 v) { return new Vector3d(v.x, v.y, v.z); }

        private static Transform FindRingTransform(CelestialBody body)
        {
            if (body.scaledBody == null) return null;
            foreach (MonoBehaviour c in body.scaledBody.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (c != null && c.GetType().Name == "Ring") return c.transform;
            }
            return null;
        }

        /// <summary>The science value of a situation on a body (before the zone multiplier).</summary>
        public static double SituationValue(CelestialBody body, ExperimentSituations sit)
        {
            CelestialBodyScienceParams s = body.scienceValues;
            if (s == null) return 1;
            switch (sit)
            {
                case ExperimentSituations.SrfLanded: return s.LandedDataValue;
                case ExperimentSituations.SrfSplashed: return s.SplashedDataValue;
                case ExperimentSituations.FlyingLow: return s.FlyingLowDataValue;
                case ExperimentSituations.FlyingHigh: return s.FlyingHighDataValue;
                case ExperimentSituations.InSpaceLow: return s.InSpaceLowDataValue;
                default: return s.InSpaceHighDataValue;
            }
        }
    }
}
