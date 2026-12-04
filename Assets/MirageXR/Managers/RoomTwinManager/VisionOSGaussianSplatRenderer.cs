#if UNITY_VISIONOS && !UNITY_EDITOR
using System;
using System.Runtime.InteropServices;
using System.Threading;
using Cysharp.Threading.Tasks;
using Gsplat;
using Gsplat.Formats;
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

        [DllImport("__Internal")]
        private static extern bool MirageXR_VisionOS_IsGaussianSplatSupported();

        [DllImport("__Internal")]
        private static extern bool MirageXR_VisionOS_HasPolySpatialEntity(int parentInstanceId);

        [DllImport("__Internal")]
        private static extern bool MirageXR_VisionOS_LoadGaussianSplat(
            int handleId,
            int parentInstanceId,
            int splatCount,
            int shDegree,
            int floatsPerSplat,
            IntPtr dataPtr,
            int byteLength);

        [DllImport("__Internal")]
        private static extern void MirageXR_VisionOS_SetGaussianSplatVisible(int handleId, bool visible);

        [DllImport("__Internal")]
        private static extern void MirageXR_VisionOS_UnloadGaussianSplat(int handleId);

        public async UniTask<bool> LoadSpzAsync(
            byte[] spzBytes,
            GameObject parent,
            string label = null,
            CancellationToken cancellationToken = default)
        {
            if (spzBytes == null || spzBytes.Length == 0 || parent == null)
            {
                Debug.LogError("[VisionOSGaussianSplatRenderer] Invalid SPZ bytes or parent GameObject.");
                return false;
            }

            if (!MirageXR_VisionOS_IsGaussianSplatSupported())
            {
                Debug.LogError("[VisionOSGaussianSplatRenderer] RealityKit GaussianSplatComponent requires visionOS 27.0 or newer.");
                return false;
            }

            Unload();

            _loadCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            var ct = _loadCts.Token;

            PackedRealityKitSplatData packed;
            try
            {
                // Decode SPZ (v1-v4, including Zstd v4 and Adobe coordinates) and convert to
                // RealityKit RUB interleaved buffers off the main thread.
                packed = await UniTask.RunOnThreadPool(() =>
                {
                    var decoded = PlayCanvasSpzReader.Read(spzBytes, SourceCoordinates.RUB);
                    return VisionOSGaussianSplatBufferPacker.Pack(decoded);
                }, cancellationToken: ct);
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

            await UniTask.SwitchToMainThread();

            if (ct.IsCancellationRequested || parent == null)
            {
                return false;
            }

            if (packed.Count <= 0 || packed.InterleavedFloats == null || packed.InterleavedFloats.Length == 0)
            {
                Debug.LogWarning($"[VisionOSGaussianSplatRenderer] Decoded SPZ '{label}' contains zero splats.");
                return false;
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

                if (MirageXR_VisionOS_HasPolySpatialEntity(parentInstanceId))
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
            int byteLength = checked(packed.InterleavedFloats.Length * sizeof(float));

            GCHandle pin = GCHandle.Alloc(packed.InterleavedFloats, GCHandleType.Pinned);
            bool attached;
            try
            {
                attached = MirageXR_VisionOS_LoadGaussianSplat(
                    handleId,
                    parentInstanceId,
                    packed.Count,
                    packed.ShDegree,
                    packed.FloatsPerSplat,
                    pin.AddrOfPinnedObject(),
                    byteLength);
            }
            finally
            {
                pin.Free();
            }

            if (!attached)
            {
                Debug.LogError($"[VisionOSGaussianSplatRenderer] Native RealityKit bridge failed to attach GaussianSplatComponent for '{label}'.");
                return false;
            }

            _activeHandleId = handleId;
            Debug.Log($"[VisionOSGaussianSplatRenderer] Attached {packed.Count:N0} splats (SH degree {packed.ShDegree}) to RealityKit Entity for '{label}'.");
            return true;
        }

        public void SetVisible(bool visible)
        {
            if (_activeHandleId > 0)
            {
                MirageXR_VisionOS_SetGaussianSplatVisible(_activeHandleId, visible);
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
