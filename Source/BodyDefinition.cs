using System;
using System.Collections.Generic;
using System.Globalization;

namespace SimplePlanetEditor
{
    public enum ScienceTextMode
    {
        Template, // copy texts from another body
        Custom    // texts written by the user
    }

    /// <summary>
    /// Everything SPE knows about one body: either a new body created by SPE,
    /// or a set of changes to an existing body (stock or from a planet pack).
    /// Units in this class are the ones shown in the editor: km, g, degrees.
    /// </summary>
    public class BodyDefinition
    {
        public static readonly string[] Situations =
        {
            "SrfLanded", "SrfSplashed", "FlyingLow", "FlyingHigh", "InSpaceLow", "InSpaceHigh"
        };

        public const double G = 6.67408E-11;   // gravitational constant used by KSP
        public const double StandardGee = 9.80665;

        // ---- identity ----
        public string Name = "";
        public string DisplayName = "";
        public bool IsNew = true;               // true = created by SPE, false = edit of an existing body
        public string TemplateName = "Mun";     // only for new bodies

        // ---- physical ----
        public double RadiusKm = 200;
        public double GeeASL = 0.15;

        // ---- orbit ----
        public string ParentName = "Sun";
        public double PeriapsisKm = 30000000;   // altitude above the parent's surface
        public double ApoapsisKm = 30000000;
        public double Inclination;              // degrees
        public double LAN;                      // degrees
        public double ArgPe;                    // degrees
        public double MeanAnomalyDeg;           // degrees, position on the orbit at the epoch
        public double Epoch;                    // seconds

        // ---- science ----
        public double LandedValue = 4;
        public double SplashedValue = 1;
        public double FlyingLowValue = 1;
        public double FlyingHighValue = 1;
        public double SpaceLowValue = 3;
        public double SpaceHighValue = 2;
        public double RecoveryValue = 3;
        public double FlyingThresholdKm = 18;
        public double SpaceThresholdKm = 60;

        public ScienceTextMode TextMode = ScienceTextMode.Template;
        public string TextTemplate = "Mun";
        // experiment id -> situation -> text
        public Dictionary<string, Dictionary<string, string>> CustomTexts =
            new Dictionary<string, Dictionary<string, string>>();

        // ---- look (colour, terrain, atmosphere, ocean, rings) ----
        public Appearance Look = new Appearance();

        /// <summary>Key prefix for ring zone texts inside CustomTexts.</summary>
        public const string ZonePrefix = "Zone_";

        // ---------------------------------------------------------------- files

        public string FileStem
        {
            get { return IsNew ? Name : "Edit_" + Name; }
        }

        // ---------------------------------------------------------------- orbit math (SI units)

        public double RadiusM { get { return RadiusKm * 1000.0; } }

        public double MassKg
        {
            get { return GeeASL * StandardGee * RadiusM * RadiusM / G; }
        }

        /// <summary>Periapsis / apoapsis radius (from the parent's centre) in metres.</summary>
        public void GetOrbitRadii(double parentRadiusM, out double peR, out double apR)
        {
            double pe = Math.Min(PeriapsisKm, ApoapsisKm) * 1000.0;
            double ap = Math.Max(PeriapsisKm, ApoapsisKm) * 1000.0;
            peR = parentRadiusM + pe;
            apR = parentRadiusM + ap;
        }

        public double SemiMajorAxis(double parentRadiusM)
        {
            double peR, apR;
            GetOrbitRadii(parentRadiusM, out peR, out apR);
            return (peR + apR) / 2.0;
        }

        public double Eccentricity(double parentRadiusM)
        {
            double peR, apR;
            GetOrbitRadii(parentRadiusM, out peR, out apR);
            if (peR + apR <= 0) return 0;
            return (apR - peR) / (apR + peR);
        }

