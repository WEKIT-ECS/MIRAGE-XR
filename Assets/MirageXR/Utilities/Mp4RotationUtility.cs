using System;
using System.IO;
using UnityEngine;

namespace MirageXR
{
    /// <summary>
    /// Reads ISO BMFF / QuickTime (<c>moov &gt; trak &gt; tkhd</c>) display matrix metadata
    /// to determine the clockwise rotation (0, 90, 180, or 270 degrees) of the first video track.
    /// Works across all platforms including Editor, iOS, Android, and visionOS.
    /// </summary>
    public static class Mp4RotationUtility
    {
        /// <summary>
        /// Returns 0, 90, 180, or 270 degrees clockwise for the first video track in <paramref name="filePath"/>,
        /// or -1 if the file does not exist or rotation metadata could not be parsed.
        /// </summary>
        public static int GetVideoRotationDegrees(string filePath)
        {
            if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath))
            {
                return -1;
            }

            try
            {
                using var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read);
                return GetVideoRotationDegrees(stream);
            }
            catch
            {
                return -1;
            }
        }

        /// <summary>
        /// Returns 0, 90, 180, or 270 degrees clockwise for the first video track in <paramref name="stream"/>,
        /// or -1 if rotation metadata could not be parsed.
        /// </summary>
        public static int GetVideoRotationDegrees(Stream stream)
        {
            if (stream == null || !stream.CanRead || !stream.CanSeek)
            {
                return -1;
            }

            try
            {
                long end = stream.Length;
                long pos = 0;
                while (TryReadBoxHeader(stream, pos, end, out var type, out var payloadStart, out var boxEnd))
                {
                    if (type == "moov")
                    {
                        return ParseMoov(stream, payloadStart, boxEnd);
                    }

                    pos = boxEnd;
                }
            }
            catch
            {
                return -1;
            }

            return -1;
        }

        private static int ParseMoov(Stream stream, long start, long end)
        {
            long pos = start;
            while (TryReadBoxHeader(stream, pos, end, out var type, out var payloadStart, out var boxEnd))
            {
                if (type == "trak")
                {
                    var rotation = ParseTrak(stream, payloadStart, boxEnd);
                    if (rotation >= 0)
                    {
                        return rotation;
                    }
                }

                pos = boxEnd;
            }

            return -1;
        }

        private static int ParseTrak(Stream stream, long start, long end)
        {
            bool isVideoTrack = false;
            int tkhdRotation = -1;

            long pos = start;
            while (TryReadBoxHeader(stream, pos, end, out var type, out var payloadStart, out var boxEnd))
            {
                if (type == "tkhd")
                {
                    tkhdRotation = ParseTkhdRotation(stream, payloadStart, boxEnd);
                }
                else if (type == "mdia")
                {
                    if (IsVideoMdia(stream, payloadStart, boxEnd))
                    {
                        isVideoTrack = true;
                    }
                }

                pos = boxEnd;
            }

            return isVideoTrack ? tkhdRotation : -1;
        }

        private static bool IsVideoMdia(Stream stream, long start, long end)
        {
            long pos = start;
            while (TryReadBoxHeader(stream, pos, end, out var type, out var payloadStart, out var boxEnd))
            {
                if (type == "hdlr" && boxEnd - payloadStart >= 12)
                {
                    stream.Seek(payloadStart + 8, SeekOrigin.Begin);
                    var handlerType = ReadFourCc(stream);
                    return handlerType == "vide";
                }

                pos = boxEnd;
            }

            return false;
        }

        private static int ParseTkhdRotation(Stream stream, long payloadStart, long boxEnd)
        {
            if (boxEnd - payloadStart < 4)
            {
                return -1;
            }

            stream.Seek(payloadStart, SeekOrigin.Begin);
            int version = stream.ReadByte();
            // FullBox: 1 byte version + 3 bytes flags
            // v0: creation(4) + mod(4) + trackId(4) + reserved(4) + duration(4) + reserved(8) + layer(2) + altGroup(2) + volume(2) + reserved(2) = 36 bytes -> matrix at +40
            // v1: creation(8) + mod(8) + trackId(4) + reserved(4) + duration(8) + reserved(8) + layer(2) + altGroup(2) + volume(2) + reserved(2) = 48 bytes -> matrix at +52
            long matrixOffset = version == 1 ? payloadStart + 52 : payloadStart + 40;
            if (matrixOffset + 8 > boxEnd)
            {
                return -1;
            }

            stream.Seek(matrixOffset, SeekOrigin.Begin);
            double a = ReadInt32BigEndian(stream) / 65536.0;
            double b = ReadInt32BigEndian(stream) / 65536.0;

            int rawDegrees = Mathf.RoundToInt((float)(Math.Atan2(b, a) * (180.0 / Math.PI)));
            int normalized = ((rawDegrees % 360) + 360) % 360;
            return (((normalized + 45) / 90) * 90) % 360;
        }

        private static bool TryReadBoxHeader(Stream stream, long pos, long limit, out string type, out long payloadStart, out long boxEnd)
        {
            type = null;
            payloadStart = 0;
            boxEnd = 0;

            if (pos + 8 > limit)
            {
                return false;
            }

            stream.Seek(pos, SeekOrigin.Begin);
            ulong size = ReadUInt32BigEndian(stream);
            type = ReadFourCc(stream);
            long headerSize = 8;

            if (size == 1)
            {
                if (pos + 16 > limit)
                {
                    return false;
                }

                size = ReadUInt64BigEndian(stream);
                headerSize = 16;
            }
            else if (size == 0)
            {
                size = (ulong)(limit - pos);
            }

            if (size < (ulong)headerSize)
            {
                return false;
            }

            payloadStart = pos + headerSize;
            long computedEnd = pos + (long)Math.Min(size, (ulong)(limit - pos));
            if (computedEnd < payloadStart)
            {
                return false;
            }

            boxEnd = computedEnd;
            return true;
        }

        private static string ReadFourCc(Stream stream)
        {
            var bytes = new byte[4];
            if (stream.Read(bytes, 0, 4) != 4)
            {
                return string.Empty;
            }

            return new string(new[] { (char)bytes[0], (char)bytes[1], (char)bytes[2], (char)bytes[3] });
        }

        private static uint ReadUInt32BigEndian(Stream stream)
        {
            var bytes = new byte[4];
            if (stream.Read(bytes, 0, 4) != 4)
            {
                throw new EndOfStreamException();
            }

            return ((uint)bytes[0] << 24) | ((uint)bytes[1] << 16) | ((uint)bytes[2] << 8) | bytes[3];
        }

        private static int ReadInt32BigEndian(Stream stream)
        {
            return unchecked((int)ReadUInt32BigEndian(stream));
        }

        private static ulong ReadUInt64BigEndian(Stream stream)
        {
            ulong hi = ReadUInt32BigEndian(stream);
            ulong lo = ReadUInt32BigEndian(stream);
            return (hi << 32) | lo;
        }
    }
}
