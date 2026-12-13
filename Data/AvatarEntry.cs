using System;
using System.Collections.Generic;
using Il2CppSLZ.Marrow.Warehouse;

namespace BoneGuiOverhaul.Data
{
    public enum AvatarTab
    {
        All = 0,
        Favorites = 1,
        Recent = 2,
        BuiltIn = 3,
        Modded = 4,
        Packs = 5,
        Tags = 6
    }

    public enum AvatarSortMode
    {
        Name = 0,
        RecentlyUsed = 1,
        MostUsed = 2,
        InstallDate = 3,
        Pack = 4,
        Author = 5,
        Height = 6,
        Strength = 7,
        Speed = 8,
        Agility = 9,
        Mass = 10
    }

    public enum HeightFilterPreset
    {
        Any = 0,
        Tiny = 1,      // < 1.25m
        Standard = 2,  // 1.25m - 2.05m
        Giant = 3      // > 2.05m
    }

    public enum SourceFilterPreset
    {
        All = 0,
        BuiltInOnly = 1,
        ModdedOnly = 2
    }

    public class AvatarCachedStats
    {
        public float Height { get; set; }
        public float EyeHeight { get; set; }
        public float Mass { get; set; }
        public float StrengthUpper { get; set; }
        public float StrengthLower { get; set; }
        public float Agility { get; set; }
        public float Speed { get; set; }
        public float Vitality { get; set; }
        public float Intelligence { get; set; }
        public bool Valid => Height > 0.05f || Mass > 0.05f;
        public bool HasFullStats => Mass > 0.1f && StrengthUpper > 0.01f && Speed > 0.01f;
    }

    public class AvatarEntry
    {
        public AvatarCrate Crate;
        public string Barcode;
        public string Title;
        public string SortTitle;
        public string Description;
        public string PalletBarcode;
        public string PalletTitle;
        public string Author;
        public bool IsInternal;
        public bool IsUnlockable;
        public bool IsUnlocked;
        public bool IsRedacted;
        public long InstalledTimestampMs;
        public List<string> CleanTags = new List<string>();
        public string SearchBlob;
        public string Initials;
    }

    public class PalletGroupEntry
    {
        public string PalletBarcode;
        public string PalletTitle;
        public string Author;
        public bool IsInternal;
        public long InstalledTimestampMs;
        public List<AvatarEntry> Avatars = new List<AvatarEntry>();
        public AvatarEntry Representative => Avatars.Count > 0 ? Avatars[0] : null;
    }

    public class AvatarFilterState
    {
        public AvatarTab ActiveTab = AvatarTab.All;
        public string SearchQuery = string.Empty;
        public SourceFilterPreset SourceFilter = SourceFilterPreset.All;
        public HeightFilterPreset HeightFilter = HeightFilterPreset.Any;
        public bool ShowLocked = false;
        public string SelectedPackBarcode = null;
        public string SelectedTag = null;
        public AvatarSortMode SortMode = AvatarSortMode.Pack;
        public bool SortAscending = true;
    }
}
