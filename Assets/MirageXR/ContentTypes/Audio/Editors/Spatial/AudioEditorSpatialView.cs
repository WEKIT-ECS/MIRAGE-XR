using LearningExperienceEngine;
using MirageXR;
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Cysharp.Threading.Tasks;
using i5.Toolkit.Core.VerboseLogging;
using LearningExperienceEngine.DataModel;
using TMPro;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UI;
using ContentType = LearningExperienceEngine.DataModel.ContentType;

public class AudioEditorSpatialView : EditorSpatialView
{
    public class IntHolder : ObjectHolder<int> { }

    private const float DEFAULT_RANGE = 3.0f;
    private const float MIN_RANGE = 0.0f;
    private const float MAX_RANGE = 10.0f;
    private const float REWIND_VALUE = 10f;

    private const string AUDIO_FILE_EXTENSION_WAV = "wav";
    private const string AUDIO_FILE_EXTENSION_MP3 = "mp3";

    private float _currentRangeValue;

    public ContentType Type => ContentType.Audio;

    [SerializeField] private Button _btnAudioSettings;
    [SerializeField] private Button _btnMicRecording;
    [SerializeField] private Button _btnMicReRecording;
    [SerializeField] private Button _btnDeviceFolder;
    [SerializeField] private Button _btnRecord;
    [SerializeField] private Button _btnStop;
    [SerializeField] private Button _btnPlay;
    [SerializeField] private Button _btnPause;
    [SerializeField] private Button _btnRewindBack;
    [SerializeField] private Button _btnRewindForward;

    [SerializeField] private Toggle _toggle3D;
    [SerializeField] private Toggle _toggleLoop;
    [SerializeField] private Button _btnIncreaseRange;
    [SerializeField] private Button _btnDecreaseRange;
    [SerializeField] private Toggle _toggleTrigger;
    //[SerializeField] private GameObject _objJumpToStep;

    [SerializeField] private TMP_Text _txtSliderRangeValue;
    [SerializeField] private GameObject _panelRange;
    [SerializeField] private ClampedScrollRect _clampedScrollJumpToStep;
    [SerializeField] private GameObject _templatePrefab;
    [Space]
    [SerializeField] private TMP_Text _txtTimer;
    [SerializeField] private Slider _sliderPlayer;
    [Space]
    [SerializeField] private TMP_Text _txtTimerFrom;
    [SerializeField] private TMP_Text _txtTimerTo;
    [SerializeField] private TMP_Text _txtRecordingHint;
    [Space]
    [Header("Panels:")]
    [SerializeField] private GameObject _panelRecordControls;
    [SerializeField] private SpatialRecordingSubdialogue _recordingSubdialogue;
    [SerializeField] private GameObject _topContainerPlayAudio;
    [Header("Captions")]
    [SerializeField] private TMP_InputField _captionInputField;
    [SerializeField] private Button _btnGenerateCaption;
    [SerializeField] private GameObject _AugmentationSettingsPanel;
    [SerializeField] private Button _btnAddCaption;
    [SerializeField] private SpatialCaptionSubdialogue _captionSubdialogue;
    [Space]
    [SerializeField] private AudioSource _audioSource;

    private AudioClip _audioClip;
    private string _fileName;
    private string _caption = string.Empty;
    private bool _audioWasChanged;
    private bool _isSaving;
    private bool _isGeneratingCaption;
    private Coroutine _updateSliderPlayerCoroutine;
    private Coroutine _updateRecordTimerCoroutine;
    private float _recordStartTime;
    private int _scrollRectStep;
    private string[] _audioFileType;
    private Content<AudioContentData> _audioContent;

    private string _inputTriggerStepNumber = string.Empty;

