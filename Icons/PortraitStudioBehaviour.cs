using System;
using System.Collections.Generic;
using BoneGuiOverhaul.Config;
using BoneGuiOverhaul.Data;
using BoneGuiOverhaul.GuiKit;
using BoneLib;
using Il2CppInterop.Runtime.Attributes;
using Il2CppSLZ.Marrow.Warehouse;
using SlzAvatar = Il2CppSLZ.VRMK.Avatar;
using MelonLoader;
using UnityEngine;

namespace BoneGuiOverhaul.Icons
{
    /// <summary>
    /// Isolated 8-booth parallel offscreen 3D portrait studio + 4-slot batched GPU capture + off-thread PNG encoder.
    /// Captures crisp LOD 0 / Mip 0 3:2 wide head-and-torso portraits with zero idle GPU cost and zero main-thread PNG stalls.
    /// </summary>
    [RegisterTypeInIl2Cpp]
    public class PortraitStudioBehaviour : MonoBehaviour
    {
        public PortraitStudioBehaviour(IntPtr ptr) : base(ptr) { }

        private const int StudioLayer = 31;
        private const int BoothCount = 6;
        private const int BatchRenderSlotCount = 4;
        private const float BoothSpacingX = 65f;
        private const int MaxMipWaitFrames = 24;
        private static readonly Vector3 StudioBaseOrigin = new Vector3(0f, -650f, 0f);

        private static PortraitStudioBehaviour _instance;
        public static PortraitStudioBehaviour Instance => EnsureInstance();

        private Camera _camera;
        private Light _keyLight;
        private Light _fillLight;
        private Light _rimLight;
        private readonly RenderTexture[] _slotRTs = new RenderTexture[BatchRenderSlotCount];
        private Texture2D _readbackTex;
        private Material _clayMaterial;
        private int _currentWidth;
        private int _currentHeight;

        private readonly Queue<AvatarEntry> _lazyQueue = new Queue<AvatarEntry>();
        private readonly HashSet<string> _queuedBarcodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _failedBarcodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _statsInFlight = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        private enum BoothState
        {
            Idle = 0,
            LoadingAsset = 1,
            WarmingUp = 2
        }

        private class StudioBooth
        {
            public int Index;
            public Vector3 Origin;
            public BoothState State;
            public int Generation;
            public AvatarEntry Entry;
            public GameObject Prefab;
            public GameObject Holder;
            public GameObject Clone;
            public Transform EyeTransform;
            public Transform HeadBone;
            public Renderer[] Renderers;
            public readonly List<Texture2D> StreamingTextures = new List<Texture2D>();
            public int FramesWaited;
            public bool NeedsStats;
        }

        private readonly StudioBooth[] _booths = new StudioBooth[BoothCount];
        private readonly List<StudioBooth> _readyBuffer = new List<StudioBooth>(BatchRenderSlotCount);
        private readonly List<StudioBooth> _renderedBuffer = new List<StudioBooth>(BatchRenderSlotCount);
        private int _generation;
        private bool _batchActive;
        private bool _batchForceRebake;
        private int _batchTotal;
        private int _batchDone;
        private int _framesSinceLastLaunch;
        private int _capturesSinceSave;
        private bool _streamBoostActive;
        private int _prevMaxFileIO;
        private int _prevRenderersPerFrame;

        public bool IsBatchRunning { [HideFromIl2Cpp] get => _batchActive; }
        public int BatchDone { [HideFromIl2Cpp] get => _batchDone; }
        public int BatchTotal { [HideFromIl2Cpp] get => _batchTotal; }

        [HideFromIl2Cpp]
        public static PortraitStudioBehaviour EnsureInstance()
        {
            if (_instance != null) return _instance;

            var go = new GameObject("BoneGuiOverhaul_PortraitStudio");
            DontDestroyOnLoad(go);
            go.transform.position = StudioBaseOrigin;
            _instance = go.AddComponent<PortraitStudioBehaviour>();
            _instance.SetupStudioRig();
            return _instance;
        }

        [HideFromIl2Cpp]
        private void SetupStudioRig()
        {
            for (int i = 0; i < BoothCount; i++)
            {
                _booths[i] = new StudioBooth
                {
                    Index = i,
                    Origin = StudioBaseOrigin + new Vector3(i * BoothSpacingX, 0f, 0f),
                    State = BoothState.Idle
                };
            }

            int h = Math.Clamp(ModConfig.IconResolution.Value, 128, 384);
            int w = (h * 3) / 2;

            var camGo = new GameObject("StudioCamera");
            camGo.transform.SetParent(transform, false);
            _camera = camGo.AddComponent<Camera>();
            _camera.enabled = false;
            _camera.clearFlags = CameraClearFlags.SolidColor;
            _camera.backgroundColor = UiTheme.BgInput;
            _camera.cullingMask = 1 << StudioLayer;
            _camera.fieldOfView = 26f;
            _camera.nearClipPlane = 0.03f;
            _camera.farClipPlane = 35f;
            _camera.allowMSAA = true;
            _camera.allowHDR = false;

            EnsureRenderTargets(w, h);

            // Key light (warm studio 3/4 front-right)
            var keyGo = new GameObject("StudioKeyLight");
            keyGo.transform.SetParent(transform, false);
            keyGo.transform.rotation = Quaternion.Euler(24f, -152f, 0f);
            _keyLight = keyGo.AddComponent<Light>();
            _keyLight.type = LightType.Directional;
            _keyLight.color = new Color(1.0f, 0.98f, 0.95f, 1f);
            _keyLight.intensity = 1.45f;
            _keyLight.cullingMask = 1 << StudioLayer;
            _keyLight.enabled = false;

            // Balanced front-left fill light
            var fillGo = new GameObject("StudioFillLight");
            fillGo.transform.SetParent(transform, false);
            fillGo.transform.rotation = Quaternion.Euler(10f, 145f, 0f);
            _fillLight = fillGo.AddComponent<Light>();
            _fillLight.type = LightType.Directional;
            _fillLight.color = new Color(0.92f, 0.96f, 1.0f, 1f);
            _fillLight.intensity = 0.85f;
            _fillLight.cullingMask = 1 << StudioLayer;
            _fillLight.enabled = false;

            // Cool cyan back rim light
            var rimGo = new GameObject("StudioRimLight");
            rimGo.transform.SetParent(transform, false);
            rimGo.transform.rotation = Quaternion.Euler(18f, 18f, 0f);
            _rimLight = rimGo.AddComponent<Light>();
            _rimLight.type = LightType.Directional;
            _rimLight.color = new Color(0.45f, 0.84f, 1.0f, 1f);
            _rimLight.intensity = 1.15f;
            _rimLight.cullingMask = 1 << StudioLayer;
            _rimLight.enabled = false;

            var shader = Shader.Find("Universal Render Pipeline/Lit")
                      ?? Shader.Find("Standard")
                      ?? Shader.Find("Sprites/Default");
            if (shader != null)
            {
                _clayMaterial = new Material(shader);
                _clayMaterial.color = new Color(0.58f, 0.84f, 0.98f, 1f);
                _clayMaterial.hideFlags = HideFlags.DontUnloadUnusedAsset;
            }
        }

