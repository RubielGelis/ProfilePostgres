namespace ProfilePostgres.Models;

public class TraceFilter
{
    public bool ExcludeProfilerQueries { get; set; } = true;
    public bool ExcludeIdleWithoutQuery { get; set; } = true;

    public string DatabaseLike { get; set; } = string.Empty;
    public string DatabaseNotLike { get; set; } = string.Empty;

    public string ApplicationLike { get; set; } = string.Empty;
    public string ApplicationNotLike { get; set; } = string.Empty;

    public string LoginLike { get; set; } = string.Empty;
    public string LoginNotLike { get; set; } = string.Empty;

    public string TextDataLike { get; set; } = string.Empty;
    public string TextDataNotLike { get; set; } = string.Empty;

    public string ClientHostLike { get; set; } = string.Empty;

    public int? SpidEquals { get; set; }
    public double? MinDurationMs { get; set; }
    public double? MaxDurationMs { get; set; }
    public long? MinReads { get; set; }

    public bool Matches(TraceEvent ev)
    {
        // Always allow trace lifecycle events
        if (ev.EventClass is TraceEventClasses.TraceStart
            or TraceEventClasses.TracePause
            or TraceEventClasses.TraceStop)
        {
            return true;
        }

        if (ExcludeProfilerQueries &&
            (string.Equals(ev.ApplicationName, PgConnectionConfig.ProfilerApplicationName, StringComparison.OrdinalIgnoreCase) ||
             ev.TextData.Contains("/* ProfilePostgres */", StringComparison.OrdinalIgnoreCase)))
        {
            return false;
        }

        if (!MatchesLike(ev.DatabaseName, DatabaseLike)) return false;
        if (!MatchesNotLike(ev.DatabaseName, DatabaseNotLike)) return false;

        if (!MatchesLike(ev.ApplicationName, ApplicationLike)) return false;
        if (!MatchesNotLike(ev.ApplicationName, ApplicationNotLike)) return false;

        if (!MatchesLike(ev.LoginName, LoginLike)) return false;
        if (!MatchesNotLike(ev.LoginName, LoginNotLike)) return false;

        if (!MatchesLike(ev.TextData, TextDataLike)) return false;
        if (!MatchesNotLike(ev.TextData, TextDataNotLike)) return false;

        if (!MatchesLike(ev.ClientHost, ClientHostLike)) return false;

        if (SpidEquals.HasValue && ev.Spid != SpidEquals.Value) return false;
        if (MinDurationMs.HasValue && (ev.DurationMs ?? 0) < MinDurationMs.Value) return false;
        if (MaxDurationMs.HasValue && (ev.DurationMs ?? 0) > MaxDurationMs.Value) return false;
        if (MinReads.HasValue && (ev.Reads ?? 0) < MinReads.Value) return false;

        return true;
    }

    private static bool MatchesLike(string value, string pattern)
    {
        if (string.IsNullOrWhiteSpace(pattern))
            return true;

        var tokens = pattern.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (var token in tokens)
        {
            var clean = token.Replace("%", string.Empty);
            if (string.IsNullOrEmpty(clean))
                return true;
            if (value.Contains(clean, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    private static bool MatchesNotLike(string value, string pattern)
    {
        if (string.IsNullOrWhiteSpace(pattern))
            return true;

        var tokens = pattern.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (var token in tokens)
        {
            var clean = token.Replace("%", string.Empty);
            if (!string.IsNullOrEmpty(clean) && value.Contains(clean, StringComparison.OrdinalIgnoreCase))
                return false;
        }
        return true;
    }

    public TraceFilter Clone() => new()
    {
        ExcludeProfilerQueries = ExcludeProfilerQueries,
        ExcludeIdleWithoutQuery = ExcludeIdleWithoutQuery,
        DatabaseLike = DatabaseLike,
        DatabaseNotLike = DatabaseNotLike,
        ApplicationLike = ApplicationLike,
        ApplicationNotLike = ApplicationNotLike,
        LoginLike = LoginLike,
        LoginNotLike = LoginNotLike,
        TextDataLike = TextDataLike,
        TextDataNotLike = TextDataNotLike,
        ClientHostLike = ClientHostLike,
        SpidEquals = SpidEquals,
        MinDurationMs = MinDurationMs,
        MaxDurationMs = MaxDurationMs,
        MinReads = MinReads
    };
}
