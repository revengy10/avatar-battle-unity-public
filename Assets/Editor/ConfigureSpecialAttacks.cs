using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEditor;
using UnityEditor.Animations;

/// Creates actual per-character special clips from authored sprite frames.
/// Contacts are retimed from the source clips, not guessed damage timers.
public static class ConfigureSpecialAttacks
{
    [MenuItem("Avatar Battle/Configure Special Attacks")]
    public static void Apply()
    {
        var data = Resources.Load<TextAsset>("Combat/ability_profiles");
        if (data == null) throw new System.InvalidOperationException("Missing ability profiles");
        var catalog = JsonUtility.FromJson<AbilityProfileCatalog>(data.text);
        foreach (var p in catalog.profiles)
        {
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>("Assets/Resources/Fighters/" + p.key + ".controller");
            if (controller == null) throw new System.InvalidOperationException("Missing controller " + p.key);
            var curves = new Dictionary<EditorCurveBinding, List<ObjectReferenceKeyframe>>();
            var events = new List<AnimationEvent>();
            float time = p.preparation;
            for (int beat = 0; beat < p.clips.Length; beat++)
            {
                var clip = controller.animationClips.FirstOrDefault(c => c.name == p.clips[beat]);
                if (clip == null) throw new System.InvalidOperationException("Missing " + p.key + ":" + p.clips[beat]);
                float duration = p.durations[beat];
                var contact = AnimationUtility.GetAnimationEvents(clip).FirstOrDefault(e => e.functionName == "AnimationAttackImpact");
                if (contact == null) throw new System.InvalidOperationException("Missing authored contact: " + p.key);
                // Strong preparation pose followed by a short strike and a readable follow-through.
                // The event and all sprite keys share this mapping.
                float ContactMap(float frameTime, float start) {
                    if (frameTime <= contact.time)
                        return duration * .32f * Mathf.InverseLerp(start, contact.time, frameTime);
                    return duration * (.32f + .68f * Mathf.InverseLerp(contact.time, clip.length, frameTime));
                }
                foreach (var binding in AnimationUtility.GetObjectReferenceCurveBindings(clip))
                {
                    var source = AnimationUtility.GetObjectReferenceCurve(clip, binding);
                    if (source.Length == 0) continue;
                    if (!curves.ContainsKey(binding)) curves[binding] = new List<ObjectReferenceKeyframe>();
                    var output = curves[binding];
                    var preparation = source.LastOrDefault(f => f.time < contact.time - .001f);
                    bool reaper = p.key == "bringer_of_death";
                    float start = beat == 0 && !reaper ? preparation.time : 0f;
                    if (beat == 0) {
                        output.Add(new ObjectReferenceKeyframe { time = 0, value = source[0].value });
                        if (source.Length > 1 && contact.time > 0f) {
                            // Lift through the wind-up poses, then hold the loaded scythe.
                            for (int n = 1; n < source.Length && source[n].time < contact.time; n++)
                                output.Add(new ObjectReferenceKeyframe { time = p.preparation * .90f * source[n].time / contact.time, value = source[n].value });
                            start = preparation.time;
                        } else output.Add(new ObjectReferenceKeyframe { time = p.preparation * .42f, value = preparation.value ?? source[0].value });
                    }
                    foreach (var frame in source)
                        if (frame.time >= start)
                            output.Add(new ObjectReferenceKeyframe { time = time + ContactMap(frame.time, start), value = frame.value });
                }
                events.Add(new AnimationEvent { time = time + duration * .32f,
                    functionName = "AnimationSpecialImpact", intParameter = beat + 1 });
                time += duration;
            }
            var path = "Assets/Animations/" + (p.key == "martial_hero" ? "martial" : p.key) + "/special.anim";
            var target = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
            if (target == null) { target = new AnimationClip(); AssetDatabase.CreateAsset(target, path); }
            target.name = "special";
            target.frameRate = 60;
            foreach (var pair in curves)
            {
                var frames = pair.Value;
                frames.Add(new ObjectReferenceKeyframe { time = time + p.recovery, value = frames[frames.Count-1].value });
                AnimationUtility.SetObjectReferenceCurve(target, pair.Key, frames.ToArray());
            }
            AnimationUtility.SetAnimationEvents(target, events.ToArray());
            var settings = AnimationUtility.GetAnimationClipSettings(target);
            settings.loopTime = false;
            AnimationUtility.SetAnimationClipSettings(target, settings);
            var machine = controller.layers[0].stateMachine;
            var state = machine.states.Select(s => s.state).FirstOrDefault(s => s.name == "special") ?? machine.AddState("special");
            state.motion = target;
            var idle = machine.states.Select(s => s.state).First(s => s.name == "idle");
            if (state.transitions.Length == 0)
            {
                var exit = state.AddTransition(idle);
                exit.hasExitTime = true; exit.exitTime = 1f; exit.duration = 0f;
            }
            EditorUtility.SetDirty(target);
            EditorUtility.SetDirty(controller);
        }
        AssetDatabase.SaveAssets();
        Debug.Log("Configured ten special clips with authored contact events.");
    }
}
