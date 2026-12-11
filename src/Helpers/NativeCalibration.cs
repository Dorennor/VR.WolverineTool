using ControllerAPIs;

using WolverineTool.Models.Calibration;

namespace WolverineTool.Helpers
{
    /// <summary>Converts calibration records to and from Razer's native structs.</summary>
    public static class NativeCalibration
    {
        public static StickCal ToStickCal(sCalDataJS data)
        {
            return new StickCal(
                AdcBytes.Word(data.xMinH, data.xMinL),
                AdcBytes.Word(data.xMidH, data.xMidL),
                AdcBytes.Word(data.xMaxH, data.xMaxL),
                AdcBytes.Word(data.yMinH, data.yMinL),
                AdcBytes.Word(data.yMidH, data.yMidL),
                AdcBytes.Word(data.yMaxH, data.yMaxL));
        }

        public static sCalDataJS ToNative(StickCal cal)
        {
            return new sCalDataJS
            {
                xMinH = AdcBytes.High(cal.XMin),
                xMinL = AdcBytes.Low(cal.XMin),
                xMidH = AdcBytes.High(cal.XMid),
                xMidL = AdcBytes.Low(cal.XMid),
                xMaxH = AdcBytes.High(cal.XMax),
                xMaxL = AdcBytes.Low(cal.XMax),
                yMinH = AdcBytes.High(cal.YMin),
                yMinL = AdcBytes.Low(cal.YMin),
                yMidH = AdcBytes.High(cal.YMid),
                yMidL = AdcBytes.Low(cal.YMid),
                yMaxH = AdcBytes.High(cal.YMax),
                yMaxL = AdcBytes.Low(cal.YMax),
            };
        }

        public static TriggerCal ToTriggerCal(sCalDataTR data)
        {
            return new TriggerCal(AdcBytes.Word(data.MinH, data.MinL), AdcBytes.Word(data.MaxH, data.MaxL));
        }

        public static sCalDataTR ToNative(TriggerCal cal)
        {
            return new sCalDataTR
            {
                MinH = AdcBytes.High(cal.Min),
                MinL = AdcBytes.Low(cal.Min),
                MaxH = AdcBytes.High(cal.Max),
                MaxL = AdcBytes.Low(cal.Max),
            };
        }

        public static AdcSample? ToSample(HaileyADCInfo? info)
        {
            if (info == null)
                return null;

            var data = info.ADCData;
            var sample = new AdcSample(
                AdcBytes.Word(data.LeftX_H, data.LeftX_L),
                AdcBytes.Word(data.LeftY_H, data.LeftY_L),
                AdcBytes.Word(data.RightX_H, data.RightX_L),
                AdcBytes.Word(data.RightY_H, data.RightY_L),
                AdcBytes.Word(data.LeftTrigger_H, data.LeftTrigger_L),
                AdcBytes.Word(data.RightTrigger_H, data.RightTrigger_L));

            // All zeros = a failed read (it intermittently happens), never a real position.
            if (sample is { LX: 0, LY: 0, RX: 0, RY: 0, LT: 0, RT: 0 })
                return null;

            return sample;
        }
    }
}