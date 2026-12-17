using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

/// Rebuilds both fighters' Animator controllers from their sprite clips.
///
/// Written as an editor script rather than by hand-editing the .controller
/// asset because Unity's own API is the only thing that reliably produces a
/// valid state machine -- a controller assembled by writing YAML looks correct
/// and still fails to deserialise, which shows up as an empty Animator graph
/// and a flood of MissingReferenceException.
///
/// Safe to run again: it deletes the old assets, rebuilds, and re-points the
/// hero and enemy Animators in the open scene at the new ones.
///
/// The two fighters get SEPARATE controllers because they use different sprite
/// sheets. The state machine is identical -- same states, same parameter names,
/// same transitions -- so HeroCommands and EnemyAI drive either one without
/// knowing which character they are attached to. Adding a third fighter is one
/// more line in Characters.
public static class BuildHeroController
{
    /// fighter key (what Flutter sends) -> the folder its clips live in.
    ///
    /// Controllers are written under Resources so FighterSwitcher can load one
    /// by key at runtime. Adding a character is one row here plus its clips.
    static readonly (string Key, string Clips)[] Characters =
    {
        ("knight",         "Assets/Animations/knight"),
        ("knight_red",     "Assets/Animations/knight1"),
        ("martial_hero",   "Assets/Animations/martial"),
        ("fantasy_warrior", "Assets/Animations/fantasy_warrior"),
        ("medieval_king",  "Assets/Animations/medieval_king"),
        ("evil_wizard",    "Assets/Animations/evil_wizard"),
        ("warrior",        "Assets/Animations/warrior"),
        ("adventurer",     "Assets/Animations/adventurer"),
        ("bringer_of_death", "Assets/Animations/bringer_of_death"),
        ("huntress",       "Assets/Animations/huntress"),
        ("samurai",        "Assets/Animations/samurai"),
        ("fire_worm",      "Assets/Animations/fire_worm"),
    };

    const string ResourceFolder = "Assets/Resources/Fighters";

    /// How long a take-hit reaction should last, in seconds.
    ///
    /// The packs draw the reaction in two to four frames at ten a second, so
    /// the knights reel for 0.2s -- and Flutter waits ~200ms for the swing to
    /// travel before it even sends the message. The blow landed, the number
    /// moved, and the body barely twitched. Slowing the short clips to about
    /// a third of a second puts the reaction back on screen long enough to
    /// register, and sits just past the 250ms hit stun the rules apply, so the
    /// fighter finishes reeling at roughly the moment it can act again.
    const float TargetHitSeconds = 0.35f;

    [MenuItem("AvatarBattle/Rebuild Fighter Controllers")]
    public static void BuildAll()
    {
        if (!AssetDatabase.IsValidFolder("Assets/Resources"))
            AssetDatabase.CreateFolder("Assets", "Resources");
        if (!AssetDatabase.IsValidFolder(ResourceFolder))
            AssetDatabase.CreateFolder("Assets/Resources", "Fighters");

        AnimatorController first = null, second = null;
        foreach (var c in Characters)
        {
            var built = Build(ResourceFolder + "/" + c.Key + ".controller", c.Clips);
            if (built == null) continue;
            first ??= built;
            if (!ReferenceEquals(built, first) && second == null) second = built;
        }

        // Defaults so the scene looks right in the editor; Flutter overrides
        // both with the player's pick at the start of every match.
        Assign("hero", first);
        Assign("enemy", second ?? first);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
    }

    static AnimatorController Build(string ControllerPath, string ClipFolder)
    {
        var clips = new Dictionary<string, AnimationClip>();
        foreach (var name in new[]
                 { "idle", "walk", "run", "attack1", "attack2", "hit", "death",
                   "jump", "defend" })
        {
            var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(
                ClipFolder + "/" + name + ".anim");
            if (clip == null)
            {
                Debug.LogError("Missing clip: " + ClipFolder + "/" + name + ".anim");
                return null;
            }
            clips[name] = clip;
        }

        AssetDatabase.DeleteAsset(ControllerPath);
        var controller = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);

        controller.AddParameter("speed", AnimatorControllerParameterType.Float);
        controller.AddParameter("attack", AnimatorControllerParameterType.Trigger);
        controller.AddParameter("attack2", AnimatorControllerParameterType.Trigger);
        controller.AddParameter("hit", AnimatorControllerParameterType.Trigger);
        controller.AddParameter("dead", AnimatorControllerParameterType.Bool);
        controller.AddParameter("guarding", AnimatorControllerParameterType.Bool);
        controller.AddParameter("airborne", AnimatorControllerParameterType.Bool);

        var sm = controller.layers[0].stateMachine;

        var idle = sm.AddState("idle", new Vector3(320, 60, 0));
        var walk = sm.AddState("walk", new Vector3(580, 60, 0));
        var run = sm.AddState("run", new Vector3(840, -40, 0));
        var attack1 = sm.AddState("attack1", new Vector3(840, 60, 0));
        var attack2 = sm.AddState("attack2", new Vector3(840, 160, 0));
        var takeHit = sm.AddState("take_hit", new Vector3(320, 260, 0));
        var death = sm.AddState("death", new Vector3(580, 260, 0));
        var jump = sm.AddState("jump", new Vector3(320, 160, 0));
        var fall = sm.AddState("fall", new Vector3(580, 160, 0));
        var guard = sm.AddState("guard", new Vector3(840, 260, 0));

