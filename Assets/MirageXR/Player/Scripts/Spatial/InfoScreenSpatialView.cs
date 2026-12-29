using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using LearningExperienceEngine.DataModel;
using LearningExperienceEngine.NewDataModel.DTOs;
using System.Threading.Tasks;
using Cysharp.Threading.Tasks;
using TMPro;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.InputSystem.EnhancedTouch;
using UnityEngine.Splines;
using UnityEngine.UI;
using Activity = LearningExperienceEngine.DataModel.Activity;


#if VISION_OS
using Unity.PolySpatial.InputDevices;
using UnityEngine.InputSystem.LowLevel;
using Touch = UnityEngine.InputSystem.EnhancedTouch.Touch;
#endif

namespace MirageXR
{
    public class InfoScreenSpatialView : MonoBehaviour
    {
        [SerializeField] private TMP_Text _textTitle;
        [SerializeField] private TMP_Text _textTitle_Collapsed;
        [SerializeField] private TMP_Text _textDescription;
        [SerializeField] private StepsMediaListItemView stepsMediaListItemViewPrefab;
        [SerializeField] private Transform containerMedia;
        [Header("Detect Images & All Users")]
        [SerializeField] private DetectMediaListItemView _detectMediaListItemViewPrefab;
        [SerializeField] private Toggle _toggleAllUsers;
        [SerializeField] private GameObject _toggleAllUsersContainer;
        [Header("Full Image Overlay")]
        [SerializeField] private GameObject _fullImageOverlay;
        [SerializeField] private RawImage _fullImageDisplay;
        [SerializeField] private Button _buttonCloseFullImage;
        [SerializeField] private GameObject _fullImageLoadingSpinner;
        [SerializeField] private Toggle minimizeToggle;
        [SerializeField] private Toggle maximizeToggle;
        [SerializeField] private Toggle stepCompletedToggle;
        [SerializeField] private Toggle stepCompletedToggle_Collapsed;
        [SerializeField] private GameObject _mainScreen;
        [SerializeField] private GameObject _mainScreen_Collapsed;
        [SerializeField] private GameObject _windowControls;
        [SerializeField] private GameObject _windowContainer;
        [SerializeField] private Button previousStepButton;
        [SerializeField] private Button nextStepButton;
        [SerializeField] private Button previousStepButton_Collapsed;
        [SerializeField] private Button nextStepButton_Collapsed;
        [Space]
        [SerializeField] private SplineContainer splineContainerPrefab;
        [SerializeField] private float curveStrength = 1.0f;
        
        private bool _suppressSplineUpdates = false;
        private readonly List<StepsMediaListItemView> _mediaListItemViews = new();
        private readonly List<DetectMediaListItemView> _detectMediaListItemViews = new();
        private bool _detectImagesDirty;
        private MediaContainerVisibilityHook _mediaVisibilityHook;
        
        private ActivityStep _step;
        private Camera _camera;
        
        private Transform _spawnParent;
        private readonly Dictionary<string, GameObject> _hyperlinkInstances = new(); 
        private readonly Dictionary<string, SplineContainer> _splineInstances = new();
        private readonly Dictionary<string, int> _linkIndexCache = new(); 
        private readonly Dictionary<string, (Vector3 startPosition, Vector3 endPosition)> _previousPositions = new();

