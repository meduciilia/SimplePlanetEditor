using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using UnityEngine;

namespace SimplePlanetEditor
{
    /// <summary>One terrain (height) PQS mod of a body.</summary>
    public class TerrainModInfo
    {
        public string Type;        // e.g. PQSMod_VertexHeightMap
        public string Name;        // game object name, used by Kopernicus to find the mod
        public double Deformity;   // original height in metres
        public bool IsMountain;    // big shapes (height map) vs small noise

        public string LoaderName
        {
            get { return Type.StartsWith("PQSMod_") ? Type.Substring(7) : Type; }
        }
    }

    /// <summary>Reads the terrain mods of a body that is loaded in the game.</summary>
    public static class TerrainScanner
    {
        // mod type -> field holding its height
        private static readonly Dictionary<string, string> Scalable = new Dictionary<string, string>
        {
            { "PQSMod_VertexHeightMap", "heightMapDeformity" },
            { "PQSMod_VertexHeightNoise", "deformity" },
            { "PQSMod_VertexHeightNoiseVertHeight", "deformity" },
            { "PQSMod_VertexHeightNoiseVertHeightCurve2", "deformity" },
            { "PQSMod_VertexSimplexHeight", "deformity" },
            { "PQSMod_VertexSimplexHeightAbsolute", "deformity" },
            { "PQSMod_VertexSimplexHeightFlatten", "deformity" },
            { "PQSMod_VertexSimplexHeightMap", "deformity" },
            { "PQSMod_VertexRidgedAltitudeCurve", "deformity" },
        };

        // mods that change the height; removed when the player uses an own height map
        private static readonly HashSet<string> HeightTypes = new HashSet<string>
        {
            "PQSMod_VertexHeightMap", "PQSMod_VertexHeightNoise", "PQSMod_VertexHeightNoiseVertHeight",
            "PQSMod_VertexHeightNoiseVertHeightCurve2", "PQSMod_VertexHeightNoiseVertHeightCurve3",
            "PQSMod_VertexSimplexHeight", "PQSMod_VertexSimplexHeightAbsolute", "PQSMod_VertexSimplexHeightFlatten",
            "PQSMod_VertexSimplexHeightMap", "PQSMod_VertexRidgedAltitudeCurve", "PQSMod_VoronoiCraters",
            "PQSMod_VertexVoronoi", "PQSMod_VertexHeightOblate", "PQSMod_VertexHeightMapRSS"
        };

        private static IEnumerable<PQSMod> Mods(CelestialBody body)
        {
            if (body == null || body.pqsController == null) return new PQSMod[0];
            return body.pqsController.GetComponentsInChildren<PQSMod>(true);
        }

        public static List<TerrainModInfo> ScanScalable(CelestialBody body)
        {
            List<TerrainModInfo> list = new List<TerrainModInfo>();
            foreach (PQSMod mod in Mods(body))
            {
                string type = mod.GetType().Name;
                string fieldName;
                if (!Scalable.TryGetValue(type, out fieldName)) continue;
                FieldInfo f = mod.GetType().GetField(fieldName, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                if (f == null) continue;
                try
                {
                    double value = Convert.ToDouble(f.GetValue(mod), CultureInfo.InvariantCulture);
                    list.Add(new TerrainModInfo
                    {
                        Type = type,
                        Name = mod.gameObject.name,
                        Deformity = value,
                        IsMountain = type == "PQSMod_VertexHeightMap"
                    });
                }
                catch (Exception ex)
                {
                    Debug.LogWarning("[SPE] Could not read " + type + ": " + ex.Message);
                }
            }
            return list;
        }

        /// <summary>Type names of all height mods of the body (for Template removePQSMods).</summary>
        public static List<string> HeightModTypes(CelestialBody body)
        {
            List<string> list = new List<string>();
            foreach (PQSMod mod in Mods(body))
            {
                string type = mod.GetType().Name;
                if (HeightTypes.Contains(type) && !list.Contains(type)) list.Add(type);
            }
            return list;
        }
    }
}
