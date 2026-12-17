using UnityEditor;
using UnityEngine;

/// Keeps long music out of decoded memory while leaving short combat sounds
/// preloaded for frame-accurate playback.
public sealed class BattleAudioImporter : AssetPostprocessor
{
    void OnPreprocessAudio()
    {
        if (!assetPath.StartsWith("Assets/Resources/Audio/")) return;

        var importer = (AudioImporter)assetImporter;
        var settings = importer.defaultSampleSettings;

        if (assetPath.StartsWith("Assets/Resources/Audio/music/"))
        {
            settings.loadType = AudioClipLoadType.Streaming;
            settings.compressionFormat = AudioCompressionFormat.Vorbis;
            settings.quality = 0.72f;
            settings.preloadAudioData = false;
            importer.loadInBackground = true;
        }
        else
        {
            settings.loadType = AudioClipLoadType.DecompressOnLoad;
            settings.preloadAudioData = true;
            importer.loadInBackground = false;
            importer.forceToMono = true;
        }

        importer.defaultSampleSettings = settings;
    }
}
