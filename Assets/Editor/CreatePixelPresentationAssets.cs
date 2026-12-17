using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// Deterministic, small pixel atlases. Does not edit any fighter/scene asset.
public static class CreatePixelPresentationAssets
{
    const string Root = "Assets/Resources/Presentation/PixelFX";
    const string Prefabs = "Assets/Presentation/PixelFX/Prefabs";
    const int Size = 48;
    const int Frames = 8;
    static readonly string[] Keys = {
        "knight", "martial_hero", "fantasy_warrior", "medieval_king", "evil_wizard",
        "warrior", "adventurer", "bringer_of_death", "huntress", "samurai",
        "hit_light", "hit_heavy", "block", "parry", "guard_break", "dust",
        "torch", "banner", "mist", "leaf", "soul",
        "special_knight", "special_martial_hero", "special_fantasy_warrior",
        "special_medieval_king", "special_evil_wizard", "special_warrior",
        "special_adventurer", "special_bringer_of_death",
        "special_huntress", "special_samurai"
    };

    [MenuItem("AvatarBattle/Create Pixel Presentation Assets")]
    public static void Create()
    {
        Folder(Root);
        Folder(Prefabs);
        var clips = new List<PixelEffectClip>();
        foreach (var key in Keys)
        {
            string path = Root + "/" + key + ".asset";
            // Preserve anything already authored; rerunning is non-destructive.
            var clip = AssetDatabase.LoadAssetAtPath<PixelEffectClip>(path);
            if (clip == null)
            {
                clip = ScriptableObject.CreateInstance<PixelEffectClip>();
                clip.key = key;
                clip.loop = key == "torch" || key == "banner" || key == "mist" || key == "leaf";
                clip.framesPerSecond = clip.loop ? 10f : key == "soul" ? 10f : key == "bringer_of_death" ? 14f : 20f;
                AssetDatabase.CreateAsset(clip, path);
                var atlas = new Texture2D(Size * Frames, Size, TextureFormat.RGBA32, false);
                atlas.name = key + "_atlas";
                atlas.filterMode = FilterMode.Point;
                atlas.wrapMode = TextureWrapMode.Clamp;
                var pixels = new Color32[Size * Frames * Size];
                for (int frame = 0; frame < Frames; frame++)
                    for (int y = 0; y < Size; y++)
                        for (int x = 0; x < Size; x++)
                            pixels[y * Size * Frames + frame * Size + x] = Pixel(key, frame, x, y);
                atlas.SetPixels32(pixels);
                atlas.Apply(false, false);
                AssetDatabase.AddObjectToAsset(atlas, clip);
                clip.frames = new Sprite[Frames];
                for (int frame = 0; frame < Frames; frame++)
                {
                    var sprite = Sprite.Create(atlas, new Rect(frame * Size, 0, Size, Size),
                        new Vector2(.5f, .5f), 32f, 0, SpriteMeshType.FullRect);
                    sprite.name = key + "_" + frame;
                    AssetDatabase.AddObjectToAsset(sprite, clip);
                    clip.frames[frame] = sprite;
                }
                EditorUtility.SetDirty(clip);
            }
            clips.Add(clip);
            SavePrefab(key, clip, true);
        }
        var poolPrefab = SavePrefab("PooledPixelEffect", null, false);
        var catalog = AssetDatabase.LoadAssetAtPath<PixelEffectCatalog>(Root + "/Catalog.asset");
        if (catalog == null)
        {
            catalog = ScriptableObject.CreateInstance<PixelEffectCatalog>();
            AssetDatabase.CreateAsset(catalog, Root + "/Catalog.asset");
        }
        catalog.clips = clips.ToArray();
        catalog.playerPrefab = poolPrefab;
        EditorUtility.SetDirty(catalog);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log("PIXEL_PRESENTATION_CREATED: special motion clips and arena assets refreshed. Fighter art unchanged.");
    }

