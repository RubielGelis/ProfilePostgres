using ProfilePostgres.Models;

namespace ProfilePostgres.Forms;

public sealed class TracePropertiesDialog : Form
{
    private readonly TextBox _txtTraceName = new();
    private readonly ComboBox _cboTemplate = new();
    private readonly CheckBox _chkActivity = new();
    private readonly NumericUpDown _numActivityMs = new();
    private readonly CheckBox _chkStatStatements = new();
    private readonly NumericUpDown _numStatMs = new();
    private readonly NumericUpDown _numMaxEvents = new();

    private readonly CheckedListBox _clbEvents = new();
    private readonly CheckedListBox _clbColumns = new();

    private readonly CheckBox _chkExcludeProfiler = new();
    private readonly CheckBox _chkExcludeIdle = new();
    private readonly ComboBox _cboDbLike = new();
    private readonly TextBox _txtDbNotLike = new();
    private readonly TextBox _txtAppLike = new();
    private readonly TextBox _txtAppNotLike = new();
    private readonly TextBox _txtLoginLike = new();
    private readonly TextBox _txtTextLike = new();
    private readonly TextBox _txtTextNotLike = new();
    private readonly TextBox _txtClientHost = new();
    private readonly TextBox _txtSpid = new();
    private readonly TextBox _txtMinDuration = new();
    private readonly TextBox _txtMaxDuration = new();
    private readonly TextBox _txtMinReads = new();

    private readonly List<string> _availableDatabases;

    public TraceConfiguration Configuration { get; private set; }

    public TracePropertiesDialog(TraceConfiguration currentConfig, IEnumerable<string>? availableDatabases = null)
    {
        Configuration = currentConfig.Clone();
        _availableDatabases = availableDatabases?.Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(x => x).ToList()
                              ?? new List<string>();

        Text = "Propiedades de la traza";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(640, 500);
        Font = new Font("Segoe UI", 9.5F);

        BuildUi();
        LoadFromConfig(Configuration);
    }

    private void BuildUi()
    {
        var tabs = new TabControl { Dock = DockStyle.Fill, Padding = new Point(10, 6) };

        tabs.TabPages.Add(BuildGeneralTab());
        tabs.TabPages.Add(BuildEventsColumnsTab());
        tabs.TabPages.Add(BuildFiltersTab());

        var btnPanel = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            FlowDirection = FlowDirection.RightToLeft,
            Height = 48,
            Padding = new Padding(12, 8, 12, 8)
        };

        var btnCancel = new Button { Text = "Cancelar", Width = 95, Height = 30, DialogResult = DialogResult.Cancel };
        var btnOk = new Button { Text = "Aceptar", Width = 100, Height = 30 };
        btnOk.Click += OnSaveClick;

        btnPanel.Controls.Add(btnCancel);
        btnPanel.Controls.Add(btnOk);

        AcceptButton = btnOk;
        CancelButton = btnCancel;

