using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

/// <summary>Safe-area layout for the menu and duel. The prefabs author the portrait geometry.</summary>
[DefaultExecutionOrder(-30)]
[RequireComponent(typeof(RectTransform))]
public sealed partial class GalleryView : MonoBehaviour
{
    [Serializable]
    private struct Caption
    {
        public Text label;
        public string key;
    }

    [SerializeField] private Sprite[] variants;
    [SerializeField] private Caption[] captions;
    [SerializeField] private RectTransform[] fullScreen;
    [SerializeField] private Sprite wideMenu;

    private readonly Dictionary<string, Sprite> sprites = new();
    private readonly Dictionary<string, RectTransform> parts = new();
    private RectTransform stage;
    private RectTransform canvas;
    private CanvasScaler scaler;
    private Vector2 portraitResolution;
    private RectTransform backdrop;
    private RectTransform footer;
    private RectTransform trail;
    private Rect lastSafe;
    private Vector2 lastSize;
    private Vector2Int lastScreen;
    private Sprite resultArt;

    internal RectTransform Part(string path)
    {
        if (!parts.TryGetValue(path, out var part))
        {
            part = (RectTransform)transform.Find(path);
            if (!part)
                throw new MissingReferenceException($"{name} is missing {path}");
            parts.Add(path, part);
        }
        return part;
    }

    internal T Get<T>(string path) where T : Component => Part(path).GetComponent<T>();
    internal Sprite Art(string key)
    {
        // The map help inspector also previews this prefab outside Play Mode.
        if (sprites.Count == 0)
            foreach (var sprite in variants)
                sprites[sprite.name] = sprite;
        return sprites[key];
    }
    internal void Picture(string path, string key) => Get<Image>(path).sprite = Art(key);
    internal void Write(string path, string value)
    {
        Text label = Get<Text>(path);
        label.text = value;
        AlignIcon(label);
    }
    internal void Show(string path, bool visible)
    {
        var part = Part(path).gameObject;
        if (part.activeSelf != visible)
            part.SetActive(visible);
    }

    internal Button Bind(string path, UnityAction handler)
    {
        var button = Get<Button>(path);
        button.onClick.AddListener(handler);
        return button;
    }

    internal static string Copy(string key) => LocalizationTables.Get("ui170_" + key, string.Empty);
    internal static string Format(string key, params object[] values) =>
        string.Format(Copy(key), values);
    internal static string Town(int index) => LocalizationTables.Get("city_" + LevelSystem.CityBoardId(index));
    internal static string Gang(int id) => Format("gang", Copy("gang_adj_" + (id / 8)), Copy("gang_noun_" + (id % 8)));

    internal void BindIcon(string path, UnityAction handler)
    {
        Image icon = Get<Image>(path);
        icon.raycastTarget = true;
        if (!icon.TryGetComponent<Button>(out var button))
        {
            button = icon.gameObject.AddComponent<Button>();
            button.targetGraphic = icon;
            button.navigation = new Navigation { mode = Navigation.Mode.None };
        }
        button.onClick.AddListener(handler);
    }

    internal void Localize()
    {
        foreach (var caption in captions)
        {
            Text label = caption.label;
            if (LocalizationTables.IsReady)
                label.text = LocalizationTables.Get(caption.key, label.text);

            AlignIcon(label);
        }
    }

    // Both locale changes and navigation (Play / Start run / Locked) change
    // the width of the same caption. Keep the whole icon-label pair centered.
    private static void AlignIcon(Text label)
    {
        if (label.name != "Label" || label.alignment != TextAnchor.MiddleCenter ||
            !label.transform.parent.TryGetComponent<Button>(out _) ||
            label.transform.parent.Find("Icon") is not RectTransform icon)
            return;
        var box = label.rectTransform;
        if (!icon.gameObject.activeSelf)
        {
            box.anchoredPosition = new Vector2(0, box.anchoredPosition.y);
            return;
        }
        float width = Mathf.Min(box.rect.width, label.preferredWidth);
        float gap = Mathf.Min(18f, label.fontSize * .3f);
        float center = (icon.rect.width + gap) * .5f;
        box.anchoredPosition = new Vector2(center, box.anchoredPosition.y);
        icon.anchoredPosition = new Vector2(-(width + gap) * .5f, icon.anchoredPosition.y);
    }

    internal void UpdateSound() => Picture("Sound/Icon",
        GameAudioSettings.SoundEnabled ? "icon_sound_ivory" : "icon_mute_ivory");

    internal void ShowMapArt(bool onMap, Sprite overrideArt = null)
    {
        if (backdrop != null)
            backdrop.gameObject.SetActive(!onMap);
        resultArt = overrideArt;
        Fit(true);
    }

    internal void AttachFullScreen(RectTransform layer)
    {
        layer.SetParent(transform, false);
        layer.anchorMin = layer.anchorMax = Vector2.one * .5f;
        Array.Resize(ref fullScreen, fullScreen.Length + 1);
        fullScreen[fullScreen.Length - 1] = layer;
        Fit(true);
    }

    internal void Stars(string path, int count)
    {
        for (int i = 0; i < 3; i++)
            Picture(path + "/Star" + i, i < count ? "icon_rate-full" : "icon_rate-empty");
    }

