using System;
using UnityEngine;

namespace MirageXR
{
    public class MediaContainerVisibilityHook : MonoBehaviour
    {
        public event Action OnBecameVisible;

        public static MediaContainerVisibilityHook Attach(GameObject target)
        {
            if (target == null)
            {
                return null;
            }

            var hook = target.GetComponent<MediaContainerVisibilityHook>();
            if (hook == null)
            {
                hook = target.AddComponent<MediaContainerVisibilityHook>();
            }
            return hook;
        }

        private void OnEnable()
        {
            OnBecameVisible?.Invoke();
        }
    }
}
