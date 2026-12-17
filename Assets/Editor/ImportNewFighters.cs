using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// Imports the three approved sprite packs into the common fighter contract.
/// Safe to rerun after replacing a source sheet with a newer pack version.
public static class ImportNewFighters
{
    const string Root = "Assets/ThirdParty/Fighters";

    sealed class Sheet
    {
        public readonly string Path;
        public readonly int FrameWidth;
        public readonly int FrameHeight;
        public readonly int Frames;
        public readonly float PixelsPerUnit;
        public readonly float PivotY;

        public Sheet(string path, int frameWidth, int frameHeight, int frames,
            float pixelsPerUnit, float pivotY)
        {
            Path = path;
            FrameWidth = frameWidth;
            FrameHeight = frameHeight;
            Frames = frames;
            PixelsPerUnit = pixelsPerUnit;
            PivotY = pivotY;
        }
    }

    [MenuItem("AvatarBattle/Import New Fighters")]
    public static void ImportAll()
    {
        var huntress = new Dictionary<string, Sheet>
        {
            ["idle"] = H("idle.png", 8),
            ["run"] = H("run.png", 8),
            ["attack1"] = H("attack1.png", 5),
            ["attack2"] = H("attack3.png", 7),
            ["hit"] = H("hit.png", 3),
            ["death"] = H("death.png", 8),
            ["jump"] = H("jump.png", 2),
        };
        var samurai = new Dictionary<string, Sheet>
        {
            ["idle"] = S("idle.png", 10),
            ["run"] = S("run.png", 16),
            ["attack1"] = S("attack1.png", 7),
            ["hit"] = S("hit.png", 4),
        };
        var worm = new Dictionary<string, Sheet>
        {
            ["idle"] = W("idle.png", 9),
            ["walk"] = W("walk.png", 9),
            ["attack1"] = W("attack1.png", 16),
            ["hit"] = W("hit.png", 3),
            ["death"] = W("death.png", 8),
        };

        foreach (var sheet in huntress.Values.Concat(samurai.Values).Concat(worm.Values))
            ConfigureSheet(sheet);

        BuildHuntress(huntress);
        BuildSamurai(samurai);
        BuildFireWorm(worm);
        BuildHeroController.BuildAll();
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        VerifyFighterAnimations.Run();
        Debug.Log("NEW_FIGHTERS_IMPORTED: Huntress, Samurai and Fire Worm are ready.");
    }

    static Sheet H(string file, int frames) =>
        new Sheet($"{Root}/Huntress/{file}", 150, 150, frames, 72f, 53f / 150f);

    static Sheet S(string file, int frames) =>
        new Sheet($"{Root}/Samurai/{file}", 96, 96, frames, 58f, 15f / 96f);

    static Sheet W(string file, int frames) =>
        new Sheet($"{Root}/FireWorm/{file}", 90, 90, frames, 70f, 32f / 90f);

    static void ConfigureSheet(Sheet sheet)
    {
        AssetDatabase.ImportAsset(sheet.Path, ImportAssetOptions.ForceSynchronousImport);
        var importer = AssetImporter.GetAtPath(sheet.Path) as TextureImporter;
        if (importer == null) throw new InvalidOperationException("Missing sprite: " + sheet.Path);

        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Multiple;
        importer.spritePixelsPerUnit = sheet.PixelsPerUnit;
        importer.filterMode = FilterMode.Point;
        importer.mipmapEnabled = false;
        importer.alphaIsTransparency = true;
        importer.textureCompression = TextureImporterCompression.Uncompressed;

        var basename = System.IO.Path.GetFileNameWithoutExtension(sheet.Path);
        var sprites = new SpriteMetaData[sheet.Frames];
        for (var i = 0; i < sheet.Frames; i++)
        {
            sprites[i] = new SpriteMetaData
            {
                name = basename + "_" + i,
                rect = new Rect(i * sheet.FrameWidth, 0, sheet.FrameWidth, sheet.FrameHeight),
                alignment = (int)SpriteAlignment.Custom,
                pivot = new Vector2(.5f, sheet.PivotY),
            };
        }
#pragma warning disable CS0618
        importer.spritesheet = sprites;
#pragma warning restore CS0618
        importer.SaveAndReimport();
    }

    static void BuildHuntress(IReadOnlyDictionary<string, Sheet> s)
    {
        const string folder = "Assets/Animations/huntress";
        EnsureFolder(folder);
        Clip(folder, "idle", Frames(s["idle"]), 10, true);
        Clip(folder, "walk", Frames(s["run"]), 7, true);
        Clip(folder, "run", Frames(s["run"]), 11, true);
        Clip(folder, "attack1", Frames(s["attack1"]), 12,
            impactEvent: 1, impactFrame: 3);
        Clip(folder, "attack2", Frames(s["attack2"]), 12,
            impactEvent: 2, impactFrame: 2);
        Clip(folder, "hit", Frames(s["hit"]), 10);
        Clip(folder, "death", Frames(s["death"]), 10);
        Clip(folder, "jump", Frames(s["jump"]), 8);
        Clip(folder, "defend", One(s["idle"], 0), 10, true);
    }

