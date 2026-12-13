using System;
using BoneGuiOverhaul.Config;
using BoneGuiOverhaul.Data;
using BoneGuiOverhaul.Icons;
using BoneLib;
using BoneLib.BoneMenu;
using Il2CppSLZ.Marrow.Warehouse;
using SlzAvatar = Il2CppSLZ.VRMK.Avatar;
using MelonLoader;
using UnityEngine;

[assembly: MelonInfo(typeof(BoneGuiOverhaul.ModMain), "BoneGUI Overhaul", "0.1.0", "BoneGuiOverhaul")]
[assembly: MelonGame("Stress Level Zero", "BONELAB")]

namespace BoneGuiOverhaul
{
    public class ModMain : MelonMod
    {
        private static Page _boneMenuPage;

        public override void OnInitializeMelon()
        {
            ModConfig.Initialize();
            AvatarUserDataStore.Load();
            AvatarIconService.Initialize();

            SetupBoneMenu();

            Hooking.OnWarehouseReady += OnWarehouseReady;
            Hooking.OnUIRigCreated += OnUIRigCreated;
            Hooking.OnSwitchAvatarPostfix += OnSwitchAvatarPostfix;
            Hooking.OnLevelLoaded += _ =>
            {
                PortraitStudioBehaviour.EnsureInstance();
                AttachToPopUpAvatarPanel();
                if (!AvatarCatalogService.IsIndexed && AssetWarehouse.Instance != null && AssetWarehouse.ready)
                    AvatarCatalogService.RebuildIndex();
            };

            MelonLogger.Msg("[BoneGuiOverhaul] Initialized v0.1.0 (Avatar Menu Overhaul + Anywhere BodyLog Editor).");
        }

        public override void OnApplicationQuit()
        {
            AvatarUserDataStore.SaveIfDirty();
        }

        private static void OnUIRigCreated()
        {
            AttachToPopUpAvatarPanel();
        }

        private static void AttachToPopUpAvatarPanel()
        {
            try
            {
                var apv = Player.UIRig?.popUpMenu?.avatarsPanelView;
                if (apv != null)
                {
                    var ctrl = Panels.AvatarMenuPatchHelper.GetOrCreateController(apv);
                    MelonLogger.Msg($"[BoneGuiOverhaul] Attached controller to PopUpMenu AvatarsPanelView ({apv.name}, active={apv.gameObject.activeInHierarchy}).");
                    if (apv.gameObject.activeInHierarchy && apv.IsActive)
                        ctrl?.OnPanelActivated("AttachToPopUp");
                }
            }
            catch (Exception ex)
            {
                MelonLogger.Warning($"[BoneGuiOverhaul] AttachToPopUpAvatarPanel warning: {ex.Message}");
            }
        }

        private static void OnWarehouseReady()
        {
            try
            {
                AvatarCatalogService.RebuildIndex();
                if (AssetWarehouse.Instance != null)
                {
                    AssetWarehouse.Instance.OnPalletAdded += (Il2CppSystem.Action<Barcode>)(_ =>
                    {
                        AvatarCatalogService.RebuildIndex();
                    });
                }
            }
            catch (Exception ex)
            {
                MelonLogger.Warning($"[BoneGuiOverhaul] OnWarehouseReady warning: {ex.Message}");
            }
        }

        private static void OnSwitchAvatarPostfix(SlzAvatar newAvatar)
        {
            try
            {
                string barcode = Player.RigManager != null ? Player.RigManager.avatarID : null;
                if (string.IsNullOrEmpty(barcode)) return;

                // Extract exact stats immediately for free from the live equipped avatar!
                var stats = PortraitStudioBehaviour.ExtractStatsFromAvatar(newAvatar, allowPrecompute: false);
                if (stats != null)
                    AvatarUserDataStore.SetStats(barcode, stats, saveImmediately: false);

                AvatarUserDataStore.RecordEquip(barcode);

                // Opportunistically enqueue portrait capture while its bundle is hot in memory
                var entry = AvatarCatalogService.GetByBarcode(barcode);
                if (entry != null && ModConfig.LazyBakeVisibleIcons.Value)
                    PortraitStudioBehaviour.Instance.EnqueueIfNeeded(entry);
            }
            catch { }
        }

