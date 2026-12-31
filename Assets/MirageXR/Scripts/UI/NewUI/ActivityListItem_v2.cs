using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Cysharp.Threading.Tasks;
using LearningExperienceEngine.DTOs;
using LearningExperienceEngine.NewDataModel;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace MirageXR
{
    public class ActivityListItem_v2 : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler, IInitializePotentialDragHandler
    {
        [SerializeField] private TMP_Text _txtLabel;
        [SerializeField] private TMP_Text _txtDeadline;
        [SerializeField] private TMP_Text _txtAuthor;
        [SerializeField] private Image _image;
        [SerializeField] private Sprite _defaultThumbnail;
        [SerializeField] private Button _btnMain;
        [SerializeField] private Button _btnDelete;
        [SerializeField] private Sprite _deleteIcon;
        [SerializeField] private Transform _tagsContainer;
        [SerializeField] private Color _tagChipColor = new Color(0.49411765f, 0.2901961f, 0.7529412f, 1f);
        [SerializeField] private Sprite _tagChipSprite;

        private const float SWIPE_LIMIT = 150f;
        private const float SWIPE_DURATION = 0.2f;

        private bool _interactable = true;
        private Activity _activity;
        private UnityAction<Activity> _onClick;
        private UnityAction<Activity> _onDelete;
        private UnityAction<string> _onTagClicked;

        private RectTransform _contentTransform;
        private ScrollRect _scrollRect;
        private bool _isSwiping;
        private bool _isOpen;
        private bool _dragStarted;
        private Coroutine _snapCoroutine;

        private static ActivityListItem_v2 _currentOpenItem;

        public Guid ActivityId => _activity?.Id ?? Guid.Empty;
        public string activityName => _activity.Name;

        public string activityAuthor => _activity.Creator?.Name;

        public bool userIsAuthor => IsCurrentUserAuthor(_activity);

        public bool userIsEnroled => IsCurrentUserAssigned(_activity);

        public static bool IsCurrentUserAuthor(Activity activity)
        {
            return IsCurrentUserAuthor(activity, RootObject.Instance?.LEE?.AuthorizationManager);
        }

        public static bool IsCurrentUserAuthor(Activity activity, LearningExperienceEngine.IAuthorizationManager auth)
        {
            if (activity == null || auth == null)
            {
                return false;
            }

            if (!string.IsNullOrEmpty(auth.UserSub))
            {
                if (activity.Creator != null && string.Equals(activity.Creator.Id.ToString(), auth.UserSub, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }

                if (!string.IsNullOrEmpty(activity.Owner) && string.Equals(activity.Owner, auth.UserSub, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            if (!string.IsNullOrEmpty(auth.UserName) && !string.IsNullOrEmpty(activity.Owner) &&
                string.Equals(activity.Owner, auth.UserName, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            if (!string.IsNullOrEmpty(auth.UserFullName) && activity.Creator != null &&
                string.Equals(activity.Creator.Name, auth.UserFullName, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            return false;
        }

        public static bool CanCurrentUserDelete(Activity activity)
        {
            return CanCurrentUserDelete(activity, RootObject.Instance?.LEE?.AuthorizationManager);
        }

        public static bool CanCurrentUserDelete(Activity activity, LearningExperienceEngine.IAuthorizationManager auth)
        {
            if (activity == null)
            {
                return false;
            }

            if (activity.EffectivePermissions != null && activity.EffectivePermissions.Delete)
            {
                return true;
            }

            if (IsCurrentUserAuthor(activity, auth))
            {
                return true;
            }

            if (auth != null)
            {
                string scope = string.IsNullOrWhiteSpace(activity.CustomerScope) ? "wekit" : activity.CustomerScope;
                if (auth.HasScopePrivilege(scope, "delete") ||
                    auth.HasScopePrivilege(scope, "admin") ||
                    auth.HasScopePrivilege("*", "delete") ||
                    auth.HasScopePrivilege("*", "admin"))
                {
                    return true;
                }
            }

            // Legacy / non-RBAC backend responses without effective_permissions remain deletable
            // (consistent with StepsListView_v2 and ActivityView_v2).
            return activity.EffectivePermissions == null;
        }

        public static bool IsCurrentUserAssigned(Activity activity)
        {
            var auth = RootObject.Instance?.LEE?.AuthorizationManager;
            if (activity?.Grants == null || activity.Grants.Count == 0 || auth == null)
            {
                return false;
            }

            if (IsCurrentUserAuthor(activity))
            {
                return false;
            }

            foreach (var grant in activity.Grants)
            {
                if (grant == null || string.IsNullOrWhiteSpace(grant.GranteeId))
                {
                    continue;
                }

                var granteeId = grant.GranteeId.Trim();
                if (string.Equals(grant.GranteeType, "group", StringComparison.OrdinalIgnoreCase))
                {
                    if (auth.UserGroups != null)
                    {
                        foreach (var group in auth.UserGroups)
                        {
                            if (string.IsNullOrWhiteSpace(group)) continue;
                            var trimmedGroup = group.Trim();
                            var lastSegment = trimmedGroup.Contains("/") ? trimmedGroup.Substring(trimmedGroup.LastIndexOf('/') + 1) : trimmedGroup;
                            if (string.Equals(trimmedGroup, granteeId, StringComparison.OrdinalIgnoreCase) ||
                                string.Equals(lastSegment, granteeId, StringComparison.OrdinalIgnoreCase))
                            {
                                return true;
                            }
                        }
                    }
                }
                else
                {
                    if ((!string.IsNullOrEmpty(auth.UserSub) && string.Equals(auth.UserSub, granteeId, StringComparison.OrdinalIgnoreCase)) ||
                        (!string.IsNullOrEmpty(auth.UserName) && string.Equals(auth.UserName, granteeId, StringComparison.OrdinalIgnoreCase)) ||
                        (!string.IsNullOrEmpty(auth.UserEmail) && string.Equals(auth.UserEmail, granteeId, StringComparison.OrdinalIgnoreCase)))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        public Button BtnMain => _btnMain;

        private void Awake()
        {
            if (_btnMain != null)
            {
                _contentTransform = _btnMain.GetComponent<RectTransform>();
            }
            _scrollRect = GetComponentInParent<ScrollRect>();
            SetupDeleteButton();
        }

        private void OnDisable()
        {
            ResetSwipe(immediate: true);
        }

        private void OnDestroy()
        {
            if (_currentOpenItem == this)
            {
                _currentOpenItem = null;
            }
        }

        private void SetupDeleteButton()
        {
            if (_deleteIcon == null)
            {
#if UNITY_EDITOR
                _deleteIcon = UnityEditor.AssetDatabase.LoadAssetAtPath<Sprite>("Assets/MirageXR/Design/UI_Elements/SVG_Icons/delete.svg");
#endif
                if (_deleteIcon == null)
                {
                    var allSprites = Resources.FindObjectsOfTypeAll<Sprite>();
                    foreach (var s in allSprites)
                    {
                        if (s != null && (s.name == "delete" || s.name == "Icon_delete"))
                        {
                            _deleteIcon = s;
                            break;
                        }
                    }
                }
            }

            if (_btnDelete == null)
            {
                var existingDelete = transform.Find("DeleteButton");
                if (existingDelete != null)
                {
                    _btnDelete = existingDelete.GetComponent<Button>();
                }
            }

            if (_btnDelete == null)
            {
                CreateDeleteButton();
            }
            else
            {
                _btnDelete.onClick.RemoveAllListeners();
                _btnDelete.onClick.AddListener(OnTrashButtonClicked);
            }
        }

        private void CreateDeleteButton()
        {
            var deleteObj = new GameObject("DeleteButton", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
            deleteObj.layer = gameObject.layer;
            deleteObj.transform.SetParent(transform, false);
            deleteObj.transform.SetSiblingIndex(0);

            var rect = deleteObj.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(1f, 0f);
            rect.anchorMax = new Vector2(1f, 1f);
            rect.pivot = new Vector2(1f, 0.5f);
            rect.anchoredPosition = new Vector2(-20f, 0f);
            rect.sizeDelta = new Vector2(SWIPE_LIMIT, 0f);

            var img = deleteObj.GetComponent<Image>();
            if (_btnMain != null && _btnMain.TryGetComponent<Image>(out var mainImg))
            {
                img.sprite = mainImg.sprite;
                img.type = mainImg.type;
            }
            img.color = new Color(0.92f, 0.26f, 0.21f, 1f);

            _btnDelete = deleteObj.GetComponent<Button>();
            var colors = _btnDelete.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(0.9f, 0.9f, 0.9f, 1f);
            colors.pressedColor = new Color(0.75f, 0.75f, 0.75f, 1f);
            _btnDelete.colors = colors;
            _btnDelete.onClick.AddListener(OnTrashButtonClicked);

            var iconObj = new GameObject("Icon", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            iconObj.layer = gameObject.layer;
            iconObj.transform.SetParent(deleteObj.transform, false);

            var iconRect = iconObj.GetComponent<RectTransform>();
            iconRect.anchorMin = new Vector2(0.5f, 0.5f);
            iconRect.anchorMax = new Vector2(0.5f, 0.5f);
            iconRect.pivot = new Vector2(0.5f, 0.5f);
            iconRect.anchoredPosition = Vector2.zero;
            iconRect.sizeDelta = new Vector2(50f, 50f);

            var iconImg = iconObj.GetComponent<Image>();
            iconImg.sprite = _deleteIcon;
            iconImg.color = Color.white;
            iconImg.preserveAspect = true;
            iconImg.raycastTarget = false;
        }

        public void Init(Activity activity, UnityAction<Activity> onClick, UnityAction<Activity> onDelete, UnityAction<string> onTagClicked = null)
        {
            _onClick = onClick;
            _onDelete = onDelete;
            _onTagClicked = onTagClicked;
            _activity = activity;
            _btnMain.onClick.RemoveAllListeners();
            _btnMain.onClick.AddListener(OnBtnMain);

            RefreshDeletePermission();
            ResetSwipe(immediate: true);
            UpdateView();
            UpdateTagsView();
        }

        public void RefreshDeletePermission()
        {
            bool canDelete = CanCurrentUserDelete(_activity);
            if (_btnDelete != null)
            {
                _btnDelete.gameObject.SetActive(canDelete);
            }

            if (!canDelete && _isOpen)
            {
                ResetSwipe(immediate: true);
            }
        }

        private void UpdateTagsView()
        {
            // Hide the unused legacy deadline/enrolment placeholder row so tags have clean space
            // inside the card's text column (matching ActivitySpatialListItem).
            if (_txtDeadline != null)
            {
                Transform deadlineRow = _txtDeadline.transform.parent != null &&
                                        _txtLabel != null &&
                                        _txtDeadline.transform.parent.parent == _txtLabel.transform.parent
                    ? _txtDeadline.transform.parent
                    : _txtDeadline.transform;
                deadlineRow.gameObject.SetActive(false);
            }

            if (_tagsContainer == null)
            {
                Transform textParent = _txtLabel != null ? _txtLabel.transform.parent : null;
                Transform targetParent = textParent != null
                    ? textParent
                    : (_contentTransform != null ? _contentTransform : transform);

                var existingContainer = targetParent.Find("TagsContainer") ?? transform.Find("TagsContainer");
                if (existingContainer != null)
                {
                    _tagsContainer = existingContainer;
                }
                else
                {
                    var go = new GameObject("TagsContainer", typeof(RectTransform), typeof(HorizontalLayoutGroup));
                    go.layer = gameObject.layer;
                    go.transform.SetParent(targetParent, false);

                    var hlg = go.GetComponent<HorizontalLayoutGroup>();
                    hlg.childControlWidth = false;
                    hlg.childControlHeight = false;
                    hlg.childForceExpandWidth = false;
                    hlg.childForceExpandHeight = false;
                    hlg.childAlignment = TextAnchor.MiddleLeft;
                    hlg.spacing = 8f;

                    var rt = go.GetComponent<RectTransform>();
                    if (textParent != null)
                    {
                        // Inside the card's Text VerticalLayoutGroup (both Small & Big mobile cards):
                        // sits cleanly beneath the title and slides automatically with Content on swipe.
                        rt.anchorMin = new Vector2(0f, 0.5f);
                        rt.anchorMax = new Vector2(0f, 0.5f);
                        rt.pivot = new Vector2(0f, 0.5f);
                        rt.anchoredPosition = Vector2.zero;
                        rt.sizeDelta = new Vector2(440f, 40f);
                    }
                    else
                    {
                        var layoutElement = go.AddComponent<LayoutElement>();
                        layoutElement.ignoreLayout = true;
                        rt.anchorMin = new Vector2(0f, 0f);
                        rt.anchorMax = new Vector2(1f, 0f);
                        rt.pivot = new Vector2(0f, 0f);
                        rt.anchoredPosition = new Vector2(300f, 16f);
                        rt.sizeDelta = new Vector2(-320f, 40f);
                    }

                    _tagsContainer = go.transform;
                }
            }

            for (int i = _tagsContainer.childCount - 1; i >= 0; i--)
            {
                Destroy(_tagsContainer.GetChild(i).gameObject);
            }

            var tagsToShow = _activity?.Tags?
                .Where(t => !string.IsNullOrWhiteSpace(t))
                .Select(t => t.Trim())
                .Take(3)
                .ToList();

            if (tagsToShow == null || tagsToShow.Count == 0)
            {
                _tagsContainer.gameObject.SetActive(false);
                return;
            }

            _tagsContainer.gameObject.SetActive(true);

            TMP_FontAsset sampleFont = _txtLabel != null ? _txtLabel.font : null;
            Sprite chipSprite = _tagChipSprite != null
                ? _tagChipSprite
                : (_btnMain != null && _btnMain.TryGetComponent<Image>(out var mainImg) ? mainImg.sprite : null);
            bool useSliced = chipSprite != null && chipSprite.border != Vector4.zero;

            for (int i = 0; i < tagsToShow.Count; i++)
            {
                string tag = tagsToShow[i];

                var chipObj = new GameObject($"TagChip_{tag}", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
                chipObj.layer = gameObject.layer;
                chipObj.transform.SetParent(_tagsContainer, false);

                var img = chipObj.GetComponent<Image>();
                img.sprite = chipSprite;
                img.type = useSliced ? Image.Type.Sliced : Image.Type.Simple;
                img.color = _tagChipColor;

                var btn = chipObj.GetComponent<Button>();
                string currentTag = tag;
                btn.onClick.AddListener(() => _onTagClicked?.Invoke(currentTag));

                var textObj = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
                textObj.layer = gameObject.layer;
                textObj.transform.SetParent(chipObj.transform, false);

                var tmp = textObj.GetComponent<TextMeshProUGUI>();
                if (sampleFont != null) tmp.font = sampleFont;
                string displayText = tag.StartsWith("#") ? tag : $"#{tag}";
                tmp.text = displayText;
                tmp.fontSize = 20f;
                tmp.textWrappingMode = TextWrappingModes.NoWrap;
                tmp.overflowMode = TextOverflowModes.Overflow;
                tmp.alignment = TextAlignmentOptions.Center;
                tmp.color = Color.white;
                tmp.raycastTarget = false;

                var textRt = textObj.GetComponent<RectTransform>();
                textRt.anchorMin = Vector2.zero;
                textRt.anchorMax = Vector2.one;
                textRt.offsetMin = new Vector2(10f, 0f);
                textRt.offsetMax = new Vector2(-10f, 0f);

                Vector2 preferredSize = tmp.GetPreferredValues(displayText);
                float chipWidth = preferredSize.x > 0f
                    ? preferredSize.x + 24f
                    : (displayText.Length * 12f + 24f);

                var chipRt = chipObj.GetComponent<RectTransform>();
                chipRt.sizeDelta = new Vector2(Mathf.Max(64f, chipWidth), 36f);
            }

            if (_tagsContainer is RectTransform tagsRt)
            {
                LayoutRebuilder.ForceRebuildLayoutImmediate(tagsRt);
            }
        }

        private string _baseAuthorText = string.Empty;
        private ActivityStateSummary _lastSummary;

        private void UpdateView()
        {
            _txtLabel.text = _activity.Name;
            //_txtDeadline.text = _container.deadline;
            _baseAuthorText = _activity.Creator?.Name ?? string.Empty;
            ApplyAuthorAndSummaryText();
            UpdateTrainingDateView();
            LoadThumbnailAsync().Forget();
        }

        public void SetActivityStateSummary(ActivityStateSummary summary)
        {
            _lastSummary = summary;
            ApplyAuthorAndSummaryText();
        }

        private void ApplyAuthorAndSummaryText()
        {
            if (_txtAuthor == null) return;
            var text = _baseAuthorText ?? string.Empty;
            if (_lastSummary != null)
            {
                if (_lastSummary.Resumable)
                {
                    text = string.IsNullOrEmpty(text) ? "Resume" : $"{text} • Resume";
                }
                if (_lastSummary.ActiveSessionsCount > 0)
                {
                    text = string.IsNullOrEmpty(text) ? "Live" : $"{text} • Live";
                }
            }
            _txtAuthor.text = text;
        }

        private TMP_Text _txtTrainingDate;

        private void UpdateTrainingDateView()
        {
            var formatted = CalendarDateHelper.FormatTrainingDateShort(_activity?.TrainingDate);
            if (string.IsNullOrEmpty(formatted))
            {
                if (_txtTrainingDate != null)
                {
                    _txtTrainingDate.gameObject.SetActive(false);
                }
                return;
            }

            if (_txtTrainingDate == null && _txtLabel != null && _txtLabel.transform.parent != null)
            {
                var dateObj = new GameObject("TrainingDateText", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI), typeof(LayoutElement));
                dateObj.layer = gameObject.layer;
                dateObj.transform.SetParent(_txtLabel.transform.parent, false);
                dateObj.transform.SetSiblingIndex(_txtLabel.transform.GetSiblingIndex() + 1);
                var tmp = dateObj.GetComponent<TextMeshProUGUI>();
                if (_txtLabel.font != null) tmp.font = _txtLabel.font;
                tmp.fontSize = Mathf.Max(18f, _txtLabel.fontSize * 0.7f);
                tmp.color = new Color(0.78f, 0.78f, 0.85f, 1f);
                tmp.textWrappingMode = TextWrappingModes.NoWrap;
                tmp.overflowMode = TextOverflowModes.Ellipsis;
                tmp.alignment = TextAlignmentOptions.MidlineLeft;
                tmp.raycastTarget = false;
                dateObj.GetComponent<LayoutElement>().preferredHeight = tmp.fontSize + 8f;
                _txtTrainingDate = tmp;
            }

            if (_txtTrainingDate != null)
            {
                _txtTrainingDate.text = formatted;
                _txtTrainingDate.gameObject.SetActive(true);
            }
        }

        private async UniTaskVoid LoadThumbnailAsync()
        {
            if (_activity == null || !_activity.TryGetThumbnailIds(out var activityId, out var fileId))
            {
                if (_image != null)
                {
                    _image.sprite = _defaultThumbnail;
                }
                return;
            }

            var texture = await RootObject.Instance.LEE.MediaManager.LoadMediaFileToTexture2D(activityId, fileId);
            if (texture == null)
            {
                await RootObject.Instance.LEE.MediaManager.DownloadMediaFileAsync(activityId, fileId);
                texture = await RootObject.Instance.LEE.MediaManager.LoadMediaFileToTexture2D(activityId, fileId);
            }

            if (this == null)
            {
                return;
            }

            if (texture != null && _image != null)
            {
                _image.sprite = Utilities.TextureToSprite(texture);
                return;
            }

            if (_image != null)
            {
                _image.sprite = _defaultThumbnail;
            }
        }

        public void OnInitializePotentialDrag(PointerEventData eventData)
        {
            if (_scrollRect == null)
            {
                _scrollRect = GetComponentInParent<ScrollRect>();
            }
            _scrollRect?.OnInitializePotentialDrag(eventData);
        }

        public void OnBeginDrag(PointerEventData eventData)
        {
            if (_scrollRect == null)
            {
                _scrollRect = GetComponentInParent<ScrollRect>();
            }

            if (!CanCurrentUserDelete(_activity))
            {
                _isSwiping = false;
                _scrollRect?.OnBeginDrag(eventData);
                return;
            }

            Vector2 totalDelta = eventData.position - eventData.pressPosition;
            float deltaX = Mathf.Abs(totalDelta.x);
            float deltaY = Mathf.Abs(totalDelta.y);

            if (deltaX > deltaY)
            {
                _isSwiping = true;
                _dragStarted = true;
                if (_currentOpenItem != null && _currentOpenItem != this)
                {
                    _currentOpenItem.ResetSwipe();
                }
            }
            else
            {
                _isSwiping = false;
                if (_isOpen)
                {
                    ResetSwipe();
                }
                _scrollRect?.OnBeginDrag(eventData);
            }
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (_isSwiping)
            {
                if (_contentTransform == null)
                {
                    return;
                }

                float newX = _contentTransform.anchoredPosition.x + eventData.delta.x;
                newX = Mathf.Clamp(newX, -SWIPE_LIMIT, 0f);
                _contentTransform.anchoredPosition = new Vector2(newX, _contentTransform.anchoredPosition.y);
            }
            else
            {
                _scrollRect?.OnDrag(eventData);
            }
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            if (_isSwiping)
            {
                _isSwiping = false;
                if (_contentTransform == null)
                {
                    return;
                }

                bool snapOpen;
                if (eventData.delta.x < -3f)
                {
                    snapOpen = true;
                }
                else if (eventData.delta.x > 3f)
                {
                    snapOpen = false;
                }
                else
                {
                    snapOpen = _contentTransform.anchoredPosition.x < -SWIPE_LIMIT * 0.4f;
                }

                if (snapOpen)
                {
                    SnapTo(-SWIPE_LIMIT);
                    _isOpen = true;
                    _currentOpenItem = this;
                }
                else
                {
                    SnapTo(0f);
                    _isOpen = false;
                    if (_currentOpenItem == this)
                    {
                        _currentOpenItem = null;
                    }
                }

                StartCoroutine(ClearDragStarted());
            }
            else
            {
                _scrollRect?.OnEndDrag(eventData);
            }
        }

        private IEnumerator ClearDragStarted()
        {
            yield return null;
            _dragStarted = false;
        }

        public void ResetSwipe(bool immediate = false)
        {
            _isOpen = false;
            if (_currentOpenItem == this)
            {
                _currentOpenItem = null;
            }
            SnapTo(0f, immediate);
        }

        private void SnapTo(float targetX, bool immediate = false)
        {
            if (_snapCoroutine != null)
            {
                StopCoroutine(_snapCoroutine);
                _snapCoroutine = null;
            }

            if (_contentTransform == null)
            {
                return;
            }

            if (immediate || !gameObject.activeInHierarchy)
            {
                _contentTransform.anchoredPosition = new Vector2(targetX, _contentTransform.anchoredPosition.y);
                return;
            }

            _snapCoroutine = StartCoroutine(AnimateSnap(targetX));
        }

        private IEnumerator AnimateSnap(float targetX)
        {
            float startX = _contentTransform.anchoredPosition.x;
            float elapsed = 0f;

            while (elapsed < SWIPE_DURATION)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / SWIPE_DURATION);
                t = Mathf.SmoothStep(0f, 1f, t);
                float currentX = Mathf.Lerp(startX, targetX, t);
                _contentTransform.anchoredPosition = new Vector2(currentX, _contentTransform.anchoredPosition.y);
                yield return null;
            }

            _contentTransform.anchoredPosition = new Vector2(targetX, _contentTransform.anchoredPosition.y);
            _snapCoroutine = null;
        }

        private void OnTrashButtonClicked()
        {
            var title = _activity?.Name ?? string.Empty;
            var message = $"Do you really want to delete activity '{title}'?";

            if (RootView_v2.Instance?.dialog != null)
            {
                RootView_v2.Instance.dialog.ShowMiddle(
                    "Delete Activity",
                    message,
                    "Yes",
                    () =>
                    {
                        ResetSwipe(immediate: true);
                        OnBtnDelete();
                    },
                    "No",
                    () =>
                    {
                        ResetSwipe();
                    });
            }
            else if (DialogWindow.Instance != null)
            {
                DialogWindow.Instance.Show(
                    "Delete Activity",
                    message,
                    new DialogButtonContent("Yes", () =>
                    {
                        ResetSwipe(immediate: true);
                        OnBtnDelete();
                    }),
                    new DialogButtonContent("No", () =>
                    {
                        ResetSwipe();
                    }));
            }
            else if (MenuManager.Instance?.Dialog != null)
            {
                MenuManager.Instance.Dialog.ShowMiddle(
                    "Delete Activity",
                    message,
                    "Yes",
                    () =>
                    {
                        ResetSwipe(immediate: true);
                        OnBtnDelete();
                    },
                    "No",
                    () =>
                    {
                        ResetSwipe();
                    });
            }
            else
            {
                ResetSwipe(immediate: true);
                OnBtnDelete();
            }
        }

        private void OnBtnDelete()
        {
            if (_onDelete != null)
            {
                _onDelete.Invoke(_activity);
            }
            else
            {
                DeleteFromServer();
            }
        }

        private void DeleteFromServer()
        {
            DeleteFromServerAsync().Forget();
        }

        private async UniTask DeleteFromServerAsync()
        {
            await RootObject.Instance.LEE.ActivityManager.DeleteActivityAsync(_activity.Id);
            RootView.Instance.activityListView.UpdateListView();
        }

        private void OnBtnMain()
        {
            if (_dragStarted)
            {
                _dragStarted = false;
                return;
            }

            if (_isOpen)
            {
                ResetSwipe();
                return;
            }

            if (_currentOpenItem != null)
            {
                _currentOpenItem.ResetSwipe();
                return;
            }

            _onClick?.Invoke(_activity);
        }

        /*private void ShowPopup()
        {
            RootView_v2.Instance.dialog.ShowMiddleMultiline("Open Activity", true,
                ("Open to edit", () => OpenActivity(true), false),
                ("Open to view", () => OpenActivity(false), false),
                ("Cancel", null, true));
        }*/
/*
        public async void OpenActivity(bool value)
        {
            await PlayActivityAsync();
            RootView_v2.Instance.activityView.SetSessionInfo(_container);
            activityManager.EditModeActive = value;
            if (!value)
            {
                RootView_v2.Instance.activityView.stepsListView.SetCalibrationToggle(true);
            }
        }
*/
/*
        private async Task PlayActivityAsync()
        {
            LoadView.Instance.Show();
            var activityJsonFileName = LearningExperienceEngine.LocalFiles.GetActivityJsonFilename(_container.FileIdentifier);
            await RootObject.Instance.EditorSceneService.LoadEditorAsync();
            await LearningExperienceEngine.LearningExperienceEngine.Instance.MoodleManager.UpdateViewsOfActivity(_container.ItemID, _container.ExistsRemotely);
            await LearningExperienceEngine.LearningExperienceEngine.Instance.ActivityManagerOld.LoadActivity(activityJsonFileName);
            LoadView.Instance.Hide();
        }
*/
/*
        private async Task DownloadActivityAsync()
        {
            _container.HasError = false;
            _container.IsDownloading = true;
            UpdateView();

            LoadView.Instance.Show();
            var (result, activity) = await LearningExperienceEngine.MoodleManager.DownloadActivity(_container.Session);
            LoadView.Instance.Hide();

            _container.HasError = !result;
            _container.Activity = activity;
            _container.IsDownloading = false;
            string message = result ? "<color=#00000000>space</color>Downloaded.<color=#00000000>space</color>" : "Something went wrong.";
            Toast.Instance.Show(message, result);
            UpdateView();
        }*/
    }
}
