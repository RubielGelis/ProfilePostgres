using System.Globalization;
using System.Text;
using System.Text.Json;
using ProfilePostgres.Models;

namespace ProfilePostgres.Services;

public static class TraceExportService
{
    public static void ExportCsv(string filePath, IEnumerable<TraceEvent> events)
    {
        var sb = new StringBuilder();
        sb.AppendLine("Sequence,EventClass,StartTime,EndTime,DurationMs,DatabaseName,LoginName,ApplicationName,SPID,ClientHost,Reads,Writes,RowCounts,WaitEvent,State,Source,TextData");

        foreach (var ev in events)
        {
            sb.Append(ev.EventSequence).Append(',');
            sb.Append(EscapeCsv(ev.EventClass)).Append(',');
            sb.Append(EscapeCsv(ev.StartTime.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture))).Append(',');
            sb.Append(EscapeCsv(ev.EndTime?.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture) ?? "")).Append(',');
            sb.Append(ev.DurationMs?.ToString("F2", CultureInfo.InvariantCulture) ?? "").Append(',');
            sb.Append(EscapeCsv(ev.DatabaseName)).Append(',');
            sb.Append(EscapeCsv(ev.LoginName)).Append(',');
            sb.Append(EscapeCsv(ev.ApplicationName)).Append(',');
            sb.Append(ev.Spid?.ToString(CultureInfo.InvariantCulture) ?? "").Append(',');
            sb.Append(EscapeCsv(ev.ClientHost)).Append(',');
            sb.Append(ev.Reads?.ToString(CultureInfo.InvariantCulture) ?? "").Append(',');
            sb.Append(ev.Writes?.ToString(CultureInfo.InvariantCulture) ?? "").Append(',');
            sb.Append(ev.RowCounts?.ToString(CultureInfo.InvariantCulture) ?? "").Append(',');
            sb.Append(EscapeCsv(ev.WaitEvent)).Append(',');
            sb.Append(EscapeCsv(ev.State)).Append(',');
            sb.Append(EscapeCsv(ev.Source)).Append(',');
            sb.AppendLine(EscapeCsv(ev.TextData));
        }

        File.WriteAllText(filePath, sb.ToString(), new UTF8Encoding(true));
    }

    public static void ExportJson(string filePath, IEnumerable<TraceEvent> events)
    {
        var json = JsonSerializer.Serialize(events, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(filePath, json, Encoding.UTF8);
    }

    public static void ExportSql(string filePath, IEnumerable<TraceEvent> events)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"-- Exportado por PostgreSQL Profiler el {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
        sb.AppendLine();

        foreach (var ev in events)
        {
            if (string.IsNullOrWhiteSpace(ev.TextData))
                continue;

            if (ev.EventClass is TraceEventClasses.TraceStart or TraceEventClasses.TracePause or TraceEventClasses.TraceStop)
                continue;

            sb.AppendLine($"-- [{ev.StartTime:yyyy-MM-dd HH:mm:ss.fff}] {ev.EventClass} | DB: {ev.DatabaseName} | User: {ev.LoginName} | SPID: {ev.Spid} | Duration: {ev.DurationMs?.ToString("F2", CultureInfo.InvariantCulture) ?? "-"} ms");
            sb.AppendLine(ev.TextData.TrimEnd());
            if (!ev.TextData.TrimEnd().EndsWith(';'))
                sb.AppendLine(";");
            sb.AppendLine();
        }

        File.WriteAllText(filePath, sb.ToString(), Encoding.UTF8);
    }

    private static string EscapeCsv(string? value)
    {
        if (string.IsNullOrEmpty(value))
            return string.Empty;

        var escaped = value.Replace("\"", "\"\"");
        return $"\"{escaped}\"";
    }
}
