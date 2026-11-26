#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using SV;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Events;
using UnityEngine.UI;

namespace SVS_PCMapActions
{
    /// <summary>
    /// HUD construction and animation helper owned by PCMapActionsLogic.
    /// </summary>
    public class PCMapActionsUI
    {
        private readonly SimulationUICtrl _ui;
        private GameObject? _button;
        private GameObject? _menu;
        private GameObject? _menuActionButton;
        private GameObject? _dressButton;
        private GameObject? _tooltip;
        private bool _hoverLabelWarned;
        private CanvasGroup? _menuGroup;
        private bool _menuAnimating;
        private bool _menuClosing;
        private float _menuAnimT;
        private Vector2 _menuOpenPos;
        private float _nextSyncAt;
        private float _lastActionClick;
        private bool _vanillaListenerAdded;
        private bool _diagDumped;
        private float _diagAt;
        private GameObject? _sourceRoot;
        private readonly List<string> _diagStripped = new List<string>();

        public PCMapActionsUI(SimulationUICtrl ui)
        {
            _ui = ui;
        }

        public bool Attach()
        {
            if (!CreateButton()) return false;
            if (!CreateMenu()) return false;
            if (!_vanillaListenerAdded && _ui._btnEveryone != null)
            {
                UnityAction onVanilla = new Action(CloseMenu);
                _ui._btnEveryone.onClick.AddListener(onVanilla);
                _vanillaListenerAdded = true;
            }
            return true;
        }

        public void Tick()
        {
            if (Time.unscaledTime >= _nextSyncAt)
            {
                Sync();
                _nextSyncAt = Time.unscaledTime + 0.25f;
            }
            TickMenuAnimation();
            if (!_diagDumped) TryDumpDiagnostics();
        }

        public void Hide()
        {
            HideTooltip();
            _menuAnimating = false;
            _menuClosing = false;
            if (_menu != null) _menu.SetActive(false);
        }

        public void Destroy()
        {
            if (_tooltip != null) UnityEngine.Object.Destroy(_tooltip);
            if (_button != null) UnityEngine.Object.Destroy(_button);
            if (_menu != null) UnityEngine.Object.Destroy(_menu);
            _tooltip = null;
            _button = null;
            _menu = null;
            _menuActionButton = null;
            _dressButton = null;
            _menuGroup = null;
        }

        private void Sync()
        {
            if (_button == null) return;

            bool visible = false;
            bool interactable = false;
            try
            {
                visible = _ui.isActiveAndEnabled && _ui.IsActive() &&
                    _ui._btnEveryone != null && _ui._btnEveryone.gameObject.activeSelf;
                interactable = _ui._btnEveryone != null && _ui._btnEveryone.interactable;
            }
            catch { }

            if (_button.activeSelf != visible) _button.SetActive(visible);

            Button? button = _button.GetComponent<Button>();
            if (button != null && button.interactable != interactable)
                button.interactable = interactable;

            if (!visible)
            {
                HideTooltip();
                if (_menu != null)
                {
                    _menuAnimating = false;
                    _menuClosing = false;
                    _menu.SetActive(false);
                }
            }
        }

        private static void ClearSelection()
        {
            try
            {
                if (EventSystem.current != null)
                    EventSystem.current.SetSelectedGameObject(null);
            }
            catch { }
        }

        // CloseEveryoneButtonAnimation() does not clear the "menu is open" icon
        // lock that the vanilla click handler sets. UnLock is idempotent.
        private void CloseVanillaMenu()
        {
            try { _ui.CloseEveryoneButtonAnimation(); } catch { }
            try { _ui._iconStateObjectEvent?.UnLock(); } catch { }
        }

        private bool CreateButton()
        {
            if (_ui == null || _ui._btnEveryone == null) return false;

            Button source = FindLowestButton(_ui._btnEveryone);
            RectTransform sourceRect = source.GetComponent<RectTransform>();
            Transform parent = source.transform.parent;

            GameObject go = new GameObject("SVS_PCMapActions_Button");
            go.layer = 5;
            go.transform.SetParent(parent, false);
            RectTransform rect = go.AddComponent<RectTransform>();
            go.AddComponent<CanvasRenderer>();
            Image rootImage = go.AddComponent<Image>();
            rootImage.sprite = null;
            rootImage.color = new Color(1f, 1f, 1f, 0f);
            rootImage.raycastTarget = true;

            CanvasGroup group = go.AddComponent<CanvasGroup>();
            group.ignoreParentGroups = true;
            group.interactable = true;
            group.blocksRaycasts = true;
            group.alpha = 1f;

            rect.anchorMin = sourceRect.anchorMin;
            rect.anchorMax = sourceRect.anchorMax;
            rect.pivot = sourceRect.pivot;
            rect.sizeDelta = sourceRect.sizeDelta;
            rect.localScale = Vector3.one;
            rect.localRotation = sourceRect.localRotation;
            rect.anchoredPosition = sourceRect.anchoredPosition +
                new Vector2(0f, -(sourceRect.rect.height + 10f));

            Image? inner = CreateInnerIcon(go, GetActionsIcon(), 1f);
            Button button = go.AddComponent<Button>();
            if (inner != null)
            {
                button.targetGraphic = inner;
                button.image = inner;
            }

            Sprite? hover = GetActionsHoverIcon();
            if (hover != null)
            {
                button.transition = Selectable.Transition.SpriteSwap;
                button.spriteState = new SpriteState
                {
                    highlightedSprite = hover,
                    pressedSprite = hover,
                    selectedSprite = null,
                    disabledSprite = GetActionsIcon(),
                };
            }
            else
            {
                button.transition = Selectable.Transition.None;
            }

            button.interactable = true;
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            UnityAction onClick = new Action(ToggleMenu);
            button.onClick.AddListener(onClick);
            AddHoverEvents(go);
            _button = go;
            return true;
        }

