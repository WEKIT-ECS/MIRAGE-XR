using LearningExperienceEngine;
using DG.Tweening;
using MirageXR;
using System;
using System.Collections;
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

public class AudioEditorView : PopupEditorBase
{
    public class IntHolder : ObjectHolder<int> { }

    private const float DEFAULT_RANGE = 3.0f;
    private const float MIN_RANGE = 0.0f;
    private const float MAX_RANGE = 10.0f;
    private const float REWIND_VALUE = 10f;
    private const float HIDED_SIZE = 100f;
    private const float HIDE_ANIMATION_TIME = 0.5f;

    private const string AUDIO_FILE_EXTENSION_WAV = "wav";
    private const string AUDIO_FILE_EXTENSION_MP3 = "mp3";

    private float _currentRangeValue;

    public override ContentType editorForType => ContentType.Audio;

    [SerializeField] private Button _btnAudioSettings;
    [SerializeField] private Button _btnMicRecording;
    [SerializeField] private Button _btnMicReRecording;
    [SerializeField] private Button _btnDeviceFolder;
    [SerializeField] private Button _btnDeviceFolderPlayAudioPanel;
    [SerializeField] private Button _btnRecord;
    [SerializeField] private Button _btnStop;
    [SerializeField] private Button _btnPlay;
    [SerializeField] private Button _btnPause;
    [SerializeField] private Button _btnRewindBack;
    [SerializeField] private Button _btnRewindForward;

    [SerializeField] private Toggle _toggle3D;
    //[SerializeField] private Toggle _toggle2D;
    [SerializeField] private Toggle _toggleLoop;
    [SerializeField] private Button _btnIncreaseRange;
    [SerializeField] private Button _btnDecreaseRange;
    [SerializeField] private Toggle _toggleTrigger;
    [SerializeField] private GameObject _objJumpToStep;

    [SerializeField] private TMP_Text _txtSliderRangeValue;
    [SerializeField] private GameObject _panelRange;
    [SerializeField] private ClampedScrollRect _clampedScrollJumpToStep;
    [SerializeField] private GameObject _templatePrefab;
    [Space]
    [SerializeField] private TMP_Text _txtTimer;
    [SerializeField] private Slider _sliderPlayer;
    [SerializeField] private Image _imgRecordingIcon;
    [SerializeField] private CanvasGroup _groupPlayControls;
    [Space]
    [SerializeField] private TMP_Text _txtTimerFrom;
    [SerializeField] private TMP_Text _txtTimerTo;
    [Space]
    [Header("Panels:")]
    [SerializeField] private GameObject _panelRecordControls;
    [SerializeField] private GameObject _panelAudioSettings;
    [SerializeField] private GameObject _panelBottomButtons;
    [Space]
    [SerializeField] private GameObject _topContainer;
    [SerializeField] private GameObject _topContainerPlayAudio;
    [Space]
    [SerializeField] private Button _btnArrow;
    [SerializeField] private RectTransform _panel;
    [SerializeField] private GameObject _arrowDown;
    [SerializeField] private GameObject _arrowUp;
    [Space]
    [Header("Captions:")]
    [SerializeField] private Button _btnAddCaption;
    [SerializeField] private GameObject _mainPanel;
    [SerializeField] private GameObject _captionEditorPanel;
    [SerializeField] private TMP_InputField _captionInputField;
    [SerializeField] private Button _btnGenerateCaption;
    [SerializeField] private Button _btnCaptionEditorDone;
    [SerializeField] private Button _btnCaptionEditorBack;
    [Space]
    [SerializeField] private AudioSource _audioSource;

    private AudioClip _audioClip;
    private string _fileName;
    private Coroutine _updateSliderPlayerCoroutine;
    private Coroutine _updateRecordTimerCoroutine;
    private float _recordStartTime;
    private int _scrollRectStep;
    private string[] _audioFileType;
    private Content<AudioContentData> _audioContent;
    private bool _audioRecordedOrPicked;
    private bool _isSaving;
    private bool _isGeneratingCaption;
    private string _caption = string.Empty;
    private MobileCaptionSubdialogue _captionSubdialogue;

    private string _inputTriggerStepNumber = string.Empty;

