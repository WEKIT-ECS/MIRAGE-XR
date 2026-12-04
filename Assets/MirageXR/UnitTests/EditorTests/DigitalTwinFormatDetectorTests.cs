using System;
using System.IO;
using System.IO.Compression;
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

        [Test]
        public void VisionOSBufferPacker_ConvertsRufToRubAndPacksChannelMajorSh()
        {
            var decoded = new GsplatDecodedData(count: 1, shBands: 1);
            decoded.Positions[0] = new Vector3(1.5f, -2.0f, 3.25f);
            decoded.Scales[0] = new Vector3(0.1f, 0.2f, 0.3f);
            // WXYZ in Unity RUF
            decoded.Rotations[0] = new Vector4(0.7f, 0.1f, -0.2f, 0.3f);
            decoded.Colors[0] = new Vector4(0.4f, 0.5f, 0.6f, 0.85f);
            // Degree-1 SH has 3 higher-order coefficients (k = 0, 1, 2)
            decoded.SHs[0] = new Vector3(0.11f, 0.21f, 0.31f); // k=0 -> sign +1
            decoded.SHs[1] = new Vector3(0.12f, 0.22f, 0.32f); // k=1 -> sign -1 under Z-flip
            decoded.SHs[2] = new Vector3(0.13f, 0.23f, 0.33f); // k=2 -> sign +1

            var packed = VisionOSGaussianSplatBufferPacker.Pack(decoded);

            Assert.AreEqual(1, packed.Count);
            Assert.AreEqual(1, packed.ShDegree);
            // 11 header floats + 4 coeffs/channel * 3 channels = 23 floats
            Assert.AreEqual(23, packed.FloatsPerSplat);
            Assert.AreEqual(23, packed.InterleavedFloats.Length);

            float[] f = packed.InterleavedFloats;
            // Position (RUF -> RUB flips Z)
            Assert.AreEqual(1.5f, f[0], 1e-6f);
            Assert.AreEqual(-2.0f, f[1], 1e-6f);
            Assert.AreEqual(-3.25f, f[2], 1e-6f);

            // Scale (linear)
            Assert.AreEqual(0.1f, f[3], 1e-6f);
            Assert.AreEqual(0.2f, f[4], 1e-6f);
            Assert.AreEqual(0.3f, f[5], 1e-6f);

            // Rotation (scalar-first WXYZ, Z-flip negates qx and qy)
            Assert.AreEqual(0.7f, f[6], 1e-6f);
            Assert.AreEqual(-0.1f, f[7], 1e-6f);
            Assert.AreEqual(0.2f, f[8], 1e-6f);
            Assert.AreEqual(0.3f, f[9], 1e-6f);

            // Opacity
            Assert.AreEqual(0.85f, f[10], 1e-6f);

            // Channel-major SH: R[0..3], G[0..3], B[0..3]
            Assert.AreEqual(0.4f, f[11], 1e-6f);
            Assert.AreEqual(0.11f, f[12], 1e-6f);
            Assert.AreEqual(-0.12f, f[13], 1e-6f);
            Assert.AreEqual(0.13f, f[14], 1e-6f);

            Assert.AreEqual(0.5f, f[15], 1e-6f);
            Assert.AreEqual(0.21f, f[16], 1e-6f);
            Assert.AreEqual(-0.22f, f[17], 1e-6f);
            Assert.AreEqual(0.23f, f[18], 1e-6f);

            Assert.AreEqual(0.6f, f[19], 1e-6f);
            Assert.AreEqual(0.31f, f[20], 1e-6f);
            Assert.AreEqual(-0.32f, f[21], 1e-6f);
            Assert.AreEqual(0.33f, f[22], 1e-6f);
        }

        [Test]
        public void VisionOSBufferPacker_ClampsShDegree4ToMaxRealityKitDegree3()
        {
            var decoded = new GsplatDecodedData(count: 1, shBands: 4);
            decoded.Rotations[0] = new Vector4(1f, 0f, 0f, 0f);
            decoded.Colors[0] = new Vector4(0.2f, 0.3f, 0.4f, 1f);

            var packed = VisionOSGaussianSplatBufferPacker.Pack(decoded);

            Assert.AreEqual(3, packed.ShDegree);
            // 11 header floats + 16 coeffs/channel * 3 channels = 59 floats
            Assert.AreEqual(59, packed.FloatsPerSplat);
            Assert.AreEqual(59, packed.InterleavedFloats.Length);
        }
    }
}
