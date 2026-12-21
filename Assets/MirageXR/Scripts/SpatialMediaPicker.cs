using System;
using System.IO;
using UnityEngine;
#if UNITY_VISIONOS && !UNITY_EDITOR
using System.Runtime.InteropServices;
using AOT;
using Cysharp.Threading.Tasks;
#endif

namespace MirageXR
{
    /// <summary>
    /// Cross-platform media picker that supports VisionOS natively via PhotosUI / UIDocumentPicker,
    /// Unity Editor via EditorUtility file panels, and iOS/Android via NativeGallery / NativeFilePicker.
    /// </summary>
    public static class SpatialMediaPicker
    {
#if UNITY_VISIONOS && !UNITY_EDITOR
        private delegate void NativePickCallback(IntPtr pathPtr);

        [DllImport("__Internal")]
        private static extern void VisionOS_PickImage(NativePickCallback callback);

        [DllImport("__Internal")]
        private static extern void VisionOS_PickVideo(NativePickCallback callback);

        [DllImport("__Internal")]
        private static extern void VisionOS_PickAudio(NativePickCallback callback);

        private static Action<string> _pendingCallback;

        [MonoPInvokeCallback(typeof(NativePickCallback))]
        private static void OnNativeMediaPicked(IntPtr pathPtr)
        {
            var path = pathPtr != IntPtr.Zero ? Marshal.PtrToStringUTF8(pathPtr) : null;
            UniTask.Post(() =>
            {
                var cb = _pendingCallback;
                _pendingCallback = null;
                cb?.Invoke(string.IsNullOrEmpty(path) ? null : path);
            });
        }
#endif

        public static void PickImage(Action<string> callback)
        {
#if UNITY_VISIONOS && !UNITY_EDITOR
            _pendingCallback = callback;
            VisionOS_PickImage(OnNativeMediaPicked);
#elif UNITY_EDITOR
            var path = UnityEditor.EditorUtility.OpenFilePanelWithFilters(
                "Select Image",
                "",
                new[] { "Image files", "png,jpg,jpeg", "All files", "*" });
            callback?.Invoke(string.IsNullOrEmpty(path) ? null : path);
#else
            NativeGallery.GetImageFromGallery(path => callback?.Invoke(string.IsNullOrEmpty(path) ? null : path));
#endif
        }

        public static void PickVideo(Action<string> callback)
        {
#if UNITY_VISIONOS && !UNITY_EDITOR
            _pendingCallback = callback;
            VisionOS_PickVideo(OnNativeMediaPicked);
#elif UNITY_EDITOR
            var path = UnityEditor.EditorUtility.OpenFilePanelWithFilters(
                "Select Video",
                "",
                new[] { "Video files", "mp4,mov,avi", "All files", "*" });
            callback?.Invoke(string.IsNullOrEmpty(path) ? null : path);
#else
            NativeGallery.GetVideoFromGallery(path => callback?.Invoke(string.IsNullOrEmpty(path) ? null : path));
#endif
        }

        public static void PickAudio(Action<string> callback)
        {
#if UNITY_VISIONOS && !UNITY_EDITOR
            _pendingCallback = callback;
            VisionOS_PickAudio(OnNativeMediaPicked);
#elif UNITY_EDITOR
            var path = UnityEditor.EditorUtility.OpenFilePanelWithFilters(
                "Select Audio",
                "",
                new[] { "Audio files", "wav,mp3", "All files", "*" });
            callback?.Invoke(string.IsNullOrEmpty(path) ? null : path);
#else
            if (NativeFilePicker.IsFilePickerBusy())
            {
                callback?.Invoke(null);
                return;
            }

            var audioTypes = new[]
            {
                NativeFilePicker.ConvertExtensionToFileType("wav"),
                NativeFilePicker.ConvertExtensionToFileType("mp3")
            };
            NativeFilePicker.PickFile(path => callback?.Invoke(string.IsNullOrEmpty(path) ? null : path), audioTypes);
#endif
        }

        public static Texture2D LoadImageTexture(string path, int maxSize = 1024)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                return null;
            }

#if !UNITY_EDITOR && (UNITY_ANDROID || UNITY_IOS)
            return NativeGallery.LoadImageAtPath(path, maxSize, false);
#else
            try
            {
                var bytes = File.ReadAllBytes(path);
                var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (!tex.LoadImage(bytes, markNonReadable: false))
                {
                    UnityEngine.Object.Destroy(tex);
                    return null;
                }

                if (maxSize > 0 && (tex.width > maxSize || tex.height > maxSize))
                {
                    var scale = maxSize / (float)Mathf.Max(tex.width, tex.height);
                    var targetW = Mathf.Max(1, Mathf.RoundToInt(tex.width * scale));
                    var targetH = Mathf.Max(1, Mathf.RoundToInt(tex.height * scale));
                    var rt = RenderTexture.GetTemporary(targetW, targetH, 0, RenderTextureFormat.ARGB32);
                    var prevActive = RenderTexture.active;
                    Graphics.Blit(tex, rt);
                    RenderTexture.active = rt;
                    var resized = new Texture2D(targetW, targetH, TextureFormat.RGBA32, false);
                    resized.ReadPixels(new Rect(0, 0, targetW, targetH), 0, 0);
                    resized.Apply(false);
                    RenderTexture.active = prevActive;
                    RenderTexture.ReleaseTemporary(rt);
                    UnityEngine.Object.Destroy(tex);
                    return resized;
                }

                return tex;
            }
            catch (Exception ex)
            {
                Debug.LogError($"[SpatialMediaPicker] Failed loading image at {path}: {ex.Message}");
                return null;
            }
#endif
        }
    }
}
