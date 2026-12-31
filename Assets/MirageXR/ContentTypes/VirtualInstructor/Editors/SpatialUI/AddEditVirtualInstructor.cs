using System;
using System.Linq;
using Cysharp.Threading.Tasks;
using LearningExperienceEngine.DataModel;
using MirageXR;
using TMPro;
using UnityEngine;
using UnityEngine.Serialization;
using UnityEngine.UI;
using AIModel = LearningExperienceEngine.DataModel.AIModel;

public class AddEditVirtualInstructor : EditorSpatialView   //TODO: rename to VirtualInstructorViewSpatial
{
    // Btn
    [FormerlySerializedAs("ClosePanelBtn")]
    [Header("Buttons")]
    [SerializeField] private Button closePanelBtn;
    [SerializeField] private Button settingsBtn; 
    [SerializeField] private GallerySelectionElement characterModelSelectionElement;
    [SerializeField] private Button replaceCharacterModelBtn;
    [SerializeField] private Button[] communicationSettingBtns;
    [FormerlySerializedAs("animationSettingBtn")]
    [SerializeField] private Button animationSettingBtnA;
    [SerializeField] private Button animationSettingBtnB;
    [SerializeField] private Button pathSettingBtn;
    [SerializeField] private Button promptVI;
    [SerializeField] private Button voicesVI;
    [SerializeField] private Button modelVI;
    [SerializeField] private Button languageVI;

    // Panels
    [Header("Panels")]
    [SerializeField] private GameObject settingsPanel;
    [SerializeField] private ReplaceModel avatarModelSettingPanel; 
    [SerializeField] private GameObject communicationSettingPanel;
    [SerializeField] private GameObject animationSettingPanel;
    [SerializeField] private GameObject pathSettingPanel;
    [SerializeField] private ListItemBoxPicker[] _listItemBoxPickers;
    
    [Header("Background and Shadow resizing")]
    [SerializeField] private RectTransform background;
    [SerializeField] private RectTransform shadow;
    [SerializeField] private RectTransform content;

    [Header("Communication Settings ")] 
    [SerializeField] private GameObject ai; 
    [SerializeField] private GameObject audioRecoding;
    [SerializeField] private GameObject noSpeech;
    
    [Header ("Path Settings")]
    [SerializeField] private TMP_Text pathSettingText;
    
    [Header ("Animation Setting")]
    [SerializeField] private TMP_Text animationSettingTextWithOutImage;
    [SerializeField] private TMP_Text animationSettingTextWithImage;
    [SerializeField] private GameObject animationWithImage;
    [SerializeField] private GameObject animationWithOutImage;
    
    [Header ("Interaction Settings")]
    [SerializeField] private Toggle interactionSettingToggleClosed;
    [SerializeField] private Toggle interactionSettingToggleOpen;
    [SerializeField] private GameObject interactionSettingOpen;
    [SerializeField] private GameObject interactionSettingClose;

    [Header("AI Settings")] 
    [SerializeField] private TMP_Text aiPrompt;
    [SerializeField] private TMP_Text aiVoice;
    [SerializeField] private TMP_Text aiModel;
    [SerializeField] private TMP_Text aiLanguage;

    [Header("Prefabs")] 
    [SerializeField] private ContextPrompt contextPromptPrefab;
    [SerializeField] private SpatialAILanguageModel languageModelPrefab;
    [SerializeField] private SpatialUiAiSpeechToTextModel speechToTextModelPrefab;
    [SerializeField] private SpatialUiAiTextToSpeechModel textToSpeechModelPrefab;

    [Header("Configuration Checkboxes")]
    [SerializeField] private Toggle _togglePersistentThread;
    [SerializeField] private Toggle _toggleLiveVoice;
    [SerializeField] private Toggle _toggleStartConversation;
    [SerializeField] private Toggle _toggleFollowUser;
    [SerializeField] private Toggle _toggleEyesFollowUser;
    [SerializeField] private Toggle _toggleStandOnFloorPlane;

    private Content<InstructorContentData> _instructorContentData;

	private string _triggers = String.Empty; // todo
    private string _availableTriggers = String.Empty; // todo

    private string _animationClip = "Idle";
    private string _characterName = "Hanna";
    private bool _useReadyPlayerMe = false;
    private string _characterModelUrl = "";
    private string _pathSetting = "No Path"; // todo
    private string _prompt = "Provide a concise answer to the question.";
    private string _voiceInstruction = string.Empty;

    private AIModel _languageModel;
    private AIModel _speechToTextModel;
    private AIModel _textToSpeechModel;
    
