using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;
#endif

[ExecuteAlways]
[DefaultExecutionOrder(100)]
[DisallowMultipleComponent]
[RequireComponent(typeof(RectTransform))]
public sealed class WorldMapViewport : MonoBehaviour
{
    private static readonly Vector2 LandscapeSize = new Vector2(1600f, 900f);
    private const DrivenTransformProperties LayoutProperties =
        DrivenTransformProperties.AnchoredPosition | DrivenTransformProperties.SizeDelta | DrivenTransformProperties.Scale;

    [SerializeField] private RectTransform sideBackground;
    [SerializeField] private Image menuBackground;
    [SerializeField] private Sprite landscapeMenuBackground;
    [SerializeField] private Image worldMapBackground;
    [SerializeField] private Sprite landscapeWorldMapBackground;
    [SerializeField] private WorldMapRoad landscapeRoad;
    [Tooltip("Landscape position, size and scale. Editing a Rect Transform in Landscape updates its entry.")]
    [SerializeField] private RectLayout[] landscapeLayout = Array.Empty<RectLayout>();

    private RectTransform viewport;
    private Canvas canvas;
    private DrivenRectTransformTracker tracker;
    private Vector2 portraitSize;
    private Vector3 portraitScale;
    private bool portraitRoadEnabled;
    private Dictionary<RectTransform, RectLayout> portraitLayout;
    private readonly HashSet<RectTransform> landscapeTargets = new();

#if UNITY_EDITOR
    private bool editorPreviewSuspended;
    private bool refreshLandscapeLayout;
#endif

    [Serializable]
    private struct RectLayout
    {
        public RectTransform target;
        public Vector2 position;
        public Vector2 size;
        public Vector3 scale;

        public RectLayout(RectTransform target)
        {
            this = default;
            this.target = target;
            if (target == null)
                return;

            position = target.anchoredPosition;
            size = target.sizeDelta;
            scale = target.localScale;
        }

        public void Apply()
        {
            if (target == null)
                return;

            if (target.anchoredPosition != position)
                target.anchoredPosition = position;
            if (target.sizeDelta != size)
                target.sizeDelta = size;
            if (target.localScale != scale)
                target.localScale = scale;
        }

        public bool HasSameLayout(RectLayout other) =>
            position == other.position && size == other.size && scale == other.scale;
    }

    private void OnEnable()
    {
        viewport = (RectTransform)transform;
        canvas = viewport.GetComponentInParent<Canvas>();
        if (canvas == null || sideBackground == null)
            return;

        Vector3 scale = viewport.localScale;
        if (scale.x == 0f || scale.y == 0f)
            viewport.localScale = Vector3.one;

        UpdateTrackedRects();
        Canvas.preWillRenderCanvases += Fit;
#if UNITY_EDITOR
        if (!Application.IsPlaying(gameObject))
        {
            EditorSceneManager.sceneSaving += OnEditorSceneSaving;
            EditorApplication.playModeStateChanged += OnEditorPlayModeStateChanged;
            AssemblyReloadEvents.beforeAssemblyReload += SuspendEditorPreview;
            Undo.postprocessModifications += RecordLandscapeEdits;
            Undo.undoRedoPerformed += InvalidateLandscapePreview;
        }
#endif
    }

    private void OnDisable()
    {
        Canvas.preWillRenderCanvases -= Fit;
#if UNITY_EDITOR
        EditorSceneManager.sceneSaving -= OnEditorSceneSaving;
        EditorApplication.playModeStateChanged -= OnEditorPlayModeStateChanged;
        AssemblyReloadEvents.beforeAssemblyReload -= SuspendEditorPreview;
        EditorApplication.delayCall -= ResumeEditorPreview;
        Undo.postprocessModifications -= RecordLandscapeEdits;
        Undo.undoRedoPerformed -= InvalidateLandscapePreview;
        editorPreviewSuspended = false;
#endif
        RestorePortrait();
        tracker.Clear();
    }

    private void Fit()
    {
        if (canvas == null || sideBackground == null || canvas.scaleFactor <= 0f)
            return;
#if UNITY_EDITOR
        if (editorPreviewSuspended)
            return;
#endif

        // CanvasScaler updates in the same render pass, before this component.
        Vector2 size = canvas.pixelRect.size / canvas.scaleFactor;
        if (size.x <= 0f || size.y <= 0f)
            return;

        bool useLandscape = landscapeLayout.Length > 0 && size.x > size.y;
        if (portraitLayout != null && !useLandscape)
        {
#if UNITY_EDITOR
            if (!Application.IsPlaying(gameObject))
                Undo.FlushUndoRecordObjects();
#endif
            RestorePortrait();
        }

        if (useLandscape)
        {
            if (portraitLayout == null)
                EnterLandscape();
#if UNITY_EDITOR
            else if (!Application.IsPlaying(gameObject) && refreshLandscapeLayout)
                ApplyLandscapeLayout();
#endif
        }

        float fit = useLandscape
            ? Mathf.Min(size.x / LandscapeSize.x, size.y / LandscapeSize.y)
            : 1f;
        if (useLandscape && viewport.localScale != portraitScale * fit)
            viewport.localScale = portraitScale * fit;

        Vector2 margin = Vector2.Max(Vector2.zero, (size - viewport.sizeDelta * fit) * .5f);
        Vector2 position = new Vector2(Mathf.Floor(margin.x), -Mathf.Floor(margin.y));
        Vector2 backgroundSize = new Vector2(Mathf.Ceil(size.x), Mathf.Ceil(size.y));
        if (viewport.anchoredPosition != position)
            viewport.anchoredPosition = position;
        if (sideBackground.sizeDelta != backgroundSize)
            sideBackground.sizeDelta = backgroundSize;
    }

