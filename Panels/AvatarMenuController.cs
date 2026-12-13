using System;
using System.Collections.Generic;
using BoneGuiOverhaul.Config;
using BoneGuiOverhaul.Data;
using BoneGuiOverhaul.GuiKit;
using BoneGuiOverhaul.Icons;
using BoneLib;
using Il2CppInterop.Runtime.Attributes;
using Il2CppSLZ.Bonelab;
using Il2CppSLZ.UI;
using Il2CppTMPro;
using MelonLoader;
using UnityEngine;
using UnityEngine.UI;

namespace BoneGuiOverhaul.Panels
{
    [RegisterTypeInIl2Cpp]
    public class AvatarMenuController : MonoBehaviour
    {
        public AvatarMenuController(IntPtr ptr) : base(ptr) { }

        private const float LandscapeWidth = 1280f;
        private const float LandscapeHeight = 780f;
        private const float PortraitWidth = 880f;
        private const float PortraitHeight = 1240f;
        private const int PageSize = 12; // 4 columns x 3 rows

        private AvatarsPanelView _panelView;
        private Canvas _hostCanvas;
        private Transform _mountParent;
        private GameObject _overhaulRoot;
        private BoxCollider _missClickCatcherCollider;
        private int _buttonColliderLayer = 5;
        private bool _isPortraitLayout;
        private bool _loggedDiagnostics;
        private bool _buildFailed;
        private readonly List<GameObject> _hiddenVanillaObjects = new List<GameObject>();
        private bool _isBuilt;
        private bool _overhaulVisible;
        private bool _collidersDirty;
        private bool _eventsSubscribed;
        public float LastActivatedTime { [HideFromIl2Cpp] get; [HideFromIl2Cpp] private set; }

        // Custom crisp pointer ray for PopUpMenu (which natively has no LineRenderer) + exact-bounds cursor clipping
        private LineRenderer _popupRayLine;
        private Material _popupRayMat;
        private LaserCursor _cachedBodyMallCursor;
        private bool _cursorHiddenByUs;
        private readonly List<Renderer> _hiddenCursorRenderers = new List<Renderer>();
        private readonly List<Graphic> _hiddenCursorGraphics = new List<Graphic>();

        private float _layoutWidth = LandscapeWidth;
        private float _layoutHeight = LandscapeHeight;
        private GridLayoutGroup _cardGridLayout;
        private RectTransform _gridContainerRect;
        private LayoutElement _drawerLayoutElement;
        private GridLayoutGroup _bodyLogGridLayout;

        private readonly AvatarFilterState _filter = new AvatarFilterState();
        private List<AvatarEntry> _filteredAvatars = new List<AvatarEntry>();
        private List<PalletGroupEntry> _filteredPacks = new List<PalletGroupEntry>();
        private List<KeyValuePair<string, int>> _filteredTags = new List<KeyValuePair<string, int>>();

        private int _currentPage;
        private int _totalPages = 1;
        private AvatarEntry _selectedAvatar;
        private string _lastClickedBarcode;
        private float _lastClickTime;
        private float _thumbstickCooldown;

        // Header & Tabs
        private readonly Dictionary<AvatarTab, UiButtonHandle> _tabButtons = new Dictionary<AvatarTab, UiButtonHandle>();
        private UiButtonHandle _quickEquipToggleBtn;
        private UiButtonHandle _settingsBtn;

        // Toolbar
        private UiButtonHandle _searchBtn;
        private UiButtonHandle _clearSearchBtn;
        private UiButtonHandle _sortModeBtn;
        private UiButtonHandle _sortDirBtn;
        private UiButtonHandle _heightFilterBtn;
        private UiButtonHandle _lockedFilterBtn;

        // Breadcrumb bar
        private GameObject _breadcrumbBar;
        private TextMeshProUGUI _breadcrumbLabel;

        // Grid Cards
        private class GridCardSlot
        {
            public GameObject Root;
            public Button Button;
            public Image CardBg;
            public Image BorderImg;
            public Image PortraitImg;
            public AspectRatioFitter PortraitAspect;
            public GameObject MonogramRoot;
            public Image MonogramBg;
            public TextMeshProUGUI MonogramText;
            public TextMeshProUGUI TitleText;
            public TextMeshProUGUI SubText;
            public GameObject FavBadge;
            public GameObject LockBadge;
            public GameObject SlotBadge;
            public TextMeshProUGUI SlotBadgeText;
            public GameObject EquippedDot;
            public string BoundBarcode;
        }

        private readonly List<GridCardSlot> _cards = new List<GridCardSlot>(PageSize);

        // Footer Pagination
        private UiButtonHandle _prevPageBtn;
        private UiButtonHandle _nextPageBtn;
        private TextMeshProUGUI _pageInfoText;

        // Detail Drawer
        private Image _detailPortrait;
        private GameObject _detailMonogramRoot;
        private Image _detailMonogramBg;
        private TextMeshProUGUI _detailMonogramText;
        private TextMeshProUGUI _detailTitle;
        private TextMeshProUGUI _detailMeta;
        private TextMeshProUGUI _detailTags;
        private TextMeshProUGUI _detailStatsSummary;
        private Image _barStr, _barSpd, _barAgi, _barVit;
        private TextMeshProUGUI _valStr, _valSpd, _valAgi, _valVit;
        private string _lastHarvestedPreviewBarcode;
        private UnityEngine.Object _previewAvatarBeforeSelect;
        private float _lastSelectTime;
        private float _bodyLogBannerUntilTime;
        private UiButtonHandle _equipBtn;
        private UiButtonHandle _favBtn;
        private UiButtonHandle _resnapBtn;
        private TextMeshProUGUI _bodyLogStatusText;

        private class BodyLogSlotButton
        {
            public UiButtonHandle Handle;
            public Image MiniIcon;
            public AspectRatioFitter MiniAspect;
            public TextMeshProUGUI SlotNumText;
            public TextMeshProUGUI NameText;
        }
        private readonly BodyLogSlotButton[] _bodyLogSlotButtons = new BodyLogSlotButton[BodyLogService.SlotCount];

        // Overlays
        private VrKeyboardWidget _keyboard;
        private GameObject _settingsOverlay;
        private GameObject _firstBakePromptOverlay;
        private TextMeshProUGUI _firstBakePromptBody;
        private UiButtonHandle _settingsIconModeBtn;
        private UiButtonHandle _settingsBakeBtn;
        private TextMeshProUGUI _settingsBakeStatus;
        private Image _settingsBakeFill;

        [HideFromIl2Cpp]
        public void AttachTo(AvatarsPanelView panelView)
        {
            if (panelView == null) return;
            _panelView = panelView;
            EnsureEventsSubscribed();
        }

        [HideFromIl2Cpp]
        private void EnsureEventsSubscribed()
        {
            if (_eventsSubscribed) return;
            _eventsSubscribed = true;
            AvatarIconService.OnIconReady += HandleIconReady;
            AvatarCatalogService.OnCatalogRebuilt += HandleCatalogRebuilt;
            AvatarUserDataStore.OnDataChanged += HandleUserDataChanged;
            BodyLogService.OnSlotsChanged += HandleBodyLogChanged;
            AvatarIconService.OnBatchProgress += HandleBatchProgress;
            ModConfig.OnConfigChanged += HandleConfigChanged;
        }

        private void OnDestroy()
        {
            RestoreCursorVisibility();
            if (_popupRayMat != null)
            {
                Destroy(_popupRayMat);
                _popupRayMat = null;
            }
            if (!_eventsSubscribed) return;
            _eventsSubscribed = false;
            AvatarIconService.OnIconReady -= HandleIconReady;
            AvatarCatalogService.OnCatalogRebuilt -= HandleCatalogRebuilt;
            AvatarUserDataStore.OnDataChanged -= HandleUserDataChanged;
            BodyLogService.OnSlotsChanged -= HandleBodyLogChanged;
            AvatarIconService.OnBatchProgress -= HandleBatchProgress;
            ModConfig.OnConfigChanged -= HandleConfigChanged;
        }

        private void OnEnable()
        {
            if (_panelView == null)
                _panelView = GetComponent<AvatarsPanelView>();
            EnsureEventsSubscribed();
            if (_panelView != null && !_buildFailed && ShouldBeActive())
                OnPanelActivated("Controller.OnEnable");
        }

        private void OnDisable()
        {
            OnPanelDeactivated();
        }

        [HideFromIl2Cpp]
        public bool ShouldBeActive()
        {
            if (_panelView == null) return false;
            return _panelView.isBodyMall
                ? ModConfig.EnableBodyMallOverhaul.Value
                : ModConfig.EnableAvatarOverhaul.Value;
        }

        [HideFromIl2Cpp]
        public void OnPanelActivated(string source = "Unknown")
        {
            if (_panelView == null || _buildFailed) return;

            try
            {
                if (!ShouldBeActive())
                {
                    SetOverhaulVisible(false);
                    return;
                }

                if (!AvatarCatalogService.IsIndexed)
                    AvatarCatalogService.RebuildIndex();

                EnsureBuilt(source);
                if (!_isBuilt) return;

                SetOverhaulVisible(true);
                LastActivatedTime = Time.unscaledTime;
                ElevateCursorsAboveUi();

                _filter.ShowLocked = ModConfig.ShowLockedAvatars.Value;
                MaybeShowFirstBakePrompt();
                RefreshQuery(resetPage: false);
                RefreshBodyLogSlots();
                SyncSelectionToCurrentAvatarIfNone();
                _collidersDirty = true;
            }
            catch (Exception ex)
            {
                _buildFailed = true;
                MelonLogger.Error($"[BoneGuiOverhaul] OnPanelActivated ({source}) failed: {ex}");
            }
        }

        [HideFromIl2Cpp]
        public void OnPanelDeactivated()
        {
            _keyboard?.Close();
            if (_settingsOverlay != null) _settingsOverlay.SetActive(false);
            if (_firstBakePromptOverlay != null) _firstBakePromptOverlay.SetActive(false);
            PortraitStudioBehaviour.Instance.ClearLazyQueue();
            ClearAllHoverOutlines();
            SetPopupRayVisible(false);
            RestoreCursorVisibility();
        }

        [HideFromIl2Cpp]
        private void ClearAllHoverOutlines()
        {
            if (_overhaulRoot == null) return;
            try
            {
                foreach (var t in _overhaulRoot.GetComponentsInChildren<Transform>(true))
                {
                    if (t != null && t.name == "HoverOutline")
                        t.gameObject.SetActive(false);
                }
            }
            catch { }
        }

        [HideFromIl2Cpp]
        public void SetOverhaulVisible(bool visible)
        {
            _overhaulVisible = visible;
            if (_panelView == null) return;

            if (visible)
            {
                EnsureBuilt("SetOverhaulVisible");
                if (_overhaulRoot == null) return;
                HideVanillaUiElements();
                _overhaulRoot.SetActive(true);
                _overhaulRoot.transform.SetAsLastSibling();
                _collidersDirty = true;
            }
            else
            {
                SetPopupRayVisible(false);
                RestoreCursorVisibility();
                if (_overhaulRoot != null)
                    _overhaulRoot.SetActive(false);
                RestoreVanillaUiElements();
            }
        }

        /// <summary>
        /// Safely locates the Canvas for both BodyMall (child CANVAS) and PopUpMenu (ancestor Canvas)
        /// WITHOUT calling GetComponentInParent&lt;T&gt;(bool) which throws VerificationException in Il2CppInterop.
        /// </summary>
        [HideFromIl2Cpp]
        private Canvas ResolveHostCanvas()
        {
            if (_hostCanvas != null) return _hostCanvas;
            if (_panelView == null) return null;

            Canvas c = null;
            if (_panelView.canvas != null)
            {
                c = _panelView.canvas.GetComponent<Canvas>()
                    ?? _panelView.canvas.GetComponentInChildren<Canvas>(true);
            }
            if (c == null)
                c = _panelView.GetComponent<Canvas>();
            if (c == null)
                c = _panelView.GetComponentInChildren<Canvas>(true);

            // Manual ancestor walk (100% safe in Il2CppInterop!)
            if (c == null)
            {
                Transform cur = _panelView.transform.parent;
                while (cur != null && c == null)
                {
                    c = cur.GetComponent<Canvas>();
                    cur = cur.parent;
                }
            }

            _hostCanvas = c;
            return c;
        }

        [HideFromIl2Cpp]
        private void LogPanelDiagnostics(string source, Canvas hostCanvas, Transform mountParent)
        {
            if (_loggedDiagnostics) return;
            _loggedDiagnostics = true;

            try
            {
                string canvasFieldName = _panelView.canvas != null ? _panelView.canvas.name : "<null>";
                string hostName = hostCanvas != null ? hostCanvas.name : "<null>";
                var rt = mountParent != null ? mountParent.GetComponent<RectTransform>() : null;
                var hrt = hostCanvas != null ? hostCanvas.GetComponent<RectTransform>() : null;
                string mountRect = rt != null ? $"{rt.rect.width:F2}x{rt.rect.height:F2} scale={rt.localScale}" : "no-rt";
                string hostRect = hrt != null ? $"{hrt.rect.width:F2}x{hrt.rect.height:F2} scale={hrt.localScale} worldCam={(hostCanvas.worldCamera != null ? hostCanvas.worldCamera.name : "null")}" : "no-rt";

                var raycasters = new List<string>();
                if (hostCanvas != null)
                {
                    foreach (var rc in hostCanvas.GetComponents<UnityEngine.EventSystems.BaseRaycaster>())
                        if (rc != null) raycasters.Add(rc.GetIl2CppType().Name);
                }

                string sampleBtnInfo = "none";
                if (_panelView.itemButtons != null && _panelView.itemButtons.Length > 0 && _panelView.itemButtons[0] != null)
                {
                    var b = _panelView.itemButtons[0];
                    var comps = new List<string>();
                    foreach (var comp in b.GetComponents<Component>())
                        if (comp != null) comps.Add(comp.GetIl2CppType().Name);
                    string colInfo = b.collider != null
                        ? $"{b.collider.GetIl2CppType().Name} layer={b.collider.gameObject.layer} trigger={b.collider.isTrigger}"
                        : "no-collider";
                    sampleBtnInfo = $"{b.gameObject.name} layer={b.gameObject.layer} z={b.transform.localPosition.z:F4} {colInfo} comps=[{string.Join(",", comps)}]";
                }

                MelonLogger.Msg($"[BoneGuiOverhaul] PanelDiag ({source}) isBodyMall={_panelView.isBodyMall} panel={_panelView.name} canvasField={canvasFieldName} mount={mountParent?.name}({mountRect}) hostCanvas={hostName}(layer={(hostCanvas != null ? hostCanvas.gameObject.layer : -1)} {hostRect}) raycasters=[{string.Join(",", raycasters)}] sampleBtn=[{sampleBtnInfo}]");
            }
            catch (Exception ex)
            {
                MelonLogger.Warning($"[BoneGuiOverhaul] LogPanelDiagnostics warning: {ex.Message}");
            }
        }