    public override void Initialization(Action<PopupBase> onClose, params object[] args)
    {   
        base.Initialization(onClose, args);
        _instructorContentData = Content as Content<InstructorContentData>;

        settingsBtn.onClick.AddListener(OpenSettingsPanel);
        characterModelSelectionElement.GalleryElementSelectionStarted += OpenCharacterModelSettingPanel;
        replaceCharacterModelBtn.onClick.AddListener(OpenCharacterModelSettingPanel);

        characterModelSelectionElement.Thumbnail.ThumbnailProvider = RootObject.Instance.AvatarLoadManager;

        foreach (var communicationSettingBtn in communicationSettingBtns)
        {
            communicationSettingBtn.onClick.AddListener(OpenCommunicationSettingPanel);
        }

        _languageModel = RootObject.Instance.LEE.ArtificialIntelligenceManager.GetLlmModels()?.FirstOrDefault();
        _speechToTextModel = RootObject.Instance.LEE.ArtificialIntelligenceManager.GetSttModels()?.FirstOrDefault();
        _textToSpeechModel = InstructorRealtimeVoiceController.SelectPreferredTtsModel(
            RootObject.Instance.LEE.ArtificialIntelligenceManager.GetTtsModels());

        animationSettingBtnA.onClick.AddListener(OpenAnimationSettingPanel);
        animationSettingBtnB.onClick.AddListener(OpenAnimationSettingPanel);
        pathSettingBtn.onClick.AddListener(OpenPathSettingPanel);
        promptVI.onClick.AddListener(OpenPromptPanel);
        voicesVI.onClick.AddListener(OpenTextToSpeechPanel);
        modelVI.onClick.AddListener(OpenLanguageModelPanel);
        languageVI.onClick.AddListener(OpenSpeechToTextModelPanel);
        interactionSettingToggleOpen.onValueChanged.AddListener(SetInteractionSettingsActive);
        interactionSettingToggleClosed.onValueChanged.AddListener(SetInteractionSettingsActive);
        avatarModelSettingPanel.CharacterModelSelected += OnAvatarModelSelected;

        EnsureTogglesInitialized();

        if (IsContentUpdate && _instructorContentData?.ContentData != null)
        {
            var data = _instructorContentData.ContentData;
            _voiceInstruction = data.VoiceInstruction ?? string.Empty; 
            UpdatePrompt(data.Prompt);
            SetAITextToSpeechModel(data.TextToSpeechModel, _voiceInstruction);
            SetAISpeechToTextModel(data.SpeechToTextModel);
            SetAILanguageModel(data.LanguageModel);
            UpdateName(data.CharacterName);
            UpdateAnimationSetting(data.AnimationClip);

            if (_togglePersistentThread != null) _togglePersistentThread.isOn = data.PersistentThread == true;
            if (_toggleLiveVoice != null) _toggleLiveVoice.isOn = data.LiveVoice;
            if (_toggleStartConversation != null) _toggleStartConversation.isOn = data.StartConversation == true;
            if (_toggleFollowUser != null) _toggleFollowUser.isOn = data.FollowUser;
            if (_toggleEyesFollowUser != null) _toggleEyesFollowUser.isOn = data.EyesFollowUser;
            if (_toggleStandOnFloorPlane != null) _toggleStandOnFloorPlane.isOn = data.StandOnFloorPlane;

            if (data.UseReadyPlayerMe && !string.IsNullOrEmpty(data.CharacterModelUrl))
            {
                string avatarId = AvatarLoadUtils.GetId(data.CharacterModelUrl);
                if (!string.IsNullOrEmpty(avatarId) && !avatarId.Equals("DefaultAvatar", StringComparison.OrdinalIgnoreCase))
                {
                    if (RootObject.Instance?.AvatarLibraryManager != null && !RootObject.Instance.AvatarLibraryManager.Contains(avatarId))
                    {
                        RootObject.Instance.AvatarLibraryManager.Add(avatarId);
                    }
                }
                OnAvatarModelSelected(avatarId);
            }
        }
        else
        {
            if (_toggleLiveVoice != null) _toggleLiveVoice.isOn = false;
            if (_toggleStandOnFloorPlane != null) _toggleStandOnFloorPlane.isOn = true;
        }
    }

    protected override void OnAccept()
    {
        SaveAndCloseAsync().Forget();
    }

