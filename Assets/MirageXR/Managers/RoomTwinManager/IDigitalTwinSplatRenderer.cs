using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace MirageXR
{
    /// <summary>
    /// Platform abstraction for loading, displaying, and releasing a Gaussian Splat (.spz)
    /// Digital Twin attached to a Unity parent GameObject.
    /// </summary>
    public interface IDigitalTwinSplatRenderer
    {
        /// <summary>
        /// Decodes and attaches a Gaussian Splat (.spz) payload under <paramref name="parent"/>.
        /// </summary>
        UniTask<bool> LoadSpzAsync(
            byte[] spzBytes,
            GameObject parent,
            string label = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Streams, decodes, and attaches a Gaussian Splat (.spz) file directly from disk under
        /// <paramref name="parent"/> without buffering the entire file in a managed byte array.
        /// </summary>
        UniTask<bool> LoadSpzFileAsync(
            string filePath,
            GameObject parent,
            string label = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Updates visibility of the loaded Gaussian Splat.
        /// </summary>
        void SetVisible(bool visible);

        /// <summary>
        /// Releases all GPU, Unity asset, and native resources owned by this renderer.
        /// </summary>
        void Unload();
    }
}
