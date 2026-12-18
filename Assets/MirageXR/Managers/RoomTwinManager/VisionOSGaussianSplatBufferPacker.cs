using System;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Threading;
using Gsplat;
using Gsplat.Formats;
using UnityEngine;

namespace MirageXR
{
    /// <summary>
    /// Unmanaged, 16-byte-aligned Float32-position + Float16-attribute splat buffer ready for
    /// zero-GC upload into Apple RealityKit's <c>GaussianSplatResource</c> (visionOS 27.0+).
    /// Always dispose after upload to release unmanaged memory immediately.
    /// </summary>
    public sealed class PackedRealityKitSplatBuffer : IDisposable
    {
        private IntPtr _dataPtr;

        /// <summary>Number of Gaussian splats in the packed buffer (after optional importance decimation).</summary>
        public int Count { get; }

        /// <summary>Original splat count in the source SPZ file before decimation.</summary>
        public int OriginalCount { get; }

        /// <summary>Clamped spherical-harmonic degree in range [0, 3].</summary>
        public int ShDegree { get; }

        /// <summary>16-byte-aligned stride in bytes between consecutive splat records.</summary>
        public int StrideBytes { get; }

        /// <summary>Total byte length of the allocated unmanaged buffer (<c>(long)Count * StrideBytes</c>).</summary>
        public long ByteLength { get; }

        /// <summary>Raw pointer to the unmanaged buffer (zero after <see cref="Dispose"/>).</summary>
        public IntPtr DataPtr => _dataPtr;

        /// <summary>Whether the buffer was decoded via the zero-GC streaming GZip path.</summary>
        public bool UsedStreamingDecoder { get; }

        /// <summary>
        /// Splat counts for each interleaved contiguous chunk in the buffer (each &lt;=
        /// <see cref="VisionOSGaussianSplatBufferPacker.MaxRealityKitSplatsPerChunk"/>, summing to <see cref="Count"/>).
        /// </summary>
        public int[] ChunkCounts { get; }

        public PackedRealityKitSplatBuffer(
            int count,
            int shDegree,
            int strideBytes,
            long byteLength,
            IntPtr dataPtr,
            bool usedStreamingDecoder,
            int[] chunkCounts = null,
            int originalCount = -1)
        {
            Count = count;
            OriginalCount = originalCount >= 0 ? originalCount : count;
            ShDegree = shDegree;
            StrideBytes = strideBytes;
            ByteLength = byteLength;
            _dataPtr = dataPtr;
            UsedStreamingDecoder = usedStreamingDecoder;
            ChunkCounts = chunkCounts ?? (count > 0 ? new[] { count } : Array.Empty<int>());
        }

        public void Dispose()
        {
            IntPtr ptr = Interlocked.Exchange(ref _dataPtr, IntPtr.Zero);
            if (ptr != IntPtr.Zero)
            {
                Marshal.FreeHGlobal(ptr);
            }
            GC.SuppressFinalize(this);
        }

        ~PackedRealityKitSplatBuffer()
        {
            IntPtr ptr = Interlocked.Exchange(ref _dataPtr, IntPtr.Zero);
            if (ptr != IntPtr.Zero)
            {
                Marshal.FreeHGlobal(ptr);
            }
        }
    }

    /// <summary>
    /// Decodes Niantic SPZ Gaussian Splats into a compact, 16-byte-aligned unmanaged buffer in
    /// RealityKit's right-handed RUB frame for <c>VisionOSGaussianSplatHost.swift</c>.
    ///
    /// Record layout per splat (all non-position attributes stored as IEEE-754 Float16, cleanly
    /// 4-/8-/16-byte aligned with zero extra stride overhead):
    /// <list type="bullet">
    ///   <item>offset  0 (12 B): <c>position</c> (<c>.float3</c>, RUB, 16-byte aligned)</item>
    ///   <item>offset 12 ( 2 B): <c>opacity</c> (<c>.half</c>, linear [0, 1], 4-byte aligned + 2 B zero pad)</item>
    ///   <item>offset 16 ( 8 B): <c>rotation</c> (<c>.half4</c>, normalized scalar-first w,x,y,z in RUB, 16-byte aligned)</item>
    ///   <item>offset 24 ( 6 B): <c>scale</c> (<c>.half3</c>, log-space for <c>scaleActivation = .exponential</c>, 8-byte aligned + 2 B zero pad)</item>
    ///   <item>offset 32 (6 * (shDegree+1)^2 B): <c>sphericalHarmonics</c> (<c>.half3</c>, channel-major, 16-byte aligned)</item>
    ///   <item>trailing bytes to 16-byte multiple: zero padding (stride = 48 / 64 / 96 / 128 bytes)</item>
    /// </list>
    /// </summary>
    public static unsafe class VisionOSGaussianSplatBufferPacker
    {
        public const int MaxRealityKitShDegree = 3;

        /// <summary>
        /// Maximum splats per <c>GaussianSplatResource.BufferResource</c> enforced by visionOS 27.2 RealityKit
        /// (<c>ResourceError: "Implementation currently supports a maximum of 400,000 points"</c>).
        /// </summary>
        public const int MaxRealityKitSplatsPerChunk = 400_000;

        /// <summary>
        /// Default total splat budget uploaded to RealityKit on visionOS. Capped at
        /// <see cref="MaxRealityKitSplatsPerChunk"/> (400,000) so the entire digital twin renders
        /// inside a single RealityKit <c>GaussianSplatComponent</c> entity (preserving global
        /// back-to-front sorting, avoiding cross-chunk seams, staying within the 90 fps GPU
        /// render budget without triggering <c>isRenderingLimited</c> throttling, and cutting
        /// GPU memory by ~60%). Larger clouds are decimated in-place by visual importance
        /// (<c>opacity * surfaceArea</c>). Multi-chunk <c>InterleaveAndChunkInPlace</c> remains
        /// available if a higher custom budget is passed explicitly.
        /// </summary>
        public const int DefaultVisionOSTargetSplatBudget = MaxRealityKitSplatsPerChunk;

