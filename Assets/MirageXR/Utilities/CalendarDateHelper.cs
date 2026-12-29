using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using LearningExperienceEngine;
using ActivityDto = LearningExperienceEngine.DTOs.Activity;

namespace MirageXR
{
    public static class CalendarDateHelper
    {
        public static readonly TimeSpan DefaultConflictWindow = TimeSpan.FromMinutes(60);

        /// <summary>
        /// Returns 42 consecutive dates (6 rows x 7 columns, Monday first) covering the specified month.
        /// </summary>
        public static DateTime[] GetMonthGridDays(int year, int month)
        {
            var firstOfMonth = new DateTime(year, month, 1, 0, 0, 0, DateTimeKind.Local);
            // Convert DayOfWeek (Sun=0, Mon=1..Sat=6) to Monday-based index (Mon=0..Sun=6).
            var offsetFromMonday = ((int)firstOfMonth.DayOfWeek + 6) % 7;
            var gridStart = firstOfMonth.AddDays(-offsetFromMonday);

            var days = new DateTime[42];
            for (var i = 0; i < 42; i++)
            {
                days[i] = gridStart.AddDays(i);
            }
            return days;
        }

        public static string FormatTrainingDateShort(DateTime? dateTime)
        {
            if (!dateTime.HasValue)
            {
                return string.Empty;
            }

            var local = ToLocalTimeSafe(dateTime.Value);
            return local.ToString("dd MMM yyyy, HH:mm", CultureInfo.InvariantCulture);
        }

        public static DateTime ToUtcSafe(DateTime value)
        {
            if (value.Kind == DateTimeKind.Utc)
            {
                return value;
            }
            if (value.Kind == DateTimeKind.Local)
            {
                return value.ToUniversalTime();
            }
            return DateTime.SpecifyKind(value, DateTimeKind.Local).ToUniversalTime();
        }

        public static DateTime ToLocalTimeSafe(DateTime value)
        {
            if (value.Kind == DateTimeKind.Local)
            {
                return value;
            }
            if (value.Kind == DateTimeKind.Utc)
            {
                return value.ToLocalTime();
            }
            return DateTime.SpecifyKind(value, DateTimeKind.Utc).ToLocalTime();
        }

        public static DateTime RoundUpToNextQuarterHour(DateTime localTime)
        {
            var baseTime = new DateTime(localTime.Year, localTime.Month, localTime.Day, localTime.Hour, 0, 0, DateTimeKind.Local);
            var minutes = localTime.Minute;
            var roundedMinutes = ((minutes + 14) / 15) * 15;
            return baseTime.AddMinutes(roundedMinutes);
        }

        /// <summary>
        /// Finds other scheduled activities whose TrainingDate falls within ±window (default ±60 min)
        /// of proposedUtc, to help authors avoid Photon CCU slot overlaps.
        /// </summary>
        public static List<ActivityDto> FindOverlappingActivities(
            DateTime proposedUtc,
            Guid excludeActivityId,
            IEnumerable<ActivityDto> activities,
            TimeSpan? window = null)
        {
            var result = new List<ActivityDto>();
            if (activities == null)
            {
                return result;
            }

            var targetUtc = ToUtcSafe(proposedUtc);
            var maxDelta = window ?? DefaultConflictWindow;

            foreach (var activity in activities)
            {
                if (activity == null || activity.Id == excludeActivityId || !activity.TrainingDate.HasValue)
                {
                    continue;
                }

                var otherUtc = ToUtcSafe(activity.TrainingDate.Value);
                if (Math.Abs((otherUtc - targetUtc).TotalSeconds) <= maxDelta.TotalSeconds)
                {
                    result.Add(activity);
                }
            }

            return result;
        }

        /// <summary>
        /// Shared activity sorting logic used by both Mobile and Spatial activity lists.
        /// </summary>
        public static IOrderedEnumerable<ActivityDto> SortActivities(
            IEnumerable<ActivityDto> activities,
            UserSettings.SortBy sortBy,
            Func<ActivityDto, bool> isAssigned,
            Func<ActivityDto, bool> isAuthor,
            bool ascending = false)
        {
            var source = activities ?? Enumerable.Empty<ActivityDto>();

            switch (sortBy)
            {
                case UserSettings.SortBy.TRAINING_DATE:
                    var byScheduled = source.OrderBy(a => a.TrainingDate.HasValue ? 0 : 1);
                    return ascending
                        ? byScheduled
                            .ThenBy(a => a.TrainingDate ?? DateTime.MaxValue)
                            .ThenBy(a => a.CreationDate)
                        : byScheduled
                            .ThenByDescending(a => a.TrainingDate ?? DateTime.MinValue)
                            .ThenByDescending(a => a.CreationDate);

                case UserSettings.SortBy.RELEVEANCE:
                    return ascending
                        ? source
                            .OrderBy(a => isAssigned != null && isAssigned(a))
                            .ThenBy(a => isAuthor != null && isAuthor(a))
                            .ThenBy(a => a.TrainingDate ?? a.CreationDate)
                        : source
                            .OrderByDescending(a => isAssigned != null && isAssigned(a))
                            .ThenByDescending(a => isAuthor != null && isAuthor(a))
                            .ThenByDescending(a => a.TrainingDate ?? a.CreationDate);

                case UserSettings.SortBy.DATE:
                default:
                    return ascending
                        ? source.OrderBy(a => a.CreationDate)
                        : source.OrderByDescending(a => a.CreationDate);
            }
        }
    }
}