    static GameObject SavePrefab(string key, PixelEffectClip clip, bool autoplay)
    {
        string path = Prefabs + "/" + key + ".prefab";
        var existing = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (existing != null) return existing;
        var go = new GameObject(key);
        var visual = go.AddComponent<SpriteRenderer>();
        visual.sortingOrder = 16;
        visual.sprite = clip != null && clip.frames.Length > 0 ? clip.frames[0] : null;
        visual.enabled = clip != null;
        var player = go.AddComponent<PixelEffectPlayer>();
        player.clip = clip;
        player.playOnEnable = autoplay;
        var prefab = PrefabUtility.SaveAsPrefabAsset(go, path);
        UnityEngine.Object.DestroyImmediate(go);
        return prefab;
    }

    static void Folder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        int split = path.LastIndexOf('/');
        string parent = path.Substring(0, split);
        Folder(parent);
        AssetDatabase.CreateFolder(parent, path.Substring(split + 1));
    }

    static Color32 Color(uint rgb, byte alpha = 255) =>
        new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, alpha);

    static uint Palette(string key)
    {
        switch (key)
        {
            case "knight": case "block": return 0x7BCDEB;
            case "martial_hero": case "parry": return 0xF5D06F;
            case "fantasy_warrior": return 0x91E0E8;
            case "medieval_king": return 0xF0A05C;
            case "evil_wizard": return 0xA866D9;
            case "warrior": return 0x73C5B5;
            case "adventurer": return 0xB3D87A;
            case "bringer_of_death": case "soul": return 0xB889E1;
            case "huntress": return 0x83CB85;
            case "samurai": return 0xED8492;
            case "guard_break": return 0xEB695E;
            case "dust": return 0x9B9386;
            case "leaf": return 0x90A98B;
            default: return 0xF5D9A0;
        }
    }

    static Color32 Pixel(string key, int frame, int x, int y)
    {
        if (key.StartsWith("special_", StringComparison.Ordinal))
            return SpecialPixel(key, frame, x, y);
        float t = frame / 7f;
        float px = x - 23.5f, py = y - 23.5f;
        float radius = Mathf.Sqrt(px * px + py * py);
        bool ink = false, highlight = false;
        byte alpha = 255;
        switch (key)
        {
            case "knight": case "warrior":
            {
                float r = 7 + frame * 2;
                ink = Mathf.Abs(radius - r) < 1.5f;
                float shieldWidth = 8 - Mathf.Max(0, -py) * .35f;
                bool shield = Mathf.Abs(px) < shieldWidth && py > -13 && py < 11;
                ink |= shield && (Mathf.Abs(px) > shieldWidth - 2 || py > 8 || py < -10 || Mathf.Abs(px) < 1);
                highlight = py > 3 && (ink || (Mathf.Abs(px) < 2 && Mathf.Abs(py - 3) < 5));
                ink |= highlight;
                break;
            }
            case "bringer_of_death":
            {
                float angle = Mathf.Atan2(py, px);
                float start = -1.1f + t * .8f;
                float end = 1.1f + t * .9f;
                float r = 18 - t * 3;
                ink = radius > r - 4 && radius < r && angle > start && angle < end;
                highlight = radius > r - 1.6f;
                // Three compact spectral faces trail the scythe arc.
                for (int i = 0; i < 3; i++)
                {
                    float sx = -12 + i * 8 - frame;
                    float sy = -10 + i * 5 + Mathf.Sin(t * 5 + i) * 3;
                    bool soul = Mathf.Abs(px - sx) < 3 && Mathf.Abs(py - sy) < 4;
                    bool eye = Mathf.Abs(py - sy - 1) < .6f && Mathf.Abs(px - sx) > .6f;
                    if (soul && !eye) ink = true;
                }
                break;
            }
            case "samurai":
            {
                float diagonal = py - px * .62f;
                float extent = frame < 4 ? 4 + frame * 5 : 24 - (frame - 4) * 3;
                ink = Mathf.Abs(px) < extent && Mathf.Abs(diagonal) < (frame < 4 ? 2.5f : 1.5f);
                highlight = Mathf.Abs(diagonal) < .7f;
                ink |= frame > 2 && frame < 6 && Mathf.Abs(px - 9) < 1.5f && Mathf.Abs(py + 5) < 7;
                break;
            }
            case "huntress":
            {
                float tip = -8 + frame * 4;
                ink = px < tip && px > tip - 27 && Mathf.Abs(py) < 1.8f;
                ink |= px <= tip && px > tip - 7 && Mathf.Abs(py) < (tip - px) * .65f;
                highlight = Mathf.Abs(py) < .7f;
                break;
            }
            case "medieval_king":
            {
                float bottom = 17 - frame * 5;
                ink = Mathf.Abs(px) < 2.5f && py > bottom && py < bottom + 20;
                if (frame >= 4)
                    ink |= Mathf.Abs(py + 15 + Mathf.Abs(px) * .35f) < 1.5f && Mathf.Abs(px) < (frame - 3) * 5;
                highlight = Mathf.Abs(px) < .8f;
                break;
            }
            case "martial_hero":
            {
                for (int i = 0; i < 3; i++)
                {
                    float sx = -13 + Mathf.Repeat(frame * 5 + i * 7, 29);
                    float sy = (i - 1) * 9;
                    ink |= Mathf.Abs(py - sy) < 2 && px < sx && px > sx - 15;
                    ink |= Mathf.Abs(px - sx) < 4 && Mathf.Abs(py - sy) < 4;
                    if (Mathf.Abs(px - sx) < 2 && Mathf.Abs(py - sy - 1) < 2) highlight = true;
                }
                break;
            }
            case "fantasy_warrior": case "adventurer":
            {
                float shift = frame * 2;
                for (int i = 0; i < 4; i++)
                {
                    float lane = (i - 1.5f) * 8;
                    ink |= Mathf.Abs(py - lane - Mathf.Sin((px + shift) * .13f) * 2) < 1.5f
                        && px > -21 + shift * .3f && px < 16 - i * 3;
                }
                highlight = Mathf.Abs(py) < 5;
                break;
            }
            case "evil_wizard": case "torch":
            {
                float height = key == "torch" ? 24 : 35;
                float baseY = key == "torch" ? -6 : -17;
                float flameY = py - baseY;
                float width = (1 - flameY / height) * (key == "torch" ? 9 : 15);
                width += Mathf.Sin(flameY * .55f + frame * .8f) * 2;
                ink = flameY > 0 && flameY < height && Mathf.Abs(px - Mathf.Sin(flameY * .25f + frame) * 2) < width;
                highlight = flameY < height * .55f && Mathf.Abs(px) < width * .45f;
                if (key == "torch")
                {
                    if (py < -7 && py > -21 && Mathf.Abs(px) < 3) return Color(0x695345);
                    if (py < -5 && py > -9 && Mathf.Abs(px) < 10) return Color(0xB59B6D);
                    if (ink) return Color(highlight ? 0xFFE0A0u : py > 7 ? 0xF6B14Au : 0xD87735u);
                }
                break;
            }
            case "block": case "guard_break":
            {
                float offset = key == "guard_break" ? Mathf.Sign(px) * frame * 1.5f : 0;
                float sx = px - offset;
                float w = 10 - Mathf.Max(0, -py) * .4f;
                ink = Mathf.Abs(sx) < w && py > -16 && py < 13 &&
                    (Mathf.Abs(sx) > w - 2 || py > 10 || py < -13);
                ink |= key == "block" && Mathf.Abs(sx) < 1 && Mathf.Abs(py) < 7;
                if (key == "guard_break" && Mathf.Abs(px) < 2 + frame) ink = false;
                highlight = py > 8;
                break;
            }
            case "parry": case "hit_light": case "hit_heavy":
            {
                float angle = Mathf.Atan2(py, px);
                float r = 6 + Mathf.Sin(t * Mathf.PI) * (key == "hit_heavy" ? 16 : 11);
                float star = r * (.35f + .65f * Mathf.Pow(Mathf.Abs(Mathf.Cos(angle * 4)), 7));
                ink = radius < star && radius > frame * .6f;
                if (key == "parry") ink |= Mathf.Abs(radius - (8 + frame * 2)) < 1;
                highlight = radius < r * .45f;
                break;
            }
            case "dust":
            {
                for (int i = 0; i < 5; i++)
                {
                    float sx = (i - 2) * (3 + frame * 1.4f);
                    float sy = -16 + frame * 1.2f + (i % 2) * 3;
                    ink |= new Vector2(px - sx, py - sy).sqrMagnitude < Mathf.Pow(2 + frame * .4f, 2);
                }
                alpha = (byte)(130 - frame * 13);
                break;
            }
            case "banner":
            {
                if (px > -13 && px < -10 && py > -22 && py < 22) return Color(0x80705A);
                if (py > 18 && py < 21 && px > -14 && px < 14) return Color(0xAF9561);
                float wave = Mathf.Sin(py * .2f + frame * Mathf.PI / 4) * 2;
                ink = px > -9 + wave && px < 12 + wave && py < 17 && py > -18 + Mathf.Abs(px - wave) * .4f;
                if (ink) return Color(Mathf.Abs(px - wave) < 1 || py > 14 ? 0xBEA471u : 0x65485Du);
                break;
            }
            case "mist":
            {
                float wave = Mathf.Sin(px * .15f + frame * Mathf.PI / 4) * 2;
                ink = Mathf.Abs(py - wave) < 3 + Mathf.Sin(px * .25f) * 2 && Mathf.Abs(px) < 23;
                alpha = 60;
                break;
            }
            case "leaf":
            {
                float lean = Mathf.Sin(frame * Mathf.PI / 4) * .5f;
                ink = Mathf.Abs(px - py * lean) < 4 - Mathf.Abs(py) * .45f && Mathf.Abs(py) < 8;
                highlight = Mathf.Abs(px - py * lean) < 1;
                break;
            }
            case "soul":
            {
                float sway = Mathf.Sin(frame * Mathf.PI / 4) * 2;
                ink = new Vector2(px, py - 3).sqrMagnitude < 50 ||
                    (py < 3 && py > -14 && Mathf.Abs(px - sway * (-py / 14f)) < 6 + py * .3f);
                bool eye = py > 3 && py < 6 && Mathf.Abs(px) > 1 && Mathf.Abs(px) < 4;
                if (eye) return Color(0x493659);
                highlight = py > 7 || Mathf.Abs(px) < 2;
                break;
            }
        }
        if (!ink) return new Color32(0, 0, 0, 0);
        uint rgb = Palette(key);
        if (highlight)
        {
            var baseColor = Color(rgb, alpha);
            return new Color32((byte)((baseColor.r + 255) / 2), (byte)((baseColor.g + 255) / 2), (byte)((baseColor.b + 255) / 2), alpha);
        }
        return Color(rgb, alpha);
    }

    // Eight-frame weapon motion, deliberately not a floating sigil or icon.
    // All shapes stay in the fighter's own pixel vocabulary: blade edge,
    // shield impact, thrust or restrained flame.
    static Color32 SpecialPixel(string key, int frame, int x, int y)
    {
        float px = x - 23.5f;
        float py = y - 23.5f;
        float t = frame / 7f;
        bool ink = false;
        bool highlight = false;
        float sweep = -17f + frame * 5f;
        uint colour = 0xF3E5C9;
        switch (key)
        {
            case "special_knight":
            case "special_warrior":
            {
                colour = key == "special_knight" ? 0xA9DCE9u : 0x91D7C2u;
                float front = px - sweep;
                ink = Mathf.Abs(front) < 2.4f && Mathf.Abs(py) < 13f - Mathf.Abs(front) * 1.4f;
                ink |= px < sweep && px > sweep - 9 && Mathf.Abs(py) < 2.3f;
                highlight = Mathf.Abs(front) < .8f;
                break;
            }
            case "special_martial_hero":
            {
                colour = 0xF6D58Fu;
                for (int lane = -1; lane <= 1; lane++)
                {
                    float diagonal = py - lane * 8f - (px - sweep) * .42f;
                    ink |= Mathf.Abs(diagonal) < 1.7f && px > sweep - 11 && px < sweep + 13;
                    highlight |= Mathf.Abs(diagonal) < .6f;
                }
                break;
            }
            case "special_fantasy_warrior":
            case "special_adventurer":
            {
                colour = key == "special_fantasy_warrior" ? 0xA7DDE7u : 0xBEDA91u;
                float diagonal = py + (px - sweep) * (key == "special_adventurer" ? .65f : -.5f);
                ink = Mathf.Abs(diagonal) < 2.2f && px > sweep - 17 && px < sweep + 16;
                ink |= Mathf.Abs(diagonal - 7) < 1f && px > sweep - 11 && px < sweep + 8;
                highlight = Mathf.Abs(diagonal) < .8f;
                break;
            }
            case "special_medieval_king":
            {
                colour = 0xF4BD7Du;
                float edge = py - (17f - frame * 5f);
                ink = Mathf.Abs(edge) < 3.2f && Mathf.Abs(px) < 13f;
                ink |= py < 17f - frame * 5f && py > 12f - frame * 5f && Mathf.Abs(px) < 2f;
                highlight = Mathf.Abs(edge) < 1f;
                break;
            }
            case "special_evil_wizard":
            {
                colour = 0xBB8ADF;
                float forward = px - sweep;
                float tongue = Mathf.Sin(py * .31f + frame * .8f) * 2.5f;
                ink = Mathf.Abs(py) < 13 && forward > -8 && forward < 8 &&
                    Mathf.Abs(forward - tongue) < 4f - Mathf.Abs(py) * .18f;
                highlight = Mathf.Abs(forward - tongue) < 1.3f;
                break;
            }
            case "special_bringer_of_death":
            {
                colour = 0xC19DDAu;
                float radius = Mathf.Sqrt(px * px + py * py);
                float angle = Mathf.Atan2(py, px);
                float tip = -1.7f + frame * .47f;
                ink = radius > 14f && radius < 19f &&
                    Mathf.Abs(Mathf.DeltaAngle(angle * Mathf.Rad2Deg, tip * Mathf.Rad2Deg)) < 43f;
                highlight = radius > 17f;
                break;
            }
            case "special_huntress":
            {
                colour = 0xBADEA5u;
                float tip = sweep + 11f;
                ink = px < tip && px > tip - 27f && Mathf.Abs(py) < 1.5f;
                ink |= px > tip - 5f && px < tip + 2f &&
                    Mathf.Abs(py) < (tip + 2f - px) * .63f;
                highlight = Mathf.Abs(py) < .6f;
                break;
            }
            case "special_samurai":
            {
                colour = 0xF2A6A9u;
                float cut = py - (px - sweep) * .72f;
                ink = Mathf.Abs(cut) < 2f && px > sweep - 15f && px < sweep + 15f;
                highlight = Mathf.Abs(cut) < .65f;
                break;
            }
        }
        if (!ink) return new Color32(0, 0, 0, 0);
        byte alpha = (byte)(255 - Mathf.Max(0, frame - 4) * 38);
        if (!highlight) return Color(colour, alpha);
        var baseColour = Color(colour, alpha);
        return new Color32((byte)((baseColour.r + 255) / 2),
            (byte)((baseColour.g + 255) / 2),
            (byte)((baseColour.b + 255) / 2), alpha);
    }
}
