using UnityEngine;

public sealed class PixelEffectCatalog : ScriptableObject
{
    public PixelEffectClip[] clips;
    public GameObject playerPrefab;

    public PixelEffectClip Find(string key)
    {
        if (clips == null) return null;
        foreach (var clip in clips)
            if (clip != null && clip.key == key) return clip;
        return null;
    }
}
