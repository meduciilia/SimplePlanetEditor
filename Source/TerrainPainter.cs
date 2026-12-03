using System;
using System.Collections;
using UnityEngine;

namespace SimplePlanetEditor
{
    /// <summary>
    /// Paint mode: draws a "phantom" copy of the planet over the real one in the
    /// Tracking Station and lets the player paint terrain and colours on it with the mouse.
    /// On save the painting becomes a height map + colour map; after a restart it is real.
    /// </summary>
    public class TerrainPainter : MonoBehaviour
    {
        private const int MW = 256, MH = 128;     // phantom mesh resolution
        private const string LockId = "SPE_PaintLock";

        public CelestialBody Body { get; private set; }
        public PaintCanvas Canvas { get; private set; }

        // brush settings (changed by the paint window)
        public BrushType Brush = BrushType.Raise;
        public float SizeKm = 10f;
        public float Strength = 0.5f;
        public float Softness = 0.6f;
        public Color32 PaintColor = new Color32(120, 160, 90, 255);
        public float Exaggeration = 1f;

        /// <summary>Screen area of the paint window (GUI coordinates). The mouse there does not paint.</summary>
        public Rect BlockRect;

        public bool Loading { get; private set; }
        public float LoadProgress { get; private set; }
        public bool HasCursor { get; private set; }
        public double CursorLat { get; private set; }
        public double CursorLon { get; private set; }

        private GameObject ghost;
        private Mesh mesh;
        private Material material;
        private Texture2D texture;
        private Vector3[] dirs, verts;
        private Vector2[] uvs;
        private Renderer realRenderer;
        private Transform realTransform;
        private Color32[] shaded;      // painted colours + hill shading (what the phantom shows)
        private Color32[] frame;       // shaded + brush circle
        private bool shadedDirty = true;
        private double lastCursorLat = 999, lastCursorLon = 999;
        private float lastCursorSize = -1;
        private BrushType lastCursorBrush;
        private Renderer afgRenderer;
        // directions of the north pole and of lon 0 / lon 90 on the equator, in the phantom's own frame:
        // used to turn a mouse hit into latitude/longitude exactly as the phantom was built
        private Vector3d axisNorth, axisLon0, axisLon90;
        private float oldMinDistance = -1;
        private float oldNearClip = -1;
        private readonly System.Collections.Generic.List<Renderer> hidden = new System.Collections.Generic.List<Renderer>();
        private readonly System.Collections.Generic.List<bool> hiddenWasEnabled = new System.Collections.Generic.List<bool>();
        private bool stroke;
        private float flattenTarget;
        private float lastMeshUpdate;
        private bool locked;
        private float exaggerationShown = -1;

        // ================================================================== start / stop

        public static TerrainPainter Begin(CelestialBody body, BodyDefinition def, bool fromCurrent)
        {
            GameObject go = new GameObject("SPE_TerrainPainter");
            TerrainPainter p = go.AddComponent<TerrainPainter>();
            p.Init(body, def, fromCurrent);
            return p;
        }

        private void Init(CelestialBody body, BodyDefinition def, bool fromCurrent)
        {
            Body = body;
            MapMapping.Calibrate();
            Canvas = new PaintCanvas(body.Radius);
            SizeKm = Mathf.Max(0.5f, (float)(body.Radius / 1000.0 * 0.2));
            Exaggeration = Mathf.Clamp((float)(body.Radius / 100000.0), 1f, 8f);

            realTransform = body.scaledBody != null ? body.scaledBody.transform : null;
            realRenderer = body.scaledBody != null ? body.scaledBody.GetComponent<Renderer>() : null;

            BuildGhost();
            // the real atmosphere glow would cover the phantom
            if (body.afg != null)
            {
                afgRenderer = body.afg.GetComponent<Renderer>();
                if (afgRenderer != null) afgRenderer.enabled = false;
            }

            if (PlanetariumCamera.fetch != null && body.MapObject != null)
            {
                PlanetariumCamera.fetch.SetTarget(body.MapObject);
                oldMinDistance = PlanetariumCamera.fetch.minDistance;
            }

            Appearance a = def.Look;
            bool loaded = a.Terrain == TerrainMode.HeightMap && a.HeightMap == HeightFileName(body.bodyName)
                          && Canvas.LoadPictures(a.HeightMap, a.HeightOffsetM, a.HeightDeformityM, a.ColorMap);
            if (loaded)
            {
                Canvas.RememberOriginal();
                Loading = false;
            }
            else if (fromCurrent)
            {
                StartCoroutine(LoadCurrentTerrain());
            }
            else
            {
                Canvas.FillFlat(new Color32(150, 140, 130, 255));
                Canvas.RememberOriginal();
            }
        }