    public override void Initialization(Action<PopupBase> onClose, params object[] args)
    {
        _showBackground = false;
        base.Initialization(onClose, args);

        _audioContent = Content as Content<AudioContentData>;
        
        SetToggleWithoutNotify(_toggle3D, false);
        SetToggleWithoutNotify(_toggleLoop, false);
        _currentRangeValue = DEFAULT_RANGE;
        _txtSliderRangeValue.text = DEFAULT_RANGE.ToString("0");

        if (_panelRange != null) _panelRange.SetActive(false);
        if (_topContainerPlayAudio != null) _topContainerPlayAudio.SetActive(false);
        if (_panelRecordControls != null) _panelRecordControls.SetActive(false);

        if (_recordingSubdialogue != null)
        {
            _recordingSubdialogue.Configure("Mic recording", OnRecordStarted, OnRecordStopped, OnRecordCancelled);
        }

        if (_btnAudioSettings != null)
        {
            _btnAudioSettings.onClick.AddListener(OpenSettings);
        }
        WireSettingsCloseButton();
        if (_btnMicRecording != null) _btnMicRecording.onClick.AddListener(OnOpenRecordControlsPanel);
        if (_btnMicReRecording != null && _btnMicReRecording != _btnMicRecording) _btnMicReRecording.onClick.AddListener(OnOpenRecordControlsPanel);
        if (_btnDeviceFolder != null) _btnDeviceFolder.onClick.AddListener(OnOpenDeviceFolder);

        if (_btnRecord != null) _btnRecord.onClick.AddListener(OnRecordStarted);
        if (_btnStop != null) _btnStop.onClick.AddListener(OnRecordStopped);
        _btnPlay.onClick.AddListener(OnPlayingStarted);
        _btnPause.onClick.AddListener(OnPlayingPaused);
        _btnRewindBack.onClick.AddListener(OnRewindBack);
        _btnRewindForward.onClick.AddListener(OnRewindForward);
        _btnIncreaseRange.onClick.AddListener(OnIncreaseRange);
        _btnDecreaseRange.onClick.AddListener(OnDecreaseRange);
        if (_toggleTrigger != null)
        {
            _toggleTrigger.onValueChanged.AddListener(OnToggleTriggerValueChanged);
        }

        _sliderPlayer.minValue = 0;
        _sliderPlayer.maxValue = 1f;
        _sliderPlayer.onValueChanged.AddListener(OnSliderPlayerValueChanged);
        if (_clampedScrollJumpToStep != null)
        {
            _clampedScrollJumpToStep.onItemChanged.AddListener(OnItemJumpToStepChanged);
        }

        _toggle3D.onValueChanged.AddListener(On3DSelected);

        if (_captionInputField != null)
        {
            _captionInputField.SetTextWithoutNotify(_caption);
            _captionInputField.onValueChanged.AddListener(val => _caption = val);
        }

        if (_btnAddCaption != null)
        {
            _btnAddCaption.onClick.AddListener(OpenCaptionSubdialogue);
        }
        else if (_btnGenerateCaption != null)
        {
            _btnGenerateCaption.onClick.AddListener(() => GenerateCaptionAsync().Forget());
        }
        if (_captionSubdialogue != null)
        {
            _captionSubdialogue.Configure(GenerateCaptionTextAsync, updated => _caption = updated ?? string.Empty);
        }
        
        _audioFileType = new[] { NativeFilePicker.ConvertExtensionToFileType(AUDIO_FILE_EXTENSION_WAV),
                                 NativeFilePicker.ConvertExtensionToFileType(AUDIO_FILE_EXTENSION_MP3) };

        /*var steps = activityManager.ActionsOfTypeAction;
        var stepsCount = steps.Count;
        InitClampedScrollRect(_clampedScrollJumpToStep, _templatePrefab, stepsCount, stepsCount.ToString());*/

        if (_audioContent != null)
        {
            _topContainerPlayAudio.SetActive(true);
            LoadContent();

            OnClickRecordComplete();
        }
        else
        {
            _topContainerPlayAudio.SetActive(false);
        }

        _fileName = $"MirageXR_Audio_{DateTime.Now.ToFileTimeUtc()}.wav";
        SetPlayerActive(true);
        UpdateSliderPlayerAndTimer();
    }

