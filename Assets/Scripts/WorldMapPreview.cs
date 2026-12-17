using System.Collections;
using System.Runtime.InteropServices;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;
using HelpStep = MapHelpOverlay.Step;
using static GalleryView;

public sealed partial class WorldMapPreview : MonoBehaviour
{
    public enum DifficultyProgression
    {
        [InspectorName("Исходная")] Original,
        [InspectorName("Плавная · медленный старт")] GentleStart
    }

    [Header("Прогрессия сложности")]
    [Tooltip("Плавная прогрессия вдвое замедляет первый раунд и возвращается к исходному темпу к началу 12-го города.")]
    [SerializeField] private DifficultyProgression progression = DifficultyProgression.GentleStart;
    internal static DifficultyProgression Progression { get; private set; }
    private static bool progressionLoaded;

    internal static bool OpenMapOnLoad { private get; set; }
    internal static bool RunLeaderboardOnLoad { private get; set; }
    internal static int? CityLeaderboardOnLoad { private get; set; }

    [SerializeField] private GalleryView gallery;
    [SerializeField] private MapHelpOverlay helpOverlay;
    [SerializeField] private TMP_InputField nickname;
    [SerializeField] private AudioSource menuMusic;
    [SerializeField] private AudioClip defeatTrumpet;
    [SerializeField] private AudioClip buttonClick;

    [Tooltip("In Editor Play Mode, treat the Start button as a first launch.")]
    [SerializeField] private bool simulateFirstLaunch;

    private enum Page { Menu, Trail, Ranks, Shop, Confirm, Result, Defeat }
    private static readonly WorldRun.Item[] Products =
    {
        WorldRun.Item.Worn, WorldRun.Item.Feint, WorldRun.Item.Armor, WorldRun.Item.BaseUpgrade, WorldRun.Item.Twin, WorldRun.Item.Eagle,
        WorldRun.Item.Storm, WorldRun.Item.NewGun, WorldRun.Item.NewUpgrade
    };

    private const string Shelf = "Shop/Catalog/Content/";
    private RectTransform pulse;
    private Page rankPage;
    private bool resumeNickname;
    private bool firstShopPending;

    // Browsing other towns in the modal must not change the selection on the map.
    private int rankTown;
    private bool MenuRanks => page == Page.Ranks && rankPage == Page.Menu;
    private bool PlayFromBoardAvailable => MenuRanks || (page == Page.Ranks && rankPage == Page.Trail
        && WorldRun.Current == WorldRun.Stage.Map && !helpOverlay.gameObject.activeSelf);

    private void AnimateUnlock()
    {
        if (pulse == null || page != Page.Trail || helpOverlay.gameObject.activeSelf)
            return;
        float t = Time.unscaledTime;
        pulse.localScale = Vector3.one * (1.04f + .075f * Mathf.Sin(t * 4.4f));
    }

    private void ContinueFromKeyboard()
    {
        string action = page switch
        {
            Page.Menu => TrainingSession.IsFirstLaunch ? "First/Play" : "Return/Play",
            Page.Trail => "Trail/Card/Play",
            Page.Ranks when PlayFromBoardAvailable => "Ranks/Play",
            Page.Shop => "Shop/Next",
            Page.Confirm => "Confirm/Resume",
            Page.Result => "Result/Play",
            Page.Defeat => "Defeat/Play",
            _ => null
        };
        if (action == null)
            return;
        var button = gallery.Get<Button>(action);
        if (button.isActiveAndEnabled && button.IsInteractable())
            button.onClick.Invoke();
    }

    private CanvasGroup mapInput;
    private Page page;
    private int selected;
    private bool cityTab;
    private string rankOrigin;
    private bool leaving;
    private bool submitted;
    private string sdkNickname;
    private int previousRunRank, previousRunBest;
    private int runRank, serverBest;
    private bool rankPending, rankUnavailable, rankConfirmed;
    private int beforeHelp;
    private bool HasRun => WorldRun.Current != WorldRun.Stage.Menu;
    private bool InResults => page == Page.Result || page == Page.Defeat;
    private bool ResultBoard => page == Page.Ranks && (rankPage == Page.Result || rankPage == Page.Defeat);
    private bool CanSubmitRun => WorldRun.NetWorth > 0 && HttpLeaderboards.SupportsScoreSubmission;
    private string Board => cityTab ? LevelSystem.CityBoardId(rankTown) : HttpLeaderboards.RichestBoard;
    private bool CanPlay => WorldRun.Current == WorldRun.Stage.Map && selected == WorldRun.City;

#if UNITY_WEBGL && !UNITY_EDITOR
    [DllImport("__Internal")] private static extern void Qdg_QueryRunNickname(string target, string callback);
#endif

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetNavigation()
    {
        Progression = DifficultyProgression.GentleStart;
        progressionLoaded = false;
        OpenMapOnLoad = RunLeaderboardOnLoad = false;
        CityLeaderboardOnLoad = null;
    }