        [HideFromIl2Cpp]
        private void HideVanillaUiElements()
        {
            if (_panelView == null) return;

            void TryHide(GameObject go)
            {
                if (go == null || go == _overhaulRoot) return;
                if (_hostCanvas != null && go == _hostCanvas.gameObject) return;
                if (_mountParent != null && go == _mountParent.gameObject) return;
                if (_overhaulRoot != null && _overhaulRoot.transform.IsChildOf(go.transform)) return;
                if (go.GetComponentInChildren<LaserCursor>(true) != null) return;
                if (go.activeSelf)
                {
                    go.SetActive(false);
                    if (!_hiddenVanillaObjects.Contains(go))
                        _hiddenVanillaObjects.Add(go);
                }
            }

            TryHide(_panelView.avatarPage);
            TryHide(_panelView.statsPage);
            TryHide(_panelView.detailsPage);
            TryHide(_panelView.favoritePage);
            TryHide(_panelView.prompPage);
            TryHide(_panelView.statControl);
            TryHide(_panelView.forwardButton);
            TryHide(_panelView.backButton);
            TryHide(_panelView.bodylogLock);

            if (_panelView.backGroupButton != null) TryHide(_panelView.backGroupButton.gameObject);
            if (_panelView.statsButton != null) TryHide(_panelView.statsButton.gameObject);
            if (_panelView.detailsButton != null) TryHide(_panelView.detailsButton.gameObject);
            if (_panelView.groupText != null) TryHide(_panelView.groupText.gameObject);
            if (_panelView.pageText != null) TryHide(_panelView.pageText.gameObject);
            if (_panelView.selectedTitle != null) TryHide(_panelView.selectedTitle.gameObject);
            if (_panelView.selectedPallet != null) TryHide(_panelView.selectedPallet.gameObject);
            if (_panelView.selectedAuthor != null) TryHide(_panelView.selectedAuthor.gameObject);
            if (_panelView.selectedDescription != null) TryHide(_panelView.selectedDescription.gameObject);
            if (_panelView.selectedTags != null) TryHide(_panelView.selectedTags.gameObject);

            if (_panelView.tabButtons != null)
                for (int i = 0; i < _panelView.tabButtons.Length; i++)
                    if (_panelView.tabButtons[i] != null) TryHide(_panelView.tabButtons[i].gameObject);

            if (_panelView.itemButtons != null)
                for (int i = 0; i < _panelView.itemButtons.Length; i++)
                    if (_panelView.itemButtons[i] != null) TryHide(_panelView.itemButtons[i].gameObject);

            if (_panelView.slotButtons != null)
                for (int i = 0; i < _panelView.slotButtons.Length; i++)
                    if (_panelView.slotButtons[i] != null) TryHide(_panelView.slotButtons[i].gameObject);

            // Also hide direct visual siblings of _overhaulRoot inside PopUpMenu's group_AvatarSelect (e.g. "Avatars" header text, arrow icons)
            if (!_panelView.isBodyMall && _mountParent != null)
            {
                for (int i = 0; i < _mountParent.childCount; i++)
                {
                    var child = _mountParent.GetChild(i).gameObject;
                    if (child == _overhaulRoot) continue;
                    TryHide(child);
                }
            }
        }

        [HideFromIl2Cpp]
        private void RestoreVanillaUiElements()
        {
            for (int i = 0; i < _hiddenVanillaObjects.Count; i++)
            {
                if (_hiddenVanillaObjects[i] != null)
                    _hiddenVanillaObjects[i].SetActive(true);
            }
            _hiddenVanillaObjects.Clear();
        }

        [HideFromIl2Cpp]
        private void EnsureBuilt(string source)
        {
            if (_isBuilt && _overhaulRoot != null) return;
            if (_panelView == null) return;

            var hostCanvas = ResolveHostCanvas();
            // On BodyMall mount directly under its dedicated CANVAS; on PopUpMenu mount under _panelView (group_AvatarSelect)
            // so switching away from Avatars to Preferences/Levels hides our menu automatically!
            _mountParent = (_panelView.isBodyMall && _panelView.canvas != null)
                ? _panelView.canvas.transform
                : _panelView.transform;

            LogPanelDiagnostics(source, hostCanvas, _mountParent);
            if (hostCanvas == null || _mountParent == null)
            {
                MelonLogger.Warning($"[BoneGuiOverhaul] Could not resolve Canvas/mount for AvatarsPanelView ({_panelView.name}).");
                return;
            }

            // Borrow BONELAB's native TMP font from the vanilla panel
            TMP_FontAsset hintFont = null;
            try
            {
                if (_panelView.pageText != null && _panelView.pageText.font != null)
                    hintFont = _panelView.pageText.font;
                else if (_panelView.selectedTitle != null && _panelView.selectedTitle.font != null)
                    hintFont = _panelView.selectedTitle.font;
            }
            catch { }

            UiTheme.EnsureInitialized(hintFont);

            // Detect button collider layer from vanilla ButtonReferenceHolder (Layer 5 = UI on BodyMall!)
            _buttonColliderLayer = 5;
            try
            {
                if (_panelView.itemButtons != null && _panelView.itemButtons.Length > 0 && _panelView.itemButtons[0] != null)
                {
                    var sample = _panelView.itemButtons[0];
                    _buttonColliderLayer = sample.collider != null ? sample.collider.gameObject.layer : sample.gameObject.layer;
                }
                else
                {
                    _buttonColliderLayer = hostCanvas.gameObject.layer != 0 ? hostCanvas.gameObject.layer : 5;
                }
            }
            catch { }

            // Configure existing VRGraphicRaycaster if present (e.g. PopUpMenu); do NOT add an unconfigured one on BodyMall where raycasters=[]
            try
            {
                var vrRay = hostCanvas.gameObject.GetComponent<VRGraphicRaycaster>();
                if (vrRay != null)
                {
                    vrRay.enabled = true;
                    vrRay.ignoreReversedGraphics = false;
                    vrRay.blockingObjects = VRGraphicRaycaster.BlockingObjects.None;
                }
            }
            catch { }

            // Determine portrait vs landscape layout from mount/host aspect ratio
            var refRt = _mountParent.GetComponent<RectTransform>() ?? hostCanvas.GetComponent<RectTransform>();
            _isPortraitLayout = _panelView.isBodyMall || (refRt != null && refRt.rect.height > refRt.rect.width * 1.05f);

            // Build root panel
            var rootBg = UiBuilder.CreatePanel("BoneGuiOverhaul_AvatarRoot", _mountParent, UiTheme.BgRoot, UiTheme.RoundedRect, raycastTarget: false);
            _overhaulRoot = rootBg.gameObject;
            _overhaulRoot.layer = _buttonColliderLayer;

            // On BodyMall: force our UI to render BEFORE BONELAB's LaserCursor circle (sortingOrder 0) so it never Z-fights/clips!
            // On PopUpMenu: do NOT set sortingOrder = -100, otherwise canvas_UI's image_bgFade (sortingOrder 0) draws on top of our menu!
            if (_panelView.isBodyMall)
            {
                var subCanvas = _overhaulRoot.AddComponent<Canvas>();
                subCanvas.overrideSorting = true;
                subCanvas.sortingOrder = -100;
            }

            var rootRt = rootBg.rectTransform;
            rootRt.anchorMin = new Vector2(0.5f, 0.5f);
            rootRt.anchorMax = new Vector2(0.5f, 0.5f);
            rootRt.pivot = new Vector2(0.5f, 0.5f);
            rootRt.anchoredPosition = Vector2.zero;

            // Sit ~1mm BEHIND z=0 (positive Z in Unity Canvas space) so BONELAB's white LaserCursor / PopUpMenu
            // cursor circle (rendered at z=0) ALWAYS renders cleanly in front of the UI without Z-fighting!
            float zPos = _panelView.isBodyMall ? 0.25f : 2.0f;
            if (_panelView.isBodyMall)
            {
                try
                {
                    if (_panelView.itemButtons != null && _panelView.itemButtons.Length > 0 && _panelView.itemButtons[0] != null)
                    {
                        Vector3 localBtn = _mountParent.InverseTransformPoint(_panelView.itemButtons[0].transform.position);
                        zPos = localBtn.z + 0.25f;
                    }
                }
                catch { }
            }
            rootRt.localPosition = new Vector3(0f, 0f, zPos);

            ApplyResponsiveRootDimensions(rootRt, refRt);

            // Subtle cyan frame border
            var outerBorder = UiBuilder.CreatePanel("OuterBorder", rootRt, UiTheme.BorderSubtle, UiTheme.RoundedOutline, false);
            var outerLe = outerBorder.gameObject.AddComponent<LayoutElement>();
            outerLe.ignoreLayout = true;
            UiBuilder.Stretch(outerBorder.rectTransform);

            // On PopUpMenu: inert background catcher collider matched to the EXACT visual screen size (at z = +16 behind buttons)
            // so missing a button inside the panel never closes PopUpMenu, while empty space outside the panel stays clean!
            if (!_panelView.isBodyMall)
            {
                var catcherGo = new GameObject("MissClickCatcher");
                catcherGo.layer = _buttonColliderLayer;
                var catcherRt = catcherGo.AddComponent<RectTransform>();
                catcherRt.SetParent(rootRt, false);
                catcherRt.anchorMin = Vector2.zero;
                catcherRt.anchorMax = Vector2.one;
                catcherRt.offsetMin = Vector2.zero;
                catcherRt.offsetMax = Vector2.zero;
                catcherRt.localPosition = new Vector3(0f, 0f, 16f);
                catcherRt.localScale = Vector3.one;
                var catcherLe = catcherGo.AddComponent<LayoutElement>();
                catcherLe.ignoreLayout = true;
                var catcherImg = catcherGo.AddComponent<Image>();
                catcherImg.color = new Color(0f, 0f, 0f, 0f);
                catcherImg.raycastTarget = true;
                var catcherBtn = catcherGo.AddComponent<Button>();
                catcherBtn.transition = Selectable.Transition.None;
                _missClickCatcherCollider = catcherGo.AddComponent<BoxCollider>();
                _missClickCatcherCollider.isTrigger = true;
                _missClickCatcherCollider.center = Vector3.zero;
                _missClickCatcherCollider.size = new Vector3(_layoutWidth, _layoutHeight, 4f);
                _missClickCatcherCollider.enabled = ModConfig.KeepPopUpOpenOnMissClick.Value;
            }

            // Root vertical stack (all fixed rows have flexH = 0f!)
            var mainCol = UiBuilder.CreateRect("MainColumn", rootRt, _buttonColliderLayer);
            UiBuilder.Stretch(mainCol, 12f, 10f, 12f, 10f);
            var mainVlg = mainCol.gameObject.AddComponent<VerticalLayoutGroup>();
            mainVlg.spacing = 8f;
            mainVlg.childControlWidth = true;
            mainVlg.childControlHeight = true;
            mainVlg.childForceExpandWidth = true;
            mainVlg.childForceExpandHeight = false;

            BuildHeaderBar(mainCol);
            BuildToolbar(mainCol);
            BuildBreadcrumbBar(mainCol);

            if (_isPortraitLayout)
                BuildPortraitBody(mainCol);
            else
                BuildLandscapeBody(mainCol);

            // Floating Overlays (docked inside rootRt so always inside LaserCursor bounds)
            _keyboard = new VrKeyboardWidget(rootRt, OnSearchTextChanged, () => _collidersDirty = true);
            BuildSettingsOverlay(rootRt);
            BuildFirstBakePromptOverlay(rootRt);

            if (!_panelView.isBodyMall)
                CreatePopUpRayLine(rootRt);

            _isBuilt = true;
            _collidersDirty = true;
        }

        [HideFromIl2Cpp]
        private void CreatePopUpRayLine(Transform parent)
        {
            try
            {
                var rayGo = new GameObject("BoneGuiOverhaul_PopUpRay");
                rayGo.layer = _buttonColliderLayer;
                rayGo.transform.SetParent(parent, false);
                var lr = rayGo.AddComponent<LineRenderer>();
                lr.useWorldSpace = true;
                lr.positionCount = 2;
                lr.startWidth = 0.0028f;
                lr.endWidth = 0.0014f;
                lr.numCapVertices = 4;
                lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                lr.receiveShadows = false;
                lr.sortingOrder = 5000;

                var shader = Shader.Find("Sprites/Default") ?? Shader.Find("Unlit/Color");
                if (shader != null)
                {
                    _popupRayMat = new Material(shader);
                    _popupRayMat.renderQueue = 3500;
                    lr.sharedMaterial = _popupRayMat;
                }

                lr.startColor = new Color(1.0f, 1.0f, 1.0f, 0.92f);
                lr.endColor = new Color(0.55f, 0.92f, 1.0f, 0.98f);
                lr.enabled = false;
                _popupRayLine = lr;
            }
            catch (Exception ex)
            {
                MelonLogger.Warning($"[BoneGuiOverhaul] CreatePopUpRayLine warning: {ex.Message}");
            }
        }

        [HideFromIl2Cpp]
        private void ApplyResponsiveRootDimensions(RectTransform rootRt, RectTransform refRt)
        {
            if (rootRt == null) return;

            float wMult = _panelView != null && _panelView.isBodyMall ? ModConfig.BodyMallWidthScale.Value : 1.0f;
            float hMult = _panelView != null && _panelView.isBodyMall ? ModConfig.BodyMallHeightScale.Value : 1.0f;

            if (_isPortraitLayout)
            {
                // BodyMall vertical monitor (184x259): use crisp 880x1240 portrait layout with safe bezel margin (0.93 x 0.95)
                _layoutWidth = PortraitWidth;
                _layoutHeight = PortraitHeight;
                rootRt.sizeDelta = new Vector2(_layoutWidth, _layoutHeight);

                if (refRt != null && refRt.rect.width > 1f && refRt.rect.height > 1f)
                {
                    float safeW = refRt.rect.width * 0.93f * wMult;
                    float safeH = refRt.rect.height * 0.95f * hMult;
                    float sx = safeW / _layoutWidth;
                    float sy = safeH / _layoutHeight;
                    float uniform = Math.Min(sx, sy);
                    // Stretch layout width/height to fill both axes cleanly while keeping UNIFORM localScale (critical for BoxColliders!)
                    _layoutWidth = safeW / uniform;
                    _layoutHeight = safeH / uniform;
                    rootRt.sizeDelta = new Vector2(_layoutWidth, _layoutHeight);
                    rootRt.localScale = new Vector3(uniform, uniform, uniform);
                }
                else
                {
                    rootRt.localScale = new Vector3(0.0008f, 0.0008f, 0.0008f);
                }
            }
            else
            {
                // PopUpMenu floating world-space panel: generous readable scale inside canvas_UI (2000x2000)
                _layoutWidth = LandscapeWidth;
                _layoutHeight = LandscapeHeight;
                rootRt.sizeDelta = new Vector2(_layoutWidth, _layoutHeight);

                float userScale = Math.Clamp(ModConfig.PopUpMenuScale.Value, 0.6f, 2.0f);
                // group_AvatarSelect lives inside canvas_UI (2000x2000) at localScale=1.2; 1.05 * userScale fills ~1450px wide cleanly!
                float scale = userScale;
                rootRt.localScale = new Vector3(scale, scale, scale);
            }
        }

