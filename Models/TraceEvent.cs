namespace ProfilePostgres.Models;

public static class TraceEventClasses
{
    public const string TraceStart = "Trace Start";
    public const string TracePause = "Trace Pause";
    public const string TraceStop = "Trace Stop";
    public const string SqlBatchStarting = "SQL:BatchStarting";
    public const string SqlBatchCompleted = "SQL:BatchCompleted";
    public const string RpcCompleted = "RPC:Completed";
    public const string AuditLogin = "Audit Login";
    public const string AuditLogout = "Audit Logout";
    public const string LockWaiting = "Lock:Waiting";
    public const string ErrorException = "Error:Exception";
    public const string StatsSnapshot = "Stats:Snapshot";
    public const string ExistingConnection = "ExistingConnection";

    public static readonly string[] AllSelectable =
    {
        SqlBatchStarting,
        SqlBatchCompleted,
        RpcCompleted,
        AuditLogin,
        AuditLogout,
        LockWaiting,
        ErrorException,
        StatsSnapshot,
        ExistingConnection
    };
}

public class TraceEvent
{
    public long EventSequence { get; set; }
    public string EventClass { get; set; } = TraceEventClasses.SqlBatchCompleted;
    public string TextData { get; set; } = string.Empty;
    public string ApplicationName { get; set; } = string.Empty;
    public string LoginName { get; set; } = string.Empty;
    public string DatabaseName { get; set; } = string.Empty;
    public string ClientHost { get; set; } = string.Empty;
    public string WaitEvent { get; set; } = string.Empty;
    public string State { get; set; } = string.Empty;
    public long? Reads { get; set; }
    public long? Writes { get; set; }
    public double? DurationMs { get; set; }
    public int? Spid { get; set; }
    public DateTime StartTime { get; set; } = DateTime.Now;
    public DateTime? EndTime { get; set; }
    public long? RowCounts { get; set; }
    public string TransactionId { get; set; } = string.Empty;
    public string Source { get; set; } = "Activity";

    public string SingleLinePreview
    {
        get
        {
            if (string.IsNullOrEmpty(TextData))
                return string.Empty;

            var compact = TextData.Replace('\r', ' ').Replace('\n', ' ').Replace('\t', ' ').Trim();
            return compact.Length > 300 ? compact[..300] + "..." : compact;
        }
    }
}
