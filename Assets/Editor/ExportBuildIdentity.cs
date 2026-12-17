using System;
using System.Diagnostics;
using System.IO;
using UnityEditor;
using UnityEditor.Callbacks;
using UnityEngine;

/// Records the source that actually produced the export, including local edits.
public static class ExportBuildIdentity
{
    [Serializable]
    class Identity
    {
        public string sourceRevision, editorVersion, sdk;
        public int combatProtocol = 2;
    }

    static string Git(string arguments)
    {
        var info = new ProcessStartInfo("/usr/bin/git", arguments) {
            WorkingDirectory = Path.GetDirectoryName(Application.dataPath),
            UseShellExecute = false, RedirectStandardOutput = true,
            RedirectStandardError = true, CreateNoWindow = true
        };
        using (var process = Process.Start(info))
        {
            var output = process.StandardOutput.ReadToEnd();
            if (!process.WaitForExit(10000) || process.ExitCode != 0)
                throw new InvalidOperationException("Cannot identify Unity source revision.");
            return output.Trim();
        }
    }

    [PostProcessBuild(999)]
    public static void Record(BuildTarget target, string output)
    {
        if (target != BuildTarget.iOS) return;
        var revision = Git("rev-parse HEAD");
        if (!string.IsNullOrEmpty(Git("status --porcelain --untracked-files=normal"))) revision += "-dirty";
        var identity = new Identity { sourceRevision = revision, editorVersion = Application.unityVersion,
            sdk = PlayerSettings.iOS.sdkVersion == iOSSdkVersion.SimulatorSDK ? "simulator" : "device" };
        File.WriteAllText(Path.Combine(output, "avatarbattle-build.json"), JsonUtility.ToJson(identity, true));
    }
}
