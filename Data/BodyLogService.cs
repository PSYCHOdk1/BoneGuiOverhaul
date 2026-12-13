using System;
using Il2CppSLZ.Bonelab;
using Il2CppSLZ.Bonelab.SaveData;
using Il2CppSLZ.Marrow.SaveData;
using Il2CppSLZ.Marrow.Warehouse;
using Il2CppSLZ.UI;
using MelonLoader;
using UnityEngine;

namespace BoneGuiOverhaul.Data
{
    /// <summary>
    /// Reads and edits the 6 BodyLog favorite avatar slots from ANYWHERE (both PopUpMenu and BodyMall),
    /// persisting to BONELAB's ActiveSave and live-syncing any PullCordDevice and AvatarsPanelView in the scene.
    /// </summary>
    public static class BodyLogService
    {
        public const int SlotCount = 6;
        public static event Action OnSlotsChanged;

        public static string[] GetSlots()
        {
            var result = new string[SlotCount];
            try
            {
                var favs = DataManager.ActiveSave?.PlayerSettings?.FavoriteAvatars;
                if (favs != null)
                {
                    int n = Math.Min(SlotCount, favs.Count);
                    for (int i = 0; i < n; i++)
                        result[i] = favs[i];
                }
            }
            catch (Exception ex)
            {
                MelonLogger.Warning($"[BoneGuiOverhaul] Failed reading BodyLog slots: {ex.Message}");
            }

            // Fallback to PullCordDevice refs if save list was empty
            bool anyFilled = false;
            for (int i = 0; i < SlotCount; i++)
                if (!string.IsNullOrEmpty(result[i])) { anyFilled = true; break; }

            if (!anyFilled)
            {
                try
                {
                    var pcd = UnityEngine.Object.FindObjectOfType<PullCordDevice>();
                    if (pcd != null && pcd.avatarCrateRefs != null)
                    {
                        int n = Math.Min(SlotCount, pcd.avatarCrateRefs.Length);
                        for (int i = 0; i < n; i++)
                        {
                            var r = pcd.avatarCrateRefs[i];
                            if (r != null && r.Barcode != null)
                                result[i] = r.Barcode.ID;
                        }
                    }
                }
                catch { }
            }

            return result;
        }

        public static int FindSlotForBarcode(string barcode)
        {
            if (string.IsNullOrEmpty(barcode)) return -1;
            var slots = GetSlots();
            for (int i = 0; i < slots.Length; i++)
            {
                if (string.Equals(slots[i], barcode, StringComparison.OrdinalIgnoreCase))
                    return i;
            }
            return -1;
        }

        public static bool SetSlot(int slotIndex, string barcode)
        {
            if (slotIndex < 0 || slotIndex >= SlotCount || string.IsNullOrEmpty(barcode))
                return false;

            try
            {
                var settings = DataManager.ActiveSave?.PlayerSettings;
                if (settings == null)
                {
                    MelonLogger.Warning("[BoneGuiOverhaul] Cannot edit BodyLog: DataManager.ActiveSave.PlayerSettings is null.");
                    return false;
                }

                var favs = settings.FavoriteAvatars;
                if (favs == null)
                {
                    favs = new Il2CppSystem.Collections.Generic.List<string>();
                    settings.FavoriteAvatars = favs;
                }

                while (favs.Count < SlotCount)
                    favs.Add(string.Empty);

                favs[slotIndex] = barcode;

                // Persist to BONELAB save file
                try
                {
                    DataManager.TrySaveActiveSave(SaveFlags.DefaultAndPlayerSettingsAndUnlocks);
                }
                catch (Exception saveEx)
                {
                    MelonLogger.Warning($"[BoneGuiOverhaul] TrySaveActiveSave warning: {saveEx.Message}");
                }

                // Live-sync all PullCordDevice instances (wrist BodyLog!)
                SyncPullCordDevices(slotIndex, barcode);

                // Live-sync all AvatarsPanelView instances (including BodyMall!)
                SyncAvatarPanels();

                OnSlotsChanged?.Invoke();
                return true;
            }
            catch (Exception ex)
            {
                MelonLogger.Error($"[BoneGuiOverhaul] Failed setting BodyLog slot {slotIndex}: {ex}");
                return false;
            }
        }

        private static void SyncPullCordDevices(int slotIndex, string barcode)
        {
            try
            {
                var devices = UnityEngine.Object.FindObjectsOfType<PullCordDevice>(true);
                if (devices == null) return;

                foreach (var pcd in devices)
                {
                    if (pcd == null) continue;
                    try
                    {
                        if (pcd.avatarCrateRefs != null && slotIndex < pcd.avatarCrateRefs.Length)
                        {
                            pcd.avatarCrateRefs[slotIndex] = new AvatarCrateReference(barcode);
                        }
                        pcd.LoadFavoriteAvatars();
                        pcd.UpdateAllPreviewMeshes();
                    }
                    catch (Exception ex)
                    {
                        MelonLogger.Warning($"[BoneGuiOverhaul] PullCordDevice sync warning: {ex.Message}");
                    }
                }
            }
            catch { }
        }

        private static void SyncAvatarPanels()
        {
            try
            {
                var panels = UnityEngine.Object.FindObjectsOfType<AvatarsPanelView>(true);
                if (panels == null) return;

                foreach (var apv in panels)
                {
                    if (apv == null) continue;
                    try
                    {
                        apv.LoadFavoriteAvatars();
                    }
                    catch { }
                }
            }
            catch { }
        }
    }
}
