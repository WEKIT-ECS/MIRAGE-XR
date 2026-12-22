using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using ContentType = LearningExperienceEngine.DataModel.ContentType;

public class ContentHintView : PopupBase
{
    [SerializeField] private Image _image;
    [SerializeField] private TMP_Text _txtLabel;
    [SerializeField] private TMP_Text _txtHint;

    private ContentType _type;

    public override void Initialization(Action<PopupBase> onClose, params object[] args)
    {
        _canBeClosedByOutTap = true;
        base.Initialization(onClose, args);
        UpdateView();
    }

    protected override bool TryToGetArguments(params object[] args)
    {
        try
        {
            _type = (ContentType)args[0];
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private void UpdateView()
    {
        _image.sprite = RootView_v2.Instance.GetContentTypeSprite(_type);
        _txtLabel.text = RootView_v2.Instance.GetContentTypeLabel(_type);
        _txtHint.text = GetHintText(_type);

        LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)transform);
    }

    private static string GetHintText(ContentType type)
    {
        switch (type)
        {
            case ContentType.Image:
                return "Take a photo or choose an image and place it as an augmentation in this step.";
            case ContentType.Video:
                return "Record or choose a video and attach it as an augmentation in this step.";
            case ContentType.Audio:
                return "Record audio and attach it to a step. You can make the audio spatial (3D), so it plays from a location in space, or non-spatial (2D).";
            case ContentType.Label:
                return "Attach a floating text label to a specific location in 3D space.";
            case ContentType.PostIt:
                return "Attach a sticky note annotation to a specific location in 3D space.";
            case ContentType.Model:
                return "Import 3D models from Sketchfab and place them into your step.";
            case ContentType.Instructor:
                return "Add an AI-powered Virtual Instructor avatar to guide learners, answer voice questions, and support step-by-step training.";
            default:
                return "Add an augmentation to this step.";
        }
    }
}