    /*private void InitClampedScrollRect(ClampedScrollRect clampedScrollRect, GameObject templatePrefab, int maxCount, string text)
    {
        var currentActionId = activityManager.ActiveAction.id;
        var steps = activityManager.ActionsOfTypeAction;

        for (int i = 1; i <= maxCount; i++)
        {
            var obj = Instantiate(templatePrefab, clampedScrollRect.content, false);
            obj.name = i.ToString();
            obj.SetActive(true);
            obj.AddComponent<IntHolder>().item = i;
            obj.GetComponentInChildren<TMP_Text>().text = $"   {i}/{text}     {steps[i - 1].instruction.title}";

            if (steps[i - 1].id == currentActionId)
            {
                _scrollRectStep = i - 1;
            }
        }
    }*/

    private void OnDestroy()
    {
        if (_audioClip)
        {
            Destroy(_audioClip);
            _audioClip = null;
        }
    }

    private void LoadContent()
    {
        if (_audioContent?.ContentData == null)
        {
            return;
        }

        SetToggleWithoutNotify(_toggle3D, _audioContent.ContentData.Is3dSound);
        _panelRange.SetActive(_toggle3D.isOn);
        SetToggleWithoutNotify(_toggleLoop, _audioContent.ContentData.IsLooped);
        _currentRangeValue = Mathf.Clamp(_audioContent.ContentData.SoundRange, MIN_RANGE, MAX_RANGE);
        _txtSliderRangeValue.text = _currentRangeValue.ToString("0");
        _caption = _audioContent.ContentData.Caption ?? string.Empty;
        if (_captionInputField != null)
        {
            _captionInputField.SetTextWithoutNotify(_caption);
        }

        if (_audioContent.ContentData.Audio != null && _audioContent.ContentData.Audio.Id != Guid.Empty)
        {
            var activityId = RootObject.Instance.LEE.ActivityManager.ActivityId;
            var folderPath = RootObject.Instance.LEE.AssetsManager.GetContentFileFolderPath(activityId, Content.Id, _audioContent.ContentData.Audio.Id);
            var filePath = Path.Combine(folderPath, "audio.wav");
            if (File.Exists(filePath))
            {
                _audioClip = SaveLoadAudioUtilities.LoadAudioFile(filePath);
            }
        }
    }

    private void OnPlayingStarted()
    {
        if (!_audioClip) return;

        if (_audioSource.clip && _audioSource.time > 0)
        {
            _audioSource.UnPause();
        }
        else
        {
            _audioSource.clip = _audioClip;
            _audioSource.Play();
        }

        StartUpdateSliderPlayerAndTimer();
    }

    private void OnPlayingPaused()
    {
        _audioSource.Pause();
    }

    private void OnRewindBack()
    {
        _audioSource.time = Mathf.Max(_audioSource.time - REWIND_VALUE, 0);
        UpdateSliderPlayerAndTimer();
    }

    private void OnRewindForward()
    {
        _audioSource.time = Mathf.Min(_audioSource.time + REWIND_VALUE, _audioClip.length - 0.1f);
        UpdateSliderPlayerAndTimer();
    }

    private void OnRecordStarted()
    {
        _audioSource.clip = null;
        if (_audioClip)
        {
            Destroy(_audioClip);
            _audioClip = null;
        }

        SetPlayerActive(false);

        _recordStartTime = Time.unscaledTime;
        RootObject.Instance.LEE.MicrophoneManager.Start(_fileName);
        if (_recordingSubdialogue != null)
        {
            _recordingSubdialogue.SetRecordingState(true, "Press again to stop recording");
        }
        else
        {
            StartUpdateRecordTimer();
            if (_txtRecordingHint != null) _txtRecordingHint.text = "Press again to stop recording";
        }
    }

