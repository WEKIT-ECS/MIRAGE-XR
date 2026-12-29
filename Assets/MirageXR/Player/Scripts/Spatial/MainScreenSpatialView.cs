using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;
using Utility.UiKit.Runtime.Extensions;

namespace MirageXR
{
    public class MainScreenSpatialView : ScreenView
    {
        [Header("Buttons")]
        [SerializeField] private Button _buttonSettings;
        [SerializeField] private Button _buttonBack;
        [SerializeField] private Button _buttonSorting;
        [SerializeField] private Button _buttonAddNewActivity;
        [SerializeField] private Button _buttonCollaborativeSession;
        [SerializeField] private Button _buttonQRCode;
        [SerializeField] private Button _buttonLogin;
        [SerializeField] private Button _buttonRegister;
        [SerializeField] private ScrollRect _scrollRect;
        [Header("Toggles")]
        [SerializeField] private Toggle _toggleEditorMode;
        [Header("InputField")]
        [SerializeField] private TMP_InputField _searchField;
        [Header("Container")]
        [SerializeField] private Transform _activityContainer;
        [Header("Prefabs")]
        [SerializeField] private ActivitySpatialListItem _activityListItemPrefab;
        [SerializeField] private GameObject _blurredBackgroundPrefab;
        [SerializeField] private GameObject _mainScreenPrefab;
        [SerializeField] private GameObject _signInSCreenPrefab;

        private Coroutine _smoothScrollCoroutine;

        public void SetActionOnButtonSortingClick(UnityAction action) => _buttonSorting.SafeSetListener(action);
        public void SetActionOnButtonBackClick(UnityAction action) => _buttonBack.SafeSetListener(action);
        public void SetBackButtonActive(bool value) => _buttonBack.gameObject.SetActive(value);
        public void SetActionOnButtonCollaborativeSessionClick(UnityAction action) => _buttonCollaborativeSession.SafeSetListener(action);
        public void SetActionOnButtonQRCodeClick(UnityAction action) => _buttonQRCode.SafeSetListener(action);
        public void SetActionOnButtonAddNewActivityClick(UnityAction action) => _buttonAddNewActivity.SafeSetListener(action);
        public void SetAddNewActivityButtonActive(bool value)
        {
            if (_buttonAddNewActivity != null)
            {
                if (_buttonAddNewActivity.transform.parent != null && _buttonAddNewActivity.transform.parent.name.Contains("AddNewActivity"))
                {
                    _buttonAddNewActivity.transform.parent.gameObject.SetActive(value);
                }
                _buttonAddNewActivity.gameObject.SetActive(value);
            }
        }
        public void SetActionOnInputFieldSearchValueChanged(UnityAction<string> action) => _searchField.SafeSetListener(action);
        public void RemoveActionOnToggleEditorValueChanged(UnityAction<bool> action) => _toggleEditorMode.SafeRemoveListener(action);
        public void SetActionOnToggleEditorValueChanged(UnityAction<bool> action) => _toggleEditorMode.SafeAddListener(action);
        public void SetIsToggleEditorOn(bool value) => _toggleEditorMode.SafeSetIsOn(value);
        public void SetBlurredBackgroundActive(bool value) => _blurredBackgroundPrefab.SetActive(value);
        public void SetMainScreenActive(bool value) => _mainScreenPrefab.SetActive(value);
        public void SetSignInScreenActive(bool value) => _signInSCreenPrefab.SetActive(value);
        public void SetActionOnButtonLoginClick(UnityAction action) => _buttonLogin.SafeSetListener(action);
        public void SetActionOnButtonRegisterClick(UnityAction action) => _buttonRegister.SafeSetListener(action);

        public Transform GetActivityContainer()
        {
            return _activityContainer;
        }

        public ActivitySpatialListItem GetActivityListItemPrefab()
        {
            return _activityListItemPrefab;
        }

        private void OnDisable()
        {
            if (_smoothScrollCoroutine != null)
            {
                StopCoroutine(_smoothScrollCoroutine);
                _smoothScrollCoroutine = null;
            }
        }

        public void ActivityListScrollToTop()
        {
            if (_scrollRect != null)
            {
                _scrollRect.verticalNormalizedPosition = 1f;
            }
        }

        public void ActivityListScrollToBottom()
        {
            if (_scrollRect != null)
            {
                _scrollRect.verticalNormalizedPosition = 0f;
            }
        }

        public void ActivityListScrollToTopSmooth(float duration = 0.3f)
        {
            if (_scrollRect == null)
            {
                return;
            }

            if (!isActiveAndEnabled || !gameObject.activeInHierarchy || duration <= 0f)
            {
                _scrollRect.verticalNormalizedPosition = 1f;
                return;
            }

            if (_smoothScrollCoroutine != null)
            {
                StopCoroutine(_smoothScrollCoroutine);
            }

            _smoothScrollCoroutine = StartCoroutine(SmoothScrollToTop(duration));
        }

        private IEnumerator SmoothScrollToTop(float duration)
        {
            if (_scrollRect == null)
            {
                _smoothScrollCoroutine = null;
                yield break;
            }

            var start = _scrollRect.verticalNormalizedPosition;
            var elapsed = 0f;

            while (elapsed < duration)
            {
                if (_scrollRect == null)
                {
                    _smoothScrollCoroutine = null;
                    yield break;
                }

                elapsed += Time.deltaTime;
                var t = Mathf.Clamp01(elapsed / duration);
                _scrollRect.verticalNormalizedPosition = Mathf.Lerp(start, 1f, t);
                yield return null;
            }

            if (_scrollRect != null)
            {
                _scrollRect.verticalNormalizedPosition = 1f;
            }

            _smoothScrollCoroutine = null;
        }
    }
}
