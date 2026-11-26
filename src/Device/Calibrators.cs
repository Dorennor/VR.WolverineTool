namespace WolverineTool.Device;

/// <summary>
/// Stick calibration wizard (same method and constants as Razer's recalibration page):
///  1. four times: push the stick to the edge and let it spring back — each return to center is
///     captured once the stick is still; center = average; every capture must be within 3 % of it;
///  2. three full rotations along the edge (all 8 sectors per rotation) tracking min/max;
///  3. boundaries are pulled inwards by 12 % of each half-range (TOLERANCE = 12).
/// Feed it raw ADC samples; it never touches the controller itself.
/// </summary>
public sealed class StickCalibrator
{
    private const double EdgeRatio = 0.75, CenterRatio = 0.25, RotationRadiusRatio = 0.6;
    private const int StillJitter = 24;            // counts
    private static readonly TimeSpan StillTime = TimeSpan.FromMilliseconds(350);
    private const double DeadzoneRatio = 0.03;      // capture spread allowed around the center
    private const double Tolerance = 0.12;          // boundary shrink
    public const int RequiredCenterCaptures = 4, RequiredRotations = 3;

    public enum Phase { PushToEdge, ReturnToCenter, Settling, Rotate, Done, Failed }

    public Phase State { get; private set; } = Phase.PushToEdge;
    public int CenterCaptures => _captures.Count;
    public int Rotations { get; private set; }
    public int SectorsHit => _sectors.Count;
    public StickCal? Result { get; private set; }
    public string? FailureKey { get; private set; }

    private readonly List<(double X, double Y)> _captures = new();
    private readonly List<(int X, int Y)> _settle = new();
    private DateTime _settleStart;
    private double _cx, _cy;
    private int _minX, _maxX, _minY, _maxY;
    private readonly HashSet<int> _sectors = new();

    /// <summary>
    /// The stick's real travel is much smaller than the 0..4096 ADC span (≈ ±1300 counts around
    /// ≈2000-2200 on a V3 Pro), so movement is judged against the stick's CURRENT calibration
    /// (mid/min/max read from the controller); without one a symmetric ±1200 around 2048 is used.
    /// </summary>
    private readonly double _refX, _refY, _refXNeg, _refXPos, _refYNeg, _refYPos;

    public StickCalibrator(StickCal? reference)
    {
        if (reference is { IsPlausible: true } r)
        {
            _refX = r.XMid; _refY = r.YMid;
            _refXNeg = r.XMid - r.XMin; _refXPos = r.XMax - r.XMid;
            _refYNeg = r.YMid - r.YMin; _refYPos = r.YMax - r.YMid;
        }
        else
        {
            _refX = _refY = WolverineDevice.AdcCenter;
            _refXNeg = _refXPos = _refYNeg = _refYPos = 1200;
        }
    }

    /// <summary>Position normalized to the reference calibration: 0 = center, ±1 ≈ edge.</summary>
    private (double X, double Y) Norm(int x, int y)
    {
        double nx = x >= _refX ? (x - _refX) / _refXPos : (x - _refX) / _refXNeg;
        double ny = y >= _refY ? (y - _refY) / _refYPos : (y - _refY) / _refYNeg;
        return (nx, ny);
    }

    public void Feed(int x, int y, DateTime now)
    {
        var (nx, ny) = Norm(x, y);
        switch (State)
        {
            case Phase.PushToEdge:
                if (Math.Sqrt(nx * nx + ny * ny) >= EdgeRatio) State = Phase.ReturnToCenter;
                break;

            case Phase.ReturnToCenter:
                if (Math.Abs(nx) < CenterRatio && Math.Abs(ny) < CenterRatio)
                {
                    State = Phase.Settling;
                    _settle.Clear();
                    _settleStart = now;
                    _settle.Add((x, y));
                }
                break;

            case Phase.Settling:
                if (Math.Abs(nx) >= CenterRatio || Math.Abs(ny) >= CenterRatio) { State = Phase.ReturnToCenter; break; }
                if (_settle.Count > 0 && (Math.Abs(x - _settle[0].X) > StillJitter || Math.Abs(y - _settle[0].Y) > StillJitter))
                {
                    _settle.Clear(); _settleStart = now; // still moving: restart the stillness window
                }
                _settle.Add((x, y));
                if (now - _settleStart >= StillTime && _settle.Count >= 4)
                {
                    _captures.Add((_settle.Average(s => s.X), _settle.Average(s => s.Y)));
                    if (_captures.Count < RequiredCenterCaptures) { State = Phase.PushToEdge; break; }

                    _cx = _captures.Average(c => c.X);
                    _cy = _captures.Average(c => c.Y);
                    var allowed = DeadzoneRatio * WolverineDevice.AdcCenter;
                    if (_captures.Any(c => Math.Abs(c.X - _cx) > allowed || Math.Abs(c.Y - _cy) > allowed))
                    { Fail("Cal.ErrCenterUnstable"); break; }
                    _minX = _maxX = (int)_cx; _minY = _maxY = (int)_cy;
                    State = Phase.Rotate;
                }
                break;

            case Phase.Rotate:
                _minX = Math.Min(_minX, x); _maxX = Math.Max(_maxX, x);
                _minY = Math.Min(_minY, y); _maxY = Math.Max(_maxY, y);
                if (Math.Sqrt(nx * nx + ny * ny) >= RotationRadiusRatio)
                {
                    var angle = Math.Atan2(ny, nx) * 180 / Math.PI + 180;   // 0..360
                    _sectors.Add((int)(angle / 45) % 8);
                    if (_sectors.Count == 8)
                    {
                        Rotations++;
                        _sectors.Clear();
                        if (Rotations >= RequiredRotations) Finish();
                    }
                }
                break;
        }
    }

