using System;
using DG.Tweening;
using i5.Toolkit.Core.VerboseLogging;
using MirageXR;
using UnityEngine;
using UnityEngine.UI;

public class OnboardingTutorialView : PopupBase
{
    private const float FADE_TIME = 0.2f;

    [SerializeField] private PageView _pageView;
    [SerializeField] private CanvasGroup _buttonsCanvasGroup;
    [SerializeField] private Button _btnPrevious;
    [SerializeField] private Button _btnNext;
    [SerializeField] private Button _btnSkip;
    [SerializeField] private Button _btnSkipTutorials;
    [SerializeField] private Button _btnEditingTutorial;
    [SerializeField] private Toggle _toggleDontShowAgain;

    private Action<bool> _onFinished;

    public override void Initialization(Action<PopupBase> onClose, params object[] args)
    {
        base.Initialization(onClose, args);

        _btnPrevious.onClick.AddListener(OnPreviousButtonPressed);
        _btnNext.onClick.AddListener(OnNextButtonPressed);
        _btnSkip.onClick.AddListener(OnSkipButtonPressed);
        _btnSkipTutorials.onClick.AddListener(OnSkipButtonPressed);
        _btnEditingTutorial.onClick.AddListener(OnEditingTutorialButtonPressed);
        _pageView.onMoveBegin.AddListener(OnPageMoveBegin);
        _pageView.onMoveEnd.AddListener(OnPageMoveEnd);

        var auth = RootObject.Instance?.LEE?.AuthorizationManager;
        var isLoggedIn = auth != null && auth.LoggedIn();
        _btnEditingTutorial.gameObject.SetActive(!isLoggedIn || auth.CanCreateActivity);

        _btnPrevious.gameObject.SetActive(false);
        _btnNext.gameObject.SetActive(true);
        _btnSkip.gameObject.SetActive(true);
        _btnSkipTutorials.gameObject.SetActive(false);

        if (_toggleDontShowAgain != null)
        {
            _toggleDontShowAgain.SetIsOnWithoutNotify(LearningExperienceEngine.UserSettings.dontShowOnboarding);
            _toggleDontShowAgain.GetComponent<SwitchToggle>()?.ForceUpdateView();
            _toggleDontShowAgain.onValueChanged.AddListener(OnDontShowAgainChanged);
        }
    }

    private void OnDontShowAgainChanged(bool value)
    {
        LearningExperienceEngine.UserSettings.dontShowOnboarding = value;
    }

    protected override bool TryToGetArguments(params object[] args)
    {
        _onFinished = null;
        if (args != null && args.Length > 0 && args[0] is Action<bool> onFinished)
        {
            _onFinished = onFinished;
        }
        return true;
    }

    private void OnPreviousButtonPressed()
    {
        _pageView.MovePrevious();
    }

    private void OnNextButtonPressed()
    {
        _pageView.MoveNext();
    }

    private void OnSkipButtonPressed()
    {
        var callback = _onFinished;
        _onFinished = null;
        Close();
        callback?.Invoke(false);
    }

    private void OnEditingTutorialButtonPressed()
    {
        var auth = RootObject.Instance?.LEE?.AuthorizationManager;
        var isLoggedIn = auth != null && auth.LoggedIn();
        var callback = _onFinished;
        _onFinished = null;
        Close();
        if (isLoggedIn)
        {
            TutorialManager.Instance.StartNewMobileEditingTutorial();
        }
        else
        {
            callback?.Invoke(true);
        }
    }

    private async void OnPageMoveBegin(int index)
    {
        await _buttonsCanvasGroup.DOFade(0, FADE_TIME).AsyncWaitForCompletion();

        _btnPrevious.gameObject.SetActive(false);
        _btnNext.gameObject.SetActive(false);
        _btnSkip.gameObject.SetActive(false);
        _btnSkipTutorials.gameObject.SetActive(false);
    }

    private void OnPageMoveEnd(int index)
    {
        switch (index)
        {
            case 0:
                _btnPrevious.gameObject.SetActive(false);
                _btnNext.gameObject.SetActive(true);
                _btnSkip.gameObject.SetActive(true);
                _btnSkipTutorials.gameObject.SetActive(false);
                break;
            case 1:
            case 2:
            case 3:
                _btnPrevious.gameObject.SetActive(true);
                _btnNext.gameObject.SetActive(true);
                _btnSkip.gameObject.SetActive(true);
                _btnSkipTutorials.gameObject.SetActive(false);
                break;
            case 4:
                _btnPrevious.gameObject.SetActive(true);
                _btnNext.gameObject.SetActive(false);
                _btnSkip.gameObject.SetActive(false);
                _btnSkipTutorials.gameObject.SetActive(true);
                break;
            default:
                Debug.LogError("Page View: Out of range");
                break;
        }

        _buttonsCanvasGroup.DOFade(1f, FADE_TIME);
    }
}
