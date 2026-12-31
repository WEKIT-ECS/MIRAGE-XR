using Cysharp.Threading.Tasks;
using i5.Toolkit.Core.VerboseLogging;
using LearningExperienceEngine.DataModel;
using LearningExperienceEngine.NewDataModel;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MirageXR.View
{
    /// <summary>
    /// v2 runtime view for Post-It sticky note augmentations (ContentType.PostIt = 13).
    /// </summary>
    public class PostItContentView : ContentView
    {
        private static readonly Color DefaultBackgroundColor = new Color(1f, 0.96f, 0.62f, 1f);

        [SerializeField] private Canvas canvas;
        [SerializeField] private Image backgroundImage;
        [SerializeField] private TMP_Text noteText;

        private Camera _camera;
        private bool _isBillboarded = true;

        protected override async UniTask InitializeContentAsync(Content content)
        {
            await base.InitializeContentAsync(content);
            _camera = RootObject.Instance?.BaseCamera ?? Camera.main;

            if (content is Content<PostItContentData> postItContent)
            {
                ApplyPostItData(postItContent.ContentData);
                Initialized = true;
            }
            else
            {
                AppLog.LogError("[PostItContentView] content is not a Content<PostItContentData>");
            }
        }

        protected override async UniTask OnContentUpdatedAsync(Content content)
        {
            if (content is Content<PostItContentData> postItContent)
            {
                ApplyPostItData(postItContent.ContentData);
            }

            await base.OnContentUpdatedAsync(content);
        }

        private void ApplyPostItData(PostItContentData data)
        {
            if (data == null)
            {
                return;
            }

            _isBillboarded = data.IsBillboarded;

            if (canvas != null)
            {
                canvas.worldCamera = _camera;
            }

            if (backgroundImage != null)
            {
                backgroundImage.color = data.BackgroundColor.a > 0f ? data.BackgroundColor : DefaultBackgroundColor;
            }

            if (noteText != null)
            {
                noteText.text = data.Text ?? string.Empty;
                noteText.color = data.FontColor;
                noteText.fontSize = data.FontSize > 0 ? data.FontSize : 18;
            }
        }

        public override InteractionCapabilities GetInteractionCapabilities()
        {
            return new InteractionCapabilities
            {
                SupportedTriggers = new[] { TriggerType.Tap, TriggerType.Detect, TriggerType.Proximity, TriggerType.Event },
                SupportedReactions = new[] { ReactionType.SetVisibility, ReactionType.Highlight, ReactionType.EmitEvent, ReactionType.JumpToStep, ReactionType.JumpToActivity, ReactionType.InjectAiPrompt },
                SupportsVisibleOnStepStart = true,
                SupportsPlayOnStepStart = false,
                SupportsPlacementTarget = false
            };
        }

        protected override void InitializeBoxCollider()
        {
            base.InitializeBoxCollider();
            if (BoxCollider != null)
            {
                BoxCollider.center = Vector3.zero;
                BoxCollider.size = new Vector3(0.32f, 0.32f, 0.04f);
            }
        }

        private void LateUpdate()
        {
            if (!_isBillboarded)
            {
                return;
            }

            if (_camera == null)
            {
                _camera = RootObject.Instance?.BaseCamera ?? Camera.main;
            }

            if (_camera == null)
            {
                return;
            }

            var euler = _camera.transform.eulerAngles;
            euler.x = 0f;
            euler.z = 0f;
            transform.eulerAngles = euler;
        }
    }
}