        [HideFromIl2Cpp]
        private void EnsureRenderTargets(int width, int height)
        {
            if (_slotRTs[0] != null && _currentWidth == width && _currentHeight == height && _readbackTex != null)
                return;

            for (int i = 0; i < BatchRenderSlotCount; i++)
            {
                if (_slotRTs[i] != null)
                {
                    _slotRTs[i].Release();
                    Destroy(_slotRTs[i]);
                }
                var rt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32);
                rt.antiAliasing = 4;
                rt.hideFlags = HideFlags.DontUnloadUnusedAsset;
                rt.Create();
                _slotRTs[i] = rt;
            }

            if (_readbackTex != null)
                Destroy(_readbackTex);

            _currentWidth = width;
            _currentHeight = height;
            _camera.targetTexture = _slotRTs[0];
            _camera.aspect = (float)width / height;

            _readbackTex = new Texture2D(width, height, TextureFormat.RGBA32, false);
            _readbackTex.hideFlags = HideFlags.DontUnloadUnusedAsset;
        }

        [HideFromIl2Cpp]
        private void EnsureConfiguredTargets()
        {
            int h = Math.Clamp(ModConfig.IconResolution.Value, 128, 384);
            int w = (h * 3) / 2;
            EnsureRenderTargets(w, h);
        }

        [HideFromIl2Cpp]
        public void EnqueueIfNeeded(AvatarEntry entry, bool forceRebake = false)
        {
            if (entry == null || entry.Crate == null) return;
            var mode = ModConfig.CurrentIconMode;
            if (mode == IconRenderMode.MonogramOnly) return;

            if (!forceRebake && AvatarIconService.HasCachedDiskIcon(entry.Barcode, mode))
                return;
            if (!forceRebake && _failedBarcodes.Contains(entry.Barcode))
                return;
            if (_queuedBarcodes.Contains(entry.Barcode))
                return;

            _queuedBarcodes.Add(entry.Barcode);
            _lazyQueue.Enqueue(entry);
        }

        [HideFromIl2Cpp]
        public void ClearLazyQueue()
        {
            if (_batchActive) return;
            _lazyQueue.Clear();
            _queuedBarcodes.Clear();
        }

        [HideFromIl2Cpp]
        public void RequestStatsAsync(AvatarEntry entry)
        {
            if (entry == null || entry.Crate == null) return;
            var existing = AvatarUserDataStore.GetStats(entry.Barcode);
            if (existing != null && existing.HasFullStats) return;
            if (_statsInFlight.Contains(entry.Barcode)) return;

            var mainAsset = entry.Crate.MainGameObject;
            if (mainAsset == null) return;

            _statsInFlight.Add(entry.Barcode);
            try
            {
                if (mainAsset.Asset != null)
                {
                    ComputeAndStoreStatsFromPrefab(entry, mainAsset.Asset, saveNow: true, unloadAsset: true);
                    _statsInFlight.Remove(entry.Barcode);
                    return;
                }

                mainAsset.LoadAsset((Action<GameObject>)(prefab =>
                {
                    try
                    {
                        if (prefab != null)
                            ComputeAndStoreStatsFromPrefab(entry, prefab, saveNow: true, unloadAsset: true);
                    }
                    finally
                    {
                        _statsInFlight.Remove(entry.Barcode);
                    }
                }));
            }
            catch (Exception ex)
            {
                _statsInFlight.Remove(entry.Barcode);
                MelonLogger.Warning($"[BoneGuiOverhaul] RequestStatsAsync warning for {entry.Title}: {ex.Message}");
            }
        }

        [HideFromIl2Cpp]
        private void ComputeAndStoreStatsFromPrefab(AvatarEntry entry, GameObject prefab, bool saveNow = false, bool unloadAsset = false)
        {
            GameObject holder = null;
            try
            {
                holder = new GameObject("StudioStatsHolder");
                holder.SetActive(false);
                var clone = Instantiate(prefab, holder.transform);
                var avComp = clone.GetComponentInChildren<SlzAvatar>(true);
                if (avComp != null)
                {
                    var stats = ExtractStatsFromAvatar(avComp, allowPrecompute: true);
                    if (stats != null && stats.HasFullStats)
                    {
                        AvatarUserDataStore.SetStats(entry.Barcode, stats, saveImmediately: saveNow);
                        AvatarUserDataStore.NotifyChanged();
                    }
                }
            }
            catch (Exception ex)
            {
                MelonLogger.Warning($"[BoneGuiOverhaul] ComputeAndStoreStatsFromPrefab warning for {entry.Title}: {ex.Message}");
            }
            finally
            {
                if (holder != null)
                    Destroy(holder);
                if (unloadAsset)
                    TryUnloadCrateAsset(entry);
            }
        }