        Controls.Add(tabs);
        Controls.Add(btnPanel);
    }

    private TabPage BuildGeneralTab()
    {
        var page = new TabPage("General");
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(16),
            ColumnCount = 2,
            RowCount = 8
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 210));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        int r = 0;
        layout.Controls.Add(MakeLabel("Nombre de la traza:"), 0, r);
        _txtTraceName.Dock = DockStyle.Fill;
        layout.Controls.Add(_txtTraceName, 1, r++);

        layout.Controls.Add(MakeLabel("Plantilla:"), 0, r);
        _cboTemplate.Dock = DockStyle.Fill;
        _cboTemplate.DropDownStyle = ComboBoxStyle.DropDownList;
        _cboTemplate.DataSource = Enum.GetValues<TraceTemplate>();
        _cboTemplate.SelectionChangeCommitted += (_, _) =>
        {
            if (_cboTemplate.SelectedItem is TraceTemplate tpl)
            {
                Configuration.ApplyTemplate(tpl);
                LoadFromConfig(Configuration);
            }
        };
        layout.Controls.Add(_cboTemplate, 1, r++);

        _chkActivity.Text = "Habilitar polling pg_stat_activity";
        _chkActivity.AutoSize = true;
        layout.Controls.Add(_chkActivity, 0, r);
        layout.SetColumnSpan(_chkActivity, 2);
        r++;

        layout.Controls.Add(MakeLabel("Intervalo activity (ms):"), 0, r);
        _numActivityMs.Minimum = 100;
        _numActivityMs.Maximum = 10000;
        _numActivityMs.Increment = 50;
        _numActivityMs.Width = 110;
        layout.Controls.Add(_numActivityMs, 1, r++);

        _chkStatStatements.Text = "Habilitar delta pg_stat_statements (si está instalada)";
        _chkStatStatements.AutoSize = true;
        layout.Controls.Add(_chkStatStatements, 0, r);
        layout.SetColumnSpan(_chkStatStatements, 2);
        r++;

        layout.Controls.Add(MakeLabel("Intervalo stat_statements (ms):"), 0, r);
        _numStatMs.Minimum = 500;
        _numStatMs.Maximum = 30000;
        _numStatMs.Increment = 250;
        _numStatMs.Width = 110;
        layout.Controls.Add(_numStatMs, 1, r++);

        layout.Controls.Add(MakeLabel("Máx. eventos en memoria:"), 0, r);
        _numMaxEvents.Minimum = 500;
        _numMaxEvents.Maximum = 200000;
        _numMaxEvents.Increment = 1000;
        _numMaxEvents.Width = 110;
        layout.Controls.Add(_numMaxEvents, 1, r++);

        page.Controls.Add(layout);
        return page;
    }

    private TabPage BuildEventsColumnsTab()
    {
        var page = new TabPage("Eventos y Columnas");
        var split = new SplitContainer
        {
            Dock = DockStyle.Fill,
            Orientation = Orientation.Vertical,
            SplitterDistance = 300,
            Padding = new Padding(10)
        };

        var grpEvents = new GroupBox { Text = "Eventos a capturar", Dock = DockStyle.Fill, Padding = new Padding(8) };
        _clbEvents.Dock = DockStyle.Fill;
        _clbEvents.CheckOnClick = true;
        foreach (var ev in TraceEventClasses.AllSelectable)
        {
            _clbEvents.Items.Add(ev);
        }
        grpEvents.Controls.Add(_clbEvents);

        var grpCols = new GroupBox { Text = "Columnas visibles", Dock = DockStyle.Fill, Padding = new Padding(8) };
        _clbColumns.Dock = DockStyle.Fill;
        _clbColumns.CheckOnClick = true;
        foreach (var col in new[]
        {
            "EventClass", "TextData", "ApplicationName", "LoginName", "DatabaseName",
            "ClientHost", "Reads", "Writes", "Duration", "SPID", "StartTime",
            "EndTime", "RowCounts", "WaitEvent", "Source"
        })
        {
            _clbColumns.Items.Add(col);
        }
        grpCols.Controls.Add(_clbColumns);

        split.Panel1.Controls.Add(grpEvents);
        split.Panel2.Controls.Add(grpCols);
        page.Controls.Add(split);
        return page;
    }

    private TabPage BuildFiltersTab()
    {
        var page = new TabPage("Filtros");
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(14),
            ColumnCount = 4,
            RowCount = 10,
            AutoScroll = true
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 135));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 130));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));

        int r = 0;
        _chkExcludeProfiler.Text = "Excluir consultas propias del Profiler";
        _chkExcludeProfiler.AutoSize = true;
        layout.Controls.Add(_chkExcludeProfiler, 0, r);
        layout.SetColumnSpan(_chkExcludeProfiler, 2);

        _chkExcludeIdle.Text = "Excluir sesiones idle sin query";
        _chkExcludeIdle.AutoSize = true;
        layout.Controls.Add(_chkExcludeIdle, 2, r);
        layout.SetColumnSpan(_chkExcludeIdle, 2);
        r++;

        layout.Controls.Add(MakeLabel("Base de datos (incluye):"), 0, r);
        _cboDbLike.Dock = DockStyle.Fill;
        _cboDbLike.DropDownStyle = ComboBoxStyle.DropDown;
        _cboDbLike.Items.Add("");
        foreach (var db in _availableDatabases)
            _cboDbLike.Items.Add(db);
        layout.Controls.Add(_cboDbLike, 1, r);

        layout.Controls.Add(MakeLabel("Base (excluye):"), 2, r);
        _txtDbNotLike.Dock = DockStyle.Fill;
        layout.Controls.Add(_txtDbNotLike, 3, r++);

        layout.Controls.Add(MakeLabel("Aplicación (incluye):"), 0, r);
        _txtAppLike.Dock = DockStyle.Fill;
        layout.Controls.Add(_txtAppLike, 1, r);

        layout.Controls.Add(MakeLabel("Aplicación (excluye):"), 2, r);
        _txtAppNotLike.Dock = DockStyle.Fill;
        layout.Controls.Add(_txtAppNotLike, 3, r++);

        layout.Controls.Add(MakeLabel("Usuario (incluye):"), 0, r);
        _txtLoginLike.Dock = DockStyle.Fill;
        layout.Controls.Add(_txtLoginLike, 1, r);

        layout.Controls.Add(MakeLabel("Host cliente:"), 2, r);
        _txtClientHost.Dock = DockStyle.Fill;
        layout.Controls.Add(_txtClientHost, 3, r++);

        layout.Controls.Add(MakeLabel("Texto SQL (incluye):"), 0, r);
        _txtTextLike.Dock = DockStyle.Fill;
        layout.Controls.Add(_txtTextLike, 1, r);

        layout.Controls.Add(MakeLabel("Texto SQL (excluye):"), 2, r);
        _txtTextNotLike.Dock = DockStyle.Fill;
        layout.Controls.Add(_txtTextNotLike, 3, r++);

        layout.Controls.Add(MakeLabel("SPID exacto:"), 0, r);
        _txtSpid.Dock = DockStyle.Fill;
        layout.Controls.Add(_txtSpid, 1, r);

        layout.Controls.Add(MakeLabel("Lecturas mínimas:"), 2, r);
        _txtMinReads.Dock = DockStyle.Fill;
        layout.Controls.Add(_txtMinReads, 3, r++);

        layout.Controls.Add(MakeLabel("Duración mín (ms):"), 0, r);
        _txtMinDuration.Dock = DockStyle.Fill;
        layout.Controls.Add(_txtMinDuration, 1, r);

        layout.Controls.Add(MakeLabel("Duración máx (ms):"), 2, r);
        _txtMaxDuration.Dock = DockStyle.Fill;
        layout.Controls.Add(_txtMaxDuration, 3, r++);

        var hint = new Label
        {
            Text = "Tip: puedes separar varios valores con punto y coma (;), por ejemplo: postgres;ventas",
            ForeColor = Color.DimGray,
            Dock = DockStyle.Fill,
            Padding = new Padding(0, 8, 0, 0)
        };
        layout.Controls.Add(hint, 0, r);
        layout.SetColumnSpan(hint, 4);

        page.Controls.Add(layout);
        return page;
    }

    private static Label MakeLabel(string text) => new()
    {
        Text = text,
        Dock = DockStyle.Fill,
        TextAlign = ContentAlignment.MiddleLeft
    };

    private void LoadFromConfig(TraceConfiguration cfg)
    {
        _txtTraceName.Text = cfg.TraceName;
        _cboTemplate.SelectedItem = cfg.Template;
        _chkActivity.Checked = cfg.EnableActivityPolling;
        _numActivityMs.Value = Math.Clamp(cfg.ActivityPollIntervalMs, 100, 10000);
        _chkStatStatements.Checked = cfg.EnableStatStatements;
        _numStatMs.Value = Math.Clamp(cfg.StatStatementsPollIntervalMs, 500, 30000);
        _numMaxEvents.Value = Math.Clamp(cfg.MaxEventsInMemory, 500, 200000);

        for (int i = 0; i < _clbEvents.Items.Count; i++)
        {
            var item = _clbEvents.Items[i].ToString()!;
            _clbEvents.SetItemChecked(i, cfg.EnabledEvents.Contains(item));
        }

        for (int i = 0; i < _clbColumns.Items.Count; i++)
        {
            var col = _clbColumns.Items[i].ToString()!;
            _clbColumns.SetItemChecked(i, cfg.VisibleColumns.Contains(col, StringComparer.OrdinalIgnoreCase));
        }

        _chkExcludeProfiler.Checked = cfg.Filter.ExcludeProfilerQueries;
        _chkExcludeIdle.Checked = cfg.Filter.ExcludeIdleWithoutQuery;
        _cboDbLike.Text = cfg.Filter.DatabaseLike;
        _txtDbNotLike.Text = cfg.Filter.DatabaseNotLike;
        _txtAppLike.Text = cfg.Filter.ApplicationLike;
        _txtAppNotLike.Text = cfg.Filter.ApplicationNotLike;
        _txtLoginLike.Text = cfg.Filter.LoginLike;
        _txtTextLike.Text = cfg.Filter.TextDataLike;
        _txtTextNotLike.Text = cfg.Filter.TextDataNotLike;
        _txtClientHost.Text = cfg.Filter.ClientHostLike;
        _txtSpid.Text = cfg.Filter.SpidEquals?.ToString() ?? string.Empty;
        _txtMinDuration.Text = cfg.Filter.MinDurationMs?.ToString() ?? string.Empty;
        _txtMaxDuration.Text = cfg.Filter.MaxDurationMs?.ToString() ?? string.Empty;
        _txtMinReads.Text = cfg.Filter.MinReads?.ToString() ?? string.Empty;
    }

    private void OnSaveClick(object? sender, EventArgs e)
    {
        Configuration.TraceName = string.IsNullOrWhiteSpace(_txtTraceName.Text) ? "Trace1" : _txtTraceName.Text.Trim();
        if (_cboTemplate.SelectedItem is TraceTemplate tpl)
            Configuration.Template = tpl;

        Configuration.EnableActivityPolling = _chkActivity.Checked;
        Configuration.ActivityPollIntervalMs = (int)_numActivityMs.Value;
        Configuration.EnableStatStatements = _chkStatStatements.Checked;
        Configuration.StatStatementsPollIntervalMs = (int)_numStatMs.Value;
        Configuration.MaxEventsInMemory = (int)_numMaxEvents.Value;

        Configuration.EnabledEvents.Clear();
        foreach (var item in _clbEvents.CheckedItems)
        {
            if (item?.ToString() is { } s)
                Configuration.EnabledEvents.Add(s);
        }

        Configuration.VisibleColumns.Clear();
        foreach (var item in _clbColumns.CheckedItems)
        {
            if (item?.ToString() is { } s)
                Configuration.VisibleColumns.Add(s);
        }

        if (Configuration.VisibleColumns.Count == 0)
        {
            Configuration.VisibleColumns.AddRange(new[] { "EventClass", "TextData", "DatabaseName", "Duration", "StartTime" });
        }

        var f = Configuration.Filter;
        f.ExcludeProfilerQueries = _chkExcludeProfiler.Checked;
        f.ExcludeIdleWithoutQuery = _chkExcludeIdle.Checked;
        f.DatabaseLike = _cboDbLike.Text.Trim();
        f.DatabaseNotLike = _txtDbNotLike.Text.Trim();
        f.ApplicationLike = _txtAppLike.Text.Trim();
        f.ApplicationNotLike = _txtAppNotLike.Text.Trim();
        f.LoginLike = _txtLoginLike.Text.Trim();
        f.TextDataLike = _txtTextLike.Text.Trim();
        f.TextDataNotLike = _txtTextNotLike.Text.Trim();
        f.ClientHostLike = _txtClientHost.Text.Trim();

        f.SpidEquals = int.TryParse(_txtSpid.Text.Trim(), out var spid) ? spid : null;
        f.MinDurationMs = double.TryParse(_txtMinDuration.Text.Trim(), out var minD) ? minD : null;
        f.MaxDurationMs = double.TryParse(_txtMaxDuration.Text.Trim(), out var maxD) ? maxD : null;
        f.MinReads = long.TryParse(_txtMinReads.Text.Trim(), out var minR) ? minR : null;

        DialogResult = DialogResult.OK;
        Close();
    }
}
