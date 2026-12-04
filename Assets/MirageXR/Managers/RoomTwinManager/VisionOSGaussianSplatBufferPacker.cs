using System;
using Gsplat;
using UnityEngine;

namespace MirageXR
{
    /// <summary>
    /// Packed flat float buffer ready for upload into Apple RealityKit's
    /// <c>GaussianSplatResource</c> (visionOS 27.0+).
    /// </summary>
    public readonly struct PackedRealityKitSplatData
    {
        /// <summary>Number of Gaussian splats in <see cref="InterleavedFloats"/>.</summary>
        public int Count { get; }

        /// <summary>Clamped spherical-harmonic degree in range [0, 3].</summary>
        public int ShDegree { get; }

        /// <summary>Number of floats per splat record.</summary>
        public int FloatsPerSplat { get; }

        /// <summary>
        /// Tightly interleaved splat records in RealityKit's right-handed RUB space:
        /// <c>[pos.xyz (3), scale.xyz (3), rot.wxyz (4), opacity (1), sh_channel_major (3 * (shDegree+1)^2)]</c>.
        /// </summary>
        public float[] InterleavedFloats { get; }

        public PackedRealityKitSplatData(int count, int shDegree, int floatsPerSplat, float[] interleavedFloats)
        {
            Count = count;
            ShDegree = shDegree;
            FloatsPerSplat = floatsPerSplat;
            InterleavedFloats = interleavedFloats;
        }
    }

    /// <summary>
    /// Converts <see cref="GsplatDecodedData"/> from Unity's left-handed RUF frame into
    /// RealityKit's right-handed RUB frame and packs per-splat attributes into the interleaved
    /// float layout expected by <c>VisionOSGaussianSplatBridge.swift</c>.
    /// </summary>
    public static class VisionOSGaussianSplatBufferPacker
    {
        public const int MaxRealityKitShDegree = 3;
        public const int HeaderFloatsPerSplat = 11; // pos(3) + scale(3) + rot(4) + opacity(1)

        public static PackedRealityKitSplatData Pack(GsplatDecodedData decoded)
        {
            if (decoded == null)
            {
                throw new ArgumentNullException(nameof(decoded));
            }

            int count = decoded.Count;
            int shDegree = Math.Min((int)decoded.SHBands, MaxRealityKitShDegree);
            int coeffsPerChannel = (shDegree + 1) * (shDegree + 1); // 1, 4, 9, or 16
            int restCoeffsPerChannel = coeffsPerChannel - 1;        // 0, 3, 8, or 15
            int srcRestCoeffs = GsplatUtils.SHBandsToCoefficientCount(decoded.SHBands);
            int shFloatsPerSplat = coeffsPerChannel * 3;
            int floatsPerSplat = HeaderFloatsPerSplat + shFloatsPerSplat;

            var buffer = new float[checked(count * floatsPerSplat)];
            float[] shZSigns = BuildShZFlipSigns(shDegree);

            for (int i = 0; i < count; i++)
            {
                int dst = i * floatsPerSplat;

                // Position: Unity RUF -> RealityKit RUB (flip Z).
                Vector3 pos = decoded.Positions[i];
                buffer[dst + 0] = pos.x;
                buffer[dst + 1] = pos.y;
                buffer[dst + 2] = -pos.z;

                // Scale: linear scales (RealityKit uses scaleActivation = .identity).
                Vector3 scale = decoded.Scales[i];
                buffer[dst + 3] = scale.x;
                buffer[dst + 4] = scale.y;
                buffer[dst + 5] = scale.z;

                // Rotation: GsplatDecodedData stores normalized (w, x, y, z) in Unity RUF;
                // RealityKit expects scalar-first (w, x, y, z) in RUB. Z-reflection flips qx and qy.
                Vector4 rot = decoded.Rotations[i];
                buffer[dst + 6] = rot.x;   // w
                buffer[dst + 7] = -rot.y;  // x
                buffer[dst + 8] = -rot.z;  // y
                buffer[dst + 9] = rot.w;   // z

                // Opacity: linear activated alpha in [0, 1] (RealityKit uses opacityActivation = .identity).
                Vector4 dcAndAlpha = decoded.Colors[i];
                buffer[dst + 10] = dcAndAlpha.w;

                // Spherical Harmonics: channel-major [R_0..R_{n-1}, G_0..G_{n-1}, B_0..B_{n-1}].
                int shBase = dst + HeaderFloatsPerSplat;
                int rBase = shBase;
                int gBase = shBase + coeffsPerChannel;
                int bBase = shBase + coeffsPerChannel * 2;

                // Degree-0 DC term.
                buffer[rBase] = dcAndAlpha.x;
                buffer[gBase] = dcAndAlpha.y;
                buffer[bBase] = dcAndAlpha.z;

                // Higher-order SH terms (degree 1..shDegree) with RUF -> RUB Z-flip parity.
                if (restCoeffsPerChannel > 0 && decoded.SHs != null)
                {
                    int srcShOffset = i * srcRestCoeffs;
                    for (int c = 0; c < restCoeffsPerChannel; c++)
                    {
                        float sign = shZSigns[c];
                        Vector3 coeff = decoded.SHs[srcShOffset + c];
                        buffer[rBase + 1 + c] = coeff.x * sign;
                        buffer[gBase + 1 + c] = coeff.y * sign;
                        buffer[bBase + 1 + c] = coeff.z * sign;
                    }
                }
            }

            return new PackedRealityKitSplatData(count, shDegree, floatsPerSplat, buffer);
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
                    // Under Z-flip (RUF <-> RUB), real SH coefficient sign is (-1)^k.
                    signs[idx++] = (k & 1) == 1 ? -1f : 1f;
                }
            }

            return signs;
        }
    }
}
