using System.Collections.Generic;
using UnityEngine;

namespace MirageXR.View
{
    /// <summary>
    /// Phase 2 radial exploded-view controller (#1286) for multi-mesh glTF models.
    /// </summary>
    public class ModelExplodedViewController : MonoBehaviour
    {
        private readonly List<(Transform Part, Vector3 RestLocalPos, Vector3 ExplodeDirection)> _parts = new();
        private float _amount;
        private float _maxDistance = 0.5f;

        public float Amount => _amount;

        public static Vector3 ComputeRadialDirection(Vector3 partCenter, Vector3 boundsCenter)
        {
            var delta = partCenter - boundsCenter;
            return delta.sqrMagnitude > 0.00001f ? delta.normalized : Vector3.up;
        }

        public void Initialize(GameObject modelRoot, float maxDistance = 0.5f)
        {
            _parts.Clear();
            _maxDistance = Mathf.Max(0.05f, maxDistance);
            if (modelRoot == null) return;

            var renderers = modelRoot.GetComponentsInChildren<MeshRenderer>(true);
            if (renderers.Length == 0) return;

            var combined = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++)
            {
                combined.Encapsulate(renderers[i].bounds);
            }

            foreach (var r in renderers)
            {
                if (r == null) continue;
                var dir = ComputeRadialDirection(r.bounds.center, combined.center);
                _parts.Add((r.transform, r.transform.localPosition, dir));
            }
        }

        public void SetExplosionAmount(float normalizedAmount)
        {
            _amount = Mathf.Clamp01(normalizedAmount);
            foreach (var (part, restLocalPos, dir) in _parts)
            {
                if (part == null) continue;
                part.localPosition = restLocalPos + dir * (_amount * _maxDistance);
            }
        }
    }
}