        [HideFromIl2Cpp]
        public void StartBatchBakeAll(bool forceRebake = false)
        {
            var mode = ModConfig.CurrentIconMode;
            if (mode == IconRenderMode.MonogramOnly) return;

            ResetAllBooths();
            _lazyQueue.Clear();
            _queuedBarcodes.Clear();
            _batchForceRebake = forceRebake;

            if (forceRebake)
            {
                _failedBarcodes.Clear();
                if (ModConfig.IconResolution.Value < 256)
                {
                    ModConfig.IconResolution.Value = 256;
                    ModConfig.Save();
                }
            }

            var all = AvatarCatalogService.AllAvatars;
            for (int i = 0; i < all.Count; i++)
            {
                var entry = all[i];
                bool hasIcon = AvatarIconService.HasCachedDiskIcon(entry.Barcode, mode);
                var st = AvatarUserDataStore.GetStats(entry.Barcode);
                bool hasFullStats = st != null && st.HasFullStats;

                if (!forceRebake && hasIcon && hasFullStats)
                    continue;
                _queuedBarcodes.Add(entry.Barcode);
                _lazyQueue.Enqueue(entry);
            }

            _batchTotal = _lazyQueue.Count;
            _batchDone = 0;
            _batchActive = _batchTotal > 0;
            if (_batchActive) EnableStreamingBoost();
            AvatarIconService.RaiseBatchProgress(_batchDone, _batchTotal, _batchActive);
            MelonLogger.Msg($"[BoneGuiOverhaul] Starting {BoothCount}-booth batched parallel bake for {_batchTotal} avatars ({mode}, forceRebake={forceRebake}).");
        }

        [HideFromIl2Cpp]
        public void CancelBatchBake()
        {
            _batchActive = false;
            RestoreStreamingBoost();
            ResetAllBooths();
            _lazyQueue.Clear();
            _queuedBarcodes.Clear();
            AvatarUserDataStore.SaveIfDirty();
            AvatarIconService.RaiseBatchProgress(_batchDone, _batchTotal, false);
        }

        [HideFromIl2Cpp]
        private void EnableStreamingBoost()
        {
            if (_streamBoostActive) return;
            try
            {
                _prevMaxFileIO = QualitySettings.streamingMipmapsMaxFileIORequests;
                _prevRenderersPerFrame = QualitySettings.streamingMipmapsRenderersPerFrame;
                if (QualitySettings.streamingMipmapsMaxFileIORequests < 2048)
                    QualitySettings.streamingMipmapsMaxFileIORequests = 2048;
                if (QualitySettings.streamingMipmapsRenderersPerFrame < 512)
                    QualitySettings.streamingMipmapsRenderersPerFrame = 512;
                _streamBoostActive = true;
            }
            catch { }
        }

        [HideFromIl2Cpp]
        private void RestoreStreamingBoost()
        {
            if (!_streamBoostActive) return;
            _streamBoostActive = false;
            try
            {
                QualitySettings.streamingMipmapsMaxFileIORequests = _prevMaxFileIO;
                QualitySettings.streamingMipmapsRenderersPerFrame = _prevRenderersPerFrame;
            }
            catch { }
        }

        [HideFromIl2Cpp]
        private void ResetAllBooths()
        {
            _generation++;
            for (int i = 0; i < BoothCount; i++)
            {
                var b = _booths[i];
                if (b != null && b.State != BoothState.Idle)
                    CleanupBooth(b, unloadAsset: false);
            }
        }

        [HideFromIl2Cpp]
        public static AvatarCachedStats ExtractStatsFromAvatar(SlzAvatar avatar, bool allowPrecompute = true)
        {
            if (avatar == null) return null;

            if (allowPrecompute)
            {
                if (!avatar.PreComputed || avatar.massTotal <= 0.05f || avatar.strengthUpper <= 0.001f || avatar.speed <= 0.001f)
                {
                    try { avatar.PrecomputeAvatar(); } catch { }
                    try { avatar.RefreshBodyMeasurements(); } catch { }
                    if (avatar.massTotal <= 0.05f)
                    {
                        try { avatar.ComputeMass(82f); } catch { }
                    }
                    if (avatar.strengthUpper <= 0.001f || avatar.speed <= 0.001f)
                    {
                        try { avatar.ComputeBaseStats(); } catch { }
                    }
                }
            }

            var stats = new AvatarCachedStats
            {
                Height = avatar.height > 0.05f ? avatar.height : avatar._height,
                EyeHeight = avatar.eyeHeight > 0.05f ? avatar.eyeHeight : avatar._eyeHeight,
                Mass = avatar.massTotal > 0.05f ? avatar.massTotal : avatar._massTotal,
                StrengthUpper = avatar.strengthUpper > 0.001f ? avatar.strengthUpper : avatar._strengthUpper,
                StrengthLower = avatar.strengthLower > 0.001f ? avatar.strengthLower : avatar._strengthLower,
                Agility = avatar.agility > 0.001f ? avatar.agility : avatar._agility,
                Speed = avatar.speed > 0.001f ? avatar.speed : avatar._speed,
                Vitality = avatar.vitality > 0.001f ? avatar.vitality : avatar._vitality,
                Intelligence = avatar.intelligence > 0.001f ? avatar.intelligence : avatar._intelligence
            };
            AvatarUserDataStore.SanitizeStats(stats);
            return stats.Valid ? stats : null;
        }