        [HideFromIl2Cpp]
        private void BuildHeaderBar(Transform parent)
        {
            var bar = UiBuilder.CreatePanel("HeaderBar", parent, UiTheme.BgHeader);
            UiBuilder.SetLayout(bar.gameObject, prefH: 48f, flexH: 0f);
            var hlg = bar.gameObject.AddComponent<HorizontalLayoutGroup>();
            hlg.padding = new RectOffset(6, 6, 5, 5);
            hlg.spacing = 6f;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = true;

            float tabFlex = 1f;
            float tabFont = _isPortraitLayout ? 13f : 14f;
            AddTabButton(bar.rectTransform, AvatarTab.All, "ALL", null, tabFlex, tabFont);
            AddTabButton(bar.rectTransform, AvatarTab.Favorites, "FAVS", "star_filled", tabFlex, tabFont);
            AddTabButton(bar.rectTransform, AvatarTab.Recent, "RECENT", "clock", tabFlex, tabFont);
            AddTabButton(bar.rectTransform, AvatarTab.BuiltIn, "VANILLA", null, tabFlex, tabFont);
            AddTabButton(bar.rectTransform, AvatarTab.Modded, "MODDED", null, tabFlex, tabFont);
            AddTabButton(bar.rectTransform, AvatarTab.Packs, "PACKS", "pack", tabFlex, tabFont);
            AddTabButton(bar.rectTransform, AvatarTab.Tags, "TAGS", "filter", tabFlex, tabFont);

            if (!_isPortraitLayout)
            {
                _quickEquipToggleBtn = UiBuilder.CreateButton("QuickEquipBtn", bar.rectTransform, "1-CLICK", ToggleQuickEquip, UiTheme.BgSurfaceElevated, null, UiTheme.TextPrimary, 13f, "bolt", UiTheme.PillSprite);
                UiBuilder.SetLayout(_quickEquipToggleBtn.GameObject, minW: 102f, prefW: 108f, flexW: 0f);
                UpdateQuickEquipButtonVisual();
            }

            _settingsBtn = UiBuilder.CreateButton("SettingsBtn", bar.rectTransform, null, ToggleSettingsOverlay, UiTheme.BgSurfaceElevated, null, UiTheme.TextPrimary, 16f, "gear");
            UiBuilder.SetLayout(_settingsBtn.GameObject, minW: 40f, prefW: 42f, flexW: 0f);

            if (!_panelView.isBodyMall)
            {
                var closeBtn = UiBuilder.CreateButton("CloseBtn", bar.rectTransform, null, () =>
                {
                    AvatarMenuPatchHelper.ClosePopUpExplicitly(PopUpMenuView.instance, _panelView);
                }, new Color(0.38f, 0.14f, 0.16f, 1f), null, UiTheme.TextPrimary, 16f, "close");
                UiBuilder.SetLayout(closeBtn.GameObject, minW: 40f, prefW: 42f, flexW: 0f);
            }
        }

        [HideFromIl2Cpp]
        private void AddTabButton(Transform parent, AvatarTab tab, string label, string iconKey, float flexW, float fontSize)
        {
            var handle = UiBuilder.CreateButton($"Tab_{tab}", parent, label, () => SelectTab(tab), UiTheme.BgSurface, null, UiTheme.TextSecondary, fontSize, iconKey, UiTheme.PillSprite);
            UiBuilder.SetLayout(handle.GameObject, minW: 72f, prefW: 105f, flexW: flexW);
            _tabButtons[tab] = handle;
        }

        [HideFromIl2Cpp]
        private void BuildToolbar(Transform parent)
        {
            var row = UiBuilder.CreateRect("Toolbar", parent, _buttonColliderLayer);
            UiBuilder.SetLayout(row.gameObject, prefH: 42f, flexH: 0f);
            var hlg = row.gameObject.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = 6f;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = true;

            _searchBtn = UiBuilder.CreateButton("SearchBarBtn", row, "Search avatars, packs, authors...", () =>
            {
                ClearAllHoverOutlines();
                _keyboard.Open(_filter.SearchQuery);
                _collidersDirty = true;
            }, UiTheme.BgInput, UiTheme.BgSurfaceHover, UiTheme.TextMuted, 14f, "search");
            UiBuilder.SetLayout(_searchBtn.GameObject, flexW: 1f);

            _clearSearchBtn = UiBuilder.CreateButton("ClearSearchBtn", row, null, () =>
            {
                _filter.SearchQuery = string.Empty;
                _keyboard?.SetText(string.Empty);
                UpdateToolbarVisuals();
                RefreshQuery(resetPage: true);
            }, new Color(0.30f, 0.16f, 0.18f, 1f), null, UiTheme.TextPrimary, 14f, "close");
            UiBuilder.SetLayout(_clearSearchBtn.GameObject, prefW: 38f, flexW: 0f);
            _clearSearchBtn.GameObject.SetActive(false);

            _sortModeBtn = UiBuilder.CreateButton("SortModeBtn", row, "Sort: Name", CycleSortMode, UiTheme.BgSurfaceElevated, null, UiTheme.TextPrimary, _isPortraitLayout ? 12f : 14f, "sort");
            UiBuilder.SetLayout(_sortModeBtn.GameObject, prefW: _isPortraitLayout ? 126f : 172f, flexW: 0f);

            _sortDirBtn = UiBuilder.CreateButton("SortDirBtn", row, "ASC", ToggleSortDirection, UiTheme.BgSurfaceElevated, null, UiTheme.AccentCyan, _isPortraitLayout ? 12f : 14f);
            UiBuilder.SetLayout(_sortDirBtn.GameObject, prefW: _isPortraitLayout ? 46f : 58f, flexW: 0f);

            _heightFilterBtn = UiBuilder.CreateButton("HeightFilterBtn", row, "Size: Any", CycleHeightFilter, UiTheme.BgSurfaceElevated, null, UiTheme.TextSecondary, _isPortraitLayout ? 12f : 14f);
            UiBuilder.SetLayout(_heightFilterBtn.GameObject, prefW: _isPortraitLayout ? 82f : 116f, flexW: 0f);

            _lockedFilterBtn = UiBuilder.CreateButton("LockedFilterBtn", row, "Lock: Off", ToggleLockedFilter, UiTheme.BgSurfaceElevated, null, UiTheme.TextSecondary, _isPortraitLayout ? 11f : 13f, "lock");
            UiBuilder.SetLayout(_lockedFilterBtn.GameObject, minW: _isPortraitLayout ? 98f : 120f, prefW: _isPortraitLayout ? 100f : 126f, flexW: 0f);

            if (_isPortraitLayout)
            {
                _quickEquipToggleBtn = UiBuilder.CreateButton("QuickEquipBtn", row, "1-CLK", ToggleQuickEquip, UiTheme.BgSurfaceElevated, null, UiTheme.TextPrimary, 11f, "bolt", UiTheme.PillSprite);
                UiBuilder.SetLayout(_quickEquipToggleBtn.GameObject, prefW: 72f, flexW: 0f);
                UpdateQuickEquipButtonVisual();
            }
        }

        [HideFromIl2Cpp]
        private void ToggleQuickEquip()
        {
            ModConfig.QuickEquipOnClick.Value = !ModConfig.QuickEquipOnClick.Value;
            ModConfig.Save();
            UpdateQuickEquipButtonVisual();
        }