        public static string HeightFileName(string body) { return body + "_paint_height.png"; }
        public static string ColorFileName(string body) { return body + "_paint_color.png"; }

        /// <summary>Reads the real terrain height and the colour seen from space.</summary>
        private IEnumerator LoadCurrentTerrain()
        {
            Loading = true;
            LoadProgress = 0;

            // colours: from the planet's texture seen from space
            Color32[] colors = ReadScaledTexture();
            if (colors != null) Canvas.Color = colors;
            else for (int i = 0; i < Canvas.Color.Length; i++) Canvas.Color[i] = new Color32(150, 140, 130, 255);

            // heights: every second pixel, then filled in
            int W = PaintCanvas.W, H = PaintCanvas.H;
            float frameStart = Time.realtimeSinceStartup;
            for (int y = 0; y < H; y += 2)
            {
                double lat = Canvas.LatOfRow(y);
                for (int x = 0; x < W; x += 2)
                {
                    float h = 0;
                    try { h = (float)Body.TerrainAltitude(lat, Canvas.LonOfCol(x), true); }
                    catch (Exception) { }
                    int i = y * W + x;
                    Canvas.Height[i] = h;
                    Canvas.Height[i + 1] = h;
                    if (y + 1 < H) { Canvas.Height[i + W] = h; Canvas.Height[i + W + 1] = h; }
                }
                LoadProgress = (float)y / H;
                if (Time.realtimeSinceStartup - frameStart > 0.03f)
                {
                    Canvas.Dirty = true;
                    yield return null;
                    frameStart = Time.realtimeSinceStartup;
                }
            }
            Canvas.SmoothAll();
            Canvas.RememberOriginal();
            Canvas.Dirty = true;
            Loading = false;
            LoadProgress = 1;
        }

        private Color32[] ReadScaledTexture()
        {
            try
            {
                if (realRenderer == null || realRenderer.sharedMaterial == null) return null;
                Texture src = realRenderer.sharedMaterial.mainTexture;
                if (src == null) return null;
                RenderTexture rt = RenderTexture.GetTemporary(PaintCanvas.W, PaintCanvas.H, 0, RenderTextureFormat.ARGB32);
                RenderTexture previous = RenderTexture.active;
                Graphics.Blit(src, rt);
                RenderTexture.active = rt;
                Texture2D t = new Texture2D(PaintCanvas.W, PaintCanvas.H, TextureFormat.RGB24, false);
                t.ReadPixels(new Rect(0, 0, PaintCanvas.W, PaintCanvas.H), 0, 0);
                t.Apply();
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(rt);
                Color32[] result = t.GetPixels32();
                Destroy(t);
                return result;
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[SPE] Could not read the planet colours: " + ex.Message);
                return null;
            }
        }

        public void Stop()
        {
            Destroy(gameObject);
        }

        private void OnDestroy()
        {
            Unlock();
            if (PlanetariumCamera.fetch != null && oldMinDistance > 0)
                PlanetariumCamera.fetch.minDistance = oldMinDistance;
            if (PlanetariumCamera.Camera != null && oldNearClip > 0)
                PlanetariumCamera.Camera.nearClipPlane = oldNearClip;
            Camera.onPreCull -= HideRealPlanet;
            for (int i = 0; i < hidden.Count; i++)
                if (hidden[i] != null) hidden[i].enabled = hiddenWasEnabled[i];
            if (afgRenderer != null) afgRenderer.enabled = true;
            if (ghost != null) Destroy(ghost);
            if (mesh != null) Destroy(mesh);
            if (material != null) Destroy(material);
            if (texture != null) Destroy(texture);
        }

        // ================================================================== phantom planet

