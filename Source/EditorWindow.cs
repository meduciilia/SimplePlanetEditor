using System;
using System.Collections.Generic;
using System.Globalization;
using KSP.Localization;
using UnityEngine;

namespace SimplePlanetEditor
{
    /// <summary>The in-game editor window (Unity IMGUI).</summary>
    public partial class EditorWindow
    {
        private const int WindowId = 0x5E1D01;
        private const string LockId = "SPE_EditorLock";
        private const float LabelWidth = 230f;
        private const float FieldWidth = 130f;

        private Rect rect = new Rect(140, 80, 840, 620);
        private bool visible;
        private bool inputLocked;

        // selection / editing state
        private BodyDefinition edit;
        private string originalName;          // null for a brand new body
        private int tab;
        private readonly Dictionary<string, string> buffers = new Dictionary<string, string>();
        private readonly HashSet<string> badFields = new HashSet<string>();
        private string openPicker;
        private string selectedExperiment;
        private string pendingDelete;
        private List<Issue> issues = new List<Issue>();
        private string status;
        private bool statusIsError;
        private bool restartNeeded;
        private bool badNumberShown;          // snapshot taken in the Layout pass

        private readonly List<TreeItem> tree = new List<TreeItem>();
        private Vector2 listScroll, editScroll, pickerScroll;
        private OrbitPreview preview;
        private bool previewOn;
        private bool previewFailed;

        // IMGUI rule: the controls must be the same in the Layout and Repaint passes.
        // Anything that changes what is drawn is postponed to the next Layout pass.
        private readonly List<Action> later = new List<Action>();

        private readonly bool kopernicusLoaded;
        private GUIStyle errorStyle, warnStyle, okStyle, headerStyle, wrapArea, listButton;

        public EditorWindow()
        {
            kopernicusLoaded = false;
            foreach (AssemblyLoader.LoadedAssembly a in AssemblyLoader.loadedAssemblies)
                if (a.name == "Kopernicus") kopernicusLoaded = true;
            BodyRegistry.Reload();
        }

        // ================================================================== public

        public bool Visible { get { return visible; } }

        public void Show(bool show)
        {
            visible = show;
            if (!show)
            {
                StopPainting();
                SetPreview(false);
                Unlock();
            }
        }

        public void OnGUI()
        {
            if (!visible) return;
            GUI.skin = HighLogic.Skin;
            MakeStyles();

            // clicking outside the window takes the keyboard focus away from our text fields
            if (Event.current.type == EventType.MouseDown
                && !(painter != null ? paintRect : rect).Contains(Event.current.mousePosition))
                GUIUtility.keyboardControl = 0;

            if (painter != null)
            {
                // while painting only the small brush window is shown
                DrawPaintGUI();
                UpdateInputLock(paintRect);
                return;
            }

            rect = GUILayout.Window(WindowId, rect, DrawWindow, Loc.T("Title"));
            UpdateInputLock(rect);
        }

        public void Destroy()
        {
            StopPainting();
            Unlock();
            if (preview != null) UnityEngine.Object.Destroy(preview.gameObject);
        }

        // ================================================================== window

        private void DrawWindow(int id)
        {
            if (Event.current.type == EventType.Layout)
            {
                foreach (Action a in later) a();
                later.Clear();
                issues = edit != null ? Validator.Check(edit, originalName) : new List<Issue>();
                badNumberShown = badFields.Count > 0;
                RebuildTree();
                if (previewOn) UpdatePreview();
            }

            if (!kopernicusLoaded)
                GUILayout.Label(Loc.T("NoKopernicus"), errorStyle);
            if (restartNeeded)
                GUILayout.Label(Loc.T("RestartNeeded"), warnStyle);

            GUILayout.BeginHorizontal();
            DrawBodyList();
            GUILayout.BeginVertical();
            if (edit == null) GUILayout.Label(Loc.T("SelectHint"));
            else DrawEditor();
            GUILayout.EndVertical();
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            if (!string.IsNullOrEmpty(status))
                GUILayout.Label(status, statusIsError ? errorStyle : okStyle);
            GUILayout.FlexibleSpace();
            if (GUILayout.Button(Loc.T("Close"), GUILayout.Width(110)))
                Later(() => SPEAddon.Instance.SetOpen(false));
            GUILayout.EndHorizontal();

            GUI.DragWindow();
        }

