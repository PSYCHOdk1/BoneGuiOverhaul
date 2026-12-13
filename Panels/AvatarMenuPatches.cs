using System;
using BoneLib;
using HarmonyLib;
using Il2CppSLZ.Bonelab;
using Il2CppSLZ.UI;
using MelonLoader;
using UnityEngine;

namespace BoneGuiOverhaul.Panels
{
    public static class AvatarMenuPatchHelper
    {
        public static bool AllowExplicitClose;
        private static float _lastExplicitCloseTime = -10f;

        public static AvatarMenuController GetOrCreateController(AvatarsPanelView panel)
        {
            if (panel == null) return null;
            var ctrl = panel.gameObject.GetComponent<AvatarMenuController>();
            if (ctrl == null)
                ctrl = panel.gameObject.AddComponent<AvatarMenuController>();
            ctrl.AttachTo(panel);
            return ctrl;
        }

        public static bool IsBButtonDown()
        {
            try
            {
                if (Player.RightController != null && Player.RightController.GetBButtonDown())
                    return true;
                if (Player.LeftController != null && Player.LeftController.GetBButtonDown())
                    return true;
            }
            catch { }
            return false;
        }

        public static bool IsBButtonHeld()
        {
            try
            {
                if (Player.RightController != null && (Player.RightController.GetBButton() || Player.RightController.GetBButtonDown() || Player.RightController.GetBButtonUp()))
                    return true;
                if (Player.LeftController != null && (Player.LeftController.GetBButton() || Player.LeftController.GetBButtonDown() || Player.LeftController.GetBButtonUp()))
                    return true;
            }
            catch { }
            return false;
        }

        public static void ClosePopUpExplicitly(PopUpMenuView popUp = null, AvatarsPanelView panel = null)
        {
            if (Time.unscaledTime - _lastExplicitCloseTime < 0.15f)
                return;
            _lastExplicitCloseTime = Time.unscaledTime;

            AllowExplicitClose = true;
            try
            {
                if (popUp != null && popUp.isActive)
                    popUp.Deactivate();
                else if (panel != null)
                    panel.CloseMenu();
                else if (PopUpMenuView.instance != null && PopUpMenuView.instance.isActive)
                    PopUpMenuView.instance.Deactivate();
            }
            catch { }
            finally
            {
                AllowExplicitClose = false;
            }
        }
    }

    [HarmonyPatch(typeof(AvatarsPanelView))]
    public static class AvatarsPanelViewPatches
    {
        [HarmonyPatch(nameof(AvatarsPanelView.Awake))]
        [HarmonyPostfix]
        public static void Awake_Postfix(AvatarsPanelView __instance)
        {
            try
            {
                AvatarMenuPatchHelper.GetOrCreateController(__instance);
            }
            catch (Exception ex)
            {
                MelonLogger.Warning($"[BoneGuiOverhaul] AvatarsPanelView.Awake hook warning: {ex.Message}");
            }
        }

        [HarmonyPatch(nameof(AvatarsPanelView.OnEnable))]
        [HarmonyPostfix]
        public static void OnEnable_Postfix(AvatarsPanelView __instance)
        {
            try
            {
                if (__instance == null) return;
                var ctrl = AvatarMenuPatchHelper.GetOrCreateController(__instance);
                ctrl?.OnPanelActivated("AvatarsPanelView.OnEnable");
            }
            catch (Exception ex)
            {
                MelonLogger.Warning($"[BoneGuiOverhaul] AvatarsPanelView.OnEnable hook warning: {ex.Message}");
            }
        }

        [HarmonyPatch(nameof(AvatarsPanelView.Activate))]
        [HarmonyPostfix]
        public static void Activate_Postfix(AvatarsPanelView __instance)
        {
            try
            {
                var ctrl = AvatarMenuPatchHelper.GetOrCreateController(__instance);
                ctrl?.OnPanelActivated("AvatarsPanelView.Activate");
            }
            catch (Exception ex)
            {
                MelonLogger.Error($"[BoneGuiOverhaul] AvatarsPanelView.Activate hook error: {ex}");
            }
        }

        [HarmonyPatch(nameof(AvatarsPanelView.Deactivate))]
        [HarmonyPostfix]
        public static void Deactivate_Postfix(AvatarsPanelView __instance)
        {
            try
            {
                var ctrl = __instance != null ? __instance.gameObject.GetComponent<AvatarMenuController>() : null;
                ctrl?.OnPanelDeactivated();
            }
            catch (Exception ex)
            {
                MelonLogger.Warning($"[BoneGuiOverhaul] AvatarsPanelView.Deactivate hook warning: {ex.Message}");
            }
        }

        [HarmonyPatch(nameof(AvatarsPanelView.OnDisable))]
        [HarmonyPostfix]
        public static void OnDisable_Postfix(AvatarsPanelView __instance)
        {
            try
            {
                var ctrl = __instance != null ? __instance.gameObject.GetComponent<AvatarMenuController>() : null;
                ctrl?.OnPanelDeactivated();
            }
            catch { }
        }