    private void Start()
    {
        if (progressionLoaded)
            progression = Progression;
        else
        {
            Progression = progression;
            progressionLoaded = true;
        }
        GameAudioSettings.ApplyListenerVolume();
        bool lostDuel = OpenMapOnLoad && WorldRun.Current == WorldRun.Stage.Result && WorldRun.Defeated;
        if (lostDuel && defeatTrumpet != null && GameAudioSettings.SoundEnabled && !GameAudioSettings.PlatformMuted)
        {
            GameAudioSettings.PlayUiSound(defeatTrumpet);
            if (menuMusic != null)
                menuMusic.PlayDelayed(defeatTrumpet.length);
        }
        else if (menuMusic != null)
            menuMusic.Play();
#if UNITY_EDITOR
        if (simulateFirstLaunch)
            TrainingSession.SimulateFirstLaunch();
#endif
        var input = GetComponentInChildren<InputSystemUIInputModule>();
        if (input != null && (input.actionsAsset == null || input.point == null))
            input.AssignDefaultActions();

        mapInput = gallery.Part("Trail").gameObject.AddComponent<CanvasGroup>();
        helpOverlay.gameObject.SetActive(false);
        gallery.AttachFullScreen(helpOverlay.rectTransform);
        helpOverlay.SetPaper(gallery.Art("panel_paper_944x730"), gallery.Get<Text>("Trail/Card/Play/Label").font);
        AttachNicknameField();
        SpaceHint.Attach(gallery, "First/Play", "Return/Play", "Trail/Card/Play", "Ranks/Play",
            "Shop/Next", "Confirm/Resume", "Result/Play", "Defeat/Play");

        gallery.BindIcon("Return/Goal", () => OpenRanks(false));
        gallery.BindIcon("Ranks/Trophy", () => SwitchBoard(cityTab));
        foreach (var b in gallery.GetComponentsInChildren<Button>(true))
            b.onClick.AddListener(() => GameAudioSettings.PlayButtonClick(buttonClick));
        gallery.Bind("Sound", () => { GameAudioSettings.ToggleSound(); gallery.UpdateSound(); });
        gallery.Bind("First/Play", StartTraining);
        gallery.Bind("Return/Lesson", StartTraining);
        gallery.Bind("Return/Play", Begin);
        gallery.Bind("Trail/Header/Menu", GoBack);
        gallery.Bind("Trail/Header/Cash", () => OpenRanks(false));
        gallery.Bind("Trail/Header/Shop", OpenShop);
        gallery.Bind("Trail/Header/Help", () => StartHelp(false));
        for (int i = 0; i <= WorldRun.LastCity; i++)
        {
            int index = i;
            gallery.Bind("Trail/Route/Town" + i, () => SelectTown(index));
        }
        gallery.Bind("Trail/Card/CityRank", () => OpenRanks(true));
        gallery.Bind("Trail/Card/Play", () => { if (HasRun) Play(); else Begin(); });
        gallery.Bind("Ranks/Close", GoBack);
        gallery.Bind("Ranks/Play", PlayFromBoard);
        gallery.Bind("Ranks/City/Previous", () => StepRankTown(-1));
        gallery.Bind("Ranks/City/Next", () => StepRankTown(1));
        gallery.Bind("Ranks/Runs", () => SwitchBoard(false));
        gallery.Bind("Ranks/Towns", () => SwitchBoard(true));
        gallery.Bind("Shop/Back", ToMap);
        gallery.Bind("Shop/Help", () => StartHelp(true));
        gallery.Bind("Shop/Range", OpenRange);
        gallery.Bind("Shop/Next", () => { WorldRun.Current = WorldRun.Stage.Map; Play(); });
        gallery.Bind("Shop/End", () => Open(Page.Confirm));
        foreach (var item in Products)
        {
            gallery.Bind(Shelf + item + "/Buy", () =>
            {
                WorldRun.Buy(item);
                DrawShop();
            });
        }
        gallery.Bind("Confirm/Resume", GoBack);
        gallery.Bind("Confirm/Finish", () => { WorldRun.Finish(); ShowResults(); });
        foreach (string view in new[] { "Result", "Defeat" })
        {
            gallery.BindIcon(view + "/Trophy", () => OpenRanks(false));
            gallery.Bind(view + "/Play", () => ExitResult(true));
            gallery.Bind(view + "/Exit", () => ExitResult(false));
        }
        gallery.UpdateSound();
        gallery.Localize();

        bool showMap = OpenMapOnLoad;
        firstShopPending = showMap && WorldRun.CanReopenShop && WorldRun.SecuredCities == 1;
        int? board = CityLeaderboardOnLoad;
        bool openRuns = RunLeaderboardOnLoad;
        RunLeaderboardOnLoad = false;
        OpenMapOnLoad = false;
        CityLeaderboardOnLoad = null;
        selected = Mathf.Clamp(board ?? WorldRun.City, 0, WorldRun.LastCity);
        if (showMap && WorldRun.PendingChapter != 0)
        {
            Open(Page.Trail);
            ShowChapter(openRuns, board);
            return;
        }
        if (showMap && WorldRun.Current == WorldRun.Stage.Result)
        {
            ShowResults();
            if (openRuns)
                OpenRanks(false);
        }
        else if (showMap && WorldRun.Current == WorldRun.Stage.Shop)
            OpenShop();
        else if (showMap && board.HasValue)
            OpenRanks(true);
        else if (showMap && WorldRun.Current == WorldRun.Stage.Map)
            ToMap();
        else
            Open(Page.Menu);
    }

    private void OnEnable()
    {
        LeaderboardCache.BoardChanged += OnBoardChanged;
        HttpLeaderboards.RunDelivered += OnRunDelivered;
        LocalizationTables.LanguageChanged += Localize;
    }

