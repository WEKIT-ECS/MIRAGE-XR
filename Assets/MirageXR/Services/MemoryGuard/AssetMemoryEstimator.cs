using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using Newtonsoft.Json.Linq;

namespace MirageXR.MemoryGuard
{
    /// <summary>
    /// Categories of runtime assets whose memory footprint can be guarded before download or unpack.
    /// Designed to be reused across Digital Twins (.glb/.spz) and all future augmentations.
    /// </summary>
    public enum AssetMemoryKind
    {
        Unknown = 0,
        GlbMesh = 1,
        SpzSplat = 2,
        Image = 3,
        Video = 4,
        Audio = 5,
        GenericBinary = 6
    }

    /// <summary>
    /// Result of estimating peak and steady-state RAM required to load/render an asset.
    /// </summary>
    public readonly struct AssetMemoryEstimate
    {
        /// <summary>Estimated peak transient RAM in bytes during decode/upload.</summary>
        public long EstimatedPeakBytes { get; }

        /// <summary>Estimated steady-state RAM in bytes retained while the asset is active.</summary>
        public long EstimatedSteadyStateBytes { get; }

        /// <summary>Compressed or on-disk byte size used as input (0 if unknown).</summary>
        public long CompressedBytes { get; }

        /// <summary>True when asset headers (GLB JSON / image headers / SPZ header) were inspected.</summary>
        public bool UsedHeaderInspection { get; }

        /// <summary>Human-readable summary of how the estimate was derived.</summary>
        public string Details { get; }

        public AssetMemoryEstimate(
            long estimatedPeakBytes,
            long estimatedSteadyStateBytes,
            long compressedBytes,
            bool usedHeaderInspection,
            string details)
        {
            EstimatedPeakBytes = Math.Max(0L, estimatedPeakBytes);
            EstimatedSteadyStateBytes = Math.Max(0L, estimatedSteadyStateBytes);
            CompressedBytes = Math.Max(0L, compressedBytes);
            UsedHeaderInspection = usedHeaderInspection;
            Details = details ?? string.Empty;
        }
    }

    /// <summary>
    /// Pure, allocation-light estimators for predicting peak and steady-state memory usage of
    /// Digital Twins (.glb, .spz) and augmentation assets before downloading or unpacking them.
    /// </summary>
    public static class AssetMemoryEstimator
    {
        private const long MegaByte = 1024L * 1024L;
        private const long FixedLoadOverheadBytes = 32L * MegaByte;

        private const uint GlbMagic = 0x46546C67u;     // "glTF"
        private const uint GlbJsonChunk = 0x4E4F534Au; // "JSON"
        private const uint GlbBinChunk = 0x004E4942u;  // "BIN\0"
        private const int MaxGlbJsonChunkBytes = 32 * 1024 * 1024;

        private const uint SpzMagic = 0x5053474Eu;     // "NGSP"
        private const byte GzipByte0 = 0x1F;
        private const byte GzipByte1 = 0x8B;