    private void Awake()
    {
        stage = (RectTransform)transform;
        canvas = (RectTransform)transform.parent;
        if (canvas.TryGetComponent(out scaler))
            portraitResolution = scaler.referenceResolution;
        backdrop = transform.Find("Backdrop") as RectTransform;
        footer = transform.Find("Footer") as RectTransform;
        if (footer != null)
            portraitBounty = Part("Top/Bounty").anchoredPosition;
        trail = transform.Find("Trail") as RectTransform;
        if (trail != null)
            CreateLandscapeArt();
        Fit(true);
    }

    internal float SafeWidth { get; private set; } = 1080f;
    // Run before EventSystem processes a pointer in the new screen coordinates.
    private void Update() => Fit(false);

    private void Fit(bool force)
    {
        Rect safe = Screen.safeArea;
        Vector2 size = canvas.rect.size;
        var screen = new Vector2Int(Screen.width, Screen.height);
        if (!force && safe == lastSafe && size == lastSize && screen == lastScreen)
            return;
        if (size.x <= 0 || size.y <= 0 || Screen.width == 0 || Screen.height == 0)
            return;

        lastSafe = safe;
        if (safe.width < 1 || safe.height < 1)
            safe = new Rect(0, 0, Screen.width, Screen.height);
        bool wide = safe.width > safe.height;
        if (screen != lastScreen || wide != IsLandscape)
        {
            // Text uses the canvas pixel density, independently of the stage scale.
            // Resolve the new canvas size before positioning the HUD and the duel.
            if (scaler != null)
                scaler.referenceResolution = wide ? new Vector2(1920, 1080) : portraitResolution;
            Canvas.ForceUpdateCanvases();
            size = canvas.rect.size;
        }
        lastSize = size;
        lastScreen = screen;
        Vector2 units = new Vector2(size.x / Screen.width, size.y / Screen.height);
        Vector2 room = Vector2.Scale(safe.size, units);
        float scale = wide ? Mathf.Min(room.x / 1920f, room.y / 1080f)
                           : Mathf.Min(room.x / 1080f, room.y / 1620f);
        SafeWidth = room.x / scale;
        Vector2 offset = Vector2.Scale(safe.center, units) - size * 0.5f;
        stage.anchoredPosition = offset;
        stage.sizeDelta = new Vector2(wide ? SafeWidth : 1080f, room.y / scale);
        stage.localScale = new Vector3(scale, scale, 1);
        if (trail != null)
            trail.sizeDelta = stage.sizeDelta;
        if (wide != IsLandscape)
            SwitchLayout(wide);
        if (wide)
            FitLandscapeEdges();

        // Only backgrounds and the modal blocker extend beyond the safe rectangle.
        Vector2 full = size / scale;
        foreach (var layer in fullScreen)
        {
            layer.sizeDelta = full;
            if (layer.anchoredPosition != -offset / scale)
            {
                layer.anchoredPosition = -offset / scale;
                if (layer.TryGetComponent<TrailMapImage>(out var picture))
                    picture.SetVerticesDirty();
            }
        }

        if (backdrop != null && backdrop.gameObject.activeSelf)
        {
            Sprite art = resultArt != null ? resultArt :
                room.x > room.y && wideMenu != null ? wideMenu : Art("menu");
            backdrop.GetComponent<Image>().sprite = art;
            Vector2 source = art.rect.size;
            Vector2 cover = source * Mathf.Max(full.x / source.x, full.y / source.y);
            backdrop.sizeDelta = cover;
            float crop = Mathf.Max(0, cover.y - full.y);
            float focus = room.x > room.y ? .5f : 0f;
            backdrop.anchoredPosition = -offset / scale + Vector2.up * ((focus - .5f) * crop);
        }

        if (footer != null)
        {
            float bottomInset = safe.yMin * units.y / scale;
            float height = wide ? 477f : 622f;
            footer.sizeDelta = new Vector2(full.x, height + bottomInset);
            footer.anchoredPosition = new Vector2(-offset.x / scale, (height - bottomInset) / 2);
            float spread = wide ? 0f : Mathf.Max(0, SafeWidth - 1080) * .5f;
            MoveX("Controls/Draw", -346 - spread);
            MoveX("Controls/Fire", 346 + spread);
            if (!wide)
            {
                MoveX("Top/Pause", 432 + spread);
                MoveX("Sound", -432 - spread);
            }
        }

        // Keep the touch targets usable below 360 logical pixels without scaling their art.
        float extra = Mathf.Clamp((44f * units.x / scale - 136f) / 2, 0, 10);
        foreach (var button in GetComponentsInChildren<Button>(true))
        {
            if (button.targetGraphic == null)
                continue;
            var extent = button.targetGraphic.rectTransform.rect.size;
            float x = Mathf.Max(0, (136f - extent.x) / 2) + Mathf.Min(extra, 3f);
            float y = Mathf.Max(0, (136f - extent.y) / 2) + Mathf.Min(extra, 6f);
            if (wide && trail != null && button.transform.parent == Part("Trail/Card"))
                y = Mathf.Min(y, (127f - extent.y) / 2);
            button.targetGraphic.raycastPadding = new Vector4(-x, -y, -x, -y);
        }
    }

    private void MoveX(string path, float x)
    {
        RectTransform part = Part(path);
        part.anchoredPosition = new Vector2(x, part.anchoredPosition.y);
    }
}
