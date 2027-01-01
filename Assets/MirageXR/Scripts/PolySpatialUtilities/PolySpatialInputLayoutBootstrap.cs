#if !UNITY_EDITOR && (UNITY_VISIONOS || (POLYSPATIAL_SDK_AVAILABLE && VISION_OS))
using Unity.PolySpatial.InputDevices;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.Scripting;

namespace MirageXR
{
    /// <summary>
    /// Ensures PolySpatial's <see cref="SpatialPointerControl"/> and <see cref="SpatialPointerDevice"/>
    /// InputSystem layouts are registered at <see cref="RuntimeInitializeLoadType.SubsystemRegistration"/>
    /// before PolySpatialCore installs its <c>BeforeSplashScreen</c> <c>PolySpatialPostEarlyUpdate</c> loop.
    /// Works around a PolySpatial 3.3.1 startup race where <c>PolySpatialInputDeviceInitialization</c> runs
    /// at <c>BeforeSceneLoad</c> and <c>Lazy&lt;SpatialPointerEventListener&gt;</c> permanently caches the
    /// resulting <c>LayoutNotFoundException</c>.
    /// </summary>
    [Preserve]
    internal static class PolySpatialInputLayoutBootstrap
    {
        [Preserve]
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void RegisterSpatialPointerLayoutsEarly()
        {
            InputSystem.RegisterLayout<SpatialPointerControl>(name: SpatialPointerState.LayoutName);
            InputSystem.RegisterLayout<SpatialPointerDevice>();
        }
    }
}
#endif
