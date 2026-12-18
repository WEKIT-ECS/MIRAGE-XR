using System;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using Gsplat;
using MirageXR;
using NUnit.Framework;
using UnityEngine;

namespace MirageXR.Tests.EditorTests
{
    public class DigitalTwinFormatDetectorTests
    {
        private static byte[] GzipCompress(byte[] payload)
        {
            using var output = new MemoryStream();
            using (var gzip = new GZipStream(output, System.IO.Compression.CompressionLevel.Fastest, leaveOpen: true))
            {
                gzip.Write(payload, 0, payload.Length);
            }
            return output.ToArray();
        }

        [Test]
        public void DetectFromBytes_GlbMagic_ReturnsGlb()
        {
            var glbHeader = new byte[] { (byte)'g', (byte)'l', (byte)'T', (byte)'F', 2, 0, 0, 0 };
            Assert.AreEqual(DigitalTwinFormat.Glb, DigitalTwinFormatDetector.DetectFromBytes(glbHeader));
        }

        [Test]
        public void DetectFromBytes_UncompressedSpzMagic_ReturnsSpz()
        {
            var spzHeader = new byte[] { (byte)'N', (byte)'G', (byte)'S', (byte)'P', 2, 0, 0, 0 };
            Assert.AreEqual(DigitalTwinFormat.Spz, DigitalTwinFormatDetector.DetectFromBytes(spzHeader));
        }

        [Test]
        public void DetectFromBytes_GzipCompressedSpz_ReturnsSpz()
        {
            var rawSpz = new byte[] { (byte)'N', (byte)'G', (byte)'S', (byte)'P', 3, 0, 0, 0, 1, 0, 0, 0, 0, 12, 0, 0 };
            var gzipped = GzipCompress(rawSpz);
            Assert.AreEqual(DigitalTwinFormat.Spz, DigitalTwinFormatDetector.DetectFromBytes(gzipped));
        }

        [Test]
        public void DetectFromBytes_GzipWithNonSpzPayload_ReturnsUnknown()
        {
            var gzippedText = GzipCompress(new byte[] { (byte)'H', (byte)'E', (byte)'L', (byte)'L', (byte)'O' });
            Assert.AreEqual(DigitalTwinFormat.Unknown, DigitalTwinFormatDetector.DetectFromBytes(gzippedText));
        }

        [Test]
        public void DetectFromBytes_CorruptGzipHeader_ReturnsUnknown()
        {
            var corrupt = new byte[] { 0x1F, 0x8B, 0x08, 0xFF, 0xDE, 0xAD, 0xBE, 0xEF };
            Assert.AreEqual(DigitalTwinFormat.Unknown, DigitalTwinFormatDetector.DetectFromBytes(corrupt));
        }

        [Test]
        public void DetectFromBytes_NullOrShortPayload_ReturnsUnknown()
        {
            Assert.AreEqual(DigitalTwinFormat.Unknown, DigitalTwinFormatDetector.DetectFromBytes(null));
            Assert.AreEqual(DigitalTwinFormat.Unknown, DigitalTwinFormatDetector.DetectFromBytes(Array.Empty<byte>()));
            Assert.AreEqual(DigitalTwinFormat.Unknown, DigitalTwinFormatDetector.DetectFromBytes(new byte[] { 1, 2, 3 }));
        }

        [Test]
        public void DetectFromStream_PreservesStreamPosition()
        {
            var rawSpz = new byte[] { (byte)'N', (byte)'G', (byte)'S', (byte)'P', 2, 0, 0, 0 };
            var gzipped = GzipCompress(rawSpz);
            using var ms = new MemoryStream(gzipped);
            Assert.AreEqual(DigitalTwinFormat.Spz, DigitalTwinFormatDetector.DetectFromStream(ms));
            Assert.AreEqual(0, ms.Position);
        }

