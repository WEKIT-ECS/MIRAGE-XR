using System;
using System.IO;
using Cysharp.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MirageXR
{
    public class ActivitySharePopupView : PopupBase
    {
        [SerializeField] private Button _btnClose;
        [SerializeField] private TMP_Text _txtTitle;
        [SerializeField] private TMP_Text _txtScheduled;
        [SerializeField] private TMP_InputField _inputInviteCode;
        [SerializeField] private Button _btnCopyInviteCode;
        [SerializeField] private RawImage _imgQrCode;
        [SerializeField] private Button _btnZoomQr;
        [SerializeField] private GameObject _qrZoomOverlay;
        [SerializeField] private RawImage _imgZoomedQrCode;
        [SerializeField] private Button _btnCloseQrZoom;
        [SerializeField] private TMP_Text _txtZoomTitle;
        [SerializeField] private TMP_InputField _inputRecipientEmail;
        [SerializeField] private Button _btnShareWhatsApp;
        [SerializeField] private Button _btnSendEmailInvite;
        [SerializeField] private Button _btnCopyInvite;

        private Guid _activityId;
        private string _activityTitle = string.Empty;
        private string _activityDescription = string.Empty;
        private string _inviteCode = string.Empty;
        private DateTime? _trainingDate;
        private Texture2D _qrTexture;

        protected override bool TryToGetArguments(params object[] args)
        {
            var activity = RootObject.Instance?.LEE?.ActivityManager?.Activity;
            if (activity != null)
            {
                _activityId = activity.Id;
                _activityTitle = activity.Name ?? string.Empty;
                _activityDescription = activity.Description ?? string.Empty;
                _trainingDate = activity.TrainingDate;
                _inviteCode = RootObject.Instance.LEE.ActivityManager.EnsureInvitationCode();
            }

            if (args != null && args.Length > 0 && args[0] is Guid id)
            {
                _activityId = id;
            }
            if (args != null && args.Length > 1 && args[1] is string title)
            {
                _activityTitle = title;
            }
            if (args != null && args.Length > 2 && args[2] is string description)
            {
                _activityDescription = description;
            }
            if (args != null && args.Length > 3 && args[3] is string code)
            {
                _inviteCode = code;
            }
            if (args != null && args.Length > 4 && args[4] is DateTime dt)
            {
                _trainingDate = dt;
            }

            return _activityId != Guid.Empty;
        }

        public override void Initialization(Action<PopupBase> onClose, params object[] args)
        {
            base.Initialization(onClose, args);

            _btnClose?.onClick.AddListener(Close);
            _btnCopyInviteCode?.onClick.AddListener(CopyInviteCodeToClipboard);
            _btnShareWhatsApp?.onClick.AddListener(() => ShareWhatsAppAsync().Forget());
            _btnSendEmailInvite?.onClick.AddListener(() => SendEmailInviteAsync().Forget());
            _btnCopyInvite?.onClick.AddListener(CopyInviteToClipboard);
            _btnZoomQr?.onClick.AddListener(ShowQrZoomOverlay);
            _btnCloseQrZoom?.onClick.AddListener(HideQrZoomOverlay);

            if (_qrZoomOverlay != null)
            {
                _qrZoomOverlay.SetActive(false);
            }

            if (_inputInviteCode != null)
            {
                _inputInviteCode.characterLimit = 6;
                _inputInviteCode.onEndEdit.AddListener(OnInviteCodeEndEdit);
            }

            RefreshView();
        }

        private void OnDestroy()
        {
            if (_qrZoomOverlay != null && _qrZoomOverlay.transform.parent != transform)
            {
                Destroy(_qrZoomOverlay);
            }
            if (_qrTexture != null)
            {
                Destroy(_qrTexture);
                _qrTexture = null;
            }
        }

        private void RefreshView()
        {
            if (_txtTitle != null)
            {
                _txtTitle.text = ActivityInviteFormatter.BuildEventTitle(_activityTitle);
            }

            if (_txtScheduled != null)
            {
                _txtScheduled.text = _trainingDate.HasValue
                    ? $"Scheduled: {CalendarDateHelper.FormatTrainingDateShort(_trainingDate)}"
                    : "Not scheduled yet";
            }

            if (_inputInviteCode != null)
            {
                _inputInviteCode.SetTextWithoutNotify(_inviteCode ?? string.Empty);
            }

            if (_imgQrCode != null && _activityId != Guid.Empty)
            {
                if (_qrTexture != null)
                {
                    Destroy(_qrTexture);
                }
                var deepLink = ActivityInviteFormatter.BuildFolioDeepLink(_activityId);
                _qrTexture = QRCodeGeneratorService.GenerateQRCodeTexture(deepLink, pixelsPerModule: 8);
                if (_qrTexture != null)
                {
                    _qrTexture.filterMode = FilterMode.Point;
                }
                _imgQrCode.texture = _qrTexture;
                if (_imgZoomedQrCode != null)
                {
                    _imgZoomedQrCode.texture = _qrTexture;
                }
            }

            if (_txtZoomTitle != null)
            {
                _txtZoomTitle.text = _activityTitle ?? string.Empty;
            }
        }

        public void ShowQrZoomOverlay()
        {
            if (_qrZoomOverlay == null || _qrTexture == null)
            {
                return;
            }

            if (_imgZoomedQrCode != null)
            {
                _imgZoomedQrCode.texture = _qrTexture;
            }
            if (_txtZoomTitle != null)
            {
                _txtZoomTitle.text = _activityTitle ?? string.Empty;
            }

            if (transform.parent != null && _qrZoomOverlay.transform.parent == transform)
            {
                _qrZoomOverlay.transform.SetParent(transform.parent, false);
            }
            _qrZoomOverlay.transform.SetAsLastSibling();
            if (_qrZoomOverlay.transform is RectTransform rt)
            {
                rt.anchorMin = Vector2.zero;
                rt.anchorMax = Vector2.one;
                rt.offsetMin = Vector2.zero;
                rt.offsetMax = Vector2.zero;
                rt.localScale = Vector3.one;
            }
            _qrZoomOverlay.SetActive(true);
        }

        public void HideQrZoomOverlay()
        {
            if (_qrZoomOverlay == null)
            {
                return;
            }

            _qrZoomOverlay.SetActive(false);
        }

        private void OnInviteCodeEndEdit(string rawCode)
        {
            var normalized = string.IsNullOrWhiteSpace(rawCode)
                ? string.Empty
                : rawCode.Trim().ToUpperInvariant();
            _inviteCode = normalized;
            _inputInviteCode?.SetTextWithoutNotify(normalized);

            var activityManager = RootObject.Instance?.LEE?.ActivityManager;
            if (activityManager?.Activity != null && activityManager.Activity.Id == _activityId)
            {
                activityManager.SetActivityInvitationCode(normalized);
            }
        }

        private async UniTaskVoid ShareWhatsAppAsync()
        {
            var message = ActivityInviteFormatter.BuildInviteMessage(
                _activityId, _activityTitle, _activityDescription, _inviteCode, _trainingDate);
            var (_, qrPngPath) = ActivityInviteFormatter.WriteInviteArtifacts(
                _activityId, _activityTitle, _activityDescription, _inviteCode, _trainingDate, Application.temporaryCachePath);

            var result = await RootObject.Instance.LEE.SharingManager.ShareWhatsAppAsync(message, qrPngPath);
            SetFeedback(result == LearningExperienceEngine.NewDataModel.ShareResult.Shared
                ? "WhatsApp invite ready."
                : "Share cancelled.");
        }

        private async UniTaskVoid SendEmailInviteAsync()
        {
            var recipient = _inputRecipientEmail != null ? _inputRecipientEmail.text.Trim() : string.Empty;
            var subject = ActivityInviteFormatter.BuildEventTitle(_activityTitle);
            var message = ActivityInviteFormatter.BuildInviteMessage(
                _activityId, _activityTitle, _activityDescription, _inviteCode, _trainingDate);
            var (icsPath, qrPngPath) = ActivityInviteFormatter.WriteInviteArtifacts(
                _activityId, _activityTitle, _activityDescription, _inviteCode, _trainingDate, Application.temporaryCachePath);

            var result = await RootObject.Instance.LEE.SharingManager.ShareEmailCalendarInviteAsync(
                recipient, subject, message, icsPath, qrPngPath);
            SetFeedback(result == LearningExperienceEngine.NewDataModel.ShareResult.Shared
                ? "Calendar invite prepared."
                : "Share cancelled.");
        }

        private void CopyInviteCodeToClipboard()
        {
            var code = _inviteCode ?? string.Empty;
            GUIUtility.systemCopyBuffer = code;
            SetFeedback(string.IsNullOrEmpty(code) ? "No invite code." : $"Copied code: {code}");
        }

        private void CopyInviteToClipboard()
        {
            var message = ActivityInviteFormatter.BuildInviteMessage(
                _activityId, _activityTitle, _activityDescription, _inviteCode, _trainingDate, includeQrCodeLine: false);
            GUIUtility.systemCopyBuffer = message;
            SetFeedback("Invite copied to clipboard.");
        }

        private void SetFeedback(string message)
        {
            Toast.Instance?.Show(message);
        }
    }
}