    private async UniTaskVoid SaveAndCloseAsync()
    {
        EnsureTogglesInitialized();
        string threadId = null;
        string assistantId = null;
        bool isPersistent = _togglePersistentThread != null && _togglePersistentThread.isOn;
        bool isLiveVoice = _toggleLiveVoice != null && _toggleLiveVoice.isOn;
        bool needsReinitialization = false;
        bool liveVoiceChanged = false;

        if (IsContentUpdate && _instructorContentData?.ContentData != null)
        {
            var prevData = _instructorContentData.ContentData;
            threadId = prevData.ThreadId;
            assistantId = prevData.AssistantId;

            bool promptChanged = prevData.Prompt != _prompt;
            bool nameChanged = prevData.CharacterName != _characterName;
            bool modelChanged = prevData.LanguageModel?.ApiName != _languageModel?.ApiName;
            bool toggledToPersistent = (prevData.PersistentThread != true) && isPersistent;
            liveVoiceChanged = prevData.LiveVoice != isLiveVoice;

            if (promptChanged || nameChanged || modelChanged || toggledToPersistent)
            {
                needsReinitialization = true;
            }
        }
        else
        {
            needsReinitialization = true;
        }

        var saveAction = InstructorRealtimeVoiceController.DeterminePersistentThreadSaveAction(
            isPersistent,
            isLiveVoice,
            needsReinitialization,
            liveVoiceChanged,
            threadId,
            assistantId);

        if (saveAction == PersistentThreadSaveAction.ClearIds)
        {
            threadId = null;
            assistantId = null;
        }
        else if (saveAction == PersistentThreadSaveAction.InitializeRestThread)
        {
            if (needsReinitialization ||
                liveVoiceChanged ||
                InstructorRealtimeVoiceController.IsRealtimeThreadId(threadId) ||
                InstructorRealtimeVoiceController.IsRealtimeAssistantId(assistantId))
            {
                threadId = null;
                assistantId = null;
            }

            try
            {
                var aiManager = RootObject.Instance.LEE.ArtificialIntelligenceManager;
                var lee = RootObject.Instance.LEE;
                var initResp = await aiManager.InitializeInstructorAsync(
                    _characterName,
                    _prompt,
                    _languageModel?.ApiName,
                    lee?.ActivityManager?.Activity?.Id.ToString(),
                    lee?.StepManager?.CurrentStep?.Id.ToString(),
                    null,
                    "editmode",
                    this.GetCancellationTokenOnDestroy());
                if (initResp != null)
                {
                    threadId = initResp.ThreadId;
                    assistantId = initResp.AssistantId;
                }
                else
                {
                    var err = !string.IsNullOrWhiteSpace(aiManager.LastErrorMessage)
                        ? aiManager.LastErrorMessage
                        : "The server did not respond in time.";
                    Toast.Instance?.Show($"Saved, but Virtual Instructor initialization failed: {err} It will retry when used.");
                }
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception ex)
            {
                Debug.LogError($"[AddEditVirtualInstructor] Failed to pre-initialize persistent thread: {ex.Message}");
                Toast.Instance?.Show($"Saved, but Virtual Instructor initialization failed: {ex.Message} It will retry when used.");
            }
        }

        _instructorContentData = CreateContent<InstructorContentData>(ContentType.Instructor);
        _instructorContentData.Location = new Location { Position = new Vector3(-0.4f, -1.2f, 0), Rotation = new Vector3(0, 180, 0), Scale = Vector3.one };
        _instructorContentData.ContentData.AnimationClip = _animationClip;
        _instructorContentData.ContentData.CharacterName = _characterName;
        _instructorContentData.ContentData.UseReadyPlayerMe = _useReadyPlayerMe;
        _instructorContentData.ContentData.CharacterModelUrl = _characterModelUrl;
        _instructorContentData.ContentData.Prompt = _prompt;
        _instructorContentData.ContentData.LanguageModel = _languageModel;
        _instructorContentData.ContentData.SpeechToTextModel = _speechToTextModel;
        _instructorContentData.ContentData.TextToSpeechModel = _textToSpeechModel;
        _instructorContentData.ContentData.VoiceInstruction = _voiceInstruction;

        _instructorContentData.ContentData.PersistentThread = isPersistent;
        _instructorContentData.ContentData.LiveVoice = isLiveVoice;
        _instructorContentData.ContentData.ThreadId = threadId;
        _instructorContentData.ContentData.AssistantId = assistantId;
        _instructorContentData.ContentData.StartConversation = _toggleStartConversation != null && _toggleStartConversation.isOn;
        _instructorContentData.ContentData.FollowUser = _toggleFollowUser != null && _toggleFollowUser.isOn;
        _instructorContentData.ContentData.EyesFollowUser = _toggleEyesFollowUser != null && _toggleEyesFollowUser.isOn;
        _instructorContentData.ContentData.StandOnFloorPlane = _toggleStandOnFloorPlane == null || _toggleStandOnFloorPlane.isOn;

        if (IsContentUpdate)
        {
            RootObject.Instance.LEE.ContentManager.UpdateContent(_instructorContentData);
        }
        else
        {
            RootObject.Instance.LEE.ContentManager.AddContent(_instructorContentData);
        }

        Close();
    }

