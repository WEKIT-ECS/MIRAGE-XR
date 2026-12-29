using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using MirageXR.FileCache;
using LearningExperienceEngine.NewDataModel;
using NUnit.Framework;

namespace MirageXR.Tests.EditorTests
{
    public class AssetMemoryGuardTests
    {
        private const long MB = 1024L * 1024L;

        private sealed class MockMemoryProvider : IPlatformMemoryProvider
        {
            public MemorySnapshot Snapshot { get; set; }
            public bool IsVisionOS { get; set; }
            public long MinimumSafetyReserveBytes { get; set; }
            public double SafetyReserveFraction { get; set; }

            public MemorySnapshot GetMemorySnapshot() => Snapshot;
        }

        private static MockMemoryProvider CreateVisionOSProvider(long availableMb)
        {
            return new MockMemoryProvider
            {
                Snapshot = new MemorySnapshot(
                    availableBytes: availableMb * MB,
                    totalBytes: 5120L * MB,
                    usedBytes: Math.Max(0L, (5120L - availableMb) * MB),
                    isEstimated: false),
                IsVisionOS = true,
                MinimumSafetyReserveBytes = 640L * MB,
                SafetyReserveFraction = 0.25d
            };
        }

        private static MockMemoryProvider CreateMobileProvider(long totalMb, long availableMb)
        {
            return new MockMemoryProvider
            {
                Snapshot = new MemorySnapshot(
                    availableBytes: availableMb * MB,
                    totalBytes: totalMb * MB,
                    usedBytes: Math.Max(0L, (totalMb - availableMb) * MB),
                    isEstimated: false),
                IsVisionOS = false,
                MinimumSafetyReserveBytes = 256L * MB,
                SafetyReserveFraction = 0.25d
            };
        }

        private static byte[] CreateSyntheticGzipSpz(uint version, uint numPoints, byte shDegree)
        {
            var header = new byte[16];
            // "NGSP" magic (0x5053474E little-endian)
            header[0] = (byte)'N';
            header[1] = (byte)'G';
            header[2] = (byte)'S';
            header[3] = (byte)'P';
            Buffer.BlockCopy(BitConverter.GetBytes(version), 0, header, 4, 4);
            Buffer.BlockCopy(BitConverter.GetBytes(numPoints), 0, header, 8, 4);
            header[12] = shDegree;
            header[13] = 12; // fractionalBits
            header[14] = 0;  // flags
            header[15] = 0;  // reserved

            using var output = new MemoryStream();
            using (var gzip = new GZipStream(output, System.IO.Compression.CompressionLevel.Fastest, leaveOpen: true))
            {
                gzip.Write(header, 0, header.Length);
            }
            return output.ToArray();
        }

        private static byte[] CreateMinimalPngHeader(int width, int height)
        {
            var png = new byte[24];
            // PNG signature
            png[0] = 0x89; png[1] = 0x50; png[2] = 0x4E; png[3] = 0x47;
            png[4] = 0x0D; png[5] = 0x0A; png[6] = 0x1A; png[7] = 0x0A;
            // IHDR length = 13
            png[11] = 13;
            // "IHDR"
            png[12] = (byte)'I'; png[13] = (byte)'H'; png[14] = (byte)'D'; png[15] = (byte)'R';
            // Big-endian width & height
            png[16] = (byte)((width >> 24) & 0xFF);
            png[17] = (byte)((width >> 16) & 0xFF);
            png[18] = (byte)((width >> 8) & 0xFF);
            png[19] = (byte)(width & 0xFF);
            png[20] = (byte)((height >> 24) & 0xFF);
            png[21] = (byte)((height >> 16) & 0xFF);
            png[22] = (byte)((height >> 8) & 0xFF);
            png[23] = (byte)(height & 0xFF);
            return png;
        }

        private static byte[] CreateMinimalJpegHeader(int width, int height)
        {
            // SOI + SOF0 (0xFF 0xC0) with precision=8, height (BE), width (BE)
            return new byte[]
            {
                0xFF, 0xD8,
                0xFF, 0xC0, 0x00, 0x0B, 0x08,
                (byte)((height >> 8) & 0xFF), (byte)(height & 0xFF),
                (byte)((width >> 8) & 0xFF), (byte)(width & 0xFF),
                0x03, 0x01, 0x11, 0x00
            };
        }

