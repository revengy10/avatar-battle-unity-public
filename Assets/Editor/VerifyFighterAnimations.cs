using System;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;

/// Batch regression check for every shipped fighter and expired guard cleanup.
public static class VerifyFighterAnimations
{
    static readonly string[] NewFighters = { "huntress", "samurai", "fire_worm" };
    static readonly string[] RequiredAnimatedStates =
        { "walk", "run", "attack1", "attack2", "death" };

    public static void Run()
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        int checkedClips = 0;
        foreach (var guid in AssetDatabase.FindAssets("t:AnimatorController", new[] { "Assets/Resources/Fighters" }))
        {
            var path = AssetDatabase.GUIDToAssetPath(guid);
            var controller = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(path);
            foreach (var clip in controller.animationClips.Distinct())
            {
                var bindings = AnimationUtility.GetObjectReferenceCurveBindings(clip);
                var frames = bindings.SelectMany(b => AnimationUtility.GetObjectReferenceCurve(clip, b)).ToArray();
                if (frames.Length == 0 || frames.Any(f => f.value == null))
                    throw new Exception(path + ": missing sprite frames in " + clip.name);
                if (clip.length <= 0f)
                    throw new Exception(path + ": zero-duration clip " + clip.name);
                if (new[] { "idle", "walk", "run" }.Contains(clip.name))
                {
                    if (!clip.isLooping || frames.Select(f => f.value).Distinct().Count() < 2)
                        throw new Exception(path + ": static/non-looping " + clip.name);
                }
                if (NewFighters.Contains(controller.name) &&
                    RequiredAnimatedStates.Contains(clip.name) &&
                    frames.Select(f => f.value).Distinct().Count() < 2)
                {
                    throw new Exception(path + ": required state is static: " + clip.name);
                }
                if (clip.name == "attack1" || clip.name == "attack2")
                {
                    int expectedAttack = clip.name == "attack2" ? 2 : 1;
                    var impact = AnimationUtility.GetAnimationEvents(clip)
                        .SingleOrDefault(e => e.functionName == "AnimationAttackImpact");
                    if (impact == null || impact.intParameter != expectedAttack ||
                        impact.time <= 0f || impact.time >= clip.length)
                    {
                        throw new Exception(path + ": missing/invalid impact event in " + clip.name);
                    }
                }
                checkedClips++;
            }

            var go = new GameObject("Animation regression check");
            go.AddComponent<SpriteRenderer>();
            var animator = go.AddComponent<Animator>();
            animator.runtimeAnimatorController = controller;
            var ai = go.AddComponent<EnemyAI>();
            typeof(EnemyAI).GetMethod("Awake", flags).Invoke(ai, null);
            var setGuard = typeof(EnemyAI).GetMethod("SetGuard", flags);
            setGuard.Invoke(ai, new object[] { true });
            // Update subtracts dt before asking SetGuard(false): reproduce expiry.
            typeof(EnemyAI).GetField("guarding", flags).SetValue(ai, -.01f);
            setGuard.Invoke(ai, new object[] { false });
            if (animator.GetBool("guarding"))
                throw new Exception(path + ": expired guard leaves animator stuck");
            UnityEngine.Object.DestroyImmediate(go);
        }
        Debug.Log("FIGHTER_ANIMATIONS_VERIFIED: " + checkedClips + " clips; guard expiry checked for every controller.");
    }
}