        private void OnDestroy()
        {
            RestoreStreamingBoost();
            ResetAllBooths();
        }

        private void Update()
        {
            // Step 1: Collect up to 4 ready warming-up booths and render ALL of them back-to-back in 1 GPU batch!
            int maxSnaps = _batchActive ? BatchRenderSlotCount : 1;
            _readyBuffer.Clear();

            for (int i = 0; i < BoothCount; i++)
            {
                var booth = _booths[i];
                if (booth == null || booth.State != BoothState.WarmingUp)
                    continue;

                booth.FramesWaited++;
                if (_readyBuffer.Count < maxSnaps && IsBoothReadyToSnap(booth))
                    _readyBuffer.Add(booth);
            }

            if (_readyBuffer.Count > 0)
                FinalizeBoothBatch(_readyBuffer);

            // Step 2: Keep all 8 booths saturated in parallel during batch bake (2 during normal lazy browse)
            if (_lazyQueue.Count == 0)
                return;

            int maxConcurrent = _batchActive ? BoothCount : 2;
            int activeCount = 0;
            for (int i = 0; i < BoothCount; i++)
            {
                if (_booths[i] != null && _booths[i].State != BoothState.Idle)
                    activeCount++;
            }

            if (activeCount >= maxConcurrent)
                return;

            if (!_batchActive)
            {
                _framesSinceLastLaunch++;
                if (_framesSinceLastLaunch < 2)
                    return;
                _framesSinceLastLaunch = 0;
            }

            // Fill all open booths right away in batch mode so Addressables disk I/O stays 100% pipelined!
            int maxLaunch = _batchActive ? BoothCount : 1;
            int launched = 0;
            for (int i = 0; i < BoothCount && _lazyQueue.Count > 0 && activeCount < maxConcurrent && launched < maxLaunch; i++)
            {
                var booth = _booths[i];
                if (booth == null || booth.State != BoothState.Idle)
                    continue;

                var next = _lazyQueue.Dequeue();
                _queuedBarcodes.Remove(next.Barcode);
                BeginCaptureInBooth(booth, next);
                activeCount++;
                launched++;
            }
        }

        [HideFromIl2Cpp]
        private bool IsBoothReadyToSnap(StudioBooth booth)
        {
            int minFrames = booth.StreamingTextures.Count > 0 ? 2 : 1;
            if (booth.FramesWaited < minFrames)
                return false;
            if (booth.FramesWaited >= MaxMipWaitFrames)
                return true;

            for (int i = 0; i < booth.StreamingTextures.Count; i++)
            {
                var tex = booth.StreamingTextures[i];
                if (tex == null) continue;
                try
                {
                    if (!tex.IsRequestedMipmapLevelLoaded() && tex.loadedMipmapLevel > 0)
                        return false;
                }
                catch { }
            }
            return true;
        }

        [HideFromIl2Cpp]
        private void BeginCaptureInBooth(StudioBooth booth, AvatarEntry entry)
        {
            var mode = ModConfig.CurrentIconMode;
            if (entry == null || entry.Crate == null || mode == IconRenderMode.MonogramOnly)
            {
                RecordCaptureCompleted();
                return;
            }

            booth.State = BoothState.LoadingAsset;
            booth.Generation = _generation;
            booth.Entry = entry;
            int capturedGen = booth.Generation;

            try
            {
                if (_batchActive && !_batchForceRebake && AvatarIconService.HasCachedDiskIcon(entry.Barcode, mode))
                {
                    var mainAsset = entry.Crate.MainGameObject;
                    if (mainAsset != null)
                    {
                        if (mainAsset.Asset != null)
                        {
                            ComputeAndStoreStatsFromPrefab(entry, mainAsset.Asset, saveNow: false, unloadAsset: true);
                            CleanupBooth(booth, unloadAsset: false);
                            RecordCaptureCompleted();
                        }
                        else
                        {
                            mainAsset.LoadAsset((Action<GameObject>)(prefab =>
                            {
                                if (booth.Generation != capturedGen) return;
                                if (prefab != null) ComputeAndStoreStatsFromPrefab(entry, prefab, saveNow: false, unloadAsset: true);
                                CleanupBooth(booth, unloadAsset: false);
                                RecordCaptureCompleted();
                            }));
                        }
                        return;
                    }
                }

                if (mode == IconRenderMode.PreviewMeshLite)
                    CapturePreviewMeshInBooth(booth, entry, capturedGen);
                else
                    CaptureFullAvatarInBooth(booth, entry, capturedGen);
            }
            catch (Exception ex)
            {
                MelonLogger.Warning($"[BoneGuiOverhaul] BeginCaptureInBooth failed for {entry.Title}: {ex.Message}");
                _failedBarcodes.Add(entry.Barcode);
                CleanupBooth(booth, unloadAsset: true);
                RecordCaptureCompleted();
            }
        }

        [HideFromIl2Cpp]
        private void CaptureFullAvatarInBooth(StudioBooth booth, AvatarEntry entry, int capturedGen)
        {
            var mainAsset = entry.Crate.MainGameObject;
            if (mainAsset == null)
            {
                CapturePreviewMeshInBooth(booth, entry, capturedGen);
                return;
            }

            if (mainAsset.Asset != null)
            {
                PrepareAvatarInBooth(booth, entry, mainAsset.Asset);
                return;
            }

            mainAsset.LoadAsset((Action<GameObject>)(prefab =>
            {
                if (booth.Generation != capturedGen) return;
                if (prefab != null)
                    PrepareAvatarInBooth(booth, entry, prefab);
                else
                    CapturePreviewMeshInBooth(booth, entry, capturedGen);
            }));
        }