        private static byte[] CreateSyntheticGlb(string json, byte[] binChunkData)
        {
            byte[] jsonRaw = Encoding.UTF8.GetBytes(json);
            int jsonPaddedLen = (jsonRaw.Length + 3) & ~3;
            byte[] jsonChunk = new byte[jsonPaddedLen];
            Buffer.BlockCopy(jsonRaw, 0, jsonChunk, 0, jsonRaw.Length);
            for (int i = jsonRaw.Length; i < jsonPaddedLen; i++)
            {
                jsonChunk[i] = 0x20; // space padding per glTF 2.0 spec
            }

            int binPaddedLen = (binChunkData.Length + 3) & ~3;
            byte[] binChunk = new byte[binPaddedLen];
            Buffer.BlockCopy(binChunkData, 0, binChunk, 0, binChunkData.Length);

            int totalLength = 12 + 8 + jsonChunk.Length + 8 + binChunk.Length;
            using var ms = new MemoryStream(totalLength);
            using var bw = new BinaryWriter(ms, Encoding.UTF8, leaveOpen: true);
            bw.Write(0x46546C67u); // "glTF"
            bw.Write(2u);          // version 2
            bw.Write((uint)totalLength);

            bw.Write((uint)jsonChunk.Length);
            bw.Write(0x4E4F534Au); // "JSON"
            bw.Write(jsonChunk);

            bw.Write((uint)binChunk.Length);
            bw.Write(0x004E4942u); // "BIN\0"
            bw.Write(binChunk);
            bw.Flush();
            return ms.ToArray();
        }

        [Test]
        public void GetSafeBudgetBytes_VisionOS_ReservesMaxOfMinimumAndFraction()
        {
            // Available 4000 MB -> 25% is 1000 MB (> 640 MB minimum) -> safe budget 3000 MB
            var guardHigh = new AssetMemoryGuard(CreateVisionOSProvider(4000));
            long budgetHigh = guardHigh.GetSafeBudgetBytes(out _, out long reserveHigh);
            Assert.AreEqual(1000L * MB, reserveHigh);
            Assert.AreEqual(3000L * MB, budgetHigh);

            // Available 1200 MB -> 25% is 300 MB (< 640 MB minimum) -> reserve 640 MB -> safe budget 560 MB
            var guardLow = new AssetMemoryGuard(CreateVisionOSProvider(1200));
            long budgetLow = guardLow.GetSafeBudgetBytes(out _, out long reserveLow);
            Assert.AreEqual(640L * MB, reserveLow);
            Assert.AreEqual(560L * MB, budgetLow);
        }

        [Test]
        public void CheckCanAllocate_AllowsWithinBudgetAndBlocksAboveBudget()
        {
            var guard = new AssetMemoryGuard(CreateMobileProvider(4096, 1200));
            // Reserve = max(256, 300) = 300 MB -> safe budget = 900 MB
            var ok = guard.CheckCanAllocate(600L * MB, 300L * MB, "small_twin.glb", AssetKind.GlbMesh);
            Assert.IsTrue(ok.Allowed);
            Assert.IsEmpty(ok.UserMessage);

            var blocked = guard.CheckCanAllocate(1100L * MB, 700L * MB, "huge_twin.glb", AssetKind.GlbMesh);
            Assert.IsFalse(blocked.Allowed);
            Assert.IsTrue(blocked.UserMessage.Contains("huge_twin.glb"));
            Assert.IsTrue(blocked.UserMessage.Contains("too large"));
        }

        [Test]
        public void EstimateSpzFromStream_InspectsHeaderAndDistinguishesVisionOSVsUnitySplats()
        {
            byte[] spzSh0 = CreateSyntheticGzipSpz(version: 3, numPoints: 2_000_000, shDegree: 0);
            byte[] spzSh3 = CreateSyntheticGzipSpz(version: 3, numPoints: 2_000_000, shDegree: 3);

            using var msVision0 = new MemoryStream(spzSh0);
            var estVision0 = AssetMemoryEstimator.EstimateFromStream(msVision0, spzSh0.Length, AssetKind.SpzSplat, isVisionOS: true);
            using var msVision3 = new MemoryStream(spzSh3);
            var estVision3 = AssetMemoryEstimator.EstimateFromStream(msVision3, spzSh3.Length, AssetKind.SpzSplat, isVisionOS: true);
            using var msMobile3 = new MemoryStream(spzSh3);
            var estMobile3 = AssetMemoryEstimator.EstimateFromStream(msMobile3, spzSh3.Length, AssetKind.SpzSplat, isVisionOS: false);

            Assert.IsTrue(estVision0.UsedHeaderInspection);
            Assert.IsTrue(estVision3.UsedHeaderInspection);
            Assert.IsTrue(estMobile3.UsedHeaderInspection);
            Assert.Greater(estVision3.EstimatedPeakBytes, estVision0.EstimatedPeakBytes);
            // For SH3 splats, UnitySplats decodes Float32 SH arrays in managed RAM (~423 B/splat)
            // whereas visionOS streams directly into Float16 (~320 B/splat including RealityKit GPU sort).
            Assert.Greater(estMobile3.EstimatedPeakBytes, estVision3.EstimatedPeakBytes);
        }

