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

        protected Content Content;
        protected bool IsContentUpdate;

        public override void Initialization(Action<PopupBase> onClose, params object[] args)
        {
            base.Initialization(onClose, args);
            _btnAccept?.onClick.AddListener(OnAccept);
            _btnClose?.onClick.AddListener(Close);
            if (IsContentUpdate && Content != null)
            {
                EnsureInteractionsButton();
            }
        }

        private void EnsureInteractionsButton()
        {
            if (_btnAccept == null || _btnAccept.transform.parent == null || transform.Find("BtnInteractions") != null)
            {
                return;
            }
            var btnGo = new GameObject("BtnInteractions", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button), typeof(LayoutElement));
            btnGo.layer = gameObject.layer;
            btnGo.transform.SetParent(_btnAccept.transform.parent, false);
            btnGo.GetComponent<Image>().color = new Color(0.24f, 0.30f, 0.56f, 0.95f);
            var le = btnGo.GetComponent<LayoutElement>();
            le.preferredHeight = 40f;
            le.preferredWidth = 140f;

            var txtGo = new GameObject("Label", typeof(RectTransform), typeof(CanvasRenderer), typeof(TMPro.TextMeshProUGUI));
            txtGo.layer = btnGo.layer;
            txtGo.transform.SetParent(btnGo.transform, false);
            var rt = txtGo.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            var tmp = txtGo.GetComponent<TMPro.TextMeshProUGUI>();
            tmp.text = "Interactions";
            tmp.fontSize = 18f;
            tmp.color = Color.white;
            tmp.alignment = TMPro.TextAlignmentOptions.Center;
            tmp.raycastTarget = false;

            btnGo.GetComponent<Button>().onClick.AddListener(() =>
            {
                if (Content != null)
                {
                    InteractionSettingsPanel.Show(Content);
                }
            });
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
