using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace SimplePlanetEditor
{
    public enum BrushType
    {
        // terrain
        Raise, Lower, Smooth, Flatten, Plateau, Hills, Ridges, Mountain, Crater, Canyon, Sea, Erase,
        // colour
        Paint, Spots, BlurColor, Pipette
    }

    /// <summary>
    /// The picture being painted: heights (metres above sea level) and colours,
    /// stored in the same layout as KSP height/colour maps (row 0 = bottom of the picture).
    /// </summary>
    public class PaintCanvas
    {
        public const int W = 1024;
        public const int H = 512;

        public float[] Height = new float[W * H];
        public Color32[] Color = new Color32[W * H];
        private float[] origHeight;
        private Color32[] origColor;

        public readonly double RadiusM;
        public readonly float HeightUnit;       // "one brush step" in metres, depends on planet size

        // latitude / longitude of every row / column
        private readonly double[] rowLat = new double[H];
        private readonly double[] colLon = new double[W];
        private readonly double[] sinLat = new double[H], cosLat = new double[H];
        private readonly double[] sinLon = new double[W], cosLon = new double[W];

        private readonly Stack<KeyValuePair<float[], Color32[]>> undo = new Stack<KeyValuePair<float[], Color32[]>>();
        public bool Dirty;

        public PaintCanvas(double radiusM)
        {
            RadiusM = radiusM;
            HeightUnit = Mathf.Clamp((float)(radiusM * 0.03), 150f, 4000f);
            for (int y = 0; y < H; y++)
            {
                double lat, lon;
                MapMapping.UVToLatLon(0, (y + 0.5) / H, out lat, out lon);
                rowLat[y] = lat;
                sinLat[y] = Math.Sin(lat * Math.PI / 180.0);
                cosLat[y] = Math.Cos(lat * Math.PI / 180.0);
            }
            for (int x = 0; x < W; x++)
            {
                double lat, lon;
                MapMapping.UVToLatLon((x + 0.5) / W, 0.5, out lat, out lon);
                colLon[x] = lon;
                sinLon[x] = Math.Sin(lon * Math.PI / 180.0);
                cosLon[x] = Math.Cos(lon * Math.PI / 180.0);
            }
        }

        public void RememberOriginal()
        {
            origHeight = (float[])Height.Clone();
            origColor = (Color32[])Color.Clone();
        }

        public double LatOfRow(int y) { return rowLat[y]; }
        public double LonOfCol(int x) { return colLon[x]; }

        // ------------------------------------------------------------------ sampling

        public void PixelOf(double lat, double lon, out double px, out double py)
        {
            double u, v;
            MapMapping.LatLonToUV(lat, lon, out u, out v);
            px = u * W - 0.5;
            py = v * H - 0.5;
        }

        public float SampleHeight(double lat, double lon)
        {
            double px, py;
            PixelOf(lat, lon, out px, out py);
            int x0 = (int)Math.Floor(px), y0 = (int)Math.Floor(py);
            float fx = (float)(px - x0), fy = (float)(py - y0);
            float h00 = H_(x0, y0), h10 = H_(x0 + 1, y0), h01 = H_(x0, y0 + 1), h11 = H_(x0 + 1, y0 + 1);
            return Mathf.Lerp(Mathf.Lerp(h00, h10, fx), Mathf.Lerp(h01, h11, fx), fy);
        }

        /// <summary>Height at picture coordinates u, v (0..1).</summary>
        public float SampleHeightUV(double u, double v)
        {
            double px = u * W - 0.5, py = v * H - 0.5;
            int x0 = (int)Math.Floor(px), y0 = (int)Math.Floor(py);
            float fx = (float)(px - x0), fy = (float)(py - y0);
            float h00 = H_(x0, y0), h10 = H_(x0 + 1, y0), h01 = H_(x0, y0 + 1), h11 = H_(x0 + 1, y0 + 1);
            return Mathf.Lerp(Mathf.Lerp(h00, h10, fx), Mathf.Lerp(h01, h11, fx), fy);
        }

        public Color32 SampleColor(double lat, double lon)
        {
            double px, py;
            PixelOf(lat, lon, out px, out py);
            int x = Wrap((int)Math.Round(px));
            int y = Mathf.Clamp((int)Math.Round(py), 0, H - 1);
            return Color[y * W + x];
        }

        private static int Wrap(int x) { x %= W; return x < 0 ? x + W : x; }
        private float H_(int x, int y) { return Height[Mathf.Clamp(y, 0, H - 1) * W + Wrap(x)]; }

        public float MinHeight()
        {
            float m = float.MaxValue;
            foreach (float h in Height) if (h < m) m = h;
            return m;
        }

        public float MaxHeight()
        {
            float m = float.MinValue;
            foreach (float h in Height) if (h > m) m = h;
            return m;
        }

        // ------------------------------------------------------------------ undo

        public void PushUndo()
        {
            undo.Push(new KeyValuePair<float[], Color32[]>((float[])Height.Clone(), (Color32[])Color.Clone()));
            // keep memory in check: only the last 15 steps
            if (undo.Count > 15)
            {
                KeyValuePair<float[], Color32[]>[] items = undo.ToArray();
                undo.Clear();
                for (int i = 14; i >= 0; i--) undo.Push(items[i]);
            }
        }

        public bool Undo()
        {
            if (undo.Count == 0) return false;
            KeyValuePair<float[], Color32[]> s = undo.Pop();
            Height = s.Key;
            Color = s.Value;
            Dirty = true;
            return true;
        }

        public int UndoCount { get { return undo.Count; } }

        // ------------------------------------------------------------------ brushes

        /// <summary>
        /// Applies a brush around (lat, lon).
        /// sizeKm: radius on the surface; strength 0..1; dt: seconds (continuous brushes) or 1 (stamps).
        /// </summary>
        public void Apply(BrushType brush, double lat, double lon, double sizeKm, float strength, float softness,
                          float dt, Color32 paintColor, float flattenTarget)
        {
            double r = sizeKm * 1000.0 / RadiusM;          // angular radius (radians)
            if (r <= 0) return;
            double reach = brush == BrushType.Crater ? r * 1.5 : r;
            double rDeg = reach * 180.0 / Math.PI;
            double sLat0 = Math.Sin(lat * Math.PI / 180.0), cLat0 = Math.Cos(lat * Math.PI / 180.0);
            double lonRad0 = lon * Math.PI / 180.0;
            double cLon0 = Math.Cos(lonRad0), sLon0 = Math.Sin(lonRad0);
            double cosReach = Math.Cos(reach);
            float rate = HeightUnit * 1.5f * strength * dt;  // metres per application
            float blend = Mathf.Clamp01(strength * dt * 6f);
            float rMetres = (float)(sizeKm * 1000.0);

            float[] source = (brush == BrushType.Smooth) ? (float[])Height.Clone() : null;
            Color32[] colorSource = (brush == BrushType.BlurColor) ? (Color32[])Color.Clone() : null;

            for (int y = 0; y < H; y++)
            {
                if (Math.Abs(rowLat[y] - lat) > rDeg) continue;
                double sl = sinLat[y], cl = cosLat[y];
                for (int x = 0; x < W; x++)
                {
                    double cosD = sl * sLat0 + cl * cLat0 * (cosLon[x] * cLon0 + sinLon[x] * sLon0);
                    if (cosD < cosReach) continue;
                    double d = Math.Acos(Math.Min(1.0, cosD));
                    float t = (float)(d / r);                // 0 at centre, 1 at the edge
                    float f = Falloff(t, softness);
                    int i = y * W + x;

                    switch (brush)
                    {
                        case BrushType.Raise: Height[i] += rate * f; break;
                        case BrushType.Lower: Height[i] -= rate * f; break;
                        case BrushType.Smooth:
                            Height[i] = Mathf.Lerp(Height[i], Average(source, x, y), Mathf.Clamp01(blend * f * 1.5f));
                            break;
                        case BrushType.Flatten:
                            Height[i] = Mathf.Lerp(Height[i], flattenTarget, Mathf.Clamp01(blend * f));
                            break;
                        case BrushType.Plateau:
                            // raises everything inside up to a flat top
                            Height[i] = Mathf.Max(Height[i], Mathf.Lerp(Height[i], flattenTarget, Mathf.Clamp01(blend * f * 2f)));
                            break;
                        case BrushType.Hills:
                            Height[i] += rate * f * Noise.Fbm(sl, cl, x, this, 6.0 / r, 4);
                            break;
                        case BrushType.Ridges:
                            Height[i] += rate * f * (Noise.Ridged(sl, cl, x, this, 4.0 / r, 4) * 2f - 0.6f);
                            break;
                        case BrushType.Mountain:
                            // stamp: a rough cone
                            if (t < 1f)
                            {
                                float cone = (1f - t) * (1f - t) * (0.75f + 0.25f * Noise.Fbm(sl, cl, x, this, 8.0 / r, 3));
                                Height[i] += Mathf.Min(rMetres * 0.4f, HeightUnit * 4f) * strength * cone;
                            }
                            break;
                        case BrushType.Crater:
                            Height[i] += Mathf.Min(rMetres * 0.25f, HeightUnit * 3f) * strength * CraterShape(t);
                            break;
                        case BrushType.Canyon:
                            Height[i] -= rate * f * (1f - Mathf.Abs(Noise.Fbm(sl, cl, x, this, 3.0 / r, 3))) * 1.5f;
                            break;
                        case BrushType.Sea:
                            float floor = -HeightUnit * 0.6f;
                            if (Height[i] > floor)
                                Height[i] = Mathf.Lerp(Height[i], floor, Mathf.Clamp01(blend * f));
                            break;
                        case BrushType.Erase:
                            if (origHeight != null)
                            {
                                Height[i] = Mathf.Lerp(Height[i], origHeight[i], Mathf.Clamp01(blend * f));
                                Color[i] = Color32.Lerp(Color[i], origColor[i], Mathf.Clamp01(blend * f));
                            }
                            break;
                        case BrushType.Paint:
                            Color[i] = Color32.Lerp(Color[i], paintColor, Mathf.Clamp01(blend * f));
                            break;
                        case BrushType.Spots:
                            float spot = Mathf.Clamp01(Noise.Fbm(sl, cl, x, this, 10.0 / r, 3) * 1.5f + 0.2f);
                            Color[i] = Color32.Lerp(Color[i], paintColor, Mathf.Clamp01(blend * f * spot));
                            break;
                        case BrushType.BlurColor:
                            Color[i] = Color32.Lerp(Color[i], AverageColor(colorSource, x, y), Mathf.Clamp01(blend * f * 1.5f));
                            break;
                    }
                }
            }
            Dirty = true;
        }

        private static float Falloff(float t, float softness)
        {
            if (t >= 1f) return 0f;
            float hard = 1f - Mathf.Clamp01(softness);    // part of the radius at full strength
            if (t <= hard) return 1f;
            float k = (t - hard) / Mathf.Max(0.0001f, 1f - hard);
            return 0.5f + 0.5f * Mathf.Cos(k * Mathf.PI);
        }

        private static float CraterShape(float t)
        {
            float bowl = t < 1f ? -(1f - t * t) : 0f;
            float rim = 0.45f * Mathf.Exp(-((t - 1f) / 0.18f) * ((t - 1f) / 0.18f));
            return bowl + rim;
        }

        private float Average(float[] src, int x, int y)
        {
            float sum = 0;
            for (int dy = -2; dy <= 2; dy++)
                for (int dx = -2; dx <= 2; dx++)
                    sum += src[Mathf.Clamp(y + dy, 0, H - 1) * W + Wrap(x + dx)];
            return sum / 25f;
        }

        private Color32 AverageColor(Color32[] src, int x, int y)
        {
            int r = 0, g = 0, b = 0;
            for (int dy = -2; dy <= 2; dy++)
                for (int dx = -2; dx <= 2; dx++)
                {
                    Color32 c = src[Mathf.Clamp(y + dy, 0, H - 1) * W + Wrap(x + dx)];
                    r += c.r; g += c.g; b += c.b;
                }
            return new Color32((byte)(r / 25), (byte)(g / 25), (byte)(b / 25), 255);
        }

        // ------------------------------------------------------------------ whole-planet tools

        /// <summary>Colours the whole planet by height: low = dark version of the colour, high = light.</summary>
        public void ColorByHeight(Color32 baseColor, Color32 seaFloor)
        {
            float min = MinHeight(), max = MaxHeight();
            float range = Mathf.Max(1f, max - Mathf.Max(0f, min));
            UnityEngine.Color c = baseColor;
            for (int i = 0; i < Height.Length; i++)
            {
                float h = Height[i];
                if (h < 0) { Color[i] = seaFloor; continue; }
                float k = (h - Mathf.Max(0f, min)) / range;
                UnityEngine.Color shade = UnityEngine.Color.Lerp(c * 0.45f, UnityEngine.Color.Lerp(c, UnityEngine.Color.white, 0.55f), k);
                shade.a = 1f;
                Color[i] = shade;
            }
            Dirty = true;
        }

        public void SmoothAll()
        {
            float[] src = (float[])Height.Clone();
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                    Height[y * W + x] = Mathf.Lerp(src[y * W + x], Average(src, x, y), 0.5f);
            Dirty = true;
        }

        // ------------------------------------------------------------------ load / save

        /// <summary>Starts from a smooth ball in one colour.</summary>
        public void FillFlat(Color32 c)
        {
            for (int i = 0; i < Height.Length; i++) { Height[i] = 0; Color[i] = c; }
            Dirty = true;
        }

        /// <summary>Loads previously painted pictures. Returns false if they are missing.</summary>
        public bool LoadPictures(string heightFile, double offset, double deformity, string colorFile)
        {
            Texture2D h = LoadPng(heightFile);
            if (h == null) return false;
            Color32[] hp = Scale(h, W, H);
            for (int i = 0; i < Height.Length; i++)
                Height[i] = (float)(offset + deformity * (hp[i].r / 255.0));
            UnityEngine.Object.Destroy(h);

            Texture2D c = LoadPng(colorFile);
            if (c != null)
            {
                Color = Scale(c, W, H);
                UnityEngine.Object.Destroy(c);
            }
            Dirty = true;
            return true;
        }

        private static Texture2D LoadPng(string file)
        {
            if (!BodyRegistry.ImageExists(file)) return null;
            Texture2D t = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (!ImageConversion.LoadImage(t, File.ReadAllBytes(Path.Combine(BodyRegistry.TextureDir, file)))) return null;
            return t;
        }

        /// <summary>Nearest-pixel resize of a readable texture to w x h (row 0 = bottom).</summary>
        public static Color32[] Scale(Texture2D t, int w, int h)
        {
            Color32[] src = t.GetPixels32();
            int sw = t.width, sh = t.height;
            Color32[] dst = new Color32[w * h];
            for (int y = 0; y < h; y++)
            {
                int sy = Mathf.Min(sh - 1, y * sh / h);
                for (int x = 0; x < w; x++)
                    dst[y * w + x] = src[sy * sw + Mathf.Min(sw - 1, x * sw / w)];
            }
            return dst;
        }

        /// <summary>Writes both pictures. Returns offset and deformity for the height map.</summary>
        public void Save(string heightFile, string colorFile, out double offset, out double deformity)
        {
            float min = MinHeight(), max = MaxHeight();
            if (max - min < 1f) max = min + 1f;
            offset = min;
            deformity = max - min;

            Texture2D ht = new Texture2D(W, H, TextureFormat.RGB24, false);
            Color32[] hp = new Color32[W * H];
            for (int i = 0; i < hp.Length; i++)
            {
                byte g = (byte)Mathf.Clamp(Mathf.RoundToInt((Height[i] - min) / (max - min) * 255f), 0, 255);
                hp[i] = new Color32(g, g, g, 255);
            }
            ht.SetPixels32(hp);
            ht.Apply();
            Directory.CreateDirectory(BodyRegistry.TextureDir);
            File.WriteAllBytes(Path.Combine(BodyRegistry.TextureDir, heightFile), ImageConversion.EncodeToPNG(ht));
            UnityEngine.Object.Destroy(ht);

            Texture2D ct = new Texture2D(W, H, TextureFormat.RGB24, false);
            ct.SetPixels32(Color);
            ct.Apply();
            File.WriteAllBytes(Path.Combine(BodyRegistry.TextureDir, colorFile), ImageConversion.EncodeToPNG(ct));
            UnityEngine.Object.Destroy(ct);
            Dirty = false;
        }

        // ------------------------------------------------------------------ for the noise brushes

        public double SinLon(int x) { return sinLon[x]; }
        public double CosLon(int x) { return cosLon[x]; }
    }

    /// <summary>Small 3D value noise on the sphere (no seams at the edges of the map).</summary>
    public static class Noise
    {
        private static float Hash(int x, int y, int z)
        {
            unchecked
            {
                int h = x * 374761393 + y * 668265263 + z * 1274126177;
                h = (h ^ (h >> 13)) * 1274126177;
                h ^= h >> 16;
                return (h & 0xffff) / 65535f;
            }
        }

        private static float Smooth(float t) { return t * t * (3f - 2f * t); }

        public static float Value(double px, double py, double pz)
        {
            int x0 = (int)Math.Floor(px), y0 = (int)Math.Floor(py), z0 = (int)Math.Floor(pz);
            float fx = Smooth((float)(px - x0)), fy = Smooth((float)(py - y0)), fz = Smooth((float)(pz - z0));
            float c000 = Hash(x0, y0, z0), c100 = Hash(x0 + 1, y0, z0), c010 = Hash(x0, y0 + 1, z0), c110 = Hash(x0 + 1, y0 + 1, z0);
            float c001 = Hash(x0, y0, z0 + 1), c101 = Hash(x0 + 1, y0, z0 + 1), c011 = Hash(x0, y0 + 1, z0 + 1), c111 = Hash(x0 + 1, y0 + 1, z0 + 1);
            float a = Mathf.Lerp(Mathf.Lerp(c000, c100, fx), Mathf.Lerp(c010, c110, fx), fy);
            float b = Mathf.Lerp(Mathf.Lerp(c001, c101, fx), Mathf.Lerp(c011, c111, fx), fy);
            return Mathf.Lerp(a, b, fz) * 2f - 1f;   // -1..1
        }

        /// <summary>Fractal noise at the point of the map (sinLat, cosLat, column), -1..1.</summary>
        public static float Fbm(double sinLat, double cosLat, int x, PaintCanvas c, double freq, int octaves)
        {
            double px = cosLat * c.CosLon(x), py = cosLat * c.SinLon(x), pz = sinLat;
            float sum = 0, amp = 1, norm = 0;
            for (int o = 0; o < octaves; o++)
            {
                sum += amp * Value(px * freq + 17.3, py * freq + 5.1, pz * freq - 9.7);
                norm += amp;
                amp *= 0.5f;
                freq *= 2.0;
            }
            return sum / norm;
        }

        /// <summary>Sharp ridges, 0..1.</summary>
        public static float Ridged(double sinLat, double cosLat, int x, PaintCanvas c, double freq, int octaves)
        {
            float n = Fbm(sinLat, cosLat, x, c, freq, octaves);
            return 1f - Mathf.Abs(n);
        }
    }
}
