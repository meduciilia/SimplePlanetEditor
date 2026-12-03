using System;
using System.Globalization;
using UnityEngine;

namespace SimplePlanetEditor
{
    /// <summary>The brush window shown while painting terrain and colours on the phantom planet.</summary>
    public partial class EditorWindow
    {
        private const int PaintWindowId = 0x5E1D02;
        private TerrainPainter painter;
        private Rect paintRect = new Rect(20, 70, 340, 700);
        private Vector2 paintScroll;
        private bool paintLoadingShown;
        private bool confirmExitPaint;
        private int savedUndoCount;

        private static readonly BrushType[] TerrainBrushes =
        {
            BrushType.Raise, BrushType.Lower, BrushType.Smooth,
            BrushType.Flatten, BrushType.Plateau, BrushType.Hills,
            BrushType.Ridges, BrushType.Mountain, BrushType.Crater,
            BrushType.Canyon, BrushType.Sea, BrushType.Erase
        };

        private static readonly BrushType[] ColorBrushes =
        {
            BrushType.Paint, BrushType.Spots, BrushType.BlurColor, BrushType.Pipette
        };

        private static readonly Color32[] Palette =
        {
            new Color32(194, 178, 128, 255), // sand
            new Color32(96, 128, 64, 255),   // grass
            new Color32(60, 90, 50, 255),    // forest
            new Color32(120, 110, 100, 255), // rock
            new Color32(70, 60, 55, 255),    // dark rock
            new Color32(235, 235, 240, 255), // snow
            new Color32(170, 200, 230, 255), // ice
            new Color32(170, 80, 50, 255),   // red dust
            new Color32(220, 90, 20, 255),   // lava
            new Color32(40, 60, 90, 255),    // sea floor
        };

        public bool Painting { get { return painter != null; } }

        // ================================================================== start / stop

        private void StartPainting(bool fromCurrent)
        {
            CelestialBody body = BodyRegistry.GameBody(edit != null ? edit.Name : null);
            if (body == null || body.pqsController == null)
            {
                SetStatus(Loc.T("PaintNeedsBody"), true);
                return;
            }
            SetPreview(false);
            painter = TerrainPainter.Begin(body, edit, fromCurrent);
            savedUndoCount = 0;
            confirmExitPaint = false;
            SetStatus(null, false);
        }

        private void StopPainting()
        {
            if (painter != null) painter.Stop();
            painter = null;
            confirmExitPaint = false;
        }

        private void SavePainting()
        {
            if (painter == null || painter.Loading) return;
            try
            {
                painter.SaveInto(edit);
                SaveCurrent();
                savedUndoCount = painter.Canvas.UndoCount;
                confirmExitPaint = false;
            }
            catch (Exception ex)
            {
                Debug.LogError("[SPE] Saving the painting failed: " + ex);
                SetStatus(Loc.T("SaveFailed", ex.Message), true);
            }
        }

        // ================================================================== window

        private void DrawPaintGUI()
        {
            paintRect = GUILayout.Window(PaintWindowId, paintRect, DrawPaintWindow,
                Loc.T("PaintTitle", painter.Body.displayName.Replace("^N", "")));
            painter.BlockRect = paintRect;
        }

