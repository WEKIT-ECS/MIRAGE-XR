using System;
using System.IO;
using Cysharp.Threading.Tasks;
using i5.Toolkit.Core.VerboseLogging;
using LearningExperienceEngine.DataModel;
using LearningExperienceEngine.NewDataModel;
using TMPro;
using UnityEngine;

namespace MirageXR.View
{
    public class ImageContentView : ContentView
    {
        private const string ImageFileName = "image.jpg";
        private const float ScaleZ = 0.05f;
        private const float CaptionVerticalMargin = 0.06f;
        private const float CaptionPaddingX = 0.12f;
        private const float CaptionPaddingY = 0.06f;
        private const float CaptionFontSize = 0.65f;

        [SerializeField] private MeshRenderer meshRenderer;
        [SerializeField] private SpriteRenderer spriteRenderer;
        [SerializeField] private TMP_Text text;

        private Texture2D _texture;
        private Sprite _sprite;
        private Camera _camera;
        private bool _isBillboarded;
        private bool _isPerspectivePlaced;
        private SpriteRenderer _captionBackdrop;
        private Sprite _backdropSprite;

        protected override async UniTask InitializeContentAsync(Content content)
        {
            await base.InitializeContentAsync(content);

            _camera = RootObject.Instance.BaseCamera;
            transform.localScale = new Vector3(transform.localScale.x, transform.localScale.y, ScaleZ);

            if (content is Content<ImageContentData> imageContent)
            {
                Initialized = await InitializeContentAsync(imageContent);
            }
            else
            {
                AppLog.LogError("content is not a Content<ImageContentData>");
            }
        }

        protected override void InitializeBoxCollider()
        {
            base.InitializeBoxCollider();
            BoxCollider.center = Vector3.zero;
            BoxCollider.size = Vector3.one;
        }

        protected override async UniTask OnContentUpdatedAsync(Content content)
        {
            if (content is not Content<ImageContentData> newImageContent || Content is not Content<ImageContentData> oldImageContent)
            {
                return;
            }

            if (newImageContent.ContentData.Image.Id != oldImageContent.ContentData.Image.Id)
            {
                Initialized = false;
                Initialized = await InitializeImageAsync(newImageContent);
            }

            InitializeText(newImageContent);
            InitializeBillboard(newImageContent);
            await base.OnContentUpdatedAsync(content);
        }

        private async UniTask<bool> InitializeContentAsync(Content<ImageContentData> content)
        {
            var result = await InitializeImageAsync(content);
            InitializeText(content);
            InitializeBillboard(content);

            return result;
        }

        private async UniTask<bool> InitializeImageAsync(Content<ImageContentData> content)
        {
            var activityId = RootObject.Instance.ViewManager.ActivityView.ActivityId;
            var folderPath = RootObject.Instance.LEE.AssetsManager.GetContentFileFolderPath(activityId, content.Id, content.ContentData.Image.Id);
            var imagePath = Path.Combine(folderPath, ImageFileName);

            if (!File.Exists(imagePath))
            {
                var cancellationToken = gameObject.GetCancellationTokenOnDestroy();
                var result = await RootObject.Instance.LEE.AssetsManager.TryDownloadAssetUntilSuccessAsync(
                    activityId, content.Id, content.ContentData.Image.Id, cancellationToken, AssetKind.Image);

                if (!result)
                {
                    Debug.LogError($"Image file {imagePath} does not exist");
                    return false;
                }
            }

            var memCheck = AssetMemoryGuard.Instance.CheckFileBeforeUnpack(imagePath, AssetKind.Image, content.Id.ToString());
            if (!memCheck.Allowed)
            {
                AssetMemoryGuard.NotifyBlocked(memCheck);
                return false;
            }

            _texture = await LearningExperienceEngine.Utilities.LoadTextureAsync(imagePath);
            _sprite = Sprite.Create(_texture, new Rect(0, 0, _texture.width, _texture.height), new Vector2(0.5f, 0.5f));

            spriteRenderer.sprite = _sprite;
            spriteRenderer.drawMode = SpriteDrawMode.Sliced;
            spriteRenderer.size = Vector2.one;
            return true;
        }

