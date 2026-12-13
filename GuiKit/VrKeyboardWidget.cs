using System;
using Il2CppTMPro;
using UnityEngine;
using UnityEngine.UI;

namespace BoneGuiOverhaul.GuiKit
{
    /// <summary>
    /// Reusable floating VR QWERTY keyboard widget for search and text inputs across all overhauled panels.
    /// </summary>
    public class VrKeyboardWidget
    {
        public GameObject Root { get; private set; }
        public bool IsOpen => Root != null && Root.activeSelf;

        private TextMeshProUGUI _previewText;
        private Action<string> _onChanged;
        private Action _onClose;
        private string _buffer = string.Empty;

        private static readonly string[][] Rows =
        {
            new[] { "1", "2", "3", "4", "5", "6", "7", "8", "9", "0" },
            new[] { "Q", "W", "E", "R", "T", "Y", "U", "I", "O", "P" },
            new[] { "A", "S", "D", "F", "G", "H", "J", "K", "L" },
            new[] { "Z", "X", "C", "V", "B", "N", "M", "-", "_" }
        };

        public VrKeyboardWidget(Transform parent, Action<string> onChanged, Action onClose)
        {
            _onChanged = onChanged;
            _onClose = onClose;
            Build(parent);
        }

        private void Build(Transform parent)
        {
            var bg = UiBuilder.CreatePanel("VrKeyboardOverlay", parent, new Color(0.045f, 0.060f, 0.088f, 0.985f), UiTheme.RoundedRect, true);
            Root = bg.gameObject;
            var rt = bg.rectTransform;
            // Docked cleanly in lower half; slight -0.5 Z offset avoids cursor parallax while underlying colliders are disabled!
            rt.anchorMin = new Vector2(0.04f, 0.03f);
            rt.anchorMax = new Vector2(0.96f, 0.50f);
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            rt.localPosition = new Vector3(rt.localPosition.x, rt.localPosition.y, -0.5f);

            var border = UiBuilder.CreatePanel("Border", rt, UiTheme.BorderAccent, UiTheme.RoundedOutline, false);
            var borderLe = border.gameObject.AddComponent<LayoutElement>();
            borderLe.ignoreLayout = true;
            UiBuilder.Stretch(border.rectTransform);

            var vlg = Root.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(14, 14, 10, 12);
            vlg.spacing = 6f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = true;

            // Top bar: live preview + Clear + Close
            var topRow = UiBuilder.CreateRect("TopRow", rt);
            UiBuilder.SetLayout(topRow.gameObject, prefH: 36f, flexH: 0.9f);
            var topHlg = topRow.gameObject.AddComponent<HorizontalLayoutGroup>();
            topHlg.spacing = 8f;
            topHlg.childControlWidth = true;
            topHlg.childControlHeight = true;
            topHlg.childForceExpandWidth = false;
            topHlg.childForceExpandHeight = true;

            var previewBg = UiBuilder.CreatePanel("PreviewBg", topRow, UiTheme.BgInput);
            UiBuilder.SetLayout(previewBg.gameObject, flexW: 1f);
            _previewText = UiBuilder.CreateText("PreviewText", previewBg.rectTransform, "Type to search...", 18f, UiTheme.TextPrimary, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            UiBuilder.Stretch(_previewText.rectTransform, 12f, 2f, 12f, 2f);

            var clearBtn = UiBuilder.CreateButton("ClearKey", topRow, "CLEAR", () => SetText(string.Empty), UiTheme.BgSurfaceElevated, null, UiTheme.AccentAmber, 15f);
            UiBuilder.SetLayout(clearBtn.GameObject, prefW: 88f);

            var doneBtn = UiBuilder.CreateButton("DoneKey", topRow, "DONE", Close, UiTheme.AccentCyanDim, null, UiTheme.TextPrimary, 15f, playConfirmSound: true);
            UiBuilder.SetLayout(doneBtn.GameObject, prefW: 88f);

            // Letter/Number rows
            for (int r = 0; r < Rows.Length; r++)
            {
                var rowRect = UiBuilder.CreateRect($"Row_{r}", rt);
                UiBuilder.SetLayout(rowRect.gameObject, flexH: 1f);
                var hlg = rowRect.gameObject.AddComponent<HorizontalLayoutGroup>();
                hlg.spacing = 5f;
                hlg.padding = new RectOffset(r == 2 ? 22 : (r == 3 ? 28 : 0), r == 2 ? 22 : (r == 3 ? 28 : 0), 0, 0);
                hlg.childControlWidth = true;
                hlg.childControlHeight = true;
                hlg.childForceExpandWidth = true;
                hlg.childForceExpandHeight = true;

                foreach (var key in Rows[r])
                {
                    string captured = key;
                    UiBuilder.CreateButton($"Key_{captured}", rowRect, captured, () => Append(captured), UiTheme.BgSurfaceElevated, null, UiTheme.TextPrimary, 18f);
                }
            }

            // Bottom action row: Space + Backspace
            var bottomRow = UiBuilder.CreateRect("BottomRow", rt);
            UiBuilder.SetLayout(bottomRow.gameObject, flexH: 0.95f);
            var bottomHlg = bottomRow.gameObject.AddComponent<HorizontalLayoutGroup>();
            bottomHlg.spacing = 8f;
            bottomHlg.padding = new RectOffset(40, 40, 0, 0);
            bottomHlg.childControlWidth = true;
            bottomHlg.childControlHeight = true;
            bottomHlg.childForceExpandWidth = false;
            bottomHlg.childForceExpandHeight = true;

            var spaceBtn = UiBuilder.CreateButton("SpaceKey", bottomRow, "SPACE", () => Append(" "), UiTheme.BgSurfaceElevated, null, UiTheme.TextPrimary, 16f);
            UiBuilder.SetLayout(spaceBtn.GameObject, flexW: 1f);

            var backBtn = UiBuilder.CreateButton("BackKey", bottomRow, "BACKSPACE", Backspace, new Color(0.32f, 0.14f, 0.16f, 1f), null, UiTheme.TextPrimary, 15f);
            UiBuilder.SetLayout(backBtn.GameObject, prefW: 160f);

            Root.SetActive(false);
        }

        public void Open(string currentText)
        {
            _buffer = currentText ?? string.Empty;
            UpdatePreview();
            if (Root != null)
            {
                Root.transform.SetAsLastSibling();
                var rt = Root.GetComponent<RectTransform>();
                if (rt != null)
                {
                    var lp = rt.localPosition;
                    rt.localPosition = new Vector3(lp.x, lp.y, -0.5f);
                }
                Root.SetActive(true);
            }
        }

        public void Close()
        {
            if (Root != null)
                Root.SetActive(false);
            _onClose?.Invoke();
        }

        public void SetText(string value)
        {
            _buffer = value ?? string.Empty;
            UpdatePreview();
            _onChanged?.Invoke(_buffer);
        }

        private void Append(string ch)
        {
            if (_buffer.Length >= 40) return;
            _buffer += ch.ToLowerInvariant();
            UpdatePreview();
            _onChanged?.Invoke(_buffer);
        }

        private void Backspace()
        {
            if (_buffer.Length == 0) return;
            _buffer = _buffer.Substring(0, _buffer.Length - 1);
            UpdatePreview();
            _onChanged?.Invoke(_buffer);
        }

        private void UpdatePreview()
        {
            if (_previewText == null) return;
            if (string.IsNullOrEmpty(_buffer))
            {
                _previewText.text = "Type to search avatars, packs, authors, tags...";
                _previewText.color = UiTheme.TextMuted;
            }
            else
            {
                _previewText.text = _buffer + "_";
                _previewText.color = UiTheme.TextPrimary;
            }
        }
    }
}
