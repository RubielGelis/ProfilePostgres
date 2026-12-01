using System.Collections.Concurrent;
using Npgsql;
using ProfilePostgres.Models;

namespace ProfilePostgres.Services;

public enum TraceEngineState
{
    Stopped,
    Running,
    Paused
}

public sealed class PgTraceEngine : IDisposable
{
    private readonly PgConnectionConfig _connection;
    private readonly TraceConfiguration _config;

    private CancellationTokenSource? _cts;
    private Task? _activityTask;
    private Task? _statStatementsTask;
    private long _eventSequence;
    private volatile TraceEngineState _state = TraceEngineState.Stopped;

    private readonly Dictionary<int, SessionSnapshot> _knownSessions = new();
    private readonly Dictionary<string, StatStatementSnapshot> _lastStats = new();
    private bool _activityInitialized;
    private bool _statStatementsInitialized;
    private bool _statStatementsUnavailable;

    public TraceEngineState State => _state;

    public event Action<TraceEvent>? EventCaptured;
    public event Action<string>? DiagnosticMessage;
    public event Action<TraceEngineState>? StateChanged;

    public PgTraceEngine(PgConnectionConfig connection, TraceConfiguration config)
    {
        _connection = connection.Clone();
        _config = config.Clone();
    }

    public void Start()
    {
        if (_state == TraceEngineState.Running)
            return;

        if (_state == TraceEngineState.Paused)
        {
            SetState(TraceEngineState.Running);
            EmitLifecycleEvent(TraceEventClasses.TraceStart, "Traza reanudada.");
            return;
        }

        _cts = new CancellationTokenSource();
        _knownSessions.Clear();
        _lastStats.Clear();
        _activityInitialized = false;
        _statStatementsInitialized = false;
        _statStatementsUnavailable = false;

        SetState(TraceEngineState.Running);
        EmitLifecycleEvent(TraceEventClasses.TraceStart,
            $"Traza iniciada en {_connection.Host}:{_connection.Port}/{_connection.Database} (Plantilla: {_config.Template}).");

        var token = _cts.Token;

        if (_config.EnableActivityPolling)
        {
            _activityTask = Task.Run(() => RunActivityLoopAsync(token), token);
        }

        if (_config.EnableStatStatements)
        {
            _statStatementsTask = Task.Run(() => RunStatStatementsLoopAsync(token), token);
        }
    }

    public void Pause()
    {
        if (_state != TraceEngineState.Running)
            return;

        SetState(TraceEngineState.Paused);
        EmitLifecycleEvent(TraceEventClasses.TracePause, "Traza pausada.");
    }

    public async Task StopAsync()
    {
        if (_state == TraceEngineState.Stopped)
            return;

        SetState(TraceEngineState.Stopped);
        EmitLifecycleEvent(TraceEventClasses.TraceStop, "Traza detenida.");

        if (_cts != null)
        {
            try
            {
                _cts.Cancel();
            }
            catch
            {
                // Ignore cancellation exceptions
            }

            var tasks = new List<Task>();
            if (_activityTask != null) tasks.Add(_activityTask);
            if (_statStatementsTask != null) tasks.Add(_statStatementsTask);

            if (tasks.Count > 0)
            {
                try
                {
                    await Task.WhenAll(tasks).WaitAsync(TimeSpan.FromSeconds(3));
                }
                catch
                {
                    // Ignore cancellation / timeout on stop
                }
            }

            _cts.Dispose();
            _cts = null;
        }
    }

