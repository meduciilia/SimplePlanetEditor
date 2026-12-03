using System;
using UnityEngine;

namespace SimplePlanetEditor
{
    /// <summary>
    /// Draws a "ghost" orbit line and a ghost sphere in the map / tracking station,
    /// so the player can see the orbit before saving. Real bodies are never moved.
    /// </summary>
    public class OrbitPreview : MonoBehaviour
    {
        private const int Points = 256;
        private const int ScaledLayer = 10; // "Scaled Scenery", the layer planets use in map view

        private LineRenderer line;
        private GameObject sphere;
        private Material material;
        private Vector3[] positions = new Vector3[Points + 1];

        private Orbit orbit;
        private CelestialBody parent;
        private double radiusM;

        public static OrbitPreview Create()
        {
            GameObject go = new GameObject("SPE_OrbitPreview");
            go.layer = ScaledLayer;
            return go.AddComponent<OrbitPreview>();
        }

        private void Awake()
        {
            Shader shader = Shader.Find("Sprites/Default");
            if (shader == null) shader = Shader.Find("Legacy Shaders/Particles/Alpha Blended");
            material = new Material(shader);

            line = gameObject.AddComponent<LineRenderer>();
            line.useWorldSpace = true;
            line.loop = false;
            line.positionCount = Points + 1;
            line.material = material;
            line.startColor = new Color(1f, 0.85f, 0.2f, 0.9f);
            line.endColor = line.startColor;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;

            sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            sphere.name = "SPE_GhostBody";
            sphere.layer = ScaledLayer;
            Collider c = sphere.GetComponent<Collider>();
            if (c != null) Destroy(c);
            Renderer r = sphere.GetComponent<Renderer>();
            r.material = material;
            r.material.color = new Color(1f, 1f, 1f, 0.6f);
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;

            SetVisible(false);
        }

        /// <summary>Shows the orbit of the definition. Returns false if the parent is not in the game yet.</summary>
        public bool Show(BodyDefinition d)
        {
            parent = BodyRegistry.GameBody(d.ParentName);
            if (parent == null)
            {
                SetVisible(false);
                return false;
            }

            double sma = d.SemiMajorAxis(parent.Radius);
            double e = d.Eccentricity(parent.Radius);
            orbit = new Orbit(d.Inclination, e, sma, d.LAN, d.ArgPe,
                              d.MeanAnomalyDeg * Math.PI / 180.0, d.Epoch, parent);
            radiusM = d.RadiusM;
            SetVisible(true);
            return true;
        }

        public void Hide()
        {
            SetVisible(false);
            orbit = null;
        }

        private void SetVisible(bool visible)
        {
            if (line != null) line.enabled = visible;
            if (sphere != null) sphere.SetActive(visible);
        }

        private void LateUpdate()
        {
            if (orbit == null || parent == null) return;
            Camera cam = PlanetariumCamera.Camera;
            if (cam == null) return;

            // orbit line (positions are recalculated every frame because the parent moves)
            Vector3d parentPos = parent.position;
            for (int i = 0; i <= Points; i++)
            {
                double trueAnomaly = 2.0 * Math.PI * i / Points;
                Vector3d world = parentPos + orbit.getRelativePositionFromTrueAnomaly(trueAnomaly).xzy;
                positions[i] = ScaledSpace.LocalToScaledSpace(world);
            }
            line.SetPositions(positions);

            // ghost body at its current position
            double ut = Planetarium.GetUniversalTime();
            Vector3d bodyWorld = parentPos + orbit.getRelativePositionAtUT(ut).xzy;
            Vector3 bodyScaled = ScaledSpace.LocalToScaledSpace(bodyWorld);
            sphere.transform.position = bodyScaled;

            float distance = Vector3.Distance(cam.transform.position, bodyScaled);
            float realSize = (float)(radiusM * 2.0) * ScaledSpace.InverseScaleFactor;
            float minSize = distance * 0.01f; // always visible, even when zoomed out
            sphere.transform.localScale = Vector3.one * Mathf.Max(realSize, minSize);

            // keep the line about the same thickness on screen
            float lineDistance = Vector3.Distance(cam.transform.position, ScaledSpace.LocalToScaledSpace(parentPos));
            line.widthMultiplier = Mathf.Max(lineDistance * 0.002f, 0.01f);
        }

        private void OnDestroy()
        {
            if (sphere != null) Destroy(sphere);
            if (material != null) Destroy(material);
        }
    }
}
