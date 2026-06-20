using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace MicDrop;

// Tiny append-only logger -> %AppData%\MicDrop\log.txt
internal static class Log
{
    private static readonly object _gate = new();
    public static readonly string Path = System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MicDrop", "log.txt");

    public static void Write(string msg)
    {
        try
        {
            lock (_gate)
            {
                System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!);
                System.IO.File.AppendAllText(Path, $"{DateTime.Now:HH:mm:ss.fff}  {msg}{Environment.NewLine}");
            }
        }
        catch { }
    }
}

public enum Role { Primary, Secondary }

public class Thresholds
{
    public double PrimaryStrong { get; set; } = -38.0; // primary above this => use primary (always wins)
    public double SecondaryGate { get; set; } = -50.0; // else secondary above this => fall back to secondary
    public int SustainMs { get; set; } = 1000;
}

// Meters one capture endpoint, exposing a smoothed RMS level in dBFS.
//
// Keeps the endpoint permanently "hot": holding an active capture stream stops
// the device (especially a wireless headset mic) from powering its radio down,
// so when it later becomes the default the consuming app gets audio immediately
// instead of paying a multi-second cold-start. Wireless captures can drop
// (RecordingStopped) on a radio glitch, so we auto-restart and keep it warm.
internal sealed class MicMeter : IDisposable
{
    private readonly MMDevice _dev;
    private readonly string _name;
    private WasapiCapture _cap;
    private volatile bool _disposed;
    private double _db = -100;
    public double Db => Volatile.Read(ref _db);

    public MicMeter(MMDevice dev)
    {
        _dev = dev;
        _name = SafeName(dev);
        _cap = NewCapture();
        _cap.StartRecording();
    }

    private static string SafeName(MMDevice d) { try { return d.FriendlyName; } catch { return "?"; } }

    private WasapiCapture NewCapture()
    {
        var cap = new WasapiCapture(_dev) { ShareMode = AudioClientShareMode.Shared };
        cap.DataAvailable += OnData;
        cap.RecordingStopped += OnStopped;
        return cap;
    }

    private void OnStopped(object? s, StoppedEventArgs e)
    {
        if (_disposed) return;
        Log.Write($"METER '{_name}' stopped ({e.Exception?.Message ?? "no error"}) — restarting");
        // Restart on a background thread so we don't block the capture's callback.
        Task.Run(async () =>
        {
            for (int attempt = 0; attempt < 100 && !_disposed; attempt++)
            {
                try
                {
                    await Task.Delay(300);
                    if (_disposed) return;
                    try { _cap.DataAvailable -= OnData; _cap.RecordingStopped -= OnStopped; _cap.Dispose(); } catch { }
                    _cap = NewCapture();
                    _cap.StartRecording();
                    Log.Write($"METER '{_name}' restarted (attempt {attempt + 1})");
                    return;
                }
                catch (Exception ex)
                {
                    Log.Write($"METER '{_name}' restart attempt {attempt + 1} failed: {ex.Message}");
                }
            }
        });
    }

    private void OnData(object? s, WaveInEventArgs e)
    {
        var fmt = _cap.WaveFormat;
        double sum = 0; int n = 0;
        if (fmt.Encoding == WaveFormatEncoding.IeeeFloat && fmt.BitsPerSample == 32)
        {
            for (int i = 0; i + 4 <= e.BytesRecorded; i += 4)
            {
                float v = BitConverter.ToSingle(e.Buffer, i);
                sum += (double)v * v; n++;
            }
        }
        else if (fmt.BitsPerSample == 16)
        {
            for (int i = 0; i + 2 <= e.BytesRecorded; i += 2)
            {
                short v = BitConverter.ToInt16(e.Buffer, i);
                double f = v / 32768.0; sum += f * f; n++;
            }
        }
        else return;

        if (n == 0) return;
        double rms = Math.Sqrt(sum / n);
        double db = 20.0 * Math.Log10(rms + 1e-9);
        if (db < -100) db = -100;
        // EMA smoothing in dB domain
        double prev = Volatile.Read(ref _db);
        Volatile.Write(ref _db, prev + 0.5 * (db - prev));
    }

    public void Dispose()
    {
        _disposed = true;
        try { _cap.DataAvailable -= OnData; _cap.RecordingStopped -= OnStopped; } catch { }
        try { _cap.StopRecording(); } catch { }
        try { _cap.Dispose(); } catch { }
    }
}

public sealed class AudioEngine : IDisposable
{
    // Devices are referenced by ID + name; the actual COM objects are created on
    // the engine's own STA thread (see Run) so every COM call lives in a single
    // apartment. Creating COM on the UI thread and calling it from a threadpool
    // (MTA) thread throws InvalidCastException — that was the switch bug.
    private readonly string _primaryId, _secondaryId, _primaryName, _secondaryName;
    private readonly Thresholds _thr;

    private Thread? _worker;
    private volatile bool _running;
    private MMDeviceEnumerator? _enum;
    private MicMeter? _pm, _sm;
    private MMDevice? _pdev, _sdev;

    private Role _state = Role.Primary;
    private Role _cand = Role.Primary;
    private long _candSinceTicks;
    private Role? _applied;   // last role we logged, to avoid log spam
    private bool _lastOk;

    public event Action<double, double, bool, Role>? Levels; // primaryDb, secondaryDb, primaryStrong, active
    public event Action<Role>? Switched;
    public event Action<string>? Error;