    private void EnterLandscape()
    {
        portraitSize = viewport.sizeDelta;
        portraitScale = viewport.localScale;
        portraitLayout = new Dictionary<RectTransform, RectLayout>();
#if UNITY_EDITOR
        if (!Application.IsPlaying(gameObject))
            foreach (RectTransform rect in viewport.GetComponentsInChildren<RectTransform>(true))
                if (IsLayoutTarget(rect))
                    portraitLayout.Add(rect, new RectLayout(rect));
#endif
        UpdateTrackedRects();
        viewport.sizeDelta = LandscapeSize;
        if (landscapeRoad != null)
        {
            portraitRoadEnabled = landscapeRoad.enabled;
            landscapeRoad.enabled = true;
        }
        ApplyLandscapeLayout();
    }

    private void ApplyLandscapeLayout()
    {
#if UNITY_EDITOR
        refreshLandscapeLayout = false;
#endif
        RestoreLandscapeTargets();
        foreach (RectLayout rect in landscapeLayout)
        {
            if (!IsLayoutTarget(rect.target))
                continue;

            RememberPortraitLayout(rect.target);
            landscapeTargets.Add(rect.target);
            rect.Apply();
        }
        if (menuBackground != null)
            menuBackground.overrideSprite = landscapeMenuBackground;
        if (worldMapBackground != null)
            worldMapBackground.overrideSprite = landscapeWorldMapBackground;
    }

    private void RestorePortrait()
    {
        if (portraitLayout == null)
            return;

        viewport.sizeDelta = portraitSize;
        viewport.localScale = portraitScale;
        RestoreLandscapeTargets();
        portraitLayout = null;
        if (menuBackground != null)
            menuBackground.overrideSprite = null;
        if (worldMapBackground != null)
            worldMapBackground.overrideSprite = null;
        if (landscapeRoad != null)
            landscapeRoad.enabled = portraitRoadEnabled;
        UpdateTrackedRects();
    }

    private bool IsLayoutTarget(RectTransform rect) =>
        rect != null && rect != viewport && rect.IsChildOf(viewport);

    private void RememberPortraitLayout(RectTransform rect)
    {
        if (!portraitLayout.ContainsKey(rect))
            portraitLayout.Add(rect, new RectLayout(rect));
    }

    private void RestoreLandscapeTargets()
    {
        foreach (RectTransform target in landscapeTargets)
            portraitLayout[target].Apply();
        landscapeTargets.Clear();
    }

    private void UpdateTrackedRects()
    {
        tracker.Clear();
        tracker.Add(this, viewport, portraitLayout == null
            ? DrivenTransformProperties.AnchoredPosition
            : LayoutProperties);
        tracker.Add(this, sideBackground, DrivenTransformProperties.SizeDelta);
    }

#if UNITY_EDITOR
    private void OnValidate() => refreshLandscapeLayout = true;

    private void InvalidateLandscapePreview()
    {
        refreshLandscapeLayout = true;
        EditorApplication.QueuePlayerLoopUpdate();
    }

    private UndoPropertyModification[] RecordLandscapeEdits(UndoPropertyModification[] modifications)
    {
        if (portraitLayout == null || Application.IsPlaying(gameObject))
            return modifications;

        var remaining = new List<UndoPropertyModification>(modifications.Length);
        var changed = new HashSet<RectTransform>();
        foreach (UndoPropertyModification modification in modifications)
        {
            PropertyModification value = modification.currentValue;
            if (value?.target is RectTransform rect && IsLayoutTarget(rect) && IsLayoutProperty(value.propertyPath))
            {
                changed.Add(rect);
                continue;
            }
            remaining.Add(modification);
        }

        bool recorded = false;
        foreach (RectTransform rect in changed)
        {
            int index = Array.FindIndex(landscapeLayout, entry => entry.target == rect);
            RectLayout edited = new RectLayout(rect);
            RectLayout original = index >= 0 ? landscapeLayout[index] : portraitLayout.GetValueOrDefault(rect);
            if (original.target != null && original.HasSameLayout(edited))
                continue;

            // Undo the stored override rather than the transient RectTransform values.
            if (!recorded)
            {
                Undo.RegisterCompleteObjectUndo(this, "Edit Landscape Layout");
                recorded = true;
            }

            RememberPortraitLayout(rect);
            landscapeTargets.Add(rect);
            if (index < 0)
            {
                index = landscapeLayout.Length;
                Array.Resize(ref landscapeLayout, index + 1);
            }
            landscapeLayout[index] = edited;
        }

        return changed.Count == 0 ? modifications : remaining.ToArray();
    }

    private static bool IsLayoutProperty(string path) =>
        path.StartsWith("m_AnchoredPosition.", StringComparison.Ordinal) ||
        path.StartsWith("m_SizeDelta.", StringComparison.Ordinal) ||
        path.StartsWith("m_LocalScale.", StringComparison.Ordinal) ||
        path == "m_LocalPosition.x" || path == "m_LocalPosition.y";

    private void OnEditorSceneSaving(Scene scene, string path)
    {
        if (scene != gameObject.scene)
            return;

        SuspendEditorPreview();
        EditorApplication.delayCall += ResumeEditorPreview;
    }

    private void OnEditorPlayModeStateChanged(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.ExitingEditMode)
            SuspendEditorPreview();
        else if (state == PlayModeStateChange.EnteredEditMode)
            ResumeEditorPreview();
    }

    private void SuspendEditorPreview()
    {
        if (portraitLayout != null)
            Undo.FlushUndoRecordObjects();
        editorPreviewSuspended = true;
        RestorePortrait();
    }

    private void ResumeEditorPreview()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            return;

        editorPreviewSuspended = false;
        EditorApplication.QueuePlayerLoopUpdate();
        SceneView.RepaintAll();
    }
#endif
}
