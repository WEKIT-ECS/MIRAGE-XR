#if UNITY_EDITOR
using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Threading;
using Cysharp.Threading.Tasks;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
#if UNITY_VISIONOS
using Unity.PolySpatial;
#endif

namespace MirageXR
{
    /// <summary>
    /// Unity Editor webcam video recorder used by <see cref="NativeCameraController.StartRecordingVideo"/>
    /// so Mobile and Spatial video editors record real .mp4 clips from the default webcam (plus optional mic audio)
    /// via ffmpeg instead of always opening a file picker. Falls back to a file picker when no webcam or ffmpeg is available.
    /// </summary>
    public class EditorWebcamVideoRecorder : MonoBehaviour
    {
        private const int MaxWidth = 960;
        private const int MaxHeight = 540;
        private const int CaptureFps = 20;
        private const float CaptureInterval = 1f / CaptureFps;
        private const int AudioSampleRate = 44100;
        private const int MaxAudioSeconds = 300;
        private const int FrameQueueCapacity = 30;
        private const int FfmpegExitTimeoutMs = 15000;
        private const int ThumbnailTimeoutMs = 5000;

        private string _outputFilePath;
        private Action<bool, string> _callback;
        private bool _callbackInvoked;
        private bool _isStopping;
        private bool _pipelineStarted;

        private WebCamTexture _webcam;
        private RenderTexture _renderTexture;
        private Texture2D _readbackTexture;
        private int _width;
        private int _height;
        private float _nextCaptureTime;
        private float _recordingStartTime;

        private AudioClip _micClip;
        private string _micDevice;

        private Process _ffmpegProcess;
        private BlockingCollection<byte[]> _frameQueue;
        private Thread _writerThread;
        private string _tempVideoPath;
        private string _tempAudioPath;

        private GameObject _overlayCanvasGo;
        private RawImage _previewImage;
        private AspectRatioFitter _previewFitter;
        private TMP_Text _statusText;
        private Button _stopButton;
        private Button _cancelButton;

        public static void StartRecording(string outputFilePath, Action<bool, string> callback)
        {
            StartRecordingInternal(outputFilePath, callback, showOverlayUi: true);
        }

        /// <summary>
        /// Starts recording from the default webcam without creating a ScreenSpaceOverlay Canvas
        /// (PolySpatial-compatible). Caller drives stop/cancel via <see cref="RequestStopAndSave"/>
        /// and <see cref="RequestCancel"/>. Returns null if falling back to file picker or if busy.
        /// </summary>
        public static EditorWebcamVideoRecorder StartHeadlessRecording(string outputFilePath, Action<bool, string> callback)
        {
            return StartRecordingInternal(outputFilePath, callback, showOverlayUi: false);
        }

        public void RequestStopAndSave()
        {
            StopAndSave();
        }

        public void RequestCancel()
        {
            CancelRecording();
        }

        private static EditorWebcamVideoRecorder StartRecordingInternal(string outputFilePath, Action<bool, string> callback, bool showOverlayUi)
        {
            var ffmpegPath = FindFfmpegPath();
            if (WebCamTexture.devices == null || WebCamTexture.devices.Length == 0 || string.IsNullOrEmpty(ffmpegPath))
            {
                var reason = string.IsNullOrEmpty(ffmpegPath) ? "ffmpeg not found" : "no webcam device found";
                UnityEngine.Debug.LogWarning($"[EditorWebcamVideoRecorder] {reason}; falling back to file picker.");
                FallbackToFilePicker(outputFilePath, callback);
                return null;
            }

            var existing = FindAnyObjectByType<EditorWebcamVideoRecorder>();
            if (existing != null)
            {
                UnityEngine.Debug.LogWarning("[EditorWebcamVideoRecorder] A recording session is already active.");
                callback?.Invoke(false, null);
                return null;
            }

            var go = new GameObject("EditorWebcamVideoRecorder");
            var recorder = go.AddComponent<EditorWebcamVideoRecorder>();
            recorder.Begin(outputFilePath, callback, showOverlayUi);
            return recorder;
        }

        public static Texture2D GetVideoThumbnail(string filePath)
        {
            if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath))
            {
                return null;
            }