        // ------------------------------------------------------------------ left: list of bodies

        private void DrawBodyList()
        {
            GUILayout.BeginVertical(GUILayout.Width(230));
            if (GUILayout.Button(Loc.T("NewBody")))
                Later(StartNewBody);

            listScroll = GUILayout.BeginScrollView(listScroll, GUILayout.Width(230));
            foreach (TreeItem item in tree)
                BodyButton(item.Name, item.Label);
            GUILayout.EndScrollView();
            GUILayout.EndVertical();
        }

        private class TreeItem
        {
            public string Name;
            public string Label;
        }

        /// <summary>Body list as a tree (planets, then their moons). Rebuilt in the Layout pass.</summary>
        private void RebuildTree()
        {
            tree.Clear();
            HashSet<string> added = new HashSet<string>();
            CelestialBody root = Planetarium.fetch != null ? Planetarium.fetch.Sun : null;
            if (root != null)
            {
                added.Add(root.bodyName);
                AddChildren(root.bodyName, 0, added);
            }
            // anything left over (for example a parent that was deleted)
            foreach (string n in BodyRegistry.AllNames())
            {
                CelestialBody b = BodyRegistry.GameBody(n);
                if (added.Contains(n) || (b != null && BodyRegistry.IsRoot(b))) continue;
                added.Add(n);
                tree.Add(new TreeItem { Name = n, Label = LabelFor(n, 0) });
            }
        }

        private void AddChildren(string parent, int depth, HashSet<string> added)
        {
            if (depth > 8) return;
            foreach (string child in BodyRegistry.ChildrenOf(parent))
            {
                if (!added.Add(child)) continue;
                tree.Add(new TreeItem { Name = child, Label = LabelFor(child, depth) });
                AddChildren(child, depth + 1, added);
            }
        }

        private static string LabelFor(string name, int depth)
        {
            string label = new string(' ', depth * 4) + DisplayName(name);
            BodyDefinition d = BodyRegistry.Get(name);
            if (d != null)
            {
                if (!d.IsNew) label += "  *";
                else if (BodyRegistry.GameBody(name) != null) label += "  [SPE]";
                else label += "  [SPE, " + Loc.T("AfterRestart") + "]";
            }
            return label;
        }

        private void BodyButton(string name, string label)
        {
            bool selected = edit != null && originalName == name;
            if (GUILayout.Button((selected ? "► " : "") + label, listButton))
                Later(() => Select(name));
        }

        // ------------------------------------------------------------------ right: editor

        private void DrawEditor()
        {
            string title = edit.IsNew
                ? (originalName == null ? Loc.T("NewBodyTitle") : Loc.T("SpeBodyTitle", edit.Name))
                : Loc.T("EditBodyTitle", edit.Name);
            GUILayout.Label(title, headerStyle);

            string[] tabs = { Loc.T("TabGeneral"), Loc.T("TabOrbit"), Loc.T("TabLook"), Loc.T("TabRings"), Loc.T("TabScience") };
            int newTab = GUILayout.Toolbar(tab, tabs);
            if (newTab != tab) Later(() => { tab = newTab; openPicker = null; });

            editScroll = GUILayout.BeginScrollView(editScroll, GUILayout.Height(390));
            switch (tab)
            {
                case 0: DrawGeneral(); break;
                case 1: DrawOrbit(); break;
                case 2: DrawLook(); break;
                case 3: DrawRings(); break;
                default: DrawScience(); break;
            }
            GUILayout.EndScrollView();

            DrawIssues();
            DrawActions();
        }

