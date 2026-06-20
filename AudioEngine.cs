using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace MicDrop;

public enum Role { Primary, Secondary }

public class Thresholds
{
    public double PrimaryStrong { get; set; } = -38.0; // primary above this => use primary (always wins)
    public double SecondaryGate { get; set; } = -50.0; // else secondary above this => fall back to secondary
    public int SustainMs { get; set; } = 1000;
}

// Meters one capture endpoint, exposing a smoothed RMS level in dBFS.
internal sealed class MicMeter : IDisposable
{
    private readonly WasapiCapture _cap;
    private double _db = -100;
    public double Db => Volatile.Read(ref _db);

    public MicMeter(MMDevice dev)
    {
        _cap = new WasapiCapture(dev) { ShareMode = AudioClientShareMode.Shared };
        _cap.DataAvailable += OnData;
        _cap.StartRecording();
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
        try { _cap.StopRecording(); } catch { }
        _cap.Dispose();
    }
}

public sealed class AudioEngine : IDisposable
{
    private readonly MMDevice _primaryDev, _secondaryDev;
    private readonly Thresholds _thr;
    private MicMeter? _pm, _sm;
    private System.Threading.Timer? _timer;
    private Role _state = Role.Primary;
    private Role _cand = Role.Primary;
    private long _candSinceTicks;

    public event Action<double, double, bool, Role>? Levels; // primaryDb, secondaryDb, primaryStrong, active
    public event Action<Role>? Switched;
    public event Action<string>? Error;

    public AudioEngine(MMDevice primary, MMDevice secondary, Thresholds thr)
    {
        _primaryDev = primary; _secondaryDev = secondary; _thr = thr;
    }

    public void Start()
    {
        _pm = new MicMeter(_primaryDev);
        _sm = new MicMeter(_secondaryDev);
        Apply(_state);
        _timer = new System.Threading.Timer(_ => Tick(), null, 200, 200);
    }

    private void Tick()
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
                _state = want; Apply(_state); Switched?.Invoke(_state);
            }
        }
        else { _cand = _state; }

        Levels?.Invoke(p, s, primaryStrong, _state);
    }

    private void Apply(Role r)
    {
        var dev = r == Role.Primary ? _primaryDev : _secondaryDev;
        try { DefaultDevice.Set(dev.ID); }
        catch (Exception ex) { Error?.Invoke($"switch to {r} failed: {ex.Message}"); }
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
        _timer?.Dispose();
        _pm?.Dispose(); _sm?.Dispose();
    }
}
