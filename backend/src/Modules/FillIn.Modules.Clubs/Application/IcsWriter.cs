using System.Globalization;
using System.Text;

namespace FillIn.Modules.Clubs.Application;

internal sealed record IcsEvent(string Uid, DateTime StartUtc, DateTime EndUtc, string Summary);

/// <summary>Minimal iCalendar (RFC 5545) writer: UTC times, escaped text, CRLF and 75-octet line folding.</summary>
internal static class IcsWriter
{
    public static string Write(string calendarName, IEnumerable<IcsEvent> events, DateTime stampUtc)
    {
        var ics = new StringBuilder();
        AppendLine(ics, "BEGIN:VCALENDAR");
        AppendLine(ics, "VERSION:2.0");
        AppendLine(ics, "PRODID:-//FillIn//Clubs//ES");
        AppendLine(ics, "CALSCALE:GREGORIAN");
        AppendLine(ics, "METHOD:PUBLISH");
        AppendLine(ics, $"X-WR-CALNAME:{Escape(calendarName)}");
        AppendLine(ics, "X-WR-TIMEZONE:America/Argentina/Cordoba");

        foreach (var e in events)
        {
            AppendLine(ics, "BEGIN:VEVENT");
            AppendLine(ics, $"UID:{e.Uid}");
            AppendLine(ics, $"DTSTAMP:{Utc(stampUtc)}");
            AppendLine(ics, $"DTSTART:{Utc(e.StartUtc)}");
            AppendLine(ics, $"DTEND:{Utc(e.EndUtc)}");
            AppendLine(ics, $"SUMMARY:{Escape(e.Summary)}");
            AppendLine(ics, "TRANSP:OPAQUE");
            AppendLine(ics, "END:VEVENT");
        }

        AppendLine(ics, "END:VCALENDAR");
        return ics.ToString();
    }

    private static string Utc(DateTime value)
        => value.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture);

    private static string Escape(string text)
        => text.Replace("\\", "\\\\").Replace(";", "\\;").Replace(",", "\\,").Replace("\r\n", "\\n").Replace("\n", "\\n");

    /// <summary>Lines longer than 75 bytes continue on the next line, which starts with a space.</summary>
    private static void AppendLine(StringBuilder ics, string line)
    {
        var limit = 75;
        var lineBytes = 0;
        foreach (var rune in line.EnumerateRunes())
        {
            var size = rune.Utf8SequenceLength;
            if (lineBytes + size > limit)
            {
                ics.Append("\r\n ");
                lineBytes = 1;
            }

            ics.Append(rune.ToString());
            lineBytes += size;
        }

        ics.Append("\r\n");
    }
}
