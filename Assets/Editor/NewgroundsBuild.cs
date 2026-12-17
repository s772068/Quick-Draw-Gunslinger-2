using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

public static class NewgroundsBuild
{
    internal static bool IsBuilding { get; private set; }

    [MenuItem("QDG2/WebGL Platform/Build Newgrounds ZIP")]
    public static void Build()
    {
        var template = PlayerSettings.WebGL.template;
        var compression = PlayerSettings.WebGL.compressionFormat;
        var fallback = PlayerSettings.WebGL.decompressionFallback;
        var folder = DateTime.Now.ToString("yyyyMMdd-HHmmssfff");
        var output = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Builds", "Newgrounds", folder));
        var site = Path.Combine(output, "WebGL");
        Directory.CreateDirectory(output);

        try
        {
            IsBuilding = true;
            PlayerSettings.WebGL.template = "PROJECT:QDG2_NG";
            PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Gzip;
            PlayerSettings.WebGL.decompressionFallback = true;

            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = EditorBuildSettings.scenes.Where(scene => scene.enabled).Select(scene => scene.path).ToArray(),
                locationPathName = site,
                target = BuildTarget.WebGL,
                extraScriptingDefines = new[] { "NEWGROUNDS" },
            });
            if (report.summary.result != BuildResult.Succeeded)
                throw new BuildFailedException($"Newgrounds WebGL build {report.summary.result}.");
        }
        finally
        {
            IsBuilding = false;
            PlayerSettings.WebGL.template = template;
            PlayerSettings.WebGL.compressionFormat = compression;
            PlayerSettings.WebGL.decompressionFallback = fallback;
        }

        var zip = Path.Combine(output, "Newgrounds.zip");
        ZipFile.CreateFromDirectory(site, zip, System.IO.Compression.CompressionLevel.Fastest, includeBaseDirectory: false);
        Debug.Log($"Newgrounds ZIP created at {zip}");
    }
}