        public void Initialize(ActivityStep step)
        {
            _spawnParent = GameObject.Find("Anchor")?.transform;
            _camera = Camera.main;
            EnhancedTouchSupport.Enable();
            
            RootObject.Instance.LEE.ActivityManager.OnEditorModeChanged += OnEditorModeChanged;
            RootObject.Instance.LEE.ActivityManager.OnActivityLoaded += OnActivityLoaded;
            RootObject.Instance.LEE.StepManager.OnStepChanged += StepManagerOnStepChanged;
            RootObject.Instance.LEE.ActivityManager.OnActivityUpdated += ActivityManagerOnActivityUpdated;
            
            nextStepButton.onClick.AddListener(OnNextStepClicked);
            previousStepButton.onClick.AddListener(OnPreviousStepClicked);
            nextStepButton_Collapsed.onClick.AddListener(OnNextStepClicked);
            previousStepButton_Collapsed.onClick.AddListener(OnPreviousStepClicked);
            maximizeToggle.onValueChanged.AddListener(OnCollapsedPanelMaximizeToggleValueChanged);
            minimizeToggle.onValueChanged.AddListener(OnMaximisedPanelMinimizeToggleValueChanged);

            if (_buttonCloseFullImage != null)
            {
                _buttonCloseFullImage.onClick.AddListener(CloseFullImagePreview);
            }

            if (_toggleAllUsers != null)
            {
                _toggleAllUsers.onValueChanged.AddListener(OnToggleAllUsersValueChanged);
            }

            if (stepCompletedToggle != null)
            {
                stepCompletedToggle.onValueChanged.AddListener(OnStepCompleted);
            }
            if (stepCompletedToggle_Collapsed != null)
            {
                stepCompletedToggle_Collapsed.onValueChanged.AddListener(OnStepCompleted);
            }

            if (containerMedia != null)
            {
                _mediaVisibilityHook = MediaContainerVisibilityHook.Attach(containerMedia.gameObject);
                if (_mediaVisibilityHook != null)
                {
                    _mediaVisibilityHook.OnBecameVisible -= OnMediaTabBecameVisible;
                    _mediaVisibilityHook.OnBecameVisible += OnMediaTabBecameVisible;
                }
            }
            
            UpdateView(step); 
        }
        
        private void Update()
        {
            
#if UNITY_EDITOR || UNITY_ANDROID || UNITY_IOS
        if (UnityEngine.InputSystem.Pointer.current != null && 
            UnityEngine.InputSystem.Pointer.current.press.wasPressedThisFrame)
        {
            HandleClick();
        }
#endif
            
#if VISION_OS
            if (EnhancedTouchSupport.enabled)
            {
                var activeTouches = Touch.activeTouches;
                if (activeTouches.Count > 0)
                {
                    var touch = activeTouches[0];
                    SpatialPointerState touchData = EnhancedSpatialPointerSupport.GetPointerState(touch);
                    if (touchData.phase == SpatialPointerPhase.Began)
                    {
                        HandleSpatialClick(touchData.interactionPosition);
                    }
                }
            }
#endif
            
            foreach (var linkId in _splineInstances.Keys)
            {
                if (!_hyperlinkInstances.TryGetValue(linkId, out var hyperlinkInstance) || hyperlinkInstance == null)
                {
                    CleanupLink(linkId); 
                    continue;
                }
                var currentStartPosition = GetLinkWorldPosition(linkId);
                var currentEndPosition = hyperlinkInstance.transform.position;
                
                if (_previousPositions.TryGetValue(linkId, out var previousPositions) &&
                    previousPositions.startPosition == currentStartPosition &&
                    previousPositions.endPosition == currentEndPosition)
                {
                    continue;
                }

                UpdateSplineLine(linkId);
                _previousPositions[linkId] = (currentStartPosition, currentEndPosition);
            }
        }
        private void CleanupLink(string linkId)
        {
            _hyperlinkInstances.Remove(linkId);
            if (_splineInstances.TryGetValue(linkId, out var spline))
            {
                Destroy(spline.gameObject);
                _splineInstances.Remove(linkId);
            }
            _previousPositions.Remove(linkId);
        }
        