        private void DrawGeneral()
        {
            if (edit.IsNew)
            {
                bool canRename = originalName == null || BodyRegistry.GameBody(originalName) == null;
                if (canRename)
                {
                    edit.Name = TextRow("name", Loc.T("Name"), edit.Name);
                    GUILayout.Label(Loc.T("NameHint"));
                }
                else
                {
                    InfoRow(Loc.T("Name"), edit.Name);
                    GUILayout.Label(Loc.T("NameLocked"));
                }
                edit.DisplayName = TextRow("displayName", Loc.T("DisplayName"), edit.DisplayName);

                string oldTemplate = edit.TemplateName;
                edit.TemplateName = Picker("template", Loc.T("Template"), edit.TemplateName, TemplateOptions());
                if (edit.TemplateName != oldTemplate)
                {
                    string newTemplate = edit.TemplateName;
                    Later(() =>
                    {
                        edit.CopyScienceValuesFrom(BodyRegistry.GameBody(newTemplate));
                        if (edit.TextTemplate == oldTemplate) edit.TextTemplate = newTemplate;
                        edit.Look.TerrainBase.Clear();   // the old template's terrain no longer applies
                        ClearBuffers();
                    });
                }
                GUILayout.Label(Loc.T("TemplateHint"));
            }

            GUILayout.Space(6);
            edit.ParentName = Picker("parent", Loc.T("Parent"), edit.ParentName, ParentOptions());
            edit.RadiusKm = NumRow("radius", Loc.T("Radius"), edit.RadiusKm, Loc.T("UnitKm"));
            edit.GeeASL = NumRow("gee", Loc.T("Gravity"), edit.GeeASL, "g");

            GUILayout.Space(6);
            InfoRow(Loc.T("Mass"), edit.MassKg.ToString("0.###e+0", CultureInfo.InvariantCulture) + " kg");
            double pr, pm, ps;
            if (BodyRegistry.TryGetPhysical(edit.ParentName, out pr, out pm, out ps))
                InfoRow(Loc.T("Soi"), FormatKm(edit.SphereOfInfluence(pr, pm)));
        }

        private void DrawOrbit()
        {
            edit.PeriapsisKm = NumRow("pe", Loc.T("Periapsis"), edit.PeriapsisKm, Loc.T("UnitKm"));
            edit.ApoapsisKm = NumRow("ap", Loc.T("Apoapsis"), edit.ApoapsisKm, Loc.T("UnitKm"));
            edit.Inclination = NumRow("inc", Loc.T("Inclination"), edit.Inclination, "°");
            edit.LAN = NumRow("lan", Loc.T("Lan"), edit.LAN, "°");
            edit.ArgPe = NumRow("argPe", Loc.T("ArgPe"), edit.ArgPe, "°");
            edit.MeanAnomalyDeg = NumRow("mean", Loc.T("MeanAnomaly"), edit.MeanAnomalyDeg, "°");
            GUILayout.Label(Loc.T("OrbitHint"));

            GUILayout.Space(6);
            double pr, pm, ps;
            if (BodyRegistry.TryGetPhysical(edit.ParentName, out pr, out pm, out ps))
            {
                double sma = edit.SemiMajorAxis(pr);
                InfoRow(Loc.T("Sma"), FormatKm(sma));
                InfoRow(Loc.T("Ecc"), edit.Eccentricity(pr).ToString("0.0000", CultureInfo.InvariantCulture));
                double mu = BodyDefinition.G * pm;
                if (mu > 0)
                    InfoRow(Loc.T("Period"), FormatTime(2.0 * Math.PI * Math.Sqrt(sma * sma * sma / mu)));
            }

            GUILayout.Space(6);
            string label = previewOn ? Loc.T("HideOrbit") : Loc.T("ShowOrbit");
            if (GUILayout.Button(label, GUILayout.Width(260)))
            {
                bool on = !previewOn;
                Later(() => SetPreview(on));
            }
            if (previewOn && previewFailed)
                GUILayout.Label(Loc.T("PreviewNoParent"), warnStyle);
        }

