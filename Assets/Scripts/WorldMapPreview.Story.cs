using UnityEngine;
using UnityEngine.UI;
using static GalleryView;

public sealed partial class WorldMapPreview
{
    [Header("Wanted posters")]
    [SerializeField] private Sprite blueFallsPoster;
    [SerializeField] private Sprite goldcrestPoster;

    private Image mapPoster;
    private BossPosterHover posterHover;
    private Text gangName;

    private GameObject storyRoot;
    private RectTransform storyPaper;
    private Image storyPoster;
    private Text storyTitle, storySpeech, storyPrompt;
    private int storyLine, lastStoryInput = -1;
    private bool storyOpenRuns;
    private int? storyBoard;

    private void CreateMapPoster()
    {
        var trail = gallery.Part("Trail");
        mapPoster = StoryPart<Image>("Wanted", trail);
        mapPoster.preserveAspect = true;
        mapPoster.raycastTarget = true;
        mapPoster.rectTransform.anchorMin = new Vector2(.75f, .35f);
        mapPoster.rectTransform.anchorMax = new Vector2(1.23f, .99f);
        mapPoster.rectTransform.sizeDelta = Vector2.zero;
        var edge = mapPoster.gameObject.AddComponent<Outline>();
        edge.effectColor = new Color32(215, 30, 30, 255);
        edge.effectDistance = new Vector2(5, -5);

        var hint = StoryPart<Image>("GangHint", trail);
        hint.color = new Color32(47, 24, 16, 242);
        hint.rectTransform.pivot = new Vector2(0f, .5f);
        hint.rectTransform.sizeDelta = new Vector2(304, 70);
        gangName = StoryPart<Text>("Gang", hint.transform);
        gangName.font = gallery.Get<Text>("Trail/Card/Play/Label").font;
        gangName.color = new Color32(255, 242, 206, 255);
        gangName.alignment = TextAnchor.MiddleCenter;
        gangName.rectTransform.sizeDelta = new Vector2(280, 64);
        gangName.resizeTextForBestFit = true;
        gangName.resizeTextMinSize = 24;
        gangName.resizeTextMaxSize = gangName.fontSize = 38;
        posterHover = mapPoster.gameObject.AddComponent<BossPosterHover>();
        posterHover.Hint = hint.rectTransform;
        posterHover.Hide();
    }

    private int UpdateMapPoster()
    {
        const int falls = 5, crest = WorldRun.LastCity;
        bool Cleared(int index) => HasRun ? index < WorldRun.SecuredCities : CityProgress.HasClearedCity(index);
        if (Cleared(crest))
        {
            if (mapPoster != null)
                mapPoster.gameObject.SetActive(false);
            return -1;
        }

        if (mapPoster == null)
            CreateMapPoster();
        int city = Cleared(falls) ? crest : falls;
        var town = gallery.Part("Trail/Route/Town" + city + "/Town");
        if (mapPoster.transform.parent != town)
        {
            posterHover.Hide();
            mapPoster.rectTransform.SetParent(town, false);
            mapPoster.rectTransform.anchoredPosition = Vector2.zero;
        }
        mapPoster.sprite = city == falls ? blueFallsPoster : goldcrestPoster;
        gangName.text = Copy(city == falls ? "finn_gang" : "crown_gang");
        mapPoster.gameObject.SetActive(true);
        return city;
    }