        public const int OffsetPosition = 0;   // 3 * float  = 12 bytes (16-byte aligned)
        public const int OffsetOpacity = 12;   // 1 * half   =  2 bytes (4-byte aligned, +2 B zero pad)
        public const int OffsetRotation = 16;  // 4 * half   =  8 bytes (16-byte aligned)
        public const int OffsetScale = 24;     // 3 * half   =  6 bytes (8-byte aligned, +2 B zero pad)
        public const int OffsetSh = 32;        // 3 * (deg+1)^2 * half  (16-byte aligned)

        // Conservative ceiling to prevent runaway memory allocations from malformed headers.
        public const int DefaultMaxSplatCount = 10_000_000;

        private const uint SpzMagic = 0x5053474Eu; // "NGSP" little-endian
        private const byte GzipByte0 = 0x1F;
        private const byte GzipByte1 = 0x8B;
        private const float InvSqrt2 = 0.70710678f;
        private const int ChunkSplatCount = 4096;

        /// <summary>
        /// Computes the 16-byte-aligned stride in bytes for a clamped SH degree in [0, 3].
        /// </summary>
        public static int GetStrideBytes(int shDegree)
        {
            int clamped = Math.Max(0, Math.Min(shDegree, MaxRealityKitShDegree));
            int coeffsPerChannel = (clamped + 1) * (clamped + 1);
            int rawBytes = OffsetSh + coeffsPerChannel * 3 * sizeof(ushort);
            return (rawBytes + 15) & ~15;
        }

        /// <summary>
        /// Streams and packs an SPZ file directly from disk into a single unmanaged buffer.
        /// For GZip-compressed SPZ v1-v3 files, decodes section-by-section with a small reusable
        /// chunk buffer (near-zero managed heap allocations). Falls back to
        /// <see cref="PlayCanvasSpzReader"/> for SPZ v4 (Zstd).
        /// </summary>
        public static PackedRealityKitSplatBuffer DecodeAndPackFromFile(
            string filePath,
            CancellationToken cancellationToken = default,
            int maxSplatCount = DefaultMaxSplatCount,
            int targetSplatBudget = DefaultVisionOSTargetSplatBudget)
        {
            if (string.IsNullOrWhiteSpace(filePath))
            {
                throw new ArgumentException("File path is empty.", nameof(filePath));
            }

            using var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read, 65536);
            return DecodeAndPackFromStream(fs, cancellationToken, maxSplatCount, targetSplatBudget);
        }

        /// <summary>
        /// Streams and packs an SPZ payload from a seekable <see cref="Stream"/> into a single
        /// unmanaged buffer.
        /// </summary>
        public static PackedRealityKitSplatBuffer DecodeAndPackFromStream(
            Stream stream,
            CancellationToken cancellationToken = default,
            int maxSplatCount = DefaultMaxSplatCount,
            int targetSplatBudget = DefaultVisionOSTargetSplatBudget)
        {
            if (stream == null)
            {
                throw new ArgumentNullException(nameof(stream));
            }

            long startPos = stream.CanSeek ? stream.Position : 0;
            byte[] probe = new byte[4];
            int probed = ReadUpTo(stream, probe, 0, 4);
            if (stream.CanSeek)
            {
                stream.Position = startPos;
            }

            if (probed >= 2 && probe[0] == GzipByte0 && probe[1] == GzipByte1)
            {
                return DecodeGzipSpzStreaming(stream, cancellationToken, maxSplatCount, targetSplatBudget);
            }

            // SPZ v4 (Zstd container starting with uncompressed "NGSP" header) or other supported
            // containers: fall back to UnitySplats's PlayCanvasSpzReader and pack into our compact
            // unmanaged buffer, then immediately let GsplatDecodedData become eligible for GC.
            cancellationToken.ThrowIfCancellationRequested();
            GsplatDecodedData decoded = PlayCanvasSpzReader.Read(stream, SourceCoordinates.RUB);
            return PackFromDecoded(decoded, maxSplatCount, targetSplatBudget);
        }

