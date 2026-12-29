#if UNITY_VISIONOS && !UNITY_EDITOR
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Cysharp.Threading.Tasks;
using LearningExperienceEngine.NewDataModel;
using UnityEngine;

namespace MirageXR
{
    /// <summary>
    /// Renders Gaussian Splat (.spz) Digital Twins natively on visionOS 27.0+ under Unity
    /// PolySpatial by attaching a RealityKit <c>GaussianSplatComponent</c> entity to the
    /// PolySpatial entity backing <c>RoomTwinManager</c>'s <c>_roomModel</c> GameObject.
    /// </summary>
    public sealed class VisionOSGaussianSplatRenderer : IDigitalTwinSplatRenderer
    {
        private const int MaxEntityLookupFrames = 15;
        private static int _nextHandleId = 1;

        private int _activeHandleId;
        private CancellationTokenSource _loadCts;

        // Use explicit Int32 (0/1) and Int64 byteLength across the C ABI to avoid IL2CPP
        // bool-marshaling width mismatches and 2 GB Int32 overflow limits.
        [DllImport("__Internal")]
        private static extern int MirageXR_VisionOS_IsGaussianSplatSupported();

        [DllImport("__Internal")]
        private static extern int MirageXR_VisionOS_HasPolySpatialEntity(int parentInstanceId);

        [DllImport("__Internal")]
        private static extern int MirageXR_VisionOS_LoadGaussianSplat(
            int handleId,
            int parentInstanceId,
            int splatCount,
            int shDegree,
            int strideBytes,
            IntPtr dataPtr,
            long byteLength,
            int[] chunkCounts,
            int chunkCount);

        [DllImport("__Internal")]
        private static extern int MirageXR_VisionOS_GetLastGaussianSplatError(
            byte[] buffer,
            int bufferCapacity);

        [DllImport("__Internal")]
        private static extern int MirageXR_VisionOS_GetLastGaussianSplatStatus(
            byte[] buffer,
            int bufferCapacity);

        [DllImport("__Internal")]
        private static extern void MirageXR_VisionOS_SetGaussianSplatVisible(int handleId, int visible);

        [DllImport("__Internal")]
        private static extern void MirageXR_VisionOS_UnloadGaussianSplat(int handleId);

        public UniTask<bool> LoadSpzAsync(
            byte[] spzBytes,
            GameObject parent,
            string label = null,
            CancellationToken cancellationToken = default)
        {
            if (spzBytes == null || spzBytes.Length == 0 || parent == null)
            {
                Debug.LogError("[VisionOSGaussianSplatRenderer] Invalid SPZ bytes or parent GameObject.");
                return UniTask.FromResult(false);
            }

            var memCheck = AssetMemoryGuard.Instance.CheckBytesBeforeUnpack(spzBytes, AssetKind.SpzSplat, label);
            if (!memCheck.Allowed)
            {
                AssetMemoryGuard.NotifyBlocked(memCheck, showUserDialog: false);
                return UniTask.FromResult(false);
            }

            Debug.Log($"[VisionOSGaussianSplatRenderer] Loading SPZ from memory '{label}' ({spzBytes.Length / (1024f * 1024f):F1} MB compressed).");
            return LoadSpzInternalAsync(
                ct =>
                {
                    using var ms = new MemoryStream(spzBytes, writable: false);
                    return VisionOSGaussianSplatBufferPacker.DecodeAndPackFromStream(ms, ct);
                },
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
                Debug.LogError($"[VisionOSGaussianSplatRenderer] Invalid SPZ file path '{filePath}' or parent GameObject.");
                return UniTask.FromResult(false);
            }

            var memCheck = AssetMemoryGuard.Instance.CheckFileBeforeUnpack(filePath, AssetKind.SpzSplat, label);
            if (!memCheck.Allowed)
            {
                AssetMemoryGuard.NotifyBlocked(memCheck, showUserDialog: false);
                return UniTask.FromResult(false);
            }

            long fileSize = new FileInfo(filePath).Length;
            Debug.Log($"[VisionOSGaussianSplatRenderer] Streaming SPZ from disk '{label}' ({fileSize / (1024f * 1024f):F1} MB compressed).");
            return LoadSpzInternalAsync(
                ct => VisionOSGaussianSplatBufferPacker.DecodeAndPackFromFile(filePath, ct),
                parent,
                label,
                cancellationToken);
        }

