using System;
using System.Reflection;
using Game.Simulation; // for TimeSystem.kTicksPerDay
using Unity.Mathematics;

static class Time2WorkInterop
{
    // Cache accessors, not the clock value: RT can initialize after RPF and
    // refresh its day length when a city is loaded.
    static bool _enabled;
    static bool _resolve = true;
    static FieldInfo _factorField;
    static FieldInfo _ticksField;

    static Time2WorkInterop()
    {
        AppDomain.CurrentDomain.AssemblyLoad += (_, args) =>
        {
            if (args.LoadedAssembly.GetName().Name == "Time2Work") _resolve = true;
        };
    }

    public static void Configure(bool enabled)
    {
        _enabled = enabled;
        InvalidateCache();
    }

    public static float GetFactor()
    {
        if (!_enabled) return 1f;
        try
        {
            if (_resolve)
            {
                _resolve = false;
                _factorField = null;
                _ticksField = null;
                foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
                {
                    var type = assembly.GetType("Time2Work.Time2WorkTimeSystem", false);
                    if (type == null) continue;
                    _factorField = type.GetField("timeReductionFactor", BindingFlags.Public | BindingFlags.Static);
                    _ticksField = type.GetField("kTicksPerDay", BindingFlags.Public | BindingFlags.Static);
                    break;
                }
            }
            if (_factorField?.FieldType == typeof(float))
            {
                float factor = (float)_factorField.GetValue(null);
                if (math.isfinite(factor) && factor > 0f) return factor;
            }
            if (_ticksField?.FieldType == typeof(int))
            {
                int ticks = (int)_ticksField.GetValue(null);
                if (ticks > 0) return (float)ticks / TimeSystem.kTicksPerDay;
            }
        }
        catch { /* ignore */ }
        return 1f;
    }

    public static void InvalidateCache() => _resolve = true;
}