    private void OnDisable()
    {
        LeaderboardCache.BoardChanged -= OnBoardChanged;
        HttpLeaderboards.RunDelivered -= OnRunDelivered;
        LocalizationTables.LanguageChanged -= Localize;
    }

    private void OnApplicationFocus(bool hasFocus)
    {
        if (!YandexGamesSdk.SdkAvailable)
            GameAudioSettings.SetPlatformMuted(!hasFocus);
    }

    private void Update()
    {
#if UNITY_EDITOR
        if (Progression != progression)
            Progression = progression;
#endif
        if (storyRoot != null)
        {
            LayoutChapter();
            if (Keyboard.current != null && Keyboard.current.spaceKey.wasPressedThisFrame)
                AdvanceChapter();
            return;
        }
        if (lastStoryInput == Time.frameCount)
            return;
        AnimateUnlock();
        if (posterHover != null && (page != Page.Trail || helpOverlay.gameObject.activeSelf))
            posterHover.Hide();
        if (Keyboard.current == null || leaving || YandexGamesSdk.PlatformPaused || nickname.isFocused
            || helpOverlay.IntroducingShop)
            return;
        if (Keyboard.current.spaceKey.wasPressedThisFrame)
        {
            if (helpOverlay.gameObject.activeSelf)
                helpOverlay.ContinueToDuel();
            else
                ContinueFromKeyboard();
            return;
        }
        if (!Keyboard.current.escapeKey.wasPressedThisFrame)
            return;
        if (helpOverlay.gameObject.activeSelf)
            DismissHelp();
        else if (!nickname.isFocused)
            GoBack();
    }

    private void Localize()
    {
        if (mapInput == null)
            return;
        gallery.Localize();
        if (nickname.placeholder is TMP_Text label)
            label.text = LocalizationTables.Get("nickname_placeholder");
        Refresh();
        helpOverlay.RefreshText();
        if (storyRoot != null)
            WriteChapter();
    }

    private void StartTraining()
    {
        MainMenuController.StartTraining("GameScene");
    }

    private void Begin()
    {
        WorldRun.Begin();
        selected = 0;
        Play();
    }

    private void Play()
    {
        if (CanPlay)
        {
            MainMenuController.StartCity(selected, "GameScene");
        }
    }

    private void PlayFromBoard()
    {
        if (!PlayFromBoardAvailable)
            return;
        if (MenuRanks)
        {
            if (!HasRun)
                Begin();
            return;
        }

        // Neither the browsed leaderboard nor the selected map pin changes progress.
        selected = WorldRun.City;
        Play();
    }

    private void ToMap()
    {
        WorldRun.Current = WorldRun.Stage.Map;
        selected = WorldRun.City;
        Open(Page.Trail);
    }

    private void OpenRange()
    {
        if (WorldRun.Current != WorldRun.Stage.Shop || leaving || YandexGamesSdk.PlatformPaused)
            return;
        leaving = true;
        TrainingSession.CancelPending();
        WorldRun.Current = WorldRun.Stage.Range;
        UnityEngine.SceneManagement.SceneManager.LoadScene("GameScene");
    }

    private void OpenShop()
    {
        if (WorldRun.Current != WorldRun.Stage.Shop && !WorldRun.CanReopenShop)
            return;
        WorldRun.Current = WorldRun.Stage.Shop;
        selected = WorldRun.City;
        Open(Page.Shop);
    }

    private void GoBack()
    {
        switch (page)
        {
            case Page.Trail:
                if (WorldRun.CanReopenShop)
                    Open(Page.Confirm);
                else
                {
                    WorldRun.Current = WorldRun.Stage.Menu;
                    Open(Page.Menu);
                }
                break;
            case Page.Ranks:
                Open(rankPage);
                if (InResults)
                {
                    LayoutNickname(resumeNickname && !submitted);
                    if (!submitted && CanSubmitRun)
                        StartCoroutine(RequestNickname());
                }
                else if (rankPage == Page.Trail)
                    Focus(rankOrigin);
                break;
            case Page.Shop: ToMap(); break;
            case Page.Confirm:
                if (WorldRun.Current == WorldRun.Stage.Shop)
                    OpenShop();
                else
                    Open(Page.Trail);
                break;
            case Page.Defeat:
            case Page.Result: ExitResult(false); break;
        }
    }

    private void Focus(string path) => gallery.Get<Button>(path).Select();

    private void Open(Page next)
    {
        posterHover?.Hide();
        page = next;
        bool menu = page == Page.Menu;
        bool trail = !menu && !MenuRanks && page != Page.Defeat;
        gallery.ShowMapArt(trail, page == Page.Defeat ? WorldRun.Scenery : null);
        gallery.Show("First", menu && TrainingSession.IsFirstLaunch);
        gallery.Show("Return", menu && !TrainingSession.IsFirstLaunch);
        gallery.Show("Trail", trail);
        gallery.Show("DefeatedBy", page == Page.Defeat && WorldRun.Opponent != null);
        gallery.Get<Image>("DefeatedBy").sprite = page == Page.Defeat ? WorldRun.Opponent : null;
        mapInput.interactable = page == Page.Trail;
        mapInput.blocksRaycasts = page == Page.Trail;
        gallery.Show("Shade", !menu && page != Page.Trail);
        LayoutNickname(false);
        gallery.Show("Ranks/Play", PlayFromBoardAvailable);
        gallery.Part("Ranks").anchoredPosition = new Vector2(0, PlayFromBoardAvailable ? 36.5f : -2.5f);
        gallery.Show("Ranks", page == Page.Ranks);
        gallery.Show("Shop", page == Page.Shop);
        gallery.Show("Confirm", page == Page.Confirm);
        gallery.Show("Result", page == Page.Result);
        gallery.Show("Defeat", page == Page.Defeat);
        Refresh();
        Focus(page switch
        {
            Page.Menu => TrainingSession.IsFirstLaunch ? "First/Play" : "Return/Play",
            Page.Ranks => PlayFromBoardAvailable ? "Ranks/Play" : "Ranks/Close",
            Page.Shop => "Shop/Next",
            Page.Confirm => "Confirm/Resume",
            Page.Defeat => "Defeat/Play",
            Page.Result => "Result/Play",
            _ => "Trail/Card/Play"
        });

        if (page == Page.Trail && firstShopPending)
        {
            firstShopPending = false;
            mapInput.blocksRaycasts = false;
            ShowStep(HelpStep.FirstShop);
        }
    }