        private bool CreateMenu()
        {
            if (_ui == null || _ui._btnEveryone == null || _button == null) return false;

            GameObject? sourceRoot = FindMenuRoot();
            if (sourceRoot == null) return false;
            _sourceRoot = sourceRoot;
            _diagStripped.Clear();

            Transform menuParent = _button.transform.parent;
            GameObject clone = UnityEngine.Object.Instantiate(sourceRoot, menuParent, false);
            clone.name = "SVS_PCMapActions_Menu";
            RectTransform cloneRect = clone.GetComponent<RectTransform>();
            RectTransform sourceRect = sourceRoot.GetComponent<RectTransform>();
            cloneRect.anchorMin = sourceRect.anchorMin;
            cloneRect.anchorMax = sourceRect.anchorMax;
            cloneRect.pivot = new Vector2(0.5f, 0f);
            cloneRect.sizeDelta = sourceRect.sizeDelta;
            cloneRect.localScale = Vector3.one;
            cloneRect.localRotation = Quaternion.identity;

            // Open to the left of the Actions button so the menu does not cover
            // the right-side icon strip.
            RectTransform buttonRect = _button.GetComponent<RectTransform>();
            cloneRect.anchorMin = buttonRect.anchorMin;
            cloneRect.anchorMax = buttonRect.anchorMax;
            cloneRect.pivot = new Vector2(1f, 0f);
            cloneRect.anchoredPosition = buttonRect.anchoredPosition +
                new Vector2(-(buttonRect.rect.width * 0.5f + 10f),
                            buttonRect.rect.height * 0.5f + 10f);
            _menuOpenPos = cloneRect.anchoredPosition;

            RemoveAnimators(clone);
            StripExtraScripts(clone, _diagStripped);
            MakeIndependent(clone);

            foreach (CanvasGroup group in clone.GetComponentsInChildren<CanvasGroup>(true))
            {
                group.alpha = 1f;
                group.interactable = true;
                group.blocksRaycasts = true;
            }
            foreach (Transform child in clone.GetComponentsInChildren<Transform>(true))
            {
                if (child.localScale.sqrMagnitude < 0.0001f) child.localScale = Vector3.one;
            }

            Button[] buttons = clone.GetComponentsInChildren<Button>(true);
            if (buttons.Length == 0)
            {
                UnityEngine.Object.Destroy(clone);
                return false;
            }

            // Use the AddH/"Sex" command row as the visual template: it has the
            // pink action-button style.
            Button? sexSource = null;
            if (_ui._btnEveryoneComannds != null && _ui._btnEveryoneComannds.Length > 6)
                sexSource = _ui._btnEveryoneComannds[6];

            Button? keep = null;
            if (sexSource != null)
            {
                string sexName = sexSource.gameObject.name;
                foreach (Button candidate in buttons)
                {
                    if (candidate != null && candidate.gameObject.name == sexName)
                    {
                        keep = candidate;
                        break;
                    }
                }
            }

            if (keep == null)
            {
                foreach (Button candidate in buttons)
                {
                    if (candidate == null) continue;
                    if (!candidate.gameObject.activeInHierarchy) continue;
                    keep = candidate;
                    break;
                }
            }
            if (keep == null) keep = buttons[0];
            Plugin.Info($"[UI] Action row template: '{keep.gameObject.name}'.");

            // The Sex row is the bottom row. Move it into the first row slot so
            // the single visible action is not placed off-screen below the menu.
            if (_ui._btnEveryoneComannds != null && _ui._btnEveryoneComannds.Length > 0)
            {
                string firstName = _ui._btnEveryoneComannds[0].gameObject.name;
                foreach (Button candidate in buttons)
                {
                    if (candidate == null || candidate.gameObject.name != firstName) continue;
                    if (candidate == keep) break;
                    RectTransform kr = keep.GetComponent<RectTransform>();
                    RectTransform fr = candidate.GetComponent<RectTransform>();
                    kr.anchorMin = fr.anchorMin;
                    kr.anchorMax = fr.anchorMax;
                    kr.pivot = fr.pivot;
                    kr.sizeDelta = fr.sizeDelta;
                    kr.anchoredPosition = fr.anchoredPosition;
                    break;
                }
            }

            foreach (Button candidate in buttons)
            {
                if (candidate != keep) candidate.gameObject.SetActive(false);
            }

            keep.gameObject.SetActive(true);
            keep.interactable = true;
            keep.enabled = true;
            // Keep the cloned Sex button's native transition/sprite state so
            // hover matches the vanilla menu row.
            Plugin.Info($"[UI] Action row transition: {keep.transition}.");
            keep.onClick = new Button.ButtonClickedEvent();
            UnityAction onAction = new Action(OnMasturbationClicked);
            keep.onClick.AddListener(onAction);

            // Second row: put the clothes back on. Same visual template, placed
            // in the next vanilla slot. Cloned before the keep EventTrigger is
            // added so the dress row does not inherit the masturbation click.
            CreateDressRow(keep);

            // The cloned submenu can contain full-size overlays or other active
            // graphics on top of the command row. Only the kept button may take
            // raycasts; everything else is visual.
            foreach (Graphic graphic in clone.GetComponentsInChildren<Graphic>(true))
            {
                bool inKeep = graphic.transform == keep.transform ||
                              graphic.transform.IsChildOf(keep.transform) ||
                              (_dressButton != null &&
                               (graphic.transform == _dressButton.transform ||
                                graphic.transform.IsChildOf(_dressButton.transform)));
                if (!inKeep) graphic.raycastTarget = false;

                // Il2CppInterop hands out components as base wrappers on some
                // Windows builds, so type checks can miss a graphic and leave the
                // menu background disabled. Anything the vanilla menu would show
                // stays enabled.
                if (graphic.gameObject.activeInHierarchy) graphic.enabled = true;
            }
            foreach (Image image in keep.GetComponentsInChildren<Image>(true))
            {
                Color color = image.color;
                color.a = 1f;
                image.color = color;
                image.raycastTarget = true;
            }
            foreach (TMP_Text text in keep.GetComponentsInChildren<TMP_Text>(true))
            {
                Color color = text.color;
                color.a = 1f;
                text.color = color;
                text.enabled = true;
            }
            CanvasGroup? keepGroup = keep.GetComponent<CanvasGroup>();
            if (keepGroup != null)
            {
                keepGroup.ignoreParentGroups = true;
                keepGroup.alpha = 1f;
                keepGroup.interactable = true;
                keepGroup.blocksRaycasts = true;
            }
            keep.navigation = new Navigation { mode = Navigation.Mode.None };
            keep.transform.SetAsLastSibling();

            // Fallback for cloned buttons whose Selectable click path is not
            // surviving the clone: handle the pointer click directly.
            EventTrigger keepTrigger = keep.gameObject.AddComponent<EventTrigger>();
            AddEvent(keepTrigger, EventTriggerType.PointerClick, _ => OnMasturbationClicked());
            AddEvent(keepTrigger, EventTriggerType.PointerEnter, _ =>
            {
                if (_menuActionButton != null)
                    _menuActionButton.transform.localScale = Vector3.one * 1.04f;
            });
            AddEvent(keepTrigger, EventTriggerType.PointerExit, _ =>
            {
                if (_menuActionButton != null)
                    _menuActionButton.transform.localScale = Vector3.one;
            });

            // The vanilla submenu has its own header/title ("Everyone!"). Keep
            // the panel itself but rename its title, since it now opens PC
            // actions.
            foreach (TMP_Text title in clone.GetComponentsInChildren<TMP_Text>(true))
            {
                if (!title.gameObject.activeInHierarchy) continue;
                if (title.transform == keep.transform || title.transform.IsChildOf(keep.transform))
                    continue;
                if (_dressButton != null &&
                    (title.transform == _dressButton.transform || title.transform.IsChildOf(_dressButton.transform)))
                    continue;
                title.text = "Actions";
            }
            foreach (Text title in clone.GetComponentsInChildren<Text>(true))
            {
                if (!title.gameObject.activeInHierarchy) continue;
                if (title.transform == keep.transform || title.transform.IsChildOf(keep.transform))
                    continue;
                if (_dressButton != null &&
                    (title.transform == _dressButton.transform || title.transform.IsChildOf(_dressButton.transform)))
                    continue;
                title.text = "Actions";
            }

            SetAllTexts(keep.gameObject, "Masturbation");
            _menuActionButton = keep.gameObject;
            Plugin.Info($"[UI] Menu button '{keep.gameObject.name}' wired.");

            _menuGroup = clone.GetComponent<CanvasGroup>();
            if (_menuGroup == null) _menuGroup = clone.AddComponent<CanvasGroup>();
            _menuGroup.ignoreParentGroups = true;
            _menuGroup.alpha = 1f;
            Canvas menuCanvas = clone.AddComponent<Canvas>();
            menuCanvas.overrideSorting = true;
            menuCanvas.sortingOrder = 500;
            clone.AddComponent<GraphicRaycaster>();
            clone.transform.SetAsLastSibling();
            clone.SetActive(false);
            _menu = clone;
            Plugin.Info($"[UI] Menu cloned from '{sourceRoot.name}' under '{menuParent.name}'.");
            return true;
        }

