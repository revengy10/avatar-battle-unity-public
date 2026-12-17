using System.Collections.Generic;
using UnityEngine;

/// The fight's sound: clips loaded by name from Resources, played on a small
/// pool of AudioSources this script makes for itself.
///
/// Nothing is wired in the Inspector, deliberately. The scene is a YAML file
/// that two people edit and that a rebuild regenerates, so every clip slot
/// added to it is one more thing that can come back empty with no error.
/// Loading by key from Resources/Audio is the pattern FighterSwitcher already
/// uses for controllers, and it makes adding a sound a matter of dropping a
/// file in a folder.
///
/// Sound lives on this side rather than in Dart for two reasons. Every Flutter
/// audio package ships an iOS plugin, and one without a Package.swift would
/// drag CocoaPods back into a project that just finished leaving it. And the
/// events a blow needs to be heard on are already here -- the same lines that
/// start the animation -- so the sound lands on the frame the clip does
/// instead of a platform channel later.
public class FighterAudio : MonoBehaviour
{
    const string Folder = "Audio/";

    [Tooltip("How far each playback is detuned, up or down. Small on purpose: this is here to stop repetition being noticed, not to be heard as an effect.")]
    [Range(0f, 0.25f)]
    public float pitchJitter = 0.06f;

    [Tooltip("How many blows may ring at once on this fighter. A chain lands its second hit while the first is still decaying, and the block clip runs over half a second, so a couple of voices is not enough.")]
    public int voices = 6;

    [Tooltip("Seconds between footfalls while walking. Roughly one stride at the fighter's walking speed; jittered per step so the two fighters never fall into lockstep with each other.")]
    public float strideSeconds = 0.34f;

    [Tooltip("How loud a footstep is. Low on purpose: this plays several times a second for the whole match, and a step the player notices is a step that is too loud.")]
    [Range(0f, 1f)]
    public float stepVolume = 0.30f;

    AudioSource[] sources;
    int next;
    float strideTimer;

    // Which character's folder to look in first. Set by FighterSwitcher every
    // time the fighter is swapped, which is once per match.
    string character;
    string weaponProfile;

    // Base name -> every numbered variant of it. Empty arrays are cached too:
    // a name that does not resolve should cost one failed load for the life of
    // the fight, not one per blow.
    readonly Dictionary<string, AudioClip[]> banks = new Dictionary<string, AudioClip[]>();

    void Awake()
    {
        sources = new AudioSource[Mathf.Max(1, voices)];
        for (int i = 0; i < sources.Length; i++)
        {
            var s = gameObject.AddComponent<AudioSource>();
            s.playOnAwake = false;
            // Flat. The fight is a side-on plane about four units wide, and
            // panning a blow into one ear reads as a fault rather than as
            // space -- the room is baked into the samples instead.
            s.spatialBlend = 0f;
            sources[i] = s;
        }
    }

    /// Point the lookup at one fighter's sounds.
    ///
    /// Called on every character swap. The cache is dropped with it, because
    /// its whole contents belong to whoever just left.
    public void SetCharacter(string key)
    {
        if (character == key) return;
        character = key;
        weaponProfile = ProfileFor(key);
        banks.Clear();
    }

    static string ProfileFor(string key)
    {
        switch (key)
        {
            case "evil_wizard": return "magic";
            case "fire_worm": return "fire";
            case "martial_hero": return "martial";
            case "huntress": return "polearm";
            case "bringer_of_death": return "polearm";
            default: return "blade";
        }
    }

    /// Collect `name_1`, `name_2`, ... under this character, then under the
    /// shared folder, then a bare `name`.
    ///
    /// Two levels rather than one so a fighter overrides only what makes it
    /// itself. A warlock's staff needs its own swing and its own contact
    /// sound; it has no opinion about what a guard breaking sounds like, and
    /// making every character carry a full set would mean nine copies of the
    /// same file and nine places to fix a bad one.
    ///
    /// Variants are the reason this is not a single Resources.Load at all.
    /// Repetition is what the ear identifies as synthetic faster than any
    /// flaw in the sample itself: the same forty milliseconds of steel played
    /// twenty times in a match reads as a machine, however good it is once.
    AudioClip[] Bank(string name)
    {
        if (banks.TryGetValue(name, out var cached)) return cached;

        var found = new List<AudioClip>();
        if (!string.IsNullOrEmpty(character))
        {
            Collect(character + "/" + name, found);
        }
        if (found.Count == 0 && !string.IsNullOrEmpty(weaponProfile))
        {
            Collect("profiles/" + weaponProfile + "/" + name, found);
        }
        if (found.Count == 0) Collect(name, found);

        var bank = found.ToArray();
        banks[name] = bank;
        return bank;
    }

    static void Collect(string path, List<AudioClip> into)
    {
        for (int i = 1; ; i++)
        {
            var clip = Resources.Load<AudioClip>(Folder + path + "_" + i);
            if (clip == null) break;
            into.Add(clip);
        }
        if (into.Count > 0) return;

        var single = Resources.Load<AudioClip>(Folder + path);
        if (single != null) into.Add(single);
    }

    /// Footfalls, driven from whichever script owns this fighter's movement.
    ///
    /// Called every frame with whether the fighter is walking, rather than
    /// being fired by the animator: the walk clips are per character and vary
    /// in length, so an animation event would put the two fighters on
    /// different footings for no reason the player can see. A timer keeps
    /// every fighter walking at the same believable pace.
    public void Stride(bool walking)
    {
        if (!walking)
        {
            // Reset rather than pause, so the first step of a new walk lands
            // on the frame the thumb moves instead of whenever the old timer
            // happened to be.
            strideTimer = 0f;
            return;
        }

        strideTimer -= Time.deltaTime;
        if (strideTimer > 0f) return;

        strideTimer = strideSeconds * Random.Range(0.86f, 1.14f);
        Play("step", stepVolume);
    }

    /// Play one shot over whatever is already ringing.
    ///
    /// Round-robin across the pool rather than one source: PlayOneShot layers
    /// happily, but pitch belongs to the SOURCE, so detuning a new blow on a
    /// source that is still ringing would bend the previous one with it.
    public void Play(string name, float volume = 1f)
    {
        if (sources == null || string.IsNullOrEmpty(name)) return;

        var bank = Bank(name);
        if (bank.Length == 0) return;

        var source = sources[next];
        next = (next + 1) % sources.Length;

        source.pitch = 1f + Random.Range(-pitchJitter, pitchJitter);
        source.PlayOneShot(bank[Random.Range(0, bank.Length)], volume * CombatPreferences.Sound);
    }
}
