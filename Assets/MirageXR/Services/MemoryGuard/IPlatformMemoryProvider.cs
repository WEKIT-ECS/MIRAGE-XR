using System;
using System.IO;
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
    /// Default cross-platform implementation:
    /// <list type="bullet">
    ///   <item>iOS / visionOS devices: <c>os_proc_available_memory()</c> (exact Jetsam headroom).</item>
    ///   <item>Android / Quest devices: <c>ActivityManager.MemoryInfo</c>.</item>
    ///   <item>macOS Editor / Standalone: Mach <c>host_statistics64(HOST_VM_INFO64)</c> (Activity Monitor style available memory).</item>
    ///   <item>Windows Editor / Standalone: <c>GlobalMemoryStatusEx</c> (<c>ullAvailPhys</c>).</item>
    ///   <item>Linux Editor / Standalone: <c>/proc/meminfo</c> (<c>MemAvailable</c>).</item>
    /// </list>
    /// </summary>
    public sealed class PlatformMemoryProvider : IPlatformMemoryProvider
    {
        private const long MegaByte = 1024L * 1024L;

        /// <summary>Observed visionOS per-process Jetsam high-watermark on Apple Vision Pro.</summary>
        public const long VisionOSProcessLimitBytes = 5120L * MegaByte;

        public static PlatformMemoryProvider Default { get; } = new PlatformMemoryProvider();

        private static long _cachedTotalBytes = -1;

#if (UNITY_IOS || UNITY_VISIONOS) && !UNITY_EDITOR
        // Standard Darwin libSystem symbol (iOS 13+ / visionOS 1+): returns exact bytes remaining
        // before Jetsam terminates the process with EXC_RESOURCE.
        [DllImport("__Internal")]
        private static extern ulong os_proc_available_memory();
#endif

#if UNITY_EDITOR_OSX || (UNITY_STANDALONE_OSX && !UNITY_EDITOR)
        private const string LibSystem = "/usr/lib/libSystem.dylib";
        private const int HostVmInfo64 = 4;
        private const int HostVmInfo64Count = 38; // sizeof(vm_statistics64_data_t) / sizeof(integer_t)

        // vm_statistics64 field indices (in 32-bit integer_t units).
        private const int VmFreeCount = 0;
        private const int VmWireCount = 3;
        private const int VmInactiveCount = 2;
        private const int VmPurgeableCount = 22;
        private const int VmSpeculativeCount = 23;
        private const int VmCompressorPageCount = 32;
        private const int VmInternalPageCount = 35;

        [DllImport(LibSystem)]
        private static extern uint mach_host_self();

        [DllImport(LibSystem)]
        private static extern int host_page_size(uint host, out UIntPtr pageSize);

        [DllImport(LibSystem)]
        private static extern int host_statistics64(uint host, int flavor, [Out] int[] hostInfo, ref uint hostInfoCount);

        private static uint _machHost;
#endif

#if UNITY_EDITOR_WIN || (UNITY_STANDALONE_WIN && !UNITY_EDITOR)
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        private struct MemoryStatusEx
        {
            public uint dwLength;
            public uint dwMemoryLoad;
            public ulong ullTotalPhys;
            public ulong ullAvailPhys;
            public ulong ullTotalPageFile;
            public ulong ullAvailPageFile;
            public ulong ullTotalVirtual;
            public ulong ullAvailVirtual;
            public ulong ullAvailExtendedVirtual;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GlobalMemoryStatusEx(ref MemoryStatusEx buffer);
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
            long totalBytes = GetTotalPhysicalBytes();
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
#else
            if (TryQueryHostAvailableMemory(out long hostAvail, out long hostTotal))
            {
                return new MemorySnapshot(
                    hostAvail,
                    hostTotal > 0 ? hostTotal : totalBytes,
                    usedBytes,
                    isEstimated: false);
            }
#endif

            bool isEditorOrDesktop =
#if UNITY_EDITOR || UNITY_STANDALONE
                true;
#else
                false;
#endif
            long unityAllocated = QueryUnityAllocatedBytes();
            long estimatedAvail = ComputeFallbackAvailableBytes(totalBytes, isEditorOrDesktop ? unityAllocated : usedBytes, isEditorOrDesktop, IsVisionOS);
            return new MemorySnapshot(estimatedAvail, totalBytes, usedBytes, isEstimated: true);
        }

        /// <summary>
        /// Conservative fallback used only when the OS memory query is unavailable.
        /// Editor/Desktop: physical RAM is shared with the OS and the Editor itself, so budget 75% of
        /// physical RAM minus Unity's own live allocations (NOT the whole Editor RSS, which routinely
        /// exceeds 8 GB and previously collapsed the budget to 0).
        /// Devices: per-process cap (5 GB on visionOS, 60% of RAM elsewhere) minus process usage.
        /// </summary>
        public static long ComputeFallbackAvailableBytes(long totalBytes, long usedBytes, bool isEditorOrDesktop, bool isVisionOS)
        {
            long safeTotal = totalBytes > 0 ? totalBytes : 4096L * MegaByte;
            long safeUsed = Math.Max(0L, usedBytes);

            if (isEditorOrDesktop)
            {
                long desktopCap = (long)(safeTotal * 0.75d);
                // Never report less than 25% of physical RAM on a desktop host as available; the OS
                // can page out idle memory and a zero budget would block every asset.
                long floor = safeTotal / 4L;
                return Math.Max(floor, desktopCap - safeUsed);
            }

            long processCap = isVisionOS
                ? Math.Min(VisionOSProcessLimitBytes, safeTotal)
                : (long)(safeTotal * 0.6d);
            return Math.Max(0L, processCap - safeUsed);
        }

        private static long GetTotalPhysicalBytes()
        {
            long cached = System.Threading.Interlocked.Read(ref _cachedTotalBytes);
            if (cached >= 0)
            {
                return cached;
            }

            long total = 0;
            try
            {
                total = (long)Math.Max(0, SystemInfo.systemMemorySize) * MegaByte;
            }
            catch
            {
                // SystemInfo may be unavailable off the main thread; fall back to OS query below.
            }

            if (total <= 0 && TryQueryHostAvailableMemory(out _, out long hostTotal))
            {
                total = hostTotal;
            }

            if (total > 0)
            {
                System.Threading.Interlocked.Exchange(ref _cachedTotalBytes, total);
            }
            return total;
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

            return QueryUnityAllocatedBytes();
        }

        private static long QueryUnityAllocatedBytes()
        {
            long unityTotal = 0;
            try
            {
                unityTotal = Profiler.GetTotalAllocatedMemoryLong();
            }
            catch
            {
                // Profiler may be unavailable off the main thread.
            }
            long managedTotal = GC.GetTotalMemory(false);
            return Math.Max(unityTotal, managedTotal);
        }

        /// <summary>
        /// Queries real OS-level available physical memory on Editor/Desktop hosts.
        /// Returns <c>false</c> on unsupported platforms or if the query fails.
        /// </summary>
        public static bool TryQueryHostAvailableMemory(out long availableBytes, out long totalBytes)
        {
            availableBytes = 0;
            totalBytes = 0;
#if UNITY_EDITOR_OSX || (UNITY_STANDALONE_OSX && !UNITY_EDITOR)
            return TryQueryMacAvailableMemory(out availableBytes, out totalBytes);
#elif UNITY_EDITOR_WIN || (UNITY_STANDALONE_WIN && !UNITY_EDITOR)
            return TryQueryWindowsAvailableMemory(out availableBytes, out totalBytes);
#elif UNITY_EDITOR_LINUX || (UNITY_STANDALONE_LINUX && !UNITY_EDITOR)
            return TryQueryLinuxAvailableMemory(out availableBytes, out totalBytes);
#else
            return false;
#endif
        }

#if UNITY_EDITOR_OSX || (UNITY_STANDALONE_OSX && !UNITY_EDITOR)
        private static bool TryQueryMacAvailableMemory(out long availableBytes, out long totalBytes)
        {
            availableBytes = 0;
            totalBytes = 0;
            try
            {
                if (_machHost == 0)
                {
                    _machHost = mach_host_self();
                }

                if (host_page_size(_machHost, out UIntPtr pageSizePtr) != 0)
                {
                    return false;
                }

                long pageSize = (long)pageSizePtr.ToUInt64();
                if (pageSize <= 0)
                {
                    return false;
                }

                var info = new int[HostVmInfo64Count];
                uint count = HostVmInfo64Count;
                if (host_statistics64(_machHost, HostVmInfo64, info, ref count) != 0)
                {
                    return false;
                }

                long free = (uint)info[VmFreeCount];
                long inactive = (uint)info[VmInactiveCount];
                long wired = (uint)info[VmWireCount];
                long purgeable = (uint)info[VmPurgeableCount];
                long speculative = (uint)info[VmSpeculativeCount];
                long compressed = (uint)info[VmCompressorPageCount];
                long internalPages = (uint)info[VmInternalPageCount];

                long sysTotal = 0;
                try
                {
                    sysTotal = (long)Math.Max(0, SystemInfo.systemMemorySize) * MegaByte;
                }
                catch
                {
                    // Off main thread; derive below.
                }

                // Activity Monitor: Memory Used = App Memory (internal - purgeable) + Wired + Compressed.
                long appPages = Math.Max(0L, internalPages - purgeable);
                long usedPages = appPages + wired + compressed;

                if (sysTotal <= 0)
                {
                    // Approximate total from counted pages when SystemInfo is not accessible.
                    sysTotal = (free + inactive + speculative + wired + compressed + internalPages) * pageSize;
                }

                long available = sysTotal - usedPages * pageSize;
                long reclaimable = (free + inactive + speculative + purgeable) * pageSize;
                if (available <= 0)
                {
                    available = reclaimable;
                }

                totalBytes = sysTotal;
                availableBytes = Math.Max(0L, Math.Min(available, sysTotal));
                return availableBytes > 0;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[PlatformMemoryProvider] macOS host_statistics64 query failed: {e.Message}");
                return false;
            }
        }
#endif

#if UNITY_EDITOR_WIN || (UNITY_STANDALONE_WIN && !UNITY_EDITOR)
        private static bool TryQueryWindowsAvailableMemory(out long availableBytes, out long totalBytes)
        {
            availableBytes = 0;
            totalBytes = 0;
            try
            {
                var status = new MemoryStatusEx { dwLength = (uint)Marshal.SizeOf<MemoryStatusEx>() };
                if (!GlobalMemoryStatusEx(ref status))
                {
                    return false;
                }

                totalBytes = status.ullTotalPhys > long.MaxValue ? long.MaxValue : (long)status.ullTotalPhys;
                availableBytes = status.ullAvailPhys > long.MaxValue ? long.MaxValue : (long)status.ullAvailPhys;
                return availableBytes > 0;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[PlatformMemoryProvider] Windows GlobalMemoryStatusEx query failed: {e.Message}");
                return false;
            }
        }
#endif

#if UNITY_EDITOR_LINUX || (UNITY_STANDALONE_LINUX && !UNITY_EDITOR)
        private static bool TryQueryLinuxAvailableMemory(out long availableBytes, out long totalBytes)
        {
            availableBytes = 0;
            totalBytes = 0;
            try
            {
                foreach (string line in File.ReadLines("/proc/meminfo"))
                {
                    if (line.StartsWith("MemTotal:", StringComparison.Ordinal))
                    {
                        totalBytes = ParseMeminfoKb(line) * 1024L;
                    }
                    else if (line.StartsWith("MemAvailable:", StringComparison.Ordinal))
                    {
                        availableBytes = ParseMeminfoKb(line) * 1024L;
                    }

                    if (totalBytes > 0 && availableBytes > 0)
                    {
                        break;
                    }
                }
                return availableBytes > 0;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[PlatformMemoryProvider] Linux /proc/meminfo query failed: {e.Message}");
                return false;
            }
        }

        private static long ParseMeminfoKb(string line)
        {
            int colon = line.IndexOf(':');
            if (colon < 0) return 0;
            string rest = line.Substring(colon + 1).Trim();
            int space = rest.IndexOf(' ');
            string number = space > 0 ? rest.Substring(0, space) : rest;
            return long.TryParse(number, out long kb) ? kb : 0;
        }
#endif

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