    private void OnRecordStopped()
    {
        _recordStartTime = 0;
        SetPlayerActive(true);
        _audioClip = RootObject.Instance.LEE.MicrophoneManager.Stop();
        _audioWasChanged = _audioClip != null;
        if (_updateRecordTimerCoroutine != null)
        {
            StopCoroutine(_updateRecordTimerCoroutine);
            _updateRecordTimerCoroutine = null;
        }

        OnClickRecordComplete();
        if (_topContainerPlayAudio != null) _topContainerPlayAudio.SetActive(true);
    }

    private void OnRecordCancelled()
    {
        _recordStartTime = 0;
        SetPlayerActive(true);
        if (RootObject.Instance?.LEE?.MicrophoneManager != null && RootObject.Instance.LEE.MicrophoneManager.IsRecording)
        {
            var discarded = RootObject.Instance.LEE.MicrophoneManager.Stop();
            if (discarded != null)
            {
                Destroy(discarded);
            }
        }
        if (_updateRecordTimerCoroutine != null)
        {
            StopCoroutine(_updateRecordTimerCoroutine);
            _updateRecordTimerCoroutine = null;
        }
    }

    private void OnClickRecordComplete()
    {
        if (_recordingSubdialogue != null)
        {
            _recordingSubdialogue.Close();
        }
        if (_panelRecordControls != null)
        {
            _panelRecordControls.SetActive(false);
        }
        if (_audioClip != null)
        {
            _txtTimerTo.text = ToTimeFormatMinutes(_audioClip.length);
        }
        OnOpenAudioSettings();
    }

    private void StartUpdateSliderPlayerAndTimer()
    {
        _updateSliderPlayerCoroutine = StartCoroutine(UpdateSliderPlayerAndTimerIEnumerator());
    }

    private IEnumerator UpdateSliderPlayerAndTimerIEnumerator()
    {
        while (_audioSource.isPlaying)
        {
            UpdateSliderPlayerAndTimer();
            yield return null;
        }
        UpdateSliderPlayerAndTimer();
    }

    private void UpdateSliderPlayerAndTimer()
    {
        var clip = _audioSource.clip;
        if (clip)
        {
            var percent = _audioSource.time / clip.length;
            _sliderPlayer.onValueChanged.RemoveListener(OnSliderPlayerValueChanged);
            _sliderPlayer.value = percent;
            _txtTimerFrom.text = ToTimeFormatMinutes(_audioSource.time);
            _sliderPlayer.onValueChanged.AddListener(OnSliderPlayerValueChanged);

            if (Math.Abs((int)_audioSource.time - (int)clip.length) <= float.Epsilon)
            {
                OnPlayingFinished();
            }
        }
        else
        {
            ResetPlayerTimer();
        }
    }

    private void OnPlayingFinished()
    {
        _audioSource.Stop();
        _audioSource.time = 0;
        _audioSource.timeSamples = 0;
        _audioSource.clip = null;
        _btnPlay.gameObject.SetActive(true);
        _btnPause.gameObject.SetActive(false);
        _txtTimerFrom.text = ToTimeFormatMinutes(0);
        ResetPlayerTimer();
        if (_updateSliderPlayerCoroutine != null)
        {
            StopCoroutine(_updateSliderPlayerCoroutine);
        }
    }

    private void ResetPlayerTimer()
    {
        _sliderPlayer.onValueChanged.RemoveListener(OnSliderPlayerValueChanged);
        _sliderPlayer.value = 0;
        if (_txtTimer != null) _txtTimer.text = ToTimeFormat(0);
        _sliderPlayer.onValueChanged.AddListener(OnSliderPlayerValueChanged);
    }

    private void StartUpdateRecordTimer()
    {
        _updateRecordTimerCoroutine = StartCoroutine(UpdateRecordTimerIEnumerator());
    }

    private IEnumerator UpdateRecordTimerIEnumerator()
    {
        const float second = 1.0f;

        while (RootObject.Instance.LEE.MicrophoneManager.IsRecording)
        {
            UpdateRecordTimer();
            yield return new WaitForSeconds(second);
        }
        UpdateRecordTimer();
    }