    private void Refresh()
    {
        if (page == Page.Menu)
        {
            string logo = LocalizationTables.IsRussian ? "Title-RU" : "Title-EN";
            gallery.Picture("First/Title", logo);
            gallery.Picture("Return/Title", logo);
            gallery.Write("Return/Goal/Amount", Goal(HttpLeaderboards.RichestBoard, CityProgress.BestRun));
            return;
        }
        if (page != Page.Defeat && !MenuRanks)
            SelectTown(selected);

        switch (page)
        {
            case Page.Ranks: DrawRanks(); break;
            case Page.Shop: DrawShop(); break;
            case Page.Confirm:
                bool backToShop = WorldRun.Current == WorldRun.Stage.Shop;
                gallery.Show("Confirm/Resume/Icon", backToShop);
                gallery.Write("Confirm/Resume/Label", backToShop
                    ? Copy("back_shop") : LocalizationTables.Get("continue").ToUpperInvariant());
                gallery.Write("Confirm/Ahead", Format("ahead", WorldRun.LastCity + 1 - WorldRun.City));
                gallery.Write("Confirm/Total", Format("after_spending", WorldRun.NetWorth));
                gallery.Write("Confirm/Finish/Label", Format("leave_with", WorldRun.NetWorth));
                break;
            case Page.Result:
            case Page.Defeat: DrawResult(); break;
        }
    }

    private void SelectTown(int index)
    {
        selected = index;
        bool shop = WorldRun.CanReopenShop || WorldRun.Current == WorldRun.Stage.Shop;
        gallery.Show("Trail/Header/Shop", shop);
        pulse = null;
        gallery.Write("Trail/Header/Cash/Label", Copy(HasRun ? "cash" : "best_run"));
        gallery.Write("Trail/Header/Cash/Amount", "$" + (HasRun ? WorldRun.NetWorth : CityProgress.BestRun));
        int wanted = UpdateMapPoster();
        for (int i = 0; i <= WorldRun.LastCity; i++)
        {
            string path = "Trail/Route/Town" + i;
            bool secured = HasRun ? i < WorldRun.SecuredCities : CityProgress.HasClearedCity(i);
            bool locked = HasRun ? i > WorldRun.City : !CityProgress.IsUnlocked(i);
            bool active = i == index;
            var town = gallery.Get<Image>(path + "/Town");
            town.color = locked || secured ? new Color(.5f, .5f, .5f, 1f) : Color.white;
            town.rectTransform.localScale = Vector3.one * (locked ? .8f : active ? 1.06f : 1f);
            if (shop && i == WorldRun.City)
            {
                pulse = town.rectTransform;
            }
            gallery.Show(path + "/Glint", active && i != wanted);
            string plate = path + "/Plate";
            gallery.Picture(plate, active ? "plaque_strongteal_434x88" : "plaque_wood_434x88");
            var plaque = gallery.Get<Image>(plate);
            plaque.color = active ? Color.white : new Color(1f, 1f, 1f, locked ? .72f : .89f);
            gallery.Show(plate + "/State", locked || secured);
            gallery.Picture(plate + "/State", secured ? "icon_check_68ffcd" : "icon_lock_fff2ce");
            var label = gallery.Get<Text>(plate + "/TownName");
            label.text = (i + 1) + " · " + Town(i);
            label.rectTransform.anchoredPosition = new Vector2(locked || secured ? 24 : 0, 1);
            label.rectTransform.sizeDelta = new Vector2(gallery.Part(plate).rect.width - (locked || secured ? 98 : 44), 65);
        }

        const string card = "Trail/Card/";
        const string stats = card + "Stats";
        int best = CityProgress.GetBestDollars(index);
        bool showGoal = best == 0 && index == 0 && CanPlay;
        gallery.Picture(card + "Paper", showGoal ? "panel_paper_996x434" : "panel_paper_996x375");
        gallery.Show(card + "Goal", showGoal);
        gallery.SetTownArtwork(index);
        gallery.Write(stats + "/Name", Town(index));
        gallery.Write(stats + "/Best", best > 0 ? Format("best", best) : Copy("no_record"));
        gallery.Stars(stats, CityProgress.GetStars(index));
        bool done = index < WorldRun.SecuredCities;
        gallery.Get<Button>(card + "Play").interactable = !HasRun || CanPlay;
        gallery.Write(card + "Play/Label", !HasRun ? Copy("start_run") : CanPlay ? Copy("play") :
            LocalizationTables.Get(done ? "secured" : "locked"));
        gallery.Picture(card + "Play/Icon", !HasRun || CanPlay ? "icon_play_ivory" :
            done ? "icon_check_ivory" : "icon_lock_ivory");
    }

