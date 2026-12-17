using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Uses the scene's tutorial layout to highlight a target and route clicks.</summary>
public sealed class MapHelpOverlay : MaskableGraphic
{
    public enum Step { MapRoute, CityEarnings, LeaderboardButton, CityLeaderboard, PlayTown, ShopBalance, FirstShop, ShopRange }

    [SerializeField] private RectTransform card;
    [SerializeField] private TMP_Text message;
    [SerializeField] private RectTransform arrow;
    [SerializeField] private RectTransform shopArrow;
    [SerializeField] private Button advance;
    [SerializeField] private RectTransform routeCard, earningsCard, leaderboardCard, playCard, shopCard;

    private readonly Vector3[] corners = new Vector3[4];
    private readonly List<float> horizontalEdges = new List<float>();
    private readonly List<float> verticalEdges = new List<float>();
    private RectTransform target, cardPosition;
    private RectTransform[] highlights;
    private Rect[] cutouts;
    private Step step;
    private float shopArrowStart;
    internal bool IntroducingShop => isActiveAndEnabled && step == Step.FirstShop;
    private Rect previousBounds, previousTarget, previousCard;
    private bool layoutDirty;

    public static string TextKey(Step step) => step switch
    {
        Step.MapRoute => "map_help_route",
        Step.CityEarnings => "map_help_earnings",
        Step.CityLeaderboard => "map_help_leaderboard",
        Step.PlayTown => "map_help_play",
        Step.ShopBalance => "shop_help_balance",
        Step.ShopRange => "shop_help_range",
        _ => null
    };

    private SpaceHint playHint;
    private Font playFont;

    internal void SetPaper(Sprite sprite, Font shortcutFont)
    {
        playHint = advance.gameObject.AddComponent<SpaceHint>();
        playFont = shortcutFont;
        playHint.OnOverlay(null);
        if (card.TryGetComponent(out Image paper))
        {
            paper.sprite = sprite;
            paper.type = Image.Type.Sliced;
            paper.color = Color.white;
        }
        message.color = new Color32(66, 34, 22, 255);
        message.rectTransform.sizeDelta = new Vector2(-90, -68);
        message.fontSizeMax = 34;
        var navigation = advance.navigation;
        navigation.mode = Navigation.Mode.None;
        advance.navigation = navigation;
    }

    internal void Show(Step current, RectTransform focus, RectTransform[] visible, Action onAdvance)
    {
        playHint.OnOverlay(current == Step.PlayTown ? playFont : null);
        advance.onClick.RemoveAllListeners();
        advance.onClick.AddListener(() => onAdvance());
        transform.SetAsLastSibling();
        ShowStep(current, focus, visible, LocalizationTables.Get(TextKey(current)));
        advance.Select();
    }

    private void ShowStep(Step current, RectTransform focus, RectTransform[] visible, string text)
    {
        step = current;
        arrow.gameObject.SetActive(current != Step.FirstShop);
        shopArrow.gameObject.SetActive(current == Step.FirstShop);
        if (current == Step.FirstShop)
            shopArrowStart = Time.unscaledTime;
        target = focus;
        highlights = visible != null && visible.Length > 0 ? visible : new[] { focus };
        cutouts = new Rect[highlights.Length];
        cardPosition = current switch
        {
            Step.MapRoute => routeCard,
            Step.CityEarnings => earningsCard,
            Step.CityLeaderboard => leaderboardCard,
            Step.PlayTown => playCard,
            Step.ShopBalance or Step.ShopRange => shopCard,
            _ => null
        };
        SetText(text);
        gameObject.SetActive(true);
        UpdateLayout();
    }

    internal void ContinueToDuel()
    {
        if (isActiveAndEnabled && step == Step.PlayTown && advance.IsInteractable())
            advance.onClick.Invoke();
    }

    internal void RefreshText()
    {
        if (isActiveAndEnabled)
            SetText(LocalizationTables.Get(TextKey(step)));
    }