        private void BuildGhost()
        {
            ghost = new GameObject("SPE_PhantomPlanet");
            ghost.layer = realRenderer != null ? realRenderer.gameObject.layer : 10;

            int count = (MW + 1) * (MH + 1);
            dirs = new Vector3[count];
            verts = new Vector3[count];
            uvs = new Vector2[count];
            Quaternion inv = realTransform != null ? Quaternion.Inverse(realTransform.rotation) : Quaternion.identity;

            for (int j = 0; j <= MH; j++)
            {
                double v = (double)j / MH;
                for (int i = 0; i <= MW; i++)
                {
                    double u = (double)i / MW;
                    double lat, lon;
                    MapMapping.UVToLatLon(u, v, out lat, out lon);
                    Vector3d d = Body.GetRelSurfaceNVector(lat, lon);
                    int k = j * (MW + 1) + i;
                    dirs[k] = inv * new Vector3((float)d.x, (float)d.y, (float)d.z).normalized;
                    uvs[k] = new Vector2((float)u, (float)v);
                }
            }

            axisNorth = LocalDir(inv, 90, 0);
            axisLon0 = LocalDir(inv, 0, 0);
            axisLon90 = LocalDir(inv, 0, 90);

            int[] tris = new int[MW * MH * 6];
            int t = 0;
            for (int j = 0; j < MH; j++)
                for (int i = 0; i < MW; i++)
                {
                    int a = j * (MW + 1) + i, b = a + 1, c = a + MW + 1, d = c + 1;
                    tris[t++] = a; tris[t++] = c; tris[t++] = b;
                    tris[t++] = b; tris[t++] = c; tris[t++] = d;
                }

            // make sure the triangles face outwards
            int mid = (MH / 2) * (MW + 1) + MW / 2;
            Vector3 n = Vector3.Cross(dirs[mid + MW + 1] - dirs[mid], dirs[mid + 1] - dirs[mid]);
            if (Vector3.Dot(n, dirs[mid]) < 0)
                for (int k = 0; k < tris.Length; k += 3) { int tmp = tris[k + 1]; tris[k + 1] = tris[k + 2]; tris[k + 2] = tmp; }

            mesh = new Mesh();
            mesh.name = "SPE_PhantomMesh";
            mesh.vertices = dirs;
            mesh.uv = uvs;
            mesh.triangles = tris;

            texture = new Texture2D(PaintCanvas.W, PaintCanvas.H, TextureFormat.RGB24, false);
            texture.wrapModeU = TextureWrapMode.Repeat;
            texture.wrapModeV = TextureWrapMode.Clamp;

            // shading is drawn into the texture, so a simple shader is enough (and looks the same day and night)
            Shader shader = null;
            foreach (string name in new[] { "Unlit/Texture", "KSP/Emissive/Diffuse", "KSP/Diffuse", "Legacy Shaders/Diffuse" })
            {
                shader = Shader.Find(name);
                if (shader != null) { Debug.Log("[SPE] Phantom shader: " + name); break; }
            }
            if (shader != null) material = new Material(shader);
            else if (realRenderer != null && realRenderer.sharedMaterial != null) material = new Material(realRenderer.sharedMaterial);
            else material = new Material(Shader.Find("Sprites/Default"));
            material.mainTexture = texture;
            if (material.HasProperty("_Emissive"))
            {
                // KSP part shader: the "glow" uses our texture too, so the night side is visible
                // and the day side is not burnt white
                material.SetTexture("_Emissive", texture);
                if (material.HasProperty("_EmissiveColor")) material.SetColor("_EmissiveColor", new Color(0.7f, 0.7f, 0.7f));
                if (material.HasProperty("_Color")) material.SetColor("_Color", new Color(0.4f, 0.4f, 0.4f));
            }
            else
            {
                if (material.HasProperty("_Color")) material.SetColor("_Color", Color.white);
                if (material.HasProperty("_EmissiveColor")) material.SetColor("_EmissiveColor", Color.black);
            }
            if (material.HasProperty("_RimColor")) material.SetColor("_RimColor", Color.black);
            if (material.HasProperty("_TemperatureColor")) material.SetColor("_TemperatureColor", Color.black);
            if (material.HasProperty("_BurnColor")) material.SetColor("_BurnColor", Color.white);
            if (material.HasProperty("_BumpMap")) material.SetTexture("_BumpMap", null);
            shaded = new Color32[PaintCanvas.W * PaintCanvas.H];
            frame = new Color32[PaintCanvas.W * PaintCanvas.H];

            ghost.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer r = ghost.AddComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            // the phantom IS the planet now: it hangs on the planet itself and replaces how it looks
            if (realTransform != null)
            {
                ghost.transform.SetParent(realTransform, false);
                ghost.transform.localPosition = Vector3.zero;
                ghost.transform.localRotation = Quaternion.identity;
                Vector3 s = realTransform.lossyScale;
                ghost.transform.localScale = new Vector3(1f / s.x, 1f / s.y, 1f / s.z);

                foreach (Renderer rr in realTransform.GetComponentsInChildren<Renderer>(true))
                {
                    if (rr == r) continue;
                    if (rr.gameObject.name.ToLowerInvariant().Contains("ring")) continue; // keep the rings
                    hidden.Add(rr);
                    hiddenWasEnabled.Add(rr.enabled);
                    rr.enabled = false;
                }
                // KSP turns the planet back on every frame (fading by distance), so hide it
                // again right before each camera draws
                Camera.onPreCull += HideRealPlanet;
            }
            Canvas.Dirty = true;
        }

