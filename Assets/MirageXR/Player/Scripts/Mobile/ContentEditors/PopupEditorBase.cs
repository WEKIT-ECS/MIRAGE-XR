using LearningExperienceEngine;
using System;
using System.Collections.Generic;
using LearningExperienceEngine.DataModel;
using MirageXR;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using ContentType = LearningExperienceEngine.DataModel.ContentType;

public abstract class PopupEditorBase : PopupBase
{
    protected const string HTTP_PREFIX = "http://";
    protected const string RESOURCES_PREFIX = "resources://";

    protected static LearningExperienceEngine.ActivityManager activityManager => LearningExperienceEngine.LearningExperienceEngine.Instance.ActivityManagerOld;
    protected static LearningExperienceEngine.AugmentationManager augmentationManager => LearningExperienceEngine.LearningExperienceEngine.Instance.AugmentationManager;

    [SerializeField] protected Image _icon;
    [SerializeField] protected TMP_Text _txtLabel;
    [SerializeField] protected Button _btnAccept;
    [SerializeField] protected Button _btnClose;

    public abstract LearningExperienceEngine.DataModel.ContentType editorForType { get; }

    protected LearningExperienceEngine.ToggleObject _content;
    protected LearningExperienceEngine.Action _step;
    
    protected Content Content;
    protected bool IsContentUpdate;
    
    public override void Initialization(Action<PopupBase> onClose, params object[] args)
    {
        base.Initialization(onClose, args);
        _canBeClosedByOutTap = false;
        _btnAccept.onClick.AddListener(OnAccept);
        _btnClose.onClick.AddListener(Close);
        UpdateBaseView();
    }

    protected virtual void OnAccept()
    {
        LearningExperienceEngine.EventManager.NotifyActionModified(_step);
        LearningExperienceEngine.LearningExperienceEngine.Instance.ActivityManagerOld.SaveData();
    }

    protected virtual void UpdateBaseView()
    {
        _icon.sprite = RootView_v2.Instance.GetContentTypeSprite(editorForType);
        _txtLabel.text = RootView_v2.Instance.GetContentTypeLabel(editorForType);
    }

    protected virtual Vector3 GetOffset()
    {
        var mainCamera = Camera.main;
        var startingPosition = mainCamera ? mainCamera.transform.position + mainCamera.transform.forward * 1.5f : Vector3.forward * 1.5f;

        var workplaceManager = LearningExperienceEngine.LearningExperienceEngine.Instance.WorkplaceManager;
        var detectable = workplaceManager.GetDetectable(workplaceManager.GetPlaceFromTaskStationId(_step.id));
        if (detectable == null)
        {
            return startingPosition;
        }

        var originT = GameObject.Find(detectable.id);   // TODO: replace by direct reference to the object
        if (!originT)
        {
            Debug.LogError($"Can't find detectable {detectable.id}");
            return startingPosition;
        }

        var detectableBehaviour = originT.GetComponent<DetectableBehaviour>();
        if (!detectableBehaviour)
        {
            Debug.LogError($"Can't find DetectableBehaviour");
            return startingPosition;
        }

        var attachedObject = detectableBehaviour.AttachedObject;
        return attachedObject ? attachedObject.transform.InverseTransformPoint(startingPosition) : startingPosition;
    }

    protected override bool TryToGetArguments(params object[] args)
    {
        if (args == null)
        {
            return true;
        }

        foreach (var arg in args)
        {
            switch (arg)
            {
                case LearningExperienceEngine.Action step:
                    _step = step;
                    break;
                case LearningExperienceEngine.ToggleObject legacyContent:
                    _content = legacyContent;
                    break;
                case Content obj:
                    Content = obj;
                    IsContentUpdate = true;
                    break;
            }
        }

        return true;
    }

    protected Content<T> CreateContent<T>(ContentType type) where T : ContentData, new()
    {
        if (IsContentUpdate)
        {
            if (Content is not Content<T> content)
            {
                return null;
            }

            var copy = content.ShallowCopy();
            copy.ContentData = new T();
            if (copy.ContentData is ModelContentData newModel && content.ContentData is ModelContentData oldModel)
            {
                newModel.CopyModelInteractionMetadataFrom(oldModel);
            }
            else
            {
                copy.ContentData.CopyInteractionMetadataFrom(content.ContentData);
            }
            return copy;
        }

        var step = RootObject.Instance.LEE.StepManager.CurrentStep;
        return new Content<T>
        {
            Id = Guid.NewGuid(),
            CreationDate = DateTime.UtcNow,
            IsVisible = true,
            Steps = new List<Guid> { step.Id },
            Type = type,
            ContentData = new T(),
            Location = Location.GetIdentityLocation()
        };
    }
}