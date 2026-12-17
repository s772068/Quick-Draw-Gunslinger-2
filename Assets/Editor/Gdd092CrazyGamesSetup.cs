using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Profile;
using UnityEditor.Build.Reporting;
using UnityEngine;

/// <summary>
/// GDD 0.92: WebGL template without Yandex SDK + Brotli for CrazyGames.
/// </summary>
public static class Gdd092CrazyGamesSetup
{
    [MenuItem("QDG2/WebGL Platform/VK Games")]
    public static void ApplyVkGames()
    {
        PlayerSettings.WebGL.template = "PROJECT:QDG2_VK";
        PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Gzip;
        PlayerSettings.WebGL.decompressionFallback = true;
        PlayerSettings.WebGL.dataCaching = true;
        Debug.Log("VK Games WebGL: template QDG2_VK, Gzip, decompression fallback on.");
    }

    [MenuItem("QDG2/WebGL Platform/CrazyGames")]
    public static void Apply()
    {
        PlayerSettings.WebGL.template = "PROJECT:QDG2_CG";
        PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Brotli;
        PlayerSettings.WebGL.decompressionFallback = false;
        PlayerSettings.WebGL.dataCaching = true;
        Debug.Log("CrazyGames WebGL: template QDG2_CG, Brotli, decompression fallback off.");
    }

    [MenuItem("QDG2/WebGL Platform/Yandex Games")]
    public static void RestoreYandex()
    {
        PlayerSettings.WebGL.template = "PROJECT:QDG2";
        PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Gzip;
        PlayerSettings.WebGL.decompressionFallback = true;
        PlayerSettings.WebGL.dataCaching = true;
        Debug.Log("Restored Yandex WebGL: template QDG2, Gzip.");
    }
}

// Keep version and scene settings shared. Only the portal settings vary by profile.
[InitializeOnLoad]
internal sealed class WebPortalBuildSettings : IPreprocessBuildWithReport
{
    private static BuildProfile lastProfile;

    static WebPortalBuildSettings()
    {
        EditorApplication.update += CheckProfile;
    }

    private static void CheckProfile()
    {
        if (EditorApplication.isCompiling || EditorApplication.isUpdating || BuildPipeline.isBuildingPlayer)
            return;

        var profile = BuildProfile.GetActiveBuildProfile();
        if (profile == lastProfile)
            return;

        lastProfile = profile;
        ApplyProfile(profile);
    }

    public int callbackOrder => -1000;

    public void OnPreprocessBuild(BuildReport report)
    {
        // Recheck in case global Player Settings were edited after switching.
        if (report.summary.platform == BuildTarget.WebGL && !NewgroundsBuild.IsBuilding)
            ApplyProfile(BuildProfile.GetActiveBuildProfile());
    }

    private static void ApplyProfile(BuildProfile profile)
    {
        if (!profile)
            return;

        switch (AssetDatabase.GetAssetPath(profile))
        {
            case "Assets/Settings/Build Profiles/Yandex - Fast.asset":
            case "Assets/Settings/Build Profiles/Yandex - Release.asset":
                Gdd092CrazyGamesSetup.RestoreYandex();
                break;
            case "Assets/Settings/Build Profiles/CrazyGames - Fast.asset":
            case "Assets/Settings/Build Profiles/CrazyGames - Release.asset":
                Gdd092CrazyGamesSetup.Apply();
                break;
        }
    }
}