        private void HideRealPlanet(Camera cam)
        {
            for (int i = 0; i < hidden.Count; i++)
                if (hidden[i] != null && hidden[i].enabled) hidden[i].enabled = false;
        }

        private Vector3d LocalDir(Quaternion inv, double lat, double lon)
        {
            Vector3d d = Body.GetRelSurfaceNVector(lat, lon);
            Vector3 v = inv * new Vector3((float)d.x, (float)d.y, (float)d.z).normalized;
            return new Vector3d(v.x, v.y, v.z);
        }

        private void UpdateGhost()
        {
            double inv = ScaledSpace.InverseScaleFactor;
            double minR = Body.Radius * 0.3;
            for (int k = 0; k < dirs.Length; k++)
            {
                double h = Canvas.SampleHeightUV(uvs[k].x, uvs[k].y) * Exaggeration;
                double radius = Math.Max(minR, Body.Radius + h) * inv;
                verts[k] = dirs[k] * (float)radius;
            }
            mesh.vertices = verts;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();

            Canvas.Dirty = false;
            exaggerationShown = Exaggeration;
            shadedDirty = true;
        }

        /// <summary>Painted colours with hill shading and blue seas, so the relief is easy to see.</summary>
        private void UpdateShading()
        {
            int W = PaintCanvas.W, H = PaintCanvas.H;
            float[] h = Canvas.Height;
            Color32[] c = Canvas.Color;
            double dy = Math.PI * Body.Radius / H;                  // metres per pixel north-south
            float boost = 4f * Mathf.Max(1f, Exaggeration);        // makes small hills visible
            Color sea = new Color(0.12f, 0.28f, 0.55f);
            for (int y = 0; y < H; y++)
            {
                double dx = Math.Max(2.0 * Math.PI * Body.Radius * Math.Cos(Canvas.LatOfRow(y) * Math.PI / 180.0) / W, dy * 0.2);
                int yU = Math.Min(H - 1, y + 1), yD = Math.Max(0, y - 1);
                for (int x = 0; x < W; x++)
                {
                    int xL = x == 0 ? W - 1 : x - 1, xR = x == W - 1 ? 0 : x + 1;
                    int i = y * W + x;
                    float gx = (float)((h[y * W + xR] - h[y * W + xL]) / (2 * dx)) * boost;
                    float gy = (float)((h[yU * W + x] - h[yD * W + x]) / (2 * dy)) * boost;
                    float shade = 1f + (-gx * 0.6f + gy * 0.6f) / Mathf.Sqrt(1f + gx * gx + gy * gy);
                    shade = Mathf.Clamp(shade, 0.35f, 1.45f);
                    Color col = c[i];
                    if (h[i] < 0) col = Color.Lerp(col, sea, 0.7f);
                    col.r *= shade; col.g *= shade; col.b *= shade; col.a = 1f;
                    shaded[i] = col;
                }
            }
            shadedDirty = false;
        }

