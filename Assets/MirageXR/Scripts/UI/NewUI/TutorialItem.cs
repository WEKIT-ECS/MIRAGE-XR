using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class TutorialItem : MonoBehaviour
{
    private const float THRESHOLD_CHANGE = 0.05f;

    [SerializeField] private bool _getIdFromName;
    [SerializeField] private string _id;
    [SerializeField] private GameObject _interactableObject;
    [SerializeField] private bool _isPartOfScrollView;
    [SerializeField] private float _delay;

    private Vector3 _lastTraceablePosition;
    private bool _isTrackingActivated;
    private Transform _traceable;

    public string Id
    {
        get => _getIdFromName ? name : _id;
        set => _id = value;
    }

    public Button Button => _interactableObject != null ? _interactableObject.GetComponentInChildren<Button>() : null;

    public Toggle Toggle => _interactableObject != null ? _interactableObject.GetComponent<Toggle>() : null;

    public TMP_InputField InputField
    {
        get
        {
            if (_interactableObject != null)
            {
                var input = _interactableObject.GetComponent<TMP_InputField>();
                if (input != null) return input;
                input = _interactableObject.GetComponentInParent<TMP_InputField>();
                if (input != null) return input;
            }
            return GetComponent<TMP_InputField>();
        }
    }

    public bool IsPartOfScrollView => _isPartOfScrollView;

    public float Delay => _delay;

    public void SetId(string id)
    {
        this._id = id;
    }

    public void SetInteractableObject(GameObject gameObject)
    {
        this._interactableObject = gameObject;
    }

    public void SetDelay(float delay)
    {
        this._delay = delay;
    }

    public void SetIsPartOfScrollView(bool isPartOfScrollView)
    {
        this._isPartOfScrollView = isPartOfScrollView;
    }

    private void Update()
    {
        if (!_isTrackingActivated)
        {
            return;
        }

        var diffVector = _traceable.position - _lastTraceablePosition;
        if (diffVector.magnitude >= THRESHOLD_CHANGE)
        {
            _lastTraceablePosition = transform.position;
            OnTraceablePositionChanged();
        }
    }

    private void OnTraceablePositionChanged()
    {
        transform.position = _traceable.position;
    }

    public void StartTracking(Transform traceable)
    {
        _isTrackingActivated = true;
        _traceable = traceable;
        _lastTraceablePosition = transform.position;
    }

    public void StopTracking()
    {
        _isTrackingActivated = false;
        _traceable = null;
    }

    public void ScrollToTop()
    {
        if (IsPartOfScrollView)
        {
            var scrollRect = GetComponentInParent<ScrollRect>();
            if (scrollRect)
            {
                scrollRect.verticalNormalizedPosition = 1f;
            }
        }
    }

    public void ScrollIntoView(TutorialStepModelUI.MessagePosition messagePosition)
    {
        if (!IsPartOfScrollView)
        {
            return;
        }

        var scrollRect = GetComponentInParent<ScrollRect>();
        if (scrollRect == null || !scrollRect.vertical || scrollRect.content == null)
        {
            return;
        }

        var viewport = scrollRect.viewport != null ? scrollRect.viewport : (RectTransform)scrollRect.transform;
        var itemRect = transform as RectTransform;
        if (viewport == null || itemRect == null)
        {
            return;
        }

        Canvas.ForceUpdateCanvases();

        var content = scrollRect.content;
        var scrollableHeight = content.rect.height - viewport.rect.height;
        if (scrollableHeight <= 0f)
        {
            return;
        }

        var itemBounds = RectTransformUtility.CalculateRelativeRectTransformBounds(content, itemRect);
        var itemCenterFromTop = content.rect.yMax - itemBounds.center.y;

        float viewportFractionFromTop;
        switch (messagePosition)
        {
            case TutorialStepModelUI.MessagePosition.Top:
                viewportFractionFromTop = 0.68f;
                break;
            case TutorialStepModelUI.MessagePosition.Bottom:
                viewportFractionFromTop = 0.30f;
                break;
            default:
                viewportFractionFromTop = 0.50f;
                break;
        }

        var desiredScrollFromTop = itemCenterFromTop - (viewport.rect.height * viewportFractionFromTop);
        var clampedScrollFromTop = Mathf.Clamp(desiredScrollFromTop, 0f, scrollableHeight);
        scrollRect.StopMovement();
        scrollRect.verticalNormalizedPosition = Mathf.Clamp01(1f - (clampedScrollFromTop / scrollableHeight));
        Canvas.ForceUpdateCanvases();
    }
}
