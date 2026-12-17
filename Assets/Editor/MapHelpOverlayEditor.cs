using UnityEditor;
using UnityEditor.Localization;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Tables;
using UnityEngine.SceneManagement;
using HelpStep = MapHelpOverlay.Step;

[InitializeOnLoad]
[CustomEditor(typeof(MapHelpOverlay))]
public sealed class MapHelpOverlayEditor : Editor
{
    private static readonly string[] Steps =
    {
        "Off", "1. Map route", "2. City earnings", "3. Leaderboard button",
        "4. City leaderboard", "5. Play town", "Shop balance", "First shop visit", "Shooting range"
    };

    private static readonly string[] Languages = { "RU", "EN" };
    private static WorldMapPreview previewOwner;
    private static HelpStep previewStep;
    private static int languageIndex;

    static MapHelpOverlayEditor()
    {
        EditorSceneManager.sceneSaving += OnSceneSaving;
        EditorSceneManager.sceneClosing += OnSceneClosing;
        EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
        AssemblyReloadEvents.beforeAssemblyReload += StopPreview;
    }

    public override void OnInspectorGUI()
    {
        var overlay = (MapHelpOverlay)target;
        WorldMapPreview owner = overlay.GetComponentInParent<WorldMapPreview>();
        using (new EditorGUI.DisabledScope(owner == null || EditorApplication.isPlayingOrWillChangePlaymode))
        {
            int selected = previewOwner == owner && owner != null ? (int)previewStep + 1 : 0;
            EditorGUI.BeginChangeCheck();
            int next = EditorGUILayout.Popup("Preview step", selected, Steps);
            languageIndex = EditorGUILayout.Popup("Preview language", languageIndex, Languages);
            if (EditorGUI.EndChangeCheck())
            {
                if (next == 0)
                {
                    if (previewOwner == owner)
                        StopPreview();
                }
                else
                {
                    if (previewOwner != owner)
                        StopPreview();
                    previewOwner = owner;
                    previewStep = (HelpStep)(next - 1);
                    ShowPreview();
                }
            }
        }

        DrawDefaultInspector();
    }

    private static void ShowPreview()
    {
        if (previewOwner == null || EditorApplication.isPlayingOrWillChangePlaymode)
            return;

        string key = MapHelpOverlay.TextKey(previewStep);
        string text = string.Empty;
        if (!string.IsNullOrEmpty(key))
        {
            var collection = LocalizationEditorSettings.GetStringTableCollection(LocalizationTables.TableName);
            var table = collection?.GetTable(new LocaleIdentifier(Languages[languageIndex].ToLowerInvariant())) as StringTable;
            text = table?.GetEntry(key)?.Value ?? key;
        }
        previewOwner.PreviewHelpStep(previewStep, text);
        RepaintViews();
    }

    private static void StopPreview()
    {
        EditorApplication.delayCall -= ShowPreview;
        if (previewOwner == null)
            return;

        previewOwner.ClearHelpPreview();
        previewOwner = null;
        RepaintViews();
    }

    private static void OnSceneSaving(Scene scene, string path)
    {
        if (previewOwner == null || previewOwner.gameObject.scene != scene)
            return;

        previewOwner.ClearHelpPreview();
        EditorApplication.delayCall -= ShowPreview;
        EditorApplication.delayCall += ShowPreview;
    }

    private static void OnSceneClosing(Scene scene, bool removingScene)
    {
        if (previewOwner != null && previewOwner.gameObject.scene == scene)
            StopPreview();
    }

    private static void OnPlayModeStateChanged(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.ExitingEditMode)
            StopPreview();
    }

    private static void RepaintViews()
    {
        EditorApplication.QueuePlayerLoopUpdate();
        SceneView.RepaintAll();
    }
}