        [Test]
        public void CheckBytesBeforeUnpack_HugeSpzSplat_BlocksOnVisionOSAndMobile()
        {
            // 25,000,000 SH3 splats -> stride 128 B -> ~3.2 GB initial staging alone (> 2.6 GB visionOS safe budget)
            byte[] hugeSpz = CreateSyntheticGzipSpz(version: 3, numPoints: 25_000_000, shDegree: 3);

            var visionGuard = new AssetMemoryGuard(CreateVisionOSProvider(3500));
            var visionResult = visionGuard.CheckBytesBeforeUnpack(hugeSpz, AssetKind.SpzSplat, "massive_scan.spz");
            Assert.IsFalse(visionResult.Allowed);
            Assert.Greater(visionResult.EstimatedPeakBytes, visionResult.SafeBudgetBytes);

            var mobileGuard = new AssetMemoryGuard(CreateMobileProvider(4096, 1500));
            var mobileResult = mobileGuard.CheckBytesBeforeUnpack(hugeSpz, AssetKind.SpzSplat, "massive_scan.spz");
            Assert.IsFalse(mobileResult.Allowed);
        }

        [Test]
        public void EstimateSpzFromStream_VisionOSDecimationBoundsSteadyStateGpuMemory()
        {
            // 3.84M SH0 splats (like 'home') are decimated to 400k before GPU upload on visionOS (~43 MB steady).
            byte[] homeSpz = CreateSyntheticGzipSpz(version: 3, numPoints: 3_839_189, shDegree: 0);
            using var ms = new MemoryStream(homeSpz);
            var est = AssetMemoryEstimator.EstimateFromStream(ms, homeSpz.Length, AssetKind.SpzSplat, isVisionOS: true);

            Assert.IsTrue(est.UsedHeaderInspection);
            Assert.Less(est.EstimatedSteadyStateBytes, 60L * MB);
            Assert.Less(est.EstimatedPeakBytes, 400L * MB);
        }

        [Test]
        public void CheckBytesBeforeUnpack_ReasonableSpzSplat_AllowedOnVisionOS()
        {
            // 1,000,000 SH0 splats decimated to 400k -> ~18 MB GPU buffer -> easily fits in 3000 MB safe budget
            byte[] okSpz = CreateSyntheticGzipSpz(version: 2, numPoints: 1_000_000, shDegree: 0);
            var visionGuard = new AssetMemoryGuard(CreateVisionOSProvider(4000));
            var result = visionGuard.CheckBytesBeforeUnpack(okSpz, AssetKind.SpzSplat, "room_scan.spz");
            Assert.IsTrue(result.Allowed);
        }

        [Test]
        public void EstimateGlbFromStream_ParsesEmbeddedPngAndJpegHeadersWithoutDecodingPixels()
        {
            byte[] png4k = CreateMinimalPngHeader(4096, 4096);
            byte[] jpg2k = CreateMinimalJpegHeader(2048, 2048);

            byte[] bin = new byte[png4k.Length + jpg2k.Length];
            Buffer.BlockCopy(png4k, 0, bin, 0, png4k.Length);
            Buffer.BlockCopy(jpg2k, 0, bin, png4k.Length, jpg2k.Length);

            string json = "{" +
                "\"asset\":{\"version\":\"2.0\"}," +
                $"\"bufferViews\":[{{\"buffer\":0,\"byteOffset\":0,\"byteLength\":{png4k.Length}}},{{\"buffer\":0,\"byteOffset\":{png4k.Length},\"byteLength\":{jpg2k.Length}}}]," +
                "\"images\":[{\"bufferView\":0,\"mimeType\":\"image/png\"},{\"bufferView\":1,\"mimeType\":\"image/jpeg\"}]" +
                "}";
            byte[] glb = CreateSyntheticGlb(json, bin);

            using var msMobile = new MemoryStream(glb);
            var estMobile = AssetMemoryEstimator.EstimateFromStream(msMobile, glb.Length, AssetKind.GlbMesh, isVisionOS: false);

            using var msVision = new MemoryStream(glb);
            var estVision = AssetMemoryEstimator.EstimateFromStream(msVision, glb.Length, AssetKind.GlbMesh, isVisionOS: true);

            Assert.IsTrue(estMobile.UsedHeaderInspection);
            Assert.IsTrue(estVision.UsedHeaderInspection);
            // 4096x4096 RGBA32 (~64 MB * 1.33 mip) + 2048x2048 (~16 MB * 1.33 mip) -> > 100 MB textures even though file is < 1 KB!
            Assert.Greater(estMobile.EstimatedPeakBytes, 120L * MB);
            // visionOS PolySpatial adds GetPixels32 readback overhead
            Assert.Greater(estVision.EstimatedPeakBytes, estMobile.EstimatedPeakBytes);
        }

        [Test]
        public void CheckFileBeforeUnpack_Multi4kTextureGlb_BlocksOnConstrainedDevice()
        {
            // Simulate a heavy GLB referencing 12 x 4096x4096 PNG textures (over 1 GB uncompressed textures + mipmaps + readback)
            byte[] png4k = CreateMinimalPngHeader(4096, 4096);
            var imagesJson = new StringBuilder();
            imagesJson.Append("[");
            for (int i = 0; i < 12; i++)
            {
                if (i > 0) imagesJson.Append(",");
                imagesJson.Append("{\"bufferView\":0,\"mimeType\":\"image/png\"}");
            }
            imagesJson.Append("]");

            string json = "{" +
                "\"asset\":{\"version\":\"2.0\"}," +
                "\"extensionsUsed\":[\"KHR_draco_mesh_compression\"]," +
                $"\"bufferViews\":[{{\"buffer\":0,\"byteOffset\":0,\"byteLength\":{png4k.Length}}}]," +
                $"\"images\":{imagesJson}" +
                "}";
            byte[] glb = CreateSyntheticGlb(json, png4k);

            string tempPath = Path.Combine(Path.GetTempPath(), $"miragexr_memguard_test_{Guid.NewGuid():N}.glb");
            try
            {
                File.WriteAllBytes(tempPath, glb);

                // Constrained mobile device (1200 MB available -> 900 MB safe budget) must block this model
                var mobileGuard = new AssetMemoryGuard(CreateMobileProvider(4096, 1200));
                var result = mobileGuard.CheckFileBeforeUnpack(tempPath, AssetKind.GlbMesh, "heavy_170mb_twin.glb");
                Assert.IsFalse(result.Allowed);
                Assert.IsTrue(result.UserMessage.Contains("heavy_170mb_twin.glb"));
            }
            finally
            {
                if (File.Exists(tempPath))
                {
                    File.Delete(tempPath);
                }
            }
        }

        [Test]
        public void EstimateFromCompressedSize_170MbGlb_BlocksWhenHeadroomIsTight()
        {
            // Matches issue #2669 (170 MB digital twin crashing device with tight headroom)
            var estVision = AssetMemoryEstimator.EstimateFromCompressedSize(AssetKind.GlbMesh, 170L * MB, isVisionOS: true);
            Assert.Greater(estVision.EstimatedPeakBytes, 1000L * MB);

            var tightVisionGuard = new AssetMemoryGuard(CreateVisionOSProvider(1400)); // safe budget = 760 MB
            var blocked = tightVisionGuard.CheckEstimate(estVision, "big_room_170mb.glb", AssetKind.GlbMesh);
            Assert.IsFalse(blocked.Allowed);

            var roomyVisionGuard = new AssetMemoryGuard(CreateVisionOSProvider(3600)); // safe budget = 2700 MB
            var allowed = roomyVisionGuard.CheckEstimate(estVision, "big_room_170mb.glb", AssetKind.GlbMesh);
            Assert.IsTrue(allowed.Allowed);
        }