        [Test]
        public void DetectFromFile_NeutralExtension_SniffsMagicBytes()
        {
            string tempFile = Path.Combine(Path.GetTempPath(), $"miragexr_test_{Guid.NewGuid():N}.dt");
            try
            {
                var rawSpz = new byte[] { (byte)'N', (byte)'G', (byte)'S', (byte)'P', 2, 0, 0, 0 };
                File.WriteAllBytes(tempFile, GzipCompress(rawSpz));
                Assert.AreEqual(DigitalTwinFormat.Spz, DigitalTwinFormatDetector.DetectFromFile(tempFile));

                File.WriteAllBytes(tempFile, new byte[] { (byte)'g', (byte)'l', (byte)'T', (byte)'F', 2, 0, 0, 0 });
                Assert.AreEqual(DigitalTwinFormat.Glb, DigitalTwinFormatDetector.DetectFromFile(tempFile));
            }
            finally
            {
                if (File.Exists(tempFile))
                {
                    File.Delete(tempFile);
                }
            }
        }

        [Test]
        public void DetectFromPathOrUrl_HandlesExtensionsAndQueryStrings()
        {
            Assert.AreEqual(DigitalTwinFormat.Spz, DigitalTwinFormatDetector.DetectFromPathOrUrl("https://example.com/room.spz?token=abc#frag"));
            Assert.AreEqual(DigitalTwinFormat.Glb, DigitalTwinFormatDetector.DetectFromPathOrUrl("/tmp/room.GLB"));
            Assert.AreEqual(DigitalTwinFormat.Glb, DigitalTwinFormatDetector.DetectFromPathOrUrl("/tmp/room.gltf"));
            Assert.AreEqual(DigitalTwinFormat.Unknown, DigitalTwinFormatDetector.DetectFromPathOrUrl("https://repository.wekit-ecs.com/digitaltwin/get?digitaltwin_name=lab1"));
            Assert.IsTrue(DigitalTwinFormatDetector.IsSupportedLocalFilePath("/data/twin.spz"));
            Assert.IsTrue(DigitalTwinFormatDetector.IsSupportedLocalFilePath("/data/twin.glb"));
            Assert.IsFalse(DigitalTwinFormatDetector.IsSupportedLocalFilePath("lab1"));
        }

        private static byte[] CopyBufferBytes(PackedRealityKitSplatBuffer packed)
        {
            var bytes = new byte[packed.ByteLength];
            Marshal.Copy(packed.DataPtr, bytes, 0, bytes.Length);
            return bytes;
        }

        private static float ReadHalf(byte[] bytes, int offset)
        {
            ushort raw = BitConverter.ToUInt16(bytes, offset);
            return VisionOSGaussianSplatBufferPacker.HalfToFloat(raw);
        }

        private static byte[] BuildSyntheticGzipSpz(uint version, byte shDegree, byte fractionalBits)
        {
            using var raw = new MemoryStream();
            using (var bw = new BinaryWriter(raw, System.Text.Encoding.ASCII, leaveOpen: true))
            {
                // Header (16 bytes): magic "NGSP", version, count=1, shDegree, fractionalBits, flags, reserved
                bw.Write(0x5053474Eu);
                bw.Write(version);
                bw.Write(1u);
                bw.Write(shDegree);
                bw.Write(fractionalBits);
                bw.Write((byte)0);
                bw.Write((byte)0);

                // Position: (1.5, -2.0, 3.25) in 24-bit fixed point with fractionalBits (e.g. 12 -> *4096)
                int scale = 1 << fractionalBits;
                WriteFixed24(bw, (int)Math.Round(1.5f * scale));
                WriteFixed24(bw, (int)Math.Round(-2.0f * scale));
                WriteFixed24(bw, (int)Math.Round(3.25f * scale));

                // Alpha: 204 (~0.8 linear)
                bw.Write((byte)204);

                // Color DC RGB: (178, 128, 77)
                bw.Write((byte)178);
                bw.Write((byte)128);
                bw.Write((byte)77);

                // Log-scales: (128, 160, 192) -> (-2.0, 0.0, +2.0)
                bw.Write((byte)128);
                bw.Write((byte)160);
                bw.Write((byte)192);

                // Rotation
                if (version >= 3)
                {
                    // Identity quaternion (x=0, y=0, z=0, w=1): largest index = 3 (w), all three others 0
                    uint comp = 3u << 30;
                    bw.Write(comp);
                }
                else
                {
                    // 3-byte xyz: (128, 128, 128) -> ~0,0,0 -> w ~ 1
                    bw.Write((byte)128);
                    bw.Write((byte)128);
                    bw.Write((byte)128);
                }

                // SH rest coefficients (for shDegree=1 -> 3 coeffs * 3 channels = 9 bytes)
                int restCount = (shDegree + 1) * (shDegree + 1) - 1;
                for (int c = 0; c < restCount; c++)
                {
                    bw.Write((byte)(128 + (c + 1) * 16)); // R
                    bw.Write((byte)(128 - (c + 1) * 8));  // G
                    bw.Write((byte)128);                   // B
                }
            }

            return GzipCompress(raw.ToArray());
        }