    private void Finish()
    {
        int cx = (int)Math.Round(_cx), cy = (int)Math.Round(_cy);
        var keep = 1 - Tolerance;
        var cal = new StickCal(
            (int)Math.Floor(cx - (cx - _minX) * keep), cx, (int)Math.Floor(cx + (_maxX - cx) * keep),
            (int)Math.Floor(cy - (cy - _minY) * keep), cy, (int)Math.Floor(cy + (_maxY - cy) * keep));
        // sanity: the stick must have travelled a believable distance in every direction
        // (real travel is ≈1300 counts from center; require at least ~half of that)
        const double minTravel = 600;
        if (!cal.IsPlausible || cx - _minX < minTravel || _maxX - cx < minTravel || cy - _minY < minTravel || _maxY - cy < minTravel)
        { Fail("Cal.ErrRange"); return; }
        Result = cal;
        State = Phase.Done;
    }

    private void Fail(string key) { FailureKey = key; State = Phase.Failed; }
}

/// <summary>
/// Trigger calibration wizard (Razer's method): measure the released value, then fully press
/// and hold 2 s (Min = pressed), then release (Max = released). The range is widened outward by
/// 5 % (pressed end) and 2 % (released end) of the 2048-count nominal travel.
/// </summary>
public sealed class TriggerCalibrator
{
    private const double Travel = 2048;
    private const int StillJitter = 20;
    private static readonly TimeSpan RestTime = TimeSpan.FromMilliseconds(500);
    private static readonly TimeSpan SettleTime = TimeSpan.FromMilliseconds(250);
    public static readonly TimeSpan HoldTime = TimeSpan.FromSeconds(2);
    private const double PressStart = 0.30, HoldBackoff = 0.05, ReleaseBand = 0.11;
    private const double MinIndent = 0.05, MaxIndent = 0.02;

    public enum Phase { Rest, Press, Hold, Release, Done, Failed }

    public Phase State { get; private set; } = Phase.Rest;
    public double HoldProgress { get; private set; }
    public TriggerCal? Result { get; private set; }
    public string? FailureKey { get; private set; }

    private readonly List<int> _buf = new();
    private DateTime _t0;
    private double _rest;
    private int _extreme;
    private DateTime _extremeAt;
    private double _pressed;

    public void Feed(int v, DateTime now)
    {
        switch (State)
        {
            case Phase.Rest:
                if (_buf.Count > 0 && Math.Abs(v - _buf[0]) > StillJitter) { _buf.Clear(); _t0 = now; }
                if (_buf.Count == 0) _t0 = now;
                _buf.Add(v);
                if (now - _t0 >= RestTime && _buf.Count >= 5) { _rest = _buf.Average(); _buf.Clear(); State = Phase.Press; }
                break;

            case Phase.Press:
                if (Math.Abs(v - _rest) >= PressStart * Travel)
                {
                    _extreme = v; _extremeAt = now; State = Phase.Hold; _buf.Clear(); _t0 = now; HoldProgress = 0;
                }
                break;

            case Phase.Hold:
                bool deeper = Math.Abs(v - _rest) > Math.Abs(_extreme - _rest) + StillJitter;
                if (deeper) { _extreme = v; _extremeAt = now; _buf.Clear(); _t0 = now; HoldProgress = 0; break; }
                if (Math.Abs(v - _extreme) > HoldBackoff * Travel)
                {   // let go too early: start the hold again
                    if (Math.Abs(v - _rest) < PressStart * Travel) State = Phase.Press;
                    _buf.Clear(); _t0 = now; HoldProgress = 0; break;
                }
                if (now - _extremeAt < SettleTime) { _t0 = now; break; } // still bottoming out
                _buf.Add(v);
                HoldProgress = Math.Min(1, (now - _t0).TotalMilliseconds / HoldTime.TotalMilliseconds);
                if (now - _t0 >= HoldTime)
                {
                    _pressed = _buf.Skip(Math.Max(0, _buf.Count - 6)).Average();
                    _buf.Clear();
                    State = Phase.Release;
                }
                break;

            case Phase.Release:
                if (Math.Abs(v - _rest) > ReleaseBand * Travel) { _buf.Clear(); break; }
                if (_buf.Count > 0 && Math.Abs(v - _buf[0]) > StillJitter) _buf.Clear();
                if (_buf.Count == 0) _t0 = now;
                _buf.Add(v);
                if (now - _t0 >= RestTime && _buf.Count >= 5) Finish(_buf.Average());
                break;
        }
    }

    private void Finish(double released)
    {
        double min = _pressed, max = released;
        var outwards = min <= max ? -1 : 1;
        int Clamp(double x) => (int)Math.Clamp(Math.Round(x), 0, WolverineDevice.AdcMax);
        var cal = new TriggerCal(Clamp(min + outwards * MinIndent * Travel), Clamp(max - outwards * MaxIndent * Travel));
        if (!cal.IsPlausible) { FailureKey = "Cal.ErrRange"; State = Phase.Failed; return; }
        Result = cal;
        State = Phase.Done;
    }
}