        /// <summary>Sphere of influence (Laplace), the same formula KSP uses.</summary>
        public double SphereOfInfluence(double parentRadiusM, double parentMassKg)
        {
            if (parentMassKg <= 0) return 0;
            return SemiMajorAxis(parentRadiusM) * Math.Pow(MassKg / parentMassKg, 0.4);
        }

        // ---------------------------------------------------------------- copy

        public BodyDefinition Clone()
        {
            BodyDefinition c = (BodyDefinition)MemberwiseClone();
            c.Look = Look.Clone();
            c.CustomTexts = new Dictionary<string, Dictionary<string, string>>();
            foreach (KeyValuePair<string, Dictionary<string, string>> e in CustomTexts)
                c.CustomTexts[e.Key] = new Dictionary<string, string>(e.Value);
            return c;
        }

        public void CopyScienceValuesFrom(CelestialBody body)
        {
            if (body == null || body.scienceValues == null) return;
            CelestialBodyScienceParams s = body.scienceValues;
            LandedValue = s.LandedDataValue;
            SplashedValue = s.SplashedDataValue;
            FlyingLowValue = s.FlyingLowDataValue;
            FlyingHighValue = s.FlyingHighDataValue;
            SpaceLowValue = s.InSpaceLowDataValue;
            SpaceHighValue = s.InSpaceHighDataValue;
            RecoveryValue = s.RecoveryValue;
            FlyingThresholdKm = s.flyingAltitudeThreshold / 1000.0;
            SpaceThresholdKm = s.spaceAltitudeThreshold / 1000.0;
        }

        /// <summary>Builds a definition from a body that is already in the game.</summary>
        public static BodyDefinition FromBody(CelestialBody body)
        {
            BodyDefinition d = new BodyDefinition();
            d.Name = body.bodyName;
            d.IsNew = false;
            d.TemplateName = body.bodyName;
            d.TextTemplate = body.bodyName;
            d.RadiusKm = body.Radius / 1000.0;
            d.GeeASL = body.GeeASL;
            d.CopyScienceValuesFrom(body);

            Orbit o = body.orbit;
            if (o != null && body.referenceBody != null && body.referenceBody != body)
            {
                CelestialBody parent = body.referenceBody;
                d.ParentName = parent.bodyName;
                d.PeriapsisKm = (o.PeR - parent.Radius) / 1000.0;
                d.ApoapsisKm = (o.ApR - parent.Radius) / 1000.0;
                d.Inclination = o.inclination;
                d.LAN = o.LAN;
                d.ArgPe = o.argumentOfPeriapsis;
                d.MeanAnomalyDeg = o.meanAnomalyAtEpoch * 180.0 / Math.PI;
                d.Epoch = o.epoch;
            }
            return d;
        }

        // ---------------------------------------------------------------- save / load (SPE's own data file)

        private static string F(double v)
        {
            return v.ToString("R", CultureInfo.InvariantCulture);
        }

        private static double D(ConfigNode n, string key, double fallback)
        {
            string s = n.GetValue(key);
            double v;
            if (s != null && double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v)) return v;
            return fallback;
        }