    private void DrawShop()
    {
        string money = "$" + WorldRun.NetWorth;
        gallery.Write("Shop/Cash/Amount", money);
        gallery.Write("Trail/Header/Cash/Amount", money);
        gallery.Write("Shop/Next/Label", Format("next", Town(WorldRun.City)));
        foreach (var item in Products)
        {
            string path = Shelf + item;
            bool bought = WorldRun.HasItem(item);
            bool equipped = item == WorldRun.Equipped;
            bool switchGun = bought && WorldRun.IsGun(item) && !equipped;
            bool available = WorldRun.CanBuy(item) || switchGun;
            var buy = gallery.Get<Button>(path + "/Buy");
            if (WorldRun.IsGun(item))
            {
                // Equipped is a persistent status, including when the shop reopens.
                var state = buy.spriteState;
                state.disabledSprite = gallery.Art(equipped ? "button_primary_513x136" : "button_gold_265x136_disabled");
                buy.spriteState = state;
                buy.image.color = equipped ? new Color32(198, 242, 154, 255) : new Color32(255, 255, 255, 255);
            }
            buy.interactable = available;
            gallery.Show(path + "/Buy/Badge", !available);
            gallery.Picture(path + "/Buy/Badge", equipped ? "icon_check_ivory" :
                bought ? "icon_check_ink" : "icon_lock_6f3a20");
            var price = gallery.Get<Text>(path + "/Buy/Price");
            price.color = equipped ? new Color32(255, 249, 232, 255) : new Color32(66, 34, 22, 255);
            price.text = item == WorldRun.Item.Eagle && !bought ? Copy("win_six") :
                equipped ? Copy("equipped") : switchGun ? Copy("equip") : bought ? Copy("owned") : "$" + WorldRun.Price(item);
            price.rectTransform.anchoredPosition = new Vector2(available ? 0 : 26, 7);
            price.rectTransform.sizeDelta = new Vector2(available ? 197 : 144, 73);
        }
        gallery.Write(Shelf + "Eagle/Benefit", Copy(WorldRun.HasItem(WorldRun.Item.Eagle)
            ? "benefit_Eagle" : "falcon_locked"));
        gallery.Write(Shelf + "NewUpgrade/Benefit",
            Copy(WorldRun.HasItem(WorldRun.Item.NewGun) ? "improved_colt" : "benefit_3"));
    }

    private void OpenRanks(bool town)
    {
        rankPage = InResults ? page :
            page == Page.Menu && !HasRun ? Page.Menu : Page.Trail;
        resumeNickname = gallery.Part("Nickname").gameObject.activeSelf;
        rankOrigin = town ? "Trail/Card/CityRank" : "Trail/Header/Cash";
        rankTown = rankPage == Page.Menu ? CityProgress.HighestUnlockedCity : selected;
        cityTab = town;
        Open(Page.Ranks);
        LeaderboardCache.Refresh(Board);
    }

    private void StepRankTown(int delta)
    {
        if (page != Page.Ranks || !cityTab || helpOverlay.gameObject.activeSelf)
            return;
        const int count = WorldRun.LastCity + 1;
        rankTown = (rankTown + delta + count) % count;
        SwitchBoard(true);
    }

    private void SwitchBoard(bool town)
    {
        cityTab = town;
        DrawRanks();
        LeaderboardCache.Refresh(Board);
    }

    private void OnBoardChanged(string board)
    {
        if (mapInput == null)
            return;
        if (board == HttpLeaderboards.RichestBoard && (InResults || ResultBoard))
            ReadRunStanding();
        if (page == Page.Ranks && board == Board)
            DrawRanks();
        else if (board == HttpLeaderboards.RichestBoard)
        {
            if (page == Page.Menu)
                Refresh();
            else if (InResults)
                DrawResult();
        }
    }

    private static string Goal(string board, int best)
    {
        if (LeaderboardCache.TryGet(board, out var data) && data.Ok)
        {
            if (data.UserRank > 0 && data.UserRank <= 3)
                return Format("place", data.UserRank);
            foreach (var row in data.Entries)
            {
                if (row.Rank == 3 && row.Score >= best)
                    return Format("gap", row.Score + 1 - best);
            }
            if (data.UserRank > 0)
                return Format("place", data.UserRank);
        }
        return best > 0 ? Format("best", best) : Copy("first_cash");
    }