        [HideFromIl2Cpp]
        private void BuildBreadcrumbBar(Transform parent)
        {
            var bar = UiBuilder.CreatePanel("BreadcrumbBar", parent, new Color(0.11f, 0.18f, 0.26f, 0.95f));
            _breadcrumbBar = bar.gameObject;
            UiBuilder.SetLayout(_breadcrumbBar, prefH: 34f, flexH: 0f);
            var hlg = _breadcrumbBar.AddComponent<HorizontalLayoutGroup>();
            hlg.padding = new RectOffset(8, 12, 4, 4);
            hlg.spacing = 10f;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = true;

            var backBtn = UiBuilder.CreateButton("BreadcrumbBack", bar.rectTransform, "BACK", () =>
            {
                _filter.SelectedPackBarcode = null;
                _filter.SelectedTag = null;
                RefreshQuery(resetPage: true);
            }, UiTheme.AccentCyanDim, null, UiTheme.TextPrimary, 13f, "left", UiTheme.PillSprite);
            UiBuilder.SetLayout(backBtn.GameObject, prefW: 92f, flexW: 0f);

            _breadcrumbLabel = UiBuilder.CreateText("BreadcrumbLabel", bar.rectTransform, "", 15f, UiTheme.TextPrimary, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            UiBuilder.SetLayout(_breadcrumbLabel.gameObject, flexW: 1f);

            _breadcrumbBar.SetActive(false);
        }

        [HideFromIl2Cpp]
        private void BuildLandscapeBody(Transform parent)
        {
            var body = UiBuilder.CreateRect("BodySplit", parent, _buttonColliderLayer);
            UiBuilder.SetLayout(body.gameObject, flexH: 1f);
            var hlg = body.gameObject.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = 10f;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = true;

            BuildGridAndPagination(body, flexW: 1f, flexH: -1f);
            BuildLandscapeDetailDrawer(body);
        }

        [HideFromIl2Cpp]
        private void BuildPortraitBody(Transform parent)
        {
            // Top ~72%: full-width 4x3 icon grid + pagination
            BuildGridAndPagination(parent, flexW: -1f, flexH: 1f);
            // Bottom ~265px: full-width Detail + BodyLog 6-slot dock!
            BuildPortraitDetailDock(parent);
        }

        [HideFromIl2Cpp]
        private void BuildGridAndPagination(Transform parent, float flexW, float flexH)
        {
            var pane = UiBuilder.CreateRect("GridPane", parent, _buttonColliderLayer);
            UiBuilder.SetLayout(pane.gameObject, flexW: flexW, flexH: flexH);
            var vlg = pane.gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.spacing = 8f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            var gridBg = UiBuilder.CreatePanel("GridContainer", pane, new Color(0.075f, 0.095f, 0.130f, 0.85f));
            _gridContainerRect = gridBg.rectTransform;
            UiBuilder.SetLayout(gridBg.gameObject, flexH: 1f);

            var grid = gridBg.gameObject.AddComponent<GridLayoutGroup>();
            _cardGridLayout = grid;
            grid.padding = new RectOffset(8, 8, 8, 8);
            grid.spacing = new Vector2(8f, 8f);
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            grid.constraintCount = 4;
            grid.cellSize = new Vector2(200f, 185f);
            grid.childAlignment = TextAnchor.UpperLeft;

            _cards.Clear();
            for (int i = 0; i < PageSize; i++)
                _cards.Add(CreateGridCard(gridBg.rectTransform, i));

            // Footer Pagination Bar (generous VR-friendly PREV / NEXT hit targets!)
            var footer = UiBuilder.CreatePanel("FooterBar", pane, UiTheme.BgHeader);
            UiBuilder.SetLayout(footer.gameObject, prefH: 56f, flexH: 0f);
            var fhlg = footer.gameObject.AddComponent<HorizontalLayoutGroup>();
            fhlg.padding = new RectOffset(8, 8, 5, 5);
            fhlg.spacing = 10f;
            fhlg.childControlWidth = true;
            fhlg.childControlHeight = true;
            fhlg.childForceExpandWidth = false;
            fhlg.childForceExpandHeight = true;

            float navBtnW = _isPortraitLayout ? 174f : 196f;
            _prevPageBtn = UiBuilder.CreateButton("PrevPageBtn", footer.rectTransform, "PREV PAGE", PrevPage, UiTheme.BgSurfaceElevated, null, UiTheme.TextPrimary, 17f, "left");
            UiBuilder.SetLayout(_prevPageBtn.GameObject, minW: navBtnW, prefW: navBtnW, flexW: 0f);

            _pageInfoText = UiBuilder.CreateText("PageInfo", footer.rectTransform, "Page 1 / 1", 15f, UiTheme.TextSecondary, TextAlignmentOptions.Center, FontStyles.Bold);
            UiBuilder.SetLayout(_pageInfoText.gameObject, flexW: 1f);

            _nextPageBtn = UiBuilder.CreateButton("NextPageBtn", footer.rectTransform, "NEXT PAGE", NextPage, UiTheme.BgSurfaceElevated, null, UiTheme.TextPrimary, 17f, "right");
            UiBuilder.SetLayout(_nextPageBtn.GameObject, minW: navBtnW, prefW: navBtnW, flexW: 0f);
        }

        [HideFromIl2Cpp]
        private GridCardSlot CreateGridCard(Transform parent, int slotIndex)
        {
            var cardImg = UiBuilder.CreatePanel($"Card_{slotIndex}", parent, UiTheme.BgSurface, UiTheme.RoundedRect, true);
            cardImg.gameObject.layer = _buttonColliderLayer;
            var btn = cardImg.gameObject.AddComponent<Button>();
            btn.targetGraphic = cardImg;
            UiBuilder.ApplyCrispButtonColors(btn);

            btn.onClick.AddListener((UnityEngine.Events.UnityAction)(() =>
            {
                UiAudioHaptics.PlayClick();
                try { UnityEngine.EventSystems.EventSystem.current?.SetSelectedGameObject(null); } catch { }
                OnGridCardClicked(slotIndex);
            }));

            var border = UiBuilder.CreatePanel("Border", cardImg.rectTransform, UiTheme.BorderSubtle, UiTheme.RoundedOutline, false);
            UiBuilder.Stretch(border.rectTransform);
            var cardHoverOutline = UiBuilder.CreateHoverOutline(cardImg.rectTransform);
            UiBuilder.AttachHoverEffects(cardImg.gameObject, cardHoverOutline);

            // Portrait area (top 70%) — RectMask2D clips wide 3:2 portraits cleanly at the slot border so T-pose arms never cut off mid-card!
            var thumbFrame = UiBuilder.CreatePanel("ThumbFrame", cardImg.rectTransform, UiTheme.BgInput, UiTheme.RoundedRect, false);
            thumbFrame.gameObject.AddComponent<RectMask2D>();
            var thumbRt = thumbFrame.rectTransform;
            thumbRt.anchorMin = new Vector2(0f, 0.28f);
            thumbRt.anchorMax = new Vector2(1f, 1f);
            thumbRt.offsetMin = new Vector2(5f, 2f);
            thumbRt.offsetMax = new Vector2(-5f, -5f);

            var monoBg = UiBuilder.CreatePanel("Monogram", thumbRt, UiTheme.AccentCyanDim, UiTheme.RoundedRect, false);
            UiBuilder.Stretch(monoBg.rectTransform);
            var monoTxt = UiBuilder.CreateText("Initials", monoBg.rectTransform, "AV", 34f, new Color(1f, 1f, 1f, 0.92f), TextAlignmentOptions.Center, FontStyles.Bold);
            UiBuilder.Stretch(monoTxt.rectTransform);

            var portraitRt = UiBuilder.CreateRect("Portrait", thumbRt, _buttonColliderLayer);
            UiBuilder.Stretch(portraitRt, 0f, 0f, 0f, 0f);
            var portraitImg = portraitRt.gameObject.AddComponent<Image>();
            portraitImg.preserveAspect = false;
            portraitImg.raycastTarget = false;
            var portraitAspect = portraitRt.gameObject.AddComponent<AspectRatioFitter>();
            portraitAspect.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            portraitAspect.aspectRatio = 1.5f;
            portraitImg.gameObject.SetActive(false);

            // Top-left BodyLog slot badge (S1..S6)
            var slotBg = UiBuilder.CreatePanel("SlotBadge", thumbRt, UiTheme.AccentAmber, UiTheme.PillSprite, false);
            slotBg.rectTransform.anchorMin = new Vector2(0f, 1f);
            slotBg.rectTransform.anchorMax = new Vector2(0f, 1f);
            slotBg.rectTransform.pivot = new Vector2(0f, 1f);
            slotBg.rectTransform.anchoredPosition = new Vector2(4f, -4f);
            slotBg.rectTransform.sizeDelta = new Vector2(34f, 20f);
            var slotTxt = UiBuilder.CreateText("SlotTxt", slotBg.rectTransform, "S1", 11f, Color.black, TextAlignmentOptions.Center, FontStyles.Bold);
            UiBuilder.Stretch(slotTxt.rectTransform);
            slotBg.gameObject.SetActive(false);

            // Top-right Favorite Star badge
            var favBg = UiBuilder.CreatePanel("FavBadge", thumbRt, new Color(0.05f, 0.07f, 0.10f, 0.80f), UiTheme.CircleSprite, false);
            favBg.rectTransform.anchorMin = new Vector2(1f, 1f);
            favBg.rectTransform.anchorMax = new Vector2(1f, 1f);
            favBg.rectTransform.pivot = new Vector2(1f, 1f);
            favBg.rectTransform.anchoredPosition = new Vector2(-4f, -4f);
            favBg.rectTransform.sizeDelta = new Vector2(22f, 22f);
            var favStar = UiBuilder.CreateIcon("Star", favBg.rectTransform, "star_filled", UiTheme.AccentGold, 14f);
            favStar.rectTransform.anchorMin = favStar.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            favBg.gameObject.SetActive(false);

            // Lock badge
            var lockBg = UiBuilder.CreatePanel("LockBadge", thumbRt, new Color(0.55f, 0.14f, 0.14f, 0.9f), UiTheme.CircleSprite, false);
            lockBg.rectTransform.anchorMin = new Vector2(1f, 0f);
            lockBg.rectTransform.anchorMax = new Vector2(1f, 0f);
            lockBg.rectTransform.pivot = new Vector2(1f, 0f);
            lockBg.rectTransform.anchoredPosition = new Vector2(-4f, 4f);
            lockBg.rectTransform.sizeDelta = new Vector2(22f, 22f);
            var lockIc = UiBuilder.CreateIcon("LockIc", lockBg.rectTransform, "lock", Color.white, 13f);
            lockIc.rectTransform.anchorMin = lockIc.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            lockBg.gameObject.SetActive(false);

            // Active equipped green dot
            var eqDot = UiBuilder.CreatePanel("EquippedDot", thumbRt, UiTheme.AccentGreen, UiTheme.CircleSprite, false);
            eqDot.rectTransform.anchorMin = new Vector2(0f, 0f);
            eqDot.rectTransform.anchorMax = new Vector2(0f, 0f);
            eqDot.rectTransform.pivot = new Vector2(0f, 0f);
            eqDot.rectTransform.anchoredPosition = new Vector2(5f, 5f);
            eqDot.rectTransform.sizeDelta = new Vector2(13f, 13f);
            eqDot.gameObject.SetActive(false);

            // Bottom label block
            var titleTxt = UiBuilder.CreateText("Title", cardImg.rectTransform, "", _isPortraitLayout ? 15f : 17f, UiTheme.TextPrimary, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            titleTxt.rectTransform.anchorMin = new Vector2(0f, 0.13f);
            titleTxt.rectTransform.anchorMax = new Vector2(1f, 0.28f);
            titleTxt.rectTransform.offsetMin = new Vector2(7f, 0f);
            titleTxt.rectTransform.offsetMax = new Vector2(-7f, 0f);

            var subTxt = UiBuilder.CreateText("Sub", cardImg.rectTransform, "", _isPortraitLayout ? 12f : 13f, UiTheme.TextSecondary, TextAlignmentOptions.MidlineLeft, FontStyles.Normal);
            subTxt.rectTransform.anchorMin = new Vector2(0f, 0.01f);
            subTxt.rectTransform.anchorMax = new Vector2(1f, 0.14f);
            subTxt.rectTransform.offsetMin = new Vector2(7f, 0f);
            subTxt.rectTransform.offsetMax = new Vector2(-7f, 0f);

            return new GridCardSlot
            {
                Root = cardImg.gameObject,
                Button = btn,
                CardBg = cardImg,
                BorderImg = border,
                PortraitImg = portraitImg,
                PortraitAspect = portraitAspect,
                MonogramRoot = monoBg.gameObject,
                MonogramBg = monoBg,
                MonogramText = monoTxt,
                TitleText = titleTxt,
                SubText = subTxt,
                FavBadge = favBg.gameObject,
                LockBadge = lockBg.gameObject,
                SlotBadge = slotBg.gameObject,
                SlotBadgeText = slotTxt,
                EquippedDot = eqDot.gameObject
            };
        }

        [HideFromIl2Cpp]
        private void BuildLandscapeDetailDrawer(Transform parent)
        {
            var drawer = UiBuilder.CreatePanel("DetailDrawer", parent, UiTheme.BgHeader);
            _drawerLayoutElement = UiBuilder.SetLayout(drawer.gameObject, prefW: 360f, flexW: 0f);

            var vlg = drawer.gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(12, 12, 10, 10);
            vlg.spacing = 6f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            BuildDetailPortraitBox(drawer.rectTransform, prefW: -1f, prefH: 165f);
            BuildDetailMetaAndStats(drawer.rectTransform);
            BuildDetailActionRow(drawer.rectTransform);
            BuildBodyLogSection(drawer.rectTransform, cellW: 162f, cellH: 42f);
        }

        [HideFromIl2Cpp]
        private void BuildPortraitDetailDock(Transform parent)
        {
            var dock = UiBuilder.CreatePanel("DetailDock", parent, UiTheme.BgHeader);
            UiBuilder.SetLayout(dock.gameObject, prefH: 272f, flexH: 0f);

            var hlg = dock.gameObject.AddComponent<HorizontalLayoutGroup>();
            hlg.padding = new RectOffset(10, 10, 10, 10);
            hlg.spacing = 10f;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = true;

            // Column 1: Portrait preview (180px wide)
            BuildDetailPortraitBox(dock.rectTransform, prefW: 175f, prefH: -1f);

            // Column 2: Info, compact slim stat bars, Equip & Fav (flexW = 1)
            var midCol = UiBuilder.CreateRect("MidDetailCol", dock.rectTransform, _buttonColliderLayer);
            UiBuilder.SetLayout(midCol.gameObject, flexW: 1f);
            var midVlg = midCol.gameObject.AddComponent<VerticalLayoutGroup>();
            midVlg.spacing = 5f;
            midVlg.childControlWidth = true;
            midVlg.childControlHeight = true;
            midVlg.childForceExpandWidth = true;
            midVlg.childForceExpandHeight = false;
            BuildDetailMetaAndStats(midCol);
            BuildDetailActionRow(midCol);

            // Column 3: 6 BodyLog Quick-Slots (286px wide)
            var blCol = UiBuilder.CreateRect("BodyLogCol", dock.rectTransform, _buttonColliderLayer);
            UiBuilder.SetLayout(blCol.gameObject, prefW: 286f, flexW: 0f);
            var blVlg = blCol.gameObject.AddComponent<VerticalLayoutGroup>();
            blVlg.spacing = 6f;
            blVlg.childControlWidth = true;
            blVlg.childControlHeight = true;
            blVlg.childForceExpandWidth = true;
            blVlg.childForceExpandHeight = false;
            BuildBodyLogSection(blCol, cellW: 140f, cellH: 64f);
        }

        [HideFromIl2Cpp]
        private void BuildDetailPortraitBox(Transform parent, float prefW, float prefH)
        {
            var previewBox = UiBuilder.CreatePanel("DetailPreviewBox", parent, UiTheme.BgInput);
            previewBox.gameObject.AddComponent<RectMask2D>();
            UiBuilder.SetLayout(previewBox.gameObject, prefW: prefW, prefH: prefH);

            var dMonoBg = UiBuilder.CreatePanel("DetailMonogram", previewBox.rectTransform, UiTheme.AccentCyanDim);
            UiBuilder.Stretch(dMonoBg.rectTransform, 6f, 6f, 6f, 6f);
            _detailMonogramRoot = dMonoBg.gameObject;
            _detailMonogramBg = dMonoBg;
            _detailMonogramText = UiBuilder.CreateText("DetailInitials", dMonoBg.rectTransform, "AV", 52f, Color.white, TextAlignmentOptions.Center, FontStyles.Bold);
            UiBuilder.Stretch(_detailMonogramText.rectTransform);

            var dPortRt = UiBuilder.CreateRect("DetailPortrait", previewBox.rectTransform, _buttonColliderLayer);
            UiBuilder.Stretch(dPortRt, 2f, 2f, 2f, 2f);
            _detailPortrait = dPortRt.gameObject.AddComponent<Image>();
            _detailPortrait.preserveAspect = true;
            _detailPortrait.raycastTarget = false;
            _detailPortrait.gameObject.SetActive(false);

            _resnapBtn = UiBuilder.CreateButton("ResnapBtn", previewBox.rectTransform, null, () =>
            {
                if (_selectedAvatar != null)
                {
                    if (_resnapBtn.Icon != null) _resnapBtn.Icon.color = UiTheme.AccentGold;
                    PortraitStudioBehaviour.Instance.EnqueueIfNeeded(_selectedAvatar, forceRebake: true);
                }
            }, new Color(0.08f, 0.12f, 0.18f, 0.85f), null, UiTheme.AccentCyan, 14f, "camera");
            _resnapBtn.Rect.anchorMin = new Vector2(1f, 0f);
            _resnapBtn.Rect.anchorMax = new Vector2(1f, 0f);
            _resnapBtn.Rect.pivot = new Vector2(1f, 0f);
            _resnapBtn.Rect.anchoredPosition = new Vector2(-6f, 6f);
            _resnapBtn.Rect.sizeDelta = new Vector2(32f, 32f);
        }

        [HideFromIl2Cpp]
        private void BuildDetailMetaAndStats(Transform parent)
        {
            _detailTitle = UiBuilder.CreateText("DetailTitle", parent, "Select an Avatar", 19f, UiTheme.TextPrimary, TextAlignmentOptions.MidlineLeft, FontStyles.Bold, true, 13f);
            UiBuilder.SetLayout(_detailTitle.gameObject, prefH: 26f, flexH: 0f);

            _detailMeta = UiBuilder.CreateText("DetailMeta", parent, "Pack: -   |   By: -", 13f, UiTheme.TextSecondary, TextAlignmentOptions.MidlineLeft);
            UiBuilder.SetLayout(_detailMeta.gameObject, prefH: 18f, flexH: 0f);

            _detailTags = UiBuilder.CreateText("DetailTags", parent, "", 12f, UiTheme.TextMuted, TextAlignmentOptions.MidlineLeft);
            UiBuilder.SetLayout(_detailTags.gameObject, prefH: 16f, flexH: 0f);

            var statsCard = UiBuilder.CreatePanel("StatsCard", parent, UiTheme.BgSurface);
            UiBuilder.SetLayout(statsCard.gameObject, minH: 112f, prefH: 112f, flexH: 0f);
            var svlg = statsCard.gameObject.AddComponent<VerticalLayoutGroup>();
            svlg.padding = new RectOffset(8, 8, 5, 5);
            svlg.spacing = 4f;
            svlg.childControlWidth = true;
            svlg.childControlHeight = true;
            svlg.childForceExpandWidth = true;
            svlg.childForceExpandHeight = false;

            _detailStatsSummary = UiBuilder.CreateText("StatsSummary", statsCard.rectTransform, "Stats load on select/equip", 12f, UiTheme.TextSecondary, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            _detailStatsSummary.overflowMode = TextOverflowModes.Overflow;
            UiBuilder.SetLayout(_detailStatsSummary.gameObject, minH: 17f, prefH: 17f, flexH: 0f);
            _barStr = CreateStatBarRow(statsCard.rectTransform, "STR", UiTheme.AccentAmber, out _valStr);
            _barSpd = CreateStatBarRow(statsCard.rectTransform, "SPD", UiTheme.AccentCyan, out _valSpd);
            _barAgi = CreateStatBarRow(statsCard.rectTransform, "AGI", UiTheme.AccentGreen, out _valAgi);
            _barVit = CreateStatBarRow(statsCard.rectTransform, "VIT", UiTheme.AccentGold, out _valVit);
        }

        [HideFromIl2Cpp]
        private void BuildDetailActionRow(Transform parent)
        {
            var actionRow = UiBuilder.CreateRect("ActionRow", parent, _buttonColliderLayer);
            UiBuilder.SetLayout(actionRow.gameObject, minH: 44f, prefH: 44f, flexH: 0f);
            var ahlg = actionRow.gameObject.AddComponent<HorizontalLayoutGroup>();
            ahlg.spacing = 8f;
            ahlg.childControlWidth = true;
            ahlg.childControlHeight = true;
            ahlg.childForceExpandWidth = false;
            ahlg.childForceExpandHeight = true;

            _equipBtn = UiBuilder.CreateButton("EquipBtn", actionRow, "EQUIP AVATAR", () =>
            {
                if (_selectedAvatar != null)
                    EquipAvatar(_selectedAvatar);
            }, UiTheme.AccentGreen, UiTheme.AccentGreenHover, Color.black, 15f, playConfirmSound: true);
            UiBuilder.SetLayout(_equipBtn.GameObject, minW: 150f, prefW: 200f, flexW: 1f);

            _favBtn = UiBuilder.CreateButton("FavBtn", actionRow, "FAV", () =>
            {
                if (_selectedAvatar == null) return;
                AvatarUserDataStore.ToggleFavorite(_selectedAvatar.Barcode);
                UpdateDetailDrawer();
                RefreshPageCards();
            }, UiTheme.BgSurfaceElevated, null, UiTheme.AccentGold, 14f, "star_outline");
            UiBuilder.SetLayout(_favBtn.GameObject, minW: 86f, prefW: 92f, flexW: 0f);
        }

        [HideFromIl2Cpp]
        private void BuildBodyLogSection(Transform parent, float cellW, float cellH)
        {
            var blHeader = UiBuilder.CreateRect("BodyLogHeader", parent, _buttonColliderLayer);
            UiBuilder.SetLayout(blHeader.gameObject, prefH: 20f, flexH: 0f);
            _bodyLogStatusText = UiBuilder.CreateText("BodyLogStatus", blHeader, "BODYLOG SLOTS (Click 1-6)", 12f, UiTheme.AccentAmber, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            UiBuilder.Stretch(_bodyLogStatusText.rectTransform);

            var blGridObj = UiBuilder.CreateRect("BodyLogGrid", parent, _buttonColliderLayer);
            UiBuilder.SetLayout(blGridObj.gameObject, flexH: 1f);
            var blGrid = blGridObj.gameObject.AddComponent<GridLayoutGroup>();
            _bodyLogGridLayout = blGrid;
            blGrid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            blGrid.constraintCount = 2;
            blGrid.spacing = new Vector2(6f, 6f);
            blGrid.cellSize = new Vector2(cellW, cellH);

            for (int s = 0; s < BodyLogService.SlotCount; s++)
            {
                int slotIdx = s;
                var h = UiBuilder.CreateButton($"BodyLogSlot_{slotIdx + 1}", blGridObj, null, () => AssignSelectedToBodyLog(slotIdx), UiTheme.BgSurface, null, UiTheme.TextPrimary, 12f, playConfirmSound: true);

                var shlg = h.GameObject.AddComponent<HorizontalLayoutGroup>();
                shlg.padding = new RectOffset(5, 5, 4, 4);
                shlg.spacing = 5f;
                shlg.childAlignment = TextAnchor.MiddleLeft;
                shlg.childControlWidth = false;
                shlg.childControlHeight = false;

                var numBadge = UiBuilder.CreatePanel("NumBadge", h.Rect, UiTheme.AccentAmber, UiTheme.PillSprite, false);
                numBadge.rectTransform.sizeDelta = new Vector2(22f, 22f);
                var numTxt = UiBuilder.CreateText("Num", numBadge.rectTransform, (slotIdx + 1).ToString(), 12f, Color.black, TextAlignmentOptions.Center, FontStyles.Bold);
                UiBuilder.Stretch(numTxt.rectTransform);

                var miniMaskRt = UiBuilder.CreateRect("MiniIconMask", h.Rect, _buttonColliderLayer);
                miniMaskRt.sizeDelta = new Vector2(28f, 28f);
                miniMaskRt.gameObject.AddComponent<RectMask2D>();

                var miniRt = UiBuilder.CreateRect("MiniIcon", miniMaskRt, _buttonColliderLayer);
                UiBuilder.Stretch(miniRt);
                var miniImg = miniRt.gameObject.AddComponent<Image>();
                miniImg.preserveAspect = false;
                miniImg.raycastTarget = false;
                miniImg.color = new Color(1f, 1f, 1f, 0.2f);
                var miniAspect = miniRt.gameObject.AddComponent<AspectRatioFitter>();
                miniAspect.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
                miniAspect.aspectRatio = 1.5f;

                var nameTxt = UiBuilder.CreateText("SlotName", h.Rect, "Empty", 11f, UiTheme.TextPrimary, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
                nameTxt.rectTransform.sizeDelta = new Vector2(Math.Max(68f, cellW - 68f), 32f);

                _bodyLogSlotButtons[slotIdx] = new BodyLogSlotButton
                {
                    Handle = h,
                    MiniIcon = miniImg,
                    MiniAspect = miniAspect,
                    SlotNumText = numTxt,
                    NameText = nameTxt
                };
            }
        }

        [HideFromIl2Cpp]
        private Image CreateStatBarRow(Transform parent, string label, Color fillColor, out TextMeshProUGUI valueText)
        {
            var row = UiBuilder.CreateRect($"Stat_{label}", parent, _buttonColliderLayer);
            UiBuilder.SetLayout(row.gameObject, minH: 18f, prefH: 18f, flexH: 0f);
            var hlg = row.gameObject.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = 6f;
            hlg.childAlignment = TextAnchor.MiddleLeft;
            hlg.childControlWidth = true;
            hlg.childControlHeight = false;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = false;

            var lbl = UiBuilder.CreateText("Lbl", row, label, 11f, UiTheme.TextSecondary, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            lbl.overflowMode = TextOverflowModes.Overflow;
            lbl.rectTransform.sizeDelta = new Vector2(36f, 18f);
            UiBuilder.SetLayout(lbl.gameObject, minW: 36f, prefW: 36f, flexW: 0f, minH: 18f, prefH: 18f, flexH: 0f);

            var track = UiBuilder.CreatePanel("Track", row, UiTheme.BgInput, UiTheme.PillSprite, false);
            track.pixelsPerUnitMultiplier = 4.5f;
            track.rectTransform.sizeDelta = new Vector2(100f, 9f);
            UiBuilder.SetLayout(track.gameObject, minW: 40f, flexW: 1f, minH: 9f, prefH: 9f, flexH: 0f);

            var fill = UiBuilder.CreatePanel("Fill", track.rectTransform, fillColor, UiTheme.PillSprite, false);
            fill.pixelsPerUnitMultiplier = 4.5f;
            fill.rectTransform.anchorMin = new Vector2(0f, 0f);
            fill.rectTransform.anchorMax = new Vector2(0f, 1f);
            fill.rectTransform.offsetMin = Vector2.zero;
            fill.rectTransform.offsetMax = Vector2.zero;

            valueText = UiBuilder.CreateText("Val", row, "-", 11f, UiTheme.TextPrimary, TextAlignmentOptions.MidlineRight, FontStyles.Bold);
            valueText.overflowMode = TextOverflowModes.Overflow;
            valueText.rectTransform.sizeDelta = new Vector2(34f, 18f);
            UiBuilder.SetLayout(valueText.gameObject, minW: 34f, prefW: 34f, flexW: 0f, minH: 18f, prefH: 18f, flexH: 0f);
            return fill;
        }

        [HideFromIl2Cpp]
        private void BuildSettingsOverlay(Transform parent)
        {
            var backdrop = UiBuilder.CreatePanel("SettingsOverlay", parent, UiTheme.BgOverlay, UiTheme.RoundedRect, true);
            _settingsOverlay = backdrop.gameObject;
            UiBuilder.Stretch(backdrop.rectTransform);
            backdrop.rectTransform.localPosition = new Vector3(0f, 0f, -0.5f);

            var modal = UiBuilder.CreatePanel("SettingsModal", backdrop.rectTransform, UiTheme.BgHeader, UiTheme.RoundedRect, true);
            modal.rectTransform.anchorMin = _isPortraitLayout ? new Vector2(0.08f, 0.22f) : new Vector2(0.14f, 0.08f);
            modal.rectTransform.anchorMax = _isPortraitLayout ? new Vector2(0.92f, 0.78f) : new Vector2(0.86f, 0.92f);
            modal.rectTransform.offsetMin = Vector2.zero;
            modal.rectTransform.offsetMax = Vector2.zero;

            var border = UiBuilder.CreatePanel("Border", modal.rectTransform, UiTheme.BorderAccent, UiTheme.RoundedOutline, false);
            var borderLe = border.gameObject.AddComponent<LayoutElement>();
            borderLe.ignoreLayout = true;
            UiBuilder.Stretch(border.rectTransform);

            var vlg = modal.gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(20, 20, 14, 14);
            vlg.spacing = 9f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            var title = UiBuilder.CreateText("Title", modal.rectTransform, "AVATAR MENU SETTINGS & ICON BAKER", 19f, UiTheme.TextPrimary, TextAlignmentOptions.Center, FontStyles.Bold);
            UiBuilder.SetLayout(title.gameObject, prefH: 34f, flexH: 0f);

            _settingsIconModeBtn = UiBuilder.CreateButton("IconModeBtn", modal.rectTransform, "ICON MODE: FULL 3D PORTRAITS", () =>
            {
                int next = ((int)ModConfig.CurrentIconMode + 1) % 3;
                ModConfig.CurrentIconMode = (IconRenderMode)next;
                UpdateSettingsOverlayVisuals();
                RefreshPageCards();
            }, UiTheme.BgSurfaceElevated, null, UiTheme.TextPrimary, 15f);
            UiBuilder.SetLayout(_settingsIconModeBtn.GameObject, prefH: 48f, flexH: 0f);

            _settingsBakeBtn = UiBuilder.CreateButton("BakeAllBtn", modal.rectTransform, "BAKE ALL AVATAR ICONS + STATS", () =>
            {
                var studio = PortraitStudioBehaviour.Instance;
                if (studio.IsBatchRunning) studio.CancelBatchBake();
                else studio.StartBatchBakeAll(forceRebake: false);
                UpdateSettingsOverlayVisuals();
            }, UiTheme.AccentCyanDim, null, UiTheme.TextPrimary, 15f, "camera");
            UiBuilder.SetLayout(_settingsBakeBtn.GameObject, prefH: 48f, flexH: 0f);

            _settingsBakeStatus = UiBuilder.CreateText("BakeStatus", modal.rectTransform, "", 14f, UiTheme.TextSecondary, TextAlignmentOptions.Center);
            UiBuilder.SetLayout(_settingsBakeStatus.gameObject, prefH: 24f, flexH: 0f);

            var progTrack = UiBuilder.CreatePanel("ProgTrack", modal.rectTransform, UiTheme.BgInput, UiTheme.PillSprite, false);
            progTrack.pixelsPerUnitMultiplier = 3.5f;
            UiBuilder.SetLayout(progTrack.gameObject, prefH: 12f, flexH: 0f);
            _settingsBakeFill = UiBuilder.CreatePanel("ProgFill", progTrack.rectTransform, UiTheme.AccentCyan, UiTheme.PillSprite, false);
            _settingsBakeFill.pixelsPerUnitMultiplier = 3.5f;
            _settingsBakeFill.rectTransform.anchorMin = Vector2.zero;
            _settingsBakeFill.rectTransform.anchorMax = new Vector2(0f, 1f);
            _settingsBakeFill.rectTransform.offsetMin = Vector2.zero;
            _settingsBakeFill.rectTransform.offsetMax = Vector2.zero;

            var rebakeHdBtn = UiBuilder.CreateButton("RebakeHdBtn", modal.rectTransform, "RE-BAKE ALL ICONS IN HD (LOD 0)", () =>
            {
                var studio = PortraitStudioBehaviour.Instance;
                studio.StartBatchBakeAll(forceRebake: true);
                UpdateSettingsOverlayVisuals();
            }, UiTheme.BgSurfaceElevated, null, UiTheme.AccentCyan, 14f, "camera");
            UiBuilder.SetLayout(rebakeHdBtn.GameObject, prefH: 44f, flexH: 0f);

            var clearCacheBtn = UiBuilder.CreateButton("ClearCacheBtn", modal.rectTransform, "CLEAR ICON DISK CACHE", () =>
            {
                AvatarIconService.ClearDiskCache();
                ModConfig.HasDismissedFirstBakePrompt.Value = false;
                ModConfig.Save();
                UpdateSettingsOverlayVisuals();
                RefreshPageCards();
            }, new Color(0.36f, 0.16f, 0.16f, 1f), null, UiTheme.TextPrimary, 15f);
            UiBuilder.SetLayout(clearCacheBtn.GameObject, prefH: 44f, flexH: 0f);

            var rebuildIdxBtn = UiBuilder.CreateButton("RebuildIndexBtn", modal.rectTransform, "RESCAN AVATAR WAREHOUSE", () =>
            {
                AvatarCatalogService.RebuildIndex();
                RefreshQuery(resetPage: true);
                UpdateSettingsOverlayVisuals();
            }, UiTheme.BgSurfaceElevated, null, UiTheme.TextPrimary, 15f);
            UiBuilder.SetLayout(rebuildIdxBtn.GameObject, prefH: 44f, flexH: 0f);

            var vanillaBtn = UiBuilder.CreateButton("VanillaFallbackBtn", modal.rectTransform, "SWITCH TO CLASSIC VANILLA UI", () =>
            {
                if (_panelView.isBodyMall) ModConfig.EnableBodyMallOverhaul.Value = false;
                else ModConfig.EnableAvatarOverhaul.Value = false;
                ModConfig.Save();
                _settingsOverlay.SetActive(false);
                SetOverhaulVisible(false);
            }, UiTheme.BgSurface, null, UiTheme.AccentAmber, 14f);
            UiBuilder.SetLayout(vanillaBtn.GameObject, prefH: 42f, flexH: 0f);

            var closeBtn = UiBuilder.CreateButton("CloseSettingsBtn", modal.rectTransform, "CLOSE", () =>
            {
                _settingsOverlay.SetActive(false);
                _collidersDirty = true;
            }, UiTheme.AccentCyan, null, Color.black, 16f);
            UiBuilder.SetLayout(closeBtn.GameObject, prefH: 46f, flexH: 0f);

            _settingsOverlay.SetActive(false);
        }

        [HideFromIl2Cpp]
        private void BuildFirstBakePromptOverlay(Transform parent)
        {
            var backdrop = UiBuilder.CreatePanel("FirstBakePromptOverlay", parent, UiTheme.BgOverlay, UiTheme.RoundedRect, true);
            _firstBakePromptOverlay = backdrop.gameObject;
            UiBuilder.Stretch(backdrop.rectTransform);
            backdrop.rectTransform.localPosition = new Vector3(0f, 0f, -0.5f);

            var modal = UiBuilder.CreatePanel("FirstBakePromptModal", backdrop.rectTransform, UiTheme.BgHeader, UiTheme.RoundedRect, true);
            modal.rectTransform.anchorMin = _isPortraitLayout ? new Vector2(0.08f, 0.34f) : new Vector2(0.18f, 0.24f);
            modal.rectTransform.anchorMax = _isPortraitLayout ? new Vector2(0.92f, 0.66f) : new Vector2(0.82f, 0.76f);
            modal.rectTransform.offsetMin = Vector2.zero;
            modal.rectTransform.offsetMax = Vector2.zero;

            var border = UiBuilder.CreatePanel("Border", modal.rectTransform, UiTheme.BorderAccent, UiTheme.RoundedOutline, false);
            var borderLe = border.gameObject.AddComponent<LayoutElement>();
            borderLe.ignoreLayout = true;
            UiBuilder.Stretch(border.rectTransform);

            var vlg = modal.gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(26, 26, 20, 20);
            vlg.spacing = 12f;
            vlg.childAlignment = TextAnchor.MiddleCenter;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            var title = UiBuilder.CreateText("PromptTitle", modal.rectTransform, "GENERATE ALL AVATAR PORTRAITS?", 20f, UiTheme.AccentCyan, TextAlignmentOptions.Center, FontStyles.Bold);
            UiBuilder.SetLayout(title.gameObject, prefH: 34f, flexH: 0f);

            _firstBakePromptBody = UiBuilder.CreateText("PromptBody", modal.rectTransform,
                "No cached 3D avatar icons found yet.\nWould you like to bake all HD portraits & stats now?",
                15f, UiTheme.TextPrimary, TextAlignmentOptions.Center, FontStyles.Normal);
            _firstBakePromptBody.enableWordWrapping = true;
            _firstBakePromptBody.overflowMode = TextOverflowModes.Overflow;
            UiBuilder.SetLayout(_firstBakePromptBody.gameObject, minH: 64f, prefH: 76f, flexH: 0f);

            var bakeNowBtn = UiBuilder.CreateButton("BakeNowBtn", modal.rectTransform, "BAKE ALL ICONS NOW", () =>
            {
                ModConfig.HasDismissedFirstBakePrompt.Value = true;
                ModConfig.Save();
                _firstBakePromptOverlay.SetActive(false);
                PortraitStudioBehaviour.Instance.StartBatchBakeAll(forceRebake: false);
                _collidersDirty = true;
            }, UiTheme.AccentGreen, null, Color.black, 17f, "camera", playConfirmSound: true);
            UiBuilder.SetLayout(bakeNowBtn.GameObject, prefH: 54f, flexH: 0f);

            var laterBtn = UiBuilder.CreateButton("BakeLaterBtn", modal.rectTransform, "NOT NOW (AUTO-BAKE AS I BROWSE)", () =>
            {
                ModConfig.HasDismissedFirstBakePrompt.Value = true;
                ModConfig.Save();
                _firstBakePromptOverlay.SetActive(false);
                RefreshPageCards();
                _collidersDirty = true;
            }, UiTheme.BgSurfaceElevated, null, UiTheme.TextPrimary, 15f);
            UiBuilder.SetLayout(laterBtn.GameObject, prefH: 46f, flexH: 0f);

            _firstBakePromptOverlay.SetActive(false);
        }

        [HideFromIl2Cpp]
        private void MaybeShowFirstBakePrompt()
        {
            if (_firstBakePromptOverlay == null) return;
            if (ModConfig.HasDismissedFirstBakePrompt.Value) return;
            if (ModConfig.CurrentIconMode == IconRenderMode.MonogramOnly) return;
            if (PortraitStudioBehaviour.Instance.IsBatchRunning) return;

            int total = AvatarCatalogService.AllAvatars.Count;
            if (total <= 0) return;
            if (AvatarIconService.GetCachedDiskIconCount() > 0) return;

            int estSec = Math.Max(5, (total + 8) / 9);
            if (_firstBakePromptBody != null)
            {
                _firstBakePromptBody.text =
                    $"You have {total} avatars with no cached 3D icons yet.\n" +
                    $"Bake all HD portraits & stats now? (~{estSec}s in the background, you can keep browsing)";
            }

            _firstBakePromptOverlay.transform.SetAsLastSibling();
            var rt = _firstBakePromptOverlay.GetComponent<RectTransform>();
            if (rt != null)
            {
                var lp = rt.localPosition;
                rt.localPosition = new Vector3(lp.x, lp.y, -0.5f);
            }
            _firstBakePromptOverlay.SetActive(true);
            _collidersDirty = true;
        }

        [HideFromIl2Cpp]
        private void UpdateResponsiveChildSizes()
        {
            if (!_isPortraitLayout && _drawerLayoutElement != null)
            {
                float drawerW = Math.Clamp(_layoutWidth * 0.285f, 340f, 440f);
                _drawerLayoutElement.preferredWidth = drawerW;
                if (_bodyLogGridLayout != null)
                {
                    float slotW = (drawerW - 24f - 6f) * 0.5f;
                    _bodyLogGridLayout.cellSize = new Vector2(Math.Max(130f, slotW), 42f);
                }
            }

            if (_cardGridLayout != null && _gridContainerRect != null)
            {
                float gw = _gridContainerRect.rect.width;
                float gh = _gridContainerRect.rect.height;
                if (gw > 100f && gh > 100f)
                {
                    int cols = 4;
                    int rows = 3;
                    float padX = _cardGridLayout.padding.left + _cardGridLayout.padding.right;
                    float padY = _cardGridLayout.padding.top + _cardGridLayout.padding.bottom;
                    float cellW = (gw - padX - _cardGridLayout.spacing.x * (cols - 1)) / cols;
                    float cellH = (gh - padY - _cardGridLayout.spacing.y * (rows - 1)) / rows;
                    _cardGridLayout.cellSize = new Vector2(Math.Max(120f, cellW), Math.Max(120f, cellH));
                }
            }
        }

        [HideFromIl2Cpp]
        private void SyncAllButtonColliders()
        {
            if (_overhaulRoot == null || !_overhaulRoot.activeInHierarchy) return;

            try
            {
                Canvas.ForceUpdateCanvases();
                var rootRt = _overhaulRoot.GetComponent<RectTransform>();
                if (rootRt != null)
                {
                    LayoutRebuilder.ForceRebuildLayoutImmediate(rootRt);
                    UpdateResponsiveChildSizes();
                    Canvas.ForceUpdateCanvases();
                    LayoutRebuilder.ForceRebuildLayoutImmediate(rootRt);
                }

                bool kbOpen = _keyboard != null && _keyboard.IsOpen;
                bool settingsOpen = _settingsOverlay != null && _settingsOverlay.activeSelf;
                bool promptOpen = _firstBakePromptOverlay != null && _firstBakePromptOverlay.activeSelf;
                bool anyOverlay = kbOpen || settingsOpen || promptOpen;

                var buttons = _overhaulRoot.GetComponentsInChildren<Button>(true);
                if (buttons == null) return;

                for (int i = 0; i < buttons.Length; i++)
                {
                    var btn = buttons[i];
                    if (btn == null) continue;
                    var go = btn.gameObject;
                    if (_missClickCatcherCollider != null && go == _missClickCatcherCollider.gameObject)
                    {
                        _missClickCatcherCollider.size = new Vector3(_layoutWidth, _layoutHeight, 4f);
                        _missClickCatcherCollider.enabled = ModConfig.KeepPopUpOpenOnMissClick.Value && !anyOverlay;
                        continue;
                    }
                    go.layer = _buttonColliderLayer;

                    var rt = go.GetComponent<RectTransform>();
                    if (rt == null) continue;

                    var col = go.GetComponent<BoxCollider>();
                    if (col == null)
                        col = go.AddComponent<BoxCollider>();

                    col.isTrigger = true;
                    Rect r = rt.rect;
                    col.center = new Vector3(r.center.x, r.center.y, 0f);
                    col.size = new Vector3(Math.Max(4f, r.width), Math.Max(4f, r.height), 8f);

                    // CRITICAL: While Keyboard or Settings overlay is open, disable colliders on underlying buttons
                    // so VRPhysicsRaycaster NEVER hits hidden cards/buttons behind the overlay!
                    if (anyOverlay)
                    {
                        bool inActiveOverlay = (kbOpen && _keyboard.Root != null && go.transform.IsChildOf(_keyboard.Root.transform))
                                            || (settingsOpen && _settingsOverlay != null && go.transform.IsChildOf(_settingsOverlay.transform))
                                            || (promptOpen && _firstBakePromptOverlay != null && go.transform.IsChildOf(_firstBakePromptOverlay.transform));
                        col.enabled = inActiveOverlay;
                    }
                    else
                    {
                        col.enabled = true;
                    }
                }
            }
            catch (Exception ex)
            {
                MelonLogger.Warning($"[BoneGuiOverhaul] SyncAllButtonColliders warning: {ex.Message}");
            }
        }

        private void Update()
        {
            if (!_buildFailed && _panelView != null && _panelView.IsActive && !_overhaulVisible && ShouldBeActive())
                OnPanelActivated("Controller.UpdateWatch");

            if (_collidersDirty && _overhaulVisible && _isBuilt)
            {
                _collidersDirty = false;
                SyncAllButtonColliders();
            }

            // On BodyMall, harvest live computed Avatar stats from previewAvatar once SwapReflectionAvatar finishes swapping!
            if (_overhaulVisible && _isBuilt && _panelView != null && _panelView.isBodyMall && _selectedAvatar != null && _panelView.previewAvatar != null)
            {
                if (!string.Equals(_lastHarvestedPreviewBarcode, _selectedAvatar.Barcode, StringComparison.OrdinalIgnoreCase))
                {
                    bool previewSwapped = _panelView.previewAvatar != _previewAvatarBeforeSelect
                                       || (Time.unscaledTime - _lastSelectTime > 0.6f);
                    if (previewSwapped)
                    {
                        var existing = AvatarUserDataStore.GetStats(_selectedAvatar.Barcode);
                        if (existing == null || !existing.HasFullStats)
                        {
                            var liveStats = PortraitStudioBehaviour.ExtractStatsFromAvatar(_panelView.previewAvatar, allowPrecompute: false);
                            if (liveStats != null && liveStats.HasFullStats)
                            {
                                _lastHarvestedPreviewBarcode = _selectedAvatar.Barcode;
                                AvatarUserDataStore.SetStats(_selectedAvatar.Barcode, liveStats, saveImmediately: false);
                                UpdateDetailDrawer();
                            }
                        }
                        else
                        {
                            _lastHarvestedPreviewBarcode = _selectedAvatar.Barcode;
                        }
                    }
                }
            }

            if (!_overhaulVisible || _panelView == null || _panelView.isBodyMall || !_panelView.IsActive)
                return;

            // B button (Right B / Left Y) always closes the PopUpMenu UI cleanly (never selects buttons)
            if (Time.unscaledTime - LastActivatedTime > 0.25f && AvatarMenuPatchHelper.IsBButtonDown())
            {
                UiAudioHaptics.PlayClick();
                AvatarMenuPatchHelper.ClosePopUpExplicitly(PopUpMenuView.instance, _panelView);
                return;
            }

            if (!ModConfig.EnableThumbstickPaging.Value)
                return;

            if (_thumbstickCooldown > 0f)
            {
                _thumbstickCooldown -= Time.unscaledDeltaTime;
                return;
            }

            if ((_keyboard != null && _keyboard.IsOpen)
                || (_settingsOverlay != null && _settingsOverlay.activeSelf)
                || (_firstBakePromptOverlay != null && _firstBakePromptOverlay.activeSelf))
                return;

            float x = 0f;
            try
            {
                if (Player.RightController != null)
                    x = Player.RightController.GetThumbStickAxis().x;
            }
            catch { }

            if (x > 0.78f && _currentPage < _totalPages - 1)
            {
                UiAudioHaptics.PlayClick();
                NextPage();
                _thumbstickCooldown = 0.30f;
            }
            else if (x < -0.78f && _currentPage > 0)
            {
                UiAudioHaptics.PlayClick();
                PrevPage();
                _thumbstickCooldown = 0.30f;
            }
        }

        private void LateUpdate()
        {
            if (!_isBuilt || _overhaulRoot == null || _panelView == null)
                return;

            bool active = _overhaulVisible && _overhaulRoot.activeInHierarchy && _panelView.IsActive;
            if (!active)
            {
                SetPopupRayVisible(false);
                RestoreCursorVisibility();
                return;
            }

            var rootRt = _overhaulRoot.GetComponent<RectTransform>();
            if (rootRt == null) return;

            if (!_panelView.isBodyMall)
                UpdatePopUpRayAndBounds(rootRt);
            else
                UpdateBodyMallCursorBounds(rootRt);
        }

        [HideFromIl2Cpp]
        private void UpdatePopUpRayAndBounds(RectTransform rootRt)
        {
            var popUp = PopUpMenuView.instance;
            if (popUp == null || !popUp.isActive || popUp.cursorStart == null || popUp.cursorEnd == null
                || !popUp.cursorStart.gameObject.activeInHierarchy || !popUp.cursorEnd.gameObject.activeInHierarchy)
            {
                SetPopupRayVisible(false);
                RestoreCursorVisibility();
                return;
            }

            Vector3 startPos = popUp.cursorStart.transform.position;
            Vector3 endPos = popUp.cursorEnd.transform.position;
            Vector3 localEnd = rootRt.InverseTransformPoint(endPos);
            Rect r = rootRt.rect;

            // Match exact visual screen edges (tiny 6px border tolerance) so nothing floats on an invisible wall outside!
            bool insidePanel = localEnd.x >= r.xMin - 6f && localEnd.x <= r.xMax + 6f
                            && localEnd.y >= r.yMin - 6f && localEnd.y <= r.yMax + 6f;

            if (insidePanel)
            {
                RestoreCursorVisibility();
                if (_popupRayLine != null)
                {
                    _popupRayLine.SetPosition(0, startPos);
                    _popupRayLine.SetPosition(1, endPos);
                    if (!_popupRayLine.enabled) _popupRayLine.enabled = true;
                }
            }
            else
            {
                SetPopupRayVisible(false);
                HideCursorComponents(popUp.cursorStart, popUp.cursorMid, popUp.cursorEnd);
            }
        }

        [HideFromIl2Cpp]
        private void UpdateBodyMallCursorBounds(RectTransform rootRt)
        {
            if (_cachedBodyMallCursor == null)
            {
                var cursors = UnityEngine.Object.FindObjectsOfType<LaserCursor>(true);
                if (cursors != null && cursors.Length > 0)
                    _cachedBodyMallCursor = cursors[0];
            }

            var lc = _cachedBodyMallCursor;
            if (lc == null || lc.cursorEnd == null || !lc.gameObject.activeInHierarchy || !lc.cursorEnd.gameObject.activeInHierarchy)
            {
                RestoreCursorVisibility();
                return;
            }

            // Only clip when LaserCursor is actively targeting THIS BodyMall's plane (never affect other kiosks in the scene!)
            Transform pt = lc.planeTransform;
            bool targetingThisBodyMall = pt != null && (pt == _mountParent || pt.IsChildOf(_panelView.transform) || (_mountParent != null && _mountParent.IsChildOf(pt)));
            if (!targetingThisBodyMall)
            {
                RestoreCursorVisibility();
                return;
            }

            Vector3 localEnd = rootRt.InverseTransformPoint(lc.cursorEnd.transform.position);
            Rect r = rootRt.rect;
            bool insideMonitor = localEnd.x >= r.xMin - 10f && localEnd.x <= r.xMax + 10f
                              && localEnd.y >= r.yMin - 10f && localEnd.y <= r.yMax + 10f;

            if (insideMonitor)
                RestoreCursorVisibility();
            else
                HideCursorComponents(lc.cursorStart, lc.cursorMid, lc.cursorMid2, lc.cursorEnd, lc.cursorLine, lc);
        }

        [HideFromIl2Cpp]
        private void SetPopupRayVisible(bool visible)
        {
            if (_popupRayLine != null && _popupRayLine.enabled != visible)
                _popupRayLine.enabled = visible;
        }

        [HideFromIl2Cpp]
        private void HideCursorComponents(params Component[] comps)
        {
            if (_cursorHiddenByUs)
            {
                for (int i = 0; i < _hiddenCursorRenderers.Count; i++)
                    if (_hiddenCursorRenderers[i] != null && _hiddenCursorRenderers[i].enabled)
                        _hiddenCursorRenderers[i].enabled = false;
                for (int i = 0; i < _hiddenCursorGraphics.Count; i++)
                    if (_hiddenCursorGraphics[i] != null && _hiddenCursorGraphics[i].enabled)
                        _hiddenCursorGraphics[i].enabled = false;
                return;
            }
            _cursorHiddenByUs = true;
            _hiddenCursorRenderers.Clear();
            _hiddenCursorGraphics.Clear();

            for (int i = 0; i < comps.Length; i++)
            {
                var comp = comps[i];
                if (comp == null || comp.transform == null) continue;

                foreach (var r in comp.transform.GetComponentsInChildren<Renderer>(true))
                {
                    if (r != null && r.enabled)
                    {
                        r.enabled = false;
                        _hiddenCursorRenderers.Add(r);
                    }
                }
                foreach (var g in comp.transform.GetComponentsInChildren<Graphic>(true))
                {
                    if (g != null && g.enabled)
                    {
                        g.enabled = false;
                        _hiddenCursorGraphics.Add(g);
                    }
                }
            }
        }

        [HideFromIl2Cpp]
        private void RestoreCursorVisibility()
        {
            if (!_cursorHiddenByUs) return;
            _cursorHiddenByUs = false;

            for (int i = 0; i < _hiddenCursorRenderers.Count; i++)
            {
                if (_hiddenCursorRenderers[i] != null)
                    _hiddenCursorRenderers[i].enabled = true;
            }
            for (int i = 0; i < _hiddenCursorGraphics.Count; i++)
            {
                if (_hiddenCursorGraphics[i] != null)
                    _hiddenCursorGraphics[i].enabled = true;
            }
            _hiddenCursorRenderers.Clear();
            _hiddenCursorGraphics.Clear();
        }

        [HideFromIl2Cpp]
        private void SelectTab(AvatarTab tab)
        {
            ClearAllHoverOutlines();
            _filter.ActiveTab = tab;
            // Clicking PACKS or TAGS tab always returns cleanly to the top-level Pack/Tag grid
            _filter.SelectedPackBarcode = null;
            _filter.SelectedTag = null;
            RefreshQuery(resetPage: true);
        }

        [HideFromIl2Cpp]
        private void OnSearchTextChanged(string text)
        {
            _filter.SearchQuery = text ?? string.Empty;
            UpdateToolbarVisuals();
            RefreshQuery(resetPage: true);
        }

        [HideFromIl2Cpp]
        private void CycleSortMode()
        {
            int count = Enum.GetValues(typeof(AvatarSortMode)).Length;
            _filter.SortMode = (AvatarSortMode)(((int)_filter.SortMode + 1) % count);
            UpdateToolbarVisuals();
            RefreshQuery(resetPage: true);
        }

        [HideFromIl2Cpp]
        private void ToggleSortDirection()
        {
            _filter.SortAscending = !_filter.SortAscending;
            UpdateToolbarVisuals();
            RefreshQuery(resetPage: false);
        }

        [HideFromIl2Cpp]
        private void CycleHeightFilter()
        {
            _filter.HeightFilter = (HeightFilterPreset)(((int)_filter.HeightFilter + 1) % 4);
            UpdateToolbarVisuals();
            RefreshQuery(resetPage: true);
        }

        [HideFromIl2Cpp]
        private void ToggleLockedFilter()
        {
            _filter.ShowLocked = !_filter.ShowLocked;
            ModConfig.ShowLockedAvatars.Value = _filter.ShowLocked;
            ModConfig.Save();
            UpdateToolbarVisuals();
            RefreshQuery(resetPage: true);
        }

        [HideFromIl2Cpp]
        private void ToggleSettingsOverlay()
        {
            if (_settingsOverlay == null) return;
            ClearAllHoverOutlines();
            bool next = !_settingsOverlay.activeSelf;
            if (next)
            {
                _keyboard?.Close();
                _settingsOverlay.transform.SetAsLastSibling();
                var rt = _settingsOverlay.GetComponent<RectTransform>();
                if (rt != null)
                {
                    var lp = rt.localPosition;
                    rt.localPosition = new Vector3(lp.x, lp.y, -0.5f);
                }
                UpdateSettingsOverlayVisuals();
            }
            _settingsOverlay.SetActive(next);
            _collidersDirty = true;
        }

        [HideFromIl2Cpp]
        private bool IsShowingPackList() => _filter.ActiveTab == AvatarTab.Packs && string.IsNullOrEmpty(_filter.SelectedPackBarcode);

        [HideFromIl2Cpp]
        private bool IsShowingTagList() => _filter.ActiveTab == AvatarTab.Tags && string.IsNullOrEmpty(_filter.SelectedTag);

        [HideFromIl2Cpp]
        private void RefreshQuery(bool resetPage)
        {
            if (!_isBuilt) return;

            UpdateTabVisuals();
            UpdateToolbarVisuals();

            if (IsShowingPackList())
            {
                _filteredPacks = AvatarCatalogService.QueryPacks(_filter.SearchQuery, _filter.ShowLocked);
                _totalPages = Math.Max(1, (_filteredPacks.Count + PageSize - 1) / PageSize);
                _breadcrumbBar.SetActive(false);
            }
            else if (IsShowingTagList())
            {
                string q = _filter.SearchQuery?.Trim().ToLowerInvariant();
                _filteredTags = new List<KeyValuePair<string, int>>();
                var allTags = AvatarCatalogService.TagCounts;
                for (int i = 0; i < allTags.Count; i++)
                {
                    if (!string.IsNullOrEmpty(q) && !allTags[i].Key.ToLowerInvariant().Contains(q))
                        continue;
                    _filteredTags.Add(allTags[i]);
                }
                _totalPages = Math.Max(1, (_filteredTags.Count + PageSize - 1) / PageSize);
                _breadcrumbBar.SetActive(false);
            }
            else
            {
                _filteredAvatars = AvatarCatalogService.QueryAvatars(_filter);
                _totalPages = Math.Max(1, (_filteredAvatars.Count + PageSize - 1) / PageSize);

                if (_filter.ActiveTab == AvatarTab.Packs && !string.IsNullOrEmpty(_filter.SelectedPackBarcode))
                {
                    var pack = AvatarCatalogService.Packs;
                    string pTitle = _filter.SelectedPackBarcode;
                    for (int i = 0; i < pack.Count; i++)
                        if (string.Equals(pack[i].PalletBarcode, _filter.SelectedPackBarcode, StringComparison.OrdinalIgnoreCase))
                        { pTitle = $"{pack[i].PalletTitle}  by {pack[i].Author}  ({_filteredAvatars.Count})"; break; }
                    _breadcrumbLabel.text = "PACK: " + pTitle;
                    _breadcrumbBar.SetActive(true);
                }
                else if (_filter.ActiveTab == AvatarTab.Tags && !string.IsNullOrEmpty(_filter.SelectedTag))
                {
                    _breadcrumbLabel.text = $"TAG: {_filter.SelectedTag}  ({_filteredAvatars.Count})";
                    _breadcrumbBar.SetActive(true);
                }
                else
                {
                    _breadcrumbBar.SetActive(false);
                }
            }

            if (resetPage) _currentPage = 0;
            _currentPage = Math.Clamp(_currentPage, 0, _totalPages - 1);

            RefreshPageCards();
            UpdateDetailDrawer();
            _collidersDirty = true;
        }

        [HideFromIl2Cpp]
        private void RefreshPageCards()
        {
            if (!_isBuilt) return;

            int start = _currentPage * PageSize;
            string equippedBarcode = Player.RigManager != null ? Player.RigManager.avatarID : null;
            var bodyLogSlots = BodyLogService.GetSlots();

            if (IsShowingPackList())
            {
                for (int i = 0; i < PageSize; i++)
                {
                    int idx = start + i;
                    var card = _cards[i];
                    if (idx >= _filteredPacks.Count)
                    {
                        card.Root.SetActive(false);
                        card.BoundBarcode = null;
                        continue;
                    }

                    var pack = _filteredPacks[idx];
                    card.Root.SetActive(true);
                    card.BoundBarcode = pack.Representative?.Barcode;
                    card.CardBg.color = UiTheme.BgSurface;
                    card.BorderImg.color = UiTheme.BorderSubtle;
                    card.TitleText.text = pack.PalletTitle;
                    card.SubText.text = $"{pack.Author}  ({pack.Avatars.Count})";
                    card.FavBadge.SetActive(false);
                    card.LockBadge.SetActive(false);
                    card.EquippedDot.SetActive(false);
                    card.SlotBadge.SetActive(true);
                    card.SlotBadgeText.text = pack.Avatars.Count.ToString();

                    ApplyCardVisual(card, pack.Representative, pack.PalletBarcode, pack.PalletTitle);
                }

                _pageInfoText.text = $"Page {_currentPage + 1} / {_totalPages}   ({_filteredPacks.Count} packs)";
            }
            else if (IsShowingTagList())
            {
                for (int i = 0; i < PageSize; i++)
                {
                    int idx = start + i;
                    var card = _cards[i];
                    if (idx >= _filteredTags.Count)
                    {
                        card.Root.SetActive(false);
                        card.BoundBarcode = null;
                        continue;
                    }

                    var tag = _filteredTags[idx];
                    card.Root.SetActive(true);
                    card.BoundBarcode = null;
                    card.CardBg.color = UiTheme.BgSurface;
                    card.BorderImg.color = UiTheme.BorderSubtle;
                    card.TitleText.text = "#" + tag.Key;
                    card.SubText.text = $"{tag.Value} avatars";
                    card.FavBadge.SetActive(false);
                    card.LockBadge.SetActive(false);
                    card.EquippedDot.SetActive(false);
                    card.SlotBadge.SetActive(false);
                    card.PortraitImg.gameObject.SetActive(false);
                    card.MonogramRoot.SetActive(true);
                    card.MonogramBg.color = UiTheme.GetPalletAccentColor(tag.Key);
                    card.MonogramText.text = tag.Key.Length >= 2 ? tag.Key.Substring(0, 2).ToUpperInvariant() : tag.Key.ToUpperInvariant();
                }

                _pageInfoText.text = $"Page {_currentPage + 1} / {_totalPages}   ({_filteredTags.Count} tags)";
            }
            else
            {
                for (int i = 0; i < PageSize; i++)
                {
                    int idx = start + i;
                    var card = _cards[i];
                    if (idx >= _filteredAvatars.Count)
                    {
                        card.Root.SetActive(false);
                        card.BoundBarcode = null;
                        continue;
                    }

                    var av = _filteredAvatars[idx];
                    card.Root.SetActive(true);
                    card.BoundBarcode = av.Barcode;

                    bool isSelected = _selectedAvatar != null && string.Equals(_selectedAvatar.Barcode, av.Barcode, StringComparison.OrdinalIgnoreCase);
                    bool isEquipped = !string.IsNullOrEmpty(equippedBarcode) && string.Equals(equippedBarcode, av.Barcode, StringComparison.OrdinalIgnoreCase);

                    card.CardBg.color = isSelected ? UiTheme.BgCardSelected : UiTheme.BgSurface;
                    card.BorderImg.color = isSelected ? UiTheme.BorderAccent : (isEquipped ? UiTheme.AccentGreen : UiTheme.BorderSubtle);
                    card.TitleText.text = av.Title;
                    card.SubText.text = av.IsInternal ? "BONELAB" : av.PalletTitle;

                    card.FavBadge.SetActive(AvatarUserDataStore.IsFavorite(av.Barcode));
                    card.LockBadge.SetActive(!av.IsUnlocked);
                    card.EquippedDot.SetActive(isEquipped);

                    int blSlot = -1;
                    for (int s = 0; s < bodyLogSlots.Length; s++)
                        if (string.Equals(bodyLogSlots[s], av.Barcode, StringComparison.OrdinalIgnoreCase)) { blSlot = s; break; }

                    if (blSlot >= 0)
                    {
                        card.SlotBadge.SetActive(true);
                        card.SlotBadgeText.text = "S" + (blSlot + 1);
                    }
                    else
                    {
                        card.SlotBadge.SetActive(false);
                    }

                    ApplyCardVisual(card, av, av.PalletBarcode, av.Initials);
                }

                _pageInfoText.text = $"Page {_currentPage + 1} / {_totalPages}   ({_filteredAvatars.Count} avatars)";
            }

            _prevPageBtn.Button.interactable = _currentPage > 0;
            _nextPageBtn.Button.interactable = _currentPage < _totalPages - 1;
        }

        [HideFromIl2Cpp]
        private void ApplyCardVisual(GridCardSlot card, AvatarEntry entry, string colorSeed, string fallbackText)
        {
            Sprite cached = entry != null ? AvatarIconService.TryGetCachedSprite(entry.Barcode) : null;
            if (cached != null)
            {
                card.PortraitImg.sprite = cached;
                card.PortraitImg.color = Color.white;
                if (card.PortraitAspect != null && cached.texture != null && cached.texture.height > 0)
                    card.PortraitAspect.aspectRatio = (float)cached.texture.width / cached.texture.height;
                card.PortraitImg.gameObject.SetActive(true);
                card.MonogramRoot.SetActive(false);
            }
            else
            {
                card.PortraitImg.gameObject.SetActive(false);
                card.MonogramRoot.SetActive(true);
                card.MonogramBg.color = UiTheme.GetPalletAccentColor(colorSeed);
                card.MonogramText.text = entry != null ? entry.Initials : (fallbackText.Length >= 2 ? fallbackText.Substring(0, 2).ToUpperInvariant() : "PK");

                bool promptBlocking = _firstBakePromptOverlay != null && _firstBakePromptOverlay.activeSelf;
                if (entry != null && ModConfig.LazyBakeVisibleIcons.Value && !promptBlocking)
                    PortraitStudioBehaviour.Instance.EnqueueIfNeeded(entry);
            }
        }

        [HideFromIl2Cpp]
        private void OnGridCardClicked(int slotIndex)
        {
            int idx = _currentPage * PageSize + slotIndex;

            if (IsShowingPackList())
            {
                if (idx < _filteredPacks.Count)
                {
                    _filter.SelectedPackBarcode = _filteredPacks[idx].PalletBarcode;
                    RefreshQuery(resetPage: true);
                }
                return;
            }

            if (IsShowingTagList())
            {
                if (idx < _filteredTags.Count)
                {
                    _filter.SelectedTag = _filteredTags[idx].Key;
                    RefreshQuery(resetPage: true);
                }
                return;
            }

            if (idx >= _filteredAvatars.Count) return;

            var clicked = _filteredAvatars[idx];
            float now = Time.unscaledTime;
            bool isDoubleClick = string.Equals(_lastClickedBarcode, clicked.Barcode, StringComparison.OrdinalIgnoreCase)
                                 && (now - _lastClickTime) < 0.45f;
            _lastClickedBarcode = clicked.Barcode;
            _lastClickTime = now;

            SelectAvatar(clicked);

            if (ModConfig.QuickEquipOnClick.Value || isDoubleClick)
            {
                EquipAvatar(clicked);
            }
        }

        [HideFromIl2Cpp]
        private void SelectAvatar(AvatarEntry entry)
        {
            _selectedAvatar = entry;
            _lastHarvestedPreviewBarcode = null;
            _lastSelectTime = Time.unscaledTime;
            _previewAvatarBeforeSelect = (_panelView != null && _panelView.isBodyMall) ? _panelView.previewAvatar : null;
            RefreshPageCards();
            UpdateDetailDrawer();

            if (entry != null && entry.Crate != null)
            {
                var st = AvatarUserDataStore.GetStats(entry.Barcode);
                if (st == null || !st.HasFullStats)
                    PortraitStudioBehaviour.Instance.RequestStatsAsync(entry);
            }

            if (_panelView != null && _panelView.isBodyMall && entry != null && entry.Crate != null)
            {
                try
                {
                    _panelView.avatarSelection = entry.Crate;
                    _panelView.SwapReflectionAvatar(entry.Crate.Barcode);
                }
                catch { }
            }
        }

        [HideFromIl2Cpp]
        private void SyncSelectionToCurrentAvatarIfNone()
        {
            if (_selectedAvatar != null) return;
            string currentId = Player.RigManager != null ? Player.RigManager.avatarID : null;
            var current = AvatarCatalogService.GetByBarcode(currentId);
            if (current != null)
            {
                SelectAvatar(current);
                return;
            }
            if (_filteredAvatars.Count > 0)
                SelectAvatar(_filteredAvatars[0]);
        }

        [HideFromIl2Cpp]
        private void EquipAvatar(AvatarEntry entry)
        {
            if (entry == null || entry.Crate == null) return;
            if (!entry.IsUnlocked && !ModConfig.ShowLockedAvatars.Value)
            {
                UiAudioHaptics.PlayDeny();
                return;
            }

            try
            {
                UiAudioHaptics.PlayConfirm();
                if (Player.RigManager != null)
                {
                    Player.RigManager.SwapAvatarCrate(entry.Crate.Barcode, true, null);
                }
                else if (_panelView != null)
                {
                    _panelView.SwapAvatar(entry.Crate);
                }

                AvatarUserDataStore.RecordEquip(entry.Barcode);
                RefreshPageCards();

                if (!_panelView.isBodyMall && ModConfig.ClosePopupOnEquip.Value)
                {
                    AvatarMenuPatchHelper.ClosePopUpExplicitly(PopUpMenuView.instance, _panelView);
                }
            }
            catch (Exception ex)
            {
                MelonLogger.Error($"[BoneGuiOverhaul] Failed equipping avatar {entry.Title}: {ex}");
            }
        }

        [HideFromIl2Cpp]
        private void AssignSelectedToBodyLog(int slotIndex)
        {
            if (_selectedAvatar == null)
            {
                UiAudioHaptics.PlayDeny();
                return;
            }

            if (BodyLogService.SetSlot(slotIndex, _selectedAvatar.Barcode))
            {
                _bodyLogStatusText.text = $"ASSIGNED TO BODYLOG SLOT {slotIndex + 1}!";
                _bodyLogStatusText.color = UiTheme.AccentGreen;
                _bodyLogBannerUntilTime = Time.unscaledTime + 2.5f;
                RefreshBodyLogSlots();
                RefreshPageCards();
            }
            else
            {
                UiAudioHaptics.PlayDeny();
                _bodyLogStatusText.text = "BODYLOG SAVE UNAVAILABLE";
                _bodyLogStatusText.color = UiTheme.AccentRed;
            }
        }

        [HideFromIl2Cpp]
        private void UpdateDetailDrawer()
        {
            if (!_isBuilt) return;

            if (_selectedAvatar == null)
            {
                _detailTitle.text = "Select an Avatar";
                _detailMeta.text = "Click any avatar card to inspect";
                _detailTags.text = "";
                _detailStatsSummary.text = "Stats load on select/equip";
                SetStatBar(_barStr, _valStr, 0f, 0f, false);
                SetStatBar(_barSpd, _valSpd, 0f, 0f, false);
                SetStatBar(_barAgi, _valAgi, 0f, 0f, false);
                SetStatBar(_barVit, _valVit, 0f, 0f, false);
                _equipBtn.Button.interactable = false;
                _favBtn.Button.interactable = false;
                return;
            }

            var av = _selectedAvatar;
            _equipBtn.Button.interactable = true;
            _favBtn.Button.interactable = true;

            _detailTitle.text = av.Title;
            _detailMeta.text = $"{av.PalletTitle}  |  By {av.Author}";
            _detailTags.text = av.CleanTags.Count > 0 ? "Tags: " + string.Join(", ", av.CleanTags) : (av.IsInternal ? "Built-in BONELAB Avatar" : "Modded Avatar");

            var sp = AvatarIconService.TryGetCachedSprite(av.Barcode);
            if (sp != null)
            {
                _detailPortrait.sprite = sp;
                _detailPortrait.gameObject.SetActive(true);
                _detailMonogramRoot.SetActive(false);
            }
            else
            {
                _detailPortrait.gameObject.SetActive(false);
                _detailMonogramRoot.SetActive(true);
                _detailMonogramBg.color = UiTheme.GetPalletAccentColor(av.PalletBarcode);
                _detailMonogramText.text = av.Initials;
            }

            bool isFav = AvatarUserDataStore.IsFavorite(av.Barcode);
            _favBtn.Icon.sprite = UiTheme.GetIcon(isFav ? "star_filled" : "star_outline");
            _favBtn.Background.color = isFav ? new Color(0.32f, 0.26f, 0.08f, 1f) : UiTheme.BgSurfaceElevated;

            var stats = AvatarUserDataStore.GetStats(av.Barcode);
            bool hasFullStats = stats != null && stats.HasFullStats;
            if (stats != null && hasFullStats)
            {
                _detailStatsSummary.text = $"Height: {stats.Height:F2}m   |   Mass: {stats.Mass:F0} kg";
                SetStatBar(_barStr, _valStr, stats.StrengthUpper / 3.0f, stats.StrengthUpper, true);
                SetStatBar(_barSpd, _valSpd, stats.Speed / 2.2f, stats.Speed, true);
                SetStatBar(_barAgi, _valAgi, stats.Agility / 2.2f, stats.Agility, true);
                SetStatBar(_barVit, _valVit, stats.Vitality / 2.5f, stats.Vitality, true);
            }
            else if (stats != null)
            {
                _detailStatsSummary.text = $"Height: {stats.Height:F2}m   (equip/select for stats)";
                SetStatBar(_barStr, _valStr, 0f, 0f, false);
                SetStatBar(_barSpd, _valSpd, 0f, 0f, false);
                SetStatBar(_barAgi, _valAgi, 0f, 0f, false);
                SetStatBar(_barVit, _valVit, 0f, 0f, false);
            }
            else
            {
                _detailStatsSummary.text = "Stats: select or equip avatar";
                SetStatBar(_barStr, _valStr, 0f, 0f, false);
                SetStatBar(_barSpd, _valSpd, 0f, 0f, false);
                SetStatBar(_barAgi, _valAgi, 0f, 0f, false);
                SetStatBar(_barVit, _valVit, 0f, 0f, false);
            }

            if (Time.unscaledTime > _bodyLogBannerUntilTime)
            {
                _bodyLogStatusText.text = "BODYLOG SLOTS (Click 1-6)";
                _bodyLogStatusText.color = UiTheme.AccentAmber;
            }
            if (_resnapBtn != null && _resnapBtn.Icon != null)
                _resnapBtn.Icon.color = UiTheme.AccentCyan;
        }

        [HideFromIl2Cpp]
        private void SetStatBar(Image fill, TextMeshProUGUI valText, float normalized, float rawValue, bool hasValue)
        {
            bool valid = hasValue && !float.IsNaN(rawValue) && !float.IsInfinity(rawValue) && !float.IsNaN(normalized) && !float.IsInfinity(normalized);
            if (fill != null)
            {
                float clamped = valid ? Math.Clamp(normalized, 0.04f, 1f) : 0f;
                fill.rectTransform.anchorMax = new Vector2(clamped, 1f);
            }
            if (valText != null)
                valText.text = valid ? rawValue.ToString("F1") : "-";
        }

        [HideFromIl2Cpp]
        private void RefreshBodyLogSlots()
        {
            if (!_isBuilt) return;
            var slots = BodyLogService.GetSlots();
            for (int i = 0; i < BodyLogService.SlotCount; i++)
            {
                var btn = _bodyLogSlotButtons[i];
                if (btn == null) continue;
                string bc = i < slots.Length ? slots[i] : null;
                var entry = AvatarCatalogService.GetByBarcode(bc);

                if (entry != null)
                {
                    btn.NameText.text = entry.Title;
                    var sp = AvatarIconService.TryGetCachedSprite(entry.Barcode);
                    if (sp != null)
                    {
                        btn.MiniIcon.sprite = sp;
                        btn.MiniIcon.color = Color.white;
                        if (btn.MiniAspect != null && sp.texture != null && sp.texture.height > 0)
                            btn.MiniAspect.aspectRatio = (float)sp.texture.width / sp.texture.height;
                    }
                    else
                    {
                        btn.MiniIcon.sprite = UiTheme.RoundedRect;
                        btn.MiniIcon.color = UiTheme.GetPalletAccentColor(entry.PalletBarcode);
                        if (btn.MiniAspect != null) btn.MiniAspect.aspectRatio = 1f;
                    }
                }
                else
                {
                    btn.NameText.text = string.IsNullOrEmpty(bc) ? "Empty" : bc;
                    btn.MiniIcon.sprite = UiTheme.RoundedRect;
                    btn.MiniIcon.color = new Color(1f, 1f, 1f, 0.12f);
                    if (btn.MiniAspect != null) btn.MiniAspect.aspectRatio = 1f;
                }
            }
        }

        [HideFromIl2Cpp]
        private void UpdateTabVisuals()
        {
            foreach (var kv in _tabButtons)
            {
                bool active = kv.Key == _filter.ActiveTab;
                kv.Value.Background.color = active ? UiTheme.AccentCyanDim : UiTheme.BgSurface;
                if (kv.Value.Label != null)
                    kv.Value.Label.color = active ? UiTheme.TextPrimary : UiTheme.TextSecondary;
                if (kv.Value.Icon != null)
                    kv.Value.Icon.color = active ? UiTheme.TextPrimary : (kv.Key == AvatarTab.Favorites ? UiTheme.AccentGold : UiTheme.TextSecondary);
            }
        }

        [HideFromIl2Cpp]
        private void UpdateQuickEquipButtonVisual()
        {
            if (_quickEquipToggleBtn == null) return;
            bool on = ModConfig.QuickEquipOnClick.Value;
            _quickEquipToggleBtn.Background.color = on ? UiTheme.AccentCyanDim : UiTheme.BgSurfaceElevated;
            if (_quickEquipToggleBtn.Label != null)
                _quickEquipToggleBtn.Label.color = on ? UiTheme.TextPrimary : UiTheme.TextSecondary;
            if (_quickEquipToggleBtn.Icon != null)
                _quickEquipToggleBtn.Icon.color = on ? UiTheme.AccentGold : UiTheme.TextSecondary;
        }

        [HideFromIl2Cpp]
        private void UpdateToolbarVisuals()
        {
            if (!_isBuilt) return;

            bool hasQuery = !string.IsNullOrWhiteSpace(_filter.SearchQuery);
            _searchBtn.Label.text = hasQuery ? _filter.SearchQuery : "Search avatars, packs, authors...";
            _searchBtn.Label.color = hasQuery ? UiTheme.TextPrimary : UiTheme.TextMuted;
            _clearSearchBtn.GameObject.SetActive(hasQuery);

            _sortModeBtn.Label.text = "Sort: " + GetSortLabel(_filter.SortMode);
            _sortDirBtn.Label.text = _filter.SortAscending ? "ASC" : "DESC";

            _heightFilterBtn.Label.text = _filter.HeightFilter switch
            {
                HeightFilterPreset.Tiny => "Size: Tiny",
                HeightFilterPreset.Standard => "Size: Std",
                HeightFilterPreset.Giant => "Size: Giant",
                _ => "Size: Any"
            };
            _heightFilterBtn.Background.color = _filter.HeightFilter == HeightFilterPreset.Any
                ? UiTheme.BgSurfaceElevated
                : UiTheme.AccentCyanDim;

            _lockedFilterBtn.Label.text = _filter.ShowLocked ? "Lock: On" : "Lock: Off";
            _lockedFilterBtn.Background.color = _filter.ShowLocked ? UiTheme.AccentCyanDim : UiTheme.BgSurfaceElevated;
        }

        [HideFromIl2Cpp]
        private void UpdateSettingsOverlayVisuals()
        {
            if (_settingsIconModeBtn == null) return;

            string modeLabel = ModConfig.CurrentIconMode switch
            {
                IconRenderMode.FullPortrait => "ICON MODE: FULL 3D PORTRAITS (Recommended)",
                IconRenderMode.PreviewMeshLite => "ICON MODE: PREVIEW MESH LITE (Fast)",
                _ => "ICON MODE: MONOGRAMS ONLY"
            };
            if (_settingsIconModeBtn.Label != null)
                _settingsIconModeBtn.Label.text = modeLabel;

            var studio = PortraitStudioBehaviour.Instance;
            int totalAv = AvatarCatalogService.AllAvatars.Count;
            int cachedIcons = AvatarIconService.GetCachedDiskIconCount();
            int cachedStats = AvatarUserDataStore.CachedStatsCount;

            if (studio.IsBatchRunning)
            {
                _settingsBakeBtn.Label.text = "CANCEL BATCH BAKE";
                _settingsBakeBtn.Background.color = new Color(0.55f, 0.16f, 0.16f, 1f);
                _settingsBakeStatus.text = $"Baking portraits & stats: {studio.BatchDone} / {studio.BatchTotal}...";
                float pct = studio.BatchTotal > 0 ? (float)studio.BatchDone / studio.BatchTotal : 0f;
                _settingsBakeFill.rectTransform.anchorMax = new Vector2(Math.Clamp(pct, 0f, 1f), 1f);
            }
            else
            {
                _settingsBakeBtn.Label.text = "BAKE MISSING ICONS + STATS";
                _settingsBakeBtn.Background.color = UiTheme.AccentCyanDim;
                _settingsBakeStatus.text = $"Icons: {cachedIcons} / {totalAv}   |   Full Stats: {cachedStats} / {totalAv}";
                float pct = totalAv > 0 ? (float)Math.Min(cachedIcons, cachedStats) / totalAv : 0f;
                _settingsBakeFill.rectTransform.anchorMax = new Vector2(Math.Clamp(pct, 0f, 1f), 1f);
            }

            if (_settingsBakeBtn?.Rect != null)
                LayoutRebuilder.MarkLayoutForRebuild(_settingsBakeBtn.Rect);
        }

        [HideFromIl2Cpp]
        private static string GetSortLabel(AvatarSortMode mode) => mode switch
        {
            AvatarSortMode.Name => "Name",
            AvatarSortMode.RecentlyUsed => "Recent",
            AvatarSortMode.MostUsed => "Most Used",
            AvatarSortMode.InstallDate => "Installed",
            AvatarSortMode.Pack => "Pack",
            AvatarSortMode.Author => "Author",
            AvatarSortMode.Height => "Height",
            AvatarSortMode.Strength => "Strength",
            AvatarSortMode.Speed => "Speed",
            AvatarSortMode.Agility => "Agility",
            AvatarSortMode.Mass => "Mass",
            _ => "Name"
        };

        [HideFromIl2Cpp]
        private void NextPage()
        {
            if (_currentPage < _totalPages - 1)
            {
                ClearAllHoverOutlines();
                _currentPage++;
                RefreshPageCards();
                _collidersDirty = true;
            }
        }

        [HideFromIl2Cpp]
        private void PrevPage()
        {
            if (_currentPage > 0)
            {
                ClearAllHoverOutlines();
                _currentPage--;
                RefreshPageCards();
                _collidersDirty = true;
            }
        }

        [HideFromIl2Cpp]
        private void HandleIconReady(string barcode)
        {
            if (!_overhaulVisible || !_isBuilt) return;

            for (int i = 0; i < _cards.Count; i++)
            {
                if (string.Equals(_cards[i].BoundBarcode, barcode, StringComparison.OrdinalIgnoreCase))
                {
                    RefreshPageCards();
                    break;
                }
            }

            if (_selectedAvatar != null && string.Equals(_selectedAvatar.Barcode, barcode, StringComparison.OrdinalIgnoreCase))
                UpdateDetailDrawer();

            RefreshBodyLogSlots();
        }

        [HideFromIl2Cpp]
        private void HandleCatalogRebuilt()
        {
            if (_overhaulVisible && _isBuilt)
                RefreshQuery(resetPage: false);
        }

        [HideFromIl2Cpp]
        private void HandleUserDataChanged()
        {
            if (_overhaulVisible && _isBuilt)
            {
                if (_filter.ActiveTab == AvatarTab.Favorites || _filter.ActiveTab == AvatarTab.Recent)
                    RefreshQuery(resetPage: false);
                else
                    RefreshPageCards();
                UpdateDetailDrawer();
            }
        }

        [HideFromIl2Cpp]
        private void HandleBodyLogChanged()
        {
            if (_overhaulVisible && _isBuilt)
            {
                RefreshBodyLogSlots();
                RefreshPageCards();
            }
        }

        [HideFromIl2Cpp]
        private void HandleBatchProgress(int done, int total, bool running)
        {
            if (_settingsOverlay != null && _settingsOverlay.activeSelf)
                UpdateSettingsOverlayVisuals();

            if (_overhaulVisible && _isBuilt)
            {
                if (running && _pageInfoText != null && total > 0)
                {
                    _pageInfoText.text = $"Page {_currentPage + 1} / {_totalPages}   •   Baking icons: {done} / {total}";
                }
                else if (!running)
                {
                    RefreshPageCards();
                    UpdateDetailDrawer();
                    RefreshBodyLogSlots();
                }
            }
        }

        /// <summary>
        /// Elevates BONELAB's PopUpMenu cursor circles (cursorStart/Mid/End) and BodyMall LaserCursor visuals
        /// above the Transparent UI queue (3000 -> 3500, sortingOrder 5000) so the raycast cursor NEVER renders
        /// buried behind our dark UI panels, keyboard, or settings overlay!
        /// </summary>
        [HideFromIl2Cpp]
        private void ElevateCursorsAboveUi()
        {
            try
            {
                void ElevateCursorElement(Component comp, bool allowAddCanvas)
                {
                    if (comp == null) return;
                    var root = comp.transform;
                    if (root == null) return;

                    foreach (var r in root.GetComponentsInChildren<Renderer>(true))
                    {
                        if (r == null) continue;
                        r.sortingOrder = 5000;
                        try
                        {
                            var mats = r.sharedMaterials;
                            if (mats != null)
                            {
                                for (int i = 0; i < mats.Length; i++)
                                {
                                    if (mats[i] != null && mats[i].renderQueue < 3500)
                                        mats[i].renderQueue = 3500;
                                }
                            }
                        }
                        catch { }
                    }

                    bool foundCanvas = false;
                    foreach (var c in root.GetComponentsInChildren<Canvas>(true))
                    {
                        if (c != null)
                        {
                            c.overrideSorting = true;
                            c.sortingOrder = 5000;
                            foundCanvas = true;
                        }
                    }

                    if (allowAddCanvas && !foundCanvas && root.GetComponentInChildren<Graphic>(true) != null)
                    {
                        var c = root.GetComponent<Canvas>() ?? root.gameObject.AddComponent<Canvas>();
                        c.overrideSorting = true;
                        c.sortingOrder = 5000;
                    }
                }

                if (!_panelView.isBodyMall)
                {
                    var popUp = PopUpMenuView.instance;
                    if (popUp != null)
                    {
                        ElevateCursorElement(popUp.cursorStart, allowAddCanvas: true);
                        ElevateCursorElement(popUp.cursorMid, allowAddCanvas: true);
                        ElevateCursorElement(popUp.cursorEnd, allowAddCanvas: true);
                    }
                }
                else
                {
                    var cursors = UnityEngine.Object.FindObjectsOfType<LaserCursor>(true);
                    if (cursors != null)
                    {
                        for (int i = 0; i < cursors.Length; i++)
                        {
                            var lc = cursors[i];
                            if (lc == null) continue;
                            ElevateCursorElement(lc.cursorStart, allowAddCanvas: true);
                            ElevateCursorElement(lc.cursorMid, allowAddCanvas: true);
                            ElevateCursorElement(lc.cursorMid2, allowAddCanvas: true);
                            ElevateCursorElement(lc.cursorEnd, allowAddCanvas: true);
                            ElevateCursorElement(lc.cursorLine, allowAddCanvas: false);
                            ElevateCursorElement(lc, allowAddCanvas: false);
                        }
                    }
                }
            }
            catch { }
        }

        [HideFromIl2Cpp]
        private void HandleConfigChanged()
        {
            if (!_isBuilt) return;
            UpdateQuickEquipButtonVisual();
            if (_overhaulRoot != null && _mountParent != null)
            {
                var refRt = _mountParent.GetComponent<RectTransform>() ?? _hostCanvas?.GetComponent<RectTransform>();
                ApplyResponsiveRootDimensions(_overhaulRoot.GetComponent<RectTransform>(), refRt);
                _collidersDirty = true;
            }
            if (_panelView != null && _panelView.IsActive)
                SetOverhaulVisible(ShouldBeActive());
        }
    }
}