        private void HandleSpatialClick(Vector3 interactionPosition)
        {
            if (_camera == null)
            {
                Debug.LogWarning("Camera is not assigned.");
                return;
            }
            
            Vector2 screenPosition = _camera.WorldToScreenPoint(interactionPosition);
    
            var linkIndex = TMP_TextUtilities.FindIntersectingLink(_textDescription, screenPosition, _camera);
            if (linkIndex != -1)
            {
                var linkInfo = _textDescription.textInfo.linkInfo[linkIndex];
                var linkId = linkInfo.GetLinkID();
                ToggleHyperlinkVisibility(linkId);
            }
        }

private void HandleClick()
        {
            if (UnityEngine.InputSystem.Pointer.current == null)
            {
                return;
            }

            Vector2 pointerPosition = UnityEngine.InputSystem.Pointer.current.position.ReadValue();

            if (_camera == null)
            {
                Debug.LogWarning("Camera is not assigned.");
                return;
            }

            var linkIndex = TMP_TextUtilities.FindIntersectingLink(_textDescription, pointerPosition, _camera);
            if (linkIndex != -1)
            {
                var linkInfo = _textDescription.textInfo.linkInfo[linkIndex];
                var linkId = linkInfo.GetLinkID();
                ToggleHyperlinkVisibility(linkId);
            }
        }

        private void ToggleHyperlinkVisibility(string linkId)
        {
            if (_hyperlinkInstances.ContainsKey(linkId))
            {
                var hyperlinkInstance = _hyperlinkInstances[linkId];
                var isActive = !hyperlinkInstance.activeSelf;
                
                hyperlinkInstance.SetActive(isActive);
                
                if (_splineInstances.ContainsKey(linkId))
                {
                    var splineContainer = _splineInstances[linkId];
                    splineContainer.gameObject.SetActive(isActive);
                }
            }
        }

        private void OnEditorModeChanged(bool value)
        {
            _windowContainer.SetActive(!value);
            if (stepCompletedToggle != null) stepCompletedToggle.gameObject.SetActive(!value);
            if (stepCompletedToggle_Collapsed != null) stepCompletedToggle_Collapsed.gameObject.SetActive(!value);
            UpdateSplinesBasedOnWindowState();
        }

        private void StepManagerOnStepChanged(ActivityStep step)
        {
            UpdateView(step);
        }

        private void ActivityManagerOnActivityUpdated(Activity activity)
        {
            if (_step != null)
            {
                UpdateSplinesBasedOnWindowState();
            }
        }

        private void UpdateSplinesBasedOnWindowState()
        {
            if (_windowContainer.activeSelf)
            {
                if (!_suppressSplineUpdates)
                {
                    CreateSplinesForHyperlinks();
                }
            }
            else
            {
                foreach (var instance in _hyperlinkInstances.Values.Where(h => h != null))
                {
                    instance.SetActive(true);
                }
                ClearSplines();
            }
        }

        private void OnActivityLoaded(Activity activity)
        {
            CheckAndUpdateSplines();
        }

        private void CheckAndUpdateSplines()
        {
            var linkInfos = _textDescription.textInfo.linkInfo;
            var splineContainers = new List<GameObject>();
            var allObjects = FindObjectsOfType<GameObject>();
            foreach (var obj in allObjects)
            {
                if (obj.name.StartsWith("spline__"))
                {
                    splineContainers.Add(obj);
                    var linkId = obj.name.Substring("spline__".Length);
                    var splineContainer = obj.GetComponent<SplineContainer>();
                    if (splineContainer != null && !_splineInstances.ContainsKey(linkId))
                    {
                        _splineInstances[linkId] = splineContainer;
                    }
                }
            }

            var splinesToRemove = new List<GameObject>();
            foreach (var splineContainer in splineContainers)
            {
                var foundMatch = false;
                var linkId = splineContainer.name.Substring("spline__".Length);
                foreach (var linkInfo in linkInfos)
                {
                    if (splineContainer.name == "spline__" + linkInfo.GetLinkID())
                    {
                        foundMatch = true;
                        break;
                    }
                }
                
                if (!foundMatch)
                {
                    splinesToRemove.Add(splineContainer);
                    if (_splineInstances.ContainsKey(linkId))
                    {
                        _splineInstances.Remove(linkId);
                    }
                }
            }
            
            foreach (var splineToRemove in splinesToRemove)
            {
                splineContainers.Remove(splineToRemove);
                Destroy(splineToRemove);
            }
            
            foreach (var linkInfo in linkInfos)
            {
                var foundMatch = false;
                foreach (var splineContainer in splineContainers)
                {
                    if (splineContainer.name == "spline__" + linkInfo.GetLinkID())
                    {
                        foundMatch = true;
                        break;
                    }
                }
                
                if (!foundMatch)
                {
                    // create spline
                    var linkId = linkInfo.GetLinkID();
                    CreateSplinesForHyperlinks();
                    UpdateSplineLine(linkId);
                }
            }
        }

