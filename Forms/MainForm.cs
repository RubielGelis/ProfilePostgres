using System.Collections.Concurrent;
using System.Reflection;
using ProfilePostgres.Models;
using ProfilePostgres.Services;

namespace ProfilePostgres.Forms;

public sealed class MainForm : Form
{
    private readonly MenuStrip _menuStrip = new();
    private readonly ToolStrip _toolStrip = new();
    private readonly StatusStrip _statusStrip = new();
    private readonly SplitContainer _splitContainer = new();
    private readonly DataGridView _grid = new();
    private readonly RichTextBox _txtSqlDetail = new();
    private readonly Label _lblDetailHeader = new();
    private readonly Button _btnCopySql = new();

    private ToolStripButton _btnConnect = null!;
    private ToolStripButton _btnStart = null!;
    private ToolStripButton _btnPause = null!;
    private ToolStripButton _btnStop = null!;
    private ToolStripButton _btnProperties = null!;
    private ToolStripButton _btnClear = null!;
    private ToolStripButton _btnExportCsv = null!;
    private ToolStripComboBox _cboDatabaseFilter = null!;
    private ToolStripTextBox _txtQuickFilter = null!;

    private ToolStripMenuItem _mnuStart = null!;
    private ToolStripMenuItem _mnuPause = null!;
    private ToolStripMenuItem _mnuStop = null!;
    private ToolStripMenuItem _mnuAutoScroll = null!;
    private ToolStripMenuItem _mnuShowDetail = null!;

    private readonly ToolStripStatusLabel _lblState = new() { BorderSides = ToolStripStatusLabelBorderSides.Right };
    private readonly ToolStripStatusLabel _lblServer = new() { BorderSides = ToolStripStatusLabelBorderSides.Right };
    private readonly ToolStripStatusLabel _lblCounts = new() { BorderSides = ToolStripStatusLabelBorderSides.Right };
    private readonly ToolStripStatusLabel _lblDiagnostic = new() { Spring = true, TextAlign = ContentAlignment.MiddleLeft };

    private PgConnectionConfig? _connection;
    private List<string> _availableDatabases = new();
    private TraceConfiguration _traceConfig = new();
    private PgTraceEngine? _engine;

    private readonly List<TraceEvent> _allEvents = new();
    private readonly ConcurrentQueue<TraceEvent> _pendingEvents = new();
    private readonly System.Windows.Forms.Timer _uiFlushTimer = new() { Interval = 150 };

    private bool _autoScroll = true;
    private bool _suppressDbFilterEvent;

    private const string AllDatabasesOption = "(Todas las bases)";

    public MainForm()
    {
        Text = "PostgreSQL Profiler";
        StartPosition = FormStartPosition.CenterScreen;
        Width = 1280;
        Height = 780;
        MinimumSize = new Size(900, 560);
        Font = new Font("Segoe UI", 9.5F);

        BuildMenu();
        BuildToolbar();
        BuildMainContent();
        BuildStatusStrip();

        Controls.Add(_splitContainer);
        Controls.Add(_toolStrip);
        Controls.Add(_menuStrip);
        Controls.Add(_statusStrip);
        MainMenuStrip = _menuStrip;

        _uiFlushTimer.Tick += (_, _) => FlushPendingEvents();
        _uiFlushTimer.Start();

        UpdateUiState();

        Shown += (_, _) => OpenConnectDialog(startAfterConnect: false);
        FormClosing += async (_, e) =>
        {
            if (_engine != null && _engine.State != TraceEngineState.Stopped)
            {
                await _engine.StopAsync();
            }
            _engine?.Dispose();
        };
    }