    public override void Initialization(Action<PopupBase> onClose, params object[] args)
    {
        _showBackground = false;
        base.Initialization(onClose, args);

        _audioContent = Content as Content<AudioContentData>;

        _toggle3D.isOn = false;
        _toggleLoop.isOn = false;
        _currentRangeValue = DEFAULT_RANGE;
        _txtSliderRangeValue.text = DEFAULT_RANGE.ToString("0");

        _panelRange.SetActive(false);
        _topContainer.SetActive(true);
        _topContainerPlayAudio.SetActive(false); 
        _panelRecordControls.SetActive(false);
        _panelBottomButtons.SetActive(false);
        _panelAudioSettings.SetActive(true);

        _btnAudioSettings.onClick.AddListener(OnOpenAudioSettings);
        _btnMicRecording.onClick.AddListener(OnOpenRecordControlsPanel);
        _btnMicReRecording.onClick.AddListener(OnOpenRecordControlsPanel);
        _btnDeviceFolder.onClick.AddListener(OnOpenDeviceFolder);
        _btnDeviceFolderPlayAudioPanel.onClick.AddListener(OnOpenDeviceFolder);

        _btnRecord.onClick.AddListener(OnRecordStarted);
        _btnStop.onClick.AddListener(OnRecordStopped);
        _btnPlay.onClick.AddListener(OnPlayingStarted);
        _btnPause.onClick.AddListener(OnPlayingPaused);
        _btnRewindBack.onClick.AddListener(OnRewindBack);
        _btnArrow.onClick.AddListener(OnArrowButtonPressed);
        _btnRewindForward.onClick.AddListener(OnRewindForward);
        _btnIncreaseRange.onClick.AddListener(OnIncreaseRange);
        _btnDecreaseRange.onClick.AddListener(OnDecreaseRange);
        if (_toggleTrigger != null)
        {
            _toggleTrigger.onValueChanged.AddListener(OnToggleTriggerValueChanged);
        }
        if (_btnAddCaption != null) _btnAddCaption.onClick.AddListener(() => _captionSubdialogue?.OpenEditor(_caption));

        _caption = _audioContent?.ContentData?.Caption ?? string.Empty;
        _captionSubdialogue = new MobileCaptionSubdialogue(
            _captionEditorPanel,
            _captionInputField,
            _btnGenerateCaption,
            _btnCaptionEditorDone,
            _btnCaptionEditorBack,
            new[] { _mainPanel },
            GenerateCaptionTextAsync,
            updatedCaption => _caption = updatedCaption ?? string.Empty);
        _captionSubdialogue.SetCaption(_caption);

        _sliderPlayer.minValue = 0;
        _sliderPlayer.maxValue = 1f;
        _sliderPlayer.onValueChanged.AddListener(OnSliderPlayerValueChanged);
        if (_clampedScrollJumpToStep != null)
        {
            _clampedScrollJumpToStep.onItemChanged.AddListener(OnItemJumpToStepChanged);
        }

        _toggle3D.onValueChanged.AddListener(On3DSelected);
        
        _audioFileType = new string[] { NativeFilePicker.ConvertExtensionToFileType(AUDIO_FILE_EXTENSION_WAV),
            NativeFilePicker.ConvertExtensionToFileType(AUDIO_FILE_EXTENSION_MP3) };
        

        //var steps = activityManager.ActionsOfTypeAction;
        //var stepsCount = steps.Count;
        //InitClampedScrollRect(_clampedScrollJumpToStep, _templatePrefab, stepsCount, stepsCount.ToString());

        if (_audioContent != null)
        {
            _topContainer.SetActive(false);
            _topContainerPlayAudio.SetActive(true);
            LoadContent();
            if (_groupPlayControls != null)
            {
                _groupPlayControls.interactable = _audioClip != null;
            }

            OnClickRecordComplete();
        }
        else
        {
            _topContainer.SetActive(true);
            _topContainerPlayAudio.SetActive(false);
            if (_groupPlayControls != null)
            {
                _groupPlayControls.interactable = false;
            }
        }
        
        /*if (_content != null && !string.IsNullOrEmpty(_content.url))
        {
            _topContainer.SetActive(false);
            _topContainerPlayAudio.SetActive(true);
            LoadContent();
            _groupPlayControls.interactable = true;
            var trigger = _step.triggers.Find(tr => tr.id == _content.poi);
            if (trigger != null)
            {
                _inputTriggerStepNumber = trigger.value;
                _scrollRectStep = int.Parse(_inputTriggerStepNumber) - 1;
                _toggleTrigger.isOn = true;
            }
            OnClickRecordComplete();
        }
        else
        {
            _fileName = $"MirageXR_Audio_{DateTime.Now.ToFileTimeUtc()}.wav";
            _groupPlayControls.interactable = false;

            _topContainer.SetActive(true);
            _topContainerPlayAudio.SetActive(false);
        }
*/
        _fileName = $"MirageXR_Audio_{DateTime.Now.ToFileTimeUtc()}.wav";
        SetPlayerActive(true);
        UpdateSliderPlayerAndTimer();
        RootView_v2.Instance.HideBaseView();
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
        _captionSubdialogue = null;
        if (_audioClip)
        {
            Destroy(_audioClip);
            _audioClip = null;
        }
        RootView_v2.Instance.ShowBaseView();
    }