        [HideFromIl2Cpp]
        private void PrepareAvatarInBooth(StudioBooth booth, AvatarEntry entry, GameObject prefab)
        {
            GameObject holder = null;
            try
            {
                EnsureConfiguredTargets();

                holder = new GameObject($"StudioBooth_{booth.Index}");
                holder.SetActive(false);
                holder.transform.position = booth.Origin;
                holder.transform.rotation = Quaternion.identity;

                var clone = Instantiate(prefab, holder.transform);
                clone.transform.localPosition = Vector3.zero;
                clone.transform.localRotation = Quaternion.identity;

                // Grab framing transforms WITHOUT calling PrecomputeAvatar()
                Transform eyeTransform = null;
                Transform headBone = null;
                Animator animComp = null;

                var avComp = clone.GetComponentInChildren<SlzAvatar>(true);
                if (avComp != null)
                {
                    eyeTransform = avComp.eyeCenterOverride;
                    animComp = avComp.animator;
                }
                if (animComp == null)
                    animComp = clone.GetComponentInChildren<Animator>(true);

                if (animComp != null)
                {
                    try
                    {
                        if (animComp.isHuman)
                            headBone = animComp.GetBoneTransform(HumanBodyBones.Head);
                    }
                    catch { }
                    animComp.enabled = false;
                }

                // Only walk the full transform hierarchy if NEITHER eyeCenterOverride NOR HumanBodyBones.Head was found
                if (eyeTransform == null && headBone == null)
                    headBone = FindHeadBoneByName(clone.transform);

                var existingStats = AvatarUserDataStore.GetStats(entry.Barcode);
                bool needsStats = existingStats == null || !existingStats.HasFullStats;

                // Fast disable (no PhysX DestroyImmediate stalls!) on Audio/Colliders/Rigidbodies; only DestroyImmediate MonoBehaviours so Awake() never runs
                var audios = clone.GetComponentsInChildren<AudioSource>(true);
                for (int i = 0; i < audios.Length; i++)
                {
                    if (audios[i] != null)
                    {
                        audios[i].playOnAwake = false;
                        audios[i].enabled = false;
                    }
                }
                var cols = clone.GetComponentsInChildren<Collider>(true);
                for (int i = 0; i < cols.Length; i++)
                    if (cols[i] != null) cols[i].enabled = false;

                var rbs = clone.GetComponentsInChildren<Rigidbody>(true);
                for (int i = 0; i < rbs.Length; i++)
                {
                    if (rbs[i] != null)
                    {
                        rbs[i].isKinematic = true;
                        rbs[i].detectCollisions = false;
                    }
                }

                var mbs = clone.GetComponentsInChildren<MonoBehaviour>(true);
                for (int i = mbs.Length - 1; i >= 0; i--)
                    if (mbs[i] != null) try { DestroyImmediate(mbs[i]); } catch { }

                // Force LOD 0 on every LODGroup
                var lods = clone.GetComponentsInChildren<LODGroup>(true);
                for (int i = 0; i < lods.Length; i++)
                    if (lods[i] != null) lods[i].ForceLOD(0);

                // Move renderers to StudioLayer, force Bone4 skinning, and request Mip 0 on ALL textures
                var renderers = clone.GetComponentsInChildren<Renderer>(true);
                var seenTexIds = new HashSet<int>();
                booth.StreamingTextures.Clear();

                for (int i = 0; i < renderers.Length; i++)
                {
                    var r = renderers[i];
                    if (r == null) continue;
                    r.gameObject.layer = StudioLayer;
                    var smr = r.TryCast<SkinnedMeshRenderer>();
                    if (smr != null)
                    {
                        smr.updateWhenOffscreen = true;
                        smr.quality = SkinQuality.Bone4;
                    }

                    try
                    {
                        var mats = r.sharedMaterials;
                        if (mats != null)
                        {
                            for (int m = 0; m < mats.Length; m++)
                            {
                                var mat = mats[m];
                                if (mat == null) continue;

                                var propIds = mat.GetTexturePropertyNameIDs();
                                if (propIds != null)
                                {
                                    for (int p = 0; p < propIds.Length; p++)
                                    {
                                        var tex = mat.GetTexture(propIds[p])?.TryCast<Texture2D>();
                                        if (tex == null) continue;
                                        if (!seenTexIds.Add(tex.GetInstanceID())) continue;

                                        try
                                        {
                                            tex.ignoreMipmapLimit = true;
                                            if (tex.streamingMipmaps)
                                            {
                                                tex.minimumMipmapLevel = 0;
                                                tex.requestedMipmapLevel = 0;
                                                booth.StreamingTextures.Add(tex);
                                            }
                                        }
                                        catch { }
                                    }
                                }
                            }
                        }
                    }
                    catch { }
                }

                holder.SetActive(true);

                booth.Prefab = prefab;
                booth.Holder = holder;
                booth.Clone = clone;
                booth.EyeTransform = eyeTransform;
                booth.HeadBone = headBone;
                booth.Renderers = renderers;
                booth.FramesWaited = 0;
                booth.NeedsStats = needsStats;
                booth.State = BoothState.WarmingUp;
            }
            catch (Exception ex)
            {
                MelonLogger.Warning($"[BoneGuiOverhaul] PrepareAvatarInBooth failed for {entry.Title}: {ex.Message}");
                _failedBarcodes.Add(entry.Barcode);
                if (holder != null) Destroy(holder);
                CleanupBooth(booth, unloadAsset: true);
                RecordCaptureCompleted();
            }
        }

