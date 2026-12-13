using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Il2CppSLZ.Bonelab.SaveData;
using Il2CppSLZ.Marrow.Warehouse;
using MelonLoader;

namespace BoneGuiOverhaul.Data
{
    public static class AvatarCatalogService
    {
        private static readonly List<AvatarEntry> _allAvatars = new List<AvatarEntry>();
        private static readonly Dictionary<string, AvatarEntry> _byBarcode = new Dictionary<string, AvatarEntry>(StringComparer.OrdinalIgnoreCase);
        private static readonly List<PalletGroupEntry> _packs = new List<PalletGroupEntry>();
        private static readonly List<KeyValuePair<string, int>> _tagCounts = new List<KeyValuePair<string, int>>();

        private static readonly HashSet<string> NoiseTags = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "avatar", "avatars", "name", "none", "null", "default", "mod", "bonelab", "marrow", "(())", "()"
        };

        private static readonly Regex StripLeadingSymbols = new Regex(@"^[\(\[\{][^\]\)\}]{0,8}[\)\]\}]\s*|^[^A-Za-z0-9]+", RegexOptions.Compiled);

        public static IReadOnlyList<AvatarEntry> AllAvatars => _allAvatars;
        public static IReadOnlyList<PalletGroupEntry> Packs => _packs;
        public static IReadOnlyList<KeyValuePair<string, int>> TagCounts => _tagCounts;
        public static bool IsIndexed => _allAvatars.Count > 0;

        public static event Action OnCatalogRebuilt;

        public static AvatarEntry GetByBarcode(string barcode)
        {
            if (string.IsNullOrEmpty(barcode)) return null;
            return _byBarcode.TryGetValue(barcode, out var entry) ? entry : null;
        }

        public static void RebuildIndex()
        {
            _allAvatars.Clear();
            _byBarcode.Clear();
            _packs.Clear();
            _tagCounts.Clear();

            var warehouse = AssetWarehouse.Instance;
            if (warehouse == null)
                return;

            PlayerUnlocks unlocks = null;
            try { unlocks = DataManager.ActiveSave?.Unlocks; } catch { }

            var packMap = new Dictionary<string, PalletGroupEntry>(StringComparer.OrdinalIgnoreCase);
            var tagFreq = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var palletDateCache = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);

