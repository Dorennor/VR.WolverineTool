using System.Text.Json.Nodes;

using VR.WolverineTool.Models;

namespace VR.WolverineTool.Helpers
{
    /// <summary>Reads profiles saved by Razer's app (onboard-slots.json / cloud-profiles.json from razer-backup.ps1).</summary>
    public static class RazerPayload
    {
        public static Profile ToProfile(string name, JsonNode? payload, string source)
        {
            var profile = new Profile { Name = Profile.Sanitize(name), Source = source };

            if (payload == null)
            {
                profile.HookChildren();

                return profile;
            }

            var keyMapping = payload["keymapping"] as JsonObject;

            foreach (var entry in profile.Mapping)
            {
                var target = keyMapping?[entry.Button]?.GetValue<string>();

                if (string.IsNullOrEmpty(target))
                    entry.Target = Catalog.NoMapping;
                else
                    entry.Target = target;
            }

            var clutch = payload["sensitivity"]?["clutch"];
            profile.ClutchLeft = Int(clutch?["left"], 5);
            profile.ClutchRight = Int(clutch?["right"], 5);

            ReadTrigger(profile.LeftTrigger, payload["triggerSettings"]?["left"]);
            ReadTrigger(profile.RightTrigger, payload["triggerSettings"]?["right"]);

            var deadzone = payload["deadzone"];
            profile.DeadzoneLeft = Int(deadzone?["left"], 7);
            profile.DeadzoneRight = Int(deadzone?["right"], 7);
            profile.PreventDoubleDeadzone = Bool(deadzone?["preventDoubleDeadzone"], true);
            profile.Circularity = payload["circularityMode"]?.GetValue<string>() ?? "standard";
            profile.IgnoreDiagonals = Bool(payload["ignoreDiagonals"], false);
            profile.VibrationLevel = Int(payload["vibrationHaptics"], 0);
            profile.SleepMinutes = Int(payload["powersaving"]?["enterSleepAfterMinutes"], 15);

            var lighting = payload["lighting"];

            if (lighting != null)
            {
                profile.Lighting.Effect = Catalog.EffectFromRazer(lighting["current"]?.GetValue<string>() ?? "static");
                profile.Lighting.Brightness = Int(lighting["brightness"], 25);
                profile.Lighting.Speed = Int(lighting["speed"], 0);
                profile.Lighting.StaticMode = Int(lighting["static"]?["mode"], 0);
                profile.Lighting.StaticIndex = Int(lighting["static"]?["index"], 0);
            }

            profile.HookChildren();

            return profile;
        }

        private static void ReadTrigger(TriggerSettings trigger, JsonNode? node)
        {
            if (node == null)
                return;

            trigger.Mode = node["mode"]?.GetValue<string>() ?? "analog";
            trigger.RangeFrom = Int(node["rangeFrom"], 0);
            trigger.RangeTo = Int(node["rangeTo"], 100);
            trigger.ActuationPoint = Int(node["actuationPoint"], 10);
            trigger.RapidTrigger = Bool(node["rapidTrigger"], false);
        }

        private static int Int(JsonNode? node, int fallback)
        {
            if (node == null)
                return fallback;

            try
            {
                return (int)Math.Round(node.GetValue<double>());
            }
            catch (Exception)
            {
                return fallback;
            }
        }

        private static bool Bool(JsonNode? node, bool fallback)
        {
            if (node == null)
                return fallback;

            try
            {
                return node.GetValue<bool>();
            }
            catch (Exception)
            {
                return fallback;
            }
        }
    }
}