using System;
using System.IO;
using System.IO.Compression;

namespace MirageXR
{
    /// <summary>
    /// Supported binary container formats for Digital Twin room models.
    /// </summary>
    public enum DigitalTwinFormat
    {
        Unknown = 0,
        Glb = 1,
        Spz = 2
    }

    /// <summary>
    /// Identifies whether a Digital Twin payload is a binary glTF (.glb) or a Niantic SPZ
    /// Gaussian Splat (.spz) by inspecting magic bytes (with optional path/URL fallback).
    /// </summary>
    public static class DigitalTwinFormatDetector
    {
        private const byte GzipByte0 = 0x1F;
        private const byte GzipByte1 = 0x8B;

        private const byte GlbByte0 = (byte)'g';
        private const byte GlbByte1 = (byte)'l';
        private const byte GlbByte2 = (byte)'T';
        private const byte GlbByte3 = (byte)'F';

        // SPZ uncompressed header magic: 0x5053474E little-endian ("NGSP").
        private const byte SpzByte0 = (byte)'N';
        private const byte SpzByte1 = (byte)'G';
        private const byte SpzByte2 = (byte)'S';
        private const byte SpzByte3 = (byte)'P';

        /// <summary>
        /// Detects the Digital Twin format from raw file bytes via magic-byte inspection.
        /// Supports binary glTF ("glTF"), uncompressed SPZ ("NGSP"), and gzip-compressed SPZ.
        /// </summary>
        public static DigitalTwinFormat DetectFromBytes(byte[] data)
        {
            if (data == null || data.Length < 4)
            {
                return DigitalTwinFormat.Unknown;
            }

            using var stream = new MemoryStream(data, writable: false);
            return DetectFromStream(stream);
        }

        /// <summary>
        /// Detects the Digital Twin format from a readable stream. Restores the stream position
        /// when <see cref="Stream.CanSeek"/> is true.
        /// </summary>
        public static DigitalTwinFormat DetectFromStream(Stream stream)
        {
            if (stream == null || !stream.CanRead)
            {
                return DigitalTwinFormat.Unknown;
            }

            long originalPosition = stream.CanSeek ? stream.Position : 0;
            try
            {
                var header = new byte[4];
                int read = ReadExactlyUpTo(stream, header, 4);
                if (read < 2)
                {
                    return DigitalTwinFormat.Unknown;
                }

                if (read == 4 && IsGlbMagic(header))
                {
                    return DigitalTwinFormat.Glb;
                }

                if (read == 4 && IsSpzMagic(header))
                {
                    return DigitalTwinFormat.Spz;
                }

                if (header[0] == GzipByte0 && header[1] == GzipByte1)
                {
                    if (!stream.CanSeek)
                    {
                        return DigitalTwinFormat.Unknown;
                    }

                    stream.Position = originalPosition;
                    return DetectInsideGzip(stream);
                }

                return DigitalTwinFormat.Unknown;
            }
            finally
            {
                if (stream.CanSeek)
                {
                    stream.Position = originalPosition;
                }
            }
        }

        /// <summary>
        /// Detects the Digital Twin format of a file on disk using magic-byte inspection,
        /// falling back to the file extension if magic bytes are inconclusive.
        /// </summary>
        public static DigitalTwinFormat DetectFromFile(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
            {
                return DigitalTwinFormat.Unknown;
            }

            try
            {
                using var stream = File.OpenRead(filePath);
                var detected = DetectFromStream(stream);
                if (detected != DigitalTwinFormat.Unknown)
                {
                    return detected;
                }
            }
            catch (IOException)
            {
                // Fall back to extension inspection below.
            }
            catch (UnauthorizedAccessException)
            {
                // Fall back to extension inspection below.
            }

            return DetectFromPathOrUrl(filePath);
        }

        /// <summary>
        /// Detects the Digital Twin format from a file path or URL extension (stripping query
        /// strings and fragments).
        /// </summary>
        public static DigitalTwinFormat DetectFromPathOrUrl(string pathOrUrl)
        {
            if (string.IsNullOrWhiteSpace(pathOrUrl))
            {
                return DigitalTwinFormat.Unknown;
            }

            string cleanPath = StripQueryAndFragment(pathOrUrl);
            string ext = Path.GetExtension(cleanPath);
            if (string.IsNullOrEmpty(ext))
            {
                return DigitalTwinFormat.Unknown;
            }

            if (ext.Equals(".spz", StringComparison.OrdinalIgnoreCase))
            {
                return DigitalTwinFormat.Spz;
            }

            if (ext.Equals(".glb", StringComparison.OrdinalIgnoreCase) ||
                ext.Equals(".gltf", StringComparison.OrdinalIgnoreCase))
            {
                return DigitalTwinFormat.Glb;
            }

            return DigitalTwinFormat.Unknown;
        }

        /// <summary>
        /// Returns true if <paramref name="path"/> ends with a supported Digital Twin file
        /// extension (.glb, .gltf, or .spz).
        /// </summary>
        public static bool IsSupportedLocalFilePath(string path)
        {
            return DetectFromPathOrUrl(path) != DigitalTwinFormat.Unknown;
        }

        private static DigitalTwinFormat DetectInsideGzip(Stream stream)
        {
            try
            {
                using var gzip = new GZipStream(stream, CompressionMode.Decompress, leaveOpen: true);
                var innerHeader = new byte[4];
                int read = ReadExactlyUpTo(gzip, innerHeader, 4);
                return read == 4 && IsSpzMagic(innerHeader)
                    ? DigitalTwinFormat.Spz
                    : DigitalTwinFormat.Unknown;
            }
            catch (InvalidDataException)
            {
                return DigitalTwinFormat.Unknown;
            }
            catch (IOException)
            {
                return DigitalTwinFormat.Unknown;
            }
        }

        private static int ReadExactlyUpTo(Stream stream, byte[] buffer, int count)
        {
            int total = 0;
            while (total < count)
            {
                int n = stream.Read(buffer, total, count - total);
                if (n <= 0)
                {
                    break;
                }
                total += n;
            }
            return total;
        }

        private static bool IsGlbMagic(byte[] header)
        {
            return header[0] == GlbByte0 &&
                   header[1] == GlbByte1 &&
                   header[2] == GlbByte2 &&
                   header[3] == GlbByte3;
        }

        private static bool IsSpzMagic(byte[] header)
        {
            return header[0] == SpzByte0 &&
                   header[1] == SpzByte1 &&
                   header[2] == SpzByte2 &&
                   header[3] == SpzByte3;
        }

        private static string StripQueryAndFragment(string input)
        {
            int queryIndex = input.IndexOf('?');
            int fragmentIndex = input.IndexOf('#');
            int cut = -1;
            if (queryIndex >= 0 && fragmentIndex >= 0)
            {
                cut = Math.Min(queryIndex, fragmentIndex);
            }
            else if (queryIndex >= 0)
            {
                cut = queryIndex;
            }
            else if (fragmentIndex >= 0)
            {
                cut = fragmentIndex;
            }

            return cut >= 0 ? input.Substring(0, cut) : input;
        }
    }
}