        idle.motion = clips["idle"];
        walk.motion = clips["walk"];
        run.motion = clips["run"];
        attack1.motion = clips["attack1"];
        attack2.motion = clips["attack2"];
        takeHit.motion = clips["hit"];

        // Stretch a short reaction, never compress a long one: a pack that
        // already draws a generous take-hit keeps its own timing.
        if (clips["hit"].length > 0f)
        {
            takeHit.speed = Mathf.Min(1f, clips["hit"].length / TargetHitSeconds);
        }
        death.motion = clips["death"];
        jump.motion = clips["jump"];
        fall.motion = clips["jump"];
        guard.motion = clips["defend"];

        sm.defaultState = idle;

        // Movement is speed thresholds rather than triggers, so the clips
        // follow the stick without Flutter having to say "start" and "stop".
        //
        // Two tiers, because the joystick is analogue: a light push walks, a
        // full push runs. One tier meant every touch launched the fighter into
        // a sprint, which is what made the movement feel frantic.
        Link(idle, walk, false).AddCondition(AnimatorConditionMode.Greater, 0.1f, "speed");
        Link(walk, idle, false).AddCondition(AnimatorConditionMode.Less, 0.1f, "speed");
        Link(walk, run, false).AddCondition(AnimatorConditionMode.Greater, 0.75f, "speed");
        Link(run, walk, false).AddCondition(AnimatorConditionMode.Less, 0.75f, "speed");

        // Jump and guard are entered from the two grounded states only. Going
        // through Any State looks tempting and loops forever: the condition
        // stays true while airborne, so the moment jump hands over to fall,
        // Any State fires jump again.
        Link(idle, jump, false).AddCondition(AnimatorConditionMode.If, 0, "airborne");
        Link(walk, jump, false).AddCondition(AnimatorConditionMode.If, 0, "airborne");
        Link(run, jump, false).AddCondition(AnimatorConditionMode.If, 0, "airborne");
        Link(jump, fall, true);
        Link(jump, idle, false).AddCondition(AnimatorConditionMode.IfNot, 0, "airborne");
        Link(fall, idle, false).AddCondition(AnimatorConditionMode.IfNot, 0, "airborne");

        Link(idle, guard, false).AddCondition(AnimatorConditionMode.If, 0, "guarding");
        Link(walk, guard, false).AddCondition(AnimatorConditionMode.If, 0, "guarding");
        Link(run, guard, false).AddCondition(AnimatorConditionMode.If, 0, "guarding");
        Link(guard, idle, false).AddCondition(AnimatorConditionMode.IfNot, 0, "guarding");

        // One-shot clips return when they finish.
        Link(attack1, idle, true);
        Link(attack2, idle, true);
        Link(takeHit, idle, true);

        // Death waits for `reset` to clear the flag; without this a rematch
        // would leave the fighter on the floor.
        Link(death, idle, false).AddCondition(AnimatorConditionMode.IfNot, 0, "dead");

        AnyState(sm, attack1).AddCondition(AnimatorConditionMode.If, 0, "attack");
        // The second link of the chain. Every pack ships an attack2 clip and
        // until now nothing entered the state -- one trigger turns nine unused
        // animations into the follow-up swing.
        AnyState(sm, attack2).AddCondition(AnimatorConditionMode.If, 0, "attack2");
        AnyState(sm, takeHit).AddCondition(AnimatorConditionMode.If, 0, "hit");
        AnyState(sm, death).AddCondition(AnimatorConditionMode.If, 0, "dead");

        EditorUtility.SetDirty(controller);
        Debug.Log(ControllerPath + " rebuilt with 10 states and 7 parameters.");
        return controller;
    }

    /// A transition with no blend. Duration 0 matters for a sprite fighter:
    /// blending two pixel frames just shows the wrong one for a moment.
    static AnimatorStateTransition Link(AnimatorState from, AnimatorState to, bool hasExitTime)
    {
        var t = from.AddTransition(to);
        t.hasExitTime = hasExitTime;
        t.exitTime = hasExitTime ? 1f : 0f;
        t.hasFixedDuration = true;
        t.duration = 0f;
        return t;
    }

    static AnimatorStateTransition AnyState(AnimatorStateMachine sm, AnimatorState to)
    {
        var t = sm.AddAnyStateTransition(to);
        t.hasExitTime = false;
        t.hasFixedDuration = true;
        t.duration = 0f;
        // Otherwise a trigger re-entered while the clip is playing restarts it
        // every frame -- the bug that made the death clip loop forever.
        t.canTransitionToSelf = false;
        return t;
    }

    static void Assign(string objectName, AnimatorController controller)
    {
        if (controller == null) return;
        var go = GameObject.Find(objectName);
        if (go == null) { Debug.LogWarning("Scene object not found: " + objectName); return; }
        var animator = go.GetComponent<Animator>();
        if (animator == null) { Debug.LogWarning("No Animator on " + objectName); return; }
        animator.runtimeAnimatorController = controller;
        EditorUtility.SetDirty(go);
    }
}