    private void DrawRanks()
    {
        if (PlayFromBoardAvailable)
            gallery.Write("Ranks/Play/Label", MenuRanks ? Copy("start_run") : Format("next", Town(WorldRun.City)));

        foreach (bool towns in new[] { false, true })
        {
            string tab = towns ? "Ranks/Towns" : "Ranks/Runs";
            bool current = towns == cityTab;
            gallery.Picture(tab, current ? "plaque_strongteal_395x136" : "plaque_paper_395x136");
            gallery.Get<Text>(tab + "/Label").color = current
                ? new Color32(255, 249, 232, 255) : new Color32(66, 34, 22, 255);
        }
        gallery.Show("Ranks/Scope", !cityTab);
        gallery.Show("Ranks/City", cityTab);
        if (cityTab)
        {
            const string city = "Ranks/City";
            gallery.Write(city + "/Name", Town(rankTown));
            gallery.Stars(city, CityProgress.GetStars(rankTown));

            // Center the name and all three star slots together in either language.
            var label = gallery.Get<Text>(city + "/Name");
            float width = Mathf.Min(label.preferredWidth, label.rectTransform.rect.width);
            float step = gallery.Part(city + "/Star0").rect.width + 2f;
            const float gap = 14f;
            label.rectTransform.anchoredPosition = Vector2.left * ((3 * step - 2 + gap) / 2);
            for (int i = 0; i < 3; i++)
                gallery.Part(city + "/Star" + i).anchoredPosition =
                    new Vector2((width + gap) / 2 + (i - 1) * step, i == 1 ? 3f : 0f);
        }

        int best = cityTab ? CityProgress.GetBestDollars(rankTown) : CityProgress.BestRun;
        bool cached = LeaderboardCache.TryGet(Board, out var data);
        bool hasEntries = cached && data.Ok && data.Entries.Length > 0;
        gallery.Show("Ranks/Message", !hasEntries);
        if (!hasEntries)
        {
            string key = !HttpLeaderboards.OnlineAccessAllowed || (cached && !data.Ok)
                ? "leaderboard_unavailable" : cached ? "leaderboard_empty" : "leaderboard_loading";
            gallery.Write("Ranks/Message", LocalizationTables.Get(key));
        }

        for (int i = 0; i < 3; i++)
            gallery.Show("Ranks/Row" + i, false);
        if (hasEntries)
        {
            foreach (var entry in data.Entries)
            {
                if (entry.Rank == data.UserRank)
                    best = Mathf.Max(best, entry.Score);
                if (entry.Rank < 1 || entry.Rank > 3)
                    continue;
                string row = "Ranks/Row" + (entry.Rank - 1);
                gallery.Show(row, true);
                gallery.Write(row + "/Rank", entry.Rank.ToString());
                gallery.Write(row + "/Name", data.UserRank == entry.Rank
                    ? LocalizationTables.Get("player_you") : entry.Name);
                gallery.Write(row + "/Score", "$" + entry.Score);
            }
        }
        gallery.Write("Ranks/Row3/Rank", hasEntries && data.UserRank > 0 ? data.UserRank.ToString() : "—");
        gallery.Write("Ranks/Row3/Name", LocalizationTables.Get("player_you"));
        gallery.Write("Ranks/Row3/Score", "$" + best);
        gallery.Write("Ranks/Goal", Goal(Board, best));
    }

    private void AttachNicknameField()
    {
        var field = (RectTransform)nickname.transform;
        field.SetParent(gallery.Part("Nickname"), false);
        field.anchorMin = field.anchorMax = field.pivot = Vector2.one * .5f;
        field.anchoredPosition = new Vector2(-125, 3);
        field.sizeDelta = new Vector2(510, 86);
        field.localScale = Vector3.one;
        nickname.gameObject.SetActive(true);
        nickname.textComponent.richText = false;
        nickname.textComponent.fontSize = 39;
        if (nickname.placeholder is TMP_Text label)
        {
            label.fontSize = 33;
            label.text = LocalizationTables.Get("nickname_placeholder");
        }
        var submit = gallery.Bind("Nickname/Send", () => SubmitRun(PlayerIdentity.SanitizeName(nickname.text)));
        nickname.onValueChanged.AddListener(value =>
            submit.interactable = PlayerIdentity.SanitizeName(value).Length >= 2);
    }

    private void ShowResults()
    {
        submitted = false;
        previousRunBest = WorldRun.PreviousBest;
        previousRunRank = runRank = serverBest = 0;
        rankConfirmed = false;
        rankUnavailable = !HttpLeaderboards.OnlineAccessAllowed || HttpLeaderboards.Instance == null;
        rankPending = !rankUnavailable;
        if (LeaderboardCache.TryGet(HttpLeaderboards.RichestBoard, out var cached) && cached.Ok)
        {
            ReadRunStanding(snapshot: true);
            previousRunRank = runRank;
            previousRunBest = Mathf.Max(previousRunBest, serverBest);
        }
        Open(WorldRun.Defeated ? Page.Defeat : Page.Result);
        SetNicknameVisible(false);
        if (!CanSubmitRun)
        {
            if (HttpLeaderboards.OnlineAccessAllowed)
                LeaderboardCache.Refresh(HttpLeaderboards.RichestBoard);
            return;
        }
        SetNicknameVisible(!PlayerIdentity.HasNickname);
        StartCoroutine(RequestNickname());
    }

    private void SetNicknameVisible(bool visible)
    {
        LayoutNickname(visible);
        if (visible)
        {
            nickname.SetTextWithoutNotify(PlayerIdentity.Nickname);
            gallery.Get<Button>("Nickname/Send").interactable = PlayerIdentity.HasNickname;
        }
    }

