using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Cysharp.Threading.Tasks;
using LearningExperienceEngine.NewDataModel;
using UnityEngine;
using UnityEngine.Networking;

namespace MirageXR.FileCache
{
    /// <summary>
    /// Loads images from a <see cref="CachedFileProvider"/> into textures. Decoding is done by
    /// <see cref="UnityWebRequestTexture"/> off the main thread. Textures stay readable: non-readable ones showed up
    /// as pink boxes in device builds (Android, iOS, visionOS), while the Editor was unaffected.
    /// </summary>
    public static class CachedTextureLoader
    {
        /// <summary>
        /// Returns a new texture owned by the caller (destroy it when it is no longer shown), or <c>null</c>.
        /// </summary>
        public static Task<Texture2D> LoadAsync(CachedFileProvider provider, CacheRequest request, CancellationToken cancellationToken = default)
        {
            if (provider == null)
            {
                throw new ArgumentNullException(nameof(provider));
            }

            return provider.LoadAsync(request, LoadTextureFileAsync, cancellationToken);
        }

        private static async Task<Texture2D> LoadTextureFileAsync(string path, CancellationToken cancellationToken)
        {
            var memCheck = AssetMemoryGuard.Instance.CheckFileBeforeUnpack(path, AssetKind.Image, Path.GetFileName(path));
            if (!memCheck.Allowed)
            {
                AssetMemoryGuard.NotifyBlocked(memCheck, showUserDialog: false);
                throw new AssetMemoryBlockedException(memCheck.UserMessage);
            }

            using var webRequest = UnityWebRequestTexture.GetTexture(new Uri(path).AbsoluteUri, nonReadable: false);
            try
            {
                await webRequest.SendWebRequest().WithCancellation(cancellationToken);
            }
            catch (UnityWebRequestException)
            {
                // evaluated below
            }

            if (webRequest.result != UnityWebRequest.Result.Success)
            {
                Debug.LogWarning($"[CachedTextureLoader] could not decode '{path}': {webRequest.error}");
                return null;
            }

            var texture = DownloadHandlerTexture.GetContent(webRequest);
            if (texture != null && cancellationToken.IsCancellationRequested)
            {
                UnityEngine.Object.Destroy(texture);
                cancellationToken.ThrowIfCancellationRequested();
            }

            return texture;
        }
    }
}
