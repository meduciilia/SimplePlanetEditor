using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace SimplePlanetEditor
{
    /// <summary>
    /// How latitude/longitude turn into picture coordinates (u, v) for KSP height and colour maps.
    /// Found once by comparing a stock height map with the real terrain, so painted maps
    /// always end up exactly where they were painted.
    /// </summary>
    public static class MapMapping
    {
        // u = frac(LonSign * lon / 360 + LonOffset);  v = 0.5 + LatSign * lat / 180
        public static int LonSign = 1;
        public static double LonOffset = 0.25;
        public static int LatSign = 1;
        public static bool Calibrated;

        public static void LatLonToUV(double lat, double lon, out double u, out double v)
        {
            u = LonSign * lon / 360.0 + LonOffset;
            u -= Math.Floor(u);
            v = 0.5 + LatSign * lat / 180.0;
        }

        public static void UVToLatLon(double u, double v, out double lat, out double lon)
        {
            lat = (v - 0.5) * 180.0 * LatSign;
            lon = (u - LonOffset) * 360.0 * LonSign;
            lon = ((lon + 180.0) % 360.0 + 360.0) % 360.0 - 180.0;
        }

        /// <summary>Tries all 16 possible layouts and keeps the one that matches a real stock map best.</summary>
        public static void Calibrate()
        {
            if (Calibrated) return;
            Calibrated = true;
            try
            {
                CelestialBody body;
                MapSO map;
                double offset, deformity;
                if (!FindHeightMap(out body, out map, out offset, out deformity))
                {
                    Debug.LogWarning("[SPE] No stock height map found, using the default map layout");
                    return;
                }

                System.Random rnd = new System.Random(1234);
                int n = 1500;
                double[] lats = new double[n], lons = new double[n], real = new double[n];
                for (int i = 0; i < n; i++)
                {
                    lats[i] = rnd.NextDouble() * 140.0 - 70.0;
                    lons[i] = rnd.NextDouble() * 360.0 - 180.0;
                    real[i] = body.TerrainAltitude(lats[i], lons[i], true);
                }

                double best = double.MinValue;
                int[] signs = { 1, -1 };
                double[] offsets = { 0, 0.25, 0.5, 0.75 };
                foreach (int ls in signs)
                    foreach (double lo in offsets)
                        foreach (int la in signs)
                        {
                            double[] mapped = new double[n];
                            for (int i = 0; i < n; i++)
                            {
                                double u = ls * lons[i] / 360.0 + lo;
                                u -= Math.Floor(u);
                                double v = 0.5 + la * lats[i] / 180.0;
                                mapped[i] = map.GetPixelFloat(u, v);
                            }
                            double c = Correlation(real, mapped);
                            if (c > best)
                            {
                                best = c;
                                LonSign = ls; LonOffset = lo; LatSign = la;
                            }
                        }
                Debug.Log("[SPE] Map layout from " + body.bodyName + ": lonSign=" + LonSign + " lonOffset=" + LonOffset
                          + " latSign=" + LatSign + " (match " + best.ToString("0.000") + ")");
            }
            catch (Exception ex)
            {
                Debug.LogError("[SPE] Map calibration failed, using the default layout: " + ex.Message);
            }
        }

        private static bool FindHeightMap(out CelestialBody body, out MapSO map, out double offset, out double deformity)
        {
            body = null; map = null; offset = 0; deformity = 0;
            string[] preferred = { "Mun", "Kerbin", "Duna", "Moho", "Ike", "Tylo", "Eeloo" };
            List<CelestialBody> order = new List<CelestialBody>();
            foreach (string name in preferred)
            {
                CelestialBody b = BodyRegistry.GameBody(name);
                if (b != null) order.Add(b);
            }
            foreach (CelestialBody b in FlightGlobals.Bodies) if (!order.Contains(b)) order.Add(b);

            foreach (CelestialBody b in order)
            {
                if (b.pqsController == null) continue;
                foreach (PQSMod_VertexHeightMap m in b.pqsController.GetComponentsInChildren<PQSMod_VertexHeightMap>(true))
                {
                    if (m.heightMap == null || !m.modEnabled) continue;
                    body = b;
                    map = m.heightMap;
                    offset = m.heightMapOffset;
                    deformity = m.heightMapDeformity;
                    return true;
                }
            }
            return false;
        }

        private static double Correlation(double[] a, double[] b)
        {
            int n = a.Length;
            double ma = 0, mb = 0;
            for (int i = 0; i < n; i++) { ma += a[i]; mb += b[i]; }
            ma /= n; mb /= n;
            double sab = 0, saa = 0, sbb = 0;
            for (int i = 0; i < n; i++)
            {
                double da = a[i] - ma, db = b[i] - mb;
                sab += da * db; saa += da * da; sbb += db * db;
            }
            if (saa <= 0 || sbb <= 0) return 0;
            return sab / Math.Sqrt(saa * sbb);
        }
    }
}