    private void OpenLanguageModelPanel()
    {
        ResetPanel(); 
        PopupsViewer.Instance.Show(languageModelPrefab, GetWorldPosition(), _languageModel, (Action<AIModel>)SetAILanguageModel);
    }

    private void OpenSpeechToTextModelPanel()
    {
        ResetPanel(); 
        PopupsViewer.Instance.Show(speechToTextModelPrefab, GetWorldPosition(), _speechToTextModel, (Action<AIModel>)SetAISpeechToTextModel);
    }

    private void OpenTextToSpeechPanel()
    {
        ResetPanel(); 
        PopupsViewer.Instance.Show(textToSpeechModelPrefab, GetWorldPosition(), _textToSpeechModel, (Action<AIModel, string>)SetAITextToSpeechModel, _voiceInstruction);
    }

    private void OpenPromptPanel()
    {
        ResetPanel();
        PopupsViewer.Instance.Show(contextPromptPrefab, GetWorldPosition(), _prompt, (Action<string>)UpdatePrompt);
    }

    private void OnEnable()
    {
        foreach (var listItemBoxPicker in _listItemBoxPickers)
        {
            listItemBoxPicker.OnToggleSelected += HandleToggleSelection;
        }
    }

    private void OnDisable()
    {
        foreach (var listItemBoxPicker in _listItemBoxPickers)
        {
            listItemBoxPicker.OnToggleSelected -= HandleToggleSelection;
        }
    }

    private void HandleToggleSelection(Toggle toggle, ListItemBoxPicker sender)
    {
        switch (sender.gameObject.name)
        {
            case "PathSetting":
                UpdatePathSetting(toggle.name);
                break;
            case "Animation":
                UpdateAnimationSetting(toggle.name);
                break;
            case "CommunicationSettings":
                UpdateCommunicationSettings(toggle.name);
                break;
        }
    }

    private void UpdateCommunicationSettings(string modeName)
    {
        switch (modeName)
        {
            case "AI":
                ai.SetActive(true);
                audioRecoding.SetActive(false);
                noSpeech.SetActive(false);
                break;
            case "AudioRecording":
                ai.SetActive(false);
                audioRecoding.SetActive(true);
                noSpeech.SetActive(false);
                break;
            case "NoSpeech":
                ai.SetActive(false);
                audioRecoding.SetActive(false);
                noSpeech.SetActive(true);
                break;
        }
    }

    private void UpdateAnimationSetting(string animationName)
    {
        switch (animationName)
        {
             case "Idle": 
                 animationWithOutImage.SetActive(true);
                 animationWithImage.SetActive(false);
                 _animationClip = "Idle";
                 animationSettingTextWithOutImage.text = "Idle";
                 break;
             case "Point": 
                 animationWithOutImage.SetActive(true);
                 animationWithImage.SetActive(false);
                 animationSettingTextWithOutImage.text = _animationClip = "Point";
                 break;
             case "Walk": 
                 animationWithOutImage.SetActive(true);
                 animationWithImage.SetActive(false);
                 animationSettingTextWithOutImage.text = _animationClip = "Walk";
                 break;
             case "Hello": 
                 animationWithOutImage.SetActive(true);
                 animationWithImage.SetActive(false);
                 animationSettingTextWithOutImage.text = _animationClip = "Hello";
                 break;
             case "Bye": 
                 animationWithOutImage.SetActive(true);
                 animationWithImage.SetActive(false);
                 animationSettingTextWithOutImage.text = _animationClip = "Bye";
                 break;
             case "Sitting": 
                 animationWithOutImage.SetActive(true);
                 animationWithImage.SetActive(false);
                 animationSettingTextWithOutImage.text = _animationClip = "Sitting";
                 break;
             case "ThumbUp": 
                 animationWithOutImage.SetActive(true);
                 animationWithImage.SetActive(false);
                 animationSettingTextWithOutImage.text = _animationClip = "Thumb Up";
                 break;
             case "ThumbDown": 
                 animationWithOutImage.SetActive(true);
                 animationWithImage.SetActive(false);
                 animationSettingTextWithOutImage.text = _animationClip = "Hello";
                 break;
             case "Writing": 
                 animationWithOutImage.SetActive(true);
                 animationWithImage.SetActive(false);
                 animationSettingTextWithOutImage.text = _animationClip = "Writing";
                 break;
             case "ImageDisplay":
                 animationWithOutImage.SetActive(false);
                 animationWithImage.SetActive(true);
                 animationSettingTextWithImage.text = _animationClip = "Image display";
                 break;
             case "ImagePresentation": 
                 animationWithOutImage.SetActive(false);
                 animationWithImage.SetActive(true);
                 animationSettingTextWithImage.text = _animationClip = "Image presentation";
                 break;
             }
    }

