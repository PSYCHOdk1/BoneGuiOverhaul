using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using BoneGuiOverhaul.Config;
using BoneGuiOverhaul.Data;
using MelonLoader;
using UnityEngine;

namespace BoneGuiOverhaul.Icons
{
    public static class AvatarIconService
    {
        private const int MaxInMemorySprites = 512;

        public static string CustomIconsDir => Path.Combine(AvatarUserDataStore.DataDirectory, "CustomIcons");
        public static string FullCacheDir => Path.Combine(AvatarUserDataStore.DataDirectory, "IconCache");
        public static string LiteCacheDir => Path.Combine(AvatarUserDataStore.DataDirectory, "IconCacheLite");

        private class CachedSpriteNode
        {
            public string Key;
            public Texture2D Texture;
            public Sprite Sprite;
        }

        private static readonly Dictionary<string, LinkedListNode<CachedSpriteNode>> _lruMap =
            new Dictionary<string, LinkedListNode<CachedSpriteNode>>(StringComparer.OrdinalIgnoreCase);
        private static readonly LinkedList<CachedSpriteNode> _lruList = new LinkedList<CachedSpriteNode>();

        private class PendingRawIcon
        {
            public byte[] Rgba;
            public int Width;
            public int Height;
        }

        // In-flight async PNG encodes/writes so visible UI cards decode instantaneously from raw RGBA while disk write finishes off-thread!
        private static readonly ConcurrentDictionary<string, byte[]> _pendingWrites =
            new ConcurrentDictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        private static readonly ConcurrentDictionary<string, PendingRawIcon> _pendingRawWrites =
            new ConcurrentDictionary<string, PendingRawIcon>(StringComparer.OrdinalIgnoreCase);
        private static readonly HashSet<string> _knownDiskPaths =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static bool _diskIndexInitialized;

        public static event Action<string> OnIconReady;
        public static event Action<int, int, bool> OnBatchProgress;

        internal static void RaiseBatchProgress(int done, int total, bool running)
        {
            OnBatchProgress?.Invoke(done, total, running);
        }

        public static void Initialize()
        {
            try
            {
                Directory.CreateDirectory(CustomIconsDir);
                Directory.CreateDirectory(FullCacheDir);
                Directory.CreateDirectory(LiteCacheDir);
                EnsureDiskIndex();
            }
            catch (Exception ex)
            {
                MelonLogger.Warning($"[BoneGuiOverhaul] Failed creating icon cache directories: {ex.Message}");
            }
        }

        private static void EnsureDiskIndex()
        {
            if (_diskIndexInitialized) return;
            _diskIndexInitialized = true;
            _knownDiskPaths.Clear();
            try
            {
                if (Directory.Exists(CustomIconsDir))
                    foreach (var f in Directory.GetFiles(CustomIconsDir, "*.png")) _knownDiskPaths.Add(f);
                if (Directory.Exists(FullCacheDir))
                    foreach (var f in Directory.GetFiles(FullCacheDir, "*.png")) _knownDiskPaths.Add(f);
                if (Directory.Exists(LiteCacheDir))
                    foreach (var f in Directory.GetFiles(LiteCacheDir, "*.png")) _knownDiskPaths.Add(f);
            }
            catch { }
        }

        private static bool PathExistsFast(string path)
        {
            if (_pendingRawWrites.ContainsKey(path) || _pendingWrites.ContainsKey(path)) return true;
            EnsureDiskIndex();
            if (_knownDiskPaths.Contains(path)) return true;
            if (File.Exists(path))
            {
                _knownDiskPaths.Add(path);
                return true;
            }
            return false;
        }

        public static string GetSafeFileName(string barcode)
        {
            if (string.IsNullOrEmpty(barcode)) return "unknown";
            var sb = new StringBuilder(barcode.Length);
            for (int i = 0; i < barcode.Length; i++)
            {
                char c = barcode[i];
                if (char.IsLetterOrDigit(c) || c == '.' || c == '_' || c == '-')
                    sb.Append(c);
                else
                    sb.Append('_');
            }

            string clean = sb.ToString();
            if (clean.Length > 80)
            {
                using var sha = SHA256.Create();
                byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes(barcode));
                clean = clean.Substring(0, 48) + "_" + BitConverter.ToString(hash, 0, 8).Replace("-", "").ToLowerInvariant();
            }
            return clean;
        }