        public ConfigNode ToNode()
        {
            ConfigNode n = new ConfigNode("SPE_BODY");
            n.AddValue("name", Name);
            n.AddValue("displayName", DisplayName ?? "");
            n.AddValue("isNew", IsNew ? "True" : "False");
            n.AddValue("template", TemplateName);
            n.AddValue("radiusKm", F(RadiusKm));
            n.AddValue("geeASL", F(GeeASL));
            n.AddValue("parent", ParentName);
            n.AddValue("periapsisKm", F(PeriapsisKm));
            n.AddValue("apoapsisKm", F(ApoapsisKm));
            n.AddValue("inclination", F(Inclination));
            n.AddValue("lan", F(LAN));
            n.AddValue("argPe", F(ArgPe));
            n.AddValue("meanAnomalyDeg", F(MeanAnomalyDeg));
            n.AddValue("epoch", F(Epoch));
            n.AddValue("landed", F(LandedValue));
            n.AddValue("splashed", F(SplashedValue));
            n.AddValue("flyingLow", F(FlyingLowValue));
            n.AddValue("flyingHigh", F(FlyingHighValue));
            n.AddValue("spaceLow", F(SpaceLowValue));
            n.AddValue("spaceHigh", F(SpaceHighValue));
            n.AddValue("recovery", F(RecoveryValue));
            n.AddValue("flyingThresholdKm", F(FlyingThresholdKm));
            n.AddValue("spaceThresholdKm", F(SpaceThresholdKm));
            n.AddValue("textMode", TextMode.ToString());
            n.AddValue("textTemplate", TextTemplate);

            n.AddNode(Look.ToNode());

            ConfigNode texts = n.AddNode("TEXTS");
            foreach (KeyValuePair<string, Dictionary<string, string>> exp in CustomTexts)
            {
                ConfigNode e = texts.AddNode("EXPERIMENT");
                e.AddValue("id", exp.Key);
                foreach (KeyValuePair<string, string> t in exp.Value)
                {
                    if (!string.IsNullOrEmpty(t.Value))
                        e.AddValue(t.Key, ScienceTexts.Sanitize(t.Value));
                }
            }
            return n;
        }

        public static BodyDefinition FromNode(ConfigNode n)
        {
            BodyDefinition d = new BodyDefinition();
            d.Name = n.GetValue("name") ?? "";
            d.DisplayName = n.GetValue("displayName") ?? "";
            d.IsNew = (n.GetValue("isNew") ?? "True") == "True";
            d.TemplateName = n.GetValue("template") ?? "Mun";
            d.RadiusKm = D(n, "radiusKm", d.RadiusKm);
            d.GeeASL = D(n, "geeASL", d.GeeASL);
            d.ParentName = n.GetValue("parent") ?? "Sun";
            d.PeriapsisKm = D(n, "periapsisKm", d.PeriapsisKm);
            d.ApoapsisKm = D(n, "apoapsisKm", d.ApoapsisKm);
            d.Inclination = D(n, "inclination", 0);
            d.LAN = D(n, "lan", 0);
            d.ArgPe = D(n, "argPe", 0);
            d.MeanAnomalyDeg = D(n, "meanAnomalyDeg", 0);
            d.Epoch = D(n, "epoch", 0);
            d.LandedValue = D(n, "landed", d.LandedValue);
            d.SplashedValue = D(n, "splashed", d.SplashedValue);
            d.FlyingLowValue = D(n, "flyingLow", d.FlyingLowValue);
            d.FlyingHighValue = D(n, "flyingHigh", d.FlyingHighValue);
            d.SpaceLowValue = D(n, "spaceLow", d.SpaceLowValue);
            d.SpaceHighValue = D(n, "spaceHigh", d.SpaceHighValue);
            d.RecoveryValue = D(n, "recovery", d.RecoveryValue);
            d.FlyingThresholdKm = D(n, "flyingThresholdKm", d.FlyingThresholdKm);
            d.SpaceThresholdKm = D(n, "spaceThresholdKm", d.SpaceThresholdKm);
            d.TextMode = (n.GetValue("textMode") == "Custom") ? ScienceTextMode.Custom : ScienceTextMode.Template;
            d.TextTemplate = n.GetValue("textTemplate") ?? d.TemplateName;

            d.Look = Appearance.FromNode(n.GetNode("LOOK"));

            ConfigNode texts = n.GetNode("TEXTS");
            if (texts != null)
            {
                foreach (ConfigNode e in texts.GetNodes("EXPERIMENT"))
                {
                    string id = e.GetValue("id");
                    if (string.IsNullOrEmpty(id)) continue;
                    Dictionary<string, string> map = new Dictionary<string, string>();
                    foreach (ConfigNode.Value v in e.values)
                    {
                        if (v.name == "id" || string.IsNullOrEmpty(v.value)) continue;
                        map[v.name] = v.value;
                    }
                    d.CustomTexts[id] = map;
                }
            }
            return d;
        }
    }
}