    private void BuildMenu()
    {
        // Archivo
        var mnuFile = new ToolStripMenuItem("&Archivo");
        mnuFile.DropDownItems.Add(new ToolStripMenuItem("&Nueva traza...", null, (_, _) => NewTraceFlow())
        {
            ShortcutKeys = Keys.Control | Keys.N
        });
        mnuFile.DropDownItems.Add(new ToolStripMenuItem("&Conectar a PostgreSQL...", null, (_, _) => OpenConnectDialog(false)));
        mnuFile.DropDownItems.Add(new ToolStripSeparator());
        mnuFile.DropDownItems.Add(new ToolStripMenuItem("Exportar a &CSV...", null, (_, _) => ExportEvents("csv")));
        mnuFile.DropDownItems.Add(new ToolStripMenuItem("Exportar a &JSON...", null, (_, _) => ExportEvents("json")));
        mnuFile.DropDownItems.Add(new ToolStripMenuItem("Exportar script &SQL...", null, (_, _) => ExportEvents("sql")));
        mnuFile.DropDownItems.Add(new ToolStripSeparator());
        mnuFile.DropDownItems.Add(new ToolStripMenuItem("&Salir", null, (_, _) => Close()));

        // Traza
        var mnuTrace = new ToolStripMenuItem("&Traza");
        _mnuStart = new ToolStripMenuItem("&Iniciar traza", null, (_, _) => StartTrace()) { ShortcutKeys = Keys.F5 };
        _mnuPause = new ToolStripMenuItem("&Pausar traza", null, (_, _) => PauseTrace()) { ShortcutKeys = Keys.F6 };
        _mnuStop = new ToolStripMenuItem("&Detener traza", null, async (_, _) => await StopTraceAsync()) { ShortcutKeys = Keys.Shift | Keys.F5 };
        mnuTrace.DropDownItems.Add(_mnuStart);
        mnuTrace.DropDownItems.Add(_mnuPause);
        mnuTrace.DropDownItems.Add(_mnuStop);
        mnuTrace.DropDownItems.Add(new ToolStripSeparator());
        mnuTrace.DropDownItems.Add(new ToolStripMenuItem("&Limpiar eventos", null, (_, _) => ClearEvents()) { ShortcutKeys = Keys.Control | Keys.L });
        mnuTrace.DropDownItems.Add(new ToolStripMenuItem("P&ropiedades de traza...", null, (_, _) => OpenTraceProperties()) { ShortcutKeys = Keys.Alt | Keys.Enter });

        // Base de datos
        var mnuDatabase = new ToolStripMenuItem("&Base de datos");
        mnuDatabase.DropDownItems.Add(new ToolStripMenuItem("&Cambiar servidor / base de datos...", null, (_, _) => OpenConnectDialog(false)));
        mnuDatabase.DropDownItems.Add(new ToolStripMenuItem("&Actualizar lista de bases", null, async (_, _) => await RefreshDatabasesAsync()));
        mnuDatabase.DropDownItems.Add(new ToolStripSeparator());
        mnuDatabase.DropDownItems.Add(new ToolStripMenuItem("Capturar &sesiones activas ahora", null, async (_, _) => await CaptureSnapshotNowAsync()));

        // Ver
        var mnuView = new ToolStripMenuItem("&Ver");
        _mnuAutoScroll = new ToolStripMenuItem("&Autodesplazamiento (Auto-scroll)") { Checked = true, CheckOnClick = true };
        _mnuAutoScroll.CheckedChanged += (_, _) => _autoScroll = _mnuAutoScroll.Checked;

        _mnuShowDetail = new ToolStripMenuItem("Panel de &detalle SQL") { Checked = true, CheckOnClick = true };
        _mnuShowDetail.CheckedChanged += (_, _) => _splitContainer.Panel2Collapsed = !_mnuShowDetail.Checked;

        mnuView.DropDownItems.Add(_mnuAutoScroll);
        mnuView.DropDownItems.Add(_mnuShowDetail);

        // Ayuda
        var mnuHelp = new ToolStripMenuItem("A&yuda");
        mnuHelp.DropDownItems.Add(new ToolStripMenuItem("&Acerca de PostgreSQL Profiler...", null, (_, _) =>
        {
            MessageBox.Show(
                "PostgreSQL Profiler v1.0\n\nAplicativo de escritorio Windows para trazar consultas y sesiones en PostgreSQL usando pg_stat_activity y pg_stat_statements.",
                "Acerca de PostgreSQL Profiler",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
        }));

        _menuStrip.Items.AddRange(new ToolStripItem[] { mnuFile, mnuTrace, mnuDatabase, mnuView, mnuHelp });
    }

    private void BuildToolbar()
    {
        _toolStrip.GripStyle = ToolStripGripStyle.Hidden;
        _toolStrip.Padding = new Padding(4, 2, 4, 2);

        _btnConnect = new ToolStripButton("Conectar", null, (_, _) => OpenConnectDialog(false)) { DisplayStyle = ToolStripItemDisplayStyle.Text };
        _btnStart = new ToolStripButton("▶ Iniciar", null, (_, _) => StartTrace()) { DisplayStyle = ToolStripItemDisplayStyle.Text, ForeColor = Color.DarkGreen };
        _btnPause = new ToolStripButton("⏸ Pausar", null, (_, _) => PauseTrace()) { DisplayStyle = ToolStripItemDisplayStyle.Text, ForeColor = Color.DarkGoldenrod };
        _btnStop = new ToolStripButton("■ Detener", null, async (_, _) => await StopTraceAsync()) { DisplayStyle = ToolStripItemDisplayStyle.Text, ForeColor = Color.Firebrick };
        _btnProperties = new ToolStripButton("⚙ Propiedades", null, (_, _) => OpenTraceProperties()) { DisplayStyle = ToolStripItemDisplayStyle.Text };
        _btnClear = new ToolStripButton("🗑 Limpiar", null, (_, _) => ClearEvents()) { DisplayStyle = ToolStripItemDisplayStyle.Text };
        _btnExportCsv = new ToolStripButton("⬇ Exportar CSV", null, (_, _) => ExportEvents("csv")) { DisplayStyle = ToolStripItemDisplayStyle.Text };

        var lblDb = new ToolStripLabel("  Base de datos:");
        _cboDatabaseFilter = new ToolStripComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            Width = 170
        };
        _cboDatabaseFilter.Items.Add(AllDatabasesOption);
        _cboDatabaseFilter.SelectedIndex = 0;
        _cboDatabaseFilter.SelectedIndexChanged += OnQuickDatabaseFilterChanged;

        var lblFilter = new ToolStripLabel("  Filtro rápido:");
        _txtQuickFilter = new ToolStripTextBox { Width = 180 };
        _txtQuickFilter.TextChanged += (_, _) => RebuildGridRows();

        _toolStrip.Items.AddRange(new ToolStripItem[]
        {
            _btnConnect,
            new ToolStripSeparator(),
            _btnStart,
            _btnPause,
            _btnStop,
            new ToolStripSeparator(),
            _btnProperties,
            _btnClear,
            _btnExportCsv,
            new ToolStripSeparator(),
            lblDb,
            _cboDatabaseFilter,
            lblFilter,
            _txtQuickFilter
        });
    }