        private void CreateSplinesForHyperlinks()
        {
            _textDescription.ForceMeshUpdate();
            var linkInfos = _textDescription.textInfo.linkInfo;
            foreach (var linkInfo in linkInfos)
            {
                var linkId = linkInfo.GetLinkID();
                var prefabName = "hyperlink__" + linkId;
                var hyperlinkPrefab = GameObject.Find(prefabName);

                if (hyperlinkPrefab != null)
                {
                    _hyperlinkInstances[linkId] = hyperlinkPrefab;
                    if (!_splineInstances.ContainsKey(linkId) && GameObject.Find("spline__" + linkId) == null)
                    {
                        CreateSplineLine(linkId);
                    }
                    else if (_splineInstances.ContainsKey(linkId))
                    {
                        UpdateSplineLine(linkId);
                    }
                }
            }
        }

        public async void UpdateSplines()
        {
            await UniTask.Yield(); // Wait for one frame
            CreateSplinesForHyperlinks();
        }

        private void ClearSplines()
        {
            foreach (var spline in _splineInstances.Values)
            {
                Destroy(spline.gameObject);
            }
            _splineInstances.Clear();
            _hyperlinkInstances.Clear();
            _previousPositions.Clear(); 
        }

        private void CreateSplineLine(string linkId)
        {
            var existingSpline = GameObject.Find("spline__" + linkId);
            if (existingSpline != null)
            {
                var splineContainer = existingSpline.GetComponent<SplineContainer>();
                if (splineContainer != null && !_splineInstances.ContainsKey(linkId))
                {
                    _splineInstances[linkId] = splineContainer;
                    UpdateSplineLine(linkId);
                }
                return;
            }
            
            var splinePrefab = Instantiate(splineContainerPrefab, _spawnParent);
            var particleSys = splinePrefab.gameObject.GetComponentInChildren<ParticleSystem>();
            if (particleSys != null)
            {
                var rend = particleSys.GetComponent<Renderer>();
                if (rend != null)
                {
                    var propBlock = new MaterialPropertyBlock();
                    var prefabName = "hyperlink__" + linkId;
                    var diamond = GameObject.Find(prefabName);
                    var meshRenderer = diamond.gameObject.GetComponentInChildren<MeshRenderer>();
                    var diamondColor = meshRenderer.material.GetColor("_BaseColor");
                    propBlock.SetColor("_BaseColor", diamondColor);
                    rend.SetPropertyBlock(propBlock);
                }
                else
                {
                    Debug.LogError("No Renderer found on Particle System in prefab instance: " + splinePrefab.name);
                }
            }
            else
            {
                Debug.LogError("No Particle System found on prefab instance: " + splinePrefab.name);
            }
            
            splinePrefab.name = "spline__" + linkId;

            splinePrefab.transform.localPosition = Vector3.zero;
            splinePrefab.transform.localRotation = Quaternion.identity;

            var splineContainerNew = splinePrefab.GetComponent<SplineContainer>();
            _splineInstances[linkId] = splineContainerNew;

            UpdateSplineLine(linkId);
        }

        private void UpdateSplineLine(string linkId)
        {
            if (!_hyperlinkInstances.ContainsKey(linkId) || !_splineInstances.ContainsKey(linkId))
            {
                return;
            }

            var hyperlinkInstance = _hyperlinkInstances[linkId];
            var splineContainer = _splineInstances[linkId];

            var startPosition = GetLinkWorldPosition(linkId);
            
            var endPosition = hyperlinkInstance.transform.position;

            var localStartPosition = splineContainer.transform.InverseTransformPoint(startPosition);
            var localEndPosition = splineContainer.transform.InverseTransformPoint(endPosition);

            splineContainer.Spline.Clear();

            var startKnot = new BezierKnot(localStartPosition);
            var endKnot = new BezierKnot(localEndPosition);

            var direction = (localEndPosition - localStartPosition).normalized;
            var perpendicular = new Vector3(-direction.y, direction.x, direction.z) * curveStrength;

            startKnot.TangentOut = new float3(perpendicular);
            endKnot.TangentIn = new float3(-perpendicular);

            splineContainer.Spline.Add(startKnot);
            splineContainer.Spline.Add(endKnot);

            var splineExtrude = splineContainer.GetComponent<SplineExtrude>();
            if (splineExtrude != null)
            {
                splineExtrude.Rebuild();
            }
        }

