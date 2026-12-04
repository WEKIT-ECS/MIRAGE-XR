using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using Cysharp.Threading.Tasks;
using LearningExperienceEngine.NewDataModel;
using UnityEngine;
using UnityEngine.Networking;

namespace MirageXR.MemoryGuard
{
    /// <summary>
    /// Decision returned by <see cref="AssetMemoryGuard"/> before downloading or unpacking an asset.
    /// </summary>
    public readonly struct MemoryCheckResult
    {
        public bool Allowed { get; }
        public string AssetLabel { get; }
        public AssetMemoryKind Kind { get; }
        public long EstimatedPeakBytes { get; }
        public long EstimatedSteadyStateBytes { get; }
        public long AvailableBytes { get; }
        public long SafeBudgetBytes { get; }
        public long SafetyReserveBytes { get; }
        public string Details { get; }
        public string UserMessage { get; }

        public MemoryCheckResult(
            bool allowed,
            string assetLabel,
            AssetMemoryKind kind,
            long estimatedPeakBytes,
            long estimatedSteadyStateBytes,
            long availableBytes,
            long safeBudgetBytes,
            long safetyReserveBytes,
            string details,
            string userMessage)
        {
            Allowed = allowed;
            AssetLabel = assetLabel ?? string.Empty;
            Kind = kind;
            EstimatedPeakBytes = estimatedPeakBytes;
            EstimatedSteadyStateBytes = estimatedSteadyStateBytes;
            AvailableBytes = availableBytes;
            SafeBudgetBytes = safeBudgetBytes;
            SafetyReserveBytes = safetyReserveBytes;
            Details = details ?? string.Empty;
            UserMessage = userMessage ?? string.Empty;
        }

        public static MemoryCheckResult Allow(string assetLabel, AssetMemoryKind kind, string details = null)
        {
            return new MemoryCheckResult(true, assetLabel, kind, 0, 0, 0, 0, 0, details, string.Empty);
        }
    }

    /// <summary>
    /// Reusable memory-budget guard that checks live platform memory headroom against estimated
    /// asset peak RAM before downloading or unpacking Digital Twins (.glb/.spz) and augmentations.
    /// </summary>
    public sealed class AssetMemoryGuard
    {
        private const int HeadTimeoutSeconds = 8;

        public static AssetMemoryGuard Default { get; } = new AssetMemoryGuard(PlatformMemoryProvider.Default);

        private readonly IPlatformMemoryProvider _memoryProvider;

        public AssetMemoryGuard(IPlatformMemoryProvider memoryProvider)
        {
            _memoryProvider = memoryProvider ?? throw new ArgumentNullException(nameof(memoryProvider));
        }

        public IPlatformMemoryProvider MemoryProvider => _memoryProvider;

        /// <summary>
        /// Computes the safe allocation budget currently available after reserving platform headroom.
        /// </summary>
        public long GetSafeBudgetBytes(out MemorySnapshot snapshot, out long safetyReserveBytes)
        {
            snapshot = _memoryProvider.GetMemorySnapshot();
            long fracReserve = (long)(snapshot.AvailableBytes * Math.Max(0d, Math.Min(0.9d, _memoryProvider.SafetyReserveFraction)));
            safetyReserveBytes = Math.Max(_memoryProvider.MinimumSafetyReserveBytes, fracReserve);
            return Math.Max(0L, snapshot.AvailableBytes - safetyReserveBytes);
        }

        /// <summary>
        /// Computes a maximum safe compressed download byte size for <paramref name="kind"/> based on
        /// current platform memory headroom, suitable for aborting oversized downloads mid-stream.
        /// </summary>
        public long GetMaxSafeDownloadBytes(AssetMemoryKind kind)
        {
            long safeBudget = GetSafeBudgetBytes(out _, out _);
            long multiplier = Math.Max(1L, AssetMemoryEstimator.GetCompressedPeakMultiplier(kind, _memoryProvider.IsVisionOS));
            // Allow a small cushion (1.25x) so header-based inspection gets the final say on borderline files.
            long maxBytes = (long)((safeBudget / (double)multiplier) * 1.25d);
            return Math.Max(16L * 1024L * 1024L, maxBytes);
        }

        /// <summary>
        /// Evaluates whether allocating <paramref name="estimatedPeakBytes"/> fits safely within the
        /// platform's current memory headroom.
        /// </summary>
        public MemoryCheckResult CheckCanAllocate(
            long estimatedPeakBytes,
            long estimatedSteadyStateBytes,
            string assetLabel,
            AssetMemoryKind kind,
            string details = null)
        {
            long safeBudget = GetSafeBudgetBytes(out var snapshot, out long reserve);
            bool allowed = estimatedPeakBytes <= safeBudget;
            string name = string.IsNullOrWhiteSpace(assetLabel) ? "This asset" : $"'{assetLabel}'";
            string userMessage = allowed
                ? string.Empty
                : $"{name} is too large for this device's available memory " +
                  $"(needs ~{AssetMemoryEstimator.FormatMb(estimatedPeakBytes)}, " +
                  $"safe budget ~{AssetMemoryEstimator.FormatMb(safeBudget)}).";

            return new MemoryCheckResult(
                allowed,
                assetLabel,
                kind,
                estimatedPeakBytes,
                estimatedSteadyStateBytes,
                snapshot.AvailableBytes,
                safeBudget,
                reserve,
                details,
                userMessage);
        }