        [Test]
        public void EstimateFromCompressedSize_AugmentationKinds_ReturnReasonableEstimates()
        {
            var img = AssetMemoryEstimator.EstimateFromCompressedSize(AssetKind.Image, 10L * MB, isVisionOS: false);
            var vid = AssetMemoryEstimator.EstimateFromCompressedSize(AssetKind.Video, 500L * MB, isVisionOS: false);
            var aud = AssetMemoryEstimator.EstimateFromCompressedSize(AssetKind.Audio, 20L * MB, isVisionOS: false);

            Assert.Greater(img.EstimatedPeakBytes, 100L * MB);
            // Video streams in bounded chunks, so a 500 MB MP4 should NOT estimate > 300 MB peak RAM
            Assert.Less(vid.EstimatedPeakBytes, 300L * MB);
            Assert.Greater(aud.EstimatedPeakBytes, 100L * MB);
        }

        [Test]
        public void GetMaxSafeDownloadBytes_ScalesWithHeadroomAndHasFloor()
        {
            var tightGuard = new AssetMemoryGuard(CreateMobileProvider(2048, 200)); // safe budget = 0
            Assert.AreEqual(16L * MB, tightGuard.GetMaxSafeDownloadBytes(AssetKind.GlbMesh));

            var roomyGuard = new AssetMemoryGuard(CreateVisionOSProvider(4000)); // safe budget = 3000 MB
            long maxGlb = roomyGuard.GetMaxSafeDownloadBytes(AssetKind.GlbMesh);
            Assert.Greater(maxGlb, 400L * MB);
            Assert.Less(maxGlb, 1000L * MB);
        }

        [Test]
        public void ComputeFallbackAvailableBytes_EditorWithHighRss_NeverCollapsesToZero()
        {
            // 32 GB workstation, Editor process using 12 GB (previously: min(16 GB, 8 GB) - 12 GB -> 0).
            long avail32 = PlatformMemoryProvider.ComputeFallbackAvailableBytes(32768L * MB, 12288L * MB, isEditorOrDesktop: true, isVisionOS: false);
            Assert.AreEqual(24576L * MB - 12288L * MB, avail32);

            // Pathological usage exceeding 75% of RAM still keeps a 25% floor on desktop hosts.
            long availFloor = PlatformMemoryProvider.ComputeFallbackAvailableBytes(16384L * MB, 15000L * MB, isEditorOrDesktop: true, isVisionOS: false);
            Assert.AreEqual(4096L * MB, availFloor);

            // Unknown total RAM still yields a positive desktop budget.
            Assert.Greater(PlatformMemoryProvider.ComputeFallbackAvailableBytes(0, 0, isEditorOrDesktop: true, isVisionOS: false), 0L);
        }

        [Test]
        public void ComputeFallbackAvailableBytes_DeviceCapsRespectPlatformLimits()
        {
            // visionOS device fallback: 5 GB Jetsam cap minus usage.
            long vision = PlatformMemoryProvider.ComputeFallbackAvailableBytes(16384L * MB, 2048L * MB, isEditorOrDesktop: false, isVisionOS: true);
            Assert.AreEqual(5120L * MB - 2048L * MB, vision);

            // Mobile device fallback: 60% of RAM minus usage, clamped to 0.
            long mobile = PlatformMemoryProvider.ComputeFallbackAvailableBytes(4096L * MB, 3000L * MB, isEditorOrDesktop: false, isVisionOS: false);
            Assert.AreEqual(0L, mobile);
        }

        [Test]
        public void PlatformMemoryProvider_LiveHostQuery_ReturnsPositiveHeadroom()
        {
            var snapshot = PlatformMemoryProvider.Instance.GetMemorySnapshot();
            Assert.Greater(snapshot.AvailableBytes, 0L, "Available memory must not be 0 in the Editor/host.");
            Assert.Greater(snapshot.TotalBytes, 0L, "Total physical memory must be detected.");
            Assert.LessOrEqual(snapshot.AvailableBytes, snapshot.TotalBytes);

            long budget = AssetMemoryGuard.Instance.GetSafeBudgetBytes(out _, out _);
            Assert.Greater(budget, 0L, "Safe budget must be positive on a host with available memory.");
        }

