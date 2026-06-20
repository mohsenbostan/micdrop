using System.Text.Json;
using NAudio.CoreAudioApi;

namespace MicDrop;

// Combo item wrapping a capture endpoint.
internal sealed class DevItem
{
    public required MMDevice Device { get; init; }
    public required string Id { get; init; }
    public required string Name { get; init; }
    public override string ToString() => Name;
}

internal sealed class Settings
{
    public string? PrimaryId { get; set; }
    public string? SecondaryId { get; set; }
    public double PrimaryStrong { get; set; } = -38;
    public double SecondaryGate { get; set; } = -50;
    public int Sustain { get; set; } = 1000;
}

public sealed class MainForm : Form
{
    private readonly ComboBox _cmbPrimary = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 360 };
    private readonly ComboBox _cmbSecondary = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 360 };
    private readonly NumericUpDown _numPrimaryStrong = Num(-38);
    private readonly NumericUpDown _numSecondaryGate = Num(-50);
    private readonly NumericUpDown _numSustain = new() { Minimum = 200, Maximum = 5000, Increment = 100, Value = 1000, Width = 80 };
    private readonly ProgressBar _barPrimary = Bar();
    private readonly ProgressBar _barSecondary = Bar();
    private readonly Label _lblPrimaryDb = new() { Text = "-100 dB", Width = 70 };
    private readonly Label _lblSecondaryDb = new() { Text = "-100 dB", Width = 70 };
    private readonly Label _lblActive = new() { Text = "active: —", AutoSize = true, Font = new Font("Segoe UI", 11, FontStyle.Bold) };
    private readonly Label _lblTalk = new() { Text = "talk: —", AutoSize = true };
    private readonly Button _btnStart = new() { Text = "Start", Width = 100, Height = 34 };
    private readonly Button _btnCalib = new() { Text = "Calibrate", Width = 100, Height = 34 };
    private readonly Button _btnRefresh = new() { Text = "Refresh", Width = 80 };
    private static readonly Icon AppIcon = LoadAppIcon();
    private readonly NotifyIcon _tray = new() { Icon = AppIcon, Text = "MicDrop", Visible = true };

    private AudioEngine? _engine;
    private static readonly string SettingsPath =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MicDrop", "settings.json");

    private static Icon LoadAppIcon()
    {
        try
        {
            using var s = typeof(MainForm).Assembly.GetManifestResourceStream("MicDrop.micdrop.ico");
            if (s != null) return new Icon(s);
        }
        catch { }
        return SystemIcons.Application;
    }

    public MainForm()
    {
        Text = "MicDrop — auto mic switcher";
        Icon = AppIcon;
        Width = 560; Height = 470; StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedSingle; MaximizeBox = false;
        BuildLayout();
        LoadDevices();
        LoadSettings();

        _btnStart.Click += (_, _) => Toggle();
        _btnCalib.Click += async (_, _) => await Calibrate();
        _btnRefresh.Click += (_, _) => LoadDevices();
        _tray.DoubleClick += (_, _) => { Show(); WindowState = FormWindowState.Normal; };
        Resize += (_, _) => { if (WindowState == FormWindowState.Minimized) Hide(); };
        FormClosing += (_, _) => { SaveSettings(); _engine?.Dispose(); _tray.Visible = false; };

        var menu = new ContextMenuStrip();
        menu.Items.Add("Show", null, (_, _) => { Show(); WindowState = FormWindowState.Normal; });
        menu.Items.Add("Exit", null, (_, _) => Application.Exit());
        _tray.ContextMenuStrip = menu;

        // Resume monitoring automatically when both mics are remembered, so the
        // app just works on launch/login without a manual click.
        Shown += (_, _) =>
        {
            if (_engine == null &&
                _cmbPrimary.SelectedItem is DevItem p && _cmbSecondary.SelectedItem is DevItem s &&
                p.Id != s.Id)
                Toggle();
        };
    }

    private static NumericUpDown Num(int val) => new() { Minimum = -100, Maximum = 0, Value = val, Width = 80 };
    private static ProgressBar Bar() => new() { Minimum = 0, Maximum = 100, Width = 300, Height = 18 };

    private void BuildLayout()
    {
        int x = 16, y = 14, lblW = 150;
        void L(string t, int yy) => Controls.Add(new Label { Text = t, Left = x, Top = yy + 3, Width = lblW });

        L("Desk mic (primary):", y); _cmbPrimary.Left = x + lblW; _cmbPrimary.Top = y; Controls.Add(_cmbPrimary); y += 34;
        L("Worn mic (secondary):", y); _cmbSecondary.Left = x + lblW; _cmbSecondary.Top = y; Controls.Add(_cmbSecondary); y += 30;
        _btnRefresh.Left = x + lblW; _btnRefresh.Top = y; Controls.Add(_btnRefresh); y += 40;

        L("Primary strong (>):", y); _numPrimaryStrong.Left = x + lblW; _numPrimaryStrong.Top = y; Controls.Add(_numPrimaryStrong); y += 30;
        L("Secondary gate (>):", y); _numSecondaryGate.Left = x + lblW; _numSecondaryGate.Top = y; Controls.Add(_numSecondaryGate); y += 30;
        L("Sustain (ms):", y); _numSustain.Left = x + lblW; _numSustain.Top = y; Controls.Add(_numSustain); y += 40;

        L("Primary level:", y); _barPrimary.Left = x + lblW; _barPrimary.Top = y; Controls.Add(_barPrimary);
        _lblPrimaryDb.Left = x + lblW + 310; _lblPrimaryDb.Top = y; Controls.Add(_lblPrimaryDb); y += 26;
        L("Secondary level:", y); _barSecondary.Left = x + lblW; _barSecondary.Top = y; Controls.Add(_barSecondary);
        _lblSecondaryDb.Left = x + lblW + 310; _lblSecondaryDb.Top = y; Controls.Add(_lblSecondaryDb); y += 36;

        _lblActive.Left = x; _lblActive.Top = y; Controls.Add(_lblActive);
        _lblTalk.Left = x + 240; _lblTalk.Top = y + 3; Controls.Add(_lblTalk); y += 34;

        _btnStart.Left = x; _btnStart.Top = y; Controls.Add(_btnStart);
        _btnCalib.Left = x + 120; _btnCalib.Top = y; _btnCalib.Enabled = false; Controls.Add(_btnCalib);
    }

    private void LoadDevices()
    {
        string? prevP = (_cmbPrimary.SelectedItem as DevItem)?.Id;
        string? prevS = (_cmbSecondary.SelectedItem as DevItem)?.Id;
        _cmbPrimary.Items.Clear(); _cmbSecondary.Items.Clear();
        var en = new MMDeviceEnumerator();
        foreach (var d in en.EnumerateAudioEndPoints(DataFlow.Capture, DeviceState.Active))
        {
            var item = new DevItem { Device = d, Id = d.ID, Name = d.FriendlyName };
            _cmbPrimary.Items.Add(item); _cmbSecondary.Items.Add(item);
        }
        SelectById(_cmbPrimary, prevP);
        SelectById(_cmbSecondary, prevS);
    }

    private static void SelectById(ComboBox cb, string? id)
    {
        if (id == null) return;
        for (int i = 0; i < cb.Items.Count; i++)
            if (cb.Items[i] is DevItem di && di.Id == id) { cb.SelectedIndex = i; return; }
    }

    private Thresholds CurrentThresholds() => new()
    {
        PrimaryStrong = (double)_numPrimaryStrong.Value,
        SecondaryGate = (double)_numSecondaryGate.Value,
        SustainMs = (int)_numSustain.Value,
    };

    private void Toggle()
    {
        if (_engine != null) { Stop(); return; }

        if (_cmbPrimary.SelectedItem is not DevItem p || _cmbSecondary.SelectedItem is not DevItem s)
        { MessageBox.Show("Pick both mics first."); return; }
        if (p.Id == s.Id) { MessageBox.Show("Primary and secondary must differ."); return; }

        try
        {
            _engine = new AudioEngine(p.Id, p.Name, s.Id, s.Name, CurrentThresholds());
            _engine.Levels += OnLevels;
            _engine.Switched += OnSwitched;
            _engine.Error += OnError;
            _engine.Start();
        }
        catch (Exception ex) { MessageBox.Show("Start failed: " + ex.Message); _engine = null; return; }

        _btnStart.Text = "Stop"; _btnCalib.Enabled = true;
        _cmbPrimary.Enabled = _cmbSecondary.Enabled = _btnRefresh.Enabled = false;
    }

    private void Stop()
    {
        _engine?.Dispose(); _engine = null;
        _btnStart.Text = "Start"; _btnCalib.Enabled = false;
        _cmbPrimary.Enabled = _cmbSecondary.Enabled = _btnRefresh.Enabled = true;
        _lblActive.Text = "active: —"; _lblTalk.Text = "talk: —";
    }

    private void OnLevels(double p, double s, bool primaryStrong, Role active)
    {
        if (IsDisposed) return;
        BeginInvoke(() =>
        {
            _barPrimary.Value = DbToPct(p); _barSecondary.Value = DbToPct(s);
            _lblPrimaryDb.Text = $"{p:0.0} dB"; _lblSecondaryDb.Text = $"{s:0.0} dB";
            _lblTalk.Text = primaryStrong ? "primary: STRONG" : "primary: weak";
            _lblActive.Text = "active: " + (active == Role.Primary ? "PRIMARY (desk)" : "SECONDARY (worn)");
        });
    }

    private void OnSwitched(Role r)
    {
        if (IsDisposed) return;
        BeginInvoke(() => _tray.Text = "MicDrop — " + (r == Role.Primary ? "primary" : "secondary"));
    }

    private void OnError(string msg)
    {
        if (IsDisposed) return;
        BeginInvoke(() => _lblActive.Text = "⚠ " + msg);
    }

    private static int DbToPct(double db) => Math.Clamp((int)((db + 80) / 80 * 100), 0, 100);

    private async Task Calibrate()
    {
        if (_engine == null) return;
        _btnCalib.Enabled = false;
        try
        {
            MessageBox.Show("PHASE 1: use the PRIMARY source as normal (talk at desk) for ~8s after you click OK.",
                "Calibrate", MessageBoxButtons.OK);
            var (strongP, _) = await _engine.SampleBoth(8000);

            MessageBox.Show("PHASE 2: stop the primary (walk away / go quiet) but keep the SECONDARY active for ~10s after OK.",
                "Calibrate", MessageBoxButtons.OK);
            var (weakP, sigS) = await _engine.SampleBoth(10000);

            double pGap = strongP - weakP;
            // primary-strong gate sits between strong and weak primary levels
            _numPrimaryStrong.Value = Clamp((strongP + weakP) / 2);
            // secondary gate a margin below its active level
            _numSecondaryGate.Value = Clamp(sigS - 8);

            var warn = pGap < 6 ? $"\n\nWARNING: primary strong/weak gap only {pGap:0.0} dB — weak. Raise primary gain/noise-gate." : "";
            MessageBox.Show($"primary strong = {strongP:0.0}\nprimary weak = {weakP:0.0}\n" +
                            $"secondary active = {sigS:0.0}\n\nThresholds set.{warn}", "Calibrate result");
            // apply new thresholds live
            Stop(); Toggle();
        }
        catch (Exception ex) { MessageBox.Show("Calibrate failed: " + ex.Message); }
        finally { if (_engine != null) _btnCalib.Enabled = true; }
    }

    private static decimal Clamp(double v) => (decimal)Math.Clamp(v, -100, 0);

    private void LoadSettings()
    {
        try
        {
            if (!File.Exists(SettingsPath)) return;
            var s = JsonSerializer.Deserialize<Settings>(File.ReadAllText(SettingsPath));
            if (s == null) return;
            SelectById(_cmbPrimary, s.PrimaryId);
            SelectById(_cmbSecondary, s.SecondaryId);
            _numPrimaryStrong.Value = Clamp(s.PrimaryStrong);
            _numSecondaryGate.Value = Clamp(s.SecondaryGate);
            _numSustain.Value = Math.Clamp(s.Sustain, 200, 5000);
        }
        catch { }
    }

    private void SaveSettings()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
            var s = new Settings
            {
                PrimaryId = (_cmbPrimary.SelectedItem as DevItem)?.Id,
                SecondaryId = (_cmbSecondary.SelectedItem as DevItem)?.Id,
                PrimaryStrong = (double)_numPrimaryStrong.Value,
                SecondaryGate = (double)_numSecondaryGate.Value,
                Sustain = (int)_numSustain.Value,
            };
            File.WriteAllText(SettingsPath, JsonSerializer.Serialize(s, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { }
    }
}
