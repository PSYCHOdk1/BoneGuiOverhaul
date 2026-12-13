using System;
using MelonLoader;

namespace BoneGuiOverhaul.Config
{
    public enum IconRenderMode
    {
        FullPortrait = 0,
        PreviewMeshLite = 1,
        MonogramOnly = 2
    }

    public static class ModConfig
    {
        private static MelonPreferences_Category _category;

        public static MelonPreferences_Entry<bool> EnableAvatarOverhaul;
        public static MelonPreferences_Entry<bool> EnableBodyMallOverhaul;
        public static MelonPreferences_Entry<bool> QuickEquipOnClick;
        public static MelonPreferences_Entry<bool> ClosePopupOnEquip;
        public static MelonPreferences_Entry<bool> EnableThumbstickPaging;
        public static MelonPreferences_Entry<bool> ShowLockedAvatars;
        public static MelonPreferences_Entry<int> IconMode;
        public static MelonPreferences_Entry<int> IconResolution;
        public static MelonPreferences_Entry<bool> LazyBakeVisibleIcons;
        public static MelonPreferences_Entry<int> LazyBakeFrameInterval;
        public static MelonPreferences_Entry<float> BodyMallWidthScale;
        public static MelonPreferences_Entry<float> BodyMallHeightScale;
        public static MelonPreferences_Entry<float> PopUpMenuScale;
        public static MelonPreferences_Entry<bool> KeepPopUpOpenOnMissClick;
        public static MelonPreferences_Entry<bool> HasDismissedFirstBakePrompt;

        public static event Action OnConfigChanged;

        public static IconRenderMode CurrentIconMode
        {
            get => (IconRenderMode)Math.Clamp(IconMode.Value, 0, 2);
            set
            {
                IconMode.Value = (int)value;
                Save();
            }
        }

        public static void Initialize()
        {
            _category = MelonPreferences.CreateCategory("BoneGuiOverhaul", "BoneGUI Overhaul");

            EnableAvatarOverhaul = _category.CreateEntry("EnableAvatarOverhaul", true, "Enable Overhauled Avatar Menu");
            EnableBodyMallOverhaul = _category.CreateEntry("EnableBodyMallOverhaul", true, "Enable Overhauled BodyMall Screen");
            QuickEquipOnClick = _category.CreateEntry("QuickEquipOnClick", false, "1-Click Quick Equip (otherwise select + Equip / double-click)");
            ClosePopupOnEquip = _category.CreateEntry("ClosePopupOnEquip", true, "Auto-Close PopUpMenu After Equip");
            EnableThumbstickPaging = _category.CreateEntry("EnableThumbstickPaging", true, "Thumbstick Page Flipping");
            ShowLockedAvatars = _category.CreateEntry("ShowLockedAvatars", false, "Show Locked Avatars");
            IconMode = _category.CreateEntry("IconMode", (int)IconRenderMode.FullPortrait, "Icon Mode (0=FullPortrait, 1=PreviewMeshLite, 2=MonogramOnly)");
            IconResolution = _category.CreateEntry("IconResolution", 256, "Cached Portrait Resolution (128-384)");
            LazyBakeVisibleIcons = _category.CreateEntry("LazyBakeVisibleIcons", true, "Auto-Bake Visible Page Icons in Background");
            LazyBakeFrameInterval = _category.CreateEntry("LazyBakeFrameInterval", 12, "Frames Between Background Icon Bakes");
            BodyMallWidthScale = _category.CreateEntry("BodyMallWidthScale", 1.0f, "BodyMall Screen Width Fill Multiplier");
            BodyMallHeightScale = _category.CreateEntry("BodyMallHeightScale", 1.0f, "BodyMall Screen Height Fill Multiplier");
            PopUpMenuScale = _category.CreateEntry("PopUpMenuScale", 1.15f, "PopUpMenu Avatar Panel Scale");
            KeepPopUpOpenOnMissClick = _category.CreateEntry("KeepPopUpOpenOnMissClick", true, "Prevent PopUpMenu Closing When Clicking Empty Space");
            HasDismissedFirstBakePrompt = _category.CreateEntry("HasDismissedFirstBakePrompt", false, "Dismissed Initial Batch Icon Bake Prompt");
        }

        public static void Save()
        {
            _category?.SaveToFile(false);
            OnConfigChanged?.Invoke();
        }
    }
}