        /// <summary>
        /// Batched GPU capture: submits up to 4 studio Camera.Render() calls back-to-back into separate slot RTs
        /// BEFORE issuing the first ReadPixels (eliminating redundant GPU flushes and skipping ReadPixels .Apply() + main-thread PNG compression!).
        /// </summary>
        [HideFromIl2Cpp]
        private void FinalizeBoothBatch(List<StudioBooth> readyBooths)
        {
            EnsureConfiguredTargets();
            _renderedBuffer.Clear();

            // Phase 1: Submit ALL GPU renders back-to-back with lights & LOD 0 enabled once!
            _keyLight.enabled = true;
            if (_fillLight != null) _fillLight.enabled = true;
            _rimLight.enabled = true;

            float prevLodBias = QualitySettings.lodBias;
            int prevMaxLod = QualitySettings.maximumLODLevel;
            try
            {
                QualitySettings.lodBias = 100f;
                QualitySettings.maximumLODLevel = 0;
                _camera.backgroundColor = UiTheme.BgInput;

                for (int i = 0; i < readyBooths.Count; i++)
                {
                    var booth = readyBooths[i];
                    var entry = booth.Entry;
                    try
                    {
                        if (booth.EyeTransform == null && booth.HeadBone == null && booth.Clone != null)
                            booth.HeadBone = FindHeadBoneByName(booth.Clone.transform);

                        if (!FrameSubject(booth.Origin, booth.EyeTransform, booth.HeadBone, booth.Renderers, out Vector3 targetPos, out float camDist))
                        {
                            int gen = booth.Generation;
                            CleanupBooth(booth, unloadAsset: true);
                            booth.State = BoothState.LoadingAsset;
                            booth.Generation = gen;
                            booth.Entry = entry;
                            CapturePreviewMeshInBooth(booth, entry, gen);
                            continue;
                        }

                        Vector3 camOffset = Quaternion.Euler(3f, 14f, 0f) * (Vector3.forward * camDist);
                        _camera.transform.position = targetPos + camOffset;
                        _camera.transform.LookAt(targetPos, Vector3.up);
                        _camera.nearClipPlane = Math.Clamp(camDist * 0.04f, 0.01f, 0.25f);
                        _camera.farClipPlane = Math.Min(45f, Math.Max(15f, camDist * 6f));

                        _camera.targetTexture = _slotRTs[_renderedBuffer.Count];
                        _camera.Render();
                        _renderedBuffer.Add(booth);
                    }
                    catch (Exception ex)
                    {
                        MelonLogger.Warning($"[BoneGuiOverhaul] Render booth failed for {entry?.Title}: {ex.Message}");
                        if (entry != null) _failedBarcodes.Add(entry.Barcode);
                        CleanupBooth(booth, unloadAsset: true);
                        RecordCaptureCompleted();
                    }
                }
            }
            finally
            {
                QualitySettings.lodBias = prevLodBias;
                QualitySettings.maximumLODLevel = prevMaxLod;
                _keyLight.enabled = false;
                if (_fillLight != null) _fillLight.enabled = false;
                _rimLight.enabled = false;
            }

            if (_renderedBuffer.Count == 0)
                return;

            // Phase 2: Read back raw RGBA pixels (NO .Apply()!) and hand off to background threads for lossless PNG encode + disk write!
            var prevRt = RenderTexture.active;
            try
            {
                var readRect = new Rect(0, 0, _currentWidth, _currentHeight);
                for (int i = 0; i < _renderedBuffer.Count; i++)
                {
                    var booth = _renderedBuffer[i];
                    var entry = booth.Entry;
                    try
                    {
                        RenderTexture.active = _slotRTs[i];
                        _readbackTex.ReadPixels(readRect, 0, 0, false);
                        // NO _readbackTex.Apply() needed — GetRawTextureData reads CPU buffer directly!
                        var rawIl2Cpp = _readbackTex.GetRawTextureData();
                        if (rawIl2Cpp != null && rawIl2Cpp.Length >= _currentWidth * _currentHeight * 4)
                        {
                            byte[] rawRgba = rawIl2Cpp;
                            AvatarIconService.SaveRenderedRgba(entry.Barcode, false, rawRgba, _currentWidth, _currentHeight);
                        }

                        if (booth.NeedsStats && booth.Prefab != null)
                            ComputeAndStoreStatsFromPrefab(entry, booth.Prefab, saveNow: false, unloadAsset: false);
                    }
                    catch (Exception ex)
                    {
                        MelonLogger.Warning($"[BoneGuiOverhaul] Readback failed for {entry?.Title}: {ex.Message}");
                        if (entry != null) _failedBarcodes.Add(entry.Barcode);
                    }
                    finally
                    {
                        CleanupBooth(booth, unloadAsset: true);
                        RecordCaptureCompleted();
                    }
                }
            }
            finally
            {
                RenderTexture.active = prevRt;
            }
        }

        [HideFromIl2Cpp]
        private void CleanupBooth(StudioBooth booth, bool unloadAsset)
        {
            if (booth == null) return;

            for (int i = 0; i < booth.StreamingTextures.Count; i++)
            {
                var tex = booth.StreamingTextures[i];
                if (tex == null) continue;
                try
                {
                    tex.ClearRequestedMipmapLevel();
                    tex.ClearMinimumMipmapLevel();
                }
                catch { }
            }
            booth.StreamingTextures.Clear();

            if (booth.Holder != null)
            {
                Destroy(booth.Holder);
                booth.Holder = null;
            }

            var entry = booth.Entry;
            booth.Clone = null;
            booth.Prefab = null;
            booth.EyeTransform = null;
            booth.HeadBone = null;
            booth.Renderers = null;
            booth.Entry = null;
            booth.FramesWaited = 0;
            booth.NeedsStats = false;
            booth.State = BoothState.Idle;

            if (unloadAsset && entry != null)
                TryUnloadCrateAsset(entry);
        }