        /// <summary>
        /// Packs an already-decoded <see cref="GsplatDecodedData"/> (Unity RUF) into a single
        /// unmanaged Float32-pos + Float16-attribute RealityKit RUB buffer.
        /// </summary>
        public static PackedRealityKitSplatBuffer PackFromDecoded(
            GsplatDecodedData decoded,
            int maxSplatCount = DefaultMaxSplatCount,
            int targetSplatBudget = DefaultVisionOSTargetSplatBudget)
        {
            if (decoded == null)
            {
                throw new ArgumentNullException(nameof(decoded));
            }

            int count = decoded.Count;
            if (count <= 0)
            {
                return new PackedRealityKitSplatBuffer(0, 0, GetStrideBytes(0), 0, IntPtr.Zero, usedStreamingDecoder: false);
            }

            if (count > maxSplatCount)
            {
                throw new InvalidDataException($"SPZ splat count {count:N0} exceeds safety limit {maxSplatCount:N0}.");
            }

            int shDegree = Math.Max(0, Math.Min((int)decoded.SHBands, MaxRealityKitShDegree));
            int coeffsPerChannel = (shDegree + 1) * (shDegree + 1);
            int restCoeffsPerChannel = coeffsPerChannel - 1;
            int srcRestCoeffs = GsplatUtils.SHBandsToCoefficientCount(decoded.SHBands);
            int strideBytes = GetStrideBytes(shDegree);
            long byteLength = (long)count * strideBytes;
            int rawRecordBytes = OffsetSh + coeffsPerChannel * 3 * sizeof(ushort);
            int padBytes = strideBytes - rawRecordBytes;

            IntPtr ptr = AllocateUnmanagedBuffer(byteLength);
            try
            {
                byte* basePtr = (byte*)ptr.ToPointer();
                float[] shZSigns = BuildShZFlipSigns(shDegree);

                for (int i = 0; i < count; i++)
                {
                    byte* rec = basePtr + (long)i * strideBytes;

                    // Position: Unity RUF -> RealityKit RUB (flip Z).
                    Vector3 pos = decoded.Positions[i];
                    float* posPtr = (float*)(rec + OffsetPosition);
                    posPtr[0] = SanitizeFloat(pos.x);
                    posPtr[1] = SanitizeFloat(pos.y);
                    posPtr[2] = SanitizeFloat(-pos.z);

                    // Scale: convert linear decoded scale back to log-space for Float16 precision
                    // (paired with RealityKit scaleActivation = .exponential).
                    Vector3 scale = decoded.Scales[i];
                    ushort* scalePtr = (ushort*)(rec + OffsetScale);
                    scalePtr[0] = FloatToHalf(SafeLogScale(scale.x));
                    scalePtr[1] = FloatToHalf(SafeLogScale(scale.y));
                    scalePtr[2] = FloatToHalf(SafeLogScale(scale.z));

                    // Opacity: linear alpha in [0, 1] (opacityActivation = .identity).
                    Vector4 dcAndAlpha = decoded.Colors[i];
                    *(ushort*)(rec + OffsetOpacity) = FloatToHalf(Clamp01Finite(dcAndAlpha.w));

                    // Rotation: GsplatDecodedData stores (w, x, y, z) in Unity RUF;
                    // Z-reflection to RUB flips qx and qy.
                    Vector4 rot = decoded.Rotations[i];
                    WriteNormalizedQuaternionHalf(
                        (ushort*)(rec + OffsetRotation),
                        rot.x,
                        -rot.y,
                        -rot.z,
                        rot.w);

                    // Spherical Harmonics: channel-major [R_0..R_{n-1}, G_0..G_{n-1}, B_0..B_{n-1}].
                    ushort* shPtr = (ushort*)(rec + OffsetSh);
                    ushort* rPtr = shPtr;
                    ushort* gPtr = shPtr + coeffsPerChannel;
                    ushort* bPtr = shPtr + coeffsPerChannel * 2;

                    rPtr[0] = FloatToHalf(SanitizeFloat(dcAndAlpha.x));
                    gPtr[0] = FloatToHalf(SanitizeFloat(dcAndAlpha.y));
                    bPtr[0] = FloatToHalf(SanitizeFloat(dcAndAlpha.z));

                    if (restCoeffsPerChannel > 0 && decoded.SHs != null)
                    {
                        int srcShOffset = i * srcRestCoeffs;
                        for (int c = 0; c < restCoeffsPerChannel; c++)
                        {
                            float sign = shZSigns[c];
                            Vector3 coeff = decoded.SHs[srcShOffset + c];
                            rPtr[1 + c] = FloatToHalf(SanitizeFloat(coeff.x * sign));
                            gPtr[1 + c] = FloatToHalf(SanitizeFloat(coeff.y * sign));
                            bPtr[1 + c] = FloatToHalf(SanitizeFloat(coeff.z * sign));
                        }
                    }

                    *(ushort*)(rec + 14) = 0;
                    *(ushort*)(rec + 30) = 0;
                    for (int p = 0; p < padBytes; p++)
                    {
                        rec[rawRecordBytes + p] = 0;
                    }
                }

                int originalCount = count;
                int finalCount = DecimateByImportanceInPlace(ref ptr, count, strideBytes, targetSplatBudget, CancellationToken.None);
                long finalByteLength = (long)finalCount * strideBytes;
                int[] chunkCounts = InterleaveAndChunkInPlace(ptr, finalCount, strideBytes, MaxRealityKitSplatsPerChunk, CancellationToken.None);

                return new PackedRealityKitSplatBuffer(
                    finalCount,
                    shDegree,
                    strideBytes,
                    finalByteLength,
                    ptr,
                    usedStreamingDecoder: false,
                    chunkCounts: chunkCounts,
                    originalCount: originalCount);
            }
            catch
            {
                Marshal.FreeHGlobal(ptr);
                throw;
            }
        }

