using ControllerAPIs;

namespace WolverineTool.Device;

/// <summary>Stick calibration in raw ADC counts (0..4096, center ≈ 2048 on the Wolverine V3 Pro).</summary>
public sealed record StickCal(int XMin, int XMid, int XMax, int YMin, int YMid, int YMax)
{
    public bool IsPlausible =>
        XMin is > 0 and < 4096 && XMax is > 0 and <= 4096 && YMin is > 0 and < 4096 && YMax is > 0 and <= 4096 &&
        XMin < XMid && XMid < XMax && YMin < YMid && YMid < YMax;

    public override string ToString() => $"X {XMin}/{XMid}/{XMax}  Y {YMin}/{YMid}/{YMax}";

    internal static StickCal From(sCalDataJS d) => new(
        W(d.xMinH, d.xMinL), W(d.xMidH, d.xMidL), W(d.xMaxH, d.xMaxL),
        W(d.yMinH, d.yMinL), W(d.yMidH, d.yMidL), W(d.yMaxH, d.yMaxL));

    internal sCalDataJS ToNative() => new()
    {
        xMinH = H(XMin), xMinL = L(XMin), xMidH = H(XMid), xMidL = L(XMid), xMaxH = H(XMax), xMaxL = L(XMax),
        yMinH = H(YMin), yMinL = L(YMin), yMidH = H(YMid), yMidL = L(YMid), yMaxH = H(YMax), yMaxL = L(YMax),
    };

    internal static int W(byte h, byte l) => (h << 8) | l;
    internal static byte H(int v) => (byte)((v >> 8) & 0xFF);
    internal static byte L(int v) => (byte)(v & 0xFF);
}

/// <summary>
/// Trigger calibration in raw ADC counts. Razer's semantics: Min = value fully pressed and held,
/// Max = value released and settled (which end is numerically lower varies per unit).
/// </summary>
public sealed record TriggerCal(int Min, int Max)
{
    public bool IsPlausible => Min is > 0 and < 4096 && Max is > 0 and < 4096 && Math.Abs(Max - Min) > 300;
    public override string ToString() => $"pressed {Min} / released {Max}";

    internal static TriggerCal From(sCalDataTR d) => new(StickCal.W(d.MinH, d.MinL), StickCal.W(d.MaxH, d.MaxL));
    internal sCalDataTR ToNative() => new() { MinH = StickCal.H(Min), MinL = StickCal.L(Min), MaxH = StickCal.H(Max), MaxL = StickCal.L(Max) };
}

/// <remarks>
/// Trigger calibration is NOT readable on the Wolverine V3 Pro: GetTriggerCalibrationData(1|2)
/// returns the first 4 bytes of the matching STICK's data (LT = left stick xMid/xMin, RT = right
/// stick xMid/xMin). Razer's app only calibrates triggers on the Silver family; for the V3 Pro it
/// calibrates sticks only. So Wolverine Tool never writes or restores trigger calibration.
/// </remarks>
public sealed record CalibrationSet(StickCal? LeftStick, StickCal? RightStick, TriggerCal? LeftTrigger, TriggerCal? RightTrigger)
{
    public bool SticksPlausible => LeftStick?.IsPlausible == true && RightStick?.IsPlausible == true;
}

/// <summary>One raw sample of all analog inputs.</summary>
public sealed record AdcSample(int LX, int LY, int RX, int RY, int LT, int RT);

/// <summary>What games see (Windows.Gaming.Input reading): buttons, sticks −1..1, triggers 0..1.</summary>
public sealed record InputState(Windows.Gaming.Input.GamepadButtons Buttons,
    double LX, double LY, double RX, double RY, double LT, double RT);

public sealed partial class WolverineDevice
{
    public const int AdcMax = 4096;
    public const int AdcCenter = 2048;

    public Task<CalibrationSet> ReadCalibrationAsync() => Run(() =>
    {
        StickCal? Stick(byte id) { var d = SafeCall(() => _c.GetJoystickCalibrationData(id), null, $"GetJoystickCalibrationData({id})"); return d == null ? null : StickCal.From(d.CalDataJS); }
        TriggerCal? Trig(byte id) { var d = SafeCall(() => _c.GetTriggerCalibrationData(id), null, $"GetTriggerCalibrationData({id})"); return d == null ? null : TriggerCal.From(d.CalDataTR); }
        return new CalibrationSet(Stick(1), Stick(2), Trig(1), Trig(2));
    });

    /// <summary>Write one stick's calibration and verify by reading it back.</summary>
    public Task<bool> WriteStickCalibrationAsync(int joystick, StickCal cal) => Run(() =>
    {
        var data = new HaileyJoystickCalibrationData { CalDataJS = cal.ToNative() };
        var ok = Do($"SetJoystickCalibrationData({joystick})", () => _c.SetJoystickCalibrationData((byte)joystick, data));
        Thread.Sleep(150);
        var back = SafeCall(() => _c.GetJoystickCalibrationData((byte)joystick), null, "GetJoystickCalibrationData");
        var readBack = back == null ? null : StickCal.From(back.CalDataJS);
        _log($"stick {joystick} calibration write {cal} -> {ok}; read back {readBack}");
        return ok && readBack == cal;
    });

    public Task<bool> WriteTriggerCalibrationAsync(int trigger, TriggerCal cal) => Run(() =>
    {
        var data = new HaileyTriggerCalibrationData { CalDataTR = cal.ToNative() };
        var ok = Do($"SetTriggerCalibrationData({trigger})", () => _c.SetTriggerCalibrationData((byte)trigger, data));
        Thread.Sleep(150);
        var back = SafeCall(() => _c.GetTriggerCalibrationData((byte)trigger), null, "GetTriggerCalibrationData");
        var readBack = back == null ? null : TriggerCal.From(back.CalDataTR);
        _log($"trigger {trigger} calibration write {cal} -> {ok}; read back {readBack}");
        return ok && readBack == cal;
    });

    /// <summary>Raw analog values (sticks/triggers). Null when the read failed (it intermittently does).</summary>
    public Task<AdcSample?> ReadAdcAsync() => Run<AdcSample?>(() =>
    {
        HaileyADCInfo? info;
        try { info = _c.GetADCInfo(); } catch { return null; }
        if (info == null) return null;
        var a = info.ADCData;
        static int W(byte h, byte l) => (h << 8) | l;
        var s = new AdcSample(W(a.LeftX_H, a.LeftX_L), W(a.LeftY_H, a.LeftY_L), W(a.RightX_H, a.RightX_L),
                              W(a.RightY_H, a.RightY_L), W(a.LeftTrigger_H, a.LeftTrigger_L), W(a.RightTrigger_H, a.RightTrigger_L));
        return s is { LX: 0, LY: 0, RX: 0, RY: 0, LT: 0, RT: 0 } ? null : s;
    });

    public Task<InputState?> ReadInputAsync() => Run<InputState?>(() =>
    {
        try
        {
            var r = _c.GetCurrentReading();
            return new InputState(r.Buttons, r.LeftThumbstickX, r.LeftThumbstickY, r.RightThumbstickX, r.RightThumbstickY, r.LeftTrigger, r.RightTrigger);
        }
        catch { return null; }
    });

    /// <summary>Short rumble on all motors (mask 15), like Razer's app does for feedback.</summary>
    public Task<bool> VibrateAsync(int level, uint milliseconds = 500) =>
        Run(() => Do("Vibrate", () => _c.Vibrate(15, level, milliseconds)));
}