        [HideFromIl2Cpp]
        private static Transform FindHeadBoneByName(Transform root)
        {
            if (root == null) return null;
            Transform best = null;
            int bestScore = 0;

            var all = root.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < all.Length; i++)
            {
                var t = all[i];
                if (t == null || t == root) continue;
                string n = t.name.ToLowerInvariant();
                if (n.Contains("end") || n.Contains("top") || n.Contains("jaw") || n.Contains("eye") || n.Contains("hair") || n.Contains("hat") || n.Contains("mesh"))
                    continue;

                int score = 0;
                if (n == "head" || n == "j_head" || n == "b_head" || n == "bip01 head" || n == "bip01_head" || n == "mixamorig:head" || n == "valvebiped.bip01_head1")
                    score = 100;
                else if (n.EndsWith("_head") || n.EndsWith(":head") || n.EndsWith(".head") || n.EndsWith(" head") || n == "head_01" || n == "head1")
                    score = 80;
                else if (n.Contains("head") && !n.Contains("headset") && !n.Contains("forehead"))
                    score = 40;

                if (score > bestScore)
                {
                    bestScore = score;
                    best = t;
                }
            }
            return best;
        }

        [HideFromIl2Cpp]
        private void CapturePreviewMeshInBooth(StudioBooth booth, AvatarEntry entry, int capturedGen)
        {
            var pm = entry.Crate.PreviewMesh;
            if (pm == null)
            {
                _failedBarcodes.Add(entry.Barcode);
                CleanupBooth(booth, unloadAsset: false);
                RecordCaptureCompleted();
                return;
            }

            if (pm.Asset != null)
            {
                RenderPreviewMeshInBooth(booth, entry, pm.Asset);
                return;
            }

            pm.LoadAsset((Action<Mesh>)(mesh =>
            {
                if (booth.Generation != capturedGen) return;
                if (mesh != null)
                    RenderPreviewMeshInBooth(booth, entry, mesh);
                else
                {
                    _failedBarcodes.Add(entry.Barcode);
                    CleanupBooth(booth, unloadAsset: false);
                    RecordCaptureCompleted();
                }
            }));
        }

        [HideFromIl2Cpp]
        private void RenderPreviewMeshInBooth(StudioBooth booth, AvatarEntry entry, Mesh mesh)
        {
            GameObject tempGo = null;
            try
            {
                EnsureConfiguredTargets();

                tempGo = new GameObject($"StudioPreviewMesh_{booth.Index}");
                tempGo.layer = StudioLayer;
                tempGo.transform.position = booth.Origin;
                tempGo.transform.rotation = Quaternion.identity;

                var mf = tempGo.AddComponent<MeshFilter>();
                mf.sharedMesh = mesh;
                var mr = tempGo.AddComponent<MeshRenderer>();
                if (_clayMaterial != null)
                    mr.sharedMaterial = _clayMaterial;

                Bounds b = mr.bounds;
                if (b.size.sqrMagnitude < 0.0001f)
                    b = new Bounds(booth.Origin + Vector3.up * 0.9f, new Vector3(0.6f, 1.8f, 0.4f));

                float height = Math.Max(0.25f, b.size.y);
                float frameTop = b.max.y + height * 0.04f;
                float frameBottom = b.min.y + height * 0.62f;
                float frameHeight = Math.Max(0.15f, frameTop - frameBottom);
                Vector3 targetPos = new Vector3(b.center.x, (frameTop + frameBottom) * 0.5f, b.center.z);
                float tanHalfFov = MathF.Tan(_camera.fieldOfView * 0.5f * MathF.PI / 180f);
                float camDist = (frameHeight * 0.5f) / tanHalfFov + Math.Max(0.12f, Math.Min(b.extents.z, height * 0.35f));

                Vector3 camOffset = Quaternion.Euler(4f, 16f, 0f) * (Vector3.forward * camDist);
                _camera.transform.position = targetPos + camOffset;
                _camera.transform.LookAt(targetPos, Vector3.up);
                _camera.nearClipPlane = Math.Clamp(camDist * 0.04f, 0.01f, 0.25f);
                _camera.farClipPlane = Math.Min(45f, Math.Max(15f, camDist * 6f));
                _camera.backgroundColor = UiTheme.BgInput;

                byte[] rawRgba = SnapSingleRawRgba();
                if (rawRgba != null && rawRgba.Length >= _currentWidth * _currentHeight * 4)
                    AvatarIconService.SaveRenderedRgba(entry.Barcode, true, rawRgba, _currentWidth, _currentHeight);
            }
            catch (Exception ex)
            {
                MelonLogger.Warning($"[BoneGuiOverhaul] RenderPreviewMeshInBooth failed for {entry.Title}: {ex.Message}");
                _failedBarcodes.Add(entry.Barcode);
            }
            finally
            {
                if (tempGo != null)
                    Destroy(tempGo);
                CleanupBooth(booth, unloadAsset: false);
                RecordCaptureCompleted();
            }
        }

        [HideFromIl2Cpp]
        private byte[] SnapSingleRawRgba()
        {
            _keyLight.enabled = true;
            if (_fillLight != null) _fillLight.enabled = true;
            _rimLight.enabled = true;

            float prevLodBias = QualitySettings.lodBias;
            int prevMaxLod = QualitySettings.maximumLODLevel;
            var prevRt = RenderTexture.active;
            try
            {
                QualitySettings.lodBias = 100f;
                QualitySettings.maximumLODLevel = 0;
                _camera.targetTexture = _slotRTs[0];
                _camera.Render();

                RenderTexture.active = _slotRTs[0];
                _readbackTex.ReadPixels(new Rect(0, 0, _currentWidth, _currentHeight), 0, 0, false);
                var rawIl2Cpp = _readbackTex.GetRawTextureData();
                if (rawIl2Cpp == null || rawIl2Cpp.Length == 0)
                    return null;
                byte[] managed = rawIl2Cpp;
                return managed;
            }
            finally
            {
                QualitySettings.lodBias = prevLodBias;
                QualitySettings.maximumLODLevel = prevMaxLod;
                RenderTexture.active = prevRt;
                _keyLight.enabled = false;
                if (_fillLight != null) _fillLight.enabled = false;
                _rimLight.enabled = false;
            }
        }

        [HideFromIl2Cpp]
        private bool FrameSubject(Vector3 boothOrigin, Transform eyeTransform, Transform headBone, Renderer[] renderers, out Vector3 targetPos, out float camDist)
        {
            targetPos = boothOrigin + Vector3.up * 1.55f;
            camDist = 1.15f;

            bool hasBounds = false;
            Bounds total = new Bounds(boothOrigin, Vector3.zero);
            if (renderers != null)
            {
                for (int i = 0; i < renderers.Length; i++)
                {
                    var r = renderers[i];
                    if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) continue;
                    if (r.TryCast<SkinnedMeshRenderer>() == null && r.TryCast<MeshRenderer>() == null) continue;
                    Bounds rb = r.bounds;
                    if (rb.size.sqrMagnitude < 0.00001f) continue;
                    if (!hasBounds) { total = rb; hasBounds = true; }
                    else total.Encapsulate(rb);
                }
            }

            if (!hasBounds || total.size.y < 0.05f)
                return false;

            float totalHeight = Math.Max(0.15f, total.size.y);
            float minValidEyeY = total.min.y + totalHeight * 0.45f;
            float maxValidEyeY = total.max.y + totalHeight * 0.12f;
            float maxHorizOffset = Math.Max(0.5f, Math.Max(total.size.x, total.size.z) * 0.85f);

            bool IsValidAnchor(Vector3 p)
            {
                if (float.IsNaN(p.x) || float.IsNaN(p.y) || float.IsNaN(p.z)) return false;
                if (p.y < minValidEyeY || p.y > maxValidEyeY) return false;
                float dx = Math.Abs(p.x - total.center.x);
                float dz = Math.Abs(p.z - total.center.z);
                return dx <= maxHorizOffset && dz <= maxHorizOffset;
            }

            bool hasAnchor = false;
            Vector3 anchorPos = Vector3.zero;

            if (eyeTransform != null && IsValidAnchor(eyeTransform.position))
            {
                anchorPos = eyeTransform.position;
                hasAnchor = true;
            }
            else if (headBone != null && IsValidAnchor(headBone.position))
            {
                anchorPos = headBone.position + Vector3.up * (totalHeight * 0.035f);
                hasAnchor = true;
            }

            float tanHalfFov = MathF.Tan(_camera.fieldOfView * 0.5f * MathF.PI / 180f);
            float depthPad = Math.Max(0.10f, Math.Min(total.extents.z, totalHeight * 0.30f));

            if (hasAnchor)
            {
                float headTopGap = Math.Clamp(total.max.y - anchorPos.y, totalHeight * 0.055f, totalHeight * 0.28f);
                float frameTop = anchorPos.y + headTopGap * 1.32f;
                float frameBottom = anchorPos.y - Math.Max(headTopGap * 1.90f, totalHeight * 0.19f);
                float frameHeight = Math.Clamp(frameTop - frameBottom, totalHeight * 0.26f, totalHeight * 0.65f);

                targetPos = new Vector3(anchorPos.x, (frameTop + frameBottom) * 0.5f, anchorPos.z);
                camDist = Math.Clamp((frameHeight * 0.5f) / tanHalfFov + depthPad, 0.25f, 18.0f);
                return true;
            }

            float fbTop = total.max.y + totalHeight * 0.04f;
            float fbBottom = total.min.y + totalHeight * 0.64f;
            float fbHeight = Math.Max(0.15f, fbTop - fbBottom);
            targetPos = new Vector3(total.center.x, (fbTop + fbBottom) * 0.5f, total.center.z);
            camDist = Math.Clamp((fbHeight * 0.5f) / tanHalfFov + depthPad, 0.25f, 18.0f);
            return true;
        }

        [HideFromIl2Cpp]
        private void TryUnloadCrateAsset(AvatarEntry entry)
        {
            try
            {
                string currentId = Player.RigManager != null ? Player.RigManager.avatarID : null;
                if (!string.IsNullOrEmpty(currentId) &&
                    string.Equals(currentId, entry.Barcode, StringComparison.OrdinalIgnoreCase))
                    return;

                AssetWarehouse.Instance?.UnloadCrateAsset(entry.Crate, false);
            }
            catch { }
        }

        [HideFromIl2Cpp]
        private bool HasAnyActiveBooth()
        {
            for (int i = 0; i < BoothCount; i++)
                if (_booths[i] != null && _booths[i].State != BoothState.Idle)
                    return true;
            return false;
        }

        [HideFromIl2Cpp]
        private void RecordCaptureCompleted()
        {
            _capturesSinceSave++;

            if (_capturesSinceSave >= 60)
            {
                _capturesSinceSave = 0;
                AvatarUserDataStore.SaveIfDirty();
            }

            if (_batchActive)
            {
                _batchDone++;
                if (_lazyQueue.Count == 0 && !HasAnyActiveBooth())
                {
                    _batchActive = false;
                    RestoreStreamingBoost();
                    AvatarUserDataStore.SaveIfDirty();
                    try { Resources.UnloadUnusedAssets(); } catch { }
                    MelonLogger.Msg($"[BoneGuiOverhaul] Batch icon bake complete ({_batchDone}/{_batchTotal}).");
                }
                AvatarIconService.RaiseBatchProgress(_batchDone, _batchTotal, _batchActive);
            }
        }
    }
}