    // Both result panels use a sliced background and centre-anchored children.
    // Insert a row between the rank and Play, inheriting the panel's orientation scale.
    private void LayoutNickname(bool visible)
    {
        var row = gallery.Part("Nickname");
        var panel = visible ? gallery.Part(page.ToString()) : (RectTransform)row.parent;
        if (visible == (row.parent != gallery.transform))
        {
            gallery.Show("Nickname", visible);
            return;
        }

        var play = (RectTransform)panel.Find("Play");
        var exit = (RectTransform)panel.Find("Exit");
        float shift = (row.rect.height + 25f) * (visible ? .5f : -.5f);
        panel.sizeDelta += Vector2.up * (2f * shift);
        foreach (RectTransform child in panel)
        {
            if (child != row)
                child.anchoredPosition += Vector2.up * (child == play || child == exit ? -shift : shift);
        }

        row.SetParent(visible ? panel : gallery.transform, false);
        if (visible)
        {
            var rank = (RectTransform)panel.Find("Rank");
            float top = rank.anchoredPosition.y + rank.rect.yMin;
            float bottom = play.anchoredPosition.y + play.rect.yMax;
            row.anchoredPosition = new Vector2(0, (top + bottom) * .5f);
        }
        gallery.Show("Nickname", visible);
    }

    private IEnumerator RequestNickname()
    {
        sdkNickname = null;
#if UNITY_WEBGL && !UNITY_EDITOR
        Qdg_QueryRunNickname(gameObject.name, nameof(OnRunNickname));
        float deadline = Time.realtimeSinceStartup + 3f;
        while (InResults && !submitted && sdkNickname == null && Time.realtimeSinceStartup < deadline)
            yield return null;
#endif
        if (InResults && !submitted)
        {
            if (!string.IsNullOrEmpty(sdkNickname))
                SubmitRun(sdkNickname);
            else if (PlayerIdentity.HasNickname)
                SubmitRun(PlayerIdentity.Nickname);
        }
        yield break;
    }

    public void OnRunNickname(string value) => sdkNickname = PlayerIdentity.SanitizeName(value);

    private void SubmitRun(string value)
    {
        if (submitted || !InResults || value.Length < 2)
            return;
        PlayerIdentity.Nickname = value;
        submitted = true;
        SetNicknameVisible(false);
        HttpLeaderboards.QueueRun(WorldRun.NetWorth);
        if (HttpLeaderboards.HasPendingRecord(HttpLeaderboards.RichestBoard))
        {
            rankPending = true;
            HttpLeaderboards.Instance?.FlushPending();
        }
        else
        {
            // A tied or lower result is not posted. Refresh it explicitly,
            // since there will be no delivery callback for this run.
            LeaderboardCache.Refresh(HttpLeaderboards.RichestBoard);
        }
        DrawResult();
    }

    private void ReadRunStanding(bool snapshot = false)
    {
        if (submitted && HttpLeaderboards.HasPendingRecord(HttpLeaderboards.RichestBoard))
            return;
        const string boardId = HttpLeaderboards.RichestBoard;
        bool stale = LeaderboardCache.IsStale(boardId);
        if (!LeaderboardCache.TryGet(boardId, out var board) || !board.Ok || (stale && !snapshot))
        {
            // A failed refresh must not undo a rank returned by the score POST.
            rankUnavailable = !rankConfirmed;
            return;
        }

        rankUnavailable = stale || !HttpLeaderboards.OnlineAccessAllowed || HttpLeaderboards.Instance == null;
        runRank = board.UserRank;
        foreach (var entry in board.Entries)
            if (entry.Rank == runRank && runRank > 0)
                serverBest = Mathf.Max(serverBest, entry.Score);
        rankPending = !submitted && CanSubmitRun && WorldRun.NetWorth > serverBest;
        rankConfirmed = !snapshot && !rankPending && !rankUnavailable;
    }

    private void OnRunDelivered(int score, HttpLeaderboards.ScoreResponse response)
    {
        if ((!InResults && !ResultBoard) || !submitted || score < WorldRun.NetWorth)
            return;

        rankPending = false;
        rankUnavailable = response == null || !response.ok;
        rankConfirmed = !rankUnavailable;
        if (!rankUnavailable)
        {
            runRank = response.rank;
            serverBest = response.best;
            if (!response.accepted)
                previousRunBest = Mathf.Max(previousRunBest, response.best);
        }
        if (InResults)
            DrawResult();
    }

    private string ResultRank()
    {
        if (rankUnavailable)
            return runRank > 0 ? Format("place_offline", runRank) : LocalizationTables.Get("leaderboard_unavailable");
        if (rankPending)
        {
            if (runRank > 0)
                return Format("place_pending", runRank);
            if (CanSubmitRun && !submitted && !PlayerIdentity.HasNickname)
                return Copy("place_name");
            return LocalizationTables.Get("leaderboard_loading");
        }
        if (runRank <= 0)
            return Copy("no_place");
        return Format(rankConfirmed && runRank == previousRunRank ? "same_place" : "place", runRank);
    }

    private void DrawResult()
    {
        string view = page.ToString();
        int best = Mathf.Max(CityProgress.BestRun, serverBest);
        bool record = WorldRun.NetWorth > previousRunBest && WorldRun.NetWorth == best;
        gallery.Write(view + "/Amount", "$" + WorldRun.NetWorth);
        gallery.Write(view + "/Best", Format(record ? "run_record" : "best", best));
        gallery.Get<Text>(view + "/Best").color = record
            ? new Color32(10, 111, 77, 255) : new Color32(111, 58, 32, 255);
        gallery.Write(view + "/Rank", ResultRank());

        if (page == Page.Defeat)
        {
            string opponent = WorldRun.LostToLeader != null ? Copy(WorldRun.LostToLeader + "_gang") :
                WorldRun.LostToGang >= 0 ? Gang(WorldRun.LostToGang) :
                LocalizationTables.Get("enemy_" + WorldRun.OpponentId, LocalizationTables.Get("enemy"));
            gallery.Write("Defeat/Heading", Copy(WorldRun.FalseStart ? "false_start" : "run_over"));
            gallery.Write("Defeat/Cause", WorldRun.FalseStart ? Copy("wait_next") : Format("faster", opponent));
            gallery.Write("Defeat/Town", Format("lost", Town(WorldRun.City)));
            gallery.Write("Defeat/Loss", "−$" + WorldRun.LostDollars);
            return;
        }

        bool complete = WorldRun.SecuredCities == WorldRun.LastCity + 1;
        gallery.Picture("Result/Medal", complete ? "Victory" : "icon_warn");
        gallery.Write("Result/Heading", Copy(complete ? "complete" : "run_over"));
        gallery.Write("Result/Towns", complete ? Copy("total_towns") :
            Format("secured_count", WorldRun.SecuredCities));
    }