    private void UpdateRecordTimer()
    {
        if (_txtTimer != null) _txtTimer.text = ToTimeFormat(Time.unscaledTime - _recordStartTime);
    }

    private static string ToTimeFormat(float time)
    {
        var hours = (int)time / 3600;
        var minutes = ((int)time / 60) % 60;
        var seconds = (int)time % 60;
        return $"{hours:00}:{minutes:00}:{seconds:00}";
    }

    private static string ToTimeFormatMinutes(float time)
    {
        var minutes = ((int)time / 60) % 60;
        var seconds = (int)time % 60;
        return $"{minutes:00}:{seconds:00}";
    }

    private void SetPlayerActive(bool value)
    {
        //_imgRecordingIcon.gameObject.SetActive(!value);
    }

    private static void SetToggleWithoutNotify(Toggle toggle, bool value)
    {
        if (toggle == null)
        {
            return;
        }

        toggle.SetIsOnWithoutNotify(value);
        toggle.GetComponent<SwitchToggle>()?.ForceUpdateView();
    }

    private void On3DSelected(bool value)
    {
        _panelRange.SetActive(value);
    }

    private void OnSliderRangeValueChanged(float value)
    {
        _txtSliderRangeValue.text = value.ToString("0");
    }

    private void OnIncreaseRange()
    {
        if (_currentRangeValue < MAX_RANGE)
        {
            _currentRangeValue++;
        }

        _txtSliderRangeValue.text = _currentRangeValue.ToString("0");
    }

    private void OnDecreaseRange()
    {
        if (_currentRangeValue > MIN_RANGE)
        {
            _currentRangeValue--;
        }
        _txtSliderRangeValue.text = _currentRangeValue.ToString("0");
    }

    private void OnSliderPlayerValueChanged(float value)
    {
        _audioSource.time = _audioClip.length * value;
    }

    private void OnItemJumpToStepChanged(Component item)
    {
        _inputTriggerStepNumber = item.GetComponent<ObjectHolder<int>>().item.ToString();
    }

    private void OnOpenAudioSettings()
    {
        //_objJumpToStep.SetActive(true);
        if (_clampedScrollJumpToStep != null)
        {
            _clampedScrollJumpToStep.currentItemIndex = _scrollRectStep;
        }
        //_objJumpToStep.SetActive(_toggleTrigger.isOn);
    }

    private void OnOpenRecordControlsPanel()
    {
        CloseSettings();
        _captionSubdialogue?.Close();
        if (_recordingSubdialogue != null)
        {
            _recordingSubdialogue.Open();
            return;
        }

        if (_panelRecordControls != null) _panelRecordControls.SetActive(true);
        if (_txtTimer != null) _txtTimer.text = ToTimeFormat(0);
        if (_txtRecordingHint != null) _txtRecordingHint.text = "Press to record";
    }

    private void OnOpenDeviceFolder()
    {
        SpatialMediaPicker.PickAudio(path =>
        {
            if (string.IsNullOrEmpty(path))
            {
                Debug.Log("Operation cancelled");
            }
            else
            {
                Debug.Log("Picked file: " + path);
                StartCoroutine(LoadAudioClip(path));
            }
        });
    }

    private IEnumerator LoadAudioClip(string path)
    {
        var correctedPath = new Uri(path).AbsoluteUri;
        var myAudioType = AudioType.WAV;
        if (Path.GetExtension(path).ToLower() == ".mp3")
        {
            myAudioType = AudioType.MPEG;
        }
        
        using (UnityWebRequest request = UnityWebRequestMultimedia.GetAudioClip(correctedPath, myAudioType))
        {
            yield return request.SendWebRequest();

            if (request.result != UnityWebRequest.Result.Success)
            {
                Debug.LogError("Failed to load audio: " + request.error);
            }
            else
            {
                Debug.Log("File format: " + myAudioType);
                _audioClip = DownloadHandlerAudioClip.GetContent(request);
                _audioWasChanged = _audioClip != null;
                
                _recordStartTime = 0;
                SetPlayerActive(true);
                OnClickRecordComplete();
                _topContainerPlayAudio.SetActive(true);
            }
        }
    }