            var ffmpegPath = FindFfmpegPath();
            if (string.IsNullOrEmpty(ffmpegPath))
            {
                return null;
            }

            var tempThumb = Path.Combine(Path.GetTempPath(), $"MirageXR_Thumb_{Guid.NewGuid():N}.jpg");
            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = ffmpegPath,
                    Arguments = $"-y -i \"{filePath}\" -vframes 1 -q:v 2 \"{tempThumb}\"",
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardError = true,
                    RedirectStandardOutput = true
                };

                using var proc = Process.Start(psi);
                if (proc == null)
                {
                    return null;
                }

                proc.BeginErrorReadLine();
                proc.BeginOutputReadLine();
                if (!proc.WaitForExit(ThumbnailTimeoutMs))
                {
                    TryKillProcess(proc);
                    return null;
                }

                if (proc.ExitCode != 0 || !File.Exists(tempThumb))
                {
                    return null;
                }

                var bytes = File.ReadAllBytes(tempThumb);
                var tex = new Texture2D(2, 2);
                if (tex.LoadImage(bytes))
                {
                    return tex;
                }

                Destroy(tex);
                return null;
            }
            catch (Exception ex)
            {
                UnityEngine.Debug.LogWarning($"[EditorWebcamVideoRecorder] Thumbnail extraction failed: {ex.Message}");
                return null;
            }
            finally
            {
                TryDeleteFile(tempThumb);
            }
        }

        public static string FindFfmpegPath()
        {
            string[] commonPaths =
            {
                "/opt/homebrew/bin/ffmpeg",
                "/usr/local/bin/ffmpeg",
                "/usr/bin/ffmpeg"
            };

            foreach (var candidate in commonPaths)
            {
                if (File.Exists(candidate))
                {
                    return candidate;
                }
            }

            var pathEnv = Environment.GetEnvironmentVariable("PATH");
            if (!string.IsNullOrEmpty(pathEnv))
            {
                var separator = Path.PathSeparator;
                foreach (var dir in pathEnv.Split(separator, StringSplitOptions.RemoveEmptyEntries))
                {
                    try
                    {
                        var trimmed = dir.Trim();
                        var candidate = Path.Combine(trimmed, "ffmpeg");
                        if (File.Exists(candidate)) return candidate;
                        var candidateExe = Path.Combine(trimmed, "ffmpeg.exe");
                        if (File.Exists(candidateExe)) return candidateExe;
                    }
                    catch
                    {
                        // Ignore malformed PATH entries
                    }
                }
            }

            return null;
        }

        private static void FallbackToFilePicker(string outputFilePath, Action<bool, string> callback)
        {
            var pickedFile = EditorUtility.OpenFilePanelWithFilters(
                "Select video",
                "",
                new[] { "Video files", "mp4,mov,avi", "All files", "*" });

            if (string.IsNullOrEmpty(pickedFile) || !File.Exists(pickedFile))
            {
                callback?.Invoke(false, null);
                return;
            }

            try
            {
                var dir = Path.GetDirectoryName(outputFilePath);
                if (!string.IsNullOrEmpty(dir))
                {
                    Directory.CreateDirectory(dir);
                }

                File.Copy(pickedFile, outputFilePath, overwrite: true);
                callback?.Invoke(true, outputFilePath);
            }
            catch (Exception ex)
            {
                UnityEngine.Debug.LogError($"[EditorWebcamVideoRecorder] Failed copying picked video: {ex.Message}");
                callback?.Invoke(false, null);
            }
        }

        private void Begin(string outputFilePath, Action<bool, string> callback, bool showOverlayUi)
        {
            _outputFilePath = outputFilePath;
            _callback = callback;
            _tempVideoPath = Path.Combine(Path.GetTempPath(), $"MirageXR_Rec_{Guid.NewGuid():N}.mp4");
            _tempAudioPath = Path.Combine(Path.GetTempPath(), $"MirageXR_Rec_{Guid.NewGuid():N}.wav");

            if (showOverlayUi)
            {
                BuildOverlayUi();
            }

            try
            {
                _webcam = new WebCamTexture(1280, 720, 30);
                // Do not assign WebCamTexture directly to RawImage: PolySpatial CanvasRendererTracker rejects WebCamTexture.
                // StartEncodingPipeline binds the Texture2D (_readbackTexture) to _previewImage once the webcam initializes.
                _webcam.Play();

                if (Microphone.devices != null && Microphone.devices.Length > 0)
                {
                    _micDevice = Microphone.devices[0];
                    _micClip = Microphone.Start(_micDevice, true, MaxAudioSeconds, AudioSampleRate);
                }
            }
            catch (Exception ex)
            {
                UnityEngine.Debug.LogError($"[EditorWebcamVideoRecorder] Failed starting webcam/mic: {ex.Message}");
                CancelRecording();
            }
        }

        private void Update()
        {
            if (_isStopping || _webcam == null)
            {
                return;
            }

            if (!_pipelineStarted)
            {
                if (_webcam.width > 16 && _webcam.didUpdateThisFrame)
                {
                    UpdatePreviewOrientation();
                    if (!StartEncodingPipeline(_webcam.width, _webcam.height))
                    {
                        CancelRecording();
                        return;
                    }

                    _pipelineStarted = true;
                    _recordingStartTime = Time.realtimeSinceStartup;
                    _nextCaptureTime = Time.realtimeSinceStartup;
                }
                else
                {
                    return;
                }
            }

            UpdatePreviewOrientation();

            var elapsed = Time.realtimeSinceStartup - _recordingStartTime;
            var ts = TimeSpan.FromSeconds(Math.Max(0f, elapsed));
            if (_statusText != null)
            {
                _statusText.text = $"REC {ts:mm\\:ss}";
            }

            if (Time.realtimeSinceStartup >= _nextCaptureTime)
            {
                _nextCaptureTime = Time.realtimeSinceStartup + CaptureInterval;
                CaptureFrame();
            }
        }

        private void UpdatePreviewOrientation()
        {
            if (_previewImage == null || _webcam == null || _webcam.width <= 16)
            {
                return;
            }

            var aspect = _webcam.width / (float)Mathf.Max(1, _webcam.height);
            if (_previewFitter != null)
            {
                _previewFitter.aspectRatio = aspect;
            }

            var rt = _previewImage.rectTransform;
            rt.localEulerAngles = new Vector3(0f, 0f, -_webcam.videoRotationAngle);

            // CaptureFrame's Graphics.Blit already compensates for videoVerticallyMirrored.
            _previewImage.uvRect = new Rect(0f, 0f, 1f, 1f);
        }

        private bool StartEncodingPipeline(int srcWidth, int srcHeight)
        {
            var ffmpegPath = FindFfmpegPath();
            if (string.IsNullOrEmpty(ffmpegPath))
            {
                UnityEngine.Debug.LogError("[EditorWebcamVideoRecorder] ffmpeg not found.");
                return false;
            }

            ComputeEvenDimensions(srcWidth, srcHeight, MaxWidth, MaxHeight, out _width, out _height);

            var isLinear = QualitySettings.activeColorSpace == ColorSpace.Linear;
            var rtReadWrite = isLinear ? RenderTextureReadWrite.sRGB : RenderTextureReadWrite.Default;
            _renderTexture = new RenderTexture(_width, _height, 0, RenderTextureFormat.ARGB32, rtReadWrite);
            _renderTexture.Create();
            _readbackTexture = new Texture2D(_width, _height, TextureFormat.RGBA32, false);
#if UNITY_VISIONOS
            PolySpatialObjectUtils.SetStreaming(_readbackTexture, true);
#endif
            if (_previewImage != null)
            {
                _previewImage.texture = _readbackTexture;
            }

            var args = $"-y -use_wallclock_as_timestamps 1 -f rawvideo -pix_fmt rgba -s {_width}x{_height} -i pipe:0 -vf vflip -c:v libx264 -preset ultrafast -pix_fmt yuv420p -colorspace bt709 -color_primaries bt709 -color_trc bt709 -movflags +faststart \"{_tempVideoPath}\"";
            var psi = new ProcessStartInfo
            {
                FileName = ffmpegPath,
                Arguments = args,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
                RedirectStandardError = true
            };

            try
            {
                _ffmpegProcess = Process.Start(psi);
                if (_ffmpegProcess == null)
                {
                    UnityEngine.Debug.LogError("[EditorWebcamVideoRecorder] Failed to launch ffmpeg.");
                    return false;
                }

                // Drain stderr asynchronously so ffmpeg never blocks on a full pipe buffer.
                _ffmpegProcess.ErrorDataReceived += (_, _) => { };
                _ffmpegProcess.BeginErrorReadLine();

                _frameQueue = new BlockingCollection<byte[]>(FrameQueueCapacity);
                var queue = _frameQueue;
                var stream = _ffmpegProcess.StandardInput.BaseStream;

                _writerThread = new Thread(() =>
                {
                    try
                    {
                        foreach (var frame in queue.GetConsumingEnumerable())
                        {
                            stream.Write(frame, 0, frame.Length);
                        }
                    }
                    catch
                    {
                        // Process closed or cancelled
                    }
                    finally
                    {
                        try
                        {
                            stream.Flush();
                            stream.Close();
                        }
                        catch
                        {
                            // Ignore close errors
                        }
                    }
                })
                {
                    IsBackground = true,
                    Name = "EditorWebcamFfmpegWriter"
                };
                _writerThread.Start();
                return true;
            }
            catch (Exception ex)
            {
                UnityEngine.Debug.LogError($"[EditorWebcamVideoRecorder] Failed starting ffmpeg pipeline: {ex.Message}");
                return false;
            }
        }

        private static void ComputeEvenDimensions(int srcW, int srcH, int maxW, int maxH, out int outW, out int outH)
        {
            var scale = Math.Min(1f, Math.Min(maxW / (float)Math.Max(1, srcW), maxH / (float)Math.Max(1, srcH)));
            outW = Math.Max(64, ((int)Math.Round(srcW * scale)) & ~1);
            outH = Math.Max(64, ((int)Math.Round(srcH * scale)) & ~1);
        }

        private void CaptureFrame()
        {
            if (_webcam == null || _renderTexture == null || _readbackTexture == null || _frameQueue == null || _frameQueue.IsAddingCompleted)
            {
                return;
            }

            var isLinear = QualitySettings.activeColorSpace == ColorSpace.Linear;
            var isMirrored = _webcam.videoVerticallyMirrored;
            var scale = new Vector2(1f, isMirrored ? -1f : 1f);
            var offset = new Vector2(0f, isMirrored ? 1f : 0f);

            var prevSrgb = GL.sRGBWrite;
            if (isLinear)
            {
                GL.sRGBWrite = true;
            }

            Graphics.Blit(_webcam, _renderTexture, scale, offset);

            if (isLinear)
            {
                GL.sRGBWrite = prevSrgb;
            }

            var prevActive = RenderTexture.active;
            RenderTexture.active = _renderTexture;
            _readbackTexture.ReadPixels(new Rect(0, 0, _width, _height), 0, 0);
            _readbackTexture.Apply(false);
#if UNITY_VISIONOS
            PolySpatialObjectUtils.MarkDirty(_readbackTexture);
#endif
            RenderTexture.active = prevActive;

            if (_previewImage != null && !_previewImage.enabled)
            {
                _previewImage.enabled = true;
            }

            var bytes = _readbackTexture.GetRawTextureData<byte>().ToArray();
            _frameQueue.TryAdd(bytes);
        }

        private void StopAndSave()
        {
            if (_isStopping)
            {
                return;
            }

            _isStopping = true;
            if (_stopButton != null) _stopButton.interactable = false;
            if (_cancelButton != null) _cancelButton.interactable = false;
            if (_statusText != null) _statusText.text = "Saving...";

            StopAndSaveAsync().Forget();
        }

        private async UniTaskVoid StopAndSaveAsync()
        {
            var success = false;

            float[] audioSamples = null;
            var audioChannels = 1;
            var audioFreq = AudioSampleRate;

            if (_micClip != null && !string.IsNullOrEmpty(_micDevice))
            {
                try
                {
                    var recordedSamples = Microphone.GetPosition(_micDevice);
                    Microphone.End(_micDevice);
                    if (recordedSamples > 0)
                    {
                        audioChannels = Math.Max(1, _micClip.channels);
                        audioFreq = _micClip.frequency > 0 ? _micClip.frequency : AudioSampleRate;
                        audioSamples = new float[recordedSamples * audioChannels];
                        if (!_micClip.GetData(audioSamples, 0))
                        {
                            audioSamples = null;
                        }
                    }
                }
                catch (Exception ex)
                {
                    UnityEngine.Debug.LogWarning($"[EditorWebcamVideoRecorder] Mic capture skipped: {ex.Message}");
                    audioSamples = null;
                }
            }

            if (_webcam != null && _webcam.isPlaying)
            {
                _webcam.Stop();
            }

            var queue = _frameQueue;
            var writerThread = _writerThread;
            var ffmpegProcess = _ffmpegProcess;
            var tempVideoPath = _tempVideoPath;
            var tempAudioPath = _tempAudioPath;
            var outputFilePath = _outputFilePath;
            var pipelineStarted = _pipelineStarted;

            _frameQueue = null;
            _writerThread = null;
            _ffmpegProcess = null;

            if (pipelineStarted && ffmpegProcess != null)
            {
                success = await UniTask.RunOnThreadPool(() =>
                {
                    try
                    {
                        queue?.CompleteAdding();
                        writerThread?.Join(FfmpegExitTimeoutMs);
                        if (!ffmpegProcess.WaitForExit(FfmpegExitTimeoutMs))
                        {
                            TryKillProcess(ffmpegProcess);
                        }

                        queue?.Dispose();

                        if (!File.Exists(tempVideoPath) || new FileInfo(tempVideoPath).Length == 0)
                        {
                            return false;
                        }

                        var outDir = Path.GetDirectoryName(outputFilePath);
                        if (!string.IsNullOrEmpty(outDir))
                        {
                            Directory.CreateDirectory(outDir);
                        }

                        var hasAudio = false;
                        if (audioSamples != null && audioSamples.Length > 0)
                        {
                            hasAudio = WriteWavFile(tempAudioPath, audioSamples, audioChannels, audioFreq);
                        }

                        if (hasAudio && MuxVideoAndAudio(tempVideoPath, tempAudioPath, outputFilePath))
                        {
                            return true;
                        }

                        if (File.Exists(outputFilePath))
                        {
                            File.Delete(outputFilePath);
                        }

                        File.Move(tempVideoPath, outputFilePath);
                        return File.Exists(outputFilePath);
                    }
                    catch (Exception ex)
                    {
                        UnityEngine.Debug.LogError($"[EditorWebcamVideoRecorder] Failed saving recording: {ex.Message}");
                        return false;
                    }
                    finally
                    {
                        TryDisposeProcess(ffmpegProcess);
                        TryDeleteFile(tempVideoPath);
                        TryDeleteFile(tempAudioPath);
                    }
                });
            }
            else
            {
                queue?.Dispose();
                TryDeleteFile(tempVideoPath);
                TryDeleteFile(tempAudioPath);
            }

            CleanupResources();
            InvokeCallbackOnce(success, success ? outputFilePath : null);
            Destroy(gameObject);
        }

        private void CancelRecording()
        {
            if (_isStopping)
            {
                return;
            }

            _isStopping = true;
            StopAndDiscardImmediate();
            InvokeCallbackOnce(false, null);
            Destroy(gameObject);
        }

        private void StopAndDiscardImmediate()
        {
            if (!string.IsNullOrEmpty(_micDevice))
            {
                try
                {
                    Microphone.End(_micDevice);
                }
                catch
                {
                    // Ignore
                }
                _micDevice = null;
            }

            if (_webcam != null && _webcam.isPlaying)
            {
                _webcam.Stop();
            }

            if (_frameQueue != null)
            {
                try
                {
                    _frameQueue.CompleteAdding();
                }
                catch
                {
                    // Ignore
                }
            }

            if (_ffmpegProcess != null)
            {
                TryKillProcess(_ffmpegProcess);
                TryDisposeProcess(_ffmpegProcess);
                _ffmpegProcess = null;
            }

            _writerThread?.Join(500);
            _writerThread = null;

            _frameQueue?.Dispose();
            _frameQueue = null;

            TryDeleteFile(_tempVideoPath);
            TryDeleteFile(_tempAudioPath);
            CleanupResources();
        }

        private static bool MuxVideoAndAudio(string videoPath, string audioPath, string outputPath)
        {
            var ffmpegPath = FindFfmpegPath();
            if (string.IsNullOrEmpty(ffmpegPath))
            {
                return false;
            }

            var psi = new ProcessStartInfo
            {
                FileName = ffmpegPath,
                Arguments = $"-y -i \"{videoPath}\" -i \"{audioPath}\" -c:v copy -c:a aac -shortest -movflags +faststart \"{outputPath}\"",
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardError = true,
                RedirectStandardOutput = true
            };

            try
            {
                using var proc = Process.Start(psi);
                if (proc == null)
                {
                    return false;
                }

                proc.BeginErrorReadLine();
                proc.BeginOutputReadLine();
                if (!proc.WaitForExit(FfmpegExitTimeoutMs))
                {
                    TryKillProcess(proc);
                    return false;
                }

                return proc.ExitCode == 0 && File.Exists(outputPath) && new FileInfo(outputPath).Length > 0;
            }
            catch
            {
                return false;
            }
        }

        private static bool WriteWavFile(string path, float[] samples, int channels, int sampleRate)
        {
            try
            {
                var byteCount = samples.Length * 2;
                using var fs = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None);
                using var bw = new BinaryWriter(fs);

                bw.Write(System.Text.Encoding.ASCII.GetBytes("RIFF"));
                bw.Write(36 + byteCount);
                bw.Write(System.Text.Encoding.ASCII.GetBytes("WAVE"));
                bw.Write(System.Text.Encoding.ASCII.GetBytes("fmt "));
                bw.Write(16);
                bw.Write((short)1); // PCM
                bw.Write((short)channels);
                bw.Write(sampleRate);
                bw.Write(sampleRate * channels * 2);
                bw.Write((short)(channels * 2));
                bw.Write((short)16);
                bw.Write(System.Text.Encoding.ASCII.GetBytes("data"));
                bw.Write(byteCount);

                for (var i = 0; i < samples.Length; i++)
                {
                    var pcm = (short)Mathf.Clamp(samples[i] * short.MaxValue, short.MinValue, short.MaxValue);
                    bw.Write(pcm);
                }

                return true;
            }
            catch (Exception ex)
            {
                UnityEngine.Debug.LogWarning($"[EditorWebcamVideoRecorder] Failed writing WAV audio: {ex.Message}");
                return false;
            }
        }

        private void BuildOverlayUi()
        {
            _overlayCanvasGo = new GameObject(
                "EditorWebcamOverlay",
                typeof(RectTransform),
                typeof(Canvas),
                typeof(CanvasScaler),
                typeof(GraphicRaycaster));
            _overlayCanvasGo.transform.SetParent(transform, false);

            var canvas = _overlayCanvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 500;

            var scaler = _overlayCanvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1080, 1920);
            scaler.matchWidthOrHeight = 0.5f;

            var bgGo = new GameObject("Backdrop", typeof(RectTransform), typeof(Image));
            bgGo.transform.SetParent(_overlayCanvasGo.transform, false);
            StretchFull(bgGo.GetComponent<RectTransform>());
            bgGo.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.92f);

            var previewGo = new GameObject("WebcamPreview", typeof(RectTransform), typeof(RawImage), typeof(AspectRatioFitter));
            previewGo.transform.SetParent(bgGo.transform, false);
            var previewRt = previewGo.GetComponent<RectTransform>();
            previewRt.anchorMin = Vector2.zero;
            previewRt.anchorMax = Vector2.one;
            previewRt.offsetMin = new Vector2(24f, 180f);
            previewRt.offsetMax = new Vector2(-24f, -140f);
            _previewImage = previewGo.GetComponent<RawImage>();
            _previewImage.enabled = false;
            _previewFitter = previewGo.GetComponent<AspectRatioFitter>();
            _previewFitter.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            _previewFitter.aspectRatio = 16f / 9f;

            var statusGo = new GameObject("StatusText", typeof(RectTransform), typeof(TextMeshProUGUI));
            statusGo.transform.SetParent(bgGo.transform, false);
            var statusRt = statusGo.GetComponent<RectTransform>();
            statusRt.anchorMin = new Vector2(0f, 1f);
            statusRt.anchorMax = new Vector2(1f, 1f);
            statusRt.pivot = new Vector2(0.5f, 1f);
            statusRt.sizeDelta = new Vector2(0f, 96f);
            statusRt.anchoredPosition = new Vector2(0f, -24f);
            _statusText = statusGo.GetComponent<TextMeshProUGUI>();
            _statusText.text = "Starting camera...";
            _statusText.color = new Color(1f, 0.25f, 0.25f, 1f);
            _statusText.fontSize = 42;
            _statusText.fontStyle = FontStyles.Bold;
            _statusText.alignment = TextAlignmentOptions.Center;

            var barGo = new GameObject("ControlsBar", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            barGo.transform.SetParent(bgGo.transform, false);
            var barRt = barGo.GetComponent<RectTransform>();
            barRt.anchorMin = new Vector2(0f, 0f);
            barRt.anchorMax = new Vector2(1f, 0f);
            barRt.pivot = new Vector2(0.5f, 0f);
            barRt.sizeDelta = new Vector2(-64f, 110f);
            barRt.anchoredPosition = new Vector2(0f, 40f);

            var layout = barGo.GetComponent<HorizontalLayoutGroup>();
            layout.spacing = 28f;
            layout.childAlignment = TextAnchor.MiddleCenter;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = true;

            _stopButton = CreateButton(barGo.transform, "StopAndSaveButton", "Stop & Save", new Color(0.8f, 0.2f, 0.2f, 1f), StopAndSave);
            _cancelButton = CreateButton(barGo.transform, "CancelButton", "Cancel", new Color(0.28f, 0.28f, 0.3f, 1f), CancelRecording);
        }

        private static Button CreateButton(Transform parent, string name, string label, Color bgColor, UnityEngine.Events.UnityAction onClick)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            go.GetComponent<Image>().color = bgColor;
            var btn = go.GetComponent<Button>();
            btn.onClick.AddListener(onClick);

            var textGo = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
            textGo.transform.SetParent(go.transform, false);
            StretchFull(textGo.GetComponent<RectTransform>());
            var tmp = textGo.GetComponent<TextMeshProUGUI>();
            tmp.text = label;
            tmp.color = Color.white;
            tmp.fontSize = 36;
            tmp.alignment = TextAlignmentOptions.Center;
            return btn;
        }

        private static void StretchFull(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
        }

        private void CleanupResources()
        {
            if (_previewImage != null)
            {
                _previewImage.texture = null;
            }

            if (_webcam != null)
            {
                if (_webcam.isPlaying) _webcam.Stop();
                Destroy(_webcam);
                _webcam = null;
            }

            if (_renderTexture != null)
            {
                _renderTexture.Release();
                Destroy(_renderTexture);
                _renderTexture = null;
            }

            if (_readbackTexture != null)
            {
                Destroy(_readbackTexture);
                _readbackTexture = null;
            }

            if (_micClip != null)
            {
                Destroy(_micClip);
                _micClip = null;
            }

            if (_overlayCanvasGo != null)
            {
                Destroy(_overlayCanvasGo);
                _overlayCanvasGo = null;
            }
        }

        private void InvokeCallbackOnce(bool success, string path)
        {
            if (_callbackInvoked)
            {
                return;
            }

            _callbackInvoked = true;
            var cb = _callback;
            _callback = null;
            cb?.Invoke(success, path);
        }

        private void OnDestroy()
        {
            if (!_callbackInvoked)
            {
                StopAndDiscardImmediate();
                InvokeCallbackOnce(false, null);
            }
            else
            {
                CleanupResources();
            }
        }

        private static void TryKillProcess(Process proc)
        {
            try
            {
                if (proc != null && !proc.HasExited)
                {
                    proc.Kill();
                }
            }
            catch
            {
                // Ignore
            }
        }

        private static void TryDisposeProcess(Process proc)
        {
            try
            {
                proc?.Dispose();
            }
            catch
            {
                // Ignore
            }
        }

        private static void TryDeleteFile(string path)
        {
            try
            {
                if (!string.IsNullOrEmpty(path) && File.Exists(path))
                {
                    File.Delete(path);
                }
            }
            catch
            {
                // Ignore
            }
        }
    }
}
#endif
