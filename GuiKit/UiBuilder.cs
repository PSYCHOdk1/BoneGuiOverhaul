using System;
using Il2CppTMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace BoneGuiOverhaul.GuiKit
{
    public class UiButtonHandle
    {
        public GameObject GameObject;
        public RectTransform Rect;
        public Button Button;
        public Image Background;
        public TextMeshProUGUI Label;
        public Image Icon;
    }

    public static class UiBuilder
    {
        public static RectTransform CreateRect(string name, Transform parent, int layer = -1)
        {
            var go = new GameObject(name);
            go.layer = layer >= 0 ? layer : (parent != null ? parent.gameObject.layer : 5);
            var rt = go.AddComponent<RectTransform>();
            rt.SetParent(parent, false);
            rt.localScale = Vector3.one;
            rt.localPosition = Vector3.zero;
            rt.localRotation = Quaternion.identity;
            return rt;
        }

        public static void Stretch(RectTransform rt, float left = 0f, float bottom = 0f, float right = 0f, float top = 0f)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(left, bottom);
            rt.offsetMax = new Vector2(-right, -top);
        }

        public static Image CreatePanel(string name, Transform parent, Color color, Sprite sprite = null, bool raycastTarget = false)
        {
            UiTheme.EnsureInitialized();
            var rt = CreateRect(name, parent);
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = sprite ?? UiTheme.RoundedRect;
            img.type = Image.Type.Sliced;
            img.color = color;
            img.raycastTarget = raycastTarget;
            return img;
        }

        public static TextMeshProUGUI CreateText(
            string name,
            Transform parent,
            string text,
            float fontSize,
            Color color,
            TextAlignmentOptions alignment = TextAlignmentOptions.MidlineLeft,
            FontStyles style = FontStyles.Normal,
            bool enableAutoSize = false,
            float minAutoSize = 10f)
        {
            UiTheme.EnsureInitialized();
            var rt = CreateRect(name, parent);
            var tmp = rt.gameObject.AddComponent<TextMeshProUGUI>();
            if (UiTheme.DefaultFont != null)
                tmp.font = UiTheme.DefaultFont;
            tmp.text = text ?? string.Empty;
            tmp.fontSize = fontSize;
            tmp.color = color;
            tmp.alignment = alignment;
            tmp.fontStyle = style;
            tmp.raycastTarget = false;
            tmp.overflowMode = TextOverflowModes.Ellipsis;
            tmp.enableWordWrapping = false;
            if (enableAutoSize)
            {
                tmp.enableAutoSizing = true;
                tmp.fontSizeMin = minAutoSize;
                tmp.fontSizeMax = fontSize;
            }
            return tmp;
        }

        public static Image CreateIcon(string name, Transform parent, string iconKey, Color color, float size = 20f)
        {
            UiTheme.EnsureInitialized();
            var rt = CreateRect(name, parent);
            rt.sizeDelta = new Vector2(size, size);
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = UiTheme.GetIcon(iconKey);
            img.color = color;
            img.preserveAspect = true;
            img.raycastTarget = false;
            return img;
        }

        public static UiButtonHandle CreateButton(
            string name,
            Transform parent,
            string label,
            Action onClick,
            Color normalColor,
            Color? hoverColor = null,
            Color? textColor = null,
            float fontSize = 16f,
            string iconKey = null,
            Sprite backgroundSprite = null,
            bool playConfirmSound = false)
        {
            UiTheme.EnsureInitialized();
            var rt = CreateRect(name, parent);
            var bg = rt.gameObject.AddComponent<Image>();
            bg.sprite = backgroundSprite ?? UiTheme.RoundedRect;
            bg.type = Image.Type.Sliced;
            bg.color = normalColor;
            bg.raycastTarget = true;

            var btn = rt.gameObject.AddComponent<Button>();
            btn.targetGraphic = bg;
            ApplyCrispButtonColors(btn);

            if (onClick != null)
            {
                btn.onClick.AddListener((UnityAction)(() =>
                {
                    if (playConfirmSound) UiAudioHaptics.PlayConfirm();
                    else UiAudioHaptics.PlayClick();
                    try { UnityEngine.EventSystems.EventSystem.current?.SetSelectedGameObject(null); } catch { }
                    onClick();
                }));
            }

            Image iconImg = null;
            TextMeshProUGUI tmp = null;

            if (!string.IsNullOrEmpty(iconKey) && !string.IsNullOrEmpty(label))
            {
                var hlg = rt.gameObject.AddComponent<HorizontalLayoutGroup>();
                hlg.padding = new RectOffset(10, 10, 4, 4);
                hlg.spacing = 6f;
                hlg.childAlignment = TextAnchor.MiddleCenter;
                hlg.childControlWidth = true;
                hlg.childControlHeight = false;
                hlg.childForceExpandWidth = false;
                hlg.childForceExpandHeight = false;

                iconImg = CreateIcon("Icon", rt, iconKey, textColor ?? UiTheme.TextPrimary, fontSize + 2f);
                var iconLe = iconImg.gameObject.AddComponent<LayoutElement>();
                iconLe.minWidth = fontSize + 2f;
                iconLe.preferredWidth = fontSize + 2f;
                iconLe.preferredHeight = fontSize + 2f;
                iconLe.flexibleWidth = 0f;

                tmp = CreateText("Label", rt, label, fontSize, textColor ?? UiTheme.TextPrimary, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
                tmp.overflowMode = TextOverflowModes.Ellipsis;
                tmp.rectTransform.sizeDelta = new Vector2(80f, fontSize + 8f);
                var textLe = tmp.gameObject.AddComponent<LayoutElement>();
                textLe.minWidth = 0f;
                textLe.flexibleWidth = 0f;
                textLe.preferredHeight = fontSize + 8f;
            }
            else if (!string.IsNullOrEmpty(iconKey))
            {
                iconImg = CreateIcon("Icon", rt, iconKey, textColor ?? UiTheme.TextPrimary, fontSize + 4f);
                iconImg.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
                iconImg.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
                iconImg.rectTransform.anchoredPosition = Vector2.zero;
            }
            else if (!string.IsNullOrEmpty(label))
            {
                tmp = CreateText("Label", rt, label, fontSize, textColor ?? UiTheme.TextPrimary, TextAlignmentOptions.Center, FontStyles.Bold, true, Math.Max(10f, fontSize - 4f));
                Stretch(tmp.rectTransform, 6f, 2f, 6f, 2f);
            }

            // Add crisp white HoverOutline overlay (ignoreLayout = true) matching button shape (pill vs rounded rect)
            var hoverOutline = CreateHoverOutline(rt, backgroundSprite == UiTheme.PillSprite ? UiTheme.PillOutline : UiTheme.RoundedOutline);
            AttachHoverEffects(rt.gameObject, hoverOutline);

            return new UiButtonHandle
            {
                GameObject = rt.gameObject,
                Rect = rt,
                Button = btn,
                Background = bg,
                Label = tmp,
                Icon = iconImg
            };
        }

        /// <summary>
        /// Uses colorMultiplier = 2.0f with normal = 0.50 (1.0x) so highlighted = 0.88 (1.76x luminous glow)
        /// is unmistakably brighter than BOTH normal (1.0x) and selected (1.08x) states!
        /// </summary>
        public static void ApplyCrispButtonColors(Button btn)
        {
            if (btn == null) return;
            var colors = btn.colors;
            colors.colorMultiplier = 2.0f;
            colors.normalColor = new Color(0.50f, 0.50f, 0.50f, 1f);
            colors.highlightedColor = new Color(0.84f, 0.94f, 1.00f, 1f);
            colors.pressedColor = new Color(0.36f, 0.52f, 0.66f, 1f);
            colors.selectedColor = new Color(0.54f, 0.57f, 0.60f, 1f);
            colors.disabledColor = new Color(0.30f, 0.30f, 0.30f, 0.5f);
            colors.fadeDuration = 0.05f;
            btn.colors = colors;
        }

        public static Image CreateHoverOutline(RectTransform parent, Sprite sprite = null)
        {
            UiTheme.EnsureInitialized();
            var outline = CreatePanel("HoverOutline", parent, new Color(0.92f, 0.98f, 1.0f, 0.95f), sprite ?? UiTheme.RoundedOutline, raycastTarget: false);
            var le = outline.gameObject.AddComponent<LayoutElement>();
            le.ignoreLayout = true;
            Stretch(outline.rectTransform);
            outline.gameObject.SetActive(false);
            return outline;
        }

        public static void AttachHoverEffects(GameObject go, Image hoverOutline = null)
        {
            if (go == null) return;
            try
            {
                var trigger = go.GetComponent<UnityEngine.EventSystems.EventTrigger>()
                           ?? go.AddComponent<UnityEngine.EventSystems.EventTrigger>();

                var enter = new UnityEngine.EventSystems.EventTrigger.Entry();
                enter.eventID = UnityEngine.EventSystems.EventTriggerType.PointerEnter;
                enter.callback.AddListener((UnityAction<UnityEngine.EventSystems.BaseEventData>)(_ =>
                {
                    UiAudioHaptics.PlayHover();
                    if (hoverOutline != null)
                    {
                        hoverOutline.transform.SetAsLastSibling();
                        hoverOutline.gameObject.SetActive(true);
                    }
                    try
                    {
                        var es = UnityEngine.EventSystems.EventSystem.current;
                        if (es != null && es.currentSelectedGameObject == go)
                            es.SetSelectedGameObject(null);
                    }
                    catch { }
                }));
                trigger.triggers.Add(enter);

                var exit = new UnityEngine.EventSystems.EventTrigger.Entry();
                exit.eventID = UnityEngine.EventSystems.EventTriggerType.PointerExit;
                exit.callback.AddListener((UnityAction<UnityEngine.EventSystems.BaseEventData>)(_ =>
                {
                    if (hoverOutline != null)
                        hoverOutline.gameObject.SetActive(false);
                }));
                trigger.triggers.Add(exit);
            }
            catch { }
        }

        public static LayoutElement SetLayout(GameObject go, float minW = -1f, float prefW = -1f, float flexW = -1f, float minH = -1f, float prefH = -1f, float flexH = -1f)
        {
            var le = go.GetComponent<LayoutElement>() ?? go.AddComponent<LayoutElement>();
            if (minW >= 0f) le.minWidth = minW;
            if (prefW >= 0f) le.preferredWidth = prefW;
            if (flexW >= 0f) le.flexibleWidth = flexW;
            else if (prefW >= 0f) le.flexibleWidth = 0f;

            if (minH >= 0f) le.minHeight = minH;
            if (prefH >= 0f) le.preferredHeight = prefH;
            if (flexH >= 0f) le.flexibleHeight = flexH;
            else if (prefH >= 0f) le.flexibleHeight = 0f;
            return le;
        }
    }
}