        private void CreateDressRow(Button keep)
        {
            try
            {
                if (keep.transform.parent == null) return;

                GameObject row = UnityEngine.Object.Instantiate(keep.gameObject, keep.transform.parent, false);
                row.name = "SVS_PCMapActions_Dress";
                row.SetActive(true);

                RectTransform rect = row.GetComponent<RectTransform>();
                RectTransform? slot = null;
                if (_ui._btnEveryoneComannds != null && _ui._btnEveryoneComannds.Length > 1)
                    slot = _ui._btnEveryoneComannds[1].GetComponent<RectTransform>();
                if (slot != null)
                {
                    rect.anchorMin = slot.anchorMin;
                    rect.anchorMax = slot.anchorMax;
                    rect.pivot = slot.pivot;
                    rect.sizeDelta = slot.sizeDelta;
                    rect.anchoredPosition = slot.anchoredPosition;
                }
                else
                {
                    rect.anchoredPosition += new Vector2(0f, -40f);
                }
                rect.localScale = Vector3.one;
                rect.localRotation = Quaternion.identity;

                Button button = row.GetComponent<Button>();
                button.onClick = new Button.ButtonClickedEvent();
                UnityAction onClick = new Action(OnDressClicked);
                button.onClick.AddListener(onClick);
                button.interactable = true;
                button.enabled = true;
                button.navigation = new Navigation { mode = Navigation.Mode.None };

                EventTrigger trigger = row.AddComponent<EventTrigger>();
                AddEvent(trigger, EventTriggerType.PointerClick, _ => OnDressClicked());
                AddEvent(trigger, EventTriggerType.PointerEnter,
                    _ => row.transform.localScale = Vector3.one * 1.04f);
                AddEvent(trigger, EventTriggerType.PointerExit,
                    _ => row.transform.localScale = Vector3.one);

                foreach (Image image in row.GetComponentsInChildren<Image>(true))
                {
                    Color color = image.color;
                    color.a = 1f;
                    image.color = color;
                    image.raycastTarget = true;
                }
                foreach (TMP_Text text in row.GetComponentsInChildren<TMP_Text>(true))
                {
                    Color color = text.color;
                    color.a = 1f;
                    text.color = color;
                    text.enabled = true;
                }
                CanvasGroup? group = row.GetComponent<CanvasGroup>();
                if (group != null)
                {
                    group.ignoreParentGroups = true;
                    group.alpha = 1f;
                    group.interactable = true;
                    group.blocksRaycasts = true;
                }

                SetAllTexts(row, "Put clothes on");
                row.transform.SetAsLastSibling();
                _dressButton = row;
                Plugin.Info("[UI] Put clothes row created.");
            }
            catch (Exception ex)
            {
                Plugin.Warn($"[UI] Put clothes row failed: {ex.Message}");
            }
        }