    private void BuildMainContent()
    {
        _splitContainer.Dock = DockStyle.Fill;
        _splitContainer.Orientation = Orientation.Horizontal;
        _splitContainer.SplitterDistance = 460;
        _splitContainer.Panel1MinSize = 160;
        _splitContainer.Panel2MinSize = 120;

        // Grid setup
        _grid.Dock = DockStyle.Fill;
        _grid.ReadOnly = true;
        _grid.AllowUserToAddRows = false;
        _grid.AllowUserToDeleteRows = false;
        _grid.AllowUserToResizeRows = false;
        _grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        _grid.MultiSelect = false;
        _grid.RowHeadersVisible = false;
        _grid.BackgroundColor = SystemColors.Window;
        _grid.BorderStyle = BorderStyle.None;
        _grid.AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.None;
        _grid.RowTemplate.Height = 23;
        _grid.SelectionChanged += OnGridSelectionChanged;

        // Enable DoubleBuffered via reflection to avoid flickering on live updates
        typeof(DataGridView)
            .GetProperty("DoubleBuffered", BindingFlags.Instance | BindingFlags.NonPublic)?
            .SetValue(_grid, true, null);

        BuildGridColumns();
        _splitContainer.Panel1.Controls.Add(_grid);

        // Detail panel
        var detailHeaderPanel = new Panel
        {
            Dock = DockStyle.Top,
            Height = 32,
            BackColor = SystemColors.Control,
            Padding = new Padding(8, 4, 8, 4)
        };

        _lblDetailHeader.Dock = DockStyle.Fill;
        _lblDetailHeader.TextAlign = ContentAlignment.MiddleLeft;
        _lblDetailHeader.Text = "Detalle SQL del evento seleccionado";
        _lblDetailHeader.Font = new Font("Segoe UI", 9F, FontStyle.Bold);

        _btnCopySql.Text = "Copiar SQL";
        _btnCopySql.Dock = DockStyle.Right;
        _btnCopySql.Width = 95;
        _btnCopySql.Click += (_, _) =>
        {
            if (!string.IsNullOrEmpty(_txtSqlDetail.Text))
            {
                Clipboard.SetText(_txtSqlDetail.Text);
                _lblDiagnostic.Text = "SQL copiado al portapapeles.";
            }
        };

        detailHeaderPanel.Controls.Add(_lblDetailHeader);
        detailHeaderPanel.Controls.Add(_btnCopySql);

        _txtSqlDetail.Dock = DockStyle.Fill;
        _txtSqlDetail.ReadOnly = true;
        _txtSqlDetail.Font = new Font("Consolas", 10F);
        _txtSqlDetail.BackColor = Color.FromArgb(250, 250, 252);
        _txtSqlDetail.BorderStyle = BorderStyle.None;
        _txtSqlDetail.WordWrap = false;

        _splitContainer.Panel2.Controls.Add(_txtSqlDetail);
        _splitContainer.Panel2.Controls.Add(detailHeaderPanel);
    }