        /// <summary>
        /// Estimates memory usage solely from a compressed / wire size (used before downloading via
        /// HTTP <c>Content-Length</c>, or as a fallback when headers cannot be inspected).
        /// </summary>
        public static AssetMemoryEstimate EstimateFromCompressedSize(
            AssetMemoryKind kind,
            long compressedBytes,
            bool isVisionOS)
        {
            if (compressedBytes <= 0)
            {
                return new AssetMemoryEstimate(0, 0, 0, usedHeaderInspection: false, "unknown size");
            }

            long peakMultiplier;
            long steadyMultiplier;
            switch (kind)
            {
                case AssetMemoryKind.GlbMesh:
                    // GLB textures (PNG/JPEG/KTX2 -> RGBA32 + mipmaps) and mesh buffers expand
                    // significantly; visionOS PolySpatial adds a GetPixels32 readback copy.
                    peakMultiplier = isVisionOS ? 6L : 4L;
                    steadyMultiplier = isVisionOS ? 4L : 3L;
                    break;
                case AssetMemoryKind.SpzSplat:
                    // On visionOS, streaming Float16 staging + LowLevelBuffer + RealityKit GPU sort
                    // expands ~6x; on UnitySplats (mobile/Quest/Editor) GsplatDecodedData + Spark expands ~10x.
                    peakMultiplier = isVisionOS ? 6L : 10L;
                    steadyMultiplier = isVisionOS ? 3L : 5L;
                    break;
                case AssetMemoryKind.Image:
                    peakMultiplier = isVisionOS ? 16L : 10L;
                    steadyMultiplier = isVisionOS ? 10L : 6L;
                    break;
                case AssetMemoryKind.Video:
                    long videoPeak = Math.Min(compressedBytes, 128L * MegaByte) + 64L * MegaByte;
                    return new AssetMemoryEstimate(
                        videoPeak,
                        64L * MegaByte,
                        compressedBytes,
                        usedHeaderInspection: false,
                        $"video stream estimate ({FormatMb(compressedBytes)} file)");
                case AssetMemoryKind.Audio:
                    peakMultiplier = 6L;
                    steadyMultiplier = 4L;
                    break;
                default:
                    peakMultiplier = 5L;
                    steadyMultiplier = 3L;
                    break;
            }

            long peak = SafeMultiplyAdd(compressedBytes, peakMultiplier, FixedLoadOverheadBytes);
            long steady = SafeMultiply(compressedBytes, steadyMultiplier);
            return new AssetMemoryEstimate(
                peak,
                steady,
                compressedBytes,
                usedHeaderInspection: false,
                $"{kind} compressed estimate ({FormatMb(compressedBytes)} x{peakMultiplier})");
        }

        /// <summary>
        /// Returns the conservative peak expansion multiplier for pre-download size checks.
        /// </summary>
        public static long GetCompressedPeakMultiplier(AssetMemoryKind kind, bool isVisionOS)
        {
            switch (kind)
            {
                case AssetMemoryKind.GlbMesh: return isVisionOS ? 6L : 4L;
                case AssetMemoryKind.SpzSplat: return isVisionOS ? 6L : 10L;
                case AssetMemoryKind.Image: return isVisionOS ? 16L : 10L;
                case AssetMemoryKind.Audio: return 6L;
                case AssetMemoryKind.Video: return 2L;
                default: return 5L;
            }
        }

        /// <summary>
        /// Inspects a file on disk using format-specific lightweight header parsing (no full decode)
        /// to estimate peak and steady-state memory before unpacking.
        /// </summary>
        public static AssetMemoryEstimate EstimateFromFile(string filePath, AssetMemoryKind kind, bool isVisionOS)
        {
            if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
            {
                return new AssetMemoryEstimate(0, 0, 0, usedHeaderInspection: false, "file missing");
            }

            long fileSize = new FileInfo(filePath).Length;
            try
            {
                using var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read, 8192);
                return EstimateFromStream(fs, fileSize, kind, isVisionOS);
            }
            catch
            {
                return EstimateFromCompressedSize(kind, fileSize, isVisionOS);
            }
        }

        /// <summary>
        /// Inspects an in-memory payload or seekable stream using lightweight header parsing.
        /// Restores stream position when <see cref="Stream.CanSeek"/> is true.
        /// </summary>
        public static AssetMemoryEstimate EstimateFromStream(
            Stream stream,
            long compressedBytes,
            AssetMemoryKind kind,
            bool isVisionOS)
        {
            if (stream == null || !stream.CanRead)
            {
                return EstimateFromCompressedSize(kind, compressedBytes, isVisionOS);
            }

            long originalPos = stream.CanSeek ? stream.Position : 0;
            try
            {
                if (kind == AssetMemoryKind.SpzSplat)
                {
                    return EstimateSpzFromStream(stream, compressedBytes, isVisionOS);
                }

                if (kind == AssetMemoryKind.GlbMesh)
                {
                    return EstimateGlbFromStream(stream, compressedBytes, isVisionOS);
                }

                if (kind == AssetMemoryKind.Image)
                {
                    return EstimateImageFromStream(stream, compressedBytes, isVisionOS);
                }

                return EstimateFromCompressedSize(kind, compressedBytes, isVisionOS);
            }
            catch
            {
                return EstimateFromCompressedSize(kind, compressedBytes, isVisionOS);
            }
            finally
            {
                if (stream.CanSeek)
                {
                    stream.Position = originalPos;
                }
            }
        }