        private Vector3 GetLinkWorldPosition(string linkId)
        {
            if (!_linkIndexCache.TryGetValue(linkId, out var index))
            {
                index = _textDescription.textInfo.linkInfo.ToList().FindIndex(link => link.GetLinkID() == linkId);
                if (index == -1)
                {
                    Debug.LogError($"Link with ID {linkId} not found in textInfo.");
                    return Vector3.zero;
                }
                _linkIndexCache[linkId] = index;
            }

            // check if task card is collapsed, return mid bottom worldspace coordinate if
            if (_mainScreen_Collapsed.activeSelf)
            {
                Debug.Log("Spatial hyperlinks from collapsed panel.");
                var centerWorld = _mainScreen_Collapsed.transform.position;
                centerWorld += _mainScreen_Collapsed.transform.forward * -0.01f;

                return centerWorld;

            }
            else  // else if panel maximised, then parse description and find 3d coords for anchor "[link]"
            {
                Debug.Log("Spatial hyperlinks from achors [links].");
                if (_textDescription.textInfo.linkInfo.Length <= index)
                {
                    _linkIndexCache.Remove(linkId);
                    return GetLinkWorldPosition(linkId);
                }

                var linkInfo = _textDescription.textInfo.linkInfo[index];
                if (linkInfo.linkTextfirstCharacterIndex < 0 || linkInfo.linkTextfirstCharacterIndex + linkInfo.linkTextLength > _textDescription.textInfo.characterInfo.Length)
                {
                    _linkIndexCache.Remove(linkId);
                    return GetLinkWorldPosition(linkId);
                }

                var firstCharInfo = _textDescription.textInfo.characterInfo[linkInfo.linkTextfirstCharacterIndex];
                var lastCharInfo = _textDescription.textInfo.characterInfo[linkInfo.linkTextfirstCharacterIndex + linkInfo.linkTextLength - 1];

                var bottomLeft = firstCharInfo.bottomLeft;
                var topRight = lastCharInfo.topRight;
                var centerLocal = (bottomLeft + topRight) * 0.5f;

                var centerWorld = _textDescription.transform.TransformPoint(centerLocal);
                centerWorld += _textDescription.transform.forward * -0.01f;

                return centerWorld;
            }
            
        }

        private void OnMaximisedPanelMinimizeToggleValueChanged(bool value)
        {
            _mainScreen.SetActive(false);
            _mainScreen_Collapsed.SetActive(true);
            _windowControls.SetActive(false);
            minimizeToggle.isOn = true;
            UpdateSplinesBasedOnWindowState();
            //UpdateToggleStates();
        }

        private void OnCollapsedPanelMaximizeToggleValueChanged(bool value)
        {
            _mainScreen.SetActive(true);
            _mainScreen_Collapsed.SetActive(false);
            _windowControls.SetActive(true);
            maximizeToggle.isOn = false;
            UpdateSplinesBasedOnWindowState();
            //UpdateToggleStates();
        }

        private void UpdateToggleStates()
        {
            switch (_mainScreen.activeSelf)
            {
                case true when !_mainScreen_Collapsed.activeSelf: // when folded out
                    //maximizeToggle.isOn = false;  // minimize button, on folded out panel
                    minimizeToggle.isOn = true;  // maximize button, on collapsed panel
                    break;
                case false when _mainScreen_Collapsed.activeSelf: // when collapsed
                    maximizeToggle.isOn = false;  // minimize button, on folded out panel
                    //minimizeToggle.isOn = true;  // maximize button, on collapsed panel
                    break;
            }
        }

