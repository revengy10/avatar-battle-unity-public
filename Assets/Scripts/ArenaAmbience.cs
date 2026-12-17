using UnityEngine;

/// Chapter and boss music for the embedded battle scene.
///
/// The Unity scene survives while Flutter changes pages, so Flutter explicitly
/// sends `music:stop` when the battle page closes. Arena/boss commands select
/// the next track and this component crossfades instead of restarting abruptly.
public sealed class ArenaAmbience : MonoBehaviour
{
    const string Folder = "Audio/music/";
    static ArenaAmbience instance;

    [Range(0f, 1f)] public float volume = 0.30f;
    public float crossfadeSeconds = 0.8f;

    readonly AudioSource[] sources = new AudioSource[2];
    string theme = "moonTemple";
    string boss = "none";
    string currentTrack;
    int active;
    bool stopping;

    void Awake()
    {
        instance = this;
        for (int i = 0; i < sources.Length; i++)
        {
            var source = gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = true;
            source.spatialBlend = 0f;
            source.priority = 180;
            source.volume = 0f;
            sources[i] = source;
        }
    }

    void OnDestroy()
    {
        if (instance == this) instance = null;
    }

    public static void SetTheme(string value)
    {
        if (instance == null) return;
        instance.theme = string.IsNullOrEmpty(value) ? "moonTemple" : value;
        // Arena is sent first for every new match. Clear the previous match's
        // boss here so a normal stage cannot inherit its music for one frame.
        instance.boss = "none";
        instance.stopping = false;
        instance.PlaySelection();
    }

    public static void SetBoss(string value)
    {
        if (instance == null) return;
        instance.boss = string.IsNullOrEmpty(value) ? "none" : value;
        instance.stopping = false;
        instance.PlaySelection();
    }

    public static void StopMusic()
    {
        if (instance == null) return;
        instance.stopping = true;
    }

    void PlaySelection()
    {
        string key = TrackForSelection();
        if (key == currentTrack && sources[active].isPlaying) return;

        var clip = Resources.Load<AudioClip>(Folder + key);
        if (clip == null)
        {
            Debug.LogWarning("ArenaAmbience: no music clip for '" + key + "'");
            return;
        }

        int incoming = 1 - active;
        sources[incoming].Stop();
        sources[incoming].clip = clip;
        sources[incoming].volume = 0f;
        sources[incoming].Play();
        active = incoming;
        currentTrack = key;
    }

    string TrackForSelection()
    {
        bool isBoss = boss != "none";
        switch (theme)
        {
            case "cursedForest": return isBoss ? "boss_forest" : "chapter_forest";
            case "emberValley": return isBoss ? "boss_ember" : "chapter_ember";
            default: return isBoss ? "boss_moon" : "chapter_moon";
        }
    }

    void Update()
    {
        float duration = Mathf.Max(0.05f, crossfadeSeconds);
        if (stopping)
        {
            bool anyPlaying = false;
            foreach (var source in sources)
            {
                if (!source.isPlaying) continue;
                anyPlaying = true;
                source.volume = Mathf.MoveTowards(source.volume, 0f, volume * Time.unscaledDeltaTime / duration);
                if (source.volume <= 0.001f)
                {
                    source.Stop();
                    source.clip = null;
                }
            }
            if (!anyPlaying) currentTrack = null;
            return;
        }

        for (int i = 0; i < sources.Length; i++)
        {
            float target = i == active ? volume * CombatPreferences.Music : 0f;
            sources[i].volume = Mathf.MoveTowards(sources[i].volume, target, volume * Time.unscaledDeltaTime / duration);
            if (i != active && sources[i].isPlaying && sources[i].volume <= 0.001f)
            {
                sources[i].Stop();
                sources[i].clip = null;
            }
        }
    }
}