        /// <summary>
        /// Reads only the 16-byte SPZ header (directly or inside GZip) to compute exact staging,
        /// GPU buffer, and renderer peak RAM without decompressing the splat arrays.
        /// </summary>
        public static AssetMemoryEstimate EstimateSpzFromStream(Stream stream, long compressedBytes, bool isVisionOS)
        {
            long startPos = stream.CanSeek ? stream.Position : 0;
            byte[] probe = new byte[4];
            if (ReadUpTo(stream, probe, 0, 4) < 4)
            {
                return EstimateFromCompressedSize(AssetMemoryKind.SpzSplat, compressedBytes, isVisionOS);
            }

            if (stream.CanSeek)
            {
                stream.Position = startPos;
            }

            bool isGzip = probe[0] == GzipByte0 && probe[1] == GzipByte1;
            byte[] header = new byte[16];
            if (isGzip)
            {
                using var gzip = new GZipStream(stream, System.IO.Compression.CompressionMode.Decompress, leaveOpen: true);
                if (ReadUpTo(gzip, header, 0, 16) < 16)
                {
                    return EstimateFromCompressedSize(AssetMemoryKind.SpzSplat, compressedBytes, isVisionOS);
                }
            }
            else
            {
                if (ReadUpTo(stream, header, 0, 16) < 16)
                {
                    return EstimateFromCompressedSize(AssetMemoryKind.SpzSplat, compressedBytes, isVisionOS);
                }
            }

            uint magic = BitConverter.ToUInt32(header, 0);
            if (magic != SpzMagic)
            {
                return EstimateFromCompressedSize(AssetMemoryKind.SpzSplat, compressedBytes, isVisionOS);
            }

            uint version = BitConverter.ToUInt32(header, 4);
            long numPoints = BitConverter.ToUInt32(header, 8);
            int fileShDegree = Math.Min((int)header[12], 4);
            int clampedShDegree = Math.Min(fileShDegree, VisionOSGaussianSplatBufferPacker.MaxRealityKitShDegree);
            int restCoeffs = ShDegreeToRestCoeffCount(fileShDegree);

            long peak;
            long steady;
            if (isVisionOS)
            {
                int stride = VisionOSGaussianSplatBufferPacker.GetStrideBytes(clampedShDegree);
                long initialStagingBytes = SafeMultiply(numPoints, stride);
                long uploadedPoints = Math.Min(numPoints, VisionOSGaussianSplatBufferPacker.DefaultVisionOSTargetSplatBudget);
                long uploadedBufferBytes = SafeMultiply(uploadedPoints, stride);
                long decimationScratchBytes = numPoints > uploadedPoints ? SafeMultiply(numPoints, 8L) : 0L;
                // RealityKit internal GPU sort indices + projection buffers (~64 B/splat) for uploaded splats.
                long rkGpuOverhead = SafeMultiply(uploadedPoints, 64L);
                steady = SafeAdd(uploadedBufferBytes, rkGpuOverhead);

                if (isGzip && version >= 1 && version <= 3)
                {
                    // Phase 1: full decoded staging + decimation scratch + shrunk ReAlloc;
                    // Phase 2: shrunk staging + LowLevelBuffer + RK GPU overhead.
                    long phase1Peak = SafeAdd(SafeAdd(initialStagingBytes, decimationScratchBytes), uploadedBufferBytes);
                    long phase2Peak = SafeAdd(uploadedBufferBytes, steady);
                    peak = SafeAdd(Math.Max(phase1Peak, phase2Peak), FixedLoadOverheadBytes);
                }
                else
                {
                    // SPZ v4 (Zstd) fallback temporarily holds SpzData + GsplatDecodedData before packing.
                    long spzRaw = SafeMultiply(numPoints, 20L + restCoeffs * 3L);
                    long decoded = SafeMultiply(numPoints, 56L + restCoeffs * 12L);
                    peak = SafeAdd(SafeAdd(SafeAdd(spzRaw, decoded), SafeAdd(initialStagingBytes, steady)), FixedLoadOverheadBytes);
                }
            }
            else
            {
                // Mobile / Quest / Editor (arloopa/UnitySplats): SpzData + GsplatDecodedData + Spark GPU asset.
                long spzRaw = SafeMultiply(numPoints, 20L + restCoeffs * 3L);
                long decoded = SafeMultiply(numPoints, 56L + restCoeffs * 12L);
                long sparkGpu = SafeMultiply(numPoints, 32L + restCoeffs * 6L);
                steady = sparkGpu;
                peak = SafeAdd(SafeAdd(SafeAdd(spzRaw, decoded), sparkGpu), FixedLoadOverheadBytes);
            }

            string container = isGzip ? "gzip" : "zstd";
            string details = $"SPZ v{version} ({container}): {numPoints:N0} splats, SH={fileShDegree}";
            return new AssetMemoryEstimate(peak, steady, compressedBytes, usedHeaderInspection: true, details);
        }