            try
            {
                var crates = warehouse.GetCrates();
                if (crates == null) return;

                for (int i = 0; i < crates.Count; i++)
                {
                    var crate = crates[i];
                    if (crate == null) continue;

                    var avatarCrate = crate.TryCast<AvatarCrate>();
                    if (avatarCrate == null) continue;
                    if (avatarCrate.Redacted) continue;

                    string barcode = avatarCrate.Barcode != null ? avatarCrate.Barcode.ID : null;
                    if (string.IsNullOrEmpty(barcode) || _byBarcode.ContainsKey(barcode))
                        continue;

                    var pallet = avatarCrate.Pallet;
                    string palletBarcode = pallet != null && pallet.Barcode != null ? pallet.Barcode.ID : "unknown.pallet";
                    string palletTitle = pallet != null && !string.IsNullOrWhiteSpace(pallet.Title) ? pallet.Title.Trim() : "Unknown Pack";
                    string author = pallet != null && !string.IsNullOrWhiteSpace(pallet.Author) ? pallet.Author.Trim() : "Unknown";
                    bool isInternal = pallet != null && pallet.Internal;

                    long installedMs = GetPalletInstalledMs(warehouse, pallet, palletBarcode, palletDateCache);

                    bool unlockable = avatarCrate.Unlockable;
                    bool unlocked = true;
                    if (unlockable && unlocks != null)
                    {
                        try { unlocked = unlocks.UnlockCountForBarcode(avatarCrate.Barcode) > 0; }
                        catch { unlocked = true; }
                    }

                    string title = !string.IsNullOrWhiteSpace(avatarCrate.Title) ? avatarCrate.Title.Trim() : barcode;
                    string sortTitle = NormalizeForSort(title);

                    var entry = new AvatarEntry
                    {
                        Crate = avatarCrate,
                        Barcode = barcode,
                        Title = title,
                        SortTitle = sortTitle,
                        Description = avatarCrate.Description ?? string.Empty,
                        PalletBarcode = palletBarcode,
                        PalletTitle = palletTitle,
                        Author = author,
                        IsInternal = isInternal,
                        IsUnlockable = unlockable,
                        IsUnlocked = unlocked,
                        IsRedacted = avatarCrate.Redacted,
                        InstalledTimestampMs = installedMs,
                        Initials = ComputeInitials(sortTitle)
                    };

                    // Clean tags
                    if (avatarCrate.Tags != null)
                    {
                        for (int t = 0; t < avatarCrate.Tags.Count; t++)
                        {
                            string raw = avatarCrate.Tags[t];
                            string clean = CleanTag(raw);
                            if (clean == null) continue;
                            if (!entry.CleanTags.Contains(clean, StringComparer.OrdinalIgnoreCase))
                            {
                                entry.CleanTags.Add(clean);
                                if (tagFreq.TryGetValue(clean, out int c)) tagFreq[clean] = c + 1;
                                else tagFreq[clean] = 1;
                            }
                        }
                    }

                    var sb = new StringBuilder(128);
                    sb.Append(entry.Title).Append(' ')
                      .Append(entry.PalletTitle).Append(' ')
                      .Append(entry.Author).Append(' ')
                      .Append(entry.Barcode);
                    foreach (var tg in entry.CleanTags)
                        sb.Append(' ').Append(tg);
                    entry.SearchBlob = sb.ToString().ToLowerInvariant();

                    _allAvatars.Add(entry);
                    _byBarcode[barcode] = entry;

                    if (!packMap.TryGetValue(palletBarcode, out var pack))
                    {
                        pack = new PalletGroupEntry
                        {
                            PalletBarcode = palletBarcode,
                            PalletTitle = palletTitle,
                            Author = author,
                            IsInternal = isInternal,
                            InstalledTimestampMs = installedMs
                        };
                        packMap[palletBarcode] = pack;
                    }
                    pack.Avatars.Add(entry);
                }
            }
            catch (Exception ex)
            {
                MelonLogger.Error($"[BoneGuiOverhaul] Error indexing AvatarCrates: {ex}");
            }

            foreach (var p in packMap.Values)
            {
                p.Avatars.Sort((a, b) => string.Compare(a.SortTitle, b.SortTitle, StringComparison.OrdinalIgnoreCase));
                _packs.Add(p);
            }
            _packs.Sort((a, b) => string.Compare(a.PalletTitle, b.PalletTitle, StringComparison.OrdinalIgnoreCase));

            foreach (var kv in tagFreq.OrderByDescending(k => k.Value).ThenBy(k => k.Key, StringComparer.OrdinalIgnoreCase))
                _tagCounts.Add(kv);

            MelonLogger.Msg($"[BoneGuiOverhaul] Indexed {_allAvatars.Count} avatars across {_packs.Count} packs ({_tagCounts.Count} clean tags).");
            OnCatalogRebuilt?.Invoke();
        }

        public static List<AvatarEntry> QueryAvatars(AvatarFilterState state)
        {
            var results = new List<AvatarEntry>(_allAvatars.Count);
            var bodyLogSlots = BodyLogService.GetSlots();
            var bodyLogSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var s in bodyLogSlots)
                if (!string.IsNullOrEmpty(s)) bodyLogSet.Add(s);

            string[] searchTokens = null;
            if (!string.IsNullOrWhiteSpace(state.SearchQuery))
            {
                searchTokens = state.SearchQuery
                    .Trim()
                    .ToLowerInvariant()
                    .Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            }

            for (int i = 0; i < _allAvatars.Count; i++)
            {
                var a = _allAvatars[i];

                if (!state.ShowLocked && !a.IsUnlocked)
                    continue;

                // Tab filter
                switch (state.ActiveTab)
                {
                    case AvatarTab.Favorites:
                        if (!AvatarUserDataStore.IsFavorite(a.Barcode) && !bodyLogSet.Contains(a.Barcode))
                            continue;
                        break;
                    case AvatarTab.Recent:
                        if (AvatarUserDataStore.GetLastUsedMs(a.Barcode) <= 0)
                            continue;
                        break;
                    case AvatarTab.BuiltIn:
                        if (!a.IsInternal) continue;
                        break;
                    case AvatarTab.Modded:
                        if (a.IsInternal) continue;
                        break;
                    case AvatarTab.Packs:
                        if (!string.IsNullOrEmpty(state.SelectedPackBarcode) &&
                            !string.Equals(a.PalletBarcode, state.SelectedPackBarcode, StringComparison.OrdinalIgnoreCase))
                            continue;
                        break;
                    case AvatarTab.Tags:
                        if (!string.IsNullOrEmpty(state.SelectedTag) &&
                            !a.CleanTags.Any(t => string.Equals(t, state.SelectedTag, StringComparison.OrdinalIgnoreCase)))
                            continue;
                        break;
                }

                // Source chip filter (composable on any tab)
                if (state.SourceFilter == SourceFilterPreset.BuiltInOnly && !a.IsInternal)
                    continue;
                if (state.SourceFilter == SourceFilterPreset.ModdedOnly && a.IsInternal)
                    continue;

                // Height preset filter (only match avatars with real computed stats, not default 1.75m placeholders)
                if (state.HeightFilter != HeightFilterPreset.Any)
                {
                    var stats = AvatarUserDataStore.GetStats(a.Barcode);
                    if (stats == null || !stats.HasFullStats) continue;
                    if (state.HeightFilter == HeightFilterPreset.Tiny && stats.Height >= 1.25f) continue;
                    if (state.HeightFilter == HeightFilterPreset.Standard && (stats.Height < 1.25f || stats.Height > 2.05f)) continue;
                    if (state.HeightFilter == HeightFilterPreset.Giant && stats.Height <= 2.05f) continue;
                }

                // Multi-token AND search
                if (searchTokens != null)
                {
                    bool matchedAll = true;
                    for (int t = 0; t < searchTokens.Length; t++)
                    {
                        if (!a.SearchBlob.Contains(searchTokens[t], StringComparison.Ordinal))
                        {
                            matchedAll = false;
                            break;
                        }
                    }
                    if (!matchedAll) continue;
                }

                results.Add(a);
            }

            SortAvatars(results, state, bodyLogSlots);
            return results;
        }

        public static List<PalletGroupEntry> QueryPacks(string searchQuery, bool showLocked)
        {
            string q = searchQuery?.Trim().ToLowerInvariant();
            var list = new List<PalletGroupEntry>();
            for (int i = 0; i < _packs.Count; i++)
            {
                var p = _packs[i];
                if (!showLocked && !p.Avatars.Any(a => a.IsUnlocked))
                    continue;

                if (!string.IsNullOrEmpty(q))
                {
                    bool match = p.PalletTitle.ToLowerInvariant().Contains(q)
                              || p.Author.ToLowerInvariant().Contains(q)
                              || p.Avatars.Any(a => a.SearchBlob.Contains(q));
                    if (!match) continue;
                }
                list.Add(p);
            }
            return list;
        }

        private static void SortAvatars(List<AvatarEntry> list, AvatarFilterState state, string[] bodyLogSlots)
        {
            // On Favorites tab, pin BodyLog slots 1..6 to the very top
            Dictionary<string, int> slotOrder = null;
            if (state.ActiveTab == AvatarTab.Favorites)
            {
                slotOrder = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < bodyLogSlots.Length; i++)
                    if (!string.IsNullOrEmpty(bodyLogSlots[i]) && !slotOrder.ContainsKey(bodyLogSlots[i]))
                        slotOrder[bodyLogSlots[i]] = i;
            }

            // Recent tab defaults to most-recently-used when using the default Pack/Name sort
            var effectiveSort = state.ActiveTab == AvatarTab.Recent && (state.SortMode == AvatarSortMode.Pack || state.SortMode == AvatarSortMode.Name)
                ? AvatarSortMode.RecentlyUsed
                : state.SortMode;

            int dir = state.SortAscending ? 1 : -1;

            list.Sort((a, b) =>
            {
                if (slotOrder != null)
                {
                    bool aIn = slotOrder.TryGetValue(a.Barcode, out int aIdx);
                    bool bIn = slotOrder.TryGetValue(b.Barcode, out int bIdx);
                    if (aIn && bIn) return aIdx.CompareTo(bIdx);
                    if (aIn) return -1;
                    if (bIn) return 1;
                }

                int cmp = effectiveSort switch
                {
                    AvatarSortMode.Name => dir * string.Compare(a.SortTitle, b.SortTitle, StringComparison.OrdinalIgnoreCase),
                    AvatarSortMode.RecentlyUsed => -dir * AvatarUserDataStore.GetLastUsedMs(a.Barcode).CompareTo(AvatarUserDataStore.GetLastUsedMs(b.Barcode)),
                    AvatarSortMode.MostUsed => -dir * AvatarUserDataStore.GetUsageCount(a.Barcode).CompareTo(AvatarUserDataStore.GetUsageCount(b.Barcode)),
                    AvatarSortMode.InstallDate => -dir * a.InstalledTimestampMs.CompareTo(b.InstalledTimestampMs),
                    AvatarSortMode.Pack => dir * string.Compare(a.PalletTitle, b.PalletTitle, StringComparison.OrdinalIgnoreCase),
                    AvatarSortMode.Author => dir * string.Compare(a.Author, b.Author, StringComparison.OrdinalIgnoreCase),
                    AvatarSortMode.Height => CompareStat(a, b, s => s.Height, dir),
                    AvatarSortMode.Strength => CompareStat(a, b, s => s.StrengthUpper, dir),
                    AvatarSortMode.Speed => CompareStat(a, b, s => s.Speed, dir),
                    AvatarSortMode.Agility => CompareStat(a, b, s => s.Agility, dir),
                    AvatarSortMode.Mass => CompareStat(a, b, s => s.Mass, dir),
                    _ => dir * string.Compare(a.SortTitle, b.SortTitle, StringComparison.OrdinalIgnoreCase)
                };

                if (cmp != 0) return cmp;
                return string.Compare(a.SortTitle, b.SortTitle, StringComparison.OrdinalIgnoreCase);
            });
        }

        private static int CompareStat(AvatarEntry a, AvatarEntry b, Func<AvatarCachedStats, float> selector, int dir)
        {
            var sa = AvatarUserDataStore.GetStats(a.Barcode);
            var sb = AvatarUserDataStore.GetStats(b.Barcode);
            bool aValid = sa != null && sa.HasFullStats;
            bool bValid = sb != null && sb.HasFullStats;
            if (!aValid && !bValid) return 0;
            if (!aValid) return 1;  // Always push uncomputed stats to the bottom
            if (!bValid) return -1;
            return -dir * selector(sa).CompareTo(selector(sb));
        }

        private static long GetPalletInstalledMs(AssetWarehouse warehouse, Pallet pallet, string palletBarcode, Dictionary<string, long> cache)
        {
            if (cache.TryGetValue(palletBarcode, out long cached))
                return cached;

            long ts = 0;
            try
            {
                if (pallet != null && pallet.Barcode != null)
                {
                    PalletManifest manifest = null;
                    if (warehouse.TryGetPalletManifest(pallet.Barcode, out manifest) && manifest != null)
                    {
                        if (!long.TryParse(manifest.UpdatedDate, out ts) || ts <= 0)
                            long.TryParse(manifest.InstalledDate, out ts);
                    }
                }
            }
            catch { }

            cache[palletBarcode] = ts;
            return ts;
        }

        private static string CleanTag(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return null;
            string trimmed = raw.Trim();
            if (trimmed.Length < 2) return null;
            if (NoiseTags.Contains(trimmed)) return null;

            bool hasAlphaNum = false;
            for (int i = 0; i < trimmed.Length; i++)
            {
                if (char.IsLetterOrDigit(trimmed[i])) { hasAlphaNum = true; break; }
            }
            return hasAlphaNum ? trimmed : null;
        }

        private static string NormalizeForSort(string title)
        {
            if (string.IsNullOrWhiteSpace(title)) return string.Empty;
            string stripped = StripLeadingSymbols.Replace(title, string.Empty).Trim();
            return string.IsNullOrEmpty(stripped) ? title.Trim() : stripped;
        }

        private static string ComputeInitials(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return "AV";
            var parts = name.Split(new[] { ' ', '_', '-', '.' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length >= 2)
                return (char.ToUpperInvariant(parts[0][0]).ToString() + char.ToUpperInvariant(parts[1][0]).ToString());

            string single = parts.Length == 1 ? parts[0] : name;
            return single.Length >= 2
                ? single.Substring(0, 2).ToUpperInvariant()
                : single.ToUpperInvariant();
        }
    }
}
