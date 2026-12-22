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
        [SerializeField] private Button _dayButtonTemplate;
        [SerializeField] private Color _selectedDayColor = new Color(0.494f, 0.290f, 0.753f, 1f);
        [SerializeField] private Color _currentMonthDayColor = new Color(0.24f, 0.24f, 0.29f, 1f);
        [SerializeField] private Color _otherMonthDayColor = new Color(0.18f, 0.18f, 0.21f, 0.55f);
        [SerializeField] private Color _selectedDayTextColor = Color.white;
        [SerializeField] private Color _currentMonthTextColor = new Color(0.95f, 0.95f, 0.98f, 1f);
        [SerializeField] private Color _otherMonthTextColor = new Color(0.55f, 0.55f, 0.62f, 1f);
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

            if (_dayButtonTemplate != null)
            {
                _dayButtonTemplate.gameObject.SetActive(false);
            }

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

            if (_dayGridContainer != null && _dayButtonTemplate != null)
            {
                var days = CalendarDateHelper.GetMonthGridDays(_displayYear, _displayMonth);
                while (_dayButtons.Count < days.Length)
                {
                    var btn = Instantiate(_dayButtonTemplate, _dayGridContainer);
                    btn.name = $"Day_{_dayButtons.Count}";
                    btn.gameObject.SetActive(true);
                    _dayButtons.Add(btn);
                }

                for (var i = 0; i < days.Length; i++)
                {
                    var day = days[i];
                    var btn = _dayButtons[i];
                    var isCurrentMonth = day.Month == _displayMonth;
                    var isSelected = day.Date == _selectedDateLocal.Date;

                    var label = btn.GetComponentInChildren<TMP_Text>(true);
                    if (label != null)
                    {
                        label.text = day.Day.ToString(CultureInfo.InvariantCulture);
                        label.color = isSelected
                            ? _selectedDayTextColor
                            : (isCurrentMonth ? _currentMonthTextColor : _otherMonthTextColor);
                    }

                    var img = btn.GetComponent<Image>();
                    if (img != null)
                    {
                        img.color = isSelected
                            ? _selectedDayColor
                            : (isCurrentMonth ? _currentMonthDayColor : _otherMonthDayColor);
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
                var shouldShow = overlaps.Count > 0;
                if (_warningBanner.activeSelf != shouldShow)
                {
                    _warningBanner.SetActive(shouldShow);
                    if (transform is RectTransform rootRect)
                    {
                        LayoutRebuilder.ForceRebuildLayoutImmediate(rootRect);
                    }
                }
            }
            if (_txtWarning != null && overlaps.Count > 0)
            {
                _txtWarning.text = overlaps.Count == 1
                    ? $"Slot overlap warning: '{overlaps[0].Name}' is scheduled within ±60 min (Photon CCU)."
                    : $"Slot overlap warning: {overlaps.Count} trainings scheduled within ±60 min (Photon CCU).";
            }
        }
    }
}
