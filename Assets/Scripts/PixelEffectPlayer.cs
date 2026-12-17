using UnityEngine;

[RequireComponent(typeof(SpriteRenderer))]
public sealed class PixelEffectPlayer : MonoBehaviour
{
    public PixelEffectClip clip;
    public bool playOnEnable = true;
    SpriteRenderer visual;
    float age, duration;
    Vector3 origin, destination;
    bool travel;

    public bool Playing { get; private set; }

    void Awake() { visual = GetComponent<SpriteRenderer>(); }

    void OnEnable()
    {
        if (playOnEnable && clip != null)
            Play(clip, transform.position, 1f, transform.localScale.x, 15);
    }

    public void Play(PixelEffectClip value, Vector3 position, float direction, float scale,
        int order, Color? tint = null, Vector3? end = null, float phase = 0f)
    {
        if (visual == null) visual = GetComponent<SpriteRenderer>();
        clip = value;
        duration = clip != null ? clip.Duration : 0f;
        Playing = clip != null && clip.frames != null && clip.frames.Length > 0 && duration > 0f;
        visual.enabled = Playing;
        if (!Playing) return;
        age = Mathf.Clamp01(phase) * duration;
        origin = position;
        destination = end ?? position;
        travel = end.HasValue;
        transform.position = position;
        transform.localScale = Vector3.one * Mathf.Abs(scale);
        transform.rotation = Quaternion.identity;
        visual.flipX = direction < 0f;
        visual.sortingOrder = order;
        visual.color = tint ?? Color.white;
        visual.sprite = clip.frames[Mathf.Min((int)(age * clip.framesPerSecond), clip.frames.Length - 1)];
    }

    public void Stop()
    {
        Playing = false;
        if (visual != null) visual.enabled = false;
    }

    void Update()
    {
        if (!Playing) return;
        // Scaled time deliberately respects pause and combat hit-stop.
        age += Time.deltaTime;
        if (!clip.loop && age >= duration)
        {
            Playing = false;
            visual.enabled = false;
            return;
        }
        if (clip.loop) age %= duration;
        visual.sprite = clip.frames[Mathf.Min((int)(age * clip.framesPerSecond), clip.frames.Length - 1)];
        if (travel)
        {
            var position = Vector3.Lerp(origin, destination, Mathf.Clamp01(age / duration));
            position.x = Mathf.Round(position.x * 32f) / 32f;
            position.y = Mathf.Round(position.y * 32f) / 32f;
            transform.position = position;
        }
    }
}