        private static void WriteFixed24(BinaryWriter bw, int value)
        {
            bw.Write((byte)(value & 0xFF));
            bw.Write((byte)((value >> 8) & 0xFF));
            bw.Write((byte)((value >> 16) & 0xFF));
        }

        [Test]
        public void VisionOSBufferPacker_StrideBytesAre16ByteAligned()
        {
            Assert.AreEqual(48, VisionOSGaussianSplatBufferPacker.GetStrideBytes(0));
            Assert.AreEqual(64, VisionOSGaussianSplatBufferPacker.GetStrideBytes(1));
            Assert.AreEqual(96, VisionOSGaussianSplatBufferPacker.GetStrideBytes(2));
            Assert.AreEqual(128, VisionOSGaussianSplatBufferPacker.GetStrideBytes(3));
            Assert.AreEqual(128, VisionOSGaussianSplatBufferPacker.GetStrideBytes(4));
        }

        [Test]
        public void VisionOSBufferPacker_FloatToHalf_SanitizesNonFiniteValues()
        {
            Assert.AreEqual(0, VisionOSGaussianSplatBufferPacker.FloatToHalf(float.NaN));
            Assert.AreEqual(0, VisionOSGaussianSplatBufferPacker.FloatToHalf(float.PositiveInfinity));
            Assert.AreEqual(0, VisionOSGaussianSplatBufferPacker.FloatToHalf(float.NegativeInfinity));
            Assert.AreEqual(1.5f, VisionOSGaussianSplatBufferPacker.HalfToFloat(VisionOSGaussianSplatBufferPacker.FloatToHalf(1.5f)), 1e-3f);
            Assert.AreEqual(-3.25f, VisionOSGaussianSplatBufferPacker.HalfToFloat(VisionOSGaussianSplatBufferPacker.FloatToHalf(-3.25f)), 1e-3f);
        }