    public AudioEngine(string primaryId, string primaryName, string secondaryId, string secondaryName, Thresholds thr)
    {
        _primaryId = primaryId; _primaryName = primaryName;
        _secondaryId = secondaryId; _secondaryName = secondaryName;
        _thr = thr;
    }

    public void Start()
    {
        _running = true;
        _worker = new Thread(Run) { IsBackground = true, Name = "MicDrop-Engine" };
        _worker.SetApartmentState(ApartmentState.STA); // COM home for the whole engine
        _worker.Start();
    }

    private void Run()
    {
        try
        {
            _enum = new MMDeviceEnumerator();
            _pdev = _enum.GetDevice(_primaryId);
            _sdev = _enum.GetDevice(_secondaryId);
            _pm = new MicMeter(_pdev);
            _sm = new MicMeter(_sdev);
            Log.Write($"START primary='{_primaryName}' secondary='{_secondaryName}' " +
                      $"thr(strong>{_thr.PrimaryStrong} gate>{_thr.SecondaryGate} sustain={_thr.SustainMs})");
            EnsureDefault(_state, force: true);

            while (_running)
            {
                Tick();
                Thread.Sleep(200);
            }
        }
        catch (Exception ex)
        {
            Log.Write($"ENGINE FATAL {ex.GetType().Name}: {ex}");
            try { Error?.Invoke("engine stopped: " + ex.Message); } catch { }
        }
        finally
        {
            try { _pm?.Dispose(); } catch { }
            try { _sm?.Dispose(); } catch { }
            try { _enum?.Dispose(); } catch { }
        }
    }

    private void Tick()
    {
        try
        {
            if (_pm == null || _sm == null) return;
            double p = _pm.Db, s = _sm.Db;
            bool primaryStrong = p > _thr.PrimaryStrong;

            // Primary wins whenever it has a strong signal; otherwise fall back to
            // secondary if it has signal; otherwise hold the current device.
            Role want = _state;
            if (primaryStrong) want = Role.Primary;
            else if (s > _thr.SecondaryGate) want = Role.Secondary;

            if (want != _state)
            {
                if (_cand != want) { _cand = want; _candSinceTicks = Environment.TickCount64; }
                else if (Environment.TickCount64 - _candSinceTicks >= _thr.SustainMs)
                {
                    _state = want; Switched?.Invoke(_state);
                }
            }
            else { _cand = _state; }

            // Self-heal: every tick make sure Windows' default actually matches the
            // device we want. If anything (Wave Link, G HUB, the user) flipped it,
            // we re-assert it. This is what makes the switch "stick".
            EnsureDefault(_state, force: false);

            Levels?.Invoke(p, s, primaryStrong, _state);
        }
        catch (Exception ex)
        {
            Log.Write($"TICK EXCEPTION {ex.GetType().Name}: {ex.Message}");
            try { Error?.Invoke("tick error: " + ex.Message); } catch { }
        }
    }

    private string? CurrentDefaultId()
    {
        try { return _enum!.GetDefaultAudioEndpoint(DataFlow.Capture, NAudio.CoreAudioApi.Role.Console).ID; }
        catch { return null; }
    }

    // Watchdog: keep the Windows default on the device we want, but only TOUCH it
    // when it has actually drifted. Re-setting the default forces every consuming
    // app to re-open its capture stream (the ~1s audio drop), so we must NOT set it
    // when it is already correct. When something (Wave Link, G HUB, the user) flips
    // it, we correct it within one 200ms tick — otherwise we leave it completely
    // alone, so a real switch costs exactly one stream re-init and nothing more.
    private void EnsureDefault(Role r, bool force)
    {
        string id = r == Role.Primary ? _primaryId : _secondaryId;
        string name = r == Role.Primary ? _primaryName : _secondaryName;

        if (!force && string.Equals(CurrentDefaultId(), id, StringComparison.OrdinalIgnoreCase))
        {
            _applied = r; _lastOk = true;
            return; // already correct — do not disturb the audio stream
        }

        try
        {
            DefaultDevice.Set(id);
            bool ok = string.Equals(CurrentDefaultId(), id, StringComparison.OrdinalIgnoreCase);
            if (force || _applied != r || ok != _lastOk)
            {
                Log.Write($"SET -> {r} '{name}'  result={(ok ? "OK" : "REVERTED")}");
                if (!ok) Error?.Invoke($"set {r} but Windows default did not stick (something is overriding it)");
            }
            _applied = r; _lastOk = ok;
        }
        catch (Exception ex)
        {
            if (_applied != r) Log.Write($"SET -> {r} '{name}'  EXCEPTION {ex.GetType().Name} hr=0x{ex.HResult:X8} {ex.Message}");
            _applied = r;
            Error?.Invoke($"switch to {r} failed: {ex.Message}");
        }
    }

    // Collect median dB of both meters over a window (for calibration).
    public async Task<(double primary, double secondary)> SampleBoth(int ms)
    {
        var ps = new List<double>(); var ss = new List<double>();
        int steps = Math.Max(1, ms / 100);
        for (int i = 0; i < steps; i++)
        {
            if (_pm != null) ps.Add(_pm.Db);
            if (_sm != null) ss.Add(_sm.Db);
            await Task.Delay(100);
        }
        return (Median(ps), Median(ss));
    }

    private static double Median(List<double> v)
    {
        if (v.Count == 0) return -100;
        v.Sort();
        return v[v.Count / 2];
    }

    public void Dispose()
    {
        _running = false;
        try { _worker?.Join(1000); } catch { }
    }
}