    private void BuildGridColumns()
    {
        _grid.Columns.Clear();

        void AddCol(string name, string header, int width, DataGridViewContentAlignment align = DataGridViewContentAlignment.MiddleLeft)
        {
            var col = new DataGridViewTextBoxColumn
            {
                Name = name,
                HeaderText = header,
                Width = width,
                DefaultCellStyle = { Alignment = align }
            };
            _grid.Columns.Add(col);
        }

        AddCol("EventClass", "EventClass", 145);
        AddCol("TextData", "TextData", 420);
        AddCol("DatabaseName", "Database", 120);
        AddCol("LoginName", "LoginName", 110);
        AddCol("ApplicationName", "ApplicationName", 140);
        AddCol("Duration", "Duration (ms)", 95, DataGridViewContentAlignment.MiddleRight);
        AddCol("SPID", "SPID", 65, DataGridViewContentAlignment.MiddleRight);
        AddCol("StartTime", "StartTime", 140);
        AddCol("EndTime", "EndTime", 140);
        AddCol("RowCounts", "Rows", 70, DataGridViewContentAlignment.MiddleRight);
        AddCol("Reads", "Reads", 70, DataGridViewContentAlignment.MiddleRight);
        AddCol("Writes", "Writes", 70, DataGridViewContentAlignment.MiddleRight);
        AddCol("WaitEvent", "WaitEvent", 120);
        AddCol("ClientHost", "ClientHost", 115);
        AddCol("Source", "Source", 115);

        ApplyVisibleColumns();
    }

    private void ApplyVisibleColumns()
    {
        foreach (DataGridViewColumn col in _grid.Columns)
        {
            col.Visible = _traceConfig.VisibleColumns.Contains(col.Name, StringComparer.OrdinalIgnoreCase);
        }
    }

    private void BuildStatusStrip()
    {
        _statusStrip.Items.AddRange(new ToolStripItem[] { _lblState, _lblServer, _lblCounts, _lblDiagnostic });
        _lblDiagnostic.Text = "Conéctate a un servidor PostgreSQL para comenzar.";
    }

    private void NewTraceFlow()
    {
        if (OpenConnectDialog(startAfterConnect: false))
        {
            if (OpenTraceProperties())
            {
                StartTrace();
            }
        }
    }

    private bool OpenConnectDialog(bool startAfterConnect)
    {
        using var dlg = new ConnectDialog(_connection);
        if (dlg.ShowDialog(this) != DialogResult.OK)
            return false;

        _connection = dlg.ConnectionConfig.Clone();
        _availableDatabases = dlg.AvailableDatabases;
        PopulateDatabaseFilterCombo(_connection.Database);

        var ver = dlg.ServerInfo?.ServerVersion.Split(',')[0] ?? "PostgreSQL";
        _lblDiagnostic.Text = $"Conectado a {_connection.Host}:{_connection.Port} ({ver}).";
        UpdateUiState();

        if (startAfterConnect)
        {
            StartTrace();
        }

        return true;
    }