        private void OnPreviousStepClicked()
        {
            RootObject.Instance.LEE.StepManager.GoToPreviousStep();
        }

        private void OnNextStepClicked()
        {
            RootObject.Instance.LEE.StepManager.GoToNextStep();
        } 

        public async void UpdateView(ActivityStep step)
        {
            if (step == null)
            {
                return; 
            }
            // Ensure consistent panel state (Maximized by default on step change)
            ClearSplines(); // Fix persistence bug: Clear old splines before showing new step
            _suppressSplineUpdates = true;
            _step = step;    
            _textTitle.text = step.Name;
            _textTitle_Collapsed.text = step.Name;
            
            _linkIndexCache.Clear();
            
            var data = HyperlinkPositionData.SplitPositionsFromText(_step.Description);
            _textDescription.text = AddLinkTagsToBrackets(data.DisplayText);
            
            var isEditorMode = RootObject.Instance.LEE.ActivityManager.IsEditorMode;
            OnEditorModeChanged(isEditorMode);

            bool isCompleted = _step != null && StepsListItem_v2.IsStepCompleted(_step.Id.ToString());
            if (stepCompletedToggle != null) stepCompletedToggle.SetIsOnWithoutNotify(isCompleted);
            if (stepCompletedToggle_Collapsed != null) stepCompletedToggle_Collapsed.SetIsOnWithoutNotify(isCompleted);
            
            foreach (var item in _mediaListItemViews)
            {
                Destroy(item.gameObject);
            }
            _mediaListItemViews.Clear();
            
            if (_step?.Attachment != null)
            {
                foreach (var file in _step.Attachment)
                {
                    var activityId = RootObject.Instance.LEE.ActivityManager.ActivityId;
                    var texture = await RootObject.Instance.LEE.MediaManager.LoadMediaFileToTexture2D(activityId, file.Id);

                    if (texture != null)
                    {
                        var item = Instantiate(stepsMediaListItemViewPrefab, containerMedia);
                        item.Initialize(file, texture, _step.Id, (stepId, fileModel) =>
                        {
                            RootObject.Instance.LEE.StepManager.RemoveAttachment(stepId, fileModel.Id);
                        });
                        item.Interactable = false;
                        _mediaListItemViews.Add(item);
                    }
                }
            }

            bool isManagerOrAdmin = CheckIsManagerOrAdmin();
            if (_toggleAllUsersContainer != null)
            {
                _toggleAllUsersContainer.SetActive(isManagerOrAdmin);
            }
            else if (_toggleAllUsers != null)
            {
                _toggleAllUsers.gameObject.SetActive(isManagerOrAdmin);
            }

            if (_toggleAllUsers != null)
            {
                if (!isManagerOrAdmin)
                {
                    _toggleAllUsers.SetIsOnWithoutNotify(false);
                }
                var switchToggle = _toggleAllUsers.GetComponent<SwitchToggle>();
                if (switchToggle != null)
                {
                    switchToggle.EnsureInitialized();
                    switchToggle.ForceUpdateView();
                }
            }

            LoadDetectImagesAsync(_step).Forget();

            // CreateSplinesForHyperlinks(); // Wait for controller to trigger this
            _suppressSplineUpdates = false;
        }

        private bool CheckIsManagerOrAdmin()
        {
            var auth = RootObject.Instance?.LEE?.AuthorizationManager;
            if (auth == null) return false;

            if (auth.HasScopePrivilege("*", "admin")) return true;
            if (auth.UserPrivileges != null && auth.UserPrivileges.Any(p => 
                string.Equals(p, "admin", StringComparison.OrdinalIgnoreCase) || 
                string.Equals(p, "manager", StringComparison.OrdinalIgnoreCase) || 
                string.Equals(p, "managers", StringComparison.OrdinalIgnoreCase))) return true;

            var activity = RootObject.Instance?.LEE?.ActivityManager?.Activity;
            string scope = string.IsNullOrWhiteSpace(activity?.CustomerScope) ? "wekit" : activity.CustomerScope;
            return auth.HasScopePrivilege(scope, "admin") || 
                   auth.HasScopePrivilege(scope, "managers") || 
                   auth.HasScopePrivilege(scope, "manager");
        }