        [HarmonyPatch(nameof(AvatarsPanelView.BodyLogSet))]
        [HarmonyPostfix]
        public static void BodyLogSet_Postfix(AvatarsPanelView __instance)
        {
            try
            {
                var ctrl = AvatarMenuPatchHelper.GetOrCreateController(__instance);
                if (ctrl != null && ctrl.ShouldBeActive())
                    ctrl.OnPanelActivated("BodyLogSet");
            }
            catch { }
        }

        [HarmonyPatch(nameof(AvatarsPanelView.DisconnectBodyLog))]
        [HarmonyPostfix]
        public static void DisconnectBodyLog_Postfix(AvatarsPanelView __instance)
        {
            try
            {
                var ctrl = AvatarMenuPatchHelper.GetOrCreateController(__instance);
                if (ctrl != null && ctrl.ShouldBeActive())
                    ctrl.OnPanelActivated("DisconnectBodyLog");
            }
            catch { }
        }
    }

    [HarmonyPatch(typeof(PanelView))]
    public static class PanelViewPatches
    {
        [HarmonyPatch(nameof(PanelView.Activate))]
        [HarmonyPostfix]
        public static void Activate_Postfix(PanelView __instance)
        {
            try
            {
                var apv = __instance != null ? __instance.TryCast<AvatarsPanelView>() : null;
                if (apv == null) return;
                var ctrl = AvatarMenuPatchHelper.GetOrCreateController(apv);
                ctrl?.OnPanelActivated("PanelView.Activate");
            }
            catch (Exception ex)
            {
                MelonLogger.Warning($"[BoneGuiOverhaul] PanelView.Activate hook warning: {ex.Message}");
            }
        }
    }

    [HarmonyPatch(typeof(PopUpMenuView))]
    public static class PopUpMenuViewPatches
    {
        [HarmonyPatch(nameof(PopUpMenuView.AddAvatarsMenu))]
        [HarmonyPostfix]
        public static void AddAvatarsMenu_Postfix(PopUpMenuView __instance)
        {
            try
            {
                if (__instance != null && __instance.avatarsPanelView != null)
                    AvatarMenuPatchHelper.GetOrCreateController(__instance.avatarsPanelView);
            }
            catch { }
        }

        /// <summary>
        /// While our overhauled PopUpMenu Avatar menu is open:
        /// - B button (Right B / Left Y) closes the UI and NEVER selects/clicks UI buttons.
        /// - Trigger ONLY selects/clicks UI buttons and NEVER closes the UI when pointing outside.
        /// </summary>
        [HarmonyPatch(nameof(PopUpMenuView.Trigger))]
        [HarmonyPrefix]
        public static bool Trigger_Prefix(PopUpMenuView __instance, bool isDown, bool isSecondaryDown)
        {
            try
            {
                if (__instance == null || __instance.avatarsPanelView == null) return true;
                if (!__instance.avatarsPanelView.IsActive) return true;

                var ctrl = __instance.avatarsPanelView.gameObject.GetComponent<AvatarMenuController>();
                if (ctrl == null || !ctrl.ShouldBeActive()) return true;

                // B button closes the UI (after brief open debounce) and is NEVER allowed to click/select UI elements
                if (AvatarMenuPatchHelper.IsBButtonDown())
                {
                    if (Time.unscaledTime - ctrl.LastActivatedTime > 0.25f)
                        AvatarMenuPatchHelper.ClosePopUpExplicitly(__instance, __instance.avatarsPanelView);
                    return false;
                }
                if (AvatarMenuPatchHelper.IsBButtonHeld())
                    return false;

                // Block trigger-down miss-clicks outside UI; Deactivate_Prefix also blocks any close on trigger release
                // while still letting trigger release reach VRStandaloneInputModule cleanly so drag-offs never stick.
                if (Config.ModConfig.KeepPopUpOpenOnMissClick.Value && isDown && !VRStandaloneInputModule.hasHitUIElement)
                    return false;
            }
            catch { }
            return true;
        }

        /// <summary>
        /// Guarantees Trigger miss-clicks (whether on press, release, or via UIControllerInput) can NEVER close
        /// the overhauled PopUpMenu Avatar menu; only explicit closes (B button, red X, or ClosePopupOnEquip) pass.
        /// </summary>
        [HarmonyPatch(nameof(PopUpMenuView.Deactivate))]
        [HarmonyPrefix]
        public static bool Deactivate_Prefix(PopUpMenuView __instance)
        {
            try
            {
                if (AvatarMenuPatchHelper.AllowExplicitClose) return true;
                if (!Config.ModConfig.KeepPopUpOpenOnMissClick.Value) return true;
                if (Player.RigManager == null) return true;
                if (__instance == null || !__instance.isActive || __instance.avatarsPanelView == null) return true;
                if (!__instance.avatarsPanelView.IsActive) return true;

                var ctrl = __instance.avatarsPanelView.gameObject.GetComponent<AvatarMenuController>();
                if (ctrl == null || !ctrl.ShouldBeActive()) return true;

                // Allow only if B button actually triggered the close
                if (AvatarMenuPatchHelper.IsBButtonDown() && Time.unscaledTime - ctrl.LastActivatedTime > 0.25f)
                    return true;

                return false;
            }
            catch { }
            return true;
        }
    }
}
