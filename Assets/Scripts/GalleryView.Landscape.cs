using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public sealed partial class GalleryView
{
    internal bool IsLandscape { get; private set; }
    private Vector2 portraitBounty;
    internal Vector2 BountyHome => IsLandscape ? new Vector2(-541, 599) : portraitBounty;

    // Only record properties we override. Active states, animated scales, scroll
    // content, sprites, selection and bound callbacks belong to the live views.
    private readonly Dictionary<RectTransform, (Vector2 position, Vector2 size)> portraitRects = new();
    private readonly Dictionary<Text, (int maxSize, TextAnchor alignment)> portraitLabels = new();
    private Image cardTown, shopTown, shopDivider;
    private int selectedTown;

    private void Place(string path, float x, float y, float width = 0, float height = 0)
    {
        var rect = Part(path);
        portraitRects.TryAdd(rect, (rect.anchoredPosition, rect.sizeDelta));
        rect.anchoredPosition = new Vector2(x, y);
        if (width > 0)
            rect.sizeDelta = new Vector2(width, height);
    }

    private void Label(string path, float x, float y, float width, float height, int maxSize,
        TextAnchor alignment = TextAnchor.MiddleCenter)
    {
        Place(path, x, y, width, height);
        var label = Get<Text>(path);
        portraitLabels.TryAdd(label, (label.resizeTextMaxSize, label.alignment));
        label.resizeTextMaxSize = maxSize;
        label.alignment = alignment;
    }

    private void SwitchLayout(bool wide)
    {
        IsLandscape = wide;
        ScrollRect scroll = trail != null ? Get<ScrollRect>("Shop/Catalog") : null;
        // Top-anchored, clamped content. Compute the fraction in local units
        // even while the shop is hidden, when ScrollRect bounds may be stale.
        float fraction = 0;
        if (scroll != null)
        {
            float travel = scroll.content.rect.height - scroll.viewport.rect.height;
            if (travel > 0)
                fraction = Mathf.Clamp01(scroll.content.anchoredPosition.y / travel);
            // End the old drag so ScrollRect cannot replay a portrait pointer delta
            // against a landscape viewport (or vice versa) on the next input event.
            if (scroll.isActiveAndEnabled)
                scroll.OnEndDrag(new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left });
            scroll.StopMovement();
        }

        if (wide)
        {
            Place("Sound", -852, -108);
            if (trail != null)
            {
                LayoutMenu();
                LayoutMap();
                LayoutShop(scroll);
            }
            if (footer != null)
                LayoutDuel();
        }
        else
        {
            foreach (var pair in portraitRects)
            {
                pair.Key.anchoredPosition = pair.Value.position;
                pair.Key.sizeDelta = pair.Value.size;
            }
            foreach (var pair in portraitLabels)
            {
                pair.Key.resizeTextMaxSize = pair.Value.maxSize;
                pair.Key.alignment = pair.Value.alignment;
            }
            portraitRects.Clear();
            portraitLabels.Clear();
        }

        // Other dialogs still use their original 1620-high design space.
        var dialogScale = Vector3.one * (wide ? 1080f / 1620f : 1f);
        Part("Confirm").localScale = dialogScale;
        if (footer != null)
        {
            Part("Controls").localScale = Vector3.one * (wide ? .75f : 1f);
            Part("Pause").localScale = Part("Win").localScale = Part("Bank").localScale =
                Part("Graduation").localScale = dialogScale;
            Get<Image>("Footer").color = new Color(1, 1, 1, wide ? .74f : 1f);
        }
        if (trail != null)
        {
            Part("Ranks").localScale = Part("Result").localScale = Part("Defeat").localScale =
                Part("DefeatedBy").localScale = dialogScale;
            Get<TrailMapImage>("Trail/Panorama").UseSideCard(wide);
            cardTown.gameObject.SetActive(wide);
            shopTown.gameObject.SetActive(wide);
            shopDivider.gameObject.SetActive(wide);
            RefreshTrailGeometry();
            float travel = Mathf.Max(0, scroll.content.rect.height - scroll.viewport.rect.height);
            scroll.content.anchoredPosition = new Vector2(0, fraction * travel);
        }
        foreach (var caption in captions)
            AlignIcon(caption.label);
    }

    private void FitLandscapeEdges()
    {
        float edge = SafeWidth * .5f;
        MoveX("Sound", 108 - edge);
        if (footer != null)
            MoveX("Top/Pause", edge - 108);
        if (trail != null)
        {
            MoveX("Trail/Header/Menu", edge - 108);
            MoveX("Trail/Header/Help", edge - 254);
            // The portrait card is bottom-anchored. In landscape it follows the map.
            Part("Trail/Card").anchoredPosition = new Vector2(622, stage.rect.height / 2 - 85);
        }
    }

    private void LayoutMenu()
    {
        foreach (string screen in new[] { "First/", "Return/" })
        {
            Place(screen + "Title", 270, 251, 818, 497);
            Place(screen + "Cowboy", -394, -68, 424, 636);
            Place(screen + "Play", 270, -221);
        }
        Place("Return/Goal", 270, -54, 762, 92);
        Place("Return/Lesson", 270, -399);
    }

    private void CreateLandscapeArt()
    {
        cardTown = Decoration("Trail/Card", "Town");
        shopTown = Decoration("Shop", "Town");
        shopDivider = Decoration("Shop", "HeaderLine");
        shopDivider.color = new Color32(206, 150, 94, 184);
        shopDivider.rectTransform.anchoredPosition = new Vector2(0, 302);
        shopDivider.rectTransform.sizeDelta = new Vector2(1416, 3);

        Image Decoration(string parent, string id)
        {
            var image = new GameObject(id, typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            image.gameObject.layer = gameObject.layer;
            image.rectTransform.SetParent(Part(parent), false);
            image.raycastTarget = false;
            image.preserveAspect = true;
            image.gameObject.SetActive(false);
            return image;
        }
    }

    private void LayoutMap()
    {
        const string header = "Trail/Header/";
        Place(header + "TitleBand", -423, 710, 682, 109);
        Place(header + "Title", -423, 710, 628, 87);
        Place(header + "Cash", 101, 710, 318, 109);
        Place(header + "Cash/Trophy", -100, 0, 55, 55);
        Place(header + "Cash/Label", 34, 22, 198, 40);
        Place(header + "Cash/Amount", 34, -20, 198, 46);
        Place(header + "Shop", 443, 703, 318, 124);
        Place(header + "Shop/Label", 34, 7, 190, 68);
        Place(header + "Menu", 852, 703);
        Place(header + "Help", 706, 703);

        // Same serpentine order, starting at bottom left.
        float[] rows = { -378, -168, 31, 229 };
        for (int i = 0; i <= WorldRun.LastCity; i++)
        {
            int row = i / 3;
            int column = row % 2 == 0 ? i % 3 : 2 - i % 3;
            string pin = "Trail/Route/Town" + i;
            Place(pin, -713 + column * 390, rows[row] - 9, 366, 191);
            Place(pin + "/Town", 0, 37, 143, 143);
            Place(pin + "/Plate", 0, -63);
            Place(pin + "/Glint", 99, 74, 38, 38);
        }

        const string card = "Trail/Card";
        Place(card, 622, 455, 590, 810);
        Label(card + "/Stats/Name", 0, 79, 498, 86, 61);
        Label(card + "/Stats/Best", 0, -80, 506, 58, 35);
        for (int i = 0; i < 3; i++)
            Place(card + "/Stats/Star" + i, (i - 1) * 84, i == 1 ? -2 : -10, 73, 73);
        Label(card + "/Goal", 0, -79, 494, 84, 34);
        Place(card + "/CityRank", 0, -176, 454, 122);
        Place(card + "/Play", 0, -303, 454, 132);
        Label(card + "/Play/Label", 33, 7, 320, 76, 52);
    }

    internal void SetTownArtwork(int index)
    {
        selectedTown = index;
        cardTown.sprite = Get<Image>("Trail/Route/Town" + index + "/Town").sprite;
        shopTown.sprite = cardTown.sprite;
        RefreshTrailGeometry();
    }

    // Selection and the optional first-town goal can change in either orientation.
    private void RefreshTrailGeometry()
    {
        bool shop = Part("Trail/Header/Shop").gameObject.activeSelf;
        MoveX("Trail/Header/Cash", IsLandscape ? (shop ? 101 : 272) : (shop ? -Part("Trail/Header/Shop").anchoredPosition.x : 0));
        for (int i = 0; i <= WorldRun.LastCity; i++)
        {
            string pin = "Trail/Route/Town" + i;
            bool selected = i == selectedTown;
            Part(pin + "/Plate").localScale = Vector3.one * (IsLandscape
                ? (selected ? .84f : .78f) : (selected ? .75f : .68f));
        }

        bool goal = Part("Trail/Card/Goal").gameObject.activeSelf;
        var paper = Part("Trail/Card/Paper");
        var stats = Part("Trail/Card/Stats");
        if (IsLandscape)
        {
            paper.sizeDelta = new Vector2(590, 810);
            paper.anchoredPosition = Vector2.zero;
            stats.sizeDelta = new Vector2(508, 250);
            stats.anchoredPosition = new Vector2(0, goal ? 80 : 4);
            cardTown.rectTransform.anchoredPosition = new Vector2(0, goal ? 276 : 239);
            cardTown.rectTransform.sizeDelta = Vector2.one * (goal ? 172 : 246);
        }
        else
        {
            paper.sizeDelta = new Vector2(996, goal ? 434 : 375);
            paper.anchoredPosition = new Vector2(0, -775 + paper.sizeDelta.y / 2);
            stats.sizeDelta = new Vector2(886, 140);
            stats.anchoredPosition = new Vector2(0, goal ? -446 : -505);
        }
    }

    private void LayoutShop(ScrollRect scroll)
    {
        Place("Shop", 0, 0, 1574, 1004);
        Label("Shop/Title", 0, 387, 720, 116, 78);
        Place("Shop/Back", -660, 380, 120, 120);
        Place("Shop/Help", 660, 380, 120, 120);
        Place("Shop/Range", 505, 380, 120, 120);
        Place("Shop/ScrollHint", -270, 257);
        // Keep the nine original 158-unit rows and the same mask/ScrollRect.
        Place("Shop/Catalog", -270, -95, 884, 632);
        foreach (RectTransform row in scroll.content)
        {
            string buy = "Shop/Catalog/Content/" + row.name + "/Buy";
            Place(buy, 297, -3, 286, 132);
            Place(buy + "/Badge", -76, 7, 36, 36);
        }
        Place("Shop/Scrollbar", 203, -95, 16, 632);
        Place("Shop/Scrollbar/Handle", 0, 0, 10, 0);
        Place("Shop/Cash", 475, 194, 460, 114);
        Place("Shop/Cash/Icon", -175, 0, 62, 62);
        Label("Shop/Cash/Label", -38, 0, 184, 82, 37, TextAnchor.MiddleLeft);
        Label("Shop/Cash/Amount", 125, 0, 142, 82, 50, TextAnchor.MiddleRight);
        Label("Shop/Cost", 475, 64, 404, 114, 40);
        shopTown.rectTransform.anchoredPosition = new Vector2(475, -81);
        shopTown.rectTransform.sizeDelta = new Vector2(204, 204);
        Place("Shop/Next", 475, -264, 474, 137);
        Label("Shop/Next/Label", 0, 7, 375, 78, 41);
        Place("Shop/End", 475, -391, 480, 128);
        Label("Shop/End/Label", 0, 0, 452, 69, 37);
    }

    private void LayoutDuel()
    {
        // The Top and Controls containers retain their top and bottom anchors.
        Place("Top/Pause", 852, 703);
        // Keep the prefab's stagger and leave room for the lower Pull button to pulse.
        Place("Controls", 0, 190);
        Place("Top/Duel", -541, 710, 443, 126);
        Place("Top/Duel/TownIcon", -157, 0, 92, 92);
        Label("Top/Duel/Town", 42, 23, 292, 60, 43);
        Label("Top/Duel/Round", -10, -24, 173, 52, 34);
        Place("Top/Duel/Coin", 96, -24, 41, 41);
        Label("Top/Duel/Amount", 162, -24, 90, 54, 37, TextAnchor.MiddleLeft);
        Place("Top/Bounty", BountyHome.x, BountyHome.y, 377, 81);
        Label("Top/Bounty/Amount", 0, 0, 326, 64, 41);
        Place("Top/Equipment", -852, 575);
        Place("Top/Armor", 792, 0);
        Place("Top/Feint", 792, -110);

        Place("Top/Wait", 0, 710, 578, 126);
        Place("Top/Wait/Icon", -216, 0, 73, 73);
        Label("Top/Wait/Text", 42, 0, 430, 84, 51);
        Place("Top/Bell", 0, 710);
        Place("Top/FeintUsed", 0, 710, 590, 112);
        Place("Top/Lesson", -541, 710, 443, 126);
        Place("Top/Lesson/Title", 0, 22, 380, 65);
        Place("Top/Lesson/Progress", 0, -31, 354, 14);
        foreach (string signal in new[] { "Intro", "Early", "Pull", "Aim", "Repull", "Miss" })
        {
            string root = "Top/" + signal;
            Place(root, 0, 710, 600, 124);
            if (signal != "Early")
                Place(root + "/Text", 0, 0, 544, 82);
        }
        foreach (string signal in new[] { "Intro", "Early", "Wait", "Aim", "Repull" })
        {
            string root = "Top/" + signal;
            Place(root + "/Note", 0, -99, 630, 76);
            Place(root + "/Hint", 0, -99, 576, 62);
        }
    }
}