        [Test]
        public void VisionOSBufferPacker_PackFromDecoded_ConvertsRufToRubAndPacksFloat16Layout()
        {
            var decoded = new GsplatDecodedData(count: 1, shBands: 1);
            decoded.Positions[0] = new Vector3(1.5f, -2.0f, 3.25f);
            decoded.Scales[0] = new Vector3(Mathf.Exp(-2f), 1.0f, Mathf.Exp(2f));
            // WXYZ in Unity RUF (unit quaternion)
            var q = new Vector4(0.7f, 0.1f, -0.2f, 0.3f).normalized;
            decoded.Rotations[0] = q;
            decoded.Colors[0] = new Vector4(0.4f, 0.5f, 0.6f, 0.85f);
            // Degree-1 SH has 3 higher-order coefficients (k = 0, 1, 2)
            decoded.SHs[0] = new Vector3(0.11f, 0.21f, 0.31f); // k=0 -> sign +1
            decoded.SHs[1] = new Vector3(0.12f, 0.22f, 0.32f); // k=1 -> sign -1 under Z-flip
            decoded.SHs[2] = new Vector3(0.13f, 0.23f, 0.33f); // k=2 -> sign +1

            using var packed = VisionOSGaussianSplatBufferPacker.PackFromDecoded(decoded);
            Assert.AreEqual(1, packed.Count);
            Assert.AreEqual(1, packed.ShDegree);
            Assert.AreEqual(64, packed.StrideBytes);
            Assert.AreEqual(64L, packed.ByteLength);
            Assert.IsFalse(packed.UsedStreamingDecoder);

            byte[] bytes = CopyBufferBytes(packed);

            // Position (.float3, RUB: flip Z) @ offset 0
            Assert.AreEqual(1.5f, BitConverter.ToSingle(bytes, 0), 1e-6f);
            Assert.AreEqual(-2.0f, BitConverter.ToSingle(bytes, 4), 1e-6f);
            Assert.AreEqual(-3.25f, BitConverter.ToSingle(bytes, 8), 1e-6f);

            // Opacity (.half, linear) @ offset 12 (+2 B zero pad at 14..16)
            Assert.AreEqual(0.85f, ReadHalf(bytes, 12), 1e-2f);
            Assert.AreEqual(0, BitConverter.ToUInt16(bytes, 14));

            // Rotation (.half4, scalar-first WXYZ, Z-flip negates qx and qy) @ offset 16
            Assert.AreEqual(q.x, ReadHalf(bytes, 16), 1e-2f);
            Assert.AreEqual(-q.y, ReadHalf(bytes, 18), 1e-2f);
            Assert.AreEqual(-q.z, ReadHalf(bytes, 20), 1e-2f);
            Assert.AreEqual(q.w, ReadHalf(bytes, 22), 1e-2f);

            // Scale (.half3, log-space) @ offset 24 (+2 B zero pad at 30..32)
            Assert.AreEqual(-2.0f, ReadHalf(bytes, 24), 1e-2f);
            Assert.AreEqual(0.0f, ReadHalf(bytes, 26), 1e-3f);
            Assert.AreEqual(2.0f, ReadHalf(bytes, 28), 1e-2f);
            Assert.AreEqual(0, BitConverter.ToUInt16(bytes, 30));

            // Channel-major SH (.half3): R[0..3], G[0..3], B[0..3] starting at offset 32
            Assert.AreEqual(0.4f, ReadHalf(bytes, 32 + 0), 1e-2f);
            Assert.AreEqual(0.11f, ReadHalf(bytes, 32 + 2), 1e-2f);
            Assert.AreEqual(-0.12f, ReadHalf(bytes, 32 + 4), 1e-2f);
            Assert.AreEqual(0.13f, ReadHalf(bytes, 32 + 6), 1e-2f);

            Assert.AreEqual(0.5f, ReadHalf(bytes, 32 + 8), 1e-2f);
            Assert.AreEqual(0.21f, ReadHalf(bytes, 32 + 10), 1e-2f);
            Assert.AreEqual(-0.22f, ReadHalf(bytes, 32 + 12), 1e-2f);
            Assert.AreEqual(0.23f, ReadHalf(bytes, 32 + 14), 1e-2f);

            Assert.AreEqual(0.6f, ReadHalf(bytes, 32 + 16), 1e-2f);
            Assert.AreEqual(0.31f, ReadHalf(bytes, 32 + 18), 1e-2f);
            Assert.AreEqual(-0.32f, ReadHalf(bytes, 32 + 20), 1e-2f);
            Assert.AreEqual(0.33f, ReadHalf(bytes, 32 + 22), 1e-2f);

            // Trailing padding bytes [56..64) must be zero.
            for (int p = 56; p < 64; p++)
            {
                Assert.AreEqual(0, bytes[p]);
            }

            // Dispose must be idempotent and clear pointer.
            packed.Dispose();
            Assert.AreEqual(IntPtr.Zero, packed.DataPtr);
            packed.Dispose();
        }

