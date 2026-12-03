using KSP.UI.Screens;
using UnityEngine;

namespace SimplePlanetEditor
{
    /// <summary>
    /// Entry point: lives in the Tracking Station and adds the SPE button to the toolbar.
    /// </summary>
    [KSPAddon(KSPAddon.Startup.TrackingStation, false)]
    public class SPEAddon : MonoBehaviour
    {
        public static SPEAddon Instance { get; private set; }

        private ApplicationLauncherButton button;
        private EditorWindow window;
        private Texture2D icon;

        private void Awake()
        {
            Instance = this;
        }

        private void Start()
        {
            window = new EditorWindow();
            GameEvents.onGUIApplicationLauncherReady.Add(AddButton);
            GameEvents.onGUIApplicationLauncherDestroyed.Add(RemoveButton);
            if (ApplicationLauncher.Ready) AddButton();
        }

        private void AddButton()
        {
            if (button != null || ApplicationLauncher.Instance == null) return;
            button = ApplicationLauncher.Instance.AddModApplication(
                () => SetOpen(true),
                () => SetOpen(false),
                null, null, null, null,
                ApplicationLauncher.AppScenes.TRACKSTATION,
                LoadIcon());
        }

        private void RemoveButton()
        {
            if (button != null && ApplicationLauncher.Instance != null)
                ApplicationLauncher.Instance.RemoveModApplication(button);
            button = null;
        }

        /// <summary>Opens or closes the editor and keeps the toolbar button in sync.</summary>
        public void SetOpen(bool open)
        {
            if (window == null) return;
            window.Show(open);
            if (button != null)
            {
                if (open) button.SetTrue(false);
                else button.SetFalse(false);
            }
        }

        private Texture2D LoadIcon()
        {
            if (icon != null) return icon;
            if (GameDatabase.Instance.ExistsTexture("SimplePlanetEditor/Icons/spe_icon"))
                icon = GameDatabase.Instance.GetTexture("SimplePlanetEditor/Icons/spe_icon", false);
            if (icon == null)
            {
                // fallback: a simple drawn planet
                icon = new Texture2D(38, 38, TextureFormat.ARGB32, false);
                for (int x = 0; x < 38; x++)
                    for (int y = 0; y < 38; y++)
                    {
                        float dx = x - 18.5f, dy = y - 18.5f;
                        float r = Mathf.Sqrt(dx * dx + dy * dy);
                        icon.SetPixel(x, y, r < 12f ? new Color(0.4f, 0.8f, 1f) : Color.clear);
                    }
                icon.Apply();
            }
            return icon;
        }

        private void OnGUI()
        {
            if (window != null) window.OnGUI();
        }

        private void OnDestroy()
        {
            GameEvents.onGUIApplicationLauncherReady.Remove(AddButton);
            GameEvents.onGUIApplicationLauncherDestroyed.Remove(RemoveButton);
            RemoveButton();
            if (window != null) window.Destroy();
            if (Instance == this) Instance = null;
        }
    }
}