        private void InitializeText(Content<ImageContentData> content)
        {
            if (text == null)
            {
                return;
            }

            var caption = content?.ContentData?.Text;
            if (!string.IsNullOrWhiteSpace(caption))
            {
                text.gameObject.SetActive(true);
                text.text = caption.Trim();
                ApplyCaptionLayout();
            }
            else
            {
                text.text = string.Empty;
                text.gameObject.SetActive(false);
                if (_captionBackdrop != null)
                {
                    _captionBackdrop.gameObject.SetActive(false);
                }
            }
        }

        private void ApplyCaptionLayout()
        {
            var sx = Mathf.Max(0.05f, Mathf.Abs(transform.localScale.x));
            var sy = Mathf.Max(0.05f, Mathf.Abs(transform.localScale.y));
            var sz = Mathf.Max(0.01f, Mathf.Abs(transform.localScale.z));

            // Compensate for non-uniform image scale so text glyphs never stretch/squash
            var uniformWorldScale = Mathf.Clamp(Mathf.Min(sx, sy), 0.25f, 1.5f);
            var rt = text.rectTransform;
            rt.pivot = new Vector2(0.5f, 1.0f);
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);

            var localWidth = sx / uniformWorldScale;
            rt.sizeDelta = new Vector2(localWidth, 0f);
            rt.localScale = new Vector3(uniformWorldScale / sx, uniformWorldScale / sy, 1f / sz);
            // Local -0.5 is always the exact bottom edge of the image regardless of transform.localScale.y
            var marginLocalY = CaptionVerticalMargin * (uniformWorldScale / sy);
            rt.localPosition = new Vector3(0f, -0.5f - marginLocalY, -0.02f / sz);

            text.alignment = TextAlignmentOptions.Top;
            text.enableWordWrapping = true;
            text.fontSize = CaptionFontSize;
            text.color = Color.white;
            text.ForceMeshUpdate();

            EnsureCaptionBackdrop();
            if (_captionBackdrop != null)
            {
                var preferred = text.GetPreferredValues(text.text, localWidth, Mathf.Infinity);
                var bgWidth = Mathf.Clamp(preferred.x + CaptionPaddingX, 0.2f, localWidth + CaptionPaddingX);
                var bgHeight = Mathf.Max(0.12f, preferred.y + CaptionPaddingY);

                _captionBackdrop.gameObject.SetActive(true);
                _captionBackdrop.transform.localPosition = new Vector3(0f, -bgHeight * 0.5f + CaptionPaddingY * 0.1f, 0.01f);
                _captionBackdrop.transform.localScale = Vector3.one;
                _captionBackdrop.size = new Vector2(bgWidth, bgHeight);
            }
        }

        private void EnsureCaptionBackdrop()
        {
            if (_captionBackdrop != null)
            {
                return;
            }

            var bgGo = new GameObject("CaptionBackdrop", typeof(SpriteRenderer));
            bgGo.transform.SetParent(text.transform, false);
            _captionBackdrop = bgGo.GetComponent<SpriteRenderer>();
            _captionBackdrop.drawMode = SpriteDrawMode.Sliced;
            _captionBackdrop.color = new Color(0f, 0f, 0f, 0.65f);
            _captionBackdrop.sortingOrder = spriteRenderer != null ? spriteRenderer.sortingOrder + 1 : 1;

            if (_backdropSprite == null)
            {
                var tex = Texture2D.whiteTexture;
                _backdropSprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), tex.width);
            }
            _captionBackdrop.sprite = _backdropSprite;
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

        private void InitializeBillboard(Content<ImageContentData> content)
        {
            _isBillboarded = content.ContentData.IsBillboarded;
            _isPerspectivePlaced = content.ContentData.IsPerspectivePlaced;
        }

        private void LateUpdate()
        {
            if (_isBillboarded && !_isPerspectivePlaced && _camera != null)
            {
                DoBillboarding();
            }
        }

        private void DoBillboarding()
        {
            var newRotation = _camera.transform.eulerAngles;
            newRotation.x = 0;
            newRotation.z = 0;
            transform.eulerAngles = newRotation;
        }

        private void OnDestroy()
        {
            if (_backdropSprite != null) Destroy(_backdropSprite);
            if (_sprite != null) Destroy(_sprite);
            if (_texture != null) Destroy(_texture);
        }
    }
}