        private void DrawScience()
        {
            GUILayout.Label(Loc.T("ScienceValues"), headerStyle);
            edit.LandedValue = NumRow("sLanded", Loc.T("SitSrfLanded"), edit.LandedValue, "×");
            edit.SplashedValue = NumRow("sSplashed", Loc.T("SitSrfSplashed"), edit.SplashedValue, "×");
            edit.FlyingLowValue = NumRow("sFlyLow", Loc.T("SitFlyingLow"), edit.FlyingLowValue, "×");
            edit.FlyingHighValue = NumRow("sFlyHigh", Loc.T("SitFlyingHigh"), edit.FlyingHighValue, "×");
            edit.SpaceLowValue = NumRow("sSpaceLow", Loc.T("SitInSpaceLow"), edit.SpaceLowValue, "×");
            edit.SpaceHighValue = NumRow("sSpaceHigh", Loc.T("SitInSpaceHigh"), edit.SpaceHighValue, "×");
            edit.RecoveryValue = NumRow("sRecovery", Loc.T("Recovery"), edit.RecoveryValue, "×");
            edit.FlyingThresholdKm = NumRow("sFlyTh", Loc.T("FlyingThreshold"), edit.FlyingThresholdKm, Loc.T("UnitKm"));
            edit.SpaceThresholdKm = NumRow("sSpaceTh", Loc.T("SpaceThreshold"), edit.SpaceThresholdKm, Loc.T("UnitKm"));
            if (GUILayout.Button(Loc.T("ValuesFromTemplate"), GUILayout.Width(320)))
            {
                string from = edit.IsNew ? edit.TemplateName : edit.TextTemplate;
                Later(() => { edit.CopyScienceValuesFrom(BodyRegistry.GameBody(from)); ClearBuffers(); });
            }

            GUILayout.Space(10);
            GUILayout.Label(Loc.T("ScienceTexts"), headerStyle);
            GUILayout.BeginHorizontal();
            bool template = edit.TextMode == ScienceTextMode.Template;
            if (GUILayout.Toggle(template, Loc.T("TextsTemplate"), GUI.skin.button) && !template)
                Later(() => edit.TextMode = ScienceTextMode.Template);
            if (GUILayout.Toggle(!template, Loc.T("TextsCustom"), GUI.skin.button) && template)
                Later(() => edit.TextMode = ScienceTextMode.Custom);
            GUILayout.EndHorizontal();

            edit.TextTemplate = Picker("textTemplate", Loc.T("TextsFrom"), edit.TextTemplate, TemplateOptions());

            if (edit.TextMode == ScienceTextMode.Template)
            {
                GUILayout.Label(Loc.T("TextsTemplateHint"));
                return;
            }

            GUILayout.Label(Loc.T("TextsCustomHint"));
            if (GUILayout.Button(Loc.T("FillFromTemplate"), GUILayout.Width(320)))
                Later(FillCustomFromTemplate);

            List<ExperimentInfo> exps = ScienceTexts.Experiments();
            for (int i = 0; i < exps.Count; i += 2)
            {
                GUILayout.BeginHorizontal();
                for (int j = i; j < i + 2 && j < exps.Count; j++)
                {
                    ExperimentInfo e = exps[j];
                    bool sel = e.Id == selectedExperiment;
                    if (GUILayout.Button((sel ? "► " : "") + e.Title + (HasCustom(e.Id) ? "  (+)" : ""), GUILayout.Width(260)))
                    {
                        string expId = e.Id;
                        Later(() => selectedExperiment = expId);
                    }
                }
                GUILayout.EndHorizontal();
            }

            if (selectedExperiment == null) return;

            Dictionary<string, string> map;
            if (!edit.CustomTexts.TryGetValue(selectedExperiment, out map))
            {
                map = new Dictionary<string, string>();
                edit.CustomTexts[selectedExperiment] = map;
            }
            foreach (string sit in BodyDefinition.Situations)
            {
                string text;
                map.TryGetValue(sit, out text);
                GUILayout.Label(Loc.T("Sit" + sit));
                map[sit] = GUILayout.TextArea(text ?? "", wrapArea, GUILayout.Height(44));
            }
            // one text per ring zone (used near and high in space)
            foreach (RingDef ring in edit.Look.Rings)
            {
                string key = BodyDefinition.ZonePrefix + ring.Id;
                string text;
                map.TryGetValue(key, out text);
                GUILayout.Label(Loc.T("SitRingZone", ring.ShownName));
                map[key] = GUILayout.TextArea(text ?? "", wrapArea, GUILayout.Height(44));
            }
        }

        private void DrawIssues()
        {
            foreach (Issue i in issues)
                GUILayout.Label((i.IsError ? "X  " : "!  ") + i.Text, i.IsError ? errorStyle : warnStyle);
            if (badNumberShown)
                GUILayout.Label("X  " + Loc.T("ErrNumber"), errorStyle);
        }

