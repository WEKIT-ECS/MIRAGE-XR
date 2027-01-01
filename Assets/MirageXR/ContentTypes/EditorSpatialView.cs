using System;
using System.Collections.Generic;
using LearningExperienceEngine.DataModel;
using UnityEngine;
using UnityEngine.UI;

namespace MirageXR
{
    public abstract class EditorSpatialView : PopupBase
    {
        [SerializeField] protected Button _btnAccept;
        [SerializeField] private Button _btnClose;
        [SerializeField] protected Button _btnInteractions;

        protected Content Content;
        protected bool IsContentUpdate;

        public override void Initialization(Action<PopupBase> onClose, params object[] args)
        {
            base.Initialization(onClose, args);
            _btnAccept?.onClick.AddListener(OnAccept);
            _btnClose?.onClick.AddListener(Close);

            if (_btnInteractions != null)
            {
                _btnInteractions.onClick.RemoveListener(OnInteractionsClicked);
                _btnInteractions.onClick.AddListener(OnInteractionsClicked);
                _btnInteractions.gameObject.SetActive(IsContentUpdate && Content != null);
            }
        }

        private void OnInteractionsClicked()
        {
            if (Content != null)
            {
                MenuManager.Instance?.ShowInteractionSettingsView(Content);
            }
        }

        protected abstract void OnAccept();

        protected override bool TryToGetArguments(params object[] args)
        {
            Content = null;
            IsContentUpdate = false;

            if (args != null)
            {
                foreach (var arg in args)
                {
                    if (arg is Content obj)
                    {
                        Content = obj;
                        IsContentUpdate = true;
                        break;
                    }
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
}