        private async UniTask<bool> LoadSpzInternalAsync(
            Func<CancellationToken, PackedRealityKitSplatBuffer> decodeAndPack,
            GameObject parent,
            string label,
            CancellationToken cancellationToken)
        {
            if (MirageXR_VisionOS_IsGaussianSplatSupported() == 0)
            {
                Debug.LogError("[VisionOSGaussianSplatRenderer] RealityKit GaussianSplatComponent requires visionOS 27.0 or newer.");
                return false;
            }

            Unload();

            _loadCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            var ct = _loadCts.Token;

            PackedRealityKitSplatBuffer packed;
            try
            {
                // Stream-decode SPZ directly into a single compact Float16 unmanaged buffer off the
                // main thread (bypassing BoehmGC large-object allocations for GZip SPZ v1-v3).
                packed = await UniTask.RunOnThreadPool(() => decodeAndPack(ct), cancellationToken: ct);
            }
            catch (OperationCanceledException)
            {
                return false;
            }
            catch (Exception e)
            {
                Debug.LogError($"[VisionOSGaussianSplatRenderer] Failed to decode/pack SPZ '{label}': {e}");
                return false;
            }

            using (packed)
            {
                await UniTask.SwitchToMainThread();

                if (ct.IsCancellationRequested || parent == null)
                {
                    return false;
                }

                if (packed == null || packed.Count <= 0 || packed.DataPtr == IntPtr.Zero || packed.ByteLength <= 0)
                {
                    Debug.LogWarning($"[VisionOSGaussianSplatRenderer] Decoded SPZ '{label}' contains zero splats.");
                    return false;
                }

                int[] chunkCounts = packed.ChunkCounts ?? new[] { packed.Count };
                string decimationNote = packed.OriginalCount > packed.Count
                    ? $" (decimated from {packed.OriginalCount:N0} by importance)"
                    : string.Empty;
                string chunkLabel = chunkCounts.Length == 1 ? "1 chunk" : $"{chunkCounts.Length} interleaved chunks";
                Debug.Log(
                    $"[VisionOSGaussianSplatRenderer] Decoded '{label}': {packed.Count:N0} splats{decimationNote}, " +
                    $"{chunkLabel}, SH={packed.ShDegree}, " +
                    $"stride={packed.StrideBytes} B, staging={packed.ByteLength / (1024f * 1024f):F1} MB " +
                    $"(streaming={packed.UsedStreamingDecoder}).");

                // If the fallback managed decoder was used (SPZ v4 Zstd), reclaim GsplatDecodedData
                // before RealityKit allocates its Metal LowLevelBuffer.
                if (!packed.UsedStreamingDecoder)
                {
                    GC.Collect();
                }

                // Wait for PolySpatial to synchronize the newly created Unity parent GameObject
                // to a RealityKit Entity before attaching the native splat child entity.
                int parentInstanceId = parent.GetInstanceID();
                bool entityReady = false;
                for (int frame = 0; frame < MaxEntityLookupFrames; frame++)
                {
                    if (ct.IsCancellationRequested || parent == null)
                    {
                        return false;
                    }

                    if (MirageXR_VisionOS_HasPolySpatialEntity(parentInstanceId) != 0)
                    {
                        entityReady = true;
                        break;
                    }

                    await UniTask.Yield(PlayerLoopTiming.PostLateUpdate, ct);
                }

                if (!entityReady)
                {
                    Debug.LogError($"[VisionOSGaussianSplatRenderer] Timed out waiting for PolySpatial Entity for instanceId={parentInstanceId}.");
                    return false;
                }

                int handleId = Interlocked.Increment(ref _nextHandleId);
                bool attached = MirageXR_VisionOS_LoadGaussianSplat(
                    handleId,
                    parentInstanceId,
                    packed.Count,
                    packed.ShDegree,
                    packed.StrideBytes,
                    packed.DataPtr,
                    packed.ByteLength,
                    chunkCounts,
                    chunkCounts.Length) != 0;

                if (!attached)
                {
                    string nativeError = GetNativeLastError();
                    string detail = string.IsNullOrEmpty(nativeError) ? string.Empty : $" Reason: {nativeError}";
                    Debug.LogError($"[VisionOSGaussianSplatRenderer] Native RealityKit bridge failed to attach GaussianSplatComponent for '{label}'.{detail}");
                    return false;
                }

                _activeHandleId = handleId;
                string attachedChunkLabel = chunkCounts.Length == 1 ? "1 chunk" : $"{chunkCounts.Length} interleaved chunks";
                Debug.Log(
                    $"[VisionOSGaussianSplatRenderer] Attached {packed.Count:N0} splats across {attachedChunkLabel} " +
                    $"(SH degree {packed.ShDegree}) to RealityKit Entity for '{label}'.");
                LogDelayedRenderingStatusAsync(label, ct).Forget();
                return true;
            }
        }

        private static async UniTaskVoid LogDelayedRenderingStatusAsync(string label, CancellationToken ct)
        {
            string lastReported = string.Empty;
            int[] delaysMs = { 1000, 3000 };
            foreach (int delayMs in delaysMs)
            {
                try
                {
                    await UniTask.Delay(delayMs, cancellationToken: ct);
                }
                catch (OperationCanceledException)
                {
                    return;
                }

                string status = GetNativeRenderingStatus();
                if (!string.IsNullOrEmpty(status) && status != lastReported)
                {
                    lastReported = status;
                    if (status.IndexOf("isRenderingLimited=true", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        Debug.LogWarning($"[VisionOSGaussianSplatRenderer] RealityKit throttled '{label}': {status}");
                    }
                    else
                    {
                        Debug.Log($"[VisionOSGaussianSplatRenderer] RealityKit status for '{label}': {status}");
                    }
                }
            }
        }

        private static string GetNativeLastError()
        {
            try
            {
                var buffer = new byte[1024];
                int len = MirageXR_VisionOS_GetLastGaussianSplatError(buffer, buffer.Length);
                if (len > 0)
                {
                    return Encoding.UTF8.GetString(buffer, 0, Math.Min(len, buffer.Length));
                }
            }
            catch
            {
                // Best-effort diagnostics only.
            }
            return string.Empty;
        }

        private static string GetNativeRenderingStatus()
        {
            try
            {
                var buffer = new byte[1024];
                int len = MirageXR_VisionOS_GetLastGaussianSplatStatus(buffer, buffer.Length);
                if (len > 0)
                {
                    return Encoding.UTF8.GetString(buffer, 0, Math.Min(len, buffer.Length));
                }
            }
            catch
            {
                // Best-effort diagnostics only.
            }
            return string.Empty;
        }

        public void SetVisible(bool visible)
        {
            if (_activeHandleId > 0)
            {
                MirageXR_VisionOS_SetGaussianSplatVisible(_activeHandleId, visible ? 1 : 0);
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

            if (_activeHandleId > 0)
            {
                MirageXR_VisionOS_UnloadGaussianSplat(_activeHandleId);
                _activeHandleId = 0;
            }
        }
    }
}
#endif
