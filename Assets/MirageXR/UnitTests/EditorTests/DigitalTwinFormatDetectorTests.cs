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

            // Position (.float3, RUB: flip Z)
            Assert.AreEqual(1.5f, BitConverter.ToSingle(bytes, 0), 1e-6f);
            Assert.AreEqual(-2.0f, BitConverter.ToSingle(bytes, 4), 1e-6f);
            Assert.AreEqual(-3.25f, BitConverter.ToSingle(bytes, 8), 1e-6f);

            // Scale (.half3, log-space)
            Assert.AreEqual(-2.0f, ReadHalf(bytes, 12), 1e-2f);
            Assert.AreEqual(0.0f, ReadHalf(bytes, 14), 1e-3f);
            Assert.AreEqual(2.0f, ReadHalf(bytes, 16), 1e-2f);

            // Opacity (.half, linear)
            Assert.AreEqual(0.85f, ReadHalf(bytes, 18), 1e-2f);

            // Rotation (.half4, scalar-first WXYZ, Z-flip negates qx and qy)
            Assert.AreEqual(q.x, ReadHalf(bytes, 20), 1e-2f);
            Assert.AreEqual(-q.y, ReadHalf(bytes, 22), 1e-2f);
            Assert.AreEqual(-q.z, ReadHalf(bytes, 24), 1e-2f);
            Assert.AreEqual(q.w, ReadHalf(bytes, 26), 1e-2f);

            // Channel-major SH (.half3): R[0..3], G[0..3], B[0..3] starting at offset 28
            Assert.AreEqual(0.4f, ReadHalf(bytes, 28 + 0), 1e-2f);
            Assert.AreEqual(0.11f, ReadHalf(bytes, 28 + 2), 1e-2f);
            Assert.AreEqual(-0.12f, ReadHalf(bytes, 28 + 4), 1e-2f);
            Assert.AreEqual(0.13f, ReadHalf(bytes, 28 + 6), 1e-2f);

            Assert.AreEqual(0.5f, ReadHalf(bytes, 28 + 8), 1e-2f);
            Assert.AreEqual(0.21f, ReadHalf(bytes, 28 + 10), 1e-2f);
            Assert.AreEqual(-0.22f, ReadHalf(bytes, 28 + 12), 1e-2f);
            Assert.AreEqual(0.23f, ReadHalf(bytes, 28 + 14), 1e-2f);

            Assert.AreEqual(0.6f, ReadHalf(bytes, 28 + 16), 1e-2f);
            Assert.AreEqual(0.31f, ReadHalf(bytes, 28 + 18), 1e-2f);
            Assert.AreEqual(-0.32f, ReadHalf(bytes, 28 + 20), 1e-2f);
            Assert.AreEqual(0.33f, ReadHalf(bytes, 28 + 22), 1e-2f);

            // Trailing padding bytes [52..64) must be zero.
            for (int p = 52; p < 64; p++)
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

            Assert.AreEqual(-2.0f, ReadHalf(bytes, 12), 1e-2f);
            Assert.AreEqual(0.0f, ReadHalf(bytes, 14), 1e-3f);
            Assert.AreEqual(2.0f, ReadHalf(bytes, 16), 1e-2f);

            Assert.AreEqual(204f / 255f, ReadHalf(bytes, 18), 1e-2f);

            // Identity quaternion scalar-first (1, 0, 0, 0)
            Assert.AreEqual(1.0f, ReadHalf(bytes, 20), 1e-3f);
            Assert.AreEqual(0.0f, ReadHalf(bytes, 22), 1e-3f);
            Assert.AreEqual(0.0f, ReadHalf(bytes, 24), 1e-3f);
            Assert.AreEqual(0.0f, ReadHalf(bytes, 26), 1e-3f);

            // DC & first SH rest coeff
            Assert.AreEqual((178f / 255f - 0.5f) / 0.15f, ReadHalf(bytes, 28 + 0), 1e-2f);
            Assert.AreEqual(16f / 128f, ReadHalf(bytes, 28 + 2), 1e-2f);
            Assert.AreEqual(-8f / 128f, ReadHalf(bytes, 28 + 10), 1e-2f);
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
                Assert.AreEqual(1.0f, ReadHalf(bytes, 20), 2e-2f);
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
    }
}