    private void LoadContent()
    {
        if (_audioContent?.ContentData == null)
        {
            return;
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

        _toggle3D.isOn = _audioContent.ContentData.Is3dSound;
        _panelRange.SetActive(_toggle3D.isOn);
        _toggleLoop.isOn = _audioContent.ContentData.IsLooped;
        _txtSliderRangeValue.text = _audioContent.ContentData.SoundRange.ToString("00");
        _currentRangeValue = _audioContent.ContentData.SoundRange;
        _caption = _audioContent.ContentData.Caption ?? string.Empty;
        _captionSubdialogue?.SetCaption(_caption);
    }

    /*private void LoadContent()
    {
        _fileName = GetFileName(_content);
        var filePath = Path.Combine(activityManager.ActivityPath, _fileName);
        _audioClip = LearningExperienceEngine.SaveLoadAudioUtilities.LoadAudioFile(filePath);

        var parameters = _content.option.Split('#');
        if (parameters.Length == 3)
        {
            _toggle3D.isOn = parameters[0] == "3d";
            //_toggle2D.isOn = !_toggle3D.isOn;
            _panelRange.SetActive(_toggle3D.isOn);
            _toggleLoop.isOn = parameters[1] == "1";
            if (int.TryParse(parameters[2], out var value))
            {
                _txtSliderRangeValue.text = parameters[2];
                _currentRangeValue = value;
            }
        }
    }*/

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

    private static string GetFileName(LearningExperienceEngine.ToggleObject content)
    {
        const string httpPrefix = "http://";
        var fileName = content.url.StartsWith(httpPrefix) ? content.url.Remove(0, httpPrefix.Length) : content.url;
        return fileName;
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
        StartUpdateRecordTimer();
    }

    private void OnRecordStopped()
    {
        _recordStartTime = 0;
        SetPlayerActive(true);
        _audioClip = RootObject.Instance.LEE.MicrophoneManager.Stop();
        _audioRecordedOrPicked = _audioClip != null;
        _groupPlayControls.interactable = true;
        StopCoroutine(_updateRecordTimerCoroutine);
        
        OnClickRecordComplete();
        _topContainer.SetActive(false);
        _topContainerPlayAudio.SetActive(true);
    }

    private void OnClickRecordComplete()
    {
        _panelRecordControls.SetActive(false);
        _panelAudioSettings.SetActive(false);
        _txtTimerTo.text = ToTimeFormatMinutes(_audioClip != null ? _audioClip.length : 0f);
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
        _txtTimer.text = ToTimeFormat(0);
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
        _txtTimer.text = ToTimeFormat(Time.unscaledTime - _recordStartTime);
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
        _imgRecordingIcon.gameObject.SetActive(!value);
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
        _panelBottomButtons.SetActive(false);
        _panelAudioSettings.SetActive(true);

        if (_objJumpToStep != null)
        {
            _objJumpToStep.SetActive(false);
        }

    }

    private void OnOpenRecordControlsPanel()
    {
        _panelBottomButtons.SetActive(false);
        _panelAudioSettings.SetActive(false);
        _panelRecordControls.SetActive(true);
        _txtTimer.text = ToTimeFormat(0);
    }

    private void OnOpenDeviceFolder()
    {
        if (NativeFilePicker.IsFilePickerBusy())
        {
            return;
        }
        NativeFilePicker.PickFile(
            (path) =>
            {
                if (path == null)
                {
                    Debug.Log("Operation cancelled");
                }
                else
                {
                    Debug.Log("Picked file: " + path);
                    StartCoroutine(LoadAudioClip(path));
                }
            }, _audioFileType );
    }
    
    private IEnumerator LoadAudioClip(string path)
    {
        var ext = Path.GetExtension(path)?.ToLowerInvariant();
        var myAudioType = ext switch
        {
            ".mp3" => AudioType.MPEG,
            ".ogg" => AudioType.OGGVORBIS,
            ".m4a" => AudioType.ACC,
            ".aac" => AudioType.ACC,
            _ => AudioType.WAV
        };

        var correctedPath = path.StartsWith("file://", StringComparison.OrdinalIgnoreCase) ? path : "file://" + path;
        using var request = UnityWebRequestMultimedia.GetAudioClip(correctedPath, myAudioType);
        yield return request.SendWebRequest();

        if (request.result != UnityWebRequest.Result.Success)
        {
            Debug.LogError("Failed to load audio: " + request.error);
            yield break;
        }

        _audioClip = DownloadHandlerAudioClip.GetContent(request);
        if (_audioClip == null)
        {
            Debug.LogError("Failed to decode audio clip from: " + path);
            yield break;
        }

        _audioRecordedOrPicked = true;
        _recordStartTime = 0;
        SetPlayerActive(true);
        _groupPlayControls.interactable = true;
        OnClickRecordComplete();
        _topContainer.SetActive(false);
        _topContainerPlayAudio.SetActive(true);
    }

    // protected override void OnAccept()
    // {
    //     if (!_audioClip)
    //     {
    //         Toast.Instance.Show("The audio has not been recorded");
    //         return;
    //     }
    //
    //     var filePath = Path.Combine(activityManager.ActivityPath, _fileName);
    //     if (_content != null)
    //     {
    //         _fileName = GetFileName(_content);
    //
    //         if (File.Exists(filePath) && _audioClip != null)
    //         {
    //             LearningExperienceEngine.EventManager.DeactivateObject(_content);
    //             File.Delete(filePath);
    //         }
    //     }
    //     else
    //     {
    //         _content = augmentationManager.AddAugmentation(_step, GetOffset());
    //         _content.predicate = editorForType.GetPredicate();
    //     }
    //
    //     _content.option = _toggle3D.isOn ? "3d" : "2d";
    //     _content.option += _toggleLoop.isOn ? "#1" : "#0";
    //     _content.option += $"#{_txtSliderRangeValue.text}";
    //     _content.scale = 0.5f;
    //     _content.url = $"http://{_fileName}";
    //
    //     if (_toggleTrigger.isOn)
    //     {
    //         _step.AddOrReplaceArlemTrigger(LearningExperienceEngine.TriggerMode.Audio, LearningExperienceEngine.ActionType.Audio, _content.poi, _audioClip.length, _inputTriggerStepNumber);
    //     }
    //     else
    //     {
    //         _step.RemoveArlemTrigger(_content);
    //     }
    //
    //     LearningExperienceEngine.SaveLoadAudioUtilities.Save(filePath, _audioClip);
    //
    //     LearningExperienceEngine.EventManager.ActivateObject(_content);
    //
    //     base.OnAccept();
    //
    //     Close();
    // }

    private void OnArrowButtonPressed()
    {
        if (_arrowDown.activeSelf)
        {
            var hidedSize = HIDED_SIZE;
            _panel.DOAnchorPosY(-_panel.rect.height + hidedSize, HIDE_ANIMATION_TIME);
            _arrowDown.SetActive(false);
            _arrowUp.SetActive(true);
        }
        else
        {
            _panel.DOAnchorPosY(0.0f, HIDE_ANIMATION_TIME);
            _arrowDown.SetActive(true);
            _arrowUp.SetActive(false);
        }
    }

    private void OnToggleTriggerValueChanged(bool value)
    {
        if (_objJumpToStep != null)
        {
            _objJumpToStep.SetActive(value);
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
            var shouldUploadNewFile = _audioRecordedOrPicked || !hasExistingAudio;
            var fileId = Guid.NewGuid();

            _audioContent = CreateContent<AudioContentData>(ContentType.Audio);
            _audioContent.ContentData.Is3dSound = _toggle3D.isOn;
            _audioContent.ContentData.IsLooped = _toggleLoop.isOn;
            _audioContent.ContentData.SoundRange = Mathf.Clamp(_currentRangeValue, MIN_RANGE, MAX_RANGE);
            _audioContent.ContentData.Caption = string.IsNullOrWhiteSpace(_caption) ? null : _caption.Trim();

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
                    AppLog.LogError($"[AudioEditorView] Failed to upload audio file: {ex.Message}");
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
        LoadView.Instance?.Show();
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
            AppLog.LogError($"[AudioEditorView] Failed generating audio caption: {ex.Message}");
            CaptionGenerationUiHelper.ShowError("Caption Generation Failed", "Failed generating audio captions.", aiManager, ex);
            return null;
        }
        finally
        {
            LoadView.Instance?.Hide();
            _isGeneratingCaption = false;
            try
            {
                if (File.Exists(tempWavPath))
                {
                    File.Delete(tempWavPath);
                }
            }
            catch
            {
                // Ignore cleanup errors
            }
        }
    }
}
