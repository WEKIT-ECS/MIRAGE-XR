using MirageXR;
using System;
using System.Collections.Generic;
using System.Linq;
using LearningExperienceEngine.DataModel;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using ContentType = LearningExperienceEngine.DataModel.ContentType;

public class ContentListItem_v2 : MonoBehaviour
{
    private static LearningExperienceEngine.ActivityManager activityManager => LearningExperienceEngine.LearningExperienceEngine.Instance.ActivityManagerOld;

    [SerializeField] private TMP_Text _txtType;
    [SerializeField] private TMP_Text _txtName;
    [SerializeField] private Image _imgType;
    [SerializeField] private Button _btnSettings;
    [SerializeField] private Button _btnListItem;
    [SerializeField] private KeepAliveView _keepAliveViewPrefab;
    [SerializeField] private InteractionSettingsPanel _interactionSettingsPopupPrefab;

    private ContentListView_v2 _parentView;
    private Content _content;
    private ContentType _type;
    private int _from;
    private int _to;

    private Action<Content> _onListItemPressed;

    private int _maxStepIndex => activityManager.ActionsOfTypeAction.Count;

    public void Initialization(ContentListView_v2 parentView, Action<Content> onListItemPressed)
    {
        _parentView = parentView;
        _onListItemPressed = onListItemPressed;
        _btnSettings.onClick.AddListener(OnSettingsPressed);
        _btnListItem.onClick.AddListener(OnListItemPressed);
    }

    public void UpdateView(Content content)
    {
        _content = content;
        _type = _content.Type;
        _txtType.text = RootView_v2.Instance.GetContentTypeLabel(_type);
        _txtName.text = _content.Type.ToString();

        _imgType.sprite = RootView_v2.Instance.GetContentTypeSprite(_type);

        var stepList = activityManager.ActionsOfTypeAction;

        //_from = stepList.FindIndex(step => step.enter.activates.Any(t => t.poi == _content.poi));
        //_to = stepList.FindLastIndex(step => step.enter.activates.Any(t => t.poi == _content.poi));

        /*if (_parentView.navigatorId == _content.poi)
        {
            TaskStationDetailMenu.Instance.NavigatorTarget = ActionListMenu.CorrectTargetObject(_content);
        }*/


    }

    private void OnSettingsPressed()
    {
        bool isLocked = _content.Location?.IsLocked ?? false;
        string lockText = isLocked ? "Unlock" : "Lock";

        RootView_v2.Instance.dialog.ShowBottomMultiline("Settings",
            ("Edit", EditContent, false),
            ("Interactions", OpenInteractionsPanel, false),
            (lockText, ToggleLock, false),
            ("Delete", DeleteContent, true));
    }

    private void OpenInteractionsPanel()
    {
        if (_content == null)
        {
            return;
        }

        if (_interactionSettingsPopupPrefab == null)
        {
            Debug.LogError("[ContentListItem_v2] _interactionSettingsPopupPrefab is not assigned.");
            return;
        }

        PopupsViewer.Instance.Show(_interactionSettingsPopupPrefab, _content);
    }

    private void ToggleLock()
    {
        if (_content.Location == null)
        {
            _content.Location = Location.GetDefaultStartLocation();
        }

        _content.Location.IsLocked = !_content.Location.IsLocked;
        RootObject.Instance.LEE.ContentManager.UpdateContent(_content);
    }

    private void OnListItemPressed()
    {
        _onListItemPressed?.Invoke(_content);
    }

    private void EditContent()  //TODO: 
    {
        //var type = LearningExperienceEngine.ContentTypeExtension.ParsePredicate(_content.predicate);
        var editor =  ((IEnumerable<PopupEditorBase>)RootView_v2.Instance.editors).FirstOrDefault(t => t.editorForType == _type);
        if (editor == null)
        {
            Debug.LogError($"there is no editor for the type {_type}");
            return;
        }

        PopupsViewer.Instance.Show(editor, _parentView.currentStep, _content);
    }

    private void LocateContent()
    {
        //_parentView.navigatorId = _parentView.navigatorId != _content.poi ? _content.poi : null;
    }

    private void RenameContent()
    {
        //not implemented
    }

    private void DeleteContent()
    {
        RootView_v2.Instance.dialog.ShowMiddle("Warning!", "Are you sure you want to delete this content?",
            "Yes", () =>
            {
                RootObject.Instance.LEE.ContentManager.RemoveContent(_content.Id);
                
                /*LearningExperienceEngine.LearningExperienceEngine.Instance.AugmentationManager.DeleteAugmentation(_content);
                if (_parentView.navigatorId == _content.poi)
                {
                    TaskStationDetailMenu.Instance.NavigatorTarget = null;
                }*/
            }, "No", null);
    }

    private void ChangeKeepAlive()
    {
        if (_maxStepIndex < 2)
        {
            Toast.Instance.Show("First add a new step");
            return;
        }

        PopupsViewer.Instance.Show(_keepAliveViewPrefab, _maxStepIndex, _from, _to, (Action<int, int>)OnKeepAliveChange);
    }

    private void OnKeepAliveChange(int from, int to)
    {
        _from = from;
        _to = to;
        UpdateStep();
    }

    private void UpdateStep()
    {
        /*LearningExperienceEngine.LearningExperienceEngine.Instance.AugmentationManager.AddAllAugmentationsBetweenSteps(_from, _to, _content, Vector3.zero);
        if (_type == ContentType.CHARACTER)
        {
            activityManager.SaveData();
        }

        _parentView.UpdateView();*/
    }
}