    private void UpdatePathSetting(string modeName)
    {
        switch (modeName)
        {
          case "NoPath":
              pathSettingText.text = _pathSetting = "No Path";
              break; 
        }
    }

    private void OpenCharacterModelSettingPanel()
    {
        ResetPanel();
        avatarModelSettingPanel.gameObject.SetActive(true);
    }

	private void OnAvatarModelSelected(string characterModelId)
	{
        if (string.IsNullOrEmpty(characterModelId)) return;
        _useReadyPlayerMe = true;
        _characterModelUrl = AvatarLoadUtils.IdToModelUrl(characterModelId);
        if (characterModelSelectionElement != null)
        {
            var thumbnail = characterModelSelectionElement.Thumbnail ?? characterModelSelectionElement.GetComponent<ThumbnailView>();
            if (thumbnail != null)
            {
                if (thumbnail.ThumbnailProvider == null && RootObject.Instance != null)
                {
                    thumbnail.ThumbnailProvider = RootObject.Instance.AvatarLoadManager;
                }
                thumbnail.ElementId = characterModelId;
            }
        }
	}

	private void OpenCommunicationSettingPanel()
    {
        ResetPanel();
        communicationSettingPanel.SetActive(true);
    }
    private void OpenSettingsPanel()
    {
        ResetPanel();
        settingsPanel.SetActive(true);
    }
    private void OpenAnimationSettingPanel()
    {
        ResetPanel();
        animationSettingPanel.SetActive(true);

    }

    private void OpenPathSettingPanel()
    {
        ResetPanel();
        pathSettingPanel.SetActive(true);
    }

    private void ResetPanel()
    {
         settingsPanel.SetActive(false);
         avatarModelSettingPanel.gameObject.SetActive(false); 
         communicationSettingPanel.SetActive(false);
         animationSettingPanel.SetActive(false);
         pathSettingPanel.SetActive(false);
    }

    private void SetInteractionSettingsActive(bool active)
    {
        interactionSettingOpen.SetActive(active);
        interactionSettingClose.SetActive(!active); 
        interactionSettingToggleOpen.isOn = active;
        interactionSettingToggleClosed.isOn = active;
    }

    public void UpdateName(string characterName)
    {
        _characterName = characterName;
    }

    private void UpdatePrompt(string prompt)
    {
        _prompt = prompt;
        aiPrompt.text =  prompt.Length > 14 ? prompt.Substring(0, 14) : prompt; 
    }

    private void SetAILanguageModel(AIModel model)
    {
        _languageModel = model;
        aiModel.text = model.Name;
    }

    private void SetAISpeechToTextModel(AIModel model)
    {
        _speechToTextModel = model;
        aiLanguage.text = model.Name; 
    }

    private void SetAITextToSpeechModel(AIModel model, string voiceInstruction)
    {
        _textToSpeechModel = model;
        _voiceInstruction = voiceInstruction;
        aiVoice.text = model.Name;
    }

    private void EnsureTogglesInitialized()
    {
        if (_togglePersistentThread == null) _togglePersistentThread = FindToggleInContent("Persistent thread");
        if (_toggleLiveVoice == null) _toggleLiveVoice = FindToggleInContent("Live Voice");
        if (_toggleStartConversation == null) _toggleStartConversation = FindToggleInContent("Start conversation immediately");
        if (_toggleFollowUser == null) _toggleFollowUser = FindToggleInContent("Follow user");
        if (_toggleEyesFollowUser == null) _toggleEyesFollowUser = FindToggleInContent("Eyes follow user");
        if (_toggleStandOnFloorPlane == null) _toggleStandOnFloorPlane = FindToggleInContent("Stand on floor plane");
    }

    private Toggle FindToggleInContent(string label)
    {
        if (content == null) return null;
        var texts = content.GetComponentsInChildren<TMP_Text>(true);
        foreach (var text in texts)
        {
            if (text.text.Equals(label, StringComparison.OrdinalIgnoreCase))
            {
                var toggle = text.transform.parent != null ? text.transform.parent.GetComponentInChildren<Toggle>(true) : null;
                if (toggle != null) return toggle;
            }
        }
        return null;
    }
}