    private void ExitResult(bool restart)
    {
        if (leaving || !InResults)
            return;
        leaving = true;
        if (!submitted && CanSubmitRun && PlayerIdentity.HasNickname)
            SubmitRun(PlayerIdentity.Nickname);

        YandexGamesSdk.ShowRunResultAd(() =>
        {
            leaving = false;
            WorldRun.ClearResultArt();
            if (restart)
                MainMenuController.StartNewRun();
            else
            {
                WorldRun.Current = WorldRun.Stage.Menu;
                Open(Page.Menu);
            }
        });
    }

    private void StartHelp(bool shop)
    {
        beforeHelp = selected;
        ShowStep(shop ? HelpStep.ShopBalance : HelpStep.MapRoute);
    }

    private RectTransform HelpTarget(HelpStep step, out RectTransform[] visible)
    {
        visible = null;
        switch (step)
        {
            case HelpStep.MapRoute:
                var route = gallery.Part("Trail/Route");
                visible = new RectTransform[route.childCount];
                for (int i = 0; i < visible.Length; i++)
                    visible[i] = (RectTransform)route.GetChild(i);
                return visible[0];
            case HelpStep.CityEarnings: return gallery.Part("Trail/Card/Stats");
            case HelpStep.LeaderboardButton: return gallery.Part("Trail/Card/CityRank");
            case HelpStep.CityLeaderboard:
                visible = new[] { gallery.Part("Ranks") };
                return gallery.Part("Ranks/Close");
            case HelpStep.PlayTown: return gallery.Part("Trail/Card/Play");
            case HelpStep.FirstShop: return gallery.Part("Trail/Header/Shop");
            case HelpStep.ShopRange: return gallery.Part("Shop/Range");
            default: return gallery.Part("Shop/Cash");
        }
    }

    private void ShowStep(HelpStep step)
    {
        if (step == HelpStep.CityEarnings)
            SelectTown(0);
        if (step == HelpStep.CityLeaderboard)
            OpenRanks(true);
        if (step == HelpStep.PlayTown)
        {
            if (HasRun) ToMap(); else Open(Page.Trail);
        }
        var target = HelpTarget(step, out var visible);
        helpOverlay.Show(step, target, visible, () =>
        {
            GameAudioSettings.PlayButtonClick(buttonClick);
            if (step == HelpStep.FirstShop)
            {
                helpOverlay.gameObject.SetActive(false);
                OpenShop();
            }
            else if (step == HelpStep.ShopBalance)
                ShowStep(HelpStep.ShopRange);
            else if (step == HelpStep.ShopRange)
                DismissHelp();
            else if (step == HelpStep.PlayTown)
            {
                helpOverlay.gameObject.SetActive(false);
                if (HasRun) Play(); else Begin();
            }
            else
                ShowStep((HelpStep)((int)step + 1));
        });
    }

    private void DismissHelp()
    {
        helpOverlay.gameObject.SetActive(false);
        if (page == Page.Shop)
        {
            Focus("Shop/Help");
            return;
        }
        selected = beforeHelp;
        Open(Page.Trail);
        Focus("Trail/Header/Help");
    }

#if UNITY_EDITOR
    private (GameObject view, bool active)[] savedViews;

    public void PreviewHelpStep(HelpStep step, string text)
    {
        if (savedViews == null)
        {
            var views = new[] { "First", "Return", "Trail", "Shade", "Shop", "Ranks",
                "Ranks/City", "Ranks/Scope", "Ranks/Play" };
            savedViews = System.Array.ConvertAll(views, key =>
            {
                GameObject view = gallery.Part(key).gameObject;
                return (view, view.activeSelf);
            });
        }
        gallery.Show("First", false);
        gallery.Show("Return", false);
        gallery.Show("Trail", true);
        gallery.Show("Ranks", step == HelpStep.CityLeaderboard);
        gallery.Show("Ranks/City", step == HelpStep.CityLeaderboard);
        gallery.Show("Ranks/Scope", false);
        gallery.Show("Ranks/Play", false);
        bool shop = step == HelpStep.ShopBalance || step == HelpStep.ShopRange;
        gallery.Show("Shop", shop);
        gallery.Show("Shade", step == HelpStep.CityLeaderboard || shop);
        var target = HelpTarget(step, out var visible);
        helpOverlay.Preview(step, target, visible, text);
    }

    public void ClearHelpPreview()
    {
        if (savedViews == null)
            return;
        helpOverlay.ClearPreview();
        foreach (var (view, active) in savedViews)
            view.SetActive(active);
        savedViews = null;
    }
#endif
}




