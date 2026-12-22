using LearningExperienceEngine.DataModel;
using UnityEngine;

namespace MirageXR
{
    /// <summary>
    /// Computes exact perspective-aligned world-to-step local placement for captured images and videos
    /// at a target image-plane distance using the camera pose and vertical field of view.
    /// </summary>
    public static class PerspectivePlacementUtility
    {
        public const float DefaultPlaneDistance = 1.0f;
        public const float ContentDepthScale = 0.05f;
        private const float MinPlaneDistance = 0.2f;
        private const float MinAspectRatio = 0.1f;
        private const float MaxAspectRatio = 10f;
        private const float FallbackVerticalFov = 60f;
        private const float MinScaleEpsilon = 1e-5f;

        public readonly struct CapturePose
        {
            public readonly Vector3 WorldPosition;
            public readonly Quaternion WorldRotation;
            public readonly float VerticalFovDegrees;
            public readonly bool IsValid;

            public CapturePose(Vector3 worldPosition, Quaternion worldRotation, float verticalFovDegrees, bool isValid = true)
            {
                WorldPosition = worldPosition;
                WorldRotation = worldRotation;
                VerticalFovDegrees = verticalFovDegrees > 1f ? verticalFovDegrees : FallbackVerticalFov;
                IsValid = isValid;
            }

            public static CapturePose FromCamera(Camera cam)
            {
                if (cam == null)
                {
                    return default;
                }

                return new CapturePose(
                    cam.transform.position,
                    cam.transform.rotation,
                    cam.fieldOfView > 1f ? cam.fieldOfView : FallbackVerticalFov,
                    isValid: true);
            }
        }

        /// <summary>
        /// Computes a <see cref="Location"/> in <paramref name="stepTransform"/> local space so that a unit
        /// quad/sprite scaled to this location subtends the exact capture camera frustum at <paramref name="planeDistance"/>.
        /// </summary>
        public static Location ComputeLocalLocation(
            CapturePose pose,
            float aspectRatio,
            Transform stepTransform,
            float planeDistance = DefaultPlaneDistance)
        {
            var clampedAspect = Mathf.Clamp(aspectRatio, MinAspectRatio, MaxAspectRatio);
            var clampedDistance = Mathf.Max(MinPlaneDistance, planeDistance);
            var vFov = pose.VerticalFovDegrees > 1f ? pose.VerticalFovDegrees : FallbackVerticalFov;

            var worldForward = pose.WorldRotation * Vector3.forward;
            var worldPos = pose.WorldPosition + worldForward * clampedDistance;
            var worldRot = pose.WorldRotation;

            var height = 2f * clampedDistance * Mathf.Tan(vFov * 0.5f * Mathf.Deg2Rad);
            var width = height * clampedAspect;
            var worldScale = new Vector3(width, height, ContentDepthScale);

            if (stepTransform == null)
            {
                return new Location
                {
                    Position = worldPos,
                    Rotation = worldRot.eulerAngles,
                    Scale = worldScale
                };
            }

            var localPos = stepTransform.InverseTransformPoint(worldPos);
            var localRot = (Quaternion.Inverse(stepTransform.rotation) * worldRot).eulerAngles;
            var parentScale = stepTransform.lossyScale;

            var sx = Mathf.Abs(parentScale.x) > MinScaleEpsilon ? Mathf.Abs(parentScale.x) : 1f;
            var sy = Mathf.Abs(parentScale.y) > MinScaleEpsilon ? Mathf.Abs(parentScale.y) : 1f;
            var sz = Mathf.Abs(parentScale.z) > MinScaleEpsilon ? Mathf.Abs(parentScale.z) : 1f;

            var localScale = new Vector3(worldScale.x / sx, worldScale.y / sy, worldScale.z / sz);

            return new Location
            {
                Position = localPos,
                Rotation = localRot,
                Scale = localScale
            };
        }

        public static Transform GetActiveStepTransform()
        {
            return RootObject.Instance?.ViewManager?.ActivityView?.StepView?.transform;
        }
    }
}