    private void WireSettingsCloseButton()
    {
        if (_AugmentationSettingsPanel == null)
        {
            return;
        }

        var closeTransform = _AugmentationSettingsPanel.transform.Find("MainPanel/Screen/Header/Button_Round_Simple_Spatial_Close");
        var closeButton = closeTransform != null ? closeTransform.GetComponent<Button>() : null;
        if (closeButton != null)
        {
            closeButton.onClick.RemoveListener(CloseSettings);
            closeButton.onClick.AddListener(CloseSettings);
        }
    }

    private void OpenSettings()
    {
        _captionSubdialogue?.Close();
        if (_AugmentationSettingsPanel != null)
        {
            _AugmentationSettingsPanel.SetActive(true);
        }
    }

    private void CloseSettings()
    {
        if (_AugmentationSettingsPanel != null)
        {
            _AugmentationSettingsPanel.SetActive(false);
        }
    }

    private void OpenCaptionSubdialogue()
    {
        CloseSettings();
        _captionSubdialogue?.Open(_caption);
    }

    private async UniTaskVoid GenerateCaptionAsync()
    {
        var generated = await GenerateCaptionTextAsync();
        if (!string.IsNullOrWhiteSpace(generated))
        {
            _caption = generated;
            if (_captionInputField != null)
            {
                _captionInputField.text = _caption;
            }
        }
    }

    private async UniTask<string> GenerateCaptionTextAsync()
    {
        if (_isGeneratingCaption)
        {
            return null;
        }

        if (_audioClip == null)
        {
            Toast.Instance?.Show("Record or pick audio first.");
            return null;
        }

        _isGeneratingCaption = true;
        if (_btnGenerateCaption != null) _btnGenerateCaption.interactable = false;
        var useGlobalLoadView = _captionSubdialogue == null || !_captionSubdialogue.gameObject.activeInHierarchy;
        if (useGlobalLoadView)
        {
            LoadView.Instance?.Show();
        }
        var tempWavPath = Path.Combine(Path.GetTempPath(), $"MirageXR_AudioCaption_{Guid.NewGuid():N}.wav");
        LearningExperienceEngine.NewDataModel.IArtificialIntelligenceManager aiManager = null;
        try
        {
            aiManager = RootObject.Instance?.LEE?.ArtificialIntelligenceManager;
            if (aiManager == null)
            {
                CaptionGenerationUiHelper.ShowError("Caption Generation Failed", "AI service is not available.", null);
                return null;
            }

            await SaveLoadAudioUtilities.SaveAsync(tempWavPath, _audioClip);
            if (!File.Exists(tempWavPath))
            {
                CaptionGenerationUiHelper.ShowError("Caption Generation Failed", "Could not export audio for caption generation.", null);
                return null;
            }

            var bytes = await File.ReadAllBytesAsync(tempWavPath);
            var sttModel = aiManager.GetSttModels()?.FirstOrDefault()?.ApiName ?? "openai";
            var transcript = await aiManager.ConvertSpeechToTextAsync(bytes, "audio.wav", "audio/wav", sttModel);

            if (!string.IsNullOrWhiteSpace(transcript))
            {
                return transcript.Trim();
            }

            CaptionGenerationUiHelper.ShowError("Caption Generation Failed", "Could not generate captions for this audio.", aiManager);
            return null;
        }
        catch (Exception ex)
        {
            AppLog.LogError($"[AudioEditorSpatialView] Failed generating audio caption: {ex.Message}");
            CaptionGenerationUiHelper.ShowError("Caption Generation Failed", "Failed generating audio captions.", aiManager, ex);
            return null;
        }
        finally
        {
            if (useGlobalLoadView)
            {
                LoadView.Instance?.Hide();
            }
            _isGeneratingCaption = false;
            if (_btnGenerateCaption != null) _btnGenerateCaption.interactable = true;
            try
            {
                if (File.Exists(tempWavPath))
                {
                    File.Delete(tempWavPath);
                }
            }
            catch
            {
                // Ignore temp cleanup failure
            }
        }
    }