        private void DrawActions()
        {
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(Loc.T("Save"), GUILayout.Width(160)))
                Later(SaveCurrent);

            if (originalName != null)
            {
                string label = edit.IsNew ? Loc.T("Delete") : Loc.T("Reset");
                bool hasData = BodyRegistry.Get(originalName) != null;
                if (hasData && GUILayout.Button(pendingDelete == originalName ? Loc.T("ConfirmAgain") : label, GUILayout.Width(220)))
                    Later(DeleteCurrent);
            }
            GUILayout.EndHorizontal();
        }

        // ================================================================== actions

        private void Later(Action a) { later.Add(a); }

        private void Select(string name)
        {
            BodyDefinition d = BodyRegistry.Get(name);
            if (d != null) edit = d.Clone();
            else
            {
                CelestialBody b = BodyRegistry.GameBody(name);
                if (b == null) return;
                edit = BodyDefinition.FromBody(b);
            }
            originalName = name;
            ResetEditorState();
        }

        private void StartNewBody()
        {
            edit = new BodyDefinition();
            edit.IsNew = true;
            edit.Name = "";
            CelestialBody sun = Planetarium.fetch != null ? Planetarium.fetch.Sun : null;
            edit.ParentName = sun != null ? sun.bodyName : "Sun";
            edit.TemplateName = BodyRegistry.GameBody("Mun") != null ? "Mun" : FirstTemplate();
            edit.TextTemplate = edit.TemplateName;
            edit.CopyScienceValuesFrom(BodyRegistry.GameBody(edit.TemplateName));
            originalName = null;
            ResetEditorState();
        }

        private void ResetEditorState()
        {
            imageCache = null;
            ClearBuffers();
            openPicker = null;
            pendingDelete = null;
            selectedExperiment = null;
            status = null;
            tab = 0;
            editScroll = Vector2.zero;
        }

        private void ClearBuffers()
        {
            buffers.Clear();
            badFields.Clear();
        }

        private void SaveCurrent()
        {
            List<Issue> check = Validator.Check(edit, originalName);
            if (Validator.HasErrors(check) || badFields.Count > 0)
            {
                SetStatus(Loc.T("CannotSave"), true);
                return;
            }
            try
            {
                // drop empty custom texts
                foreach (Dictionary<string, string> map in edit.CustomTexts.Values)
                {
                    List<string> empty = new List<string>();
                    foreach (KeyValuePair<string, string> t in map)
                    {
                        if (string.IsNullOrEmpty(t.Value) || t.Value.Trim().Length == 0) empty.Add(t.Key);
                        else if (t.Key.StartsWith(BodyDefinition.ZonePrefix)
                                 && !edit.Look.Rings.Exists(r => BodyDefinition.ZonePrefix + r.Id == t.Key))
                            empty.Add(t.Key); // text of a ring that no longer exists
                    }
                    foreach (string k in empty) map.Remove(k);
                }

                BodyRegistry.Save(edit, originalName);
                originalName = edit.Name;
                restartNeeded = true;
                SetStatus(Loc.T("Saved", edit.Name), false);
            }
            catch (Exception ex)
            {
                Debug.LogError("[SPE] Save failed: " + ex);
                SetStatus(Loc.T("SaveFailed", ex.Message), true);
            }
        }

        private void DeleteCurrent()
        {
            BodyDefinition d = BodyRegistry.Get(originalName);
            if (d == null) return;

            if (d.IsNew)
            {
                List<string> children = BodyRegistry.ChildrenOf(d.Name);
                if (children.Count > 0)
                {
                    SetStatus(Loc.T("HasMoons", string.Join(", ", children.ToArray())), true);
                    return;
                }
            }

            if (pendingDelete != originalName)
            {
                pendingDelete = originalName;
                int vessels = BodyRegistry.VesselsAround(d.Name);
                if (vessels > 0) SetStatus(Loc.T("VesselsWarning", vessels), true);
                else SetStatus(Loc.T("ClickAgain"), false);
                return;
            }

            BodyRegistry.Delete(d);
            restartNeeded = true;
            pendingDelete = null;

            if (!d.IsNew) Select(d.Name);   // show the unchanged body again
            else { edit = null; originalName = null; SetPreview(false); }
            SetStatus(d.IsNew ? Loc.T("Deleted", d.Name) : Loc.T("ResetDone", d.Name), false);
        }