        private static void AddEvent(
            EventTrigger trigger,
            EventTriggerType type,
            Action<BaseEventData> action)
        {
            EventTrigger.Entry entry = new EventTrigger.Entry();
            entry.eventID = type;
            entry.callback.AddListener(new Action<BaseEventData>(action));
            trigger.triggers.Add(entry);
        }

        private void AddHoverEvents(GameObject buttonObject)
        {
            EventTrigger trigger = buttonObject.AddComponent<EventTrigger>();
            AddEvent(trigger, EventTriggerType.PointerEnter, _ => ShowTooltip());
            AddEvent(trigger, EventTriggerType.PointerExit, _ => HideTooltip());
        }

        private void ShowTooltip()
        {
            if (ShowVanillaLabel()) return;
            if (!_hoverLabelWarned)
            {
                _hoverLabelWarned = true;
                Plugin.Warn("[UI] ImageEveryone hover-label template was not found.");
            }
        }

        private void HideTooltip()
        {
            if (_tooltip != null) _tooltip.SetActive(false);
        }

        private bool ShowVanillaLabel()
        {
            if (_button == null) return false;
            if (_tooltip == null) CreateVanillaLabel();
            if (_tooltip == null) return false;
            _tooltip.SetActive(true);
            return true;
        }

        private void CreateVanillaLabel()
        {
            GameObject? template = FindVanillaLabelTemplate();
            if (template == null) return;
            Transform parent = _button!.transform.parent;
            RectTransform buttonRect = _button.GetComponent<RectTransform>();

            GameObject clone = UnityEngine.Object.Instantiate(template, parent, false);
            clone.name = "SVS_ActionsTooltip";
            clone.SetActive(true);
            RectTransform cloneRect = clone.GetComponent<RectTransform>();
            cloneRect.anchorMin = buttonRect.anchorMin;
            cloneRect.anchorMax = buttonRect.anchorMax;
            cloneRect.pivot = new Vector2(1f, 0.5f);
            cloneRect.anchoredPosition = buttonRect.anchoredPosition +
                new Vector2(-(buttonRect.rect.width * 0.5f + 4f), 0f);

            StripExtraScripts(clone);
            SetAllTexts(clone, "Actions");
            foreach (Graphic graphic in clone.GetComponentsInChildren<Graphic>(true))
                graphic.raycastTarget = false;

            CanvasGroup group = clone.GetComponent<CanvasGroup>();
            if (group == null) group = clone.AddComponent<CanvasGroup>();
            group.ignoreParentGroups = true;
            group.alpha = 1f;
            group.interactable = false;
            group.blocksRaycasts = false;

            clone.transform.SetAsLastSibling();
            clone.SetActive(false);
            _tooltip = clone;
            Plugin.Info($"[UI] Hover label cloned from vanilla '{template.name}'.");
        }