        private static void SetupBoneMenu()
        {
            try
            {
                _boneMenuPage = Page.Root.CreatePage("BoneGUI Overhaul", new Color(0.22f, 0.74f, 0.97f));

                _boneMenuPage.CreateBool("Overhaul Avatar PopUp", Color.white, ModConfig.EnableAvatarOverhaul.Value, v =>
                {
                    ModConfig.EnableAvatarOverhaul.Value = v;
                    ModConfig.Save();
                });

                _boneMenuPage.CreateBool("Overhaul BodyMall Screen", Color.white, ModConfig.EnableBodyMallOverhaul.Value, v =>
                {
                    ModConfig.EnableBodyMallOverhaul.Value = v;
                    ModConfig.Save();
                });

                _boneMenuPage.CreateBool("1-Click Quick Equip", Color.white, ModConfig.QuickEquipOnClick.Value, v =>
                {
                    ModConfig.QuickEquipOnClick.Value = v;
                    ModConfig.Save();
                });

                _boneMenuPage.CreateBool("Auto-Close PopUp On Equip", Color.white, ModConfig.ClosePopupOnEquip.Value, v =>
                {
                    ModConfig.ClosePopupOnEquip.Value = v;
                    ModConfig.Save();
                });

                _boneMenuPage.CreateBool("Thumbstick Page Flip", Color.white, ModConfig.EnableThumbstickPaging.Value, v =>
                {
                    ModConfig.EnableThumbstickPaging.Value = v;
                    ModConfig.Save();
                });

                _boneMenuPage.CreateFloat("PopUpMenu Scale", Color.cyan, ModConfig.PopUpMenuScale.Value, 0.05f, 0.6f, 2.0f, v =>
                {
                    ModConfig.PopUpMenuScale.Value = v;
                    ModConfig.Save();
                });

                _boneMenuPage.CreateBool("Keep PopUp Open On Miss-Click", Color.white, ModConfig.KeepPopUpOpenOnMissClick.Value, v =>
                {
                    ModConfig.KeepPopUpOpenOnMissClick.Value = v;
                    ModConfig.Save();
                });

                _boneMenuPage.CreateFloat("BodyMall Width Fit", Color.cyan, ModConfig.BodyMallWidthScale.Value, 0.05f, 0.6f, 1.8f, v =>
                {
                    ModConfig.BodyMallWidthScale.Value = v;
                    ModConfig.Save();
                });

                _boneMenuPage.CreateFloat("BodyMall Height Fit", Color.cyan, ModConfig.BodyMallHeightScale.Value, 0.05f, 0.6f, 1.8f, v =>
                {
                    ModConfig.BodyMallHeightScale.Value = v;
                    ModConfig.Save();
                });

                _boneMenuPage.CreateEnum("Icon Render Mode", new Color(0.98f, 0.80f, 0.08f), ModConfig.CurrentIconMode, val =>
                {
                    ModConfig.CurrentIconMode = (IconRenderMode)val;
                });

                _boneMenuPage.CreateFunction("Bake Missing Icons + Stats", new Color(0.22f, 0.74f, 0.97f), () =>
                {
                    if (!AvatarCatalogService.IsIndexed) AvatarCatalogService.RebuildIndex();
                    PortraitStudioBehaviour.Instance.StartBatchBakeAll(forceRebake: false);
                });

                _boneMenuPage.CreateFunction("Re-Bake ALL Icons in HD (LOD 0)", new Color(0.98f, 0.80f, 0.08f), () =>
                {
                    if (!AvatarCatalogService.IsIndexed) AvatarCatalogService.RebuildIndex();
                    PortraitStudioBehaviour.Instance.StartBatchBakeAll(forceRebake: true);
                });

                _boneMenuPage.CreateFunction("Cancel Icon Bake", new Color(0.98f, 0.57f, 0.24f), () =>
                {
                    PortraitStudioBehaviour.Instance.CancelBatchBake();
                });

                _boneMenuPage.CreateFunction("Rescan Avatar Warehouse", Color.white, () =>
                {
                    AvatarCatalogService.RebuildIndex();
                });

                _boneMenuPage.CreateFunction("Clear Icon Disk Cache", new Color(0.94f, 0.27f, 0.27f), () =>
                {
                    AvatarIconService.ClearDiskCache();
                });
            }
            catch (Exception ex)
            {
                MelonLogger.Warning($"[BoneGuiOverhaul] Failed setting up BoneMenu page: {ex.Message}");
            }
        }
    }
}