        private static PackedRealityKitSplatBuffer DecodeGzipSpzStreaming(
            Stream stream,
            CancellationToken cancellationToken,
            int maxSplatCount,
            int targetSplatBudget)
        {
            using var gzip = new GZipStream(stream, System.IO.Compression.CompressionMode.Decompress, leaveOpen: true);

            // 16-byte SPZ header.
            byte[] header = new byte[16];
            ReadExact(gzip, header, 0, 16);

            uint magic = BitConverter.ToUInt32(header, 0);
            if (magic != SpzMagic)
            {
                throw new InvalidDataException($"SPZ: bad magic 0x{magic:X8}, expected 0x{SpzMagic:X8}.");
            }

            uint version = BitConverter.ToUInt32(header, 4);
            if (version < 1 || version > 3)
            {
                throw new NotSupportedException($"SPZ version {version} is not supported in gzip container (expected 1-3).");
            }

            uint rawCount = BitConverter.ToUInt32(header, 8);
            if (rawCount > (uint)maxSplatCount)
            {
                throw new InvalidDataException($"SPZ splat count {rawCount:N0} exceeds safety limit {maxSplatCount:N0}.");
            }

            int count = (int)rawCount;
            byte fileShDegree = header[12];
            if (fileShDegree > 4)
            {
                throw new InvalidDataException($"SPZ: invalid SH degree {fileShDegree}.");
            }

            byte fractionalBits = header[13];
            int shDegree = Math.Min((int)fileShDegree, MaxRealityKitShDegree);
            int fileRestCoeffs = ShDegreeToRestCoeffCount(fileShDegree);
            int dstCoeffsPerChannel = (shDegree + 1) * (shDegree + 1);
            int dstRestCoeffs = dstCoeffsPerChannel - 1;
            int strideBytes = GetStrideBytes(shDegree);
            long byteLength = (long)count * strideBytes;
            int rawRecordBytes = OffsetSh + dstCoeffsPerChannel * 3 * sizeof(ushort);
            int padBytes = strideBytes - rawRecordBytes;

            if (count == 0)
            {
                return new PackedRealityKitSplatBuffer(0, shDegree, strideBytes, 0, IntPtr.Zero, usedStreamingDecoder: true);
            }

            IntPtr ptr = AllocateUnmanagedBuffer(byteLength);
            try
            {
                byte* basePtr = (byte*)ptr.ToPointer();

                // Single reusable managed chunk buffer (~180 KB max for SH3, ~36 KB for positions).
                int maxBytesPerSplat = Math.Max(9, fileRestCoeffs * 3);
                int chunkSplats = Math.Max(256, Math.Min(ChunkSplatCount, 262144 / Math.Max(1, maxBytesPerSplat)));
                byte[] chunk = new byte[chunkSplats * maxBytesPerSplat];

                // Section 1: Positions (v1: 6 bytes float16 xyz; v2/v3: 9 bytes signed 24-bit fixed-point).
                int posStride = version == 1 ? 6 : 9;
                float fixedScale = 1f / (1 << (fractionalBits & 31));
                for (int offset = 0; offset < count;)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    int n = Math.Min(chunkSplats, count - offset);
                    ReadExact(gzip, chunk, 0, n * posStride);

                    if (version == 1)
                    {
                        for (int j = 0; j < n; j++)
                        {
                            int src = j * 6;
                            byte* rec = basePtr + (long)(offset + j) * strideBytes;
                            float* posPtr = (float*)(rec + OffsetPosition);
                            posPtr[0] = SanitizeFloat(HalfToFloat((ushort)(chunk[src] | (chunk[src + 1] << 8))));
                            posPtr[1] = SanitizeFloat(HalfToFloat((ushort)(chunk[src + 2] | (chunk[src + 3] << 8))));
                            posPtr[2] = SanitizeFloat(HalfToFloat((ushort)(chunk[src + 4] | (chunk[src + 5] << 8))));
                            *(ushort*)(rec + 14) = 0;
                            *(ushort*)(rec + 30) = 0;
                            for (int p = 0; p < padBytes; p++)
                            {
                                rec[rawRecordBytes + p] = 0;
                            }
                        }
                    }
                    else
                    {
                        for (int j = 0; j < n; j++)
                        {
                            int src = j * 9;
                            byte* rec = basePtr + (long)(offset + j) * strideBytes;
                            float* posPtr = (float*)(rec + OffsetPosition);
                            posPtr[0] = Fixed24ToFloat(chunk, src) * fixedScale;
                            posPtr[1] = Fixed24ToFloat(chunk, src + 3) * fixedScale;
                            posPtr[2] = Fixed24ToFloat(chunk, src + 6) * fixedScale;
                            *(ushort*)(rec + 14) = 0;
                            *(ushort*)(rec + 30) = 0;
                            for (int p = 0; p < padBytes; p++)
                            {
                                rec[rawRecordBytes + p] = 0;
                            }
                        }
                    }

                    offset += n;
                }

                // Section 2: Alphas (1 byte linear alpha [0..255] -> [0..1]).
                for (int offset = 0; offset < count;)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    int n = Math.Min(chunk.Length, count - offset);
                    ReadExact(gzip, chunk, 0, n);
                    for (int j = 0; j < n; j++)
                    {
                        byte* rec = basePtr + (long)(offset + j) * strideBytes;
                        *(ushort*)(rec + OffsetOpacity) = FloatToHalf(chunk[j] / 255f);
                    }
                    offset += n;
                }