        [Test]
        public void VisionOSBufferPacker_StreamingGzipSpzV3_DecodesDirectlyToUnmanagedBuffer()
        {
            byte[] spzBytes = BuildSyntheticGzipSpz(version: 3, shDegree: 1, fractionalBits: 12);
            using var ms = new MemoryStream(spzBytes, writable: false);
            using var packed = VisionOSGaussianSplatBufferPacker.DecodeAndPackFromStream(ms);

            Assert.IsTrue(packed.UsedStreamingDecoder);
            Assert.AreEqual(1, packed.Count);
            Assert.AreEqual(1, packed.ShDegree);
            Assert.AreEqual(64, packed.StrideBytes);
            Assert.AreEqual(64L, packed.ByteLength);

            byte[] bytes = CopyBufferBytes(packed);
            Assert.AreEqual(1.5f, BitConverter.ToSingle(bytes, 0), 1e-3f);
            Assert.AreEqual(-2.0f, BitConverter.ToSingle(bytes, 4), 1e-3f);
            Assert.AreEqual(3.25f, BitConverter.ToSingle(bytes, 8), 1e-3f);

            // Opacity @ 12
            Assert.AreEqual(204f / 255f, ReadHalf(bytes, 12), 1e-2f);

            // Identity quaternion scalar-first (1, 0, 0, 0) @ 16
            Assert.AreEqual(1.0f, ReadHalf(bytes, 16), 1e-3f);
            Assert.AreEqual(0.0f, ReadHalf(bytes, 18), 1e-3f);
            Assert.AreEqual(0.0f, ReadHalf(bytes, 20), 1e-3f);
            Assert.AreEqual(0.0f, ReadHalf(bytes, 22), 1e-3f);

            // Scale @ 24
            Assert.AreEqual(-2.0f, ReadHalf(bytes, 24), 1e-2f);
            Assert.AreEqual(0.0f, ReadHalf(bytes, 26), 1e-3f);
            Assert.AreEqual(2.0f, ReadHalf(bytes, 28), 1e-2f);

            // DC & first SH rest coeff @ 32
            Assert.AreEqual((178f / 255f - 0.5f) / 0.15f, ReadHalf(bytes, 32 + 0), 1e-2f);
            Assert.AreEqual(16f / 128f, ReadHalf(bytes, 32 + 2), 1e-2f);
            Assert.AreEqual(-8f / 128f, ReadHalf(bytes, 32 + 10), 1e-2f);
        }

        [Test]
        public void VisionOSBufferPacker_StreamingGzipSpzV2_DecodesFromFile()
        {
            string tempFile = Path.Combine(Path.GetTempPath(), $"miragexr_spz_v2_{Guid.NewGuid():N}.dt");
            try
            {
                File.WriteAllBytes(tempFile, BuildSyntheticGzipSpz(version: 2, shDegree: 0, fractionalBits: 12));
                using var packed = VisionOSGaussianSplatBufferPacker.DecodeAndPackFromFile(tempFile);

                Assert.IsTrue(packed.UsedStreamingDecoder);
                Assert.AreEqual(1, packed.Count);
                Assert.AreEqual(0, packed.ShDegree);
                Assert.AreEqual(48, packed.StrideBytes);
                Assert.AreEqual(48L, packed.ByteLength);

                byte[] bytes = CopyBufferBytes(packed);
                Assert.AreEqual(1.5f, BitConverter.ToSingle(bytes, 0), 1e-3f);
                Assert.AreEqual(1.0f, ReadHalf(bytes, 16), 2e-2f);
            }
            finally
            {
                if (File.Exists(tempFile))
                {
                    File.Delete(tempFile);
                }
            }
        }

        [Test]
        public void VisionOSBufferPacker_ClampsShDegree4ToMaxRealityKitDegree3()
        {
            var decoded = new GsplatDecodedData(count: 1, shBands: 4);
            decoded.Scales[0] = Vector3.one;
            decoded.Rotations[0] = new Vector4(1f, 0f, 0f, 0f);
            decoded.Colors[0] = new Vector4(0.2f, 0.3f, 0.4f, 1f);

            using var packed = VisionOSGaussianSplatBufferPacker.PackFromDecoded(decoded);

            Assert.AreEqual(3, packed.ShDegree);
            Assert.AreEqual(128, packed.StrideBytes);
            Assert.AreEqual(128L, packed.ByteLength);
        }