        private GameObject? FindVanillaLabelTemplate()
        {
            if (_ui == null || _ui._btnEveryone == null) return null;

            // Known HUD hover-label object from the vanilla scene:
            // SimulationScene/Canvas/MainCanvas/MoveCanvas/Animator/MoveObject/
            // BaseButtons/ImageEveryone
            Transform baseButtons = _ui._btnEveryone.transform.parent;
            Transform? everyoneLabel = baseButtons.Find("ImageEveryone");
            return everyoneLabel != null ? everyoneLabel.gameObject : null;
        }

        private static Button FindLowestButton(Button source)
        {
            Transform parent = source.transform.parent;
            RectTransform sourceRect = source.GetComponent<RectTransform>();
            Button lowest = source;
            float minY = sourceRect.anchoredPosition.y;

            foreach (Button candidate in parent.GetComponentsInChildren<Button>(true))
            {
                if (candidate == null || !candidate.gameObject.activeInHierarchy) continue;
                RectTransform? rect = candidate.GetComponent<RectTransform>();
                if (rect == null || rect.transform.parent != parent) continue;
                if (rect.anchoredPosition.y < minY)
                {
                    minY = rect.anchoredPosition.y;
                    lowest = candidate;
                }
            }
            return lowest;
        }

        private GameObject? FindMenuRoot()
        {
            if (_ui == null || _ui._btnEveryoneComannds == null || _ui._btnEveryoneComannds.Length == 0)
                return null;

            Transform? firstCommand = _ui._btnEveryoneComannds[0].transform;
            Transform? root = FindAnimatorRoot(firstCommand);
            if (root != null && _ui._btnEveryone != null &&
                _ui._btnEveryone.transform.IsChildOf(root))
                root = firstCommand?.parent;
            if (root == null) root = firstCommand?.parent;
            return root?.gameObject;
        }

        private static Transform? FindAnimatorRoot(Transform? from)
        {
            Transform? current = from;
            for (int depth = 0; current != null && depth < 4; depth++)
            {
                foreach (MonoBehaviour behaviour in current.GetComponents<MonoBehaviour>())
                {
                    if (behaviour.GetType().Name.Contains("UIAnimator")) return current;
                }
                current = current.parent;
            }
            return null;
        }

        // Keep layout/graphics/button components, disable gameplay UI scripts
        // (tooltip, localization, binders, custom button visuals) that would
        // duplicate vanilla behaviour or run every frame.
        // Match by il2cpp type, not GetType().Name: on some Il2CppInterop builds
        // the name comes back as "MonoBehaviour" and the string whitelist fails,
        // which disables every Image on the clone (no menu background).
        private static void StripExtraScripts(GameObject root, List<string>? disabledLog = null)
        {
            foreach (MonoBehaviour behaviour in root.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (IsUiInfrastructure(behaviour)) continue;
                behaviour.enabled = false;
                disabledLog?.Add($"{Il2CppTypeName(behaviour)} @ {RelPath(behaviour.transform, root.transform)}");
            }
        }

        private static bool IsUiInfrastructure(MonoBehaviour behaviour)
        {
            if (behaviour.TryCast<Graphic>() != null) return true;        // Image, Text, TMP
            if (behaviour.TryCast<Selectable>() != null) return true;     // Button, Toggle, Slider
            if (behaviour.TryCast<CanvasGroup>() != null) return true;
            if (behaviour.TryCast<LayoutGroup>() != null) return true;
            if (behaviour.TryCast<LayoutElement>() != null) return true;
            if (behaviour.TryCast<ContentSizeFitter>() != null) return true;
            if (behaviour.TryCast<AspectRatioFitter>() != null) return true;
            if (behaviour.TryCast<Mask>() != null) return true;
            if (behaviour.TryCast<RectMask2D>() != null) return true;
            if (behaviour.TryCast<CanvasScaler>() != null) return true;
            if (behaviour.TryCast<GraphicRaycaster>() != null) return true;
            if (behaviour.TryCast<EventTrigger>() != null) return true;
            return false;
        }

        private static string Il2CppTypeName(MonoBehaviour behaviour)
        {
            try
            {
                string? name = behaviour.GetIl2CppType()?.Name;
                if (!string.IsNullOrEmpty(name)) return name!;
            }
            catch { }
            return behaviour.GetType().Name;
        }

        private static void RemoveAnimators(GameObject root)
        {
            foreach (MonoBehaviour behaviour in root.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (!behaviour.GetType().Name.Contains("UIAnimator")) continue;
                behaviour.enabled = false;
                UnityEngine.Object.Destroy(behaviour);
            }
        }

