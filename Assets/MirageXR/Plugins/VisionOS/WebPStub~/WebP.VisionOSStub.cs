using System;

namespace WebP
{
    /// <summary>
    /// Minimal compile-time stub matching <c>com.netpyoung.webp</c> for visionOS builds.
    /// <c>com.netpyoung.webp</c> excludes VisionOS in its asmdef and has no visionOS libwebp
    /// binary, whereas <c>com.arloopa.unitysplats</c> unconditionally imports <c>WebP</c> in
    /// <c>PlayCanvasSogReader</c> (for .sog files). MIRAGE-XR uses .spz Digital Twins on visionOS
    /// and never invokes SOG WebP decoding there.
    /// </summary>
    public enum Error
    {
        Success = 0,
        InvalidHeader = 20,
        DecodingError = 30,
    }

    public static class Texture2DExt
    {
        public delegate void ScalingFunction(ref int width, ref int height);

        public static void GetWebPDimensions(byte[] lData, out int lWidth, out int lHeight)
        {
            lWidth = 0;
            lHeight = 0;
            throw new PlatformNotSupportedException(
                "SOG WebP decoding is not supported on visionOS; use .spz Gaussian Splats.");
        }

        public static byte[] LoadRGBAFromWebP(
            byte[] lData,
            ref int lWidth,
            ref int lHeight,
            bool lMipmaps,
            out Error lError,
            ScalingFunction scalingFunction = null)
        {
            lError = Error.DecodingError;
            throw new PlatformNotSupportedException(
                "SOG WebP decoding is not supported on visionOS; use .spz Gaussian Splats.");
        }
    }
}