    private void SetText(string text)
    {
        message.text = text;
        card.gameObject.SetActive(cardPosition != null && !string.IsNullOrEmpty(text));
        layoutDirty = true;
    }

#if UNITY_EDITOR
    private bool previewing;
    private string savedText;
    private bool savedCardActive, savedArrowActive;
    private Vector2 savedCardPosition, savedCardSize, savedArrowPosition, savedButtonPosition, savedButtonSize;
    private Quaternion savedArrowRotation;

    internal void Preview(Step current, RectTransform focus, RectTransform[] visible, string text)
    {
        if (!previewing)
        {
            previewing = true;
            savedText = message.text;
            savedCardActive = card.gameObject.activeSelf;
            savedArrowActive = arrow.gameObject.activeSelf;
            savedCardPosition = card.anchoredPosition;
            savedCardSize = card.sizeDelta;
            savedArrowPosition = arrow.anchoredPosition;
            savedArrowRotation = arrow.localRotation;
            var button = (RectTransform)advance.transform;
            savedButtonPosition = button.anchoredPosition;
            savedButtonSize = button.sizeDelta;
        }
        ShowStep(current, focus, visible, text);
    }

    internal void ClearPreview()
    {
        if (!previewing)
            return;

        previewing = false;
        gameObject.SetActive(false);
        target = null;
        cutouts = null;
        message.text = savedText;
        card.gameObject.SetActive(savedCardActive);
        arrow.gameObject.SetActive(savedArrowActive);
        shopArrow.gameObject.SetActive(false);
        card.anchoredPosition = savedCardPosition;
        card.sizeDelta = savedCardSize;
        arrow.anchoredPosition = savedArrowPosition;
        arrow.localRotation = savedArrowRotation;
        var button = (RectTransform)advance.transform;
        button.anchoredPosition = savedButtonPosition;
        button.sizeDelta = savedButtonSize;
    }
#endif

    protected override void OnEnable()
    {
        base.OnEnable();
        Canvas.preWillRenderCanvases += UpdateLayout;
    }

    protected override void OnDisable()
    {
        Canvas.preWillRenderCanvases -= UpdateLayout;
        base.OnDisable();
    }

    private void UpdateLayout()
    {
        if (target == null)
            return;

        // The tip is anchored to the bottom edge of the Shop hit area.
        // Move only the pointer, even when the overlay layout hasn't changed.
        if (step == Step.FirstShop && Application.isPlaying)
        {
            float phase = (Time.unscaledTime - shopArrowStart) * (2f * Mathf.PI / 1.15f);
            float travel = 13f * (1f - Mathf.Cos(phase));
            Vector2 away = shopArrow.localRotation * Vector3.down;
            shopArrow.anchoredPosition = Vector2.down * 7f + away * travel;
        }

        Rect bounds = rectTransform.rect;
        Rect focus = BoundsOf(target);
        Rect hint = HintBounds();
        bool changed = layoutDirty || previousBounds != bounds || previousTarget != focus || previousCard != hint;
        for (int i = 0; i < highlights.Length; i++)
        {
            Rect hole = BoundsOf(highlights[i]);
            changed |= hole != cutouts[i];
            cutouts[i] = hole;
        }
        if (!changed)
            return;

        layoutDirty = false;
        previousBounds = bounds;
        previousTarget = focus;
        previousCard = hint;
        Place((RectTransform)advance.transform, focus);
        if (card.gameObject.activeSelf)
            Place(card, hint);
        PlaceArrow(focus, card.gameObject.activeSelf ? hint.center : bounds.center);
        SetVerticesDirty();
    }

    private Rect HintBounds()
    {
        if (cardPosition == null)
            return default;
        if (!transform.parent.TryGetComponent<GalleryView>(out var gallery) || !gallery.IsLandscape)
            return BoundsOf(cardPosition);

        // The overlay covers the display, while the controls are centered in the safe area.
        // Leave the highlighted route, town card, leaderboard or balance unobstructed.
        Rect hint = step switch
        {
            Step.MapRoute => new Rect(330, -250, 584, 410),
            Step.CityLeaderboard => new Rect(-920, -160, 548, 360),
            Step.ShopBalance => new Rect(-692, -150, 835, 340),
            Step.ShopRange => new Rect(56, -165, 820, 335),
            _ => new Rect(-730, -190, 800, 280)
        };
        hint.position -= rectTransform.anchoredPosition;
        return hint;
    }

