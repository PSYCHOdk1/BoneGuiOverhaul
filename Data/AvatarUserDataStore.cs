using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using MelonLoader;
using MelonLoader.Utils;

namespace BoneGuiOverhaul.Data
{
    public class AvatarUserDataModel
    {
        public List<string> Favorites { get; set; } = new List<string>();
        public List<string> RecentBarcodes { get; set; } = new List<string>();
        public Dictionary<string, long> LastUsedUtcMs { get; set; } = new Dictionary<string, long>();
        public Dictionary<string, int> UsageCounts { get; set; } = new Dictionary<string, int>();
        public Dictionary<string, AvatarCachedStats> CachedStats { get; set; } = new Dictionary<string, AvatarCachedStats>();
    }

    public static class AvatarUserDataStore
    {
        public static string DataDirectory => Path.Combine(MelonEnvironment.UserDataDirectory, "BoneGuiOverhaul");
        public static string DataFilePath => Path.Combine(DataDirectory, "avatar_userdata.json");

        private static AvatarUserDataModel _model = new AvatarUserDataModel();
        private static readonly HashSet<string> _favoriteSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static bool _dirty;

        public static event Action OnDataChanged;

        public static void Load()
        {
            try
            {
                Directory.CreateDirectory(DataDirectory);
                if (File.Exists(DataFilePath))
                {
                    string json = File.ReadAllText(DataFilePath);
                    var loaded = JsonSerializer.Deserialize<AvatarUserDataModel>(json);
                    if (loaded != null)
                        _model = loaded;
                }
            }
            catch (Exception ex)
            {
                MelonLogger.Warning($"[BoneGuiOverhaul] Failed to load avatar_userdata.json: {ex.Message}");
                _model = new AvatarUserDataModel();
            }

            _model.Favorites ??= new List<string>();
            _model.RecentBarcodes ??= new List<string>();
            _model.LastUsedUtcMs ??= new Dictionary<string, long>();
            _model.UsageCounts ??= new Dictionary<string, int>();
            _model.CachedStats ??= new Dictionary<string, AvatarCachedStats>();

            _favoriteSet.Clear();
            foreach (var b in _model.Favorites)
            {
                if (!string.IsNullOrEmpty(b))
                    _favoriteSet.Add(b);
            }
        }

        public static void Save(bool notify = true)
        {
            try
            {
                SanitizeAllStats();
                Directory.CreateDirectory(DataDirectory);
                var opts = new JsonSerializerOptions { WriteIndented = true };
                string json = JsonSerializer.Serialize(_model, opts);
                File.WriteAllText(DataFilePath, json);
                _dirty = false;
            }
            catch (Exception ex)
            {
                MelonLogger.Warning($"[BoneGuiOverhaul] Failed to save avatar_userdata.json: {ex.Message}");
            }

            if (notify)
                OnDataChanged?.Invoke();
        }

        public static float SanitizeFloat(float value, float fallback = 0f, float max = 100f)
        {
            if (float.IsNaN(value) || float.IsInfinity(value) || value < 0f)
                return fallback;
            return value > max ? max : value;
        }

        public static AvatarCachedStats SanitizeStats(AvatarCachedStats stats)
        {
            if (stats == null) return null;
            stats.Height = SanitizeFloat(stats.Height, 0f, 50f);
            stats.EyeHeight = SanitizeFloat(stats.EyeHeight, 0f, 50f);
            stats.Mass = SanitizeFloat(stats.Mass, 0f, 50000f);
            stats.StrengthUpper = SanitizeFloat(stats.StrengthUpper, 0f, 50f);
            stats.StrengthLower = SanitizeFloat(stats.StrengthLower, 0f, 50f);
            stats.Agility = SanitizeFloat(stats.Agility, 0f, 50f);
            stats.Speed = SanitizeFloat(stats.Speed, 0f, 50f);
            stats.Vitality = SanitizeFloat(stats.Vitality, 0f, 50f);
            stats.Intelligence = SanitizeFloat(stats.Intelligence, 0f, 50f);
            return stats;
        }

        private static void SanitizeAllStats()
        {
            if (_model?.CachedStats == null) return;
            foreach (var kv in _model.CachedStats)
                SanitizeStats(kv.Value);
        }

        public static void SaveIfDirty()
        {
            if (_dirty) Save(false);
        }

        public static bool IsFavorite(string barcode)
        {
            return !string.IsNullOrEmpty(barcode) && _favoriteSet.Contains(barcode);
        }

        public static bool ToggleFavorite(string barcode)
        {
            if (string.IsNullOrEmpty(barcode)) return false;

            bool nowFav;
            if (_favoriteSet.Contains(barcode))
            {
                _favoriteSet.Remove(barcode);
                _model.Favorites.RemoveAll(x => string.Equals(x, barcode, StringComparison.OrdinalIgnoreCase));
                nowFav = false;
            }
            else
            {
                _favoriteSet.Add(barcode);
                _model.Favorites.Add(barcode);
                nowFav = true;
            }

            Save(true);
            return nowFav;
        }

        public static void RecordEquip(string barcode)
        {
            if (string.IsNullOrEmpty(barcode)) return;

            long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            _model.LastUsedUtcMs[barcode] = now;

            if (_model.UsageCounts.TryGetValue(barcode, out int count))
                _model.UsageCounts[barcode] = count + 1;
            else
                _model.UsageCounts[barcode] = 1;

            _model.RecentBarcodes.RemoveAll(x => string.Equals(x, barcode, StringComparison.OrdinalIgnoreCase));
            _model.RecentBarcodes.Insert(0, barcode);
            if (_model.RecentBarcodes.Count > 60)
                _model.RecentBarcodes.RemoveRange(60, _model.RecentBarcodes.Count - 60);

            Save(true);
        }

        public static long GetLastUsedMs(string barcode)
        {
            if (string.IsNullOrEmpty(barcode)) return 0;
            return _model.LastUsedUtcMs.TryGetValue(barcode, out long v) ? v : 0;
        }

        public static int GetUsageCount(string barcode)
        {
            if (string.IsNullOrEmpty(barcode)) return 0;
            return _model.UsageCounts.TryGetValue(barcode, out int v) ? v : 0;
        }

        public static IReadOnlyList<string> GetRecentBarcodes() => _model.RecentBarcodes;

        public static AvatarCachedStats GetStats(string barcode)
        {
            if (string.IsNullOrEmpty(barcode)) return null;
            return _model.CachedStats.TryGetValue(barcode, out var s) && s != null && s.Valid ? s : null;
        }

        public static void SetStats(string barcode, AvatarCachedStats stats, bool saveImmediately = false)
        {
            if (string.IsNullOrEmpty(barcode) || stats == null) return;
            SanitizeStats(stats);
            if (!stats.Valid) return;

            // Never overwrite valid full stats with incomplete/zeroed stats
            if (_model.CachedStats.TryGetValue(barcode, out var existing) && existing != null && existing.HasFullStats && !stats.HasFullStats)
                return;

            _model.CachedStats[barcode] = stats;
            _dirty = true;
            if (saveImmediately)
                Save(false);
        }

        public static void NotifyChanged()
        {
            OnDataChanged?.Invoke();
        }

        public static int CachedStatsCount
        {
            get
            {
                int count = 0;
                foreach (var s in _model.CachedStats.Values)
                    if (s != null && s.HasFullStats) count++;
                return count;
            }
        }
    }
}
