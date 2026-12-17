using UnityEngine;

/// Authored pixel frames shared by every pooled instance of an effect.
public sealed class PixelEffectClip : ScriptableObject
{
    public string key;
    public Sprite[] frames;
    public float framesPerSecond = 20f;
    public bool loop;

    public float Duration => frames == null ? 0f : frames.Length / Mathf.Max(1f, framesPerSecond);
}