        public static string GetCustomIconPath(string barcode) => Path.Combine(CustomIconsDir, GetSafeFileName(barcode) + ".png");
        public static string GetFullCachePath(string barcode) => Path.Combine(FullCacheDir, GetSafeFileName(barcode) + ".png");
        public static string GetLiteCachePath(string barcode) => Path.Combine(LiteCacheDir, GetSafeFileName(barcode) + ".png");

        public static bool HasCachedDiskIcon(string barcode, IconRenderMode mode)
        {
            if (string.IsNullOrEmpty(barcode)) return false;
            if (PathExistsFast(GetCustomIconPath(barcode))) return true;
            if (mode == IconRenderMode.FullPortrait)
                return PathExistsFast(GetFullCachePath(barcode));
            if (mode == IconRenderMode.PreviewMeshLite)
                return PathExistsFast(GetFullCachePath(barcode)) || PathExistsFast(GetLiteCachePath(barcode));
            return false;
        }

        /// <summary>
        /// Resolves the best immediately-available sprite for a barcode (Tier 1 Custom -> Tier 2 Full Cache -> Tier 3 Lite Cache).
        /// Returns null if only Tier 4 Monogram is available yet.
        /// </summary>
        public static Sprite TryGetCachedSprite(string barcode)
        {
            if (string.IsNullOrEmpty(barcode)) return null;
            var mode = ModConfig.CurrentIconMode;
            if (mode == IconRenderMode.MonogramOnly)
                return null;

            string path = ResolveExistingPath(barcode, mode);
            if (path == null)
                return null;

            string cacheKey = path;
            if (_lruMap.TryGetValue(cacheKey, out var existing))
            {
                if (existing.Value.Sprite != null && existing.Value.Texture != null)
                {
                    _lruList.Remove(existing);
                    _lruList.AddFirst(existing);
                    return existing.Value.Sprite;
                }
                _lruList.Remove(existing);
                _lruMap.Remove(cacheKey);
            }

            if (_pendingRawWrites.TryGetValue(path, out var pendingRaw))
                return LoadSpriteFromRawRgba(cacheKey, pendingRaw.Rgba, pendingRaw.Width, pendingRaw.Height);

            if (_pendingWrites.TryGetValue(path, out var pendingBytes))
                return LoadSpriteFromBytes(cacheKey, pendingBytes);

            return LoadSpriteFromDisk(cacheKey, path);
        }

        private static string ResolveExistingPath(string barcode, IconRenderMode mode)
        {
            string custom = GetCustomIconPath(barcode);
            if (PathExistsFast(custom)) return custom;

            string full = GetFullCachePath(barcode);
            if (PathExistsFast(full)) return full;

            if (mode == IconRenderMode.PreviewMeshLite || mode == IconRenderMode.FullPortrait)
            {
                string lite = GetLiteCachePath(barcode);
                if (PathExistsFast(lite)) return lite;
            }

            return null;
        }

        private static Sprite LoadSpriteFromDisk(string cacheKey, string filePath)
        {
            try
            {
                byte[] bytes = File.ReadAllBytes(filePath);
                return LoadSpriteFromBytes(cacheKey, bytes);
            }
            catch (Exception ex)
            {
                MelonLogger.Warning($"[BoneGuiOverhaul] Failed loading cached icon '{filePath}': {ex.Message}");
                return null;
            }
        }