        /// <summary>Copies the shaded picture to the phantom and draws the brush circle on it.</summary>
        private void UpdateTexture()
        {
            Array.Copy(shaded, frame, frame.Length);
            if (HasCursor && !Loading)
            {
                Color32 ring = IsColorBrush(Brush) ? PaintColor : new Color32(255, 220, 40, 255);
                if (IsColorBrush(Brush)) ring = new Color32((byte)(255 - ring.r / 2), (byte)(255 - ring.g / 2), (byte)(255 - ring.b / 2), 255);
                DrawRing(CursorLat, CursorLon, SizeKm * 1000.0 / Body.Radius, ring);
            }
            texture.SetPixels32(frame);
            texture.Apply();
        }

        private void DrawRing(double lat, double lon, double r, Color32 color)
        {
            int W = PaintCanvas.W, H = PaintCanvas.H;
            double pixelAngle = Math.PI / H;
            double width = Math.Max(pixelAngle * 1.5, r * 0.07);
            double outer = r + width;
            double rDeg = outer * 180.0 / Math.PI;
            double sLat0 = Math.Sin(lat * Math.PI / 180.0), cLat0 = Math.Cos(lat * Math.PI / 180.0);
            for (int y = 0; y < H; y++)
            {
                double rowLat = Canvas.LatOfRow(y);
                if (Math.Abs(rowLat - lat) > rDeg) continue;
                double sl = Math.Sin(rowLat * Math.PI / 180.0), cl = Math.Cos(rowLat * Math.PI / 180.0);
                for (int x = 0; x < W; x++)
                {
                    double dLon = (Canvas.LonOfCol(x) - lon) * Math.PI / 180.0;
                    double cosD = sl * sLat0 + cl * cLat0 * Math.Cos(dLon);
                    double d = Math.Acos(Math.Max(-1.0, Math.Min(1.0, cosD)));
                    if ((d > r - width && d < outer) || d < width * 0.8)
                        frame[y * W + x] = color;
                }
            }
        }

        // ================================================================== brush kinds

        public static bool IsColorBrush(BrushType b)
        {
            return b == BrushType.Paint || b == BrushType.Spots || b == BrushType.BlurColor || b == BrushType.Pipette;
        }

        public static bool IsStamp(BrushType b)
        {
            return b == BrushType.Mountain || b == BrushType.Crater || b == BrushType.Pipette;
        }

        // ================================================================== painting

        private void Update()
        {
            if (Body == null || ghost == null) return;

            // let the camera come close to the surface while painting
            if (PlanetariumCamera.fetch != null)
            {
                float close = (float)(Body.Radius * ScaledSpace.InverseScaleFactor * 1.08);
                if (PlanetariumCamera.fetch.minDistance > close) PlanetariumCamera.fetch.minDistance = close;
                Camera cam = PlanetariumCamera.Camera;
                if (cam != null && cam.nearClipPlane > close * 0.02f)
                {
                    if (oldNearClip < 0) oldNearClip = cam.nearClipPlane;
                    cam.nearClipPlane = close * 0.02f;
                }
            }

            FindCursor();
            bool overUi = BlockRect.Contains(new Vector2(Input.mousePosition.x, Screen.height - Input.mousePosition.y))
                          || GUIUtility.hotControl != 0;
            bool canPaint = HasCursor && !overUi && !Loading;
            if (canPaint) Lock(); else Unlock();

            if (canPaint && Input.GetMouseButtonDown(0))
            {
                Canvas.PushUndo();
                stroke = true;
                flattenTarget = Canvas.SampleHeight(CursorLat, CursorLon);
                if (IsStamp(Brush))
                {
                    if (Brush == BrushType.Pipette) PaintColor = Canvas.SampleColor(CursorLat, CursorLon);
                    else Canvas.Apply(Brush, CursorLat, CursorLon, SizeKm, Strength, Softness, 1f, PaintColor, flattenTarget);
                }
            }
            if (!Input.GetMouseButton(0)) stroke = false;

            if (stroke && canPaint && !IsStamp(Brush))
            {
                float dt = Mathf.Min(Time.deltaTime, 0.1f);
                Canvas.Apply(Brush, CursorLat, CursorLon, SizeKm, Strength, Softness, dt, PaintColor, flattenTarget);
            }

            // keyboard: Ctrl+Z undo, [ and ] brush size
            if ((Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl)) && Input.GetKeyDown(KeyCode.Z))
                Canvas.Undo();
            if (Input.GetKeyDown(KeyCode.LeftBracket)) SizeKm = Mathf.Max(0.5f, SizeKm / 1.25f);
            if (Input.GetKeyDown(KeyCode.RightBracket)) SizeKm = SizeKm * 1.25f;

