namespace ProfilePostgres.Models;

public enum TraceTemplate
{
    Standard,
    TSqlFull,
    TuningSlowQueries,
    LocksAndBlocking,
    LogFileFullCapture,
    StatsStatementsDelta
}

public class TraceConfiguration
{
    public string TraceName { get; set; } = "Trace1";
    public TraceTemplate Template { get; set; } = TraceTemplate.Standard;

    // Capture engines (Hybrid mode)
    public bool EnableActivityPolling { get; set; } = true;
    public int ActivityPollIntervalMs { get; set; } = 250;

    public bool EnableStatStatements { get; set; } = true;
    public int StatStatementsPollIntervalMs { get; set; } = 2000;

    public bool EnableLogReader { get; set; } = false;
    public int LogPollIntervalMs { get; set; } = 1000;
    public string CustomLocalLogDirectory { get; set; } = string.Empty;

    public int MaxEventsInMemory { get; set; } = 50000;

    public HashSet<string> EnabledEvents { get; set; } = new(StringComparer.OrdinalIgnoreCase)
    {
        TraceEventClasses.SqlBatchStarting,
        TraceEventClasses.SqlBatchCompleted,
        TraceEventClasses.RpcCompleted,
        TraceEventClasses.AuditLogin,
        TraceEventClasses.AuditLogout,
        TraceEventClasses.LockWaiting,
        TraceEventClasses.ErrorException,
        TraceEventClasses.StatsSnapshot,
        TraceEventClasses.ExistingConnection
    };

    public List<string> VisibleColumns { get; set; } = new()
    {
        "EventClass",
        "TextData",
        "ApplicationName",
        "LoginName",
        "DatabaseName",
        "ClientHost",
        "Reads",
        "Writes",
        "Duration",
        "SPID",
        "StartTime",
        "EndTime",
        "RowCounts",
        "WaitEvent",
        "Source"
    };

    public TraceFilter Filter { get; set; } = new();

    public void ApplyTemplate(TraceTemplate template)
    {
        Template = template;
        EnabledEvents.Clear();

        switch (template)
        {
            case TraceTemplate.Standard:
                EnableActivityPolling = true;
                ActivityPollIntervalMs = 250;
                EnableStatStatements = true;
                StatStatementsPollIntervalMs = 2000;
                EnableLogReader = false;
                Filter.MinDurationMs = null;
                EnabledEvents.UnionWith(new[]
                {
                    TraceEventClasses.SqlBatchStarting,
                    TraceEventClasses.SqlBatchCompleted,
                    TraceEventClasses.RpcCompleted,
                    TraceEventClasses.AuditLogin,
                    TraceEventClasses.AuditLogout,
                    TraceEventClasses.LockWaiting,
                    TraceEventClasses.StatsSnapshot,
                    TraceEventClasses.ExistingConnection
                });
                break;

            case TraceTemplate.TSqlFull:
                EnableActivityPolling = true;
                ActivityPollIntervalMs = 150;
                EnableStatStatements = true;
                StatStatementsPollIntervalMs = 1500;
                EnableLogReader = true;
                LogPollIntervalMs = 1000;
                Filter.MinDurationMs = null;
                EnabledEvents.UnionWith(TraceEventClasses.AllSelectable);
                break;

            case TraceTemplate.TuningSlowQueries:
                EnableActivityPolling = true;
                ActivityPollIntervalMs = 300;
                EnableStatStatements = true;
                StatStatementsPollIntervalMs = 2000;
                EnableLogReader = false;
                Filter.MinDurationMs = 100;
                EnabledEvents.UnionWith(new[]
                {
                    TraceEventClasses.SqlBatchCompleted,
                    TraceEventClasses.RpcCompleted,
                    TraceEventClasses.StatsSnapshot,
                    TraceEventClasses.LockWaiting
                });
                break;

            case TraceTemplate.LocksAndBlocking:
                EnableActivityPolling = true;
                ActivityPollIntervalMs = 250;
                EnableStatStatements = false;
                EnableLogReader = false;
                Filter.MinDurationMs = null;
                EnabledEvents.UnionWith(new[]
                {
                    TraceEventClasses.LockWaiting,
                    TraceEventClasses.SqlBatchStarting,
                    TraceEventClasses.SqlBatchCompleted
                });
                break;

            case TraceTemplate.LogFileFullCapture:
                EnableActivityPolling = false;
                EnableStatStatements = false;
                EnableLogReader = true;
                LogPollIntervalMs = 750;
                Filter.MinDurationMs = null;
                EnabledEvents.UnionWith(new[]
                {
                    TraceEventClasses.SqlBatchCompleted,
                    TraceEventClasses.RpcCompleted,
                    TraceEventClasses.ErrorException,
                    TraceEventClasses.AuditLogin,
                    TraceEventClasses.AuditLogout
                });
                break;

            case TraceTemplate.StatsStatementsDelta:
                EnableActivityPolling = false;
                EnableStatStatements = true;
                StatStatementsPollIntervalMs = 1500;
                EnableLogReader = false;
                Filter.MinDurationMs = null;
                EnabledEvents.UnionWith(new[]
                {
                    TraceEventClasses.StatsSnapshot
                });
                break;
        }
    }

    public TraceConfiguration Clone() => new()
    {
        TraceName = TraceName,
        Template = Template,
        EnableActivityPolling = EnableActivityPolling,
        ActivityPollIntervalMs = ActivityPollIntervalMs,
        EnableStatStatements = EnableStatStatements,
        StatStatementsPollIntervalMs = StatStatementsPollIntervalMs,
        EnableLogReader = EnableLogReader,
        LogPollIntervalMs = LogPollIntervalMs,
        CustomLocalLogDirectory = CustomLocalLogDirectory,
        MaxEventsInMemory = MaxEventsInMemory,
        EnabledEvents = new HashSet<string>(EnabledEvents, StringComparer.OrdinalIgnoreCase),
        VisibleColumns = new List<string>(VisibleColumns),
        Filter = Filter.Clone()
    };
}