        private static Sprite LoadSpriteFromBytes(string cacheKey, byte[] bytes)
        {
            try
            {
                if (bytes == null || bytes.Length < 16) return null;

                // Use mipChain=true + Trilinear + aniso so icons stay razor-sharp both on large previews AND tiny BodyLog slots in VR!
                var tex = new Texture2D(2, 2, TextureFormat.RGBA32, true);
                tex.wrapMode = TextureWrapMode.Clamp;
                tex.filterMode = FilterMode.Trilinear;
                tex.anisoLevel = 4;

                if (!ImageConversion.LoadImage(tex, bytes, true))
                {
                    UnityEngine.Object.Destroy(tex);
                    return null;
                }

                var sprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
                AddToLru(cacheKey, tex, sprite);
                return sprite;
            }
            catch (Exception ex)
            {
                MelonLogger.Warning($"[BoneGuiOverhaul] Failed decoding cached icon '{cacheKey}': {ex.Message}");
                return null;
            }
        }

        private static Sprite LoadSpriteFromRawRgba(string cacheKey, byte[] rawRgba, int width, int height)
        {
            try
            {
                if (rawRgba == null || width <= 0 || height <= 0 || rawRgba.Length < width * height * 4)
                    return null;

                var tex = new Texture2D(width, height, TextureFormat.RGBA32, true);
                tex.wrapMode = TextureWrapMode.Clamp;
                tex.filterMode = FilterMode.Trilinear;
                tex.anisoLevel = 4;

                // Texture2D with mipChain=true expects buffer sized for all mip levels; mip 0 sits at offset 0 and Apply(true, true) generates the rest!
                int expectedLen = tex.GetRawTextureData().Length;
                if (expectedLen > rawRgba.Length)
                {
                    byte[] mipBuf = new byte[expectedLen];
                    Buffer.BlockCopy(rawRgba, 0, mipBuf, 0, rawRgba.Length);
                    tex.LoadRawTextureData(mipBuf);
                }
                else
                {
                    tex.LoadRawTextureData(rawRgba);
                }
                tex.Apply(true, true);

                var sprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
                AddToLru(cacheKey, tex, sprite);
                return sprite;
            }
            catch (Exception ex)
            {
                MelonLogger.Warning($"[BoneGuiOverhaul] Failed loading raw RGBA icon '{cacheKey}': {ex.Message}");
                return null;
            }
        }

        public static void SaveRenderedRgba(string barcode, bool isLite, byte[] rawRgba, int width, int height)
        {
            if (string.IsNullOrEmpty(barcode) || rawRgba == null || rawRgba.Length < width * height * 4)
                return;

            try
            {
                Initialize();
                string path = isLite ? GetLiteCachePath(barcode) : GetFullCachePath(barcode);

                var pending = new PendingRawIcon { Rgba = rawRgba, Width = width, Height = height };
                _pendingRawWrites[path] = pending;
                _knownDiskPaths.Add(path);

                // Offload BOTH lossless PNG compression AND disk write completely off the Unity main thread!
                Task.Run(() =>
                {
                    try
                    {
                        byte[] pngBytes = FastPngEncoder.EncodeRgb24FromBottomUpRgba(rawRgba, width, height);
                        if (pngBytes != null && pngBytes.Length > 0)
                            File.WriteAllBytes(path, pngBytes);
                    }
                    catch (Exception ex)
                    {
                        MelonLogger.Warning($"[BoneGuiOverhaul] Async PNG encode/write failed for '{barcode}': {ex.Message}");
                    }
                    finally
                    {
                        if (_pendingRawWrites.TryGetValue(path, out var cur) && ReferenceEquals(cur, pending))
                            _pendingRawWrites.TryRemove(path, out _);
                    }
                });

                CachedSpriteNode staleNode = null;
                if (_lruMap.TryGetValue(path, out var old))
                {
                    staleNode = old.Value;
                    _lruList.Remove(old);
                    _lruMap.Remove(path);
                }

                OnIconReady?.Invoke(barcode);

                if (staleNode != null)
                    DestroyNode(staleNode);
            }
            catch (Exception ex)
            {
                MelonLogger.Warning($"[BoneGuiOverhaul] Failed staging raw RGBA icon for '{barcode}': {ex.Message}");
            }
        }

