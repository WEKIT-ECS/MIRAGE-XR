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
        [SerializeField] private RawImage _imgQrCode;
        [SerializeField] private TMP_InputField _inputRecipientEmail;
        [SerializeField] private Button _btnShareWhatsApp;
        [SerializeField] private Button _btnSendEmailInvite;
        [SerializeField] private Button _btnCopyInvite;
        [SerializeField] private TMP_Text _txtFeedback;

        private Guid _activityId;
        private string _activityTitle = string.Empty;
        private string _activityDescription = string.Empty;
        private string _inviteCode = string.Empty;
        private DateTime? _trainingDate;
        private Texture2D _qrTexture;
        private bool _builtRuntimeUi;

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

            EnsureUiBuilt();

            _btnClose?.onClick.AddListener(Close);
            _btnShareWhatsApp?.onClick.AddListener(() => ShareWhatsAppAsync().Forget());
            _btnSendEmailInvite?.onClick.AddListener(() => SendEmailInviteAsync().Forget());
            _btnCopyInvite?.onClick.AddListener(CopyInviteToClipboard);

            if (_inputInviteCode != null)
            {
                _inputInviteCode.characterLimit = 6;
                _inputInviteCode.onEndEdit.AddListener(OnInviteCodeEndEdit);
            }

            RefreshView();
        }

        private void OnDestroy()
        {
            if (_qrTexture != null)
            {
                Destroy(_qrTexture);
                _qrTexture = null;
            }
        }

        protected virtual void EnsureUiBuilt()
        {
            if (_builtRuntimeUi || (_btnShareWhatsApp != null && _btnSendEmailInvite != null))
            {
                return;
            }

            _builtRuntimeUi = true;

            var rt = GetComponent<RectTransform>() ?? gameObject.AddComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(720f, 920f);

            var bg = GetComponent<Image>() ?? gameObject.AddComponent<Image>();
            bg.color = new Color(0.16f, 0.16f, 0.19f, 0.98f);

            var vlg = GetComponent<VerticalLayoutGroup>() ?? gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(32, 32, 28, 28);
            vlg.spacing = 14f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = false;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            var header = CreateHorizontalRow("Header", transform, 60f, 12f);
            var title = CreateText("Title", header.transform, "Share Activity Invite", 30f, FontStyles.Bold, TextAlignmentOptions.MidlineLeft, Color.white);
            title.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;
            _btnClose = CreateButton("CloseButton", header.transform, "X", new Vector2(56f, 56f), new Color(0.32f, 0.32f, 0.36f, 1f), 26f);

            _txtTitle = CreateText("ActivityTitle", transform, "", 24f, FontStyles.Bold, TextAlignmentOptions.Left, Color.white);
            _txtTitle.gameObject.AddComponent<LayoutElement>().preferredHeight = 36f;

            _txtScheduled = CreateText("ScheduledDate", transform, "", 20f, FontStyles.Normal, TextAlignmentOptions.Left, new Color(0.78f, 0.78f, 0.85f, 1f));
            _txtScheduled.gameObject.AddComponent<LayoutElement>().preferredHeight = 30f;

            var codeRow = CreateHorizontalRow("InviteCodeRow", transform, 60f, 12f);
            var codeLbl = CreateText("CodeLabel", codeRow.transform, "Invite code:", 22f, FontStyles.Bold, TextAlignmentOptions.MidlineLeft, Color.white);
            codeLbl.gameObject.AddComponent<LayoutElement>().preferredWidth = 160f;
            _inputInviteCode = CreateInputField("InviteCodeInput", codeRow.transform, "6-char code", 24f);
            _inputInviteCode.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;

            var qrContainer = new GameObject("QrContainer", typeof(RectTransform), typeof(LayoutElement));
            qrContainer.transform.SetParent(transform, false);
            qrContainer.GetComponent<LayoutElement>().preferredHeight = 250f;
            var qrObj = new GameObject("QrImage", typeof(RectTransform), typeof(CanvasRenderer), typeof(RawImage));
            qrObj.transform.SetParent(qrContainer.transform, false);
            var qrRt = qrObj.GetComponent<RectTransform>();
            qrRt.anchorMin = new Vector2(0.5f, 0.5f);
            qrRt.anchorMax = new Vector2(0.5f, 0.5f);
            qrRt.sizeDelta = new Vector2(240f, 240f);
            _imgQrCode = qrObj.GetComponent<RawImage>();

            _inputRecipientEmail = CreateInputField("RecipientEmailInput", transform, "Recipient email address...", 22f);
            _inputRecipientEmail.contentType = TMP_InputField.ContentType.EmailAddress;
            _inputRecipientEmail.gameObject.AddComponent<LayoutElement>().preferredHeight = 60f;

            _btnShareWhatsApp = CreateButton("WhatsAppButton", transform, "Share via WhatsApp", new Vector2(0f, 64f), new Color(0.15f, 0.62f, 0.35f, 1f), 24f);
            _btnSendEmailInvite = CreateButton("EmailInviteButton", transform, "Send Calendar Invite (Email)", new Vector2(0f, 64f), new Color(0.41f, 0.45f, 0.96f, 1f), 24f);
            _btnCopyInvite = CreateButton("CopyButton", transform, "Copy Invite Text", new Vector2(0f, 56f), new Color(0.30f, 0.30f, 0.36f, 1f), 22f);

            _txtFeedback = CreateText("Feedback", transform, "", 20f, FontStyles.Italic, TextAlignmentOptions.Center, new Color(0.75f, 0.95f, 0.78f, 1f));
            _txtFeedback.gameObject.AddComponent<LayoutElement>().preferredHeight = 32f;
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
                var deepLink = ActivityInviteFormatter.BuildFolioDeepLink(_activityId, _activityTitle, _activityDescription);
                _qrTexture = QRCodeGeneratorService.GenerateQRCodeTexture(deepLink, pixelsPerModule: 8);
                _imgQrCode.texture = _qrTexture;
            }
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

        private void CopyInviteToClipboard()
        {
            var message = ActivityInviteFormatter.BuildInviteMessage(
                _activityId, _activityTitle, _activityDescription, _inviteCode, _trainingDate);
            GUIUtility.systemCopyBuffer = message;
            SetFeedback("Invite copied to clipboard.");
        }

        private void SetFeedback(string message)
        {
            if (_txtFeedback != null)
            {
                _txtFeedback.text = message;
            }
            if (Toast.Instance != null)
            {
                Toast.Instance.Show(message);
            }
        }

        private static GameObject CreateHorizontalRow(string name, Transform parent, float height, float spacing)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            go.GetComponent<RectTransform>().sizeDelta = new Vector2(0f, height);
            go.GetComponent<LayoutElement>().preferredHeight = height;
            var hlg = go.GetComponent<HorizontalLayoutGroup>();
            hlg.spacing = spacing;
            hlg.childAlignment = TextAnchor.MiddleLeft;
            hlg.childControlWidth = false;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = false;
            return go;
        }

        private static TMP_Text CreateText(string name, Transform parent, string text, float size, FontStyles style, TextAlignmentOptions alignment, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            var tmp = go.GetComponent<TextMeshProUGUI>();
            tmp.text = text;
            tmp.fontSize = size;
            tmp.fontStyle = style;
            tmp.alignment = alignment;
            tmp.color = color;
            tmp.raycastTarget = false;
            return tmp;
        }

        private static Button CreateButton(string name, Transform parent, string label, Vector2 size, Color bgColor, float fontSize)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            go.GetComponent<RectTransform>().sizeDelta = size;
            var le = go.GetComponent<LayoutElement>();
            if (size.x > 0f) le.preferredWidth = size.x;
            le.preferredHeight = size.y;
            var img = go.GetComponent<Image>();
            img.color = bgColor;
            var btn = go.GetComponent<Button>();
            btn.targetGraphic = img;
            var txt = CreateText("Label", go.transform, label, fontSize, FontStyles.Bold, TextAlignmentOptions.Center, Color.white);
            StretchFull(txt.rectTransform, 6f);
            return btn;
        }

        private static TMP_InputField CreateInputField(string name, Transform parent, string placeholderText, float fontSize)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(TMP_InputField), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            go.GetComponent<Image>().color = new Color(0.10f, 0.10f, 0.13f, 1f);
            go.GetComponent<LayoutElement>().preferredHeight = 56f;

            var textArea = new GameObject("TextArea", typeof(RectTransform), typeof(RectMask2D));
            textArea.transform.SetParent(go.transform, false);
            StretchFull(textArea.GetComponent<RectTransform>(), 12f);

            var ph = CreateText("Placeholder", textArea.transform, placeholderText, fontSize, FontStyles.Italic, TextAlignmentOptions.MidlineLeft, new Color(0.55f, 0.55f, 0.62f, 1f));
            StretchFull(ph.rectTransform, 0f);

            var txt = CreateText("Text", textArea.transform, "", fontSize, FontStyles.Normal, TextAlignmentOptions.MidlineLeft, Color.white);
            StretchFull(txt.rectTransform, 0f);

            var input = go.GetComponent<TMP_InputField>();
            input.textViewport = textArea.GetComponent<RectTransform>();
            input.textComponent = txt;
            input.placeholder = ph;
            return input;
        }

        private static void StretchFull(RectTransform rt, float padding)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(padding, padding);
            rt.offsetMax = new Vector2(-padding, -padding);
        }
    }
}
