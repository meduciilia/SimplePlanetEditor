using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace SimplePlanetEditor
{
    /// <summary>
    /// Keeps track of all SPE definitions on disk and answers questions about
    /// bodies, whether they already exist in the game or only in SPE's files.
    /// </summary>
    public static class BodyRegistry
    {
        // ---------------------------------------------------------------- paths

        public static string ModRoot
        {
            get { return Path.Combine(Path.Combine(KSPUtil.ApplicationRootPath, "GameData"), "SimplePlanetEditor"); }
        }

        /// <summary>Kopernicus configs written by SPE (loaded by the game).</summary>
        public static string ConfigDir { get { return Path.Combine(ModRoot, "Bodies"); } }

        /// <summary>SPE's own editing data (PluginData is ignored by the game loader).</summary>
        public static string DataDir { get { return Path.Combine(Path.Combine(ModRoot, "PluginData"), "Bodies"); } }

        /// <summary>Pictures for height maps and colour maps.</summary>
        public static string TextureDir { get { return Path.Combine(ModRoot, "Textures"); } }

        /// <summary>Picture files (png/jpg) in the Textures folder.</summary>
        public static List<string> Images()
        {
            List<string> list = new List<string>();
            try
            {
                Directory.CreateDirectory(TextureDir);
                foreach (string f in Directory.GetFiles(TextureDir))
                {
                    string ext = Path.GetExtension(f).ToLowerInvariant();
                    if (ext == ".png" || ext == ".jpg" || ext == ".jpeg") list.Add(Path.GetFileName(f));
                }
            }
            catch (Exception ex) { Debug.LogError("[SPE] Could not list pictures: " + ex.Message); }
            list.Sort();
            return list;
        }

        public static bool ImageExists(string file)
        {
            return !string.IsNullOrEmpty(file) && File.Exists(Path.Combine(TextureDir, file));
        }

        public static string ConfigPath(BodyDefinition d) { return Path.Combine(ConfigDir, d.FileStem + ".cfg"); }
        public static string DataPath(BodyDefinition d) { return Path.Combine(DataDir, d.FileStem + ".spe"); }

        // ---------------------------------------------------------------- definitions

        private static readonly Dictionary<string, BodyDefinition> defs = new Dictionary<string, BodyDefinition>();

        public static IEnumerable<BodyDefinition> All { get { return defs.Values; } }

        public static void Reload()
        {
            defs.Clear();
            if (!Directory.Exists(DataDir)) return;
            foreach (string file in Directory.GetFiles(DataDir, "*.spe"))
            {
                try
                {
                    ConfigNode root = ConfigNode.Load(file);
                    ConfigNode n = root == null ? null : root.GetNode("SPE_BODY");
                    if (n == null) continue;
                    BodyDefinition d = BodyDefinition.FromNode(n);
                    if (!string.IsNullOrEmpty(d.Name)) defs[d.Name] = d;
                }
                catch (Exception ex)
                {
                    Debug.LogError("[SPE] Could not read " + file + ": " + ex.Message);
                }
            }
        }

        public static BodyDefinition Get(string name)
        {
            BodyDefinition d;
            return name != null && defs.TryGetValue(name, out d) ? d : null;
        }

        public static void Save(BodyDefinition d, string oldName)
        {
            Directory.CreateDirectory(ConfigDir);
            Directory.CreateDirectory(DataDir);

            // renamed before the first restart: remove the old files
            if (!string.IsNullOrEmpty(oldName) && oldName != d.Name)
            {
                BodyDefinition old = Get(oldName);
                if (old != null) Delete(old);
            }

            ConfigWriter.Prepare(d);
            ConfigNode root = new ConfigNode();
            root.AddNode(d.ToNode());
            root.Save(DataPath(d));
            File.WriteAllText(ConfigPath(d), ConfigWriter.Build(d));
            defs[d.Name] = d.Clone();
        }

        public static void Delete(BodyDefinition d)
        {
            TryDelete(ConfigPath(d));
            TryDelete(DataPath(d));
            defs.Remove(d.Name);
        }

        private static void TryDelete(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); }
            catch (Exception ex) { Debug.LogError("[SPE] Could not delete " + path + ": " + ex.Message); }
        }

        // ---------------------------------------------------------------- body information

        public static CelestialBody GameBody(string name)
        {
            if (string.IsNullOrEmpty(name) || FlightGlobals.Bodies == null) return null;
            foreach (CelestialBody b in FlightGlobals.Bodies)
                if (b.bodyName == name) return b;
            return null;
        }

        public static bool IsRoot(CelestialBody b)
        {
            return b.referenceBody == null || b.referenceBody == b || b.orbit == null;
        }

        public static bool Exists(string name)
        {
            return GameBody(name) != null || Get(name) != null;
        }

        /// <summary>Names of every body: in the game and created by SPE (not yet loaded).</summary>
        public static List<string> AllNames()
        {
            List<string> names = new List<string>();
            if (FlightGlobals.Bodies != null)
                foreach (CelestialBody b in FlightGlobals.Bodies) names.Add(b.bodyName);
            foreach (BodyDefinition d in defs.Values)
                if (!names.Contains(d.Name)) names.Add(d.Name);
            return names;
        }

        /// <summary>
        /// Radius, mass and sphere of influence of a body. Pending SPE changes
        /// win over the values currently in the game.
        /// </summary>
        public static bool TryGetPhysical(string name, out double radiusM, out double massKg, out double soiM)
        {
            return TryGetPhysical(name, out radiusM, out massKg, out soiM, 0);
        }

        private static bool TryGetPhysical(string name, out double radiusM, out double massKg, out double soiM, int depth)
        {
            radiusM = 0; massKg = 0; soiM = 0;
            if (depth > 20) return false; // broken parent chain

            BodyDefinition d = Get(name);
            CelestialBody b = GameBody(name);

            if (d != null)
            {
                radiusM = d.RadiusM;
                massKg = d.MassKg;
                double pr, pm, ps;
                if (TryGetPhysical(d.ParentName, out pr, out pm, out ps, depth + 1))
                    soiM = d.SphereOfInfluence(pr, pm);
                else if (b != null)
                    soiM = b.sphereOfInfluence;
                return true;
            }
            if (b != null)
            {
                radiusM = b.Radius;
                massKg = b.Mass;
                soiM = IsRoot(b) ? double.PositiveInfinity : b.sphereOfInfluence;
                return true;
            }
            return false;
        }

        /// <summary>Atmosphere height in metres (pending new bodies use their template).</summary>
        public static double AtmosphereDepth(string name)
        {
            CelestialBody b = GameBody(name);
            if (b == null)
            {
                BodyDefinition d = Get(name);
                if (d != null) b = GameBody(d.TemplateName);
            }
            return (b != null && b.atmosphere) ? b.atmosphereDepth : 0;
        }

        public static string ParentOf(string name)
        {
            BodyDefinition d = Get(name);
            if (d != null) return d.ParentName;
            CelestialBody b = GameBody(name);
            if (b != null && !IsRoot(b)) return b.referenceBody.bodyName;
            return null;
        }

        /// <summary>Bodies that orbit the given body (taking pending SPE changes into account).</summary>
        public static List<string> ChildrenOf(string name)
        {
            List<string> result = new List<string>();
            foreach (string n in AllNames())
            {
                if (n != name && ParentOf(n) == name) result.Add(n);
            }
            return result;
        }

        /// <summary>True if 'name' is 'ancestor' or orbits it (directly or through other bodies).</summary>
        public static bool IsSelfOrDescendant(string name, string ancestor)
        {
            string current = name;
            for (int i = 0; i < 30 && current != null; i++)
            {
                if (current == ancestor) return true;
                current = ParentOf(current);
            }
            return false;
        }

        /// <summary>Periapsis/apoapsis radius of a body around its parent (metres).</summary>
        public static bool TryGetOrbitRange(string name, out double peR, out double apR)
        {
            peR = 0; apR = 0;
            BodyDefinition d = Get(name);
            if (d != null)
            {
                double pr, pm, ps;
                if (!TryGetPhysical(d.ParentName, out pr, out pm, out ps)) return false;
                d.GetOrbitRadii(pr, out peR, out apR);
                return true;
            }
            CelestialBody b = GameBody(name);
            if (b == null || IsRoot(b)) return false;
            peR = b.orbit.PeR;
            apR = b.orbit.ApR;
            return true;
        }

        /// <summary>Number of saved vessels that are around (or on) the body.</summary>
        public static int VesselsAround(string name)
        {
            CelestialBody b = GameBody(name);
            if (b == null || HighLogic.CurrentGame == null || HighLogic.CurrentGame.flightState == null) return 0;
            int count = 0;
            foreach (ProtoVessel pv in HighLogic.CurrentGame.flightState.protoVessels)
            {
                if (pv.orbitSnapShot != null && pv.orbitSnapShot.ReferenceBodyIndex == b.flightGlobalsIndex)
                    count++;
            }
            return count;
        }
    }
}