        private void OnToggleAllUsersValueChanged(bool isOn)
        {
            LoadDetectImagesAsync(_step).Forget();
        }

        private void OnMediaTabBecameVisible()
        {
            if (_detectImagesDirty && _step != null)
            {
                LoadDetectImagesAsync(_step).Forget();
            }
        }

        private async UniTask LoadDetectImagesAsync(ActivityStep step)
        {
            foreach (var item in _detectMediaListItemViews)
            {
                if (item != null) Destroy(item.gameObject);
            }
            _detectMediaListItemViews.Clear();

            if (step == null)
            {
                _detectImagesDirty = false;
                return;
            }

            if (containerMedia == null || !containerMedia.gameObject.activeInHierarchy)
            {
                _detectImagesDirty = true;
                return;
            }

            _detectImagesDirty = false;

            var aiManager = RootObject.Instance?.LEE?.ArtificialIntelligenceManager;
            if (aiManager == null) return;

            var activityManager = RootObject.Instance?.LEE?.ActivityManager;
            if (activityManager == null) return;

            string activityId = activityManager.ActivityId.ToString();
            string stepId = step.Id.ToString();

            var auth = RootObject.Instance?.LEE?.AuthorizationManager;
            string targetUserId = (_toggleAllUsers != null && _toggleAllUsers.isOn) ? null : auth?.UserName;

            var images = await aiManager.GetConversationImagesAsync(
                activityId: activityId,
                stepId: stepId,
                userId: targetUserId);

            if (_step != step || containerMedia == null || !containerMedia.gameObject.activeInHierarchy)
            {
                _detectImagesDirty = true;
                return;
            }

            if (images != null && containerMedia != null && _detectMediaListItemViewPrefab != null)
            {
                bool isManagerOrAdmin = CheckIsManagerOrAdmin();
                string currentUserName = auth?.UserName;

                foreach (var imgData in images)
                {
                    bool isOwner = !string.IsNullOrEmpty(currentUserName) && 
                                   string.Equals(currentUserName, imgData.UserId, StringComparison.OrdinalIgnoreCase);
                    bool canDelete = isOwner || isManagerOrAdmin;

                    var item = Instantiate(_detectMediaListItemViewPrefab, containerMedia);
                    item.Initialize(imgData, null, ShowFullImagePreview, OnDeleteImageClicked, canDelete);
                    _detectMediaListItemViews.Add(item);
                }
            }
        }

        private void OnDeleteImageClicked(ConversationImageMetadata image, DetectMediaListItemView itemView)
        {
            if (image == null) return;

            Action deleteAction = () =>
            {
                DeleteImageAsync(image, itemView).Forget();
            };

            if (DialogWindow.Instance != null)
            {
                DialogWindow.Instance.Show(
                    "Delete Image",
                    "Are you sure you want to delete this capture?",
                    new DialogButtonContent("Delete", deleteAction, true),
                    new DialogButtonContent("Cancel", () => { }));
            }
            else if (MenuManager.Instance?.Dialog != null)
            {
                MenuManager.Instance.Dialog.ShowMiddle(
                    "Delete Image",
                    "Are you sure you want to delete this capture?",
                    "Delete",
                    deleteAction,
                    "Cancel",
                    () => { });
            }
            else
            {
                deleteAction();
            }
        }

        private async UniTask DeleteImageAsync(ConversationImageMetadata image, DetectMediaListItemView itemView)
        {
            var aiManager = RootObject.Instance?.LEE?.ArtificialIntelligenceManager;
            if (aiManager != null)
            {
                bool success = await aiManager.DeleteConversationImageAsync(image.Id);
                if (success)
                {
                    if (itemView != null)
                    {
                        _detectMediaListItemViews.Remove(itemView);
                        Destroy(itemView.gameObject);
                    }
                }
                else
                {
                    Toast.Instance?.Show("Failed to delete image.");
                }
            }
        }