    private void ShowChapter(bool openRuns, int? board)
    {
        posterHover?.Hide();
        storyOpenRuns = openRuns;
        storyBoard = board;
        mapInput.interactable = mapInput.blocksRaycasts = false;
        storyLine = 1;
        lastStoryInput = Time.frameCount;

        // The dimmer covers cutouts. Paper and type stay inside the safe stage.
        var shade = StoryPart<Image>("Chapter", gallery.transform);
        storyRoot = shade.gameObject;
        shade.color = new Color32(22, 12, 8, 205);
        shade.raycastTarget = true;
        gallery.AttachFullScreen(shade.rectTransform);
        var advance = storyRoot.AddComponent<Button>();
        advance.targetGraphic = shade;
        advance.transition = Selectable.Transition.None;
        advance.navigation = new Navigation { mode = Navigation.Mode.None };
        advance.onClick.AddListener(AdvanceChapter);
        advance.Select();

        var paper = StoryPart<Image>("Dispatch", gallery.transform);
        paper.sprite = gallery.Art("panel_paper_944x730");
        paper.type = Image.Type.Sliced;
        storyPaper = paper.rectTransform;
        storyPoster = StoryPart<Image>("Wanted", storyPaper);
        storyPoster.preserveAspect = true;
        storyPoster.rectTransform.localRotation = Quaternion.Euler(0, 0, 3);
        storyTitle = StoryText("Heading", 62);
        storySpeech = StoryText("Voice", 50);
        storyPrompt = StoryText("Continue", 38);
        storyPrompt.color = new Color32(21, 100, 88, 255);
        WriteChapter();
        LayoutChapter();
    }

    private static T StoryPart<T>(string label, Transform parent) where T : Graphic
    {
        var go = new GameObject(label, typeof(RectTransform), typeof(T));
        go.layer = parent.gameObject.layer;
        go.transform.SetParent(parent, false);
        var graphic = go.GetComponent<T>();
        graphic.raycastTarget = false;
        return graphic;
    }

    private Text StoryText(string label, int size)
    {
        var text = StoryPart<Text>(label, storyPaper);
        text.font = gallery.Get<Text>("Trail/Card/Play/Label").font;
        text.color = new Color32(66, 34, 22, 255);
        text.alignment = TextAnchor.MiddleCenter;
        text.resizeTextForBestFit = true;
        text.resizeTextMinSize = 29;
        text.resizeTextMaxSize = text.fontSize = size;
        return text;
    }

    private void LayoutChapter()
    {
        bool wide = gallery.IsLandscape;
        storyPaper.sizeDelta = wide ? new Vector2(1580, 846) : new Vector2(986, 1450);
        storyPoster.rectTransform.sizeDelta = wide ? new Vector2(505, 675) : new Vector2(510, 680);
        storyPoster.rectTransform.anchoredPosition = wide ? new Vector2(-435, 0) : new Vector2(0, 288);
        float x = wide ? 265 : 0;
        storyTitle.rectTransform.sizeDelta = new Vector2(800, 110);
        storyTitle.rectTransform.anchoredPosition = new Vector2(x, wide ? 254 : -142);
        storySpeech.rectTransform.sizeDelta = new Vector2(820, 338);
        storySpeech.rectTransform.anchoredPosition = new Vector2(x, wide ? 0 : -358);
        storyPrompt.rectTransform.sizeDelta = new Vector2(820, 90);
        storyPrompt.rectTransform.anchoredPosition = new Vector2(x, wide ? -268 : -586);
    }

    private void WriteChapter()
    {
        int chapter = WorldRun.PendingChapter;
        bool firstPoster = chapter < 6 || (chapter == 6 && storyLine <= 3);
        storyPoster.sprite = firstPoster ? blueFallsPoster : goldcrestPoster;
        storyTitle.text = Copy("chapter_" + chapter);
        storySpeech.text = Copy("story_" + chapter + "_" + storyLine);
        storyPrompt.text = storyLine + " / 4    " + Copy(storyLine == 4 ? "close_story" : "next_story");
    }

    private void AdvanceChapter()
    {
        if (storyRoot == null || YandexGamesSdk.PlatformPaused || lastStoryInput == Time.frameCount)
            return;
        lastStoryInput = Time.frameCount;
        if (++storyLine <= 4)
        {
            WriteChapter();
            return;
        }

        // GalleryView retains the full-screen rectangle for orientation changes.
        storyRoot.SetActive(false);
        storyRoot = null;
        storyPaper.gameObject.SetActive(false);
        WorldRun.ReadChapter();
        if (WorldRun.Current == WorldRun.Stage.Result)
        {
            ShowResults();
            if (storyOpenRuns)
                OpenRanks(false);
        }
        else
        {
            ToMap();
            if (storyBoard.HasValue)
            {
                selected = storyBoard.Value;
                OpenRanks(true);
            }
        }
    }
}