        private void DrawPaintWindow(int id)
        {
            if (Event.current.type == EventType.Layout)
            {
                foreach (Action a in later) a();
                later.Clear();
                if (painter == null) { GUI.DragWindow(); return; }
                paintLoadingShown = painter.Loading;
            }
            if (painter == null) return;

            paintScroll = GUILayout.BeginScrollView(paintScroll, GUILayout.Height(610));

            if (paintLoadingShown)
                GUILayout.Label(Loc.T("PaintLoading", Mathf.RoundToInt(painter.LoadProgress * 100)), warnStyle);

            // ---- terrain brushes ----
            GUILayout.Label(Loc.T("PaintTerrain"), headerStyle);
            BrushGrid(TerrainBrushes);

            // ---- colour brushes ----
            GUILayout.Label(Loc.T("PaintColors"), headerStyle);
            BrushGrid(ColorBrushes);

            // ---- brush settings ----
            GUILayout.Space(6);
            float radiusKm = (float)(painter.Body.Radius / 1000.0);
            painter.SizeKm = PaintSlider(Loc.T("BrushSize"), painter.SizeKm, Mathf.Max(0.2f, radiusKm * 0.02f), radiusKm * 1.2f, Loc.T("UnitKm"));
            painter.Strength = PaintSlider(Loc.T("BrushStrength"), painter.Strength, 0.02f, 1f, "");
            painter.Softness = PaintSlider(Loc.T("BrushSoftness"), painter.Softness, 0f, 1f, "");
            painter.Exaggeration = PaintSlider(Loc.T("Exaggeration"), painter.Exaggeration, 1f, 30f, "×");

            // ---- colour ----
            GUILayout.Space(6);
            GUILayout.Label(Loc.T("BrushColor"), headerStyle);
            Color c = painter.PaintColor;
            Rect swatch = GUILayoutUtility.GetRect(300, 22, GUILayout.Height(22));
            if (Event.current.type == EventType.Repaint)
            {
                Color old = GUI.color;
                GUI.color = new Color(c.r, c.g, c.b, 1f);
                GUI.DrawTexture(swatch, Texture2D.whiteTexture);
                GUI.color = old;
            }
            c.r = PaintSlider(Loc.T("Red"), c.r, 0f, 1f, "");
            c.g = PaintSlider(Loc.T("Green"), c.g, 0f, 1f, "");
            c.b = PaintSlider(Loc.T("Blue"), c.b, 0f, 1f, "");
            c.a = 1f;
            painter.PaintColor = c;

            for (int i = 0; i < Palette.Length; i += 5)
            {
                GUILayout.BeginHorizontal();
                for (int j = i; j < i + 5 && j < Palette.Length; j++)
                {
                    Rect r = GUILayoutUtility.GetRect(56, 22, GUILayout.Width(56), GUILayout.Height(22));
                    if (Event.current.type == EventType.Repaint)
                    {
                        Color old = GUI.color;
                        GUI.color = Palette[j];
                        GUI.DrawTexture(r, Texture2D.whiteTexture);
                        GUI.color = old;
                    }
                    if (Event.current.type == EventType.MouseDown && r.Contains(Event.current.mousePosition))
                    {
                        painter.PaintColor = Palette[j];
                        Event.current.Use();
                    }
                }
                GUILayout.EndHorizontal();
            }

            // ---- whole planet ----
            GUILayout.Space(6);
            GUILayout.Label(Loc.T("PaintWhole"), headerStyle);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(Loc.T("UndoN", painter.Canvas.UndoCount)))
                Later(() => painter.Canvas.Undo());
            if (GUILayout.Button(Loc.T("SmoothAll")))
                Later(() => { painter.Canvas.PushUndo(); painter.Canvas.SmoothAll(); });
            GUILayout.EndHorizontal();
            if (GUILayout.Button(Loc.T("ColorByHeight")))
                Later(() => { painter.Canvas.PushUndo(); painter.Canvas.ColorByHeight(painter.PaintColor, Palette[9]); });

            // ---- info ----
            GUILayout.Space(6);
            if (painter.HasCursor && !paintLoadingShown)
            {
                float h = painter.Canvas.SampleHeight(painter.CursorLat, painter.CursorLon);
                GUILayout.Label(Loc.T("CursorInfo",
                    painter.CursorLat.ToString("0.0", CultureInfo.InvariantCulture),
                    painter.CursorLon.ToString("0.0", CultureInfo.InvariantCulture),
                    Mathf.RoundToInt(h)));
            }
            else GUILayout.Label(" ");
            GUILayout.Label(Loc.T("PaintHint"));

            GUILayout.EndScrollView();

            // ---- save / exit ----
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(Loc.T("SavePainting")))
                Later(SavePainting);
            bool unsaved = painter.Canvas.UndoCount != savedUndoCount;
            string exitLabel = confirmExitPaint ? Loc.T("ConfirmAgain") : Loc.T("ExitPainting");
            if (GUILayout.Button(exitLabel))
            {
                Later(() =>
                {
                    if (unsaved && !confirmExitPaint) { confirmExitPaint = true; SetStatus(Loc.T("UnsavedPainting"), true); }
                    else StopPainting();
                });
            }
            GUILayout.EndHorizontal();
            if (!string.IsNullOrEmpty(status))
                GUILayout.Label(status, statusIsError ? errorStyle : okStyle);

            GUI.DragWindow();
        }

        private void BrushGrid(BrushType[] brushes)
        {
            for (int i = 0; i < brushes.Length; i += 3)
            {
                GUILayout.BeginHorizontal();
                for (int j = i; j < i + 3 && j < brushes.Length; j++)
                {
                    BrushType b = brushes[j];
                    bool selected = painter.Brush == b;
                    if (GUILayout.Toggle(selected, Loc.T("Brush" + b), GUI.skin.button, GUILayout.Width(100)) && !selected)
                        painter.Brush = b;
                }
                GUILayout.EndHorizontal();
            }
        }

        private float PaintSlider(string label, float value, float min, float max, string unit)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(label, GUILayout.Width(120));
            float v = GUILayout.HorizontalSlider(value, min, max, GUILayout.Width(120));
            GUILayout.Label(v.ToString(v < 10 ? "0.00" : "0", CultureInfo.InvariantCulture) + " " + unit, GUILayout.Width(60));
            GUILayout.EndHorizontal();
            return v;
        }
    }
}
