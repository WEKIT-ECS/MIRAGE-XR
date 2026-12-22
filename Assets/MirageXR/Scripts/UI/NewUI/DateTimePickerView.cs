using System;
using System.Collections.Generic;
using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MirageXR
{
    public class DateTimePickerView : PopupBase
    {
        [SerializeField] private Button _btnClose;
        [SerializeField] private Button _btnPrevMonth;
        [SerializeField] private Button _btnNextMonth;
        [SerializeField] private TMP_Text _txtMonthYear;
        [SerializeField] private Transform _dayGridContainer;
        [SerializeField] private TMP_Text _txtHour;
        [SerializeField] private TMP_Text _txtMinute;
        [SerializeField] private Button _btnHourMinus;
        [SerializeField] private Button _btnHourPlus;
        [SerializeField] private Button _btnMinuteMinus;
        [SerializeField] private Button _btnMinutePlus;
        [SerializeField] private GameObject _warningBanner;
        [SerializeField] private TMP_Text _txtWarning;
        [SerializeField] private Button _btnClear;
        [SerializeField] private Button _btnApply;

        private static readonly string[] DayHeaders = { "Mo", "Tu", "We", "Th", "Fr", "Sa", "Su" };

        private Action<DateTime?> _onSelected;
        private Guid _excludeActivityId;
        private DateTime _selectedDateLocal;
        private int _displayYear;
        private int _displayMonth;
        private int _selectedHour;
        private int _selectedMinute;
        private readonly List<Button> _dayButtons = new();
        private bool _builtRuntimeUi;

        protected override bool TryToGetArguments(params object[] args)
        {
            if (args == null || args.Length == 0)
            {
                return false;
            }

            _onSelected = args[0] as Action<DateTime?>;
            if (_onSelected == null)
            {
                return false;
            }

            DateTime? initialUtc = null;
            if (args.Length > 1 && args[1] is DateTime dt)
            {
                initialUtc = dt;
            }
            if (args.Length > 2 && args[2] is Guid id)
            {
                _excludeActivityId = id;
            }

            var initialLocal = initialUtc.HasValue
                ? CalendarDateHelper.ToLocalTimeSafe(initialUtc.Value)
                : CalendarDateHelper.RoundUpToNextQuarterHour(DateTime.Now.AddHours(1));

            _selectedDateLocal = initialLocal.Date;
            _displayYear = initialLocal.Year;
            _displayMonth = initialLocal.Month;
            _selectedHour = initialLocal.Hour;
            _selectedMinute = (initialLocal.Minute / 15) * 15;
            return true;
        }

        public override void Initialization(Action<PopupBase> onClose, params object[] args)
        {
            base.Initialization(onClose, args);

            EnsureUiBuilt();

            _btnClose?.onClick.AddListener(Close);
            _btnPrevMonth?.onClick.AddListener(OnPrevMonth);
            _btnNextMonth?.onClick.AddListener(OnNextMonth);
            _btnHourMinus?.onClick.AddListener(() => AdjustHour(-1));
            _btnHourPlus?.onClick.AddListener(() => AdjustHour(1));
            _btnMinuteMinus?.onClick.AddListener(() => AdjustMinute(-15));
            _btnMinutePlus?.onClick.AddListener(() => AdjustMinute(15));
            _btnClear?.onClick.AddListener(OnClearClicked);
            _btnApply?.onClick.AddListener(OnApplyClicked);

            RefreshView();
        }

        protected virtual void EnsureUiBuilt()
        {
            if (_builtRuntimeUi || (_dayGridContainer != null && _txtMonthYear != null && _btnApply != null))
            {
                return;
            }

            _builtRuntimeUi = true;

            var rt = GetComponent<RectTransform>() ?? gameObject.AddComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(760f, 940f);

            var bg = GetComponent<Image>() ?? gameObject.AddComponent<Image>();
            bg.color = new Color(0.16f, 0.16f, 0.19f, 0.98f);

            var vlg = GetComponent<VerticalLayoutGroup>() ?? gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(28, 28, 28, 28);
            vlg.spacing = 16f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = false;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            // Header
            var header = CreateHorizontalRow("Header", transform, 64f, 12f);
            var title = CreateText("Title", header.transform, "Training Date & Time", 30f, FontStyles.Bold, TextAlignmentOptions.MidlineLeft, Color.white);
            title.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;
            _btnClose = CreateButton("CloseButton", header.transform, "X", new Vector2(60f, 60f), new Color(0.32f, 0.32f, 0.36f, 1f), 26f);

            // Month navigation
            var monthRow = CreateHorizontalRow("MonthRow", transform, 58f, 12f);
            _btnPrevMonth = CreateButton("PrevMonth", monthRow.transform, "<", new Vector2(72f, 54f), new Color(0.28f, 0.28f, 0.34f, 1f), 28f);
            _txtMonthYear = CreateText("MonthYear", monthRow.transform, "", 26f, FontStyles.Bold, TextAlignmentOptions.Center, Color.white);
            _txtMonthYear.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;
            _btnNextMonth = CreateButton("NextMonth", monthRow.transform, ">", new Vector2(72f, 54f), new Color(0.28f, 0.28f, 0.34f, 1f), 28f);

            // Weekday header
            var weekdaysObj = new GameObject("Weekdays", typeof(RectTransform), typeof(GridLayoutGroup));
            weekdaysObj.transform.SetParent(transform, false);
            weekdaysObj.GetComponent<RectTransform>().sizeDelta = new Vector2(0f, 40f);
            var wdGrid = weekdaysObj.GetComponent<GridLayoutGroup>();
            wdGrid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            wdGrid.constraintCount = 7;
            wdGrid.cellSize = new Vector2(96f, 36f);
            wdGrid.spacing = new Vector2(4f, 4f);
            wdGrid.childAlignment = TextAnchor.MiddleCenter;
            foreach (var d in DayHeaders)
            {
                CreateText(d, weekdaysObj.transform, d, 20f, FontStyles.Bold, TextAlignmentOptions.Center, new Color(0.75f, 0.75f, 0.82f, 1f));
            }

            // Day grid
            var gridObj = new GameObject("DayGrid", typeof(RectTransform), typeof(GridLayoutGroup));
            gridObj.transform.SetParent(transform, false);
            gridObj.GetComponent<RectTransform>().sizeDelta = new Vector2(0f, 420f);
            var grid = gridObj.GetComponent<GridLayoutGroup>();
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            grid.constraintCount = 7;
            grid.cellSize = new Vector2(96f, 64f);
            grid.spacing = new Vector2(4f, 4f);
            grid.childAlignment = TextAnchor.MiddleCenter;
            _dayGridContainer = gridObj.transform;

            // Time row
            var timeRow = CreateHorizontalRow("TimeRow", transform, 70f, 12f);
            var timeLabel = CreateText("TimeLabel", timeRow.transform, "Time:", 24f, FontStyles.Bold, TextAlignmentOptions.MidlineLeft, Color.white);
            timeLabel.gameObject.AddComponent<LayoutElement>().preferredWidth = 100f;
            _btnHourMinus = CreateButton("HourMinus", timeRow.transform, "-", new Vector2(64f, 58f), new Color(0.28f, 0.28f, 0.34f, 1f), 28f);
            _txtHour = CreateText("HourText", timeRow.transform, "12", 28f, FontStyles.Bold, TextAlignmentOptions.Center, Color.white);
            _txtHour.gameObject.AddComponent<LayoutElement>().preferredWidth = 72f;
            _btnHourPlus = CreateButton("HourPlus", timeRow.transform, "+", new Vector2(64f, 58f), new Color(0.28f, 0.28f, 0.34f, 1f), 28f);
            var colon = CreateText("Colon", timeRow.transform, ":", 28f, FontStyles.Bold, TextAlignmentOptions.Center, Color.white);
            colon.gameObject.AddComponent<LayoutElement>().preferredWidth = 24f;
            _btnMinuteMinus = CreateButton("MinuteMinus", timeRow.transform, "-", new Vector2(64f, 58f), new Color(0.28f, 0.28f, 0.34f, 1f), 28f);
            _txtMinute = CreateText("MinuteText", timeRow.transform, "00", 28f, FontStyles.Bold, TextAlignmentOptions.Center, Color.white);
            _txtMinute.gameObject.AddComponent<LayoutElement>().preferredWidth = 72f;
            _btnMinutePlus = CreateButton("MinutePlus", timeRow.transform, "+", new Vector2(64f, 58f), new Color(0.28f, 0.28f, 0.34f, 1f), 28f);

            // Warning banner (Photon CCU overlap)
            var warnObj = new GameObject("OverlapWarning", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(LayoutElement));
            warnObj.transform.SetParent(transform, false);
            warnObj.GetComponent<RectTransform>().sizeDelta = new Vector2(0f, 64f);
            warnObj.GetComponent<Image>().color = new Color(0.55f, 0.38f, 0.08f, 0.92f);
            warnObj.GetComponent<LayoutElement>().preferredHeight = 64f;
            _txtWarning = CreateText("WarningText", warnObj.transform, "", 20f, FontStyles.Normal, TextAlignmentOptions.Center, new Color(1f, 0.95f, 0.8f, 1f));
            StretchFull(_txtWarning.rectTransform, 10f);
            _warningBanner = warnObj;

            // Footer
            var footer = CreateHorizontalRow("Footer", transform, 74f, 16f);
            _btnClear = CreateButton("ClearButton", footer.transform, "Clear", new Vector2(180f, 66f), new Color(0.45f, 0.22f, 0.24f, 1f), 24f);
            var spacer = new GameObject("Spacer", typeof(RectTransform), typeof(LayoutElement));
            spacer.transform.SetParent(footer.transform, false);
            spacer.GetComponent<LayoutElement>().flexibleWidth = 1f;
            _btnApply = CreateButton("ApplyButton", footer.transform, "Apply", new Vector2(220f, 66f), new Color(0.41f, 0.45f, 0.96f, 1f), 26f);
        }

        private void OnPrevMonth()
        {
            var prev = new DateTime(_displayYear, _displayMonth, 1).AddMonths(-1);
            _displayYear = prev.Year;
            _displayMonth = prev.Month;
            RefreshView();
        }

        private void OnNextMonth()
        {
            var next = new DateTime(_displayYear, _displayMonth, 1).AddMonths(1);
            _displayYear = next.Year;
            _displayMonth = next.Month;
            RefreshView();
        }

        private void AdjustHour(int delta)
        {
            _selectedHour = (_selectedHour + delta + 24) % 24;
            RefreshTimeAndWarning();
        }

        private void AdjustMinute(int delta)
        {
            var total = _selectedMinute + delta;
            if (total < 0)
            {
                total += 60;
                _selectedHour = (_selectedHour + 23) % 24;
            }
            else if (total >= 60)
            {
                total -= 60;
                _selectedHour = (_selectedHour + 1) % 24;
            }
            _selectedMinute = total;
            RefreshTimeAndWarning();
        }

        private void OnDaySelected(DateTime date)
        {
            _selectedDateLocal = date.Date;
            _displayYear = date.Year;
            _displayMonth = date.Month;
            RefreshView();
        }

        private void OnClearClicked()
        {
            _onSelected?.Invoke(null);
            Close();
        }

        private void OnApplyClicked()
        {
            var localDt = new DateTime(
                _selectedDateLocal.Year,
                _selectedDateLocal.Month,
                _selectedDateLocal.Day,
                _selectedHour,
                _selectedMinute,
                0,
                DateTimeKind.Local);
            _onSelected?.Invoke(localDt.ToUniversalTime());
            Close();
        }

        private void RefreshView()
        {
            if (_txtMonthYear != null)
            {
                _txtMonthYear.text = new DateTime(_displayYear, _displayMonth, 1)
                    .ToString("MMMM yyyy", CultureInfo.InvariantCulture);
            }

            if (_dayGridContainer != null)
            {
                var days = CalendarDateHelper.GetMonthGridDays(_displayYear, _displayMonth);
                while (_dayButtons.Count < days.Length)
                {
                    var btn = CreateButton($"Day_{_dayButtons.Count}", _dayGridContainer, "", new Vector2(96f, 64f), new Color(0.24f, 0.24f, 0.28f, 1f), 22f);
                    _dayButtons.Add(btn);
                }

                for (var i = 0; i < days.Length; i++)
                {
                    var day = days[i];
                    var btn = _dayButtons[i];
                    var isCurrentMonth = day.Month == _displayMonth;
                    var isSelected = day.Date == _selectedDateLocal.Date;

                    var label = btn.GetComponentInChildren<TMP_Text>();
                    if (label != null)
                    {
                        label.text = day.Day.ToString(CultureInfo.InvariantCulture);
                        label.color = isSelected
                            ? Color.white
                            : (isCurrentMonth ? new Color(0.95f, 0.95f, 0.98f, 1f) : new Color(0.5f, 0.5f, 0.56f, 1f));
                    }

                    var img = btn.GetComponent<Image>();
                    if (img != null)
                    {
                        img.color = isSelected
                            ? new Color(0.494f, 0.290f, 0.753f, 1f)
                            : (isCurrentMonth ? new Color(0.24f, 0.24f, 0.29f, 1f) : new Color(0.18f, 0.18f, 0.21f, 0.6f));
                    }

                    var captured = day;
                    btn.onClick.RemoveAllListeners();
                    btn.onClick.AddListener(() => OnDaySelected(captured));
                }
            }

            RefreshTimeAndWarning();
        }

        private void RefreshTimeAndWarning()
        {
            if (_txtHour != null)
            {
                _txtHour.text = _selectedHour.ToString("00", CultureInfo.InvariantCulture);
            }
            if (_txtMinute != null)
            {
                _txtMinute.text = _selectedMinute.ToString("00", CultureInfo.InvariantCulture);
            }

            var proposedUtc = new DateTime(
                _selectedDateLocal.Year,
                _selectedDateLocal.Month,
                _selectedDateLocal.Day,
                _selectedHour,
                _selectedMinute,
                0,
                DateTimeKind.Local).ToUniversalTime();

            var cached = RootObject.Instance?.LEE?.ActivityManager?.CachedActivities;
            var overlaps = CalendarDateHelper.FindOverlappingActivities(proposedUtc, _excludeActivityId, cached);
            if (_warningBanner != null)
            {
                _warningBanner.SetActive(overlaps.Count > 0);
            }
            if (_txtWarning != null && overlaps.Count > 0)
            {
                _txtWarning.text = overlaps.Count == 1
                    ? $"Slot overlap warning: '{overlaps[0].Name}' is scheduled within ±60 min (Photon CCU)."
                    : $"Slot overlap warning: {overlaps.Count} trainings scheduled within ±60 min (Photon CCU).";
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
            hlg.childControlHeight = false;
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
            le.preferredWidth = size.x;
            le.preferredHeight = size.y;
            var img = go.GetComponent<Image>();
            img.color = bgColor;
            var btn = go.GetComponent<Button>();
            btn.targetGraphic = img;
            var txt = CreateText("Label", go.transform, label, fontSize, FontStyles.Bold, TextAlignmentOptions.Center, Color.white);
            StretchFull(txt.rectTransform, 4f);
            return btn;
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