    private void PopulateDatabaseFilterCombo(string? preferredDb = null)
    {
        _suppressDbFilterEvent = true;
        try
        {
            _cboDatabaseFilter.Items.Clear();
            _cboDatabaseFilter.Items.Add(AllDatabasesOption);

            foreach (var db in _availableDatabases.OrderBy(d => d, StringComparer.OrdinalIgnoreCase))
            {
                _cboDatabaseFilter.Items.Add(db);
            }

            if (!string.IsNullOrWhiteSpace(preferredDb) &&
                _cboDatabaseFilter.Items.Contains(preferredDb))
            {
                _cboDatabaseFilter.SelectedItem = preferredDb;
            }
            else
            {
                _cboDatabaseFilter.SelectedIndex = 0;
            }
        }
        finally
        {
            _suppressDbFilterEvent = false;
        }
    }

    private void OnQuickDatabaseFilterChanged(object? sender, EventArgs e)
    {
        if (_suppressDbFilterEvent)
            return;

        if (_connection != null && _cboDatabaseFilter.SelectedItem is string selectedDb && selectedDb != AllDatabasesOption)
        {
            _connection.Database = selectedDb;
            _lblDiagnostic.Text = $"Base de datos activa/filtrada: {selectedDb}";
        }
        else
        {
            _lblDiagnostic.Text = "Mostrando eventos de todas las bases de datos.";
        }

        UpdateUiState();
        RebuildGridRows();
    }