        public void ShowFullImagePreview(ConversationImageMetadata image)
        {
            if (image == null || _fullImageOverlay == null) return;

            _fullImageOverlay.SetActive(true);
            if (_fullImageLoadingSpinner != null) _fullImageLoadingSpinner.SetActive(true);

            LoadFullImageAsync(image).Forget();
        }

        private async UniTask LoadFullImageAsync(ConversationImageMetadata image)
        {
            var aiManager = RootObject.Instance?.LEE?.ArtificialIntelligenceManager;
            if (aiManager != null)
            {
                var fullTexture = await aiManager.GetConversationImageTextureAsync(image.Id, isThumbnail: false);
                if (fullTexture != null && _fullImageDisplay != null)
                {
                    _fullImageDisplay.texture = fullTexture;
                    var fitter = _fullImageDisplay.GetComponent<AspectRatioFitter>();
                    if (fitter != null && fullTexture.height > 0)
                    {
                        fitter.aspectRatio = (float)fullTexture.width / fullTexture.height;
                    }
                    _fullImageDisplay.gameObject.SetActive(true);
                }
            }

            if (_fullImageLoadingSpinner != null) _fullImageLoadingSpinner.SetActive(false);
        }

        public void CloseFullImagePreview()
        {
            if (_fullImageOverlay != null)
            {
                _fullImageOverlay.SetActive(false);
            }
            if (_fullImageDisplay != null)
            {
                _fullImageDisplay.texture = null;
            }
        }

        private void OnDestroy()
        {
            if (_mediaVisibilityHook != null)
            {
                _mediaVisibilityHook.OnBecameVisible -= OnMediaTabBecameVisible;
                _mediaVisibilityHook = null;
            }
            if (_buttonCloseFullImage != null)
            {
                _buttonCloseFullImage.onClick.RemoveAllListeners();
            }
            if (_toggleAllUsers != null)
            {
                _toggleAllUsers.onValueChanged.RemoveAllListeners();
            }
            if (stepCompletedToggle != null)
            {
                stepCompletedToggle.onValueChanged.RemoveListener(OnStepCompleted);
            }
            if (stepCompletedToggle_Collapsed != null)
            {
                stepCompletedToggle_Collapsed.onValueChanged.RemoveListener(OnStepCompleted);
            }
        }

        private void OnStepCompleted(bool isToggled)
        {
            if (stepCompletedToggle != null) stepCompletedToggle.SetIsOnWithoutNotify(isToggled);
            if (stepCompletedToggle_Collapsed != null) stepCompletedToggle_Collapsed.SetIsOnWithoutNotify(isToggled);

            if (isToggled)
            {
                if (stepCompletedToggle != null) stepCompletedToggle.SetIsOnWithoutNotify(false);
                if (stepCompletedToggle_Collapsed != null) stepCompletedToggle_Collapsed.SetIsOnWithoutNotify(false);

                StepVerificationController.CheckStepCompletedAsync(
                    _step,
                    isSpatial: true,
                    onResult: (success) =>
                    {
                        if (stepCompletedToggle != null) stepCompletedToggle.SetIsOnWithoutNotify(success);
                        if (stepCompletedToggle_Collapsed != null) stepCompletedToggle_Collapsed.SetIsOnWithoutNotify(success);
                        if (_step != null)
                        {
                            LoadDetectImagesAsync(_step).Forget();
                        }
                    }
                ).Forget();
            }
            else
            {
                if (_step != null)
                {
                    StepVerificationController.SetStepCompleted(_step.Id.ToString(), false);
                }
            }
        }

        private string AddLinkTagsToBrackets(string inputText)
        {
            var pattern = @"\[([^\[\]]+)\]";
            var result = Regex.Replace(inputText, pattern, match =>
            {
                var content = match.Groups[1].Value;
                return $"<link={content}><color=#8F9CFF>[{content}]</color></link>";
            });

            return result;
        }
    }
}
