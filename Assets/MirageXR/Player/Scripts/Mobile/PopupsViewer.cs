using System.Collections.Generic;
using MirageXR;
using UnityEngine;
using UnityEngine.UI;

public class PopupsViewer : MonoBehaviour
{
    public static PopupsViewer Instance { get; private set; }

    [SerializeField] private Button _btnBackground;

    private readonly Stack<PopupBase> _stack = new Stack<PopupBase>();

    private void Awake()
    {
        if (Instance != null)
        {
            Debug.LogError($"{Instance.GetType().FullName} must only be a single copy!");
            return;
        }

        Instance = this;
    }

    private void OnDestroy()
    {
        Instance = null;
    }

    private void Start()
    {
        _btnBackground.onClick.AddListener(OnOutTap);
    }

    public PopupBase Show(PopupBase popupPrefab, params object[] args)
    {
        if (popupPrefab == null) return null;

        foreach (var existing in _stack)
        {
            if (existing != null && existing.GetType() == popupPrefab.GetType() && !existing.isMarkedToDelete)
            {
                existing.gameObject.SetActive(true);
                existing.transform.SetAsLastSibling();
                UpdateView();
                return existing;
            }
        }

        var popup = Instantiate(popupPrefab, transform);
        _stack.Push(popup);
        popup.gameObject.SetActive(false);
        popup.Initialization(OnClose, args);
        UpdateView();

        return popup;
    }

    public PopupBase Show(PopupBase popupPrefab, Vector3 position, params object[] args)
    {
        var popup = Show(popupPrefab, args);
        popup.transform.position = position;
        return popup;
    }

    private void UpdateView()
    {
        while (_stack.Count > 0)
        {
            var popup = _stack.Peek();
            if (popup == null || popup.isMarkedToDelete)
            {
                _stack.Pop();
                DestroyPopup(popup);
                continue;
            }

            ShowPopup(popup);
            return;
        }

        if (_btnBackground != null)
        {
            _btnBackground.gameObject.SetActive(false);
        }
    }

    private void ShowPopup(PopupBase popup)
    {
        popup.gameObject.SetActive(true);
        popup.transform.SetAsLastSibling();
        if (_btnBackground != null)
        {
            var lastSiblingIndex = popup.transform.GetSiblingIndex();
            _btnBackground.transform.SetSiblingIndex(Mathf.Max(0, lastSiblingIndex - 1));
            _btnBackground.gameObject.SetActive(popup.showBackground);
        }
    }

    private void OnOutTap()
    {
        if (_stack.Count == 0)
        {
            return;
        }

        var popup = _stack.Peek();
        if (popup.canBeClosedByOutTap)
        {
            popup.Close();
        }

        EventManager.NotifyOnTutorialPopupCloseClicked();
    }

    private void OnClose(PopupBase popup)
    {
        if (_stack.Count <= 0)
        {
            Debug.LogError("Stack is empty!");
            return;
        }

        if (_stack.Peek() == popup)
        {
            DestroyPopup(_stack.Pop());
            UpdateView();
        }
    }

    private static void DestroyPopup(PopupBase popup)
    {
        if (popup == null)
        {
            return;
        }

        if (Application.isPlaying)
        {
            Destroy(popup.gameObject);
        }
        else
        {
            DestroyImmediate(popup.gameObject);
        }
    }
}
