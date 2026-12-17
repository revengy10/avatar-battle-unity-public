using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// Keeps attack contact frames and pixel-art import settings consistent across
/// every fighter. Safe to rerun after adding or replacing sprite sheets.
public static class ConfigureCombatAssets
{
    static readonly Dictionary<string, int> ImpactFrames = new Dictionary<string, int>
    {
        ["adventurer/attack1"] = 2, ["adventurer/attack2"] = 3,
        ["bringer_of_death/attack1"] = 5, ["bringer_of_death/attack2"] = 5,
        ["evil_wizard/attack1"] = 4, ["evil_wizard/attack2"] = 5,
        ["fantasy_warrior/attack1"] = 4, ["fantasy_warrior/attack2"] = 2,
        ["fire_worm/attack1"] = 13, ["fire_worm/attack2"] = 13,
        ["huntress/attack1"] = 3, ["huntress/attack2"] = 2,
        ["knight/attack1"] = 4, ["knight/attack2"] = 2,
        ["knight1/attack1"] = 4, ["knight1/attack2"] = 2,
        ["martial/attack1"] = 4, ["martial/attack2"] = 4,
        ["medieval_king/attack1"] = 2, ["medieval_king/attack2"] = 2,
        ["samurai/attack1"] = 4, ["samurai/attack2"] = 4,
        ["warrior/attack1"] = 5, ["warrior/attack2"] = 3,
    };

    [MenuItem("AvatarBattle/Apply Combat Asset Settings")]
    public static void Apply()
    {
        ApplyImpactEvents();
        ApplyPixelArtImports();
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        VerifyFighterAnimations.Run();
        Debug.Log("COMBAT_ASSETS_CONFIGURED: impact frames and pixel imports updated.");
    }

    static void ApplyImpactEvents()
    {
        foreach (var entry in ImpactFrames)
        {
            var path = "Assets/Animations/" + entry.Key + ".anim";
            var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
            if (clip == null) throw new InvalidOperationException("Missing attack clip: " + path);

            var binding = AnimationUtility.GetObjectReferenceCurveBindings(clip).FirstOrDefault();
            var keys = AnimationUtility.GetObjectReferenceCurve(clip, binding);
            if (keys == null || keys.Length == 0)
                throw new InvalidOperationException("Attack has no sprite frames: " + path);

            int frame = Mathf.Clamp(entry.Value, 0, keys.Length - 1);
            int attackNumber = clip.name == "attack2" ? 2 : 1;
            var events = AnimationUtility.GetAnimationEvents(clip)
                .Where(e => e.functionName != "AnimationAttackImpact")
                .Concat(new[]
                {
                    new AnimationEvent
                    {
                        functionName = "AnimationAttackImpact",
                        intParameter = attackNumber,
                        time = Mathf.Min(keys[frame].time, clip.length - .001f),
                    },
                })
                .OrderBy(e => e.time)
                .ToArray();
            AnimationUtility.SetAnimationEvents(clip, events);
            EditorUtility.SetDirty(clip);
        }
    }

    static void ApplyPixelArtImports()
    {
        // The original roster already ships with correct point/uncompressed
        // settings. The imported third-party packs were the inconsistent set.
        var roots = new[] { "Assets/ThirdParty/Fighters" };
        foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", roots))
        {
            var path = AssetDatabase.GUIDToAssetPath(guid);
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null) continue;

            importer.filterMode = FilterMode.Point;
            importer.mipmapEnabled = false;
            importer.alphaIsTransparency = true;
            importer.textureCompression = TextureImporterCompression.Uncompressed;

            var ios = importer.GetPlatformTextureSettings("iPhone");
            ios.name = "iPhone";
            ios.overridden = true;
            ios.format = TextureImporterFormat.RGBA32;
            ios.textureCompression = TextureImporterCompression.Uncompressed;
            importer.SetPlatformTextureSettings(ios);
            importer.SaveAndReimport();
        }
    }
}
