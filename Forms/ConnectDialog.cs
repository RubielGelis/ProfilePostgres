using ProfilePostgres.Models;
using ProfilePostgres.Services;

namespace ProfilePostgres.Forms;

public sealed class ConnectDialog : Form
{
    private readonly ComboBox _cboRecent = new();
    private readonly TextBox _txtName = new();
    private readonly TextBox _txtHost = new();
    private readonly NumericUpDown _numPort = new();
    private readonly TextBox _txtUser = new();
    private readonly TextBox _txtPassword = new();
    private readonly CheckBox _chkRemember = new();
    private readonly ComboBox _cboDatabase = new();
    private readonly Button _btnLoadDatabases = new();
    private readonly ComboBox _cboSslMode = new();
    private readonly NumericUpDown _numTimeout = new();
    private readonly Label _lblStatus = new();
    private readonly Button _btnTest = new();
    private readonly Button _btnConnect = new();
    private readonly Button _btnCancel = new();

    private List<PgConnectionConfig> _recentConnections = new();

    public PgConnectionConfig ConnectionConfig { get; private set; }
    public List<string> AvailableDatabases { get; private set; } = new();
    public PgServerInfo? ServerInfo { get; private set; }

    public ConnectDialog(PgConnectionConfig? initialConfig = null)
    {
        ConnectionConfig = initialConfig?.Clone() ?? new PgConnectionConfig();

        Text = "Conectar a servidor PostgreSQL";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(520, 440);
        Font = new Font("Segoe UI", 9.5F);

        BuildUi();
        LoadRecentConnections();
        ApplyConfigToFields(ConnectionConfig);
    }