            if ((Canvas.Dirty || exaggerationShown != Exaggeration) && Time.realtimeSinceStartup - lastMeshUpdate > 0.06f)
            {
                UpdateGhost();
                lastMeshUpdate = Time.realtimeSinceStartup;
            }
            bool cursorMoved = HasCursor && (Math.Abs(CursorLat - lastCursorLat) > 0.05 || Math.Abs(CursorLon - lastCursorLon) > 0.05
                               || lastCursorSize != SizeKm || lastCursorBrush != Brush);
            bool cursorGone = !HasCursor && lastCursorLat < 900;
            if (shadedDirty || cursorMoved || cursorGone)
            {
                if (shadedDirty) UpdateShading();
                UpdateTexture();
                lastCursorLat = HasCursor ? CursorLat : 999;
                lastCursorLon = CursorLon;
                lastCursorSize = SizeKm;
                lastCursorBrush = Brush;
            }
        }

        /// <summary>Where the mouse points on the planet.</summary>
        private void FindCursor()
        {
            HasCursor = false;
            Camera cam = PlanetariumCamera.Camera;
            if (cam == null || realTransform == null) return;

            Ray ray = cam.ScreenPointToRay(Input.mousePosition);
            Vector3 center = realTransform.position;
            float radius = (float)(Body.Radius * ScaledSpace.InverseScaleFactor);
            Vector3 oc = ray.origin - center;
            float b = Vector3.Dot(oc, ray.direction);
            float c = oc.sqrMagnitude - radius * radius;
            float disc = b * b - c;
            if (disc < 0) return;
            float t = -b - Mathf.Sqrt(disc);
            if (t < 0) return;

            // turn the hit into latitude/longitude using the phantom's own frame,
            // so the brush is always exactly under the mouse on the phantom
            Vector3 hit = ray.origin + ray.direction * t;
            Vector3 local = ghost.transform.InverseTransformPoint(hit);
            Vector3d d = new Vector3d(local.x, local.y, local.z).normalized;
            CursorLat = Math.Asin(Math.Max(-1.0, Math.Min(1.0, Vector3d.Dot(d, axisNorth)))) * 180.0 / Math.PI;
            CursorLon = Math.Atan2(Vector3d.Dot(d, axisLon90), Vector3d.Dot(d, axisLon0)) * 180.0 / Math.PI;
            HasCursor = true;
        }

        private void Lock()
        {
            if (locked) return;
            InputLockManager.SetControlLock(ControlTypes.TRACKINGSTATION_UI, LockId);
            locked = true;
        }

        private void Unlock()
        {
            if (!locked) return;
            InputLockManager.RemoveControlLock(LockId);
            locked = false;
        }

        // ================================================================== save

        /// <summary>Saves the painting into the body's look. The caller then saves the body.</summary>
        public void SaveInto(BodyDefinition def)
        {
            string heightFile = HeightFileName(Body.bodyName);
            string colorFile = ColorFileName(Body.bodyName);
            double offset, deformity;
            Canvas.Save(heightFile, colorFile, out offset, out deformity);

            Appearance a = def.Look;
            a.Terrain = TerrainMode.HeightMap;
            a.HeightMap = heightFile;
            a.HeightOffsetM = offset;
            a.HeightDeformityM = deformity;
            a.ColorMap = colorFile;
            a.UseTint = false;   // the painted colours already are the final colours

            // painted seas need water
            if (offset < 0 && a.Ocean == FeatureMode.Template && !Body.ocean)
                a.Ocean = FeatureMode.On;
        }
    }
}
