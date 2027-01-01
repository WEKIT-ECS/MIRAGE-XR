using UnityEngine;

namespace MirageXR.View
{
    /// <summary>
    /// Phase 2 dissection clipping plane helper (#1049) driving a URP `_ClipPlane` shader property.
    /// </summary>
    public class ModelClippingPlaneController : MonoBehaviour
    {
        private static readonly int ClipPlanePropertyId = Shader.PropertyToID("_ClipPlane");

        [SerializeField] private bool _enabled;
        [SerializeField] private Vector3 _localPlaneNormal = Vector3.up;
        [SerializeField] private float _normalizedOffset = 0.5f;

        private Renderer[] _renderers;

        public void Initialize(GameObject modelRoot)
        {
            _renderers = modelRoot != null ? modelRoot.GetComponentsInChildren<Renderer>(true) : System.Array.Empty<Renderer>();
            ApplyPlane();
        }

        public void SetClipping(bool enabled, float normalizedOffset, Vector3 localNormal)
        {
            _enabled = enabled;
            _normalizedOffset = Mathf.Clamp01(normalizedOffset);
            _localPlaneNormal = localNormal.sqrMagnitude > 0.0001f ? localNormal.normalized : Vector3.up;
            ApplyPlane();
        }

        private void ApplyPlane()
        {
            if (_renderers == null) return;
            Vector4 planeVec = Vector4.zero;
            if (_enabled)
            {
                Vector3 worldNormal = transform.TransformDirection(_localPlaneNormal).normalized;
                Vector3 pointOnPlane = transform.position + worldNormal * Mathf.Lerp(-0.5f, 0.5f, _normalizedOffset);
                float d = -Vector3.Dot(worldNormal, pointOnPlane);
                planeVec = new Vector4(worldNormal.x, worldNormal.y, worldNormal.z, d);
            }

            foreach (var r in _renderers)
            {
                if (r == null || r.materials == null) continue;
                foreach (var m in r.materials)
                {
                    if (m != null && m.HasProperty(ClipPlanePropertyId))
                    {
                        m.SetVector(ClipPlanePropertyId, planeVec);
                    }
                }
            }
        }
    }
}
