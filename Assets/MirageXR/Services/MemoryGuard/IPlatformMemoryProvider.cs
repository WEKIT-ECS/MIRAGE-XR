using System;
using System.Runtime.InteropServices;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Profiling;

namespace MirageXR.MemoryGuard
{
    /// <summary>
    /// Snapshot of current process/device memory headroom used to guard large asset allocations.
    /// </summary>
    public readonly struct MemorySnapshot
    {
        /// <summary>Estimated bytes currently available to this process before OS memory termination.</summary>
        public long AvailableBytes { get; }

        /// <summary>Total device physical RAM in bytes (0 if unavailable).</summary>
        public long TotalBytes { get; }

        /// <summary>Current process memory usage in bytes (0 if unavailable).</summary>
        public long UsedBytes { get; }

        /// <summary>True when <see cref="AvailableBytes"/> was approximated rather than queried directly from the OS.</summary>
        public bool IsEstimated { get; }

        public MemorySnapshot(long availableBytes, long totalBytes, long usedBytes, bool isEstimated)
        {
            AvailableBytes = Math.Max(0L, availableBytes);
            TotalBytes = Math.Max(0L, totalBytes);
            UsedBytes = Math.Max(0L, usedBytes);
            IsEstimated = isEstimated;
        }
    }

    /// <summary>
    /// Platform abstraction for querying live available memory headroom and platform safety reserves.
    /// Injectable for deterministic unit tests across device profiles.
    /// </summary>
    public interface IPlatformMemoryProvider
    {
        /// <summary>Whether the target runtime uses visionOS PolySpatial + RealityKit rendering.</summary>
        bool IsVisionOS { get; }

        /// <summary>Minimum memory (in bytes) that must remain free after loading an asset.</summary>
        long MinimumSafetyReserveBytes { get; }

        /// <summary>Fraction of available headroom reserved for OS, UI, and runtime readback spikes (0..1).</summary>
        double SafetyReserveFraction { get; }

        /// <summary>Queries the current memory headroom snapshot.</summary>
        MemorySnapshot GetMemorySnapshot();
    }

    /// <summary>
    /// Default cross-platform implementation using <c>os_proc_available_memory()</c> on iOS/visionOS,
    /// <c>ActivityManager.MemoryInfo</c> on Android/Quest, and <c>SystemInfo</c> + <c>ProfilerRecorder</c>
    /// on Desktop/Editor.
    /// </summary>
    public sealed class PlatformMemoryProvider : IPlatformMemoryProvider
    {
        private const long MegaByte = 1024L * 1024L;

        public static PlatformMemoryProvider Default { get; } = new PlatformMemoryProvider();

#if (UNITY_IOS || UNITY_VISIONOS) && !UNITY_EDITOR
        // Standard Darwin libSystem symbol (iOS 13+ / visionOS 1+): returns exact bytes remaining
        // before Jetsam terminates the process with EXC_RESOURCE.
        [DllImport("__Internal")]
        private static extern ulong os_proc_available_memory();
#endif

        public bool IsVisionOS
        {
            get
            {
#if UNITY_VISIONOS && !UNITY_EDITOR
                return true;
#else
                return false;
#endif
            }
        }

        public long MinimumSafetyReserveBytes
        {
            get
            {
#if UNITY_VISIONOS && !UNITY_EDITOR
                // Reserve extra headroom on visionOS for PolySpatial texture sync (GetPixels32)
                // and RealityKit frame/sort buffers under the 5 GB Jetsam cap.
                return 640L * MegaByte;
#elif (UNITY_IOS || UNITY_ANDROID) && !UNITY_EDITOR
                return 256L * MegaByte;
#else
                return 512L * MegaByte;
#endif
            }
        }

        public double SafetyReserveFraction
        {
            get
            {
#if (UNITY_VISIONOS || UNITY_IOS || UNITY_ANDROID) && !UNITY_EDITOR
                return 0.25d;
#else
                return 0.20d;
#endif
            }
        }

        public MemorySnapshot GetMemorySnapshot()
        {
            long totalBytes = (long)Math.Max(0, SystemInfo.systemMemorySize) * MegaByte;
            long usedBytes = QueryProcessUsedBytes();

#if (UNITY_IOS || UNITY_VISIONOS) && !UNITY_EDITOR
            try
            {
                ulong avail = os_proc_available_memory();
                if (avail > 0)
                {
                    long clamped = avail > (ulong)long.MaxValue ? long.MaxValue : (long)avail;
                    return new MemorySnapshot(clamped, totalBytes, usedBytes, isEstimated: false);
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[PlatformMemoryProvider] os_proc_available_memory failed, using fallback: {e.Message}");
            }
#elif UNITY_ANDROID && !UNITY_EDITOR
            if (TryQueryAndroidAvailableMemory(out long androidAvail, out long androidTotal))
            {
                return new MemorySnapshot(
                    androidAvail,
                    androidTotal > 0 ? androidTotal : totalBytes,
                    usedBytes,
                    isEstimated: false);
            }
#endif

            // Fallback (Editor / Desktop / query failure): derive conservative per-process cap.
            long processCap = totalBytes > 0
                ? Math.Min(totalBytes / 2L, 8192L * MegaByte)
                : 2048L * MegaByte;
            long estimatedAvail = Math.Max(0L, processCap - usedBytes);
            return new MemorySnapshot(estimatedAvail, totalBytes, usedBytes, isEstimated: true);
        }

        private static long QueryProcessUsedBytes()
        {
            try
            {
                using var recorder = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "System Used Memory");
                if (recorder.Valid && recorder.CurrentValue > 0)
                {
                    return recorder.CurrentValue;
                }
            }
            catch
            {
                // Ignore if ProfilerRecorder is unavailable in this player configuration.
            }

            long unityTotal = Profiler.GetTotalAllocatedMemoryLong();
            long managedTotal = GC.GetTotalMemory(false);
            return Math.Max(unityTotal, managedTotal);
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        private static bool TryQueryAndroidAvailableMemory(out long availableAboveThreshold, out long totalBytes)
        {
            availableAboveThreshold = 0;
            totalBytes = 0;
            try
            {
                using var unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                using var activity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity");
                if (activity == null) return false;

                using var activityManager = activity.Call<AndroidJavaObject>("getSystemService", "activity");
                if (activityManager == null) return false;

                using var memInfo = new AndroidJavaObject("android.app.ActivityManager$MemoryInfo");
                activityManager.Call("getMemoryInfo", memInfo);

                long availMem = memInfo.Get<long>("availMem");
                long threshold = memInfo.Get<long>("threshold");
                bool lowMemory = memInfo.Get<bool>("lowMemory");
                totalBytes = memInfo.Get<long>("totalMem");

                if (lowMemory)
                {
                    availableAboveThreshold = 0;
                    return true;
                }

                availableAboveThreshold = Math.Max(0L, availMem - threshold);
                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[PlatformMemoryProvider] Android ActivityManager.MemoryInfo query failed: {e.Message}");
                return false;
            }
        }
#endif
    }
}
