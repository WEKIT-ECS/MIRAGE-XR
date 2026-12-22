using System;
using System.IO;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.UI;

namespace MirageXR
{
    public class ImageSelectPopupView : PopupBase
    {
        private const int MaxPictureSize = 1024;

        [SerializeField] private RectTransform imageHolder;
        [SerializeField] private RawImage image;
        [SerializeField] private Button buttonClose;
        [SerializeField] private Button buttonGallery;
        [SerializeField] private Button buttonCamera;
        [SerializeField] private Button buttonApply;

        private Texture2D _texture;
        private Texture2D _capturedImage;
        private string _capturedFileName;
        private Action<Texture2D> _onApply;
        private Action<Texture2D, string> _onApplyWithName;

        public override void Initialization(Action<PopupBase> onClose, params object[] args)
        {
            buttonClose.onClick.AddListener(OnButtonCloseClicked);
            buttonGallery.onClick.AddListener(OnButtonGalleryClicked);
            buttonCamera.onClick.AddListener(OnButtonCameraClicked);
            buttonApply.onClick.AddListener(OnButtonApplyClicked);

            base.Initialization(onClose, args);

            if (_texture)
            {
                SetPreviewAsync(_texture).Forget();
            }
        }

        private void OnButtonApplyClicked()
        {
            _onApplyWithName?.Invoke(_capturedImage, _capturedFileName);
            _onApply?.Invoke(_capturedImage);
            Close();
        }

        private void OnButtonCameraClicked()
        {
            CaptureImage();
        }

        private void OnButtonGalleryClicked()
        {
            PickImage(MaxPictureSize);
        }

        private void OnButtonCloseClicked()
        {
            Close();
        }

        protected override bool TryToGetArguments(params object[] args)
        {
            if (args == null || args.Length == 0)
            {
                return false;
            }

            if (args is { Length: > 0 })
            {
                if (args[0] is Action<Texture2D, string> onApplyWithName)
                {
                    _onApplyWithName = onApplyWithName;
                }
                else
                {
                    _onApply = args[0] as Action<Texture2D>;
                }
            }

            if (args is { Length: > 1 })
            {
                _texture = args[1] as Texture2D;
            }

            return true;
        }

        private void PickImage(int maxSize)
        {
            SpatialMediaPicker.PickImage(path =>
            {
                if (this == null || string.IsNullOrEmpty(path))
                {
                    return;
                }

                var texture2D = SpatialMediaPicker.LoadImageTexture(path, maxSize);

                if (texture2D == null)
                {
                    Debug.Log("Couldn't load texture from " + path);
                    return;
                }

                if (_capturedImage)
                {
                    Destroy(_capturedImage);
                }
                _capturedImage = texture2D;
                _capturedFileName = Path.GetFileName(path);

                SetPreviewAsync(texture2D).Forget();
            });
        }

        private void CaptureImage()
        {
            RootObject.Instance.ImageTargetManager.enabled = false;
            NativeCameraController.TakePicture(OnPictureTaken);
        }

        private void OnPictureTaken(bool result, Texture2D texture2D)
        {
            RootObject.Instance.ImageTargetManager.enabled = true;
            if (!result)
            {
                return;
            }

            if (_capturedImage)
            {
                Destroy(_capturedImage);
            }
            _capturedImage = texture2D;
            _capturedFileName = "thumbnail.jpg";

            SetPreviewAsync(texture2D).Forget();
        }
 
#if VISION_OS  //TODO: temp
        private Image _image;
        private async UniTask SetPreviewAsync(Texture2D texture2D)
        {
            if (_image == null)
            {
                var obj = image.gameObject;
                DestroyImmediate(image);
                _image = obj.AddComponent<Image>();
            }

            _image.gameObject.SetActive(true);
            var sprite = Utilities.TextureToSprite(texture2D);
            _image.sprite = sprite;
            await UniTask.NextFrame(PlayerLoopTiming.EarlyUpdate);
            var size = LearningExperienceEngine.Utilities.FitRectByWidth(imageHolder.rect.width, new Vector2(texture2D.width, texture2D.height));
            _image.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, size.x);
            _image.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, size.y);
#else
        private async UniTask SetPreviewAsync(Texture2D texture2D)
        {
            image.gameObject.SetActive(true);
            image.texture = texture2D;
            await UniTask.NextFrame(PlayerLoopTiming.EarlyUpdate);
            var size = LearningExperienceEngine.Utilities.FitRectToRect(imageHolder.rect.size, new Vector2(texture2D.width, texture2D.height));
            image.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, size.y);
            image.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, size.x);
#endif
        }
    }
}