                // Section 3: Colors / SH degree-0 DC (3 bytes RGB -> (b/255 - 0.5) / 0.15).
                int colorChunkSplats = Math.Max(1, chunk.Length / 3);
                for (int offset = 0; offset < count;)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    int n = Math.Min(colorChunkSplats, count - offset);
                    ReadExact(gzip, chunk, 0, n * 3);
                    for (int j = 0; j < n; j++)
                    {
                        int src = j * 3;
                        byte* rec = basePtr + (long)(offset + j) * strideBytes;
                        ushort* shPtr = (ushort*)(rec + OffsetSh);
                        shPtr[0] = FloatToHalf((chunk[src] / 255f - 0.5f) / 0.15f);
                        shPtr[dstCoeffsPerChannel] = FloatToHalf((chunk[src + 1] / 255f - 0.5f) / 0.15f);
                        shPtr[dstCoeffsPerChannel * 2] = FloatToHalf((chunk[src + 2] / 255f - 0.5f) / 0.15f);
                    }
                    offset += n;
                }

                // Section 4: Scales (3 bytes log-scale -> b/16 - 10, paired with scaleActivation = .exponential).
                int scaleChunkSplats = Math.Max(1, chunk.Length / 3);
                for (int offset = 0; offset < count;)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    int n = Math.Min(scaleChunkSplats, count - offset);
                    ReadExact(gzip, chunk, 0, n * 3);
                    for (int j = 0; j < n; j++)
                    {
                        int src = j * 3;
                        byte* rec = basePtr + (long)(offset + j) * strideBytes;
                        ushort* scalePtr = (ushort*)(rec + OffsetScale);
                        scalePtr[0] = FloatToHalf(chunk[src] / 16f - 10f);
                        scalePtr[1] = FloatToHalf(chunk[src + 1] / 16f - 10f);
                        scalePtr[2] = FloatToHalf(chunk[src + 2] / 16f - 10f);
                    }
                    offset += n;
                }

                // Section 5: Rotations (v1/v2: 3 bytes xyz; v3: 4 bytes smallest-three, zero heap allocs).
                int rotStride = version >= 3 ? 4 : 3;
                int rotChunkSplats = Math.Max(1, chunk.Length / rotStride);
                float* qTmp = stackalloc float[4];
                for (int offset = 0; offset < count;)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    int n = Math.Min(rotChunkSplats, count - offset);
                    ReadExact(gzip, chunk, 0, n * rotStride);

                    if (version >= 3)
                    {
                        for (int j = 0; j < n; j++)
                        {
                            int src = j * 4;
                            uint comp = (uint)(chunk[src] |
                                               (chunk[src + 1] << 8) |
                                               (chunk[src + 2] << 16) |
                                               (chunk[src + 3] << 24));
                            uint iLargest = comp >> 30;
                            float sumSq = 0f;
                            for (int k = 3; k >= 0; k--)
                            {
                                if (k == iLargest) continue;
                                uint mag = comp & 511u;
                                uint negBit = (comp >> 9) & 1u;
                                comp >>= 10;
                                float val = InvSqrt2 * mag / 511f;
                                if (negBit == 1u) val = -val;
                                qTmp[k] = val;
                                sumSq += val * val;
                            }
                            qTmp[iLargest] = (float)Math.Sqrt(Math.Max(0f, 1f - sumSq));

                            // SPZ quaternion order is (x, y, z, w); RealityKit expects scalar-first (w, x, y, z).
                            byte* rec = basePtr + (long)(offset + j) * strideBytes;
                            WriteNormalizedQuaternionHalf(
                                (ushort*)(rec + OffsetRotation),
                                qTmp[3],
                                qTmp[0],
                                qTmp[1],
                                qTmp[2]);
                        }
                    }
                    else
                    {
                        for (int j = 0; j < n; j++)
                        {
                            int src = j * 3;
                            float qx = chunk[src] / 127.5f - 1f;
                            float qy = chunk[src + 1] / 127.5f - 1f;
                            float qz = chunk[src + 2] / 127.5f - 1f;
                            float qw = (float)Math.Sqrt(Math.Max(0f, 1f - qx * qx - qy * qy - qz * qz));

                            byte* rec = basePtr + (long)(offset + j) * strideBytes;
                            WriteNormalizedQuaternionHalf(
                                (ushort*)(rec + OffsetRotation),
                                qw,
                                qx,
                                qy,
                                qz);
                        }
                    }

                    offset += n;
                }

                // Section 6: Higher-order Spherical Harmonics (fileRestCoeffs * 3 bytes per splat).
                if (fileRestCoeffs > 0)
                {
                    int shBytesPerSplat = fileRestCoeffs * 3;
                    int shChunkSplats = Math.Max(1, chunk.Length / shBytesPerSplat);
                    for (int offset = 0; offset < count;)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        int n = Math.Min(shChunkSplats, count - offset);
                        ReadExact(gzip, chunk, 0, n * shBytesPerSplat);
                        for (int j = 0; j < n; j++)
                        {
                            int srcBase = j * shBytesPerSplat;
                            byte* rec = basePtr + (long)(offset + j) * strideBytes;
                            ushort* shPtr = (ushort*)(rec + OffsetSh);
                            ushort* rPtr = shPtr + 1;
                            ushort* gPtr = shPtr + dstCoeffsPerChannel + 1;
                            ushort* bPtr = shPtr + dstCoeffsPerChannel * 2 + 1;

                            for (int c = 0; c < dstRestCoeffs; c++)
                            {
                                int s = srcBase + c * 3;
                                rPtr[c] = FloatToHalf((chunk[s] - 128f) / 128f);
                                gPtr[c] = FloatToHalf((chunk[s + 1] - 128f) / 128f);
                                bPtr[c] = FloatToHalf((chunk[s + 2] - 128f) / 128f);
                            }
                        }
                        offset += n;
                    }
                }

                int originalCount = count;
                int finalCount = DecimateByImportanceInPlace(ref ptr, count, strideBytes, targetSplatBudget, cancellationToken);
                long finalByteLength = (long)finalCount * strideBytes;
                int[] chunkCounts = InterleaveAndChunkInPlace(ptr, finalCount, strideBytes, MaxRealityKitSplatsPerChunk, cancellationToken);

                return new PackedRealityKitSplatBuffer(
                    finalCount,
                    shDegree,
                    strideBytes,
                    finalByteLength,
                    ptr,
                    usedStreamingDecoder: true,
                    chunkCounts: chunkCounts,
                    originalCount: originalCount);
            }
            catch
            {
                Marshal.FreeHGlobal(ptr);
                throw;
            }
        }

        /// <summary>
        /// Decimates packed splat records in-place to at most <paramref name="targetBudget"/> by keeping
        /// the highest visual-importance splats (<c>opacity * exp((lsx + lsy + lsz) * 2/3)</c>, proportional
        /// to <c>opacity * surfaceArea</c>) and shrinks the unmanaged buffer to reclaim memory immediately.
        /// </summary>
        public static int DecimateByImportanceInPlace(
            ref IntPtr dataPtr,
            int count,
            int strideBytes,
            int targetBudget = DefaultVisionOSTargetSplatBudget,
            CancellationToken cancellationToken = default)
        {
            if (count <= 0 || dataPtr == IntPtr.Zero || targetBudget <= 0 || count <= targetBudget)
            {
                return count;
            }

            if (strideBytes <= 0 || (strideBytes & 7) != 0)
            {
                throw new ArgumentOutOfRangeException(nameof(strideBytes), "Stride must be a positive multiple of 8 bytes.");
            }

            long scoreBytes = (long)count * sizeof(float);
            IntPtr scoresPtr = AllocateUnmanagedBuffer(scoreBytes);
            IntPtr scratchPtr = AllocateUnmanagedBuffer(scoreBytes);
            try
            {
                byte* basePtr = (byte*)dataPtr.ToPointer();
                float* scores = (float*)scoresPtr.ToPointer();
                float* scratch = (float*)scratchPtr.ToPointer();

                for (int i = 0; i < count; i++)
                {
                    if ((i & 0xFFFF) == 0)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                    }

                    byte* rec = basePtr + (long)i * strideBytes;
                    float opacity = HalfToFloat(*(ushort*)(rec + OffsetOpacity));
                    float score;
                    if (opacity <= 1e-4f || float.IsNaN(opacity))
                    {
                        score = 0f;
                    }
                    else
                    {
                        ushort* scaleHalf = (ushort*)(rec + OffsetScale);
                        float logSum = HalfToFloat(scaleHalf[0]) + HalfToFloat(scaleHalf[1]) + HalfToFloat(scaleHalf[2]);
                        if (float.IsNaN(logSum) || logSum < -30f) logSum = -30f;
                        else if (logSum > 15f) logSum = 15f;
                        score = opacity * (float)Math.Exp(logSum * (2f / 3f));
                    }

                    scores[i] = score;
                    scratch[i] = score;
                }

                cancellationToken.ThrowIfCancellationRequested();
                // Find the (count - targetBudget)-th smallest score == targetBudget-th largest score.
                int cutoffIndex = count - targetBudget;
                float threshold = QuickSelectFloat(scratch, 0, count - 1, cutoffIndex);

                int strictAbove = 0;
                for (int i = 0; i < count; i++)
                {
                    if (scores[i] > threshold)
                    {
                        strictAbove++;
                    }
                }

                int tiesAllowed = Math.Max(0, targetBudget - strictAbove);
                int ulongsPerRecord = strideBytes >> 3;
                int writeIndex = 0;
                for (int i = 0; i < count && writeIndex < targetBudget; i++)
                {
                    if ((i & 0xFFFF) == 0)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                    }

                    float s = scores[i];
                    bool keep = s > threshold;
                    if (!keep && s == threshold && tiesAllowed > 0)
                    {
                        keep = true;
                        tiesAllowed--;
                    }

                    if (keep)
                    {
                        if (writeIndex != i)
                        {
                            CopyRecord(basePtr, i, writeIndex, strideBytes, ulongsPerRecord);
                        }
                        writeIndex++;
                    }
                }

                long shrunkBytes = (long)writeIndex * strideBytes;
                if (shrunkBytes > 0 && writeIndex < count)
                {
                    dataPtr = Marshal.ReAllocHGlobal(dataPtr, (IntPtr)shrunkBytes);
                }

                return writeIndex;
            }
            finally
            {
                if (scratchPtr != IntPtr.Zero) Marshal.FreeHGlobal(scratchPtr);
                if (scoresPtr != IntPtr.Zero) Marshal.FreeHGlobal(scoresPtr);
            }
        }

        /// <summary>
        /// Deterministically shuffles packed splat records in-place and splits them into evenly sized
        /// chunks of at most <paramref name="maxSplatsPerChunk"/> splats each. Because every chunk is a
        /// uniform sample of the whole scene, throttling or dropping a chunk in RealityKit reduces density
        /// evenly instead of hiding whole walls or corners.
        /// </summary>
        public static int[] InterleaveAndChunkInPlace(
            IntPtr dataPtr,
            int count,
            int strideBytes,
            int maxSplatsPerChunk = MaxRealityKitSplatsPerChunk,
            CancellationToken cancellationToken = default)
        {
            if (count <= 0 || dataPtr == IntPtr.Zero)
            {
                return Array.Empty<int>();
            }

            if (maxSplatsPerChunk <= 0 || count <= maxSplatsPerChunk)
            {
                return new[] { count };
            }

            if (strideBytes <= 0 || (strideBytes & 7) != 0)
            {
                throw new ArgumentOutOfRangeException(nameof(strideBytes), "Stride must be a positive multiple of 8 bytes.");
            }

            byte* basePtr = (byte*)dataPtr.ToPointer();
            int ulongsPerRecord = strideBytes >> 3;

            // Deterministic Xorshift32 Fisher-Yates shuffle: zero extra memory, uniform coverage per chunk.
            uint rngState = 0x9E3779B9u;
            for (int i = count - 1; i > 0; i--)
            {
                if ((i & 0xFFFF) == 0)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                }

                rngState ^= rngState << 13;
                rngState ^= rngState >> 17;
                rngState ^= rngState << 5;
                int j = (int)(rngState % (uint)(i + 1));
                if (j != i)
                {
                    SwapRecords(basePtr, i, j, strideBytes, ulongsPerRecord);
                }
            }

            int totalChunks = (count + maxSplatsPerChunk - 1) / maxSplatsPerChunk;
            int baseSize = count / totalChunks;
            int remainder = count % totalChunks;
            var chunks = new int[totalChunks];
            for (int c = 0; c < totalChunks; c++)
            {
                chunks[c] = baseSize + (c < remainder ? 1 : 0);
            }
            return chunks;
        }

        private static float QuickSelectFloat(float* arr, int lo, int hi, int targetIndex)
        {
            while (lo < hi)
            {
                int mid = lo + ((hi - lo) >> 1);
                float a = arr[lo];
                float b = arr[mid];
                float c = arr[hi];

                float pivot;
                if ((a <= b && b <= c) || (c <= b && b <= a)) pivot = b;
                else if ((b <= a && a <= c) || (c <= a && a <= b)) pivot = a;
                else pivot = c;

                int lt = lo;
                int i = lo;
                int gt = hi;
                while (i <= gt)
                {
                    float val = arr[i];
                    if (val < pivot)
                    {
                        if (i != lt) { arr[i] = arr[lt]; arr[lt] = val; }
                        lt++;
                        i++;
                    }
                    else if (val > pivot)
                    {
                        if (i != gt) { arr[i] = arr[gt]; arr[gt] = val; }
                        gt--;
                    }
                    else
                    {
                        i++;
                    }
                }

                if (targetIndex < lt) hi = lt - 1;
                else if (targetIndex > gt) lo = gt + 1;
                else return pivot;
            }
            return arr[lo];
        }

        private static void CopyRecord(byte* basePtr, int srcIndex, int dstIndex, int strideBytes, int ulongsPerRecord)
        {
            ulong* src = (ulong*)(basePtr + (long)srcIndex * strideBytes);
            ulong* dst = (ulong*)(basePtr + (long)dstIndex * strideBytes);
            for (int k = 0; k < ulongsPerRecord; k++)
            {
                dst[k] = src[k];
            }
        }

        /// <summary>
        /// Partitions packed splat records in-place inside the unmanaged buffer into spatially coherent,
        /// non-overlapping KD-tree chunks of at most <paramref name="maxSplatsPerChunk"/> splats each.
        /// Allocates zero additional splat buffer memory and performs zero per-splat GC allocations.
        /// </summary>
        public static int[] PartitionSpatiallyInPlace(
            IntPtr dataPtr,
            int count,
            int strideBytes,
            int maxSplatsPerChunk = MaxRealityKitSplatsPerChunk,
            CancellationToken cancellationToken = default)
        {
            if (count <= 0 || dataPtr == IntPtr.Zero)
            {
                return Array.Empty<int>();
            }

            if (maxSplatsPerChunk <= 0 || count <= maxSplatsPerChunk)
            {
                return new[] { count };
            }

            if (strideBytes <= 0 || (strideBytes & 7) != 0)
            {
                throw new ArgumentOutOfRangeException(nameof(strideBytes), "Stride must be a positive multiple of 8 bytes.");
            }

            int totalChunks = (count + maxSplatsPerChunk - 1) / maxSplatsPerChunk;
            var result = new int[totalChunks];
            int resultIndex = 0;

            byte* basePtr = (byte*)dataPtr.ToPointer();
            int ulongsPerRecord = strideBytes >> 3;

            // Explicit stack for iterative KD-tree splitting (max depth ~ceil(log2(totalChunks)) + 2).
            var stackStart = new int[64];
            var stackLength = new int[64];
            var stackChunks = new int[64];
            int sp = 0;
            stackStart[sp] = 0;
            stackLength[sp] = count;
            stackChunks[sp] = totalChunks;
            sp++;

            while (sp > 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
                sp--;
                int sliceStart = stackStart[sp];
                int sliceLength = stackLength[sp];
                int sliceChunks = stackChunks[sp];

                if (sliceChunks <= 1 || sliceLength <= maxSplatsPerChunk)
                {
                    result[resultIndex++] = sliceLength;
                    continue;
                }

                int leftChunks = sliceChunks >> 1;
                int rightChunks = sliceChunks - leftChunks;
                int leftCount = (int)(((long)sliceLength * leftChunks) / sliceChunks);
                int maxLeft = leftChunks * maxSplatsPerChunk;
                int minLeft = Math.Max(1, sliceLength - rightChunks * maxSplatsPerChunk);
                if (leftCount > maxLeft) leftCount = maxLeft;
                if (leftCount < minLeft) leftCount = minLeft;
                int rightCount = sliceLength - leftCount;

                int axis = FindLongestAxis(basePtr, sliceStart, sliceLength, strideBytes);
                NthElementByAxis(basePtr, sliceStart, sliceStart + sliceLength - 1, sliceStart + leftCount, axis, strideBytes, ulongsPerRecord);

                // Push right first so left is popped first and result[] stays in exact 0..count buffer order.
                stackStart[sp] = sliceStart + leftCount;
                stackLength[sp] = rightCount;
                stackChunks[sp] = rightChunks;
                sp++;

                stackStart[sp] = sliceStart;
                stackLength[sp] = leftCount;
                stackChunks[sp] = leftChunks;
                sp++;
            }

            if (resultIndex == totalChunks)
            {
                return result;
            }

            var trimmed = new int[resultIndex];
            Array.Copy(result, trimmed, resultIndex);
            return trimmed;
        }

        private static int FindLongestAxis(byte* basePtr, int start, int length, int strideBytes)
        {
            float minX = float.PositiveInfinity, maxX = float.NegativeInfinity;
            float minY = float.PositiveInfinity, maxY = float.NegativeInfinity;
            float minZ = float.PositiveInfinity, maxZ = float.NegativeInfinity;

            int end = start + length;
            for (int i = start; i < end; i++)
            {
                float* p = (float*)(basePtr + (long)i * strideBytes + OffsetPosition);
                float x = p[0];
                float y = p[1];
                float z = p[2];
                if (x < minX) minX = x;
                if (x > maxX) maxX = x;
                if (y < minY) minY = y;
                if (y > maxY) maxY = y;
                if (z < minZ) minZ = z;
                if (z > maxZ) maxZ = z;
            }

            float dx = maxX - minX;
            float dy = maxY - minY;
            float dz = maxZ - minZ;

            if (dx >= dy && dx >= dz) return 0;
            if (dy >= dz) return 1;
            return 2;
        }

        private static void NthElementByAxis(
            byte* basePtr,
            int lo,
            int hi,
            int targetIndex,
            int axis,
            int strideBytes,
            int ulongsPerRecord)
        {
            long axisByteOffset = OffsetPosition + axis * sizeof(float);

            while (lo < hi)
            {
                int mid = lo + ((hi - lo) >> 1);
                float a = *(float*)(basePtr + (long)lo * strideBytes + axisByteOffset);
                float b = *(float*)(basePtr + (long)mid * strideBytes + axisByteOffset);
                float c = *(float*)(basePtr + (long)hi * strideBytes + axisByteOffset);

                int pivotIdx;
                if ((a <= b && b <= c) || (c <= b && b <= a)) pivotIdx = mid;
                else if ((b <= a && a <= c) || (c <= a && a <= b)) pivotIdx = lo;
                else pivotIdx = hi;

                float pivot = *(float*)(basePtr + (long)pivotIdx * strideBytes + axisByteOffset);

                // 3-way Dutch National Flag partition handles duplicate coordinates in O(N).
                int lt = lo;
                int i = lo;
                int gt = hi;
                while (i <= gt)
                {
                    float val = *(float*)(basePtr + (long)i * strideBytes + axisByteOffset);
                    if (val < pivot)
                    {
                        if (i != lt) SwapRecords(basePtr, i, lt, strideBytes, ulongsPerRecord);
                        lt++;
                        i++;
                    }
                    else if (val > pivot)
                    {
                        if (i != gt) SwapRecords(basePtr, i, gt, strideBytes, ulongsPerRecord);
                        gt--;
                    }
                    else
                    {
                        i++;
                    }
                }

                if (targetIndex < lt)
                {
                    hi = lt - 1;
                }
                else if (targetIndex > gt)
                {
                    lo = gt + 1;
                }
                else
                {
                    break;
                }
            }
        }

        private static void SwapRecords(byte* basePtr, int indexA, int indexB, int strideBytes, int ulongsPerRecord)
        {
            ulong* a = (ulong*)(basePtr + (long)indexA * strideBytes);
            ulong* b = (ulong*)(basePtr + (long)indexB * strideBytes);
            for (int k = 0; k < ulongsPerRecord; k++)
            {
                ulong tmp = a[k];
                a[k] = b[k];
                b[k] = tmp;
            }
        }

        private static IntPtr AllocateUnmanagedBuffer(long byteLength)
        {
            if (byteLength <= 0)
            {
                return IntPtr.Zero;
            }

            if (IntPtr.Size == 4 && byteLength > int.MaxValue)
            {
                throw new OutOfMemoryException($"Splat buffer size {byteLength:N0} bytes exceeds 32-bit address space.");
            }

            return Marshal.AllocHGlobal((IntPtr)byteLength);
        }

        private static float Fixed24ToFloat(byte[] buf, int offset)
        {
            int raw = buf[offset] | (buf[offset + 1] << 8) | (buf[offset + 2] << 16);
            if ((raw & 0x800000) != 0)
            {
                raw |= unchecked((int)0xFF000000);
            }
            return raw;
        }

        private static int ShDegreeToRestCoeffCount(byte shDegree)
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

        private static void WriteNormalizedQuaternionHalf(ushort* dst, float w, float x, float y, float z)
        {
            w = SanitizeFloat(w);
            x = SanitizeFloat(x);
            y = SanitizeFloat(y);
            z = SanitizeFloat(z);
            float lenSq = w * w + x * x + y * y + z * z;
            if (lenSq > 1e-12f)
            {
                float invLen = 1f / (float)Math.Sqrt(lenSq);
                w *= invLen;
                x *= invLen;
                y *= invLen;
                z *= invLen;
            }
            else
            {
                w = 1f;
                x = 0f;
                y = 0f;
                z = 0f;
            }

            dst[0] = FloatToHalf(w);
            dst[1] = FloatToHalf(x);
            dst[2] = FloatToHalf(y);
            dst[3] = FloatToHalf(z);
        }

        private static float SanitizeFloat(float value)
        {
            return float.IsNaN(value) || float.IsInfinity(value) ? 0f : value;
        }

        private static float Clamp01Finite(float value)
        {
            if (float.IsNaN(value) || float.IsInfinity(value)) return 0f;
            if (value < 0f) return 0f;
            if (value > 1f) return 1f;
            return value;
        }

        private static float SafeLogScale(float linearScale)
        {
            if (float.IsNaN(linearScale) || float.IsInfinity(linearScale) || linearScale <= 1e-6f)
            {
                return -13.815511f; // ln(1e-6)
            }
            return (float)Math.Log(linearScale);
        }

        /// <summary>
        /// Thread-safe, pure-managed IEEE-754 binary32 to binary16 conversion with non-finite
        /// sanitization (NaN/Inf → 0) and clamping to finite half range [-65504, 65504].
        /// </summary>
        public static ushort FloatToHalf(float value)
        {
            if (float.IsNaN(value) || float.IsInfinity(value))
            {
                return 0;
            }

            if (value > 65504f) value = 65504f;
            else if (value < -65504f) value = -65504f;

            uint bits = *(uint*)&value;
            uint sign = (bits >> 16) & 0x8000u;
            int exp = (int)((bits >> 23) & 0xFFu) - 127 + 15;
            uint mantissa = bits & 0x007FFFFFu;

            if (exp <= 0)
            {
                if (exp < -10)
                {
                    return (ushort)sign;
                }
                mantissa |= 0x00800000u;
                int shift = 14 - exp;
                uint halfMant = mantissa >> shift;
                if (((mantissa >> (shift - 1)) & 1u) != 0u)
                {
                    halfMant++;
                }
                return (ushort)(sign | halfMant);
            }

            if (exp >= 31)
            {
                return (ushort)(sign | 0x7BFFu);
            }

            uint rounded = mantissa + 0x00001000u;
            if ((rounded & 0x00800000u) != 0u)
            {
                rounded = 0;
                exp++;
                if (exp >= 31)
                {
                    return (ushort)(sign | 0x7BFFu);
                }
            }

            return (ushort)(sign | ((uint)exp << 10) | (rounded >> 13));
        }

        /// <summary>
        /// Thread-safe, pure-managed IEEE-754 binary16 to binary32 conversion.
        /// </summary>
        public static float HalfToFloat(ushort h)
        {
            uint sign = ((uint)h & 0x8000u) << 16;
            uint exp = ((uint)h >> 10) & 0x1Fu;
            uint mant = (uint)h & 0x03FFu;
            uint bits;

            if (exp == 0)
            {
                if (mant == 0)
                {
                    bits = sign;
                }
                else
                {
                    int e = -14;
                    while ((mant & 0x0400u) == 0)
                    {
                        mant <<= 1;
                        e--;
                    }
                    mant &= 0x03FFu;
                    bits = sign | ((uint)(e + 127) << 23) | (mant << 13);
                }
            }
            else if (exp == 31)
            {
                bits = sign | 0x7F800000u | (mant << 13);
            }
            else
            {
                bits = sign | ((exp + (127 - 15)) << 23) | (mant << 13);
            }

            return *(float*)&bits;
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

        private static void ReadExact(Stream stream, byte[] buffer, int offset, int count)
        {
            int total = ReadUpTo(stream, buffer, offset, count);
            if (total < count)
            {
                throw new EndOfStreamException($"SPZ: unexpected end of stream (expected {count} bytes, read {total}).");
            }
        }

        private static float[] BuildShZFlipSigns(int shDegree)
        {
            int restCount = (shDegree + 1) * (shDegree + 1) - 1;
            if (restCount <= 0)
            {
                return Array.Empty<float>();
            }

            var signs = new float[restCount];
            int idx = 0;
            for (int band = 1; band <= shDegree; band++)
            {
                int bandSize = 2 * band + 1;
                for (int k = 0; k < bandSize; k++)
                {
                    signs[idx++] = (k & 1) == 1 ? -1f : 1f;
                }
            }

            return signs;
        }
    }
}