    public static async Task<List<TraceEvent>> CaptureActiveSessionsSnapshotAsync(
        PgConnectionConfig connection,
        CancellationToken ct = default)
    {
        var results = new List<TraceEvent>();
        await using var conn = new NpgsqlConnection(connection.BuildConnectionString());
        await conn.OpenAsync(ct);

        const string sql = """
            /* ProfilePostgres */
            SELECT
                pid,
                COALESCE(datname, '') AS datname,
                COALESCE(usename, '') AS usename,
                COALESCE(application_name, '') AS application_name,
                COALESCE(client_addr::text, client_hostname, 'local') AS client_host,
                COALESCE(state, '') AS state,
                COALESCE(wait_event_type, '') AS wait_event_type,
                COALESCE(wait_event, '') AS wait_event,
                backend_start,
                query_start,
                state_change,
                COALESCE(query, '') AS query,
                COALESCE(backend_xid::text, '') AS xid
            FROM pg_stat_activity
            WHERE pid <> pg_backend_pid()
            ORDER BY query_start DESC NULLS LAST;
            """;

        await using var cmd = new NpgsqlCommand(sql, conn);
        await using var reader = await cmd.ExecuteReaderAsync(ct);

        long seq = 0;
        var now = DateTime.Now;
        while (await reader.ReadAsync(ct))
        {
            var pid = reader.GetInt32(0);
            var db = reader.GetString(1);
            var user = reader.GetString(2);
            var app = reader.GetString(3);
            var host = reader.GetString(4);
            var state = reader.GetString(5);
            var waitType = reader.GetString(6);
            var waitEvent = reader.GetString(7);
            var queryStart = reader.IsDBNull(9) ? now : reader.GetDateTime(9).ToLocalTime();
            var query = reader.GetString(11);
            var xid = reader.GetString(12);

            double? durationMs = state == "active"
                ? Math.Max(0, (now - queryStart).TotalMilliseconds)
                : null;

            results.Add(new TraceEvent
            {
                EventSequence = ++seq,
                EventClass = string.Equals(waitType, "Lock", StringComparison.OrdinalIgnoreCase)
                    ? TraceEventClasses.LockWaiting
                    : TraceEventClasses.ExistingConnection,
                TextData = query,
                ApplicationName = app,
                LoginName = user,
                DatabaseName = db,
                ClientHost = host,
                WaitEvent = string.IsNullOrEmpty(waitType) ? waitEvent : $"{waitType}:{waitEvent}",
                State = state,
                DurationMs = durationMs,
                Spid = pid,
                StartTime = queryStart,
                TransactionId = xid,
                Source = "Snapshot"
            });
        }

        return results;
    }