        /// <summary>
        /// Reads only the GLB 12-byte header, JSON chunk, and embedded image headers (PNG/JPEG/KTX2/WebP)
        /// to predict decoded texture + mesh memory without decoding any pixels or geometry.
        /// </summary>
        public static AssetMemoryEstimate EstimateGlbFromStream(Stream stream, long compressedBytes, bool isVisionOS)
        {
            if (!stream.CanSeek)
            {
                return EstimateFromCompressedSize(AssetMemoryKind.GlbMesh, compressedBytes, isVisionOS);
            }

            long baseOffset = stream.Position;
            byte[] glbHeader = new byte[20]; // 12-byte GLB header + 8-byte chunk-0 header
            if (ReadUpTo(stream, glbHeader, 0, 20) < 20)
            {
                return EstimateFromCompressedSize(AssetMemoryKind.GlbMesh, compressedBytes, isVisionOS);
            }

            uint magic = BitConverter.ToUInt32(glbHeader, 0);
            uint jsonChunkLen = BitConverter.ToUInt32(glbHeader, 12);
            uint jsonChunkType = BitConverter.ToUInt32(glbHeader, 16);
            if (magic != GlbMagic || jsonChunkType != GlbJsonChunk || jsonChunkLen == 0 || jsonChunkLen > MaxGlbJsonChunkBytes)
            {
                return EstimateFromCompressedSize(AssetMemoryKind.GlbMesh, compressedBytes, isVisionOS);
            }

            byte[] jsonBytes = new byte[jsonChunkLen];
            if (ReadUpTo(stream, jsonBytes, 0, (int)jsonChunkLen) < jsonChunkLen)
            {
                return EstimateFromCompressedSize(AssetMemoryKind.GlbMesh, compressedBytes, isVisionOS);
            }

            // Locate optional BIN chunk immediately following chunk 0.
            long binChunkDataStart = -1;
            long binChunkLength = 0;
            byte[] binHeader = new byte[8];
            if (ReadUpTo(stream, binHeader, 0, 8) == 8)
            {
                uint binLen = BitConverter.ToUInt32(binHeader, 0);
                uint binType = BitConverter.ToUInt32(binHeader, 4);
                if (binType == GlbBinChunk)
                {
                    binChunkDataStart = stream.Position;
                    binChunkLength = binLen;
                }
            }

            JObject root = JObject.Parse(Encoding.UTF8.GetString(jsonBytes));

            bool usesDraco = false;
            if (root["extensionsUsed"] is JArray extUsed)
            {
                foreach (var ext in extUsed)
                {
                    if (string.Equals(ext?.ToString(), "KHR_draco_mesh_compression", StringComparison.Ordinal))
                    {
                        usesDraco = true;
                        break;
                    }
                }
            }

            long totalBufferBytes = 0;
            if (root["buffers"] is JArray buffers)
            {
                foreach (var b in buffers)
                {
                    totalBufferBytes = SafeAdd(totalBufferBytes, b?["byteLength"]?.Value<long>() ?? 0L);
                }
            }

            // Inspect embedded image dimensions from bufferViews (without decoding any pixels).
            long totalImageCompressedBytes = 0;
            long totalTextureSteadyBytes = 0;
            long totalTexturePeakBytes = 0;
            int imageCount = 0;
            int inspectedImages = 0;

            var bufferViews = root["bufferViews"] as JArray;
            if (root["images"] is JArray images && bufferViews != null)
            {
                foreach (var img in images)
                {
                    imageCount++;
                    int? bvIndex = img?["bufferView"]?.Value<int?>();
                    if (!bvIndex.HasValue || bvIndex.Value < 0 || bvIndex.Value >= bufferViews.Count)
                    {
                        continue;
                    }

                    var bv = bufferViews[bvIndex.Value];
                    long bvOffset = bv?["byteOffset"]?.Value<long>() ?? 0L;
                    long bvLength = bv?["byteLength"]?.Value<long>() ?? 0L;
                    totalImageCompressedBytes = SafeAdd(totalImageCompressedBytes, bvLength);

                    if (binChunkDataStart >= 0 && bvOffset >= 0 && bvLength > 0 && bvOffset + bvLength <= binChunkLength)
                    {
                        stream.Position = binChunkDataStart + bvOffset;
                        if (TryReadImageDimensions(stream, bvLength, out int w, out int h) && w > 0 && h > 0)
                        {
                            inspectedImages++;
                            long rgbaBytes = SafeMultiply(SafeMultiply(w, h), 4L);
                            // Mipmaps add ~33% (4/3).
                            long withMips = rgbaBytes + (rgbaBytes / 3L);
                            totalTextureSteadyBytes = SafeAdd(totalTextureSteadyBytes, withMips);
                            // On visionOS, PolySpatial texture sync (GetPixels32) allocates a full
                            // temporary RGBA32 copy + GPU copy during upload.
                            long texPeak = isVisionOS ? SafeAdd(SafeMultiply(withMips, 2L), rgbaBytes) : SafeMultiply(withMips, 2L);
                            totalTexturePeakBytes = SafeAdd(totalTexturePeakBytes, texPeak);
                            continue;
                        }
                    }

                    // Fallback if image format wasn't recognized: conservative compressed-to-RGBA estimate.
                    long fallbackTex = SafeMultiply(bvLength, isVisionOS ? 12L : 8L);
                    totalTextureSteadyBytes = SafeAdd(totalTextureSteadyBytes, SafeMultiply(bvLength, 6L));
                    totalTexturePeakBytes = SafeAdd(totalTexturePeakBytes, fallbackTex);
                }
            }

            // Remaining non-image buffer bytes are geometry / vertex / index / animation buffers.
            long geometryBytes = Math.Max(0L, totalBufferBytes - totalImageCompressedBytes);
            long geomSteady = usesDraco ? SafeMultiply(geometryBytes, 4L) : SafeMultiply(geometryBytes, 2L);
            long geomPeak = usesDraco ? SafeMultiply(geometryBytes, 6L) : SafeMultiply(geometryBytes, 3L);

            // GLTFast also holds raw compressed bytes briefly during LoadFile/LoadGltfBinary.
            long fileFloor = SafeMultiply(Math.Max(compressedBytes, totalBufferBytes), isVisionOS ? 3L : 2L);
            long steady = Math.Max(SafeAdd(geomSteady, totalTextureSteadyBytes), Math.Max(compressedBytes, totalBufferBytes));
            long peak = Math.Max(
                SafeAdd(SafeAdd(geomPeak, totalTexturePeakBytes), SafeAdd(compressedBytes, FixedLoadOverheadBytes)),
                SafeAdd(fileFloor, FixedLoadOverheadBytes));

            string details =
                $"GLB ({FormatMb(compressedBytes)}, draco={usesDraco}): " +
                $"geom~{FormatMb(geomPeak)}, textures({inspectedImages}/{imageCount})~{FormatMb(totalTexturePeakBytes)}";

            // Restore baseOffset in finally of caller; also ensure clean state if called directly.
            stream.Position = baseOffset;
            return new AssetMemoryEstimate(peak, steady, compressedBytes, usedHeaderInspection: true, details);
        }

