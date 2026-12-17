using System;
using System.IO;
using UnityEditor;
using UnityEditor.AssetImporters;
using UnityEngine;

[ScriptedImporter(1, "patchfx")]
public sealed class PatchPixelEffectImporter : ScriptedImporter
{
    internal const string TextureFolder = "Assets/Presentation/PatchPixelFX/";

    [Serializable]
    sealed class Manifest
    {
        public Entry[] clips;
    }

    [Serializable]
    sealed class Entry
    {
        public string key;
        public int width, height, columns, count;
        public float fps, pixelsPerUnit, pivotX, pivotY;
    }

    public override void OnImportAsset(AssetImportContext context)
    {
        var manifest = JsonUtility.FromJson<Manifest>(File.ReadAllText(context.assetPath));
        var catalog = ScriptableObject.CreateInstance<PixelEffectCatalog>();
        catalog.name = "Patch Battle Effects";
        catalog.clips = new PixelEffectClip[manifest.clips.Length];
        for (int index = 0; index < manifest.clips.Length; index++)
        {
            var entry = manifest.clips[index];
            string path = TextureFolder + entry.key + ".png";
            context.DependsOnArtifact(path);
            var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (texture == null)
                throw new InvalidDataException("Missing PixelFX atlas: " + path);

            var clip = ScriptableObject.CreateInstance<PixelEffectClip>();
            clip.name = entry.key;
            clip.key = entry.key;
            clip.framesPerSecond = entry.fps;
            clip.frames = new Sprite[entry.count];
            for (int frame = 0; frame < entry.count; frame++)
            {
                int x = frame % entry.columns * (entry.width + 2) + 1;
                int y = texture.height - (frame / entry.columns * (entry.height + 2) + 1 + entry.height);
                var sprite = Sprite.Create(texture, new Rect(x, y, entry.width, entry.height),
                    new Vector2(entry.pivotX, entry.pivotY), entry.pixelsPerUnit, 0, SpriteMeshType.FullRect);
                sprite.name = entry.key + "_" + frame;
                context.AddObjectToAsset(sprite.name, sprite);
                clip.frames[frame] = sprite;
            }
            context.AddObjectToAsset(entry.key, clip);
            catalog.clips[index] = clip;
        }
        context.AddObjectToAsset("catalog", catalog);
        context.SetMainObject(catalog);
    }
}

public sealed class PatchPixelTextureSettings : AssetPostprocessor
{
    void OnPreprocessTexture()
    {
        if (!assetPath.StartsWith(PatchPixelEffectImporter.TextureFolder, StringComparison.Ordinal)) return;
        var importer = (TextureImporter)assetImporter;
        importer.textureType = TextureImporterType.Default;
        importer.npotScale = TextureImporterNPOTScale.None;
        importer.textureCompression = TextureImporterCompression.Uncompressed;
        importer.filterMode = FilterMode.Point;
        importer.wrapMode = TextureWrapMode.Clamp;
        importer.mipmapEnabled = false;
        importer.alphaIsTransparency = true;
    }
}