    private async Task RefreshDatabasesAsync()
    {
        if (_connection == null)
        {
            OpenConnectDialog(false);
            return;
        }

        try
        {
            _lblDiagnostic.Text = "Actualizando lista de bases de datos...";
            _availableDatabases = await PgMetadataService.ListDatabasesAsync(_connection);
            PopulateDatabaseFilterCombo(_cboDatabaseFilter.SelectedItem?.ToString());
            _lblDiagnostic.Text = $"Se cargaron {_availableDatabases.Count} base(s) de datos.";
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Error al listar bases de datos:\n{ex.Message}", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private bool OpenTraceProperties()
    {
        using var dlg = new TracePropertiesDialog(_traceConfig, _availableDatabases);
        if (dlg.ShowDialog(this) != DialogResult.OK)
            return false;

        _traceConfig = dlg.Configuration.Clone();
        ApplyVisibleColumns();
        _lblDiagnostic.Text = $"Propiedades actualizadas (Plantilla: {_traceConfig.Template}).";
        return true;
    }

    private void StartTrace()
    {
        if (_connection == null)
        {
            if (!OpenConnectDialog(startAfterConnect: false))
                return;
        }

        if (_engine != null && _engine.State == TraceEngineState.Paused)
        {
            _engine.Start();
            UpdateUiState();
            return;
        }

        if (_engine != null && _engine.State == TraceEngineState.Running)
            return;

        _engine?.Dispose();
        _engine = new PgTraceEngine(_connection!, _traceConfig);
        _engine.EventCaptured += ev => _pendingEvents.Enqueue(ev);
        _engine.DiagnosticMessage += msg => BeginInvoke(() => _lblDiagnostic.Text = msg);
        _engine.StateChanged += _ => BeginInvoke(UpdateUiState);
        _engine.Start();

        UpdateUiState();
    }

    private void PauseTrace()
    {
        _engine?.Pause();
        UpdateUiState();
    }

    private async Task StopTraceAsync()
    {
        if (_engine == null)
            return;

        await _engine.StopAsync();
        UpdateUiState();
    }

    private async Task CaptureSnapshotNowAsync()
    {
        if (_connection == null)
        {
            if (!OpenConnectDialog(startAfterConnect: false))
                return;
        }

        try
        {
            _lblDiagnostic.Text = "Consultando sesiones activas en pg_stat_activity...";
            var events = await PgTraceEngine.CaptureActiveSessionsSnapshotAsync(_connection!);
            foreach (var ev in events)
            {
                _pendingEvents.Enqueue(ev);
            }
            FlushPendingEvents();
            _lblDiagnostic.Text = $"Se capturaron {events.Count} sesión(es) activa(s).";
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Error al consultar sesiones activas:\n{ex.Message}", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void ClearEvents()
    {
        while (_pendingEvents.TryDequeue(out _)) { }
        _allEvents.Clear();
        _grid.Rows.Clear();
        _txtSqlDetail.Clear();
        _lblDetailHeader.Text = "Detalle SQL del evento seleccionado";
        UpdateCounts();
    }

    private void FlushPendingEvents()
    {
        if (_pendingEvents.IsEmpty)
            return;

        int added = 0;
        _grid.SuspendLayout();
        try
        {
            while (_pendingEvents.TryDequeue(out var ev))
            {
                _allEvents.Add(ev);

                if (_allEvents.Count > _traceConfig.MaxEventsInMemory)
                {
                    _allEvents.RemoveAt(0);
                    if (_grid.Rows.Count > 0)
                    {
                        _grid.Rows.RemoveAt(0);
                    }
                }

                if (PassesQuickFilters(ev))
                {
                    AddRowToGrid(ev);
                    added++;
                }
            }
        }
        finally
        {
            _grid.ResumeLayout();
        }

        if (added > 0 && _autoScroll && _grid.Rows.Count > 0)
        {
            _grid.FirstDisplayedScrollingRowIndex = _grid.Rows.Count - 1;
        }

        UpdateCounts();
    }

    private bool PassesQuickFilters(TraceEvent ev)
    {
        // Always show trace lifecycle events
        if (ev.EventClass is TraceEventClasses.TraceStart or TraceEventClasses.TracePause or TraceEventClasses.TraceStop)
            return true;

        var selectedDb = _cboDatabaseFilter.SelectedItem?.ToString();
        if (!string.IsNullOrEmpty(selectedDb) && selectedDb != AllDatabasesOption)
        {
            if (!string.Equals(ev.DatabaseName, selectedDb, StringComparison.OrdinalIgnoreCase))
                return false;
        }

        var search = _txtQuickFilter.Text.Trim();
        if (!string.IsNullOrEmpty(search))
        {
            return ev.TextData.Contains(search, StringComparison.OrdinalIgnoreCase)
                   || ev.EventClass.Contains(search, StringComparison.OrdinalIgnoreCase)
                   || ev.DatabaseName.Contains(search, StringComparison.OrdinalIgnoreCase)
                   || ev.LoginName.Contains(search, StringComparison.OrdinalIgnoreCase)
                   || ev.ApplicationName.Contains(search, StringComparison.OrdinalIgnoreCase)
                   || (ev.Spid?.ToString().Contains(search, StringComparison.OrdinalIgnoreCase) ?? false);
        }

        return true;
    }

    private void RebuildGridRows()
    {
        _grid.SuspendLayout();
        try
        {
            _grid.Rows.Clear();
            foreach (var ev in _allEvents)
            {
                if (PassesQuickFilters(ev))
                {
                    AddRowToGrid(ev);
                }
            }
        }
        finally
        {
            _grid.ResumeLayout();
        }

        if (_autoScroll && _grid.Rows.Count > 0)
        {
            _grid.FirstDisplayedScrollingRowIndex = _grid.Rows.Count - 1;
        }

        UpdateCounts();
    }

    private void AddRowToGrid(TraceEvent ev)
    {
        var rowIndex = _grid.Rows.Add(
            ev.EventClass,
            ev.SingleLinePreview,
            ev.DatabaseName,
            ev.LoginName,
            ev.ApplicationName,
            ev.DurationMs.HasValue ? ev.DurationMs.Value.ToString("N2") : string.Empty,
            ev.Spid?.ToString() ?? string.Empty,
            ev.StartTime.ToString("HH:mm:ss.fff"),
            ev.EndTime?.ToString("HH:mm:ss.fff") ?? string.Empty,
            ev.RowCounts?.ToString() ?? string.Empty,
            ev.Reads?.ToString() ?? string.Empty,
            ev.Writes?.ToString() ?? string.Empty,
            ev.WaitEvent,
            ev.ClientHost,
            ev.Source);

        var row = _grid.Rows[rowIndex];
        row.Tag = ev;

        row.DefaultCellStyle.BackColor = ev.EventClass switch
        {
            TraceEventClasses.ErrorException => Color.FromArgb(255, 232, 232),
            TraceEventClasses.LockWaiting => Color.FromArgb(255, 248, 214),
            TraceEventClasses.TraceStart or TraceEventClasses.TracePause or TraceEventClasses.TraceStop => Color.FromArgb(238, 240, 244),
            TraceEventClasses.AuditLogin or TraceEventClasses.AuditLogout => Color.FromArgb(236, 246, 255),
            TraceEventClasses.StatsSnapshot => Color.FromArgb(240, 252, 240),
            _ => SystemColors.Window
        };
    }

    private void OnGridSelectionChanged(object? sender, EventArgs e)
    {
        if (_grid.SelectedRows.Count == 0 || _grid.SelectedRows[0].Tag is not TraceEvent ev)
            return;

        _lblDetailHeader.Text = $"{ev.EventClass} | DB: {ev.DatabaseName} | Usuario: {ev.LoginName} | SPID: {ev.Spid?.ToString() ?? "-"} | Duración: {(ev.DurationMs.HasValue ? $"{ev.DurationMs:N2} ms" : "-")} | {ev.StartTime:yyyy-MM-dd HH:mm:ss.fff}";
        _txtSqlDetail.Text = ev.TextData;
    }

    private void ExportEvents(string format)
    {
        var visibleEvents = _grid.Rows
            .Cast<DataGridViewRow>()
            .Select(r => r.Tag as TraceEvent)
            .Where(ev => ev != null)
            .Cast<TraceEvent>()
            .ToList();

        if (visibleEvents.Count == 0)
        {
            MessageBox.Show(this, "No hay eventos visibles para exportar.", "Exportar", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        using var sfd = new SaveFileDialog
        {
            FileName = $"{_traceConfig.TraceName}_{DateTime.Now:yyyyMMdd_HHmmss}.{format}",
            Filter = format switch
            {
                "csv" => "Archivo CSV (*.csv)|*.csv",
                "json" => "Archivo JSON (*.json)|*.json",
                "sql" => "Script SQL (*.sql)|*.sql",
                _ => "Todos los archivos (*.*)|*.*"
            }
        };

        if (sfd.ShowDialog(this) != DialogResult.OK)
            return;

        try
        {
            switch (format)
            {
                case "csv":
                    TraceExportService.ExportCsv(sfd.FileName, visibleEvents);
                    break;
                case "json":
                    TraceExportService.ExportJson(sfd.FileName, visibleEvents);
                    break;
                case "sql":
                    TraceExportService.ExportSql(sfd.FileName, visibleEvents);
                    break;
            }

            _lblDiagnostic.Text = $"Exportados {visibleEvents.Count} evento(s) a {Path.GetFileName(sfd.FileName)}.";
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Error al exportar:\n{ex.Message}", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void UpdateUiState()
    {
        var state = _engine?.State ?? TraceEngineState.Stopped;
        bool hasConnection = _connection != null;

        _btnStart.Enabled = hasConnection && state != TraceEngineState.Running;
        _btnPause.Enabled = state == TraceEngineState.Running;
        _btnStop.Enabled = state != TraceEngineState.Stopped;
        _btnProperties.Enabled = state == TraceEngineState.Stopped;

        _mnuStart.Enabled = _btnStart.Enabled;
        _mnuPause.Enabled = _btnPause.Enabled;
        _mnuStop.Enabled = _btnStop.Enabled;

        _lblState.Text = state switch
        {
            TraceEngineState.Running => "Estado: Ejecutando",
            TraceEngineState.Paused => "Estado: Pausada",
            _ => "Estado: Detenida"
        };

        _lblServer.Text = _connection == null
            ? "Servidor: No conectado"
            : $"Servidor: {_connection.Host}:{_connection.Port}/{_connection.Database} ({_connection.Username})";

        Text = _connection == null
            ? "PostgreSQL Profiler"
            : $"PostgreSQL Profiler - {_connection.Host}:{_connection.Port}/{_connection.Database} [{_traceConfig.TraceName}]";

        UpdateCounts();
    }

    private void UpdateCounts()
    {
        _lblCounts.Text = $"Eventos: {_grid.Rows.Count:N0} / {_allEvents.Count:N0}";
    }
}