        [Test]
        public void VisionOSBufferPacker_SpatialChunking_PreservesAllSplatsAndSeparatesBoundingBoxes()
        {
            const int count = 1000;
            const int stride = 48;
            const int maxPerChunk = 110; // yields 10 spatial chunks (mirrors 3.84M / 400k)

            var raw = new byte[count * stride];
            var rng = new System.Random(42);
            for (int i = 0; i < count; i++)
            {
                int off = i * stride;
                float x = (float)(rng.NextDouble() * 100.0); // longest axis: X
                float y = (float)(rng.NextDouble() * 40.0);
                float z = (float)(rng.NextDouble() * 20.0);
                Buffer.BlockCopy(BitConverter.GetBytes(x), 0, raw, off + 0, 4);
                Buffer.BlockCopy(BitConverter.GetBytes(y), 0, raw, off + 4, 4);
                Buffer.BlockCopy(BitConverter.GetBytes(z), 0, raw, off + 8, 4);
                // Store unique splat ID in trailing bytes [40..44) to verify lossless permutation.
                Buffer.BlockCopy(BitConverter.GetBytes(i), 0, raw, off + 40, 4);
            }

            IntPtr ptr = Marshal.AllocHGlobal(raw.Length);
            try
            {
                Marshal.Copy(raw, 0, ptr, raw.Length);
                int[] chunks = VisionOSGaussianSplatBufferPacker.PartitionSpatiallyInPlace(ptr, count, stride, maxPerChunk);

                Assert.AreEqual(10, chunks.Length);
                int sum = 0;
                foreach (int c in chunks)
                {
                    Assert.Greater(c, 0);
                    Assert.LessOrEqual(c, maxPerChunk);
                    sum += c;
                }
                Assert.AreEqual(count, sum);

                var partitioned = new byte[raw.Length];
                Marshal.Copy(ptr, partitioned, 0, partitioned.Length);

                // Verify lossless bijection: every original splat ID appears exactly once.
                var seen = new bool[count];
                for (int i = 0; i < count; i++)
                {
                    int id = BitConverter.ToInt32(partitioned, i * stride + 40);
                    Assert.GreaterOrEqual(id, 0);
                    Assert.Less(id, count);
                    Assert.IsFalse(seen[id], $"Duplicate splat ID {id} after spatial partitioning.");
                    seen[id] = true;
                }

                // Verify root KD-tree split along X: max X of left 5 chunks <= min X of right 5 chunks.
                int leftHalfCount = chunks[0] + chunks[1] + chunks[2] + chunks[3] + chunks[4];
                float maxLeftX = float.NegativeInfinity;
                float minRightX = float.PositiveInfinity;
                for (int i = 0; i < leftHalfCount; i++)
                {
                    float x = BitConverter.ToSingle(partitioned, i * stride);
                    if (x > maxLeftX) maxLeftX = x;
                }
                for (int i = leftHalfCount; i < count; i++)
                {
                    float x = BitConverter.ToSingle(partitioned, i * stride);
                    if (x < minRightX) minRightX = x;
                }
                Assert.LessOrEqual(maxLeftX, minRightX + 1e-6f);
            }
            finally
            {
                Marshal.FreeHGlobal(ptr);
            }
        }

        [Test]
        public void VisionOSBufferPacker_SpatialChunking_HandlesIdenticalCoordinates()
        {
            const int count = 500;
            const int stride = 48;
            const int maxPerChunk = 120;

            IntPtr ptr = Marshal.AllocHGlobal(count * stride);
            try
            {
                var zeros = new byte[count * stride];
                Marshal.Copy(zeros, 0, ptr, zeros.Length);

                int[] chunks = VisionOSGaussianSplatBufferPacker.PartitionSpatiallyInPlace(ptr, count, stride, maxPerChunk);
                int sum = 0;
                foreach (int c in chunks)
                {
                    Assert.Greater(c, 0);
                    Assert.LessOrEqual(c, maxPerChunk);
                    sum += c;
                }
                Assert.AreEqual(count, sum);
            }
            finally
            {
                Marshal.FreeHGlobal(ptr);
            }
        }