        private static void SetAllTexts(GameObject root, string text)
        {
            foreach (TMP_Text label in root.GetComponentsInChildren<TMP_Text>(true))
                label.text = text;
            foreach (Text label in root.GetComponentsInChildren<Text>(true))
                label.text = text;
        }

        private static void MakeIndependent(GameObject root)
        {
            CanvasGroup group = root.GetComponent<CanvasGroup>();
            if (group == null) group = root.AddComponent<CanvasGroup>();
            group.ignoreParentGroups = true;
            group.interactable = true;
            group.blocksRaycasts = true;
            group.alpha = 1f;
        }

        private static Image? CreateInnerIcon(GameObject root, Sprite? icon, float scale)
        {
            RectTransform? parentRect = root.GetComponent<RectTransform>();
            if (parentRect == null) return null;

            GameObject iconObject = new GameObject("InnerIcon");
            iconObject.layer = 5;
            iconObject.transform.SetParent(root.transform, false);
            iconObject.AddComponent<RectTransform>();
            iconObject.AddComponent<CanvasRenderer>();
            Image image = iconObject.AddComponent<Image>();
            image.sprite = icon;
            image.preserveAspect = true;
            image.raycastTarget = false;

            RectTransform rect = image.rectTransform;
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = new Vector2(
                parentRect.rect.width * scale,
                parentRect.rect.height * scale);
            rect.localScale = Vector3.one;
            return image;
        }

        private static Sprite? _actionsIcon;
        private static Sprite? _actionsIconHover;

        private static Sprite? GetActionsIcon()
        {
            if (_actionsIcon == null)
                _actionsIcon = LoadIcon("SVS_PCMapActions.ActionsIcon.png");
            return _actionsIcon;
        }

        private static Sprite? GetActionsHoverIcon()
        {
            if (_actionsIconHover == null)
                _actionsIconHover = LoadIcon("SVS_PCMapActions.ActionsIconHover.png");
            return _actionsIconHover;
        }

        private static Sprite? LoadIcon(string resourceName)
        {
            try
            {
                var assembly = typeof(PCMapActionsUI).Assembly;
                using var stream = assembly.GetManifestResourceStream(resourceName);
                if (stream == null)
                {
                    Plugin.Warn($"[UI] Embedded resource '{resourceName}' not found.");
                    return null;
                }

                byte[] data = new byte[stream.Length];
                stream.Read(data, 0, data.Length);
                // Same texture setup as the other SVS plugins: sRGB, no mipmaps.
                // A linear texture here renders the glow/AA edge washed out to white.
                Texture2D texture = new Texture2D(2, 2, GraphicsFormat.R8G8B8A8_SRGB, 1, TextureCreationFlags.None);
                if (!texture.LoadImage(data))
                {
                    UnityEngine.Object.Destroy(texture);
                    Plugin.Warn($"[UI] '{resourceName}' could not be decoded.");
                    return null;
                }

                texture.wrapMode = TextureWrapMode.Clamp;
                texture.filterMode = FilterMode.Bilinear;
                return Sprite.Create(
                    texture,
                    new Rect(0f, 0f, texture.width, texture.height),
                    new Vector2(0.5f, 0.5f),
                    100f);
            }
            catch (Exception ex)
            {
                Plugin.Warn($"[UI] '{resourceName}' load failed: {ex.Message}");
                return null;
            }
        }

        // ---- developer diagnostics (Logging / Menu diagnostics) ------------

        private void TryDumpDiagnostics()
        {
            if (!Plugin.Diagnostics.Value) return;
            if (_menu == null || !_menu.activeSelf) return;
            if (Time.unscaledTime < _diagAt) return;
            DumpMenuDiagnostics();
        }

