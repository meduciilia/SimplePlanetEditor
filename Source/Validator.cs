using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace SimplePlanetEditor
{
    public class Issue
    {
        public bool IsError;   // errors block saving, warnings do not
        public string Text;
    }

    /// <summary>Checks a definition before it is saved.</summary>
    public static class Validator
    {
        private static readonly Regex NameRule = new Regex("^[A-Za-z][A-Za-z0-9]{1,30}$");

        private static string Km(double metres)
        {
            return ConfigWriter.Num(Math.Round(metres / 1000.0));
        }

        /// <param name="d">definition being edited</param>
        /// <param name="originalName">name before editing (null for a brand new body)</param>
        public static List<Issue> Check(BodyDefinition d, string originalName)
        {
            List<Issue> list = new List<Issue>();
            Action<string> error = t => list.Add(new Issue { IsError = true, Text = t });
            Action<string> warn = t => list.Add(new Issue { IsError = false, Text = t });

            // ---- name ----
            if (d.IsNew)
            {
                if (!NameRule.IsMatch(d.Name ?? ""))
                    error(Loc.T("ErrName"));
                else if (d.Name != originalName && BodyRegistry.Exists(d.Name))
                    error(Loc.T("ErrNameTaken", d.Name));

                if (BodyRegistry.GameBody(d.TemplateName) == null)
                    error(Loc.T("ErrTemplate", d.TemplateName));
            }

            // ---- size ----
            if (d.RadiusKm < 1) error(Loc.T("ErrRadiusSmall"));
            if (d.RadiusKm > 500000) warn(Loc.T("WarnRadiusBig"));
            if (d.GeeASL <= 0) error(Loc.T("ErrGravity"));
            else if (d.GeeASL > 20) warn(Loc.T("WarnGravityBig"));

            // ---- parent ----
            double parentR, parentM, parentSoi;
            if (!BodyRegistry.Exists(d.ParentName) ||
                !BodyRegistry.TryGetPhysical(d.ParentName, out parentR, out parentM, out parentSoi))
            {
                error(Loc.T("ErrParentMissing", d.ParentName));
                return list;
            }
            if (BodyRegistry.IsSelfOrDescendant(d.ParentName, d.Name))
            {
                error(Loc.T("ErrParentLoop"));
                return list;
            }

            // ---- orbit ----
            if (d.PeriapsisKm < 0 || d.ApoapsisKm < 0) error(Loc.T("ErrOrbitNegative"));
            if (d.Inclination < 0 || d.Inclination > 180) error(Loc.T("ErrInclination"));

            double peR, apR;
            d.GetOrbitRadii(parentR, out peR, out apR);
            double atmo = BodyRegistry.AtmosphereDepth(d.ParentName);

            if (peR - d.RadiusM <= parentR)
                error(Loc.T("ErrHitsParent", d.ParentName));
            else if (atmo > 0 && peR - d.RadiusM <= parentR + atmo)
                warn(Loc.T("WarnInAtmosphere", d.ParentName));

            double soi = d.SphereOfInfluence(parentR, parentM);
            if (!double.IsInfinity(parentSoi) && parentSoi > 0)
            {
                if (apR > parentSoi)
                    error(Loc.T("ErrOutsideSoi", d.ParentName, Km(parentSoi)));
                else if (apR + soi > parentSoi)
                    warn(Loc.T("WarnNearSoiEdge", d.ParentName));
            }

            if (soi < d.RadiusM * 1.5)
                warn(Loc.T("WarnSmallSoi"));

            // ---- neighbours with the same parent ----
            foreach (string other in BodyRegistry.ChildrenOf(d.ParentName))
            {
                if (other == d.Name || other == originalName) continue;
                double oPe, oAp, oR, oM, oSoi;
                if (!BodyRegistry.TryGetOrbitRange(other, out oPe, out oAp)) continue;
                if (!BodyRegistry.TryGetPhysical(other, out oR, out oM, out oSoi)) continue;

                double myMin = peR - soi, myMax = apR + soi;
                double oMin = oPe - oSoi, oMax = oAp + oSoi;
                if (myMin < oMax && oMin < myMax)
                    warn(Loc.T("WarnNeighbour", other));
            }

            // ---- look ----
            Appearance look = d.Look;
            if (look.Terrain == TerrainMode.HeightMap)
            {
                if (string.IsNullOrEmpty(look.HeightMap)) error(Loc.T("ErrNoHeightMap"));
                else if (!BodyRegistry.ImageExists(look.HeightMap)) error(Loc.T("ErrImageMissing", look.HeightMap));
                if (look.HeightDeformityM <= 0) error(Loc.T("ErrDeformity"));
            }
            if (look.Terrain == TerrainMode.Sliders && (look.MountainMult < 0 || look.RoughnessMult < 0))
                error(Loc.T("ErrSliders"));
            if (!string.IsNullOrEmpty(look.ColorMap) && !BodyRegistry.ImageExists(look.ColorMap))
                error(Loc.T("ErrImageMissing", look.ColorMap));
            if (look.Atmosphere == FeatureMode.On)
            {
                if (look.AtmoHeightKm <= 0 || look.AtmoPressureKPa <= 0 || look.AtmoTempK <= 0)
                    error(Loc.T("ErrAtmo"));
                else if (look.AtmoHeightKm > d.RadiusKm)
                    warn(Loc.T("WarnAtmoHigh"));
            }

            // ---- rings ----
            HashSet<string> ringIds = new HashSet<string>();
            foreach (RingDef r in look.Rings)
            {
                if (!NameRule.IsMatch(r.Id ?? ""))
                    error(Loc.T("ErrRingId", r.Id));
                else if (!ringIds.Add(r.Id))
                    error(Loc.T("ErrRingIdTaken", r.Id));
                if (r.InnerAltKm < 0 || r.OuterAltKm <= r.InnerAltKm)
                    error(Loc.T("ErrRingSize", r.ShownName));
                if (r.ScienceMult < 0)
                    error(Loc.T("ErrRingScience", r.ShownName));
                double ringOuterR = d.RadiusM + r.OuterAltKm * 1000.0;
                if (soi > 0 && ringOuterR > soi)
                    warn(Loc.T("WarnRingOutsideSoi", r.ShownName));
            }
            if (look.Rings.Count > 0 && look.RingZoneThicknessKm <= 0)
                error(Loc.T("ErrRingThickness"));

            // ---- science ----
            if (d.SpaceThresholdKm <= 0) error(Loc.T("ErrSpaceThreshold"));

            return list;
        }

        public static bool HasErrors(List<Issue> issues)
        {
            foreach (Issue i in issues) if (i.IsError) return true;
            return false;
        }
    }
}
