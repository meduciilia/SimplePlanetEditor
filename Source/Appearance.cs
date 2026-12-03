using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace SimplePlanetEditor
{
    public enum TerrainMode
    {
        Template,   // keep the template's terrain
        Sliders,    // scale the template's mountains / roughness
        HeightMap   // use the player's own height map picture
    }

    public enum FeatureMode
    {
        Template,   // keep what the template has
        On,         // our own settings
        Off         // remove it
    }

    /// <summary>One ring band. Every band is also a science zone (biome).</summary>
    public class RingDef
    {
        public string Id = "Ring";              // Latin letters/digits, used in science keys
        public string DisplayName = "";         // shown in the game, any language
        public double InnerAltKm = 2000;        // above the surface
        public double OuterAltKm = 4000;
        public Color Color = new Color(0.85f, 0.78f, 0.65f);
        public float Opacity = 0.8f;
        public double ScienceMult = 2;          // multiplier on top of the "space" value

        public RingDef Clone() { return (RingDef)MemberwiseClone(); }

        public string ShownName { get { return string.IsNullOrEmpty(DisplayName) ? Id : DisplayName; } }
    }

    /// <summary>How a body looks: colour, terrain, atmosphere, ocean and rings.</summary>
    public class Appearance
    {
        // ---- colour ----
        public bool UseTint;
        public Color Tint = new Color(0.8f, 0.4f, 0.3f);
        public float TintStrength = 0.5f;
        public string ColorMap = "";            // file in GameData/SimplePlanetEditor/Textures

        // ---- terrain ----
        public TerrainMode Terrain = TerrainMode.Template;
        public double MountainMult = 1;
        public double RoughnessMult = 1;
        public string HeightMap = "";
        public double HeightDeformityM = 6000;  // height of white pixels
        public double HeightOffsetM = 0;
        // original terrain heights, remembered the first time sliders are saved
        public List<TerrainModInfo> TerrainBase = new List<TerrainModInfo>();

        // ---- atmosphere ----
        public FeatureMode Atmosphere = FeatureMode.Template;
        public bool Oxygen;
        public double AtmoHeightKm = 50;
        public double AtmoPressureKPa = 50;
        public double AtmoTempK = 280;
        public Color SkyColor = new Color(0.35f, 0.55f, 1f);

        // ---- ocean ----
        public FeatureMode Ocean = FeatureMode.Template;
        public Color OceanColor = new Color(0.1f, 0.25f, 0.5f);

        // ---- rings ----
        public List<RingDef> Rings = new List<RingDef>();
        public double RingTilt;                 // degrees
        public double RingLan;                  // degrees
        public double RingZoneThicknessKm = 10; // how thick the science zone is

        public bool HasChanges
        {
            get
            {
                return UseTint || !string.IsNullOrEmpty(ColorMap) || Terrain != TerrainMode.Template
                    || Atmosphere != FeatureMode.Template || Ocean != FeatureMode.Template || Rings.Count > 0;
            }
        }

        public Appearance Clone()
        {
            Appearance a = (Appearance)MemberwiseClone();
            a.Rings = new List<RingDef>();
            foreach (RingDef r in Rings) a.Rings.Add(r.Clone());
            a.TerrainBase = new List<TerrainModInfo>(TerrainBase);
            return a;
        }

        // ---------------------------------------------------------------- save / load

        public static string Col(Color c)
        {
            return string.Format(CultureInfo.InvariantCulture, "{0:0.###},{1:0.###},{2:0.###},{3:0.###}", c.r, c.g, c.b, c.a);
        }

        public static Color ParseCol(string s, Color fallback)
        {
            if (string.IsNullOrEmpty(s)) return fallback;
            string[] p = s.Split(',');
            if (p.Length < 3) return fallback;
            float[] v = new float[4] { 1, 1, 1, 1 };
            for (int i = 0; i < p.Length && i < 4; i++)
                if (!float.TryParse(p[i].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out v[i])) return fallback;
            return new Color(v[0], v[1], v[2], v[3]);
        }

        private static string F(double v) { return v.ToString("R", CultureInfo.InvariantCulture); }

        private static double D(ConfigNode n, string key, double fallback)
        {
            double v;
            string s = n.GetValue(key);
            return s != null && double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : fallback;
        }

        private static T E<T>(ConfigNode n, string key, T fallback) where T : struct
        {
            T v;
            string s = n.GetValue(key);
            return s != null && Enum.TryParse(s, out v) ? v : fallback;
        }

        public ConfigNode ToNode()
        {
            ConfigNode n = new ConfigNode("LOOK");
            n.AddValue("useTint", UseTint ? "True" : "False");
            n.AddValue("tint", Col(Tint));
            n.AddValue("tintStrength", F(TintStrength));
            n.AddValue("colorMap", ColorMap ?? "");
            n.AddValue("terrain", Terrain.ToString());
            n.AddValue("mountainMult", F(MountainMult));
            n.AddValue("roughnessMult", F(RoughnessMult));
            n.AddValue("heightMap", HeightMap ?? "");
            n.AddValue("heightDeformity", F(HeightDeformityM));
            n.AddValue("heightOffset", F(HeightOffsetM));
            n.AddValue("atmosphere", Atmosphere.ToString());
            n.AddValue("oxygen", Oxygen ? "True" : "False");
            n.AddValue("atmoHeightKm", F(AtmoHeightKm));
            n.AddValue("atmoPressure", F(AtmoPressureKPa));
            n.AddValue("atmoTemp", F(AtmoTempK));
            n.AddValue("skyColor", Col(SkyColor));
            n.AddValue("ocean", Ocean.ToString());
            n.AddValue("oceanColor", Col(OceanColor));
            n.AddValue("ringTilt", F(RingTilt));
            n.AddValue("ringLan", F(RingLan));
            n.AddValue("ringZoneThicknessKm", F(RingZoneThicknessKm));
            foreach (TerrainModInfo t in TerrainBase)
            {
                ConfigNode tn = n.AddNode("BASEMOD");
                tn.AddValue("type", t.Type);
                tn.AddValue("name", t.Name);
                tn.AddValue("deformity", F(t.Deformity));
                tn.AddValue("mountain", t.IsMountain ? "True" : "False");
            }
            foreach (RingDef r in Rings)
            {
                ConfigNode rn = n.AddNode("RING");
                rn.AddValue("id", r.Id);
                rn.AddValue("displayName", r.DisplayName ?? "");
                rn.AddValue("innerAltKm", F(r.InnerAltKm));
                rn.AddValue("outerAltKm", F(r.OuterAltKm));
                rn.AddValue("color", Col(r.Color));
                rn.AddValue("opacity", F(r.Opacity));
                rn.AddValue("scienceMult", F(r.ScienceMult));
            }
            return n;
        }

        public static Appearance FromNode(ConfigNode n)
        {
            Appearance a = new Appearance();
            if (n == null) return a;
            a.UseTint = n.GetValue("useTint") == "True";
            a.Tint = ParseCol(n.GetValue("tint"), a.Tint);
            a.TintStrength = (float)D(n, "tintStrength", a.TintStrength);
            a.ColorMap = n.GetValue("colorMap") ?? "";
            a.Terrain = E(n, "terrain", TerrainMode.Template);
            a.MountainMult = D(n, "mountainMult", 1);
            a.RoughnessMult = D(n, "roughnessMult", 1);
            a.HeightMap = n.GetValue("heightMap") ?? "";
            a.HeightDeformityM = D(n, "heightDeformity", a.HeightDeformityM);
            a.HeightOffsetM = D(n, "heightOffset", 0);
            a.Atmosphere = E(n, "atmosphere", FeatureMode.Template);
            a.Oxygen = n.GetValue("oxygen") == "True";
            a.AtmoHeightKm = D(n, "atmoHeightKm", a.AtmoHeightKm);
            a.AtmoPressureKPa = D(n, "atmoPressure", a.AtmoPressureKPa);
            a.AtmoTempK = D(n, "atmoTemp", a.AtmoTempK);
            a.SkyColor = ParseCol(n.GetValue("skyColor"), a.SkyColor);
            a.Ocean = E(n, "ocean", FeatureMode.Template);
            a.OceanColor = ParseCol(n.GetValue("oceanColor"), a.OceanColor);
            a.RingTilt = D(n, "ringTilt", 0);
            a.RingLan = D(n, "ringLan", 0);
            a.RingZoneThicknessKm = D(n, "ringZoneThicknessKm", a.RingZoneThicknessKm);
            foreach (ConfigNode tn in n.GetNodes("BASEMOD"))
            {
                a.TerrainBase.Add(new TerrainModInfo
                {
                    Type = tn.GetValue("type") ?? "",
                    Name = tn.GetValue("name") ?? "",
                    Deformity = D(tn, "deformity", 0),
                    IsMountain = tn.GetValue("mountain") == "True"
                });
            }
            foreach (ConfigNode rn in n.GetNodes("RING"))
            {
                RingDef r = new RingDef();
                r.Id = rn.GetValue("id") ?? "Ring";
                r.DisplayName = rn.GetValue("displayName") ?? "";
                r.InnerAltKm = D(rn, "innerAltKm", r.InnerAltKm);
                r.OuterAltKm = D(rn, "outerAltKm", r.OuterAltKm);
                r.Color = ParseCol(rn.GetValue("color"), r.Color);
                r.Opacity = (float)D(rn, "opacity", r.Opacity);
                r.ScienceMult = D(rn, "scienceMult", r.ScienceMult);
                a.Rings.Add(r);
            }
            return a;
        }
    }
}
