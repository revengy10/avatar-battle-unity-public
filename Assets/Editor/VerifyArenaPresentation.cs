using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// Non-destructive batch smoke check. Opens but never saves the game scene.
[InitializeOnLoad]
public static class VerifyArenaPresentation
{
    const string Pending = "AvatarBattle.PresentationCheck";
    static double readyAt;

    static VerifyArenaPresentation()
    {
        if (SessionState.GetBool(Pending, false))
        {
            readyAt = EditorApplication.timeSinceStartup + 3;
            EditorApplication.update += Capture;
        }
    }

    public static void Run()
    {
        EditorSceneManager.OpenScene("Assets/Scenes/SampleScene.unity");
        SessionState.SetBool(Pending, true);
        readyAt = EditorApplication.timeSinceStartup + 5;
        EditorApplication.update -= Capture;
        EditorApplication.update += Capture;
        EditorApplication.EnterPlaymode();
    }

    static void Capture()
    {
        if (!EditorApplication.isPlaying || EditorApplication.timeSinceStartup < readyAt) return;
        EditorApplication.update -= Capture;
        SessionState.SetBool(Pending, false);
        try
        {
            var camera = Camera.main;
            camera.aspect = 844f / 390f;
            var hero = GameObject.Find("hero").transform;
            var position = hero.position;
            if (GameObject.Find("Moonlit temple") == null) throw new Exception("Painted arena did not load");
            ArenaPresentation.Impact(hero, true, false);
            if (hero.position != position) throw new Exception("Presentation moved fighter");
            var target = new RenderTexture(1688, 780, 24);
            camera.targetTexture = target;
            camera.Render();
            RenderTexture.active = target;
            var image = new Texture2D(1688, 780, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, 1688, 780), 0, 0);
            image.Apply();
            string output = Environment.GetEnvironmentVariable("AVATARBATTLE_PREVIEW_PATH");
            if (!string.IsNullOrEmpty(output)) File.WriteAllBytes(output, image.EncodeToPNG());
            camera.targetTexture = null;
            RenderTexture.active = null;
            UnityEngine.Object.DestroyImmediate(image);
            UnityEngine.Object.DestroyImmediate(target);
            VerifyImportedEffects(hero);
            Debug.Log("ARENA_PRESENTATION_VERIFIED: asset loaded; fighter position preserved; frame rendered.");
            EditorApplication.Exit(0);
        }
        catch (Exception error)
        {
            Debug.LogException(error);
            EditorApplication.Exit(1);
        }
    }
    [MenuItem("Avatar Battle/Verify Current Combat Effects")]
    public static void VerifyCurrentEffects()
    {
        VerifyImportedEffects(GameObject.Find("hero").transform);
    }

    static void VerifyImportedEffects(Transform hero)
    {
        var catalog = Resources.Load<PixelEffectCatalog>("Presentation/BattleEffects");
        var arena = UnityEngine.Object.FindAnyObjectByType<PixelArenaEffects>();
        if (catalog == null)
            throw new InvalidOperationException("Imported battle effect catalog is missing");
        foreach (var clip in catalog.clips)
        {
            if (clip == null || clip.loop || clip.Duration <= 0)
                throw new InvalidOperationException("Missing or non-finite combat effect");
            foreach (var sprite in clip.frames)
                if (sprite == null || sprite.texture.filterMode != FilterMode.Point)
                    throw new InvalidOperationException("Invalid frame in " + clip.key);
        }

        var target = GameObject.Find("enemy").transform;
        string[] styles = { "knight", "martial_hero", "fantasy_warrior", "medieval_king",
            "evil_wizard", "warrior", "adventurer", "bringer_of_death", "huntress", "samurai" };
        var switcher = hero.GetComponent<FighterSwitcher>();
        var commands = hero.GetComponent<HeroCommands>();
        var originalPosition = target.position;
        foreach (int side in new[] { -1, 1 })
        {
            target.position = hero.position + Vector3.right * side * 2;
            foreach (var style in styles)
            {
                switcher.Use(style);
                commands.Command("guard:1");
                string cue = "guard_full";
                Camera.main.Render();
                bool visible = false;
                foreach (var player in arena.GetComponentsInChildren<PixelEffectPlayer>())
                {
                    var sprite = player.GetComponent<SpriteRenderer>();
                    if (player.Playing && player.clip == catalog.Find(cue) && sprite.enabled &&
                        sprite.isVisible)
                        visible = true;
                }
                if (!visible) throw new InvalidOperationException("Guard cue missing: " + style);
                commands.Command("guard:0");
                if (!arena.Ability(hero, target, style, true))
                    throw new InvalidOperationException("Combat effect failed to emit for " + style);
                if (style == "bringer_of_death") {
                    arena.SoulReturn(target);
                    VerifyEmitted(arena, catalog, "soul_return");
                } else VerifyEmitted(arena, catalog, "special_" + style);
            }
        }
        target.position = originalPosition;
        switcher.Use("knight");
        arena.Impact(hero, false, true);
        switcher.Use("samurai");
        arena.Impact(hero, false, true);
        arena.Impact(hero, false, false);
        arena.Impact(hero, true, false);
        arena.Parry(hero);
        arena.SoulReturn(target);
        foreach (var key in new[] { "hit_light", "hit_heavy", "block_shield", "block", "parry", "soul_return" })
            VerifyEmitted(arena, catalog, key);
        Debug.Log("PATCH_PIXEL_FX_VERIFIED: " + catalog.clips.Length + " clips, 10 fighter releases and shared contacts.");
    }

    static void VerifyEmitted(PixelArenaEffects arena, PixelEffectCatalog catalog, string key)
    {
        var expected = catalog.Find(key);
        foreach (var player in arena.GetComponentsInChildren<PixelEffectPlayer>())
            if (expected != null && player.Playing && player.clip == expected) return;
        throw new InvalidOperationException("An imported effect was expected for " + key);
    }

}