        /// <summary>
        /// Reads only the image header (PNG/JPEG/KTX2/WebP) to estimate decoded RGBA32 + mipmap RAM.
        /// </summary>
        public static AssetMemoryEstimate EstimateImageFromStream(Stream stream, long compressedBytes, bool isVisionOS)
        {
            if (TryReadImageDimensions(stream, compressedBytes > 0 ? compressedBytes : long.MaxValue, out int w, out int h) &&
                w > 0 && h > 0)
            {
                long rgba = SafeMultiply(SafeMultiply(w, h), 4L);
                long withMips = rgba + (rgba / 3L);
                long peak = isVisionOS ? SafeAdd(SafeMultiply(withMips, 2L), rgba) : SafeMultiply(withMips, 2L);
                return new AssetMemoryEstimate(
                    SafeAdd(peak, 4L * MegaByte),
                    withMips,
                    compressedBytes,
                    usedHeaderInspection: true,
                    $"Image {w}x{h}");
            }

            return EstimateFromCompressedSize(AssetMemoryKind.Image, compressedBytes, isVisionOS);
        }

        /// <summary>
        /// Lightweight image dimension header parser supporting PNG, JPEG, KTX2, and WebP without
        /// decoding pixel payloads.
        /// </summary>
        public static bool TryReadImageDimensions(Stream stream, long maxBytesToInspect, out int width, out int height)
        {
            width = 0;
            height = 0;
            if (stream == null || !stream.CanRead || maxBytesToInspect < 12)
            {
                return false;
            }

            long startPos = stream.CanSeek ? stream.Position : 0;
            byte[] head = new byte[32];
            int n = ReadUpTo(stream, head, 0, (int)Math.Min(32, maxBytesToInspect));
            if (n < 12)
            {
                return false;
            }

            // PNG: 89 50 4E 47 0D 0A 1A 0A, IHDR width@16, height@20 (big-endian)
            if (n >= 24 &&
                head[0] == 0x89 && head[1] == 0x50 && head[2] == 0x4E && head[3] == 0x47 &&
                head[4] == 0x0D && head[5] == 0x0A && head[6] == 0x1A && head[7] == 0x0A)
            {
                width = ReadInt32BE(head, 16);
                height = ReadInt32BE(head, 20);
                return width > 0 && height > 0;
            }

            // KTX2: AB 4B 54 58 20 32 30 BB 0D 0A 1A 0A, pixelWidth@20, pixelHeight@24 (little-endian)
            if (n >= 28 &&
                head[0] == 0xAB && head[1] == 0x4B && head[2] == 0x54 && head[3] == 0x58 &&
                head[4] == 0x20 && head[5] == 0x32 && head[6] == 0x30 && head[7] == 0xBB)
            {
                width = BitConverter.ToInt32(head, 20);
                height = BitConverter.ToInt32(head, 24);
                return width > 0 && height > 0;
            }

            // WebP: "RIFF"...."WEBP"
            if (n >= 30 &&
                head[0] == (byte)'R' && head[1] == (byte)'I' && head[2] == (byte)'F' && head[3] == (byte)'F' &&
                head[8] == (byte)'W' && head[9] == (byte)'E' && head[10] == (byte)'B' && head[11] == (byte)'P')
            {
                // VP8X extended header
                if (head[12] == (byte)'V' && head[13] == (byte)'P' && head[14] == (byte)'8' && head[15] == (byte)'X')
                {
                    width = 1 + (head[24] | (head[25] << 8) | (head[26] << 16));
                    height = 1 + (head[27] | (head[28] << 8) | (head[29] << 16));
                    return width > 0 && height > 0;
                }
                // VP8 lossy
                if (head[12] == (byte)'V' && head[13] == (byte)'P' && head[14] == (byte)'8' && head[15] == (byte)' ')
                {
                    width = (head[26] | (head[27] << 8)) & 0x3FFF;
                    height = (head[28] | (head[29] << 8)) & 0x3FFF;
                    return width > 0 && height > 0;
                }
                // VP8L lossless
                if (head[12] == (byte)'V' && head[13] == (byte)'P' && head[14] == (byte)'8' && head[15] == (byte)'L' && head[20] == 0x2F)
                {
                    uint bits = (uint)(head[21] | (head[22] << 8) | (head[23] << 16) | (head[24] << 24));
                    width = (int)(bits & 0x3FFFu) + 1;
                    height = (int)((bits >> 14) & 0x3FFFu) + 1;
                    return width > 0 && height > 0;
                }
            }

            // JPEG: FF D8 -> scan markers for SOF0..SOF2 (FF C0..C2)
            if (head[0] == 0xFF && head[1] == 0xD8 && stream.CanSeek)
            {
                stream.Position = startPos + 2;
                long remaining = Math.Min(maxBytesToInspect - 2, 256 * 1024); // cap header scan at 256 KB
                byte[] seg = new byte[9];
                while (remaining > 4)
                {
                    int b = stream.ReadByte();
                    remaining--;
                    if (b < 0) break;
                    if (b != 0xFF) continue;

                    int marker;
                    do
                    {
                        marker = stream.ReadByte();
                        remaining--;
                    }
                    while (marker == 0xFF && remaining > 0);

                    if (marker < 0 || marker == 0xD9 || marker == 0xDA) break; // EOI or SOS
                    if (marker == 0x00 || (marker >= 0xD0 && marker <= 0xD7)) continue;

                    if (ReadUpTo(stream, seg, 0, 2) < 2) break;
                    remaining -= 2;
                    int segLen = (seg[0] << 8) | seg[1];
                    if (segLen < 2) break;

                    bool isSof = (marker >= 0xC0 && marker <= 0xC3) || (marker >= 0xC5 && marker <= 0xC7) ||
                                 (marker >= 0xC9 && marker <= 0xCB) || (marker >= 0xCD && marker <= 0xCF);
                    if (isSof && segLen >= 7)
                    {
                        if (ReadUpTo(stream, seg, 0, 5) == 5)
                        {
                            height = (seg[1] << 8) | seg[2];
                            width = (seg[3] << 8) | seg[4];
                            return width > 0 && height > 0;
                        }
                        break;
                    }

                    long skip = segLen - 2;
                    if (skip > remaining) break;
                    stream.Position += skip;
                    remaining -= skip;
                }
            }

            return false;
        }