    private void BuildUi()
    {
        var table = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(16, 14, 16, 10),
            ColumnCount = 3,
            RowCount = 12
        };
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 130));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 125));

        int row = 0;

        // Recent connections
        table.Controls.Add(MakeLabel("Recientes:"), 0, row);
        _cboRecent.Dock = DockStyle.Fill;
        _cboRecent.DropDownStyle = ComboBoxStyle.DropDownList;
        _cboRecent.SelectedIndexChanged += OnRecentSelected;
        table.Controls.Add(_cboRecent, 1, row);
        table.SetColumnSpan(_cboRecent, 2);
        row++;

        // Name
        table.Controls.Add(MakeLabel("Nombre (opcional):"), 0, row);
        _txtName.Dock = DockStyle.Fill;
        _txtName.PlaceholderText = "Ej. Producción, Local Dev...";
        table.Controls.Add(_txtName, 1, row);
        table.SetColumnSpan(_txtName, 2);
        row++;

        // Host & Port
        table.Controls.Add(MakeLabel("Servidor (Host):"), 0, row);
        _txtHost.Dock = DockStyle.Fill;
        table.Controls.Add(_txtHost, 1, row);

        var portPanel = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Margin = Padding.Empty };
        portPanel.Controls.Add(new Label { Text = "Puerto:", AutoSize = true, Padding = new Padding(4, 5, 2, 0) });
        _numPort.Minimum = 1;
        _numPort.Maximum = 65535;
        _numPort.Value = 5432;
        _numPort.Width = 68;
        portPanel.Controls.Add(_numPort);
        table.Controls.Add(portPanel, 2, row);
        row++;

        // Username
        table.Controls.Add(MakeLabel("Usuario:"), 0, row);
        _txtUser.Dock = DockStyle.Fill;
        table.Controls.Add(_txtUser, 1, row);
        table.SetColumnSpan(_txtUser, 2);
        row++;

        // Password
        table.Controls.Add(MakeLabel("Contraseña:"), 0, row);
        _txtPassword.Dock = DockStyle.Fill;
        _txtPassword.UseSystemPasswordChar = true;
        table.Controls.Add(_txtPassword, 1, row);
        _chkRemember.Text = "Recordar";
        _chkRemember.AutoSize = true;
        _chkRemember.Padding = new Padding(6, 3, 0, 0);
        table.Controls.Add(_chkRemember, 2, row);
        row++;

        // Database selector + Load button
        table.Controls.Add(MakeLabel("Base de datos:"), 0, row);
        _cboDatabase.Dock = DockStyle.Fill;
        _cboDatabase.DropDownStyle = ComboBoxStyle.DropDown;
        table.Controls.Add(_cboDatabase, 1, row);

        _btnLoadDatabases.Text = "Cargar bases";
        _btnLoadDatabases.Dock = DockStyle.Fill;
        _btnLoadDatabases.Click += async (_, _) => await LoadDatabasesAsync();
        table.Controls.Add(_btnLoadDatabases, 2, row);
        row++;

        // SSL Mode
        table.Controls.Add(MakeLabel("Modo SSL:"), 0, row);
        _cboSslMode.Dock = DockStyle.Fill;
        _cboSslMode.DropDownStyle = ComboBoxStyle.DropDownList;
        _cboSslMode.Items.AddRange(new object[] { "Prefer", "Disable", "Allow", "Require", "VerifyCA", "VerifyFull" });
        table.Controls.Add(_cboSslMode, 1, row);
        table.SetColumnSpan(_cboSslMode, 2);
        row++;

        // Command Timeout
        table.Controls.Add(MakeLabel("Timeout (seg):"), 0, row);
        _numTimeout.Minimum = 5;
        _numTimeout.Maximum = 300;
        _numTimeout.Value = 15;
        _numTimeout.Width = 90;
        table.Controls.Add(_numTimeout, 1, row);
        row++;

        // Status label
        _lblStatus.Dock = DockStyle.Fill;
        _lblStatus.ForeColor = Color.DimGray;
        _lblStatus.AutoEllipsis = true;
        _lblStatus.Padding = new Padding(0, 6, 0, 0);
        _lblStatus.Text = "Ingresa los datos del servidor o pulsa 'Cargar bases' para listar las bases de datos.";
        table.Controls.Add(_lblStatus, 0, row);
        table.SetColumnSpan(_lblStatus, 3);
        table.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        // Bottom buttons
        var btnPanel = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            FlowDirection = FlowDirection.RightToLeft,
            Height = 48,
            Padding = new Padding(12, 8, 16, 8)
        };

        _btnCancel.Text = "Cancelar";
        _btnCancel.Width = 95;
        _btnCancel.Height = 30;
        _btnCancel.DialogResult = DialogResult.Cancel;

        _btnConnect.Text = "Conectar";
        _btnConnect.Width = 105;
        _btnConnect.Height = 30;
        _btnConnect.Click += async (_, _) => await ConnectAsync();

        _btnTest.Text = "Probar conexión";
        _btnTest.Width = 130;
        _btnTest.Height = 30;
        _btnTest.Click += async (_, _) => await TestConnectionAsync();

        btnPanel.Controls.Add(_btnCancel);
        btnPanel.Controls.Add(_btnConnect);
        btnPanel.Controls.Add(_btnTest);

        AcceptButton = _btnConnect;
        CancelButton = _btnCancel;

        Controls.Add(table);
        Controls.Add(btnPanel);
    }

    private static Label MakeLabel(string text) => new()
    {
        Text = text,
        Dock = DockStyle.Fill,
        TextAlign = ContentAlignment.MiddleLeft
    };

    private void LoadRecentConnections()
    {
        _recentConnections = ConnectionStore.Load();
        _cboRecent.Items.Clear();
        _cboRecent.Items.Add("-- Nueva conexión --");
        foreach (var conn in _recentConnections)
        {
            _cboRecent.Items.Add(conn.DisplayLabel);
        }
        _cboRecent.SelectedIndex = 0;
    }

    private void OnRecentSelected(object? sender, EventArgs e)
    {
        if (_cboRecent.SelectedIndex <= 0)
            return;

        var selected = _recentConnections[_cboRecent.SelectedIndex - 1];
        ApplyConfigToFields(selected);
    }

    private void ApplyConfigToFields(PgConnectionConfig cfg)
    {
        _txtName.Text = cfg.Name;
        _txtHost.Text = string.IsNullOrWhiteSpace(cfg.Host) ? "localhost" : cfg.Host;
        _numPort.Value = Math.Clamp(cfg.Port <= 0 ? 5432 : cfg.Port, 1, 65535);
        _txtUser.Text = string.IsNullOrWhiteSpace(cfg.Username) ? "postgres" : cfg.Username;
        _txtPassword.Text = cfg.Password;
        _chkRemember.Checked = cfg.RememberPassword;
        _cboDatabase.Text = string.IsNullOrWhiteSpace(cfg.Database) ? "postgres" : cfg.Database;
        _cboSslMode.SelectedItem = _cboSslMode.Items.Contains(cfg.SslMode) ? cfg.SslMode : "Prefer";
        _numTimeout.Value = Math.Clamp(cfg.CommandTimeout <= 0 ? 15 : cfg.CommandTimeout, 5, 300);
    }

    private PgConnectionConfig ReadConfigFromFields() => new()
    {
        Name = _txtName.Text.Trim(),
        Host = _txtHost.Text.Trim(),
        Port = (int)_numPort.Value,
        Username = _txtUser.Text.Trim(),
        Password = _txtPassword.Text,
        RememberPassword = _chkRemember.Checked,
        Database = string.IsNullOrWhiteSpace(_cboDatabase.Text) ? "postgres" : _cboDatabase.Text.Trim(),
        SslMode = _cboSslMode.SelectedItem?.ToString() ?? "Prefer",
        CommandTimeout = (int)_numTimeout.Value
    };

    private void SetBusy(bool busy, string? status = null, Color? color = null)
    {
        _btnConnect.Enabled = !busy;
        _btnTest.Enabled = !busy;
        _btnLoadDatabases.Enabled = !busy;
        Cursor = busy ? Cursors.WaitCursor : Cursors.Default;
        if (status != null)
        {
            _lblStatus.Text = status;
            _lblStatus.ForeColor = color ?? Color.DimGray;
        }
    }

    private async Task LoadDatabasesAsync()
    {
        var cfg = ReadConfigFromFields();
        if (string.IsNullOrWhiteSpace(cfg.Host))
        {
            SetBusy(false, "Ingresa el servidor (Host) primero.", Color.Firebrick);
            return;
        }

        SetBusy(true, "Consultando bases de datos en PostgreSQL...", Color.SteelBlue);
        try
        {
            var dbs = await PgMetadataService.ListDatabasesAsync(cfg);
            AvailableDatabases = dbs;

            var currentText = _cboDatabase.Text;
            _cboDatabase.Items.Clear();
            foreach (var db in dbs)
            {
                _cboDatabase.Items.Add(db);
            }

            if (!string.IsNullOrWhiteSpace(currentText) && dbs.Contains(currentText, StringComparer.OrdinalIgnoreCase))
            {
                _cboDatabase.Text = currentText;
            }
            else if (dbs.Count > 0)
            {
                _cboDatabase.SelectedIndex = 0;
            }

            SetBusy(false, $"Se encontraron {dbs.Count} base(s) de datos. Selecciona una de la lista.", Color.DarkGreen);
            _cboDatabase.DroppedDown = dbs.Count > 0;
        }
        catch (Exception ex)
        {
            SetBusy(false, $"No se pudieron listar las bases: {ex.Message}", Color.Firebrick);
        }
    }

    private async Task TestConnectionAsync()
    {
        var cfg = ReadConfigFromFields();
        SetBusy(true, "Probando conexión...", Color.SteelBlue);
        try
        {
            var info = await PgMetadataService.TestConnectionAsync(cfg);
            ServerInfo = info;
            var shortVer = info.ServerVersion.Split(',')[0];
            var statMsg = info.HasPgStatStatements ? "pg_stat_statements: Sí" : "pg_stat_statements: No";
            SetBusy(false, $"Conexión OK | {shortVer} | {statMsg}", Color.DarkGreen);
        }
        catch (Exception ex)
        {
            SetBusy(false, $"Error de conexión: {ex.Message}", Color.Firebrick);
        }
    }

    private async Task ConnectAsync()
    {
        var cfg = ReadConfigFromFields();
        if (string.IsNullOrWhiteSpace(cfg.Host) || string.IsNullOrWhiteSpace(cfg.Username))
        {
            SetBusy(false, "Host y Usuario son obligatorios.", Color.Firebrick);
            return;
        }

        SetBusy(true, "Conectando a PostgreSQL...", Color.SteelBlue);
        try
        {
            ServerInfo = await PgMetadataService.TestConnectionAsync(cfg);
            if (AvailableDatabases.Count == 0)
            {
                try
                {
                    AvailableDatabases = await PgMetadataService.ListDatabasesAsync(cfg);
                }
                catch
                {
                    AvailableDatabases = new List<string> { cfg.Database };
                }
            }

            ConnectionConfig = cfg;
            ConnectionStore.SaveRecent(cfg);

            DialogResult = DialogResult.OK;
            Close();
        }
        catch (Exception ex)
        {
            SetBusy(false, $"Error al conectar: {ex.Message}", Color.Firebrick);
        }
    }
}