    private async Task RunActivityLoopAsync(CancellationToken ct)
    {
        var interval = Math.Clamp(_config.ActivityPollIntervalMs, 100, 10000);

        while (!ct.IsCancellationRequested)
        {
            if (_state == TraceEngineState.Running)
            {
                try
                {
                    await PollActivityOnceAsync(ct);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (Exception ex)
                {
                    DiagnosticMessage?.Invoke($"Error en pg_stat_activity: {ex.Message}");
                    EmitIfAllowed(new TraceEvent
                    {
                        EventClass = TraceEventClasses.ErrorException,
                        TextData = ex.Message,
                        DatabaseName = _connection.Database,
                        StartTime = DateTime.Now,
                        Source = "Activity"
                    });
                    await Task.Delay(2000, ct);
                }
            }

            try
            {
                await Task.Delay(interval, ct);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    private async Task PollActivityOnceAsync(CancellationToken ct)
    {
        await using var conn = new NpgsqlConnection(_connection.BuildConnectionString());
        await conn.OpenAsync(ct);

        const string sql = """
            /* ProfilePostgres */
            SELECT
                pid,
                COALESCE(datname, '') AS datname,
                COALESCE(usename, '') AS usename,
                COALESCE(application_name, '') AS application_name,
                COALESCE(client_addr::text, client_hostname, 'local') AS client_host,
                COALESCE(state, '') AS state,
                COALESCE(wait_event_type, '') AS wait_event_type,
                COALESCE(wait_event, '') AS wait_event,
                backend_start,
                query_start,
                state_change,
                COALESCE(query, '') AS query,
                COALESCE(backend_xid::text, '') AS xid
            FROM pg_stat_activity
            WHERE pid <> pg_backend_pid()
              AND backend_type = 'client backend';
            """;

        await using var cmd = new NpgsqlCommand(sql, conn);
        await using var reader = await cmd.ExecuteReaderAsync(ct);

        var currentPids = new HashSet<int>();
        var now = DateTime.Now;

        while (await reader.ReadAsync(ct))
        {
            var snap = new SessionSnapshot
            {
                Pid = reader.GetInt32(0),
                DatabaseName = reader.GetString(1),
                LoginName = reader.GetString(2),
                ApplicationName = reader.GetString(3),
                ClientHost = reader.GetString(4),
                State = reader.GetString(5),
                WaitEventType = reader.GetString(6),
                WaitEvent = reader.GetString(7),
                BackendStart = reader.IsDBNull(8) ? now : reader.GetDateTime(8).ToLocalTime(),
                QueryStart = reader.IsDBNull(9) ? null : reader.GetDateTime(9).ToLocalTime(),
                StateChange = reader.IsDBNull(10) ? null : reader.GetDateTime(10).ToLocalTime(),
                Query = reader.GetString(11),
                TransactionId = reader.GetString(12)
            };

            currentPids.Add(snap.Pid);

            if (!_knownSessions.TryGetValue(snap.Pid, out var prev))
            {
                _knownSessions[snap.Pid] = snap;

                if (!_activityInitialized)
                {
                    if (!_config.Filter.ExcludeIdleWithoutQuery || !string.IsNullOrWhiteSpace(snap.Query))
                    {
                        EmitIfAllowed(BuildActivityEvent(TraceEventClasses.ExistingConnection, snap, now, null));
                    }
                }
                else
                {
                    EmitIfAllowed(BuildActivityEvent(TraceEventClasses.AuditLogin, snap, snap.BackendStart, null));
                    if (snap.State == "active" && !string.IsNullOrWhiteSpace(snap.Query))
                    {
                        EmitIfAllowed(BuildActivityEvent(TraceEventClasses.SqlBatchStarting, snap, snap.QueryStart ?? now, null));
                    }
                }
                continue;
            }

            // Detect new query starting or query change
            bool queryChanged = !string.Equals(prev.Query, snap.Query, StringComparison.Ordinal)
                                || prev.QueryStart != snap.QueryStart;

            // Previous active query finished
            if (prev.State == "active" && (snap.State != "active" || queryChanged) && !string.IsNullOrWhiteSpace(prev.Query))
            {
                var endTime = snap.StateChange ?? now;
                var startTime = prev.QueryStart ?? endTime;
                var durationMs = Math.Max(0, (endTime - startTime).TotalMilliseconds);
                EmitIfAllowed(BuildActivityEvent(TraceEventClasses.SqlBatchCompleted, prev, startTime, endTime, durationMs));
            }

            // New query started
            if (queryChanged && !string.IsNullOrWhiteSpace(snap.Query))
            {
                if (snap.State == "active")
                {
                    EmitIfAllowed(BuildActivityEvent(TraceEventClasses.SqlBatchStarting, snap, snap.QueryStart ?? now, null));
                }
                else if (snap.State.StartsWith("idle", StringComparison.OrdinalIgnoreCase))
                {
                    // Fast query that started and completed between polls
                    var startTime = snap.QueryStart ?? now;
                    var endTime = snap.StateChange ?? now;
                    var durationMs = Math.Max(0, (endTime - startTime).TotalMilliseconds);
                    EmitIfAllowed(BuildActivityEvent(TraceEventClasses.SqlBatchCompleted, snap, startTime, endTime, durationMs));
                }
            }

            // Lock waiting detection
            if (string.Equals(snap.WaitEventType, "Lock", StringComparison.OrdinalIgnoreCase) &&
                (!string.Equals(prev.WaitEventType, "Lock", StringComparison.OrdinalIgnoreCase) || prev.WaitEvent != snap.WaitEvent))
            {
                var startTime = snap.QueryStart ?? now;
                var durationMs = Math.Max(0, (now - startTime).TotalMilliseconds);
                EmitIfAllowed(BuildActivityEvent(TraceEventClasses.LockWaiting, snap, startTime, null, durationMs));
            }

            _knownSessions[snap.Pid] = snap;
        }

        // Detect disconnected sessions
        if (_activityInitialized)
        {
            var closedPids = _knownSessions.Keys.Where(pid => !currentPids.Contains(pid)).ToList();
            foreach (var pid in closedPids)
            {
                var prev = _knownSessions[pid];
                _knownSessions.Remove(pid);

                if (prev.State == "active" && !string.IsNullOrWhiteSpace(prev.Query))
                {
                    var startTime = prev.QueryStart ?? now;
                    var durationMs = Math.Max(0, (now - startTime).TotalMilliseconds);
                    EmitIfAllowed(BuildActivityEvent(TraceEventClasses.SqlBatchCompleted, prev, startTime, now, durationMs));
                }

                EmitIfAllowed(BuildActivityEvent(TraceEventClasses.AuditLogout, prev, prev.BackendStart, now,
                    Math.Max(0, (now - prev.BackendStart).TotalMilliseconds)));
            }
        }

        _activityInitialized = true;
    }

    private async Task RunStatStatementsLoopAsync(CancellationToken ct)
    {
        var interval = Math.Clamp(_config.StatStatementsPollIntervalMs, 500, 30000);

        while (!ct.IsCancellationRequested && !_statStatementsUnavailable)
        {
            if (_state == TraceEngineState.Running)
            {
                try
                {
                    await PollStatStatementsOnceAsync(ct);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (PostgresException pgEx) when (pgEx.SqlState is "42P01" or "42501")
                {
                    _statStatementsUnavailable = true;
                    DiagnosticMessage?.Invoke("pg_stat_statements no está disponible o sin permisos; continuando solo con pg_stat_activity.");
                    break;
                }
                catch (Exception ex)
                {
                    DiagnosticMessage?.Invoke($"Aviso pg_stat_statements: {ex.Message}");
                    await Task.Delay(3000, ct);
                }
            }

            try
            {
                await Task.Delay(interval, ct);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    private async Task PollStatStatementsOnceAsync(CancellationToken ct)
    {
        await using var conn = new NpgsqlConnection(_connection.BuildConnectionString());
        await conn.OpenAsync(ct);

        const string sql = """
            /* ProfilePostgres */
            SELECT
                s.queryid::text,
                COALESCE(d.datname, '') AS datname,
                COALESCE(r.rolname, '') AS rolname,
                COALESCE(s.query, '') AS query,
                s.calls,
                s.total_exec_time,
                s.rows,
                s.shared_blks_read,
                s.shared_blks_written
            FROM pg_stat_statements s
            LEFT JOIN pg_database d ON d.oid = s.dbid
            LEFT JOIN pg_roles r ON r.oid = s.userid
            WHERE s.query IS NOT NULL
            ORDER BY s.total_exec_time DESC
            LIMIT 250;
            """;

        await using var cmd = new NpgsqlCommand(sql, conn);
        await using var reader = await cmd.ExecuteReaderAsync(ct);

        var now = DateTime.Now;
        while (await reader.ReadAsync(ct))
        {
            var key = $"{reader.GetString(0)}|{reader.GetString(1)}|{reader.GetString(2)}";
            var current = new StatStatementSnapshot
            {
                DatabaseName = reader.GetString(1),
                LoginName = reader.GetString(2),
                Query = reader.GetString(3),
                Calls = reader.GetInt64(4),
                TotalExecTimeMs = reader.GetDouble(5),
                Rows = reader.GetInt64(6),
                Reads = reader.GetInt64(7),
                Writes = reader.GetInt64(8)
            };

            if (_lastStats.TryGetValue(key, out var prev) && _statStatementsInitialized)
            {
                var deltaCalls = current.Calls - prev.Calls;
                if (deltaCalls > 0)
                {
                    var deltaTime = Math.Max(0, current.TotalExecTimeMs - prev.TotalExecTimeMs);
                    var deltaRows = Math.Max(0, current.Rows - prev.Rows);
                    var deltaReads = Math.Max(0, current.Reads - prev.Reads);
                    var deltaWrites = Math.Max(0, current.Writes - prev.Writes);

                    EmitIfAllowed(new TraceEvent
                    {
                        EventClass = TraceEventClasses.StatsSnapshot,
                        TextData = deltaCalls > 1
                            ? $"-- ({deltaCalls} ejecuciones en delta)\n{current.Query}"
                            : current.Query,
                        DatabaseName = current.DatabaseName,
                        LoginName = current.LoginName,
                        DurationMs = deltaTime / deltaCalls,
                        RowCounts = deltaRows,
                        Reads = deltaReads,
                        Writes = deltaWrites,
                        StartTime = now,
                        EndTime = now,
                        Source = "pg_stat_statements"
                    });
                }
            }

            _lastStats[key] = current;
        }

        _statStatementsInitialized = true;
    }

    private static TraceEvent BuildActivityEvent(
        string eventClass,
        SessionSnapshot snap,
        DateTime startTime,
        DateTime? endTime,
        double? durationMs = null)
    {
        return new TraceEvent
        {
            EventClass = eventClass,
            TextData = snap.Query,
            ApplicationName = snap.ApplicationName,
            LoginName = snap.LoginName,
            DatabaseName = snap.DatabaseName,
            ClientHost = snap.ClientHost,
            WaitEvent = string.IsNullOrEmpty(snap.WaitEventType)
                ? snap.WaitEvent
                : $"{snap.WaitEventType}:{snap.WaitEvent}",
            State = snap.State,
            DurationMs = durationMs,
            Spid = snap.Pid,
            StartTime = startTime,
            EndTime = endTime,
            TransactionId = snap.TransactionId,
            Source = "pg_stat_activity"
        };
    }

    private void EmitLifecycleEvent(string eventClass, string message)
    {
        var ev = new TraceEvent
        {
            EventSequence = Interlocked.Increment(ref _eventSequence),
            EventClass = eventClass,
            TextData = message,
            DatabaseName = _connection.Database,
            LoginName = _connection.Username,
            ApplicationName = PgConnectionConfig.ProfilerApplicationName,
            StartTime = DateTime.Now,
            Source = "Profiler"
        };

        EventCaptured?.Invoke(ev);
    }

    private void EmitIfAllowed(TraceEvent ev)
    {
        if (!_config.EnabledEvents.Contains(ev.EventClass))
            return;

        if (!_config.Filter.Matches(ev))
            return;

        ev.EventSequence = Interlocked.Increment(ref _eventSequence);
        EventCaptured?.Invoke(ev);
    }

    private void SetState(TraceEngineState state)
    {
        _state = state;
        StateChanged?.Invoke(state);
    }

    public void Dispose()
    {
        _cts?.Cancel();
        _cts?.Dispose();
    }

    private sealed class SessionSnapshot
    {
        public int Pid { get; init; }
        public string DatabaseName { get; init; } = string.Empty;
        public string LoginName { get; init; } = string.Empty;
        public string ApplicationName { get; init; } = string.Empty;
        public string ClientHost { get; init; } = string.Empty;
        public string State { get; init; } = string.Empty;
        public string WaitEventType { get; init; } = string.Empty;
        public string WaitEvent { get; init; } = string.Empty;
        public DateTime BackendStart { get; init; }
        public DateTime? QueryStart { get; init; }
        public DateTime? StateChange { get; init; }
        public string Query { get; init; } = string.Empty;
        public string TransactionId { get; init; } = string.Empty;
    }

    private sealed class StatStatementSnapshot
    {
        public string DatabaseName { get; init; } = string.Empty;
        public string LoginName { get; init; } = string.Empty;
        public string Query { get; init; } = string.Empty;
        public long Calls { get; init; }
        public double TotalExecTimeMs { get; init; }
        public long Rows { get; init; }
        public long Reads { get; init; }
        public long Writes { get; init; }
    }
}
