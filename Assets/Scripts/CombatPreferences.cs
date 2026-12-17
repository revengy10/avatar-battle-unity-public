using System.Globalization;
using UnityEngine;

public static class CombatPreferences
{
    public static float Sound = .8f;
    public static float Music = .5f;
    public static bool ReducedMotion;

    public static void Apply(string value)
    {
        var parts = value.Split('|');
        if (parts.Length != 3) return;
        if (float.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var sound)) Sound = Mathf.Clamp01(sound);
        if (float.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var music)) Music = Mathf.Clamp01(music);
        ReducedMotion = parts[2] == "1";
    }
}