        public static void SaveRenderedPng(string barcode, bool isLite, byte[] pngBytes)
        {
            if (string.IsNullOrEmpty(barcode) || pngBytes == null || pngBytes.Length == 0)
                return;

            try
            {
                Initialize();
                string path = isLite ? GetLiteCachePath(barcode) : GetFullCachePath(barcode);

                // Stage PNG bytes in RAM and write asynchronously off the Unity main thread (eliminates disk I/O hitching!)
                _pendingWrites[path] = pngBytes;
                _knownDiskPaths.Add(path);
                Task.Run(() =>
                {
                    try
                    {
                        File.WriteAllBytes(path, pngBytes);
                    }
                    catch (Exception ex)
                    {
                        MelonLogger.Warning($"[BoneGuiOverhaul] Async PNG write failed for '{barcode}': {ex.Message}");
                    }
                    finally
                    {
                        // Only clear if still pointing to our same byte array (not superseded by a newer snap)
                        if (_pendingWrites.TryGetValue(path, out var cur) && ReferenceEquals(cur, pngBytes))
                            _pendingWrites.TryRemove(path, out _);
                    }
                });

                // Remove stale LRU entry, notify open UI listeners (ONLY visible cards/detail/BodyLog decode from RAM!),
                // and THEN destroy the old texture so no Image ever renders a destroyed sprite AND off-page avatars skip PNG decode!
                CachedSpriteNode staleNode = null;
                if (_lruMap.TryGetValue(path, out var old))
                {
                    staleNode = old.Value;
                    _lruList.Remove(old);
                    _lruMap.Remove(path);
                }

                OnIconReady?.Invoke(barcode);

                if (staleNode != null)
                    DestroyNode(staleNode);
            }
            catch (Exception ex)
            {
                MelonLogger.Warning($"[BoneGuiOverhaul] Failed saving icon PNG for '{barcode}': {ex.Message}");
            }
        }

        public static void ClearDiskCache()
        {
            ClearMemoryCache();
            _pendingWrites.Clear();
            _pendingRawWrites.Clear();
            _knownDiskPaths.Clear();
            _diskIndexInitialized = false;
            try
            {
                if (Directory.Exists(FullCacheDir))
                {
                    foreach (var f in Directory.GetFiles(FullCacheDir, "*.png"))
                        File.Delete(f);
                }
                if (Directory.Exists(LiteCacheDir))
                {
                    foreach (var f in Directory.GetFiles(LiteCacheDir, "*.png"))
                        File.Delete(f);
                }
                MelonLogger.Msg("[BoneGuiOverhaul] Cleared avatar icon disk cache.");
            }
            catch (Exception ex)
            {
                MelonLogger.Warning($"[BoneGuiOverhaul] Error clearing disk cache: {ex.Message}");
            }
        }

        public static void ClearMemoryCache()
        {
            foreach (var node in _lruList)
                DestroyNode(node);
            _lruList.Clear();
            _lruMap.Clear();
        }

        public static int GetCachedDiskIconCount()
        {
            EnsureDiskIndex();
            int count = 0;
            try
            {
                string fullDir = FullCacheDir;
                foreach (var p in _knownDiskPaths)
                {
                    if (p.StartsWith(fullDir, StringComparison.OrdinalIgnoreCase))
                        count++;
                }
            }
            catch { }
            return count;
        }

        private static void AddToLru(string key, Texture2D tex, Sprite sprite)
        {
            var entry = new CachedSpriteNode { Key = key, Texture = tex, Sprite = sprite };
            var node = _lruList.AddFirst(entry);
            _lruMap[key] = node;

            while (_lruList.Count > MaxInMemorySprites)
            {
                var last = _lruList.Last;
                if (last == null) break;
                _lruList.RemoveLast();
                _lruMap.Remove(last.Value.Key);
                DestroyNode(last.Value);
            }
        }

        private static void DestroyNode(CachedSpriteNode node)
        {
            if (node == null) return;
            try
            {
                if (node.Sprite != null) UnityEngine.Object.Destroy(node.Sprite);
                if (node.Texture != null) UnityEngine.Object.Destroy(node.Texture);
            }
            catch { }
        }
    }
}