        [Test]
        public void CacheRequestAndFetchRequest_PreserveOptionalMaxDownloadBytes()
        {
            var defaultReq = new CacheRequest("https://example.com/a.glb");
            Assert.IsNull(defaultReq.MaxDownloadBytes);

            var cappedReq = new CacheRequest("https://example.com/b.glb", maxDownloadBytes: 128L * MB);
            Assert.AreEqual(128L * MB, cappedReq.MaxDownloadBytes);

            var fetchReq = new FetchRequest("https://example.com/b.glb", null, "/tmp/b.glb", null, null, 128L * MB);
            Assert.AreEqual(128L * MB, fetchReq.MaxDownloadBytes);
        }

        [Test]
        public void EstimateGltfFolder_InspectsExternalBinAndPngDimensionsWithoutDecoding()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "gltf_mem_test_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            try
            {
                byte[] png2048 = CreateMinimalPngHeader(2048, 2048);
                File.WriteAllBytes(Path.Combine(tempDir, "tex.png"), png2048);
                File.WriteAllBytes(Path.Combine(tempDir, "scene.bin"), new byte[1024 * 1024]);

                string gltfJson = @"{
                    ""asset"": { ""version"": ""2.0"" },
                    ""buffers"": [{ ""uri"": ""scene.bin"", ""byteLength"": 1048576 }],
                    ""images"": [{ ""uri"": ""tex.png"" }]
                }";
                string gltfPath = Path.Combine(tempDir, "scene.gltf");
                File.WriteAllText(gltfPath, gltfJson);

                var estimate = AssetMemoryEstimator.EstimateFromFile(gltfPath, AssetKind.GlbMesh, isVisionOS: true);
                Assert.IsTrue(estimate.UsedHeaderInspection);
                // 2048x2048 RGBA32 (~16 MB) with mips (~21 MB) + visionOS peak copy should far exceed raw 1 MB disk size.
                Assert.Greater(estimate.EstimatedPeakBytes, 80L * MB);

                var tightVisionGuard = new AssetMemoryGuard(CreateVisionOSProvider(600)); // safe budget = 0
                Assert.IsFalse(tightVisionGuard.CheckFileBeforeUnpack(gltfPath, AssetKind.GlbMesh, "scene").Allowed);

                var roomyVisionGuard = new AssetMemoryGuard(CreateVisionOSProvider(4000));
                Assert.IsTrue(roomyVisionGuard.CheckFileBeforeUnpack(gltfPath, AssetKind.GlbMesh, "scene").Allowed);
            }
            finally
            {
                if (Directory.Exists(tempDir))
                {
                    Directory.Delete(tempDir, recursive: true);
                }
            }
        }

        [Test]
        public void CheckFileBeforeUnpack_ImageAudioVideo_BlocksWhenBudgetInsufficientAndAllowsWhenRoomy()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "media_mem_test_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            try
            {
                string imgPath = Path.Combine(tempDir, "large.png");
                File.WriteAllBytes(imgPath, CreateMinimalPngHeader(4096, 4096));

                string audioPath = Path.Combine(tempDir, "clip.wav");
                File.WriteAllBytes(audioPath, new byte[4 * 1024 * 1024]);

                string videoPath = Path.Combine(tempDir, "movie.mp4");
                File.WriteAllBytes(videoPath, new byte[4 * 1024 * 1024]);

                var tightGuard = new AssetMemoryGuard(CreateMobileProvider(2048, 200)); // safe budget = 0
                Assert.IsFalse(tightGuard.CheckFileBeforeUnpack(imgPath, AssetKind.Image, "img").Allowed);
                Assert.IsFalse(tightGuard.CheckFileBeforeUnpack(audioPath, AssetKind.Audio, "audio").Allowed);
                Assert.IsFalse(tightGuard.CheckFileBeforeUnpack(videoPath, AssetKind.Video, "video").Allowed);

                var roomyGuard = new AssetMemoryGuard(CreateVisionOSProvider(4000)); // safe budget = 3000 MB
                Assert.IsTrue(roomyGuard.CheckFileBeforeUnpack(imgPath, AssetKind.Image, "img").Allowed);
                Assert.IsTrue(roomyGuard.CheckFileBeforeUnpack(audioPath, AssetKind.Audio, "audio").Allowed);
                Assert.IsTrue(roomyGuard.CheckFileBeforeUnpack(videoPath, AssetKind.Video, "video").Allowed);
            }
            finally
            {
                if (Directory.Exists(tempDir))
                {
                    Directory.Delete(tempDir, recursive: true);
                }
            }
        }
    }
}
