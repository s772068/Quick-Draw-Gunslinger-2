using UnityEditor;
using UnityEngine;

/// <summary>
/// GDD 0.92: WebGL template without Yandex SDK + Brotli for CrazyGames.
/// </summary>
public static class Gdd092CrazyGamesSetup
{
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
        Debug.Log("Restored Yandex WebGL: template QDG2, Gzip.");
    }
}