        private static int ShDegreeToRestCoeffCount(int shDegree)
        {
            switch (shDegree)
            {
                case 0: return 0;
                case 1: return 3;
                case 2: return 8;
                case 3: return 15;
                case 4: return 24;
                default: return 0;
            }
        }

        private static int ReadInt32BE(byte[] buf, int offset)
        {
            return (buf[offset] << 24) | (buf[offset + 1] << 16) | (buf[offset + 2] << 8) | buf[offset + 3];
        }

        private static int ReadUpTo(Stream stream, byte[] buffer, int offset, int count)
        {
            int total = 0;
            while (total < count)
            {
                int n = stream.Read(buffer, offset + total, count - total);
                if (n <= 0) break;
                total += n;
            }
            return total;
        }

        private static long SafeMultiply(long a, long b)
        {
            if (a <= 0 || b <= 0) return 0;
            return a > long.MaxValue / b ? long.MaxValue : a * b;
        }

        private static long SafeAdd(long a, long b)
        {
            if (a <= 0) return Math.Max(0, b);
            if (b <= 0) return a;
            return a > long.MaxValue - b ? long.MaxValue : a + b;
        }

        private static long SafeMultiplyAdd(long a, long b, long c)
        {
            return SafeAdd(SafeMultiply(a, b), c);
        }

        internal static string FormatMb(long bytes)
        {
            double mb = bytes / (1024.0 * 1024.0);
            if (mb >= 1024.0)
            {
                return $"{mb / 1024.0:F2} GB";
            }
            return $"{mb:F0} MB";
        }
    }
}
