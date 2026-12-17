using System;
using UnityEngine;

[Serializable]
public class AbilityProfile
{
    public string key;
    public float preparation, recovery, travel;
    public string[] clips;
    public float[] durations;
}

[Serializable]
public class AbilityProfileCatalog
{
    public int version;
    public AbilityProfile[] profiles;
}

public static class AbilityProfiles
{
    static AbilityProfileCatalog catalog;
    public static AbilityProfile Find(string key)
    {
        if (catalog == null)
        {
            var data = Resources.Load<TextAsset>("Combat/ability_profiles");
            if (data == null) return null;
            catalog = JsonUtility.FromJson<AbilityProfileCatalog>(data.text);
        }
        foreach (var profile in catalog.profiles)
            if (profile.key == key) return profile;
        return null;
    }
}