        [Test]
        public void VisionOSBufferPacker_DecimateByImportance_KeepsHighestOpacityTimesAreaSplats()
        {
            const int count = 300;
            const int target = 100;
            const int stride = 48;

            var raw = new byte[count * stride];
            for (int i = 0; i < count; i++)
            {
                int off = i * stride;
                // Top 100 splats (i >= 200) have high opacity (0.9) and larger log-scale (0.0 -> area 1.0).
                // Bottom 200 splats have low opacity (0.05) and small log-scale (-3.0).
                bool highImportance = i >= 200;
                ushort opacityHalf = VisionOSGaussianSplatBufferPacker.FloatToHalf(highImportance ? 0.9f : 0.05f);
                ushort scaleHalf = VisionOSGaussianSplatBufferPacker.FloatToHalf(highImportance ? 0.0f : -3.0f);

                Buffer.BlockCopy(BitConverter.GetBytes((float)i), 0, raw, off + VisionOSGaussianSplatBufferPacker.OffsetPosition, 4);
                Buffer.BlockCopy(BitConverter.GetBytes(opacityHalf), 0, raw, off + VisionOSGaussianSplatBufferPacker.OffsetOpacity, 2);
                Buffer.BlockCopy(BitConverter.GetBytes(scaleHalf), 0, raw, off + VisionOSGaussianSplatBufferPacker.OffsetScale + 0, 2);
                Buffer.BlockCopy(BitConverter.GetBytes(scaleHalf), 0, raw, off + VisionOSGaussianSplatBufferPacker.OffsetScale + 2, 2);
                Buffer.BlockCopy(BitConverter.GetBytes(scaleHalf), 0, raw, off + VisionOSGaussianSplatBufferPacker.OffsetScale + 4, 2);
                Buffer.BlockCopy(BitConverter.GetBytes(i), 0, raw, off + 40, 4);
            }

            IntPtr ptr = Marshal.AllocHGlobal(raw.Length);
            try
            {
                Marshal.Copy(raw, 0, ptr, raw.Length);
                int kept = VisionOSGaussianSplatBufferPacker.DecimateByImportanceInPlace(ref ptr, count, stride, target);
                Assert.AreEqual(target, kept);

                var compacted = new byte[kept * stride];
                Marshal.Copy(ptr, compacted, 0, compacted.Length);

                var seen = new bool[count];
                for (int i = 0; i < kept; i++)
                {
                    int id = BitConverter.ToInt32(compacted, i * stride + 40);
                    Assert.GreaterOrEqual(id, 200, $"Low-importance splat {id} should have been pruned.");
                    Assert.Less(id, count);
                    Assert.IsFalse(seen[id], $"Duplicate splat ID {id} after decimation.");
                    seen[id] = true;
                }
            }
            finally
            {
                if (ptr != IntPtr.Zero) Marshal.FreeHGlobal(ptr);
            }
        }

        [Test]
        public void VisionOSBufferPacker_InterleaveAndChunk_SpreadsEntireRoomAcrossEveryChunk()
        {
            const int count = 1000;
            const int stride = 48;
            const int maxPerChunk = 400; // yields 3 chunks: 334, 333, 333 (mirrors 1M / 400k)

            var raw = new byte[count * stride];
            for (int i = 0; i < count; i++)
            {
                int off = i * stride;
                // Input is strictly sorted along X from 0..999 (worst case if naively chunked).
                Buffer.BlockCopy(BitConverter.GetBytes((float)i), 0, raw, off + VisionOSGaussianSplatBufferPacker.OffsetPosition, 4);
                Buffer.BlockCopy(BitConverter.GetBytes(i), 0, raw, off + 40, 4);
            }

            IntPtr ptr = Marshal.AllocHGlobal(raw.Length);
            try
            {
                Marshal.Copy(raw, 0, ptr, raw.Length);
                int[] chunks = VisionOSGaussianSplatBufferPacker.InterleaveAndChunkInPlace(ptr, count, stride, maxPerChunk);

                Assert.AreEqual(new[] { 334, 333, 333 }, chunks);

                var shuffled = new byte[raw.Length];
                Marshal.Copy(ptr, shuffled, 0, shuffled.Length);

                var seen = new bool[count];
                int offset = 0;
                foreach (int chunkLen in chunks)
                {
                    int leftHalf = 0;
                    int rightHalf = 0;
                    for (int i = 0; i < chunkLen; i++)
                    {
                        int idx = offset + i;
                        int id = BitConverter.ToInt32(shuffled, idx * stride + 40);
                        Assert.IsFalse(seen[id], $"Duplicate splat ID {id}.");
                        seen[id] = true;

                        float x = BitConverter.ToSingle(shuffled, idx * stride);
                        if (x < 500f) leftHalf++;
                        else rightHalf++;
                    }

                    // Every chunk must represent both halves of the room (balanced coverage).
                    Assert.Greater(leftHalf, 120, "Interleaved chunk should cover left half of room.");
                    Assert.Greater(rightHalf, 120, "Interleaved chunk should cover right half of room.");
                    offset += chunkLen;
                }
            }
            finally
            {
                Marshal.FreeHGlobal(ptr);
            }
        }

        [Test]
        public void VisionOSBufferPacker_DefaultBudgetCapsAt400kInSingleChunk()
        {
            Assert.AreEqual(400_000, VisionOSGaussianSplatBufferPacker.DefaultVisionOSTargetSplatBudget);
            Assert.LessOrEqual(
                VisionOSGaussianSplatBufferPacker.DefaultVisionOSTargetSplatBudget,
                VisionOSGaussianSplatBufferPacker.MaxRealityKitSplatsPerChunk);

            const int count = 400_005;
            const int stride = 48;
            var raw = new byte[count * stride];
            ushort opacityHalf = VisionOSGaussianSplatBufferPacker.FloatToHalf(0.8f);
            ushort scaleHalf = VisionOSGaussianSplatBufferPacker.FloatToHalf(-1.0f);
            byte[] opacityBytes = BitConverter.GetBytes(opacityHalf);
            byte[] scaleBytes = BitConverter.GetBytes(scaleHalf);
            for (int i = 0; i < count; i++)
            {
                int off = i * stride;
                Buffer.BlockCopy(opacityBytes, 0, raw, off + VisionOSGaussianSplatBufferPacker.OffsetOpacity, 2);
                Buffer.BlockCopy(scaleBytes, 0, raw, off + VisionOSGaussianSplatBufferPacker.OffsetScale + 0, 2);
                Buffer.BlockCopy(scaleBytes, 0, raw, off + VisionOSGaussianSplatBufferPacker.OffsetScale + 2, 2);
                Buffer.BlockCopy(scaleBytes, 0, raw, off + VisionOSGaussianSplatBufferPacker.OffsetScale + 4, 2);
            }

            IntPtr ptr = Marshal.AllocHGlobal(raw.Length);
            try
            {
                Marshal.Copy(raw, 0, ptr, raw.Length);
                int kept = VisionOSGaussianSplatBufferPacker.DecimateByImportanceInPlace(ref ptr, count, stride);
                Assert.AreEqual(400_000, kept);

                int[] chunks = VisionOSGaussianSplatBufferPacker.InterleaveAndChunkInPlace(ptr, kept, stride);
                Assert.AreEqual(new[] { 400_000 }, chunks);
            }
            finally
            {
                if (ptr != IntPtr.Zero) Marshal.FreeHGlobal(ptr);
            }
        }
    }
}
