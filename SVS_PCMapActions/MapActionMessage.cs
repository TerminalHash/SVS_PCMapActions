#nullable enable
using Il2CppInterop.Runtime;
using SV;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SVS_PCMapActions
{
    // Small on-screen line for action failures
    // example for that code picked from SVS_SixthSence
    internal static class MapActionMessage
    {
        private const float VisibleSeconds = 3f;

        private static GameObject? _root;
        private static TextMeshProUGUI? _text;
        private static Material? _material;
        private static float _hideAt;
        private static bool _fontWarned;

        internal static void Prepare(SimulationScene scene)
        {
            if (_root != null || scene == null) return;

            // The canvas is destroyed with the previous scene; its material is
            // not, so release the stale one before building a new line.
            if (_material != null) UnityEngine.Object.Destroy(_material);
            _material = null;

            TMP_FontAsset? font = FindResource<TMP_FontAsset>("tmp_sv_default");
            if (font == null)
            {
                if (!_fontWarned)
                {
                    _fontWarned = true;
                    Plugin.Warn("[UI] TMP font 'tmp_sv_default' was not found; action line disabled.");
                }
                return;
            }

            GameObject root = new GameObject("SVS_PCMapActions_Message");
            root.layer = 5;
            root.transform.SetParent(scene.transform, false);

            Canvas canvas = root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 51;

            CanvasScaler scaler = root.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);

            GameObject lineObject = new GameObject("Line");
            lineObject.layer = 5;
            lineObject.transform.SetParent(root.transform, false);

            RectTransform rect = lineObject.AddComponent<RectTransform>();
            // Bottom-left corner, clear of SixthSense's on-screen lines.
            rect.anchorMin = new Vector2(0f, 0f);
            rect.anchorMax = new Vector2(0f, 0f);
            rect.pivot = new Vector2(0f, 0f);
            rect.anchoredPosition = new Vector2(40f, 40f);
            rect.sizeDelta = new Vector2(900f, 120f);

            TextMeshProUGUI text = lineObject.AddComponent<TextMeshProUGUI>();
            text.font = font;
            text.fontSize = 20f;
            text.alignment = TextAlignmentOptions.BottomLeft;
            text.overflowMode = TextOverflowModes.Overflow;
            text.raycastTarget = false;
            text.color = Color.white;
            text.text = string.Empty;

            Material? sourceMaterial = FindResource<Material>("tmp_sv_default Material");
            if (sourceMaterial != null)
            {
                Material material = new Material(sourceMaterial);
                material.name = "tmp_sv_default PCMapActionsMat";
                material.SetColor("_UnderlayColor", new Color(0f, 0f, 0f, 0.75f));
                material.SetFloat("_UnderlayDilate", 0.7f);
                material.EnableKeyword("UNDERLAY_ON");
                text.fontMaterial = material;
                _material = material;
            }

            _root = root;
            _text = text;
            _hideAt = float.PositiveInfinity;
            Plugin.Info("[UI] Action line prepared.");
        }

        internal static void Show(string line)
        {
            // Prepare() runs from SimulationScene.Start; if there was no scene
            // yet, there is nothing to show and the click path stays cheap.
            if (_root == null || _text == null) return;
            _text.text = line;
            _hideAt = Time.unscaledTime + VisibleSeconds;
            _root.SetActive(true);
        }

        internal static void Tick()
        {
            if (_root == null || !_root.activeSelf) return;
            if (Time.unscaledTime >= _hideAt) _root.SetActive(false);
        }

        internal static void Destroy()
        {
            if (_root != null) UnityEngine.Object.Destroy(_root);
            if (_material != null) UnityEngine.Object.Destroy(_material);
            _root = null;
            _text = null;
            _material = null;
        }

        private static T? FindResource<T>(string name) where T : UnityEngine.Object
        {
            var objects = Resources.FindObjectsOfTypeAll(Il2CppType.Of<T>());
            for (int i = objects.Length - 1; i >= 0; i--)
            {
                UnityEngine.Object obj = objects[i];
                if (obj != null && obj.name == name) return obj.TryCast<T>();
            }
            return null;
        }
    }
}