        private void FillCustomFromTemplate()
        {
            string name = string.IsNullOrEmpty(edit.Name) ? "?" : edit.Name;
            Dictionary<string, List<ResultLine>> all =
                ScienceTexts.CollectFromTemplate(edit.TextTemplate, name, edit.DisplayName);
            foreach (KeyValuePair<string, List<ResultLine>> exp in all)
            {
                Dictionary<string, string> map;
                if (!edit.CustomTexts.TryGetValue(exp.Key, out map))
                {
                    map = new Dictionary<string, string>();
                    edit.CustomTexts[exp.Key] = map;
                }
                foreach (ResultLine l in exp.Value)
                {
                    if (Array.IndexOf(BodyDefinition.Situations, l.Suffix) < 0) continue; // skip biome-specific lines
                    string existing;
                    if (!map.TryGetValue(l.Suffix, out existing) || string.IsNullOrEmpty(existing))
                        map[l.Suffix] = l.Text;
                }
            }
            SetStatus(Loc.T("Filled"), false);
        }

        private bool HasCustom(string expId)
        {
            Dictionary<string, string> map;
            if (!edit.CustomTexts.TryGetValue(expId, out map)) return false;
            foreach (string t in map.Values) if (!string.IsNullOrEmpty(t)) return true;
            return false;
        }

        private void SetStatus(string text, bool isError)
        {
            status = text;
            statusIsError = isError;
        }

        // ------------------------------------------------------------------ preview

        private void SetPreview(bool on)
        {
            previewOn = on;
            if (on)
            {
                if (preview == null) preview = OrbitPreview.Create();
                UpdatePreview();
            }
            else if (preview != null)
            {
                preview.Hide();
            }
        }

        private void UpdatePreview()
        {
            if (preview == null) return;
            if (edit == null) { preview.Hide(); return; }
            previewFailed = !preview.Show(edit);
        }

        // ------------------------------------------------------------------ option lists

        private static List<string> TemplateOptions()
        {
            List<string> list = new List<string>();
            if (FlightGlobals.Bodies == null) return list;
            foreach (CelestialBody b in FlightGlobals.Bodies)
            {
                // the star and the home planet are poor templates (sun effects, space centre)
                if (BodyRegistry.IsRoot(b) || b.isHomeWorld) continue;
                list.Add(b.bodyName);
            }
            return list;
        }

        private static string FirstTemplate()
        {
            List<string> t = TemplateOptions();
            return t.Count > 0 ? t[0] : "Mun";
        }

        private List<string> ParentOptions()
        {
            List<string> list = new List<string>();
            foreach (string n in BodyRegistry.AllNames())
            {
                if (originalName != null && BodyRegistry.IsSelfOrDescendant(n, originalName)) continue;
                if (n == edit.Name) continue;
                list.Add(n);
            }
            return list;
        }

        // ================================================================== widgets