        private void DumpMenuDiagnostics()
        {
            _diagDumped = true;
            if (_menu == null) return;
            GameObject menu = _menu;
            try
            {
                List<string> lines = new List<string>();
                void Add(string s) => lines.Add("[Diag] " + s);

                Add("===== menu diagnostics =====");
                Add($"screen={Screen.width}x{Screen.height} dpi={Screen.dpi:F0} " +
                    $"culture={CultureInfo.CurrentCulture.Name}/{CultureInfo.CurrentUICulture.Name} " +
                    $"language={Application.systemLanguage}");

                int commandCount = _ui._btnEveryoneComannds == null ? 0 : _ui._btnEveryoneComannds.Length;
                Add($"everyone={( _ui._btnEveryone != null ? _ui._btnEveryone.gameObject.name : "null")} commands={commandCount}");
                for (int i = 0; i < commandCount; i++)
                {
                    Button? command = _ui._btnEveryoneComannds![i];
                    Add($"cmd[{i}]={(command == null ? "null" : command.gameObject.name)} " +
                        $"active={(command != null && command.gameObject.activeInHierarchy)}");
                }

                Transform? parent = menu.transform.parent;
                if (parent != null)
                    Add($"menuParent='{parent.name}' components=[{JoinComponents(parent.gameObject)}]");
                else
                    Add("menuParent=<null>");

                Canvas? canvas = menu.GetComponent<Canvas>();
                if (canvas != null)
                    Add($"canvas renderMode={canvas.renderMode} overrideSorting={canvas.overrideSorting} " +
                        $"sortingOrder={canvas.sortingOrder} scaleFactor={canvas.scaleFactor:F2} " +
                        $"pixelPerfect={canvas.pixelPerfect}");
                else
                    Add("canvas=<none>");

                CanvasScaler? scaler = menu.GetComponent<CanvasScaler>();
                if (scaler == null) scaler = menu.GetComponentInParent<CanvasScaler>();
                if (scaler != null)
                    Add($"scaler mode={scaler.uiScaleMode} ref={scaler.referenceResolution} " +
                        $"match={scaler.matchWidthOrHeight:F2} scaleFactor={scaler.scaleFactor:F2}");
                else
                    Add("scaler=<none>");

                DumpRect("menu", menu.GetComponent<RectTransform>());
                Transform? background = menu.transform.Find("Image");
                if (background != null) DumpRect("bg", background.GetComponent<RectTransform>());
                if (_menuActionButton != null)
                {
                    DumpRect("row", _menuActionButton.GetComponent<RectTransform>());
                    Add($"row button interactable={(_menuActionButton.GetComponent<Button>()?.interactable ?? false)} " +
                        $"transition={(_menuActionButton.GetComponent<Button>()?.transition.ToString() ?? "null")}");
                }

                Add($"stripped components: {_diagStripped.Count}");
                foreach (string entry in _diagStripped) Add("  strip " + entry);

                Add($"source root='{(_sourceRoot != null ? _sourceRoot.name : "null")}' " +
                    $"active={(_sourceRoot != null && _sourceRoot.activeInHierarchy)}");
                if (_sourceRoot != null)
                {
                    DumpGraphics("SRC", _sourceRoot.transform, _sourceRoot.transform);
                }
                Add("clone graphics:");
                DumpGraphics("CLN", menu.transform, menu.transform);

                foreach (string line in lines) Plugin.Diag(line);

                void DumpRect(string label, RectTransform? rect)
                {
                    if (rect == null) { Add($"{label} rect=<null>"); return; }
                    Vector3[] corners = new Vector3[4];
                    rect.GetWorldCorners(corners);
                    Add($"{label} rect anchor=({rect.anchorMin.x:F2},{rect.anchorMin.y:F2})-" +
                        $"({rect.anchorMax.x:F2},{rect.anchorMax.y:F2}) " +
                        $"pivot=({rect.pivot.x:F2},{rect.pivot.y:F2}) " +
                        $"pos=({rect.anchoredPosition.x:F0},{rect.anchoredPosition.y:F0}) " +
                        $"size=({rect.sizeDelta.x:F0},{rect.sizeDelta.y:F0}) " +
                        $"actual=({rect.rect.width:F0},{rect.rect.height:F0}) " +
                        $"scale=({rect.localScale.x:F2},{rect.localScale.y:F2}) " +
                        $"world=({corners[0].x:F0},{corners[0].y:F0})-({corners[2].x:F0},{corners[2].y:F0})");
                }

                void DumpGraphics(string tag, Transform root, Transform spaceRoot)
                {
                    Graphic[] graphics = root.GetComponentsInChildren<Graphic>(true);
                    int shown = 0;
                    foreach (Graphic graphic in graphics)
                    {
                        if (graphic == null) continue;
                        if (shown >= 150)
                        {
                            Add($"{tag} ... {graphics.Length - shown} more graphics");
                            break;
                        }
                        shown++;
                        Add($"{tag} {Describe(graphic, spaceRoot)}");
                    }
                }
            }
            catch (Exception ex)
            {
                Plugin.Warn($"[Diag] dump failed: {ex.Message}");
            }
        }

        private static string JoinComponents(GameObject target)
        {
            List<string> names = new List<string>();
            foreach (MonoBehaviour behaviour in target.GetComponents<MonoBehaviour>())
            {
                if (behaviour == null) continue;
                names.Add($"{behaviour.GetType().Name}({(behaviour.enabled ? "on" : "off")})");
            }
            return string.Join(", ", names);
        }