        /// <summary>
        /// Evaluates an <see cref="AssetMemoryEstimate"/> against current platform memory headroom.
        /// </summary>
        public MemoryCheckResult CheckEstimate(AssetMemoryEstimate estimate, string assetLabel, AssetMemoryKind kind)
        {
            return CheckCanAllocate(
                estimate.EstimatedPeakBytes,
                estimate.EstimatedSteadyStateBytes,
                assetLabel,
                kind,
                estimate.Details);
        }

        /// <summary>
        /// Inspects a local file's headers (without decoding pixels or geometry) and verifies whether
        /// unpacking it fits within current platform memory headroom.
        /// </summary>
        public MemoryCheckResult CheckFileBeforeUnpack(string filePath, AssetMemoryKind kind, string assetLabel = null)
        {
            string label = string.IsNullOrWhiteSpace(assetLabel) ? Path.GetFileName(filePath) : assetLabel;
            var estimate = AssetMemoryEstimator.EstimateFromFile(filePath, kind, _memoryProvider.IsVisionOS);
            return CheckEstimate(estimate, label, kind);
        }

        /// <summary>
        /// Inspects an in-memory asset's headers and verifies whether unpacking it fits within
        /// current platform memory headroom.
        /// </summary>
        public MemoryCheckResult CheckBytesBeforeUnpack(byte[] data, AssetMemoryKind kind, string assetLabel = null)
        {
            if (data == null || data.Length == 0)
            {
                return MemoryCheckResult.Allow(assetLabel, kind, "empty payload");
            }

            using var ms = new MemoryStream(data, writable: false);
            var estimate = AssetMemoryEstimator.EstimateFromStream(ms, data.Length, kind, _memoryProvider.IsVisionOS);
            return CheckEstimate(estimate, assetLabel, kind);
        }

        /// <summary>
        /// Performs a lightweight HTTP <c>HEAD</c> request to check <c>Content-Length</c> before
        /// downloading a remote asset. If the server does not support <c>HEAD</c> or omits
        /// <c>Content-Length</c>, returns <see cref="MemoryCheckResult.Allow"/> so the caller falls
        /// through to the post-download pre-unpack header check.
        /// </summary>
        public async UniTask<MemoryCheckResult> CheckRemoteBeforeDownloadAsync(
            string url,
            IReadOnlyDictionary<string, string> headers,
            AssetMemoryKind kind,
            string assetLabel = null,
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(url) ||
                (!url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
                 !url.StartsWith("https://", StringComparison.OrdinalIgnoreCase)))
            {
                return MemoryCheckResult.Allow(assetLabel, kind, "non-HTTP URL");
            }

            using var headRequest = UnityWebRequest.Head(url);
            headRequest.timeout = HeadTimeoutSeconds;
            headRequest.certificateHandler = new BypassCertificateHandler();

            if (headers != null)
            {
                foreach (var kvp in headers)
                {
                    headRequest.SetRequestHeader(kvp.Key, kvp.Value);
                }
            }

            try
            {
                await headRequest.SendWebRequest().WithCancellation(cancellationToken);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception)
            {
                // Server may not support HEAD; fall through cleanly to pre-unpack check.
                return MemoryCheckResult.Allow(assetLabel, kind, "HEAD unavailable");
            }

            if (headRequest.result != UnityWebRequest.Result.Success)
            {
                return MemoryCheckResult.Allow(assetLabel, kind, $"HEAD HTTP {headRequest.responseCode}");
            }

            string contentLengthHeader = headRequest.GetResponseHeader("Content-Length");
            if (string.IsNullOrWhiteSpace(contentLengthHeader) ||
                !long.TryParse(contentLengthHeader.Trim(), out long contentLength) ||
                contentLength <= 0)
            {
                return MemoryCheckResult.Allow(assetLabel, kind, "HEAD missing Content-Length");
            }

            var estimate = AssetMemoryEstimator.EstimateFromCompressedSize(kind, contentLength, _memoryProvider.IsVisionOS);
            return CheckEstimate(estimate, assetLabel ?? url, kind);
        }

        /// <summary>
        /// Logs a detailed memory-guard block diagnostic and optionally displays a user-facing
        /// dialog (or toast fallback) explaining why the asset was not loaded.
        /// </summary>
        public static void NotifyBlocked(MemoryCheckResult result, bool showUserDialog = true)
        {
            Debug.LogWarning(
                $"[AssetMemoryGuard] Blocked {result.Kind} '{result.AssetLabel}': " +
                $"estimatedPeak={AssetMemoryEstimator.FormatMb(result.EstimatedPeakBytes)}, " +
                $"steady={AssetMemoryEstimator.FormatMb(result.EstimatedSteadyStateBytes)}, " +
                $"available={AssetMemoryEstimator.FormatMb(result.AvailableBytes)}, " +
                $"safeBudget={AssetMemoryEstimator.FormatMb(result.SafeBudgetBytes)}, " +
                $"reserve={AssetMemoryEstimator.FormatMb(result.SafetyReserveBytes)} ({result.Details}).");

            if (!showUserDialog || string.IsNullOrWhiteSpace(result.UserMessage))
            {
                return;
            }

            if (DialogWindow.Instance != null)
            {
                DialogWindow.Instance.Show(
                    "Model Too Large",
                    result.UserMessage,
                    new DialogButtonContent("OK"));
            }
            else if (Toast.Instance != null)
            {
                Toast.Instance.Show(result.UserMessage);
            }
        }
    }
}
