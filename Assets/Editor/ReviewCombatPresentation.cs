using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// Repeatable visual evidence for the animation lab; never saves the open scene.
public static class ReviewCombatPresentation
{
    [MenuItem("Avatar Battle/Review Combat Presentation")]
    public static void Run()
    {
        ConfigureSpecialAttacks.Apply();
        var folder = Path.GetFullPath("Library/CombatPresentationReview");
        Directory.CreateDirectory(folder);
        var shader = Resources.Load<Shader>("Presentation/LivingBackdrop");
        if (shader == null) throw new InvalidOperationException("Backdrop shader missing");
        var material = new Material(shader);
        try
        {
            var themes = new[] { "temple-night", "cursed-forest", "ember-valley" };
            for (int theme = 0; theme < themes.Length; theme++)
            {
                material.SetFloat("_Theme", theme);
                var image = Resources.Load<Texture2D>("Presentation/" + themes[theme]);
                var before = Backdrop(image, material, 0, folder + "/" + themes[theme] + "-0.png");
                var after = Backdrop(image, material, 8, folder + "/" + themes[theme] + "-8.png");
                long moving = 0, floor = 0;
                for (int i = 0; i < before.Length; i++) {
                    int delta = Mathf.Abs(before[i].r-after[i].r) + Mathf.Abs(before[i].g-after[i].g) + Mathf.Abs(before[i].b-after[i].b);
                    if (delta > 2) { moving++; if (i / 836 < 140) floor++; }
                }
                if (moving < 30 || floor > 0) throw new InvalidOperationException("Invalid motion mask: " + themes[theme] + " moving=" + moving + " floor=" + floor);
                Debug.Log("Backdrop motion verified: " + themes[theme] + " changing pixels=" + moving + ", floor unchanged");
            }
            foreach (var message in ShaderUtil.GetShaderMessages(shader))
                if (message.severity.ToString() == "Error") throw new InvalidOperationException(message.message);
            var catalog = JsonUtility.FromJson<AbilityProfileCatalog>(Resources.Load<TextAsset>("Combat/ability_profiles").text);
            foreach (var profile in catalog.profiles)
            {
                var name = profile.key == "martial_hero" ? "martial" : profile.key;
                var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/Animations/" + name + "/special.anim");
                var contacts = AnimationUtility.GetAnimationEvents(clip);
                if (contacts.Length != profile.clips.Length || contacts.Any(e => e.functionName != "AnimationSpecialImpact" || e.time <= 0 || e.time >= clip.length))
                    throw new InvalidOperationException("Invalid special contacts: " + name);
                if (profile.key == "bringer_of_death" || profile.key == "samurai" || profile.key == "martial_hero")
                    Poses(clip, profile, folder);
            }
            Debug.Log("Combat presentation review complete: " + folder);
        }
        finally { UnityEngine.Object.DestroyImmediate(material); }
    }

    static Color32[] Backdrop(Texture2D source, Material material, float time, string path)
    {
        material.SetFloat("_MotionTime", time);
        var rt = RenderTexture.GetTemporary(836,470,0,RenderTextureFormat.ARGB32);
        var previous = RenderTexture.active;
        var readback = new Texture2D(836,470,TextureFormat.RGB24,false);
        try {
            Graphics.Blit(source, rt, material);
            RenderTexture.active = rt;
            readback.ReadPixels(new Rect(0,0,836,470),0,0);
            readback.Apply();
            File.WriteAllBytes(path,readback.EncodeToPNG());
            return readback.GetPixels32();
        } finally {
            RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(rt);
            UnityEngine.Object.DestroyImmediate(readback);
        }
    }

    static void Poses(AnimationClip clip, AbilityProfile profile, string folder)
    {
        var fighter = new GameObject("Preview fighter", typeof(SpriteRenderer));
        var cameraObject = new GameObject("Preview camera", typeof(Camera));
        fighter.layer = 30;
        var renderer = fighter.GetComponent<SpriteRenderer>();
        var spriteMaterial = new Material(Shader.Find("Sprites/Default"));
        renderer.sharedMaterial = spriteMaterial;
        fighter.transform.localScale = Vector3.one * 4;
        var camera = cameraObject.GetComponent<Camera>();
        camera.enabled = false; camera.orthographic = true; camera.orthographicSize = 1.8f;
        camera.cullingMask = 1 << 30;
        camera.backgroundColor = new Color(.06f,.08f,.10f); camera.clearFlags = CameraClearFlags.SolidColor;
        camera.transform.position = new Vector3(0,1.15f,-10);
        var rt = RenderTexture.GetTemporary(360,360,24);
        camera.targetTexture = rt;
        var previous = RenderTexture.active;
        var image = new Texture2D(360,360,TextureFormat.RGB24,false);
        try {
            float hit = AnimationUtility.GetAnimationEvents(clip)[0].time;
            var times = new[] { 0f, profile.preparation * .8f, hit, hit + .1f, clip.length - .1f };
            for (int i=0; i<times.Length; i++) {
                var binding = AnimationUtility.GetObjectReferenceCurveBindings(clip)
                    .First(b => b.type == typeof(SpriteRenderer) && b.propertyName == "m_Sprite");
                renderer.sprite = AnimationUtility.GetObjectReferenceCurve(clip, binding)
                    .Last(f => f.time <= times[i]).value as Sprite;
                if (renderer.sprite == null) throw new InvalidOperationException("Missing sampled pose " + profile.key);
                var bounds = renderer.bounds;
                camera.orthographicSize = Mathf.Max(bounds.extents.x, bounds.extents.y) * 1.15f;
                camera.transform.position = bounds.center + new Vector3(0,0,-10);
                camera.Render(); RenderTexture.active = rt;
                image.ReadPixels(new Rect(0,0,360,360),0,0); image.Apply();
                File.WriteAllBytes(folder + "/" + profile.key + "-pose-" + i + ".png",image.EncodeToPNG());
            }
        } finally {
            RenderTexture.active = previous; camera.targetTexture = null;
            RenderTexture.ReleaseTemporary(rt);
            UnityEngine.Object.DestroyImmediate(image);
            UnityEngine.Object.DestroyImmediate(spriteMaterial);
            UnityEngine.Object.DestroyImmediate(cameraObject);
            UnityEngine.Object.DestroyImmediate(fighter);
        }
    }

    public static void ExportSimulator()
    {
        Run();
        ProjectExporterBatchmode.ExportProjectIosSimulator();
    }
}