    private void PlaceArrow(Rect focus, Vector2 from)
    {
        Vector2 delta = focus.center - from;
        Vector2 direction = Mathf.Abs(delta.x) > Mathf.Abs(delta.y)
            ? new Vector2(Mathf.Sign(delta.x), 0f)
            : new Vector2(0f, Mathf.Sign(delta.y));
        if (direction == Vector2.zero)
            direction = Vector2.up;

        Vector2 half = focus.size * 0.5f;
        Vector2 tip = focus.center - Vector2.Scale(direction, half) - direction * 3f;
        arrow.anchoredPosition = tip - rectTransform.rect.center;
        float angle = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg - 90f;
        arrow.localRotation = Quaternion.Euler(0f, 0f, angle);
    }

    private Rect BoundsOf(RectTransform element)
    {
        element.GetWorldCorners(corners);
        Vector2 min = rectTransform.InverseTransformPoint(corners[0]);
        Vector2 max = min;
        for (int i = 1; i < corners.Length; i++)
        {
            Vector2 local = rectTransform.InverseTransformPoint(corners[i]);
            min = Vector2.Min(min, local);
            max = Vector2.Max(max, local);
        }
        return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
    }

    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        Rect bounds = rectTransform.rect;
        if (cutouts == null)
        {
            AddQuad(mesh, bounds.min, bounds.max, color);
            return;
        }

        // Grid edges follow each rectangular opening, including overlaps.
        horizontalEdges.Clear();
        verticalEdges.Clear();
        horizontalEdges.Add(bounds.xMin);
        horizontalEdges.Add(bounds.xMax);
        verticalEdges.Add(bounds.yMin);
        verticalEdges.Add(bounds.yMax);
        foreach (Rect hole in cutouts)
        {
            horizontalEdges.Add(Mathf.Clamp(hole.xMin, bounds.xMin, bounds.xMax));
            horizontalEdges.Add(Mathf.Clamp(hole.xMax, bounds.xMin, bounds.xMax));
            verticalEdges.Add(Mathf.Clamp(hole.yMin, bounds.yMin, bounds.yMax));
            verticalEdges.Add(Mathf.Clamp(hole.yMax, bounds.yMin, bounds.yMax));
        }
        horizontalEdges.Sort();
        verticalEdges.Sort();
        for (int x = 1; x < horizontalEdges.Count; x++)
        {
            for (int y = 1; y < verticalEdges.Count; y++)
            {
                var min = new Vector2(horizontalEdges[x - 1], verticalEdges[y - 1]);
                var max = new Vector2(horizontalEdges[x], verticalEdges[y]);
                if (min.x < max.x && min.y < max.y && !IsInCutout((min + max) * 0.5f))
                    AddQuad(mesh, min, max, color);
            }
        }

    }

    private bool IsInCutout(Vector2 point)
    {
        foreach (Rect hole in cutouts)
            if (hole.Contains(point))
                return true;
        return false;
    }

    private static void AddQuad(VertexHelper mesh, Vector2 min, Vector2 max, Color32 tint)
    {
        int first = mesh.currentVertCount;
        mesh.AddVert(min, tint, Vector2.zero);
        mesh.AddVert(new Vector2(min.x, max.y), tint, Vector2.zero);
        mesh.AddVert(max, tint, Vector2.zero);
        mesh.AddVert(new Vector2(max.x, min.y), tint, Vector2.zero);
        mesh.AddTriangle(first, first + 1, first + 2);
        mesh.AddTriangle(first, first + 2, first + 3);
    }

    private void Place(RectTransform element, Rect area)
    {
        element.anchoredPosition = area.center - rectTransform.rect.center;
        element.sizeDelta = area.size;
    }
}