        private static string Describe(Graphic graphic, Transform root)
        {
            string state = string.Concat(
                graphic.gameObject.activeSelf ? "A" : "-",
                graphic.gameObject.activeInHierarchy ? "H" : "-",
                graphic.enabled ? "E" : "-");

            float canvasAlpha = -1f;
            try { canvasAlpha = graphic.canvasRenderer.GetAlpha(); } catch { }

            Color color = graphic.color;
            string sprite = "-";
            string extra = string.Empty;

            Image? image = graphic.TryCast<Image>();
            if (image != null)
            {
                sprite = image.sprite != null ? image.sprite.name : "null";
                extra = $" imgType={image.type} preserve={image.preserveAspect}";
            }

            TMP_Text? text = graphic.TryCast<TMP_Text>();
            if (text != null)
            {
                string fontName = "null";
                try { if (text.font != null) fontName = text.font.name; } catch { }
                string value = text.text ?? string.Empty;
                if (value.Length > 60) value = value.Substring(0, 60) + "...";
                extra = $" txt='{value}' font={fontName} size={text.fontSize} " +
                        $"overflow={text.overflowMode}";
                sprite = "text";
            }

            string material = "null";
            try
            {
                Material source = graphic.material;
                if (source != null)
                {
                    string shader = "null";
                    try { if (source.shader != null) shader = source.shader.name; } catch { }
                    material = $"{source.name}[{shader}]";
                }
            }
            catch { }

            string rect = "?";
            try
            {
                Vector3[] corners = new Vector3[4];
                graphic.rectTransform.GetWorldCorners(corners);
                rect = $"({corners[0].x:F0},{corners[0].y:F0})-({corners[2].x:F0},{corners[2].y:F0})";
            }
            catch { }

            return $"{RelPath(graphic.transform, root)} :: {graphic.GetType().Name} " +
                   $"state={state} crAlpha={canvasAlpha:F2} " +
                   $"color=({color.r:F2},{color.g:F2},{color.b:F2},{color.a:F2}) " +
                   $"sprite={sprite} mat={material} rect={rect}{extra}";
        }

        private static string RelPath(Transform target, Transform root)
        {
            List<string> parts = new List<string>();
            Transform? current = target;
            while (current != null && current != root)
            {
                parts.Add(current.name);
                current = current.parent;
            }
            parts.Reverse();
            return parts.Count == 0 ? "." : string.Join("/", parts);
        }

        // --------------------------------------------------------------------

        private void TickMenuAnimation()
        {
            if (!_menuAnimating || _menu == null) return;
            _menuAnimT += Time.unscaledDeltaTime / 0.22f;
            float t = Mathf.Clamp01(_menuAnimT);
            float e = 1f - Mathf.Pow(1f - t, 3f);

            RectTransform rect = _menu.GetComponent<RectTransform>();
            Vector2 startPos = _menuOpenPos + new Vector2(0f, 32f);
            if (_menuClosing)
                rect.anchoredPosition = Vector2.Lerp(_menuOpenPos, startPos, e);
            else
                rect.anchoredPosition = Vector2.Lerp(startPos, _menuOpenPos, e);

            if (_menuGroup != null) _menuGroup.alpha = _menuClosing ? 1f - e : e;
            float scale = _menuClosing
                ? Mathf.Lerp(1f, 0.96f, e)
                : Mathf.Lerp(0.96f, 1f, e);
            _menu.transform.localScale = Vector3.one * scale;

            if (t < 1f) return;
            _menuAnimating = false;
            if (_menuClosing)
            {
                _menuClosing = false;
                _menu.SetActive(false);
            }
        }

        private void ToggleMenu()
        {
            Plugin.Info($"[UI] Actions button clicked (menu={( _menu == null ? "null" : _menu.activeSelf.ToString() )}).");
            if (_menu == null) return;

            if (_menu.activeSelf)
            {
                CloseMenu();
                return;
            }

            CloseVanillaMenu();
            if (_menuActionButton != null)
            {
                SetAllTexts(_menuActionButton,
                    MasturbationAction.IsActive ? "Stop masturbating" : "Masturbation");
            }
            // Only offer the restore row when the PC is actually undressed.
            if (_dressButton != null)
                _dressButton.SetActive(DressAction.IsPlayerNude());
            _menu.transform.localScale = Vector3.one * 0.96f;
            if (_menuGroup != null) _menuGroup.alpha = 0f;
            RectTransform menuRect = _menu.GetComponent<RectTransform>();
            menuRect.anchoredPosition = _menuOpenPos + new Vector2(0f, 32f);
            _menuAnimT = 0f;
            _menuAnimating = true;
            _menuClosing = false;
            _menu.SetActive(true);
            _diagAt = Time.unscaledTime + 0.35f;
            ClearSelection();
            Plugin.Info("[UI] PC actions menu opened.");
        }

        private void CloseMenu()
        {
            if (_menu == null || !_menu.activeSelf) return;
            Plugin.Info("[UI] PC actions menu closed.");
            _menuAnimT = 0f;
            _menuAnimating = true;
            _menuClosing = true;
            ClearSelection();
        }

        private void OnMasturbationClicked()
        {
            // Button.onClick and the EventTrigger fallback can both fire.
            if (Time.unscaledTime - _lastActionClick < 0.2f) return;
            _lastActionClick = Time.unscaledTime;
            Plugin.Info("[UI] Masturbation button clicked.");
            ClearSelection();
            CloseMenu();
            MasturbationAction.Toggle();
        }

        private void OnDressClicked()
        {
            if (Time.unscaledTime - _lastActionClick < 0.2f) return;
            _lastActionClick = Time.unscaledTime;
            Plugin.Info("[UI] Put clothes on clicked.");
            ClearSelection();
            CloseMenu();
            DressAction.PutOnClothes();
        }

    }
}