    static void BuildSamurai(IReadOnlyDictionary<string, Sheet> s)
    {
        const string folder = "Assets/Animations/samurai";
        EnsureFolder(folder);
        Clip(folder, "idle", Frames(s["idle"]), 10, true);
        Clip(folder, "walk", Frames(s["run"]), 8, true);
        Clip(folder, "run", Frames(s["run"]), 14, true);
        Clip(folder, "attack1", Frames(s["attack1"]), 12,
            impactEvent: 1, impactFrame: 4);
        Clip(folder, "attack2", Frames(s["attack1"]), 15,
            impactEvent: 2, impactFrame: 4);
        Clip(folder, "hit", Frames(s["hit"]), 10);
        // This free pack has no death sheet. Use its complete hurt sequence at
        // a slower rate so death still reads as motion instead of freezing on
        // one fallback frame.
        Clip(folder, "death", Frames(s["hit"]), 6);
        Clip(folder, "jump", One(s["idle"], 0), 10);
        Clip(folder, "defend", One(s["idle"], 1), 10, true);
    }

    static void BuildFireWorm(IReadOnlyDictionary<string, Sheet> s)
    {
        const string folder = "Assets/Animations/fire_worm";
        EnsureFolder(folder);
        Clip(folder, "idle", Frames(s["idle"]), 10, true);
        Clip(folder, "walk", Frames(s["walk"]), 8, true);
        Clip(folder, "run", Frames(s["walk"]), 12, true);
        // Frame 13 is where the emitted flame reaches fighting distance.
        // Damage is dispatched from that visual frame instead of when the
        // attack pose begins.
        Clip(folder, "attack1", Frames(s["attack1"]), 14,
            impactEvent: 1, impactFrame: 13);
        Clip(folder, "attack2", Frames(s["attack1"]), 17,
            impactEvent: 2, impactFrame: 13);
        Clip(folder, "hit", Frames(s["hit"]), 10);
        Clip(folder, "death", Frames(s["death"]), 10);
        Clip(folder, "jump", One(s["idle"], 0), 10);
        Clip(folder, "defend", One(s["idle"], 6), 10, true);
    }

    static Sprite[] Frames(Sheet sheet) => AssetDatabase.LoadAllAssetsAtPath(sheet.Path)
        .OfType<Sprite>()
        .OrderBy(sprite => FrameNumber(sprite.name))
        .ToArray();

    static Sprite[] One(Sheet sheet, int index)
    {
        var sprites = Frames(sheet);
        return new[] { sprites[Mathf.Clamp(index, 0, sprites.Length - 1)] };
    }

    static int FrameNumber(string name)
    {
        var suffix = name.Split('_').Last();
        return int.TryParse(suffix, out var number) ? number : 0;
    }

    static void Clip(string folder, string name, Sprite[] frames, float fps,
        bool loop = false, int impactEvent = 0, int impactFrame = 0)
    {
        if (frames.Length == 0) throw new InvalidOperationException("No frames for " + folder + "/" + name);
        var path = folder + "/" + name + ".anim";
        AssetDatabase.DeleteAsset(path);
        var clip = new AnimationClip { name = name, frameRate = fps };
        var binding = new EditorCurveBinding
        {
            type = typeof(SpriteRenderer),
            path = string.Empty,
            propertyName = "m_Sprite",
        };
        var keys = frames.Select((sprite, index) => new ObjectReferenceKeyframe
        {
            time = index / fps,
            value = sprite,
        }).ToArray();
        AnimationUtility.SetObjectReferenceCurve(clip, binding, keys);
        // A freshly-created AnimationClipSettings defaults stopTime to zero.
        // Passing one directly after SetObjectReferenceCurve overwrote the
        // duration Unity inferred from the keys, leaving every clip frozen on
        // frame zero. Preserve Unity's settings object and set the authored
        // duration explicitly, including one frame interval after the last
        // key like the working fighter clips in this project.
        var settings = AnimationUtility.GetAnimationClipSettings(clip);
        settings.startTime = 0f;
        settings.stopTime = frames.Length / fps;
        settings.loopTime = loop;
        AnimationUtility.SetAnimationClipSettings(clip, settings);
        if (impactEvent > 0)
        {
            AnimationUtility.SetAnimationEvents(clip, new[]
            {
                new AnimationEvent
                {
                    functionName = "AnimationAttackImpact",
                    intParameter = impactEvent,
                    time = Mathf.Min(impactFrame / fps, settings.stopTime - .001f),
                },
            });
        }
        AssetDatabase.CreateAsset(clip, path);
    }

    static void EnsureFolder(string path)
    {
        var parent = System.IO.Path.GetDirectoryName(path)?.Replace('\\', '/');
        var name = System.IO.Path.GetFileName(path);
        if (parent != null && !AssetDatabase.IsValidFolder(path))
            AssetDatabase.CreateFolder(parent, name);
    }
}
