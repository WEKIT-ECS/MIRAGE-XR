using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace MirageXR
{
    public static class ActivityInviteFormatter
    {
        public const string FolioProxyBaseUrl = "https://folio.wekit-ecs.com/proxy.html";
        public static readonly TimeSpan DefaultEventDuration = TimeSpan.FromHours(1);

        public static string BuildFolioDeepLink(Guid activityId, string title, string description)
        {
            var escapedTitle = Uri.EscapeDataString(title ?? string.Empty);
            var escapedDescription = Uri.EscapeDataString(description ?? string.Empty);
            return $"{FolioProxyBaseUrl}?activity={activityId}&title={escapedTitle}&description={escapedDescription}";
        }

        public static string BuildEventTitle(string title)
        {
            var cleanTitle = string.IsNullOrWhiteSpace(title) ? "Untitled" : title.Trim();
            return $"Activity: {cleanTitle}";
        }

        public static string BuildInviteMessage(
            Guid activityId,
            string title,
            string description,
            string inviteCode,
            DateTime? trainingDate = null)
        {
            var deepLink = BuildFolioDeepLink(activityId, title, description);
            var cleanDescription = (description ?? string.Empty).Trim();
            var cleanCode = string.IsNullOrWhiteSpace(inviteCode) ? string.Empty : inviteCode.Trim().ToUpperInvariant();

            var sb = new StringBuilder();
            sb.AppendLine(BuildEventTitle(title));
            if (trainingDate.HasValue)
            {
                sb.AppendLine($"Scheduled: {CalendarDateHelper.FormatTrainingDateShort(trainingDate)}");
            }
            sb.AppendLine("You are invited to an XR-embedded training about:");
            if (!string.IsNullOrEmpty(cleanDescription))
            {
                sb.AppendLine(cleanDescription);
            }
            sb.AppendLine("Join link:");
            sb.AppendLine(deepLink);
            if (!string.IsNullOrEmpty(cleanCode))
            {
                sb.AppendLine($"Invite code: {cleanCode}");
            }
            sb.Append("quicklaunch QR code: (see attached PNG)");
            return sb.ToString();
        }

        public static string BuildIcsCalendarContent(
            Guid activityId,
            string title,
            string description,
            string inviteCode,
            DateTime? trainingDate,
            TimeSpan? duration = null)
        {
            var nowUtc = DateTime.UtcNow;
            var startUtc = trainingDate.HasValue
                ? CalendarDateHelper.ToUtcSafe(trainingDate.Value)
                : CalendarDateHelper.RoundUpToNextQuarterHour(DateTime.Now.AddHours(1)).ToUniversalTime();
            var endUtc = startUtc.Add(duration ?? DefaultEventDuration);

            var deepLink = BuildFolioDeepLink(activityId, title, description);
            var summary = EscapeIcsText(BuildEventTitle(title));
            var plainBody = BuildInviteMessage(activityId, title, description, inviteCode, trainingDate);
            var escapedBody = EscapeIcsText(plainBody);

            var sb = new StringBuilder();
            sb.Append("BEGIN:VCALENDAR\r\n");
            sb.Append("VERSION:2.0\r\n");
            sb.Append("PRODID:-//WEKIT-ECS//MirageXR//EN\r\n");
            sb.Append("CALSCALE:GREGORIAN\r\n");
            sb.Append("METHOD:PUBLISH\r\n");
            sb.Append("BEGIN:VEVENT\r\n");
            sb.Append($"UID:{activityId}@wekit-ecs.com\r\n");
            sb.Append($"DTSTAMP:{FormatIcsUtc(nowUtc)}\r\n");
            sb.Append($"DTSTART:{FormatIcsUtc(startUtc)}\r\n");
            sb.Append($"DTEND:{FormatIcsUtc(endUtc)}\r\n");
            sb.Append($"SUMMARY:{summary}\r\n");
            sb.Append($"DESCRIPTION:{escapedBody}\r\n");
            sb.Append($"URL:{deepLink}\r\n");
            sb.Append("END:VEVENT\r\n");
            sb.Append("END:VCALENDAR\r\n");
            return sb.ToString();
        }

        public static (string icsPath, string qrPngPath) WriteInviteArtifacts(
            Guid activityId,
            string title,
            string description,
            string inviteCode,
            DateTime? trainingDate,
            string outputDirectory)
        {
            if (!Directory.Exists(outputDirectory))
            {
                Directory.CreateDirectory(outputDirectory);
            }

            var safeTitle = SanitizeFileName(string.IsNullOrWhiteSpace(title) ? "activity" : title.Trim());
            var icsPath = Path.Combine(outputDirectory, $"{safeTitle}_invite.ics");
            var qrPngPath = Path.Combine(outputDirectory, $"{safeTitle}_qr.png");

            var icsContent = BuildIcsCalendarContent(activityId, title, description, inviteCode, trainingDate);
            File.WriteAllText(icsPath, icsContent, new UTF8Encoding(false));

            var deepLink = BuildFolioDeepLink(activityId, title, description);
            var qrBytes = QRCodeGeneratorService.GenerateQRCodeBytes(deepLink);
            File.WriteAllBytes(qrPngPath, qrBytes);

            return (icsPath, qrPngPath);
        }

        private static string FormatIcsUtc(DateTime utc)
        {
            return utc.ToUniversalTime().ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture);
        }

        private static string EscapeIcsText(string input)
        {
            if (string.IsNullOrEmpty(input))
            {
                return string.Empty;
            }

            return input
                .Replace("\\", "\\\\")
                .Replace(";", "\\;")
                .Replace(",", "\\,")
                .Replace("\r\n", "\\n")
                .Replace("\n", "\\n")
                .Replace("\r", "\\n");
        }

        private static string SanitizeFileName(string name)
        {
            var invalidChars = Path.GetInvalidFileNameChars();
            var sb = new StringBuilder(name.Length);
            foreach (var ch in name)
            {
                sb.Append(Array.IndexOf(invalidChars, ch) >= 0 || char.IsWhiteSpace(ch) ? '_' : ch);
            }
            var result = sb.ToString().Trim('_');
            if (result.Length > 40)
            {
                result = result.Substring(0, 40);
            }
            return string.IsNullOrEmpty(result) ? "activity" : result;
        }
    }
}