        private void InfoRow(string label, string value)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(label, GUILayout.Width(LabelWidth));
            GUILayout.Label(value);
            GUILayout.EndHorizontal();
        }

        private string TextRow(string id, string label, string value)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(label, GUILayout.Width(LabelWidth));
            string result = GUILayout.TextField(value ?? "", 60, GUILayout.Width(260));
            GUILayout.EndHorizontal();
            return result;
        }

        private double NumRow(string id, string label, double value, string unit)
        {
            string text;
            if (!buffers.TryGetValue(id, out text)) text = ConfigWriter.Num(value);

            GUILayout.BeginHorizontal();
            GUILayout.Label(label, GUILayout.Width(LabelWidth));
            text = GUILayout.TextField(text, 24, GUILayout.Width(FieldWidth));
            GUILayout.Label(unit, GUILayout.Width(40));
            GUILayout.Label(badFields.Contains(id) ? "X" : "", errorStyle, GUILayout.Width(20));
            GUILayout.EndHorizontal();

            buffers[id] = text;
            double parsed;
            if (double.TryParse(text.Replace(',', '.').Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out parsed)
                && !double.IsNaN(parsed) && !double.IsInfinity(parsed))
            {
                badFields.Remove(id);
                return parsed;
            }
            badFields.Add(id);
            return value;
        }

        private string Picker(string id, string label, string current, List<string> options)
        {
            bool open = openPicker == id;
            GUILayout.BeginHorizontal();
            GUILayout.Label(label, GUILayout.Width(LabelWidth));
            if (GUILayout.Button(DisplayName(current) + (open ? "  ▲" : "  ▼"), GUILayout.Width(260)))
                Later(() => { openPicker = open ? null : id; pickerScroll = Vector2.zero; });
            GUILayout.EndHorizontal();

            string result = current;
            if (open)
            {
                pickerScroll = GUILayout.BeginScrollView(pickerScroll, GUILayout.Height(140));
                for (int i = 0; i < options.Count; i += 3)
                {
                    GUILayout.BeginHorizontal();
                    for (int j = i; j < i + 3 && j < options.Count; j++)
                    {
                        string option = options[j];
                        if (GUILayout.Button(DisplayName(option), GUILayout.Width(170)))
                        {
                            result = option;
                            Later(() => openPicker = null);
                        }
                    }
                    GUILayout.EndHorizontal();
                }
                GUILayout.EndScrollView();
            }
            return result;
        }

        private static string DisplayName(string bodyName)
        {
            CelestialBody b = BodyRegistry.GameBody(bodyName);
            return b != null ? b.displayName.LocalizeRemoveGender() : bodyName;
        }

        // ================================================================== helpers

        private void MakeStyles()
        {
            if (errorStyle != null) return;
            errorStyle = new GUIStyle(GUI.skin.label);
            errorStyle.normal.textColor = new Color(1f, 0.4f, 0.35f);
            errorStyle.wordWrap = true;
            warnStyle = new GUIStyle(GUI.skin.label);
            warnStyle.normal.textColor = new Color(1f, 0.85f, 0.3f);
            warnStyle.wordWrap = true;
            okStyle = new GUIStyle(GUI.skin.label);
            okStyle.normal.textColor = new Color(0.5f, 1f, 0.5f);
            okStyle.wordWrap = true;
            headerStyle = new GUIStyle(GUI.skin.label);
            headerStyle.fontStyle = FontStyle.Bold;
            wrapArea = new GUIStyle(GUI.skin.textArea);
            wrapArea.wordWrap = true;
            listButton = new GUIStyle(GUI.skin.button);
            listButton.alignment = TextAnchor.MiddleLeft;
        }

        private static string FormatKm(double metres)
        {
            if (double.IsInfinity(metres)) return "∞";
            return (metres / 1000.0).ToString("#,0", CultureInfo.InvariantCulture).Replace(",", " ") + " km";
        }

        private static string FormatTime(double seconds)
        {
            double dayLength = GameSettings.KERBIN_TIME ? 6 * 3600 : 24 * 3600;
            double yearLength = GameSettings.KERBIN_TIME ? 426 * dayLength : 365 * dayLength;
            long years = (long)(seconds / yearLength);
            seconds -= years * yearLength;
            long days = (long)(seconds / dayLength);
            seconds -= days * dayLength;
            long hours = (long)(seconds / 3600);
            seconds -= hours * 3600;
            long minutes = (long)(seconds / 60);

            string s = "";
            if (years > 0) s += years + Loc.T("UnitYear") + " ";
            if (days > 0 || years > 0) s += days + Loc.T("UnitDay") + " ";
            s += hours + Loc.T("UnitHour") + " " + minutes + Loc.T("UnitMinute");
            return s;
        }

        // ------------------------------------------------------------------ input lock

        private void UpdateInputLock(Rect area)
        {
            bool over = area.Contains(Event.current.mousePosition);
            bool typing = GUIUtility.keyboardControl != 0;
            if (over || typing) Lock(); else Unlock();
        }

        private void Lock()
        {
            if (inputLocked) return;
            InputLockManager.SetControlLock(ControlTypes.All, LockId);
            inputLocked = true;
        }

        private void Unlock()
        {
            if (!inputLocked) return;
            InputLockManager.RemoveControlLock(LockId);
            inputLocked = false;
        }
    }
}
