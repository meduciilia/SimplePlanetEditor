using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace SimplePlanetEditor
{
    /// <summary>The "Look" and "Rings" tabs of the editor window.</summary>
    public partial class EditorWindow
    {
        private const string NoImage = "—";
        private List<string> imageCache;

        // ================================================================== Look tab

        private void DrawLook()
        {
            Appearance a = edit.Look;
            GUILayout.Label(Loc.T("LookHint"), warnStyle);

            // ---- colour ----
            GUILayout.Label(Loc.T("SectionColor"), headerStyle);
            bool tint = GUILayout.Toggle(a.UseTint, Loc.T("UseTint"));
            if (tint != a.UseTint) Later(() => a.UseTint = tint);
            if (a.UseTint)
            {
                a.Tint = ColorRow("tint", Loc.T("TintColor"), a.Tint);
                a.TintStrength = SliderRow(Loc.T("TintStrength"), a.TintStrength, 0f, 1f);
            }
            a.ColorMap = ImagePicker("colorMap", Loc.T("ColorMap"), a.ColorMap);

            // ---- terrain ----
            GUILayout.Space(8);
            GUILayout.Label(Loc.T("SectionTerrain"), headerStyle);
            int terrain = GUILayout.Toolbar((int)a.Terrain,
                new[] { Loc.T("TerrainTemplate"), Loc.T("TerrainSliders"), Loc.T("TerrainHeightMap") });
            if (terrain != (int)a.Terrain) Later(() => a.Terrain = (TerrainMode)terrain);

            GUILayout.BeginHorizontal();
            if (GUILayout.Button(Loc.T("PaintFromCurrent"), GUILayout.Width(260)))
                Later(() => StartPainting(true));
            if (GUILayout.Button(Loc.T("PaintFromFlat"), GUILayout.Width(220)))
                Later(() => StartPainting(false));
            GUILayout.EndHorizontal();
            GUILayout.Label(Loc.T("PaintIntro"));

            if (a.Terrain == TerrainMode.Sliders)
            {
                a.MountainMult = SliderRow(Loc.T("MountainMult"), (float)a.MountainMult, 0f, 5f);
                a.RoughnessMult = SliderRow(Loc.T("RoughnessMult"), (float)a.RoughnessMult, 0f, 5f);
                GUILayout.Label(Loc.T("SlidersHint"));
            }
            else if (a.Terrain == TerrainMode.HeightMap)
            {
                a.HeightMap = ImagePicker("heightMap", Loc.T("HeightMap"), a.HeightMap);
                a.HeightDeformityM = NumRow("hDeform", Loc.T("HeightDeformity"), a.HeightDeformityM, Loc.T("UnitM"));
                a.HeightOffsetM = NumRow("hOffset", Loc.T("HeightOffset"), a.HeightOffsetM, Loc.T("UnitM"));
                GUILayout.Label(Loc.T("HeightMapHint"));
            }

            // ---- atmosphere ----
            GUILayout.Space(8);
            GUILayout.Label(Loc.T("SectionAtmosphere"), headerStyle);
            int atmo = GUILayout.Toolbar((int)a.Atmosphere,
                new[] { Loc.T("FeatureTemplate"), Loc.T("FeatureOwn"), Loc.T("FeatureOff") });
            if (atmo != (int)a.Atmosphere) Later(() => a.Atmosphere = (FeatureMode)atmo);
            if (a.Atmosphere == FeatureMode.On)
            {
                bool oxygen = GUILayout.Toggle(a.Oxygen, Loc.T("Oxygen"));
                if (oxygen != a.Oxygen) a.Oxygen = oxygen;
                a.AtmoHeightKm = NumRow("atmoH", Loc.T("AtmoHeight"), a.AtmoHeightKm, Loc.T("UnitKm"));
                a.AtmoPressureKPa = NumRow("atmoP", Loc.T("AtmoPressure"), a.AtmoPressureKPa, Loc.T("UnitKPa"));
                a.AtmoTempK = NumRow("atmoT", Loc.T("AtmoTemp"), a.AtmoTempK, "K");
                a.SkyColor = ColorRow("sky", Loc.T("SkyColor"), a.SkyColor);
                GUILayout.Label(Loc.T("AtmoHint"));
            }

            // ---- ocean ----
            GUILayout.Space(8);
            GUILayout.Label(Loc.T("SectionOcean"), headerStyle);
            int ocean = GUILayout.Toolbar((int)a.Ocean,
                new[] { Loc.T("FeatureTemplate"), Loc.T("FeatureOwn"), Loc.T("FeatureOff") });
            if (ocean != (int)a.Ocean) Later(() => a.Ocean = (FeatureMode)ocean);
            if (a.Ocean == FeatureMode.On)
                a.OceanColor = ColorRow("ocean", Loc.T("OceanColor"), a.OceanColor);

            GUILayout.Space(6);
            if (GUILayout.Button(Loc.T("OpenPictures"), GUILayout.Width(320)))
                Later(OpenPictureFolder);
        }

        // ================================================================== Rings tab

        private void DrawRings()
        {
            Appearance a = edit.Look;
            GUILayout.Label(Loc.T("RingsHint"));

            a.RingTilt = NumRow("ringTilt", Loc.T("RingTilt"), a.RingTilt, "°");
            a.RingLan = NumRow("ringLan", Loc.T("RingLan"), a.RingLan, "°");
            a.RingZoneThicknessKm = NumRow("ringThick", Loc.T("RingThickness"), a.RingZoneThicknessKm, Loc.T("UnitKm"));

            for (int i = 0; i < a.Rings.Count; i++)
            {
                RingDef r = a.Rings[i];
                string k = "ring" + i + "_";
                GUILayout.Space(8);
                GUILayout.BeginHorizontal();
                GUILayout.Label(Loc.T("RingN", i + 1, r.ShownName), headerStyle);
                GUILayout.FlexibleSpace();
                int index = i;
                if (GUILayout.Button(Loc.T("RemoveRing"), GUILayout.Width(150)))
                    Later(() => { a.Rings.RemoveAt(index); ClearBuffers(); });
                GUILayout.EndHorizontal();

                r.Id = TextRow(k + "id", Loc.T("RingId"), r.Id);
                r.DisplayName = TextRow(k + "name", Loc.T("RingName"), r.DisplayName);
                r.InnerAltKm = NumRow(k + "in", Loc.T("RingInner"), r.InnerAltKm, Loc.T("UnitKm"));
                r.OuterAltKm = NumRow(k + "out", Loc.T("RingOuter"), r.OuterAltKm, Loc.T("UnitKm"));
                r.Color = ColorRow(k + "col", Loc.T("RingColor"), r.Color);
                r.Opacity = SliderRow(Loc.T("RingOpacity"), r.Opacity, 0.05f, 1f);
                r.ScienceMult = NumRow(k + "sci", Loc.T("RingScience"), r.ScienceMult, "×");
            }

            GUILayout.Space(8);
            if (GUILayout.Button(Loc.T("AddRing"), GUILayout.Width(220)))
                Later(AddRing);
        }

        private void AddRing()
        {
            Appearance a = edit.Look;
            RingDef r = new RingDef();
            int n = a.Rings.Count + 1;
            r.Id = "Ring" + n;
            if (a.Rings.Count > 0)
            {
                RingDef last = a.Rings[a.Rings.Count - 1];
                double width = Math.Max(last.OuterAltKm - last.InnerAltKm, edit.RadiusKm * 0.2);
                r.InnerAltKm = Math.Round(last.OuterAltKm + width * 0.2);
                r.OuterAltKm = Math.Round(r.InnerAltKm + width);
                r.Color = last.Color;
            }
            else
            {
                r.InnerAltKm = Math.Round(edit.RadiusKm * 0.4);
                r.OuterAltKm = Math.Round(edit.RadiusKm * 1.2);
            }
            a.Rings.Add(r);
            ClearBuffers();
        }

        // ================================================================== widgets

        private float SliderRow(string label, float value, float min, float max)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(label, GUILayout.Width(LabelWidth));
            float v = GUILayout.HorizontalSlider(value, min, max, GUILayout.Width(200));
            GUILayout.Label(v.ToString("0.00", CultureInfo.InvariantCulture), GUILayout.Width(50));
            GUILayout.EndHorizontal();
            return v;
        }

        private Color ColorRow(string id, string label, Color c)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(label, GUILayout.Width(LabelWidth));
            Rect swatch = GUILayoutUtility.GetRect(60, 20, GUILayout.Width(60), GUILayout.Height(20));
            if (Event.current.type == EventType.Repaint)
            {
                Color old = GUI.color;
                GUI.color = new Color(c.r, c.g, c.b, 1f);
                GUI.DrawTexture(swatch, Texture2D.whiteTexture);
                GUI.color = old;
            }
            GUILayout.EndHorizontal();
            c.r = SliderRow("    " + Loc.T("Red"), c.r, 0f, 1f);
            c.g = SliderRow("    " + Loc.T("Green"), c.g, 0f, 1f);
            c.b = SliderRow("    " + Loc.T("Blue"), c.b, 0f, 1f);
            c.a = 1f;
            return c;
        }

        private string ImagePicker(string id, string label, string current)
        {
            if (imageCache == null) imageCache = BodyRegistry.Images();
            List<string> options = new List<string> { NoImage };
            options.AddRange(imageCache);
            string shown = string.IsNullOrEmpty(current) ? NoImage : current;
            string result = Picker(id, label, shown, options);
            return result == NoImage ? "" : result;
        }

        private void OpenPictureFolder()
        {
            try
            {
                System.IO.Directory.CreateDirectory(BodyRegistry.TextureDir);
                Application.OpenURL("file:///" + BodyRegistry.TextureDir.Replace('\\', '/'));
            }
            catch (Exception ex) { Debug.LogError("[SPE] Could not open folder: " + ex.Message); }
            imageCache = null; // new pictures may be added
        }
    }
}
