#if !UNITY_VISIONOS || UNITY_EDITOR
using System;
using System.IO;
using System.Threading;
using Cysharp.Threading.Tasks;
using Gsplat;
using Gsplat.Formats;
using LearningExperienceEngine.NewDataModel;
using UnityEngine;

namespace MirageXR
{
    /// <summary>
    /// Renders Gaussian Splat (.spz) Digital Twins on Mobile (iOS/Android), Meta Quest,
    /// Desktop, and Unity Editor using <c>arloopa/UnitySplats</c> (<see cref="GsplatRenderer"/>).
    /// </summary>
    public sealed class UnitySplatsDigitalTwinRenderer : IDigitalTwinSplatRenderer
    {
        private GameObject _splatObject;
        private GsplatRenderer _renderer;
        private GsplatAsset _runtimeAsset;
        private CancellationTokenSource _loadCts;

        public UniTask<bool> LoadSpzAsync(
            byte[] spzBytes,
            GameObject parent,
            string label = null,
            CancellationToken cancellationToken = default)
        {
            if (spzBytes == null || spzBytes.Length == 0 || parent == null)
            {
                Debug.LogError("[UnitySplatsDigitalTwinRenderer] Invalid SPZ bytes or parent GameObject.");
                return UniTask.FromResult(false);
            }

            var memCheck = AssetMemoryGuard.Instance.CheckBytesBeforeUnpack(spzBytes, AssetKind.SpzSplat, label);
            if (!memCheck.Allowed)
            {
                AssetMemoryGuard.NotifyBlocked(memCheck, showUserDialog: false);
                return UniTask.FromResult(false);
            }

            return LoadSpzInternalAsync(
                () => PlayCanvasSpzReader.Read(spzBytes, SourceCoordinates.RUB),
                parent,
                label,
                cancellationToken);
        }

        public UniTask<bool> LoadSpzFileAsync(
            string filePath,
            GameObject parent,
            string label = null,
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath) || parent == null)
            {
                Debug.LogError($"[UnitySplatsDigitalTwinRenderer] Invalid SPZ file path '{filePath}' or parent GameObject.");
                return UniTask.FromResult(false);
            }

            var memCheck = AssetMemoryGuard.Instance.CheckFileBeforeUnpack(filePath, AssetKind.SpzSplat, label);
            if (!memCheck.Allowed)
            {
                AssetMemoryGuard.NotifyBlocked(memCheck, showUserDialog: false);
                return UniTask.FromResult(false);
            }

            return LoadSpzInternalAsync(
                () =>
                {
                    using var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read, 65536);
                    return PlayCanvasSpzReader.Read(fs, SourceCoordinates.RUB);
                },
                parent,
                label,
                cancellationToken);
        }

        private async UniTask<bool> LoadSpzInternalAsync(
            Func<GsplatDecodedData> decode,
            GameObject parent,
            string label,
            CancellationToken cancellationToken)
        {
            Unload();

            _loadCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            var ct = _loadCts.Token;

            GsplatDecodedData decoded;
            try
            {
                // Decode gzip/zstd SPZ payload off the main thread to avoid UI/XR frame stalls.
                decoded = await UniTask.RunOnThreadPool(decode, cancellationToken: ct);
            }
            catch (OperationCanceledException)
            {
                return false;
            }
            catch (Exception e)
            {
                Debug.LogError($"[UnitySplatsDigitalTwinRenderer] Failed to decode SPZ '{label}': {e}");
                return false;
            }

            await UniTask.SwitchToMainThread();

            if (ct.IsCancellationRequested || parent == null)
            {
                return false;
            }

            GsplatAssetSpark asset = null;
            try
            {
                asset = ScriptableObject.CreateInstance<GsplatAssetSpark>();
                asset.name = string.IsNullOrWhiteSpace(label) ? "DigitalTwinSplat" : label;
                asset.LoadFromDecoded(decoded);

                _splatObject = new GameObject("GaussianSplat");
                _splatObject.transform.SetParent(parent.transform, false);
                _splatObject.transform.localPosition = Vector3.zero;
                _splatObject.transform.localRotation = Quaternion.identity;
                _splatObject.transform.localScale = Vector3.one;

                _renderer = _splatObject.AddComponent<GsplatRenderer>();
                _renderer.AsyncUpload = true;
                _renderer.RenderBeforeUploadComplete = true;
                _renderer.GsplatAsset = asset;
                _runtimeAsset = asset;

                Debug.Log($"[UnitySplatsDigitalTwinRenderer] Loaded {asset.SplatCount:N0} splats (SH bands: {asset.SHBands}) for '{asset.name}'.");
                return true;
            }
            catch (Exception e)
            {
                Debug.LogError($"[UnitySplatsDigitalTwinRenderer] Failed to create GsplatRenderer for '{label}': {e}");
                if (asset != null)
                {
                    DestroyUnityObject(asset);
                }
                Unload();
                return false;
            }
        }

        public void SetVisible(bool visible)
        {
            if (_splatObject != null)
            {
                _splatObject.SetActive(visible);
            }
        }

        public void Unload()
        {
            if (_loadCts != null)
            {
                _loadCts.Cancel();
                _loadCts.Dispose();
                _loadCts = null;
            }

            if (_renderer != null)
            {
                _renderer.GsplatAsset = null;
                _renderer = null;
            }

            if (_splatObject != null)
            {
                DestroyUnityObject(_splatObject);
                _splatObject = null;
            }

            if (_runtimeAsset != null)
            {
                DestroyUnityObject(_runtimeAsset);
                _runtimeAsset = null;
            }
        }

        private static void DestroyUnityObject(UnityEngine.Object obj)
        {
            if (obj == null) return;
            if (Application.isPlaying)
            {
                UnityEngine.Object.Destroy(obj);
            }
            else
            {
                UnityEngine.Object.DestroyImmediate(obj);
            }
        }
    }
}
#endif