    protected override void OnAccept()
    {
        OnAcceptAsync().Forget();
    }

    private async UniTask OnAcceptAsync()
    {
        if (_isSaving)
        {
            return;
        }

        var existingFileModel = _audioContent?.ContentData?.Audio;
        var prevLocation = _audioContent?.Location;
        var hasExistingAudio = IsContentUpdate && existingFileModel != null && existingFileModel.Id != Guid.Empty;

        if (!_audioClip && !hasExistingAudio)
        {
            AppLog.LogWarning("The audio has not been recorded");
            Toast.Instance?.Show("The audio has not been recorded.");
            return;
        }

        _isSaving = true;
        if (_btnAccept != null) _btnAccept.interactable = false;

        try
        {
            var activityId = RootObject.Instance.LEE.ActivityManager.ActivityId;
            var shouldUploadNewFile = _audioWasChanged || !hasExistingAudio;
            var fileId = Guid.NewGuid();

            _audioContent = CreateContent<AudioContentData>(ContentType.Audio);
            _audioContent.ContentData.Is3dSound = _toggle3D.isOn;
            _audioContent.ContentData.IsLooped = _toggleLoop.isOn;
            _audioContent.ContentData.SoundRange = Mathf.Clamp(_currentRangeValue, MIN_RANGE, MAX_RANGE);
            var caption = _captionSubdialogue != null
                ? _caption
                : (_captionInputField != null ? _captionInputField.text : _caption);
            _audioContent.ContentData.Caption = string.IsNullOrWhiteSpace(caption) ? null : caption.Trim();

            if (IsContentUpdate && prevLocation != null)
            {
                _audioContent.Location = prevLocation;
            }

            if (shouldUploadNewFile)
            {
                await SaveAudioAsync(activityId, _audioContent.Id, fileId);
                _audioContent.ContentData.Audio = await RootObject.Instance.LEE.AssetsManager.CreateFileAsync(activityId, _audioContent.Id, fileId);
            }
            else
            {
                _audioContent.ContentData.Audio = existingFileModel;
            }

            if (IsContentUpdate)
            {
                RootObject.Instance.LEE.ContentManager.UpdateContent(_audioContent);
            }
            else
            {
                RootObject.Instance.LEE.ContentManager.AddContent(_audioContent);
            }

            if (shouldUploadNewFile)
            {
                try
                {
                    await RootObject.Instance.LEE.AssetsManager.UploadFileAsync(activityId, _audioContent.Id, fileId);
                }
                catch (Exception ex)
                {
                    AppLog.LogError($"[AudioEditorSpatialView] Failed to upload audio file: {ex.Message}");
                    Toast.Instance?.Show("Audio saved locally, but upload failed.");
                }
            }

            Close();
        }
        finally
        {
            _isSaving = false;
            if (_btnAccept != null) _btnAccept.interactable = true;
        }
    }

    private async UniTask SaveAudioAsync(Guid activityId, Guid contentId, Guid fileId)
    {
        if (_audioClip == null || _audioContent == null)
        {
            return;
        }

        var folder = RootObject.Instance.LEE.AssetsManager.GetContentFileFolderPath(activityId, contentId, fileId);
        Directory.CreateDirectory(folder);
        var filePath = Path.Combine(folder, "audio.wav");
        if (File.Exists(filePath))
        {
            File.Delete(filePath);
        }
        await SaveLoadAudioUtilities.SaveAsync(filePath, _audioClip);
    }

    private void OnToggleTriggerValueChanged(bool value)
    {
        //_objJumpToStep.SetActive(value);
    }
}
