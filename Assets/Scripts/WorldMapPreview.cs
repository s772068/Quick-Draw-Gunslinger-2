using System.Collections;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;
using HelpStep = MapHelpOverlay.Step;

public sealed class WorldMapPreview : MonoBehaviour
{
    private const string GameSceneName = "GameScene";
    private const float LockedBrightness = 0.82f;

    internal static bool OpenMapOnLoad { private get; set; }
    internal static int? CityLeaderboardOnLoad { private get; set; }
    internal static bool HideKeyboardHints { get; private set; }

    [SerializeField] private GameObject menuScreen, mapScreen;
    [SerializeField] private GameObject runShopModal, runResultModal;
    [SerializeField] private Button mapHelpButton, shopHelpButton;
    [SerializeField] private RectTransform cityEarningsPanel, cityLeaderboardPanel, shopBalance;
    [SerializeField] private MapHelpOverlay helpOverlay;
    [SerializeField] private Sprite armorIcon, armorEquippedIcon;
    [SerializeField] private Sprite wornColtIcon, wornColtEquippedIcon, wornColtUpgradeIcon;
    [SerializeField] private Sprite gunslingersColtIcon, gunslingersColtEquippedIcon, gunslingersColtUpgradeIcon;
    [SerializeField] private Sprite shopBuyIcon, shopBoughtIcon;
    [SerializeField] private Button startButton, trainingButton, backButton, soundButton;
    [SerializeField] private Sprite soundOn, soundOff;
    [SerializeField] private Sprite[] ratings;
    [SerializeField] private Image[] townPortraits;
    [SerializeField] private TextMeshProUGUI[] townNames;
    [SerializeField] private Button[] townButtons;
    [SerializeField] private Image[] highlights;
    [SerializeField] private Image[] townLocks;
    [SerializeField] private Sprite citySecuredIcon;
    [SerializeField] private RectTransform modal;
    [SerializeField] private Button backdrop, mapPlay, modalPlay, close;
    [SerializeField] private GameObject leaderboardModal;
    [SerializeField] private Button leaderboardButton, balanceButton, leaderboardBackdrop, leaderboardClose;
    [SerializeField] private Button totalNetWorthLeaderboard;
    [SerializeField] private TextMeshProUGUI leaderboardTitle, leaderboardStatus;
    [SerializeField] private TextMeshProUGUI[] leaderboardColumns;
    [SerializeField] private TextMeshProUGUI mapName, mapMoney, modalName, modalMoney, totalBalance;
    [SerializeField] private Image mapStars, modalStars, portrait, mapPlayIcon, modalPlayIcon;
    [SerializeField] private Sprite lockedPlayIcon;
    [SerializeField] private AudioSource menuMusic;
    [SerializeField] private AudioClip buttonClick;

    [Tooltip("In Editor Play Mode, treat the Start button as a first launch.")]
    [SerializeField] private bool simulateFirstLaunch;

    [Tooltip("Hide the D, P, and F labels on duel buttons. Keyboard controls still work.")]
    [SerializeField] private bool hideKeyboardHints;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetKeyboardHintSetting() => HideKeyboardHints = false;

    private TextMeshProUGUI mapPlayLabel, modalPlayLabel;
    private Sprite mapPlaySprite, modalPlaySprite;
    private int selected;
    private Button leaderboardOrigin;
    private bool returnToTownModal;
    private string activeBoard;
    private readonly List<TextMeshProUGUI[]> leaderboardRows = new List<TextMeshProUGUI[]>();
    private GameObject runModal;
    private bool runSubmitted;
    private bool exitingRunResult;
    private string sdkNickname;
    private int cityBeforeHelp;
    private bool mapHelpActive;

#if UNITY_WEBGL && !UNITY_EDITOR
    [DllImport("__Internal")] private static extern void Qdg_QueryRunNickname(string target, string callback);
#endif

    private void OnEnable()
    {
        LeaderboardCache.BoardChanged += OnLeaderboardChanged;
        LocalizationTables.LanguageChanged += ApplyLocalizedTexts;
    }

    private void OnDisable()
    {
        LeaderboardCache.BoardChanged -= OnLeaderboardChanged;
        LocalizationTables.LanguageChanged -= ApplyLocalizedTexts;
        if (helpOverlay != null)
            helpOverlay.gameObject.SetActive(false);
    }

    private void OnApplicationFocus(bool hasFocus)
    {
        if (!YandexGamesSdk.SdkAvailable)
            GameAudioSettings.SetPlatformMuted(!hasFocus);
    }

    private void Start()
    {
        runShopModal.SetActive(false);
        runResultModal.SetActive(false);
        if (helpOverlay != null)
            helpOverlay.gameObject.SetActive(false);

        if (menuMusic != null)
            menuMusic.Play();

#if UNITY_EDITOR
        if (simulateFirstLaunch)
            TrainingSession.SimulateFirstLaunch();
#endif
        var input = GetComponentInChildren<InputSystemUIInputModule>();
        if (input.actionsAsset == null || input.point == null)
            input.AssignDefaultActions();

        mapPlayLabel = mapPlay.GetComponentInChildren<TextMeshProUGUI>(true);
        modalPlayLabel = modalPlay.GetComponentInChildren<TextMeshProUGUI>(true);
        mapPlaySprite = mapPlayIcon.sprite;
        modalPlaySprite = modalPlayIcon.sprite;
        for (int i = 0; i < townButtons.Length; i++)
        {
            int index = i;
            townButtons[index].onClick.AddListener(() => OpenTown(index));
        }

        backdrop.onClick.AddListener(CloseModal);
        close.onClick.AddListener(CloseModal);
        leaderboardButton.onClick.AddListener(() => OpenLeaderboard(leaderboardButton, cityBoard: true, returnToTown: true));
        totalNetWorthLeaderboard.onClick.AddListener(() => OpenLeaderboard(totalNetWorthLeaderboard));
        balanceButton.onClick.AddListener(ReopenShop);
        leaderboardBackdrop.onClick.AddListener(CloseLeaderboard);
        leaderboardClose.onClick.AddListener(CloseLeaderboard);
        mapPlay.onClick.AddListener(PlaySelectedCity);
        modalPlay.onClick.AddListener(PlaySelectedCity);
        startButton.onClick.AddListener(OnStartClicked);
        trainingButton.onClick.AddListener(StartTraining);
        backButton.onClick.AddListener(ShowMenu);
        soundButton.onClick.AddListener(ToggleSound);
        if (mapHelpButton != null)
            mapHelpButton.onClick.AddListener(BeginMapHelp);
        if (shopHelpButton != null)
            shopHelpButton.onClick.AddListener(BeginShopHelp);
        UpdateSoundIcon();
        modal.gameObject.SetActive(false);
        leaderboardModal.SetActive(false);

        if (OpenMapOnLoad)
        {
            OpenMapOnLoad = false;
            int? leaderboardCity = CityLeaderboardOnLoad;
            CityLeaderboardOnLoad = null;
            int city = WorldRun.Current is WorldRun.Stage.Shop or WorldRun.Stage.Result
                ? WorldRun.City
                : leaderboardCity ?? PlayerPrefs.GetInt(MainMenuController.SelectedCityPrefsKey, 0);
            if (city >= 0 && city < townButtons.Length)
                selected = city;
            ShowMap();
            if (WorldRun.Current == WorldRun.Stage.Shop)
                ShowShop();
            else if (WorldRun.Current == WorldRun.Stage.Result)
                StartCoroutine(ShowRunResult());
            else if (leaderboardCity == selected)
                OpenLeaderboard(leaderboardButton, cityBoard: true);
        }
        else
        {
            ShowMenu();
        }

        ApplyLocalizedTexts();

        if (buttonClick != null)
        {
            buttonClick.LoadAudioData();
            foreach (var button in GetComponentsInChildren<Button>(true))
                button.onClick.AddListener(() => GameAudioSettings.PlayButtonClick(buttonClick));
        }
    }

    private void OnStartClicked()
    {
        if (TrainingSession.IsFirstLaunch)
            StartTraining();
        else
        {
            WorldRun.Begin();
            ResumeRun();
        }
    }

    private void StartTraining()
    {
        HideKeyboardHints = hideKeyboardHints;
        MainMenuController.StartTraining(GameSceneName);
    }

    private void PlaySelectedCity()
    {
        HideKeyboardHints = hideKeyboardHints;
        MainMenuController.StartCity(selected, GameSceneName);
    }

    private void ShowMap()
    {
        balanceButton.interactable = WorldRun.CanReopenShop;
        RefreshTownAccess();
        SelectTown(selected);
        menuScreen.SetActive(false);
        mapScreen.SetActive(true);
        townButtons[selected].Select();
    }

    private void ShowMenu()
    {
        if (runModal != null)
            return;
        if (WorldRun.Current == WorldRun.Stage.Map)
        {
            ShowAbortConfirmation();
            return;
        }
        mapScreen.SetActive(false);
        menuScreen.SetActive(true);
        startButton.Select();
    }

    private Transform OpenRunModal(GameObject root)
    {
        CloseRunModal();
        runModal = root;
        runModal.SetActive(true);
        return root.transform.Find("Panel");
    }

    private static void SetRunText(Transform panel, string path, string value) =>
        panel.Find(path).GetComponent<TMP_Text>().text = value;

    private Button BindRunButton(Transform panel, string path, System.Action action)
    {
        var button = panel.Find(path).GetComponent<Button>();
        button.onClick.RemoveAllListeners();
        button.onClick.AddListener(() =>
        {
            GameAudioSettings.PlayButtonClick(buttonClick);
            action();
        });
        return button;
    }

    private void SelectRunModalButton()
    {
        foreach (var button in runModal.GetComponentsInChildren<Button>())
        {
            if (!button.interactable)
                continue;
            button.Select();
            break;
        }
    }

    private void CloseRunModal()
    {
        if (runModal == null)
            return;
        runModal.SetActive(false);
        runModal = null;
    }

    private void ResumeRun()
    {
        CloseRunModal();
        WorldRun.Current = WorldRun.Stage.Map;
        selected = WorldRun.City;
        ShowMap();
    }

    private void ReopenShop()
    {
        if (runModal != null || !WorldRun.CanReopenShop)
            return;
        WorldRun.Current = WorldRun.Stage.Shop;
        ShowShop();
    }

    private void ShowAbortConfirmation()
    {
        Transform panel = OpenRunModal(runResultModal);
        panel.Find("MiddleLine").gameObject.SetActive(false);
        Transform confirmation = panel.Find("MiddleLineIfAbort");
        confirmation.gameObject.SetActive(true);
        RefreshRunResultTitle(panel);
        SetRunText(confirmation, "FinalValue", "$" + WorldRun.NetWorth);
        BindRunButton(confirmation, "Continue Run", ResumeRun);
        BindRunButton(confirmation, "Exit", EndRunFromShop);
        SelectRunModalButton();
    }

    private void ShowShop()
    {
        Transform panel = OpenRunModal(runShopModal);
        BindRunButton(panel, "BottomLine/Exit", EndRunFromShop);
        BindRunButton(panel, "BottomLine/Map", ResumeRun);
        BindRunButton(panel, "BottomLine/NextCity", PlayNextCity);
        RefreshShop();
        SelectRunModalButton();
    }

    private static void RefreshShopBalance(Transform panel)
    {
        SetRunText(panel, "MiddleLine/BalanceText",
            LocalizationTables.Format("shop_net_worth", WorldRun.NetWorth));
    }

    private void RefreshShop()
    {
        Transform panel = runShopModal.transform.Find("Panel");
        RefreshShopBalance(panel);
        totalBalance.text = "$" + WorldRun.NetWorth;

        Transform rows = panel.Find("MiddleLine/ShopScroll/ShopItems");
        bool hasNewGun = WorldRun.HasItem(WorldRun.Item.NewGun);
        BindRow("Armor", WorldRun.Item.Armor, WorldRun.HasItem(WorldRun.Item.Armor), armorIcon, armorEquippedIcon);
        BindRow("Gun1", null, !hasNewGun, wornColtIcon, wornColtEquippedIcon);
        BindRow("Gun1Upgrade", WorldRun.Item.BaseUpgrade, WorldRun.HasItem(WorldRun.Item.BaseUpgrade),
            wornColtUpgradeIcon, wornColtEquippedIcon);
        BindRow("Gun2", WorldRun.Item.NewGun, hasNewGun, gunslingersColtIcon, gunslingersColtEquippedIcon);
        BindRow("Gun2Upgrade", WorldRun.Item.NewUpgrade, WorldRun.HasItem(WorldRun.Item.NewUpgrade),
            gunslingersColtUpgradeIcon, gunslingersColtEquippedIcon);

        void BindRow(string name, WorldRun.Item? item, bool equipped, Sprite icon, Sprite equippedIcon)
        {
            Transform row = rows.Find(name);
            row.Find("ItemIcon").GetComponent<Image>().sprite = equipped ? equippedIcon : icon;
            bool bought = !item.HasValue || WorldRun.HasItem(item.Value);
            SetRunText(row, "Price", item.HasValue ? "$" + WorldRun.Price(item.Value) : "—");

            var purchase = row.Find("Purchase").GetComponent<Button>();
            purchase.image.sprite = bought ? shopBoughtIcon : shopBuyIcon;
            purchase.interactable = item.HasValue && WorldRun.CanBuy(item.Value);
            purchase.onClick.RemoveAllListeners();
            if (item is WorldRun.Item product)
            {
                purchase.onClick.AddListener(() =>
                {
                    GameAudioSettings.PlayButtonClick(buttonClick);
                    WorldRun.Buy(product);
                    RefreshShop();
                });
            }
        }
    }

    private void EndRunFromShop()
    {
        WorldRun.Finish();
        StartCoroutine(ShowRunResult());
    }

    private void PlayNextCity()
    {
        ResumeRun();
        PlaySelectedCity();
    }

    private IEnumerator ShowRunResult()
    {
        bool eligible = WorldRun.NetWorth > 0;
        ShowResultModal(eligible && HttpLeaderboards.OnlineAccessAllowed);
        if (eligible && HttpLeaderboards.SupportsScoreSubmission)
        {
            sdkNickname = null;
#if UNITY_WEBGL && !UNITY_EDITOR
            Qdg_QueryRunNickname(gameObject.name, nameof(OnRunNickname));
            float deadline = Time.realtimeSinceStartup + 3f;
            while (WorldRun.Current == WorldRun.Stage.Result && !runSubmitted &&
                   sdkNickname == null && Time.realtimeSinceStartup < deadline)
                yield return null;
#endif
            if (WorldRun.Current == WorldRun.Stage.Result && !runSubmitted && !string.IsNullOrEmpty(sdkNickname))
            {
                SubmitRun(sdkNickname);
                ShowResultModal(needsNickname: false);
            }
        }
        yield break;
    }

    public void OnRunNickname(string nickname) => sdkNickname = PlayerIdentity.SanitizeName(nickname);

    private static void RefreshRunResultTitle(Transform panel)
    {
        string key = panel.Find("MiddleLineIfAbort").gameObject.activeSelf
            ? "abort_run"
            : (WorldRun.Defeated ? "run_defeat" : "run_result");
        SetRunText(panel, "TopLine/Title", LocalizationTables.Get(key));
    }

    private void ShowResultModal(bool needsNickname)
    {
        Transform panel = OpenRunModal(runResultModal);
        Transform middle = panel.Find("MiddleLine");
        panel.Find("MiddleLineIfAbort").gameObject.SetActive(false);
        middle.gameObject.SetActive(true);
        RefreshRunResultTitle(panel);
        SetRunText(middle, "FinalValue", "$" + WorldRun.NetWorth);
        BindRunButton(middle, "Exit", ExitResult);
        var input = middle.Find("InputNickname").GetComponent<TMP_InputField>();
        var submit = BindRunButton(middle, "Submit",
            () => SubmitRunFromModal(PlayerIdentity.SanitizeName(input.text)));
        input.gameObject.SetActive(needsNickname);
        submit.gameObject.SetActive(needsNickname);
        input.onValueChanged.RemoveAllListeners();
        if (needsNickname)
        {
            input.text = PlayerIdentity.Nickname;
            submit.interactable = PlayerIdentity.SanitizeName(input.text).Length >= 2;
            input.onValueChanged.AddListener(value =>
                submit.interactable = PlayerIdentity.SanitizeName(value).Length >= 2);
        }
        SelectRunModalButton();
    }

    private void SubmitRunFromModal(string nickname)
    {
        SubmitRun(nickname);
        ShowResultModal(needsNickname: false);
    }

    private void SubmitRun(string nickname)
    {
        PlayerIdentity.Nickname = nickname;
        runSubmitted = true;
        HttpLeaderboards.QueueRun(WorldRun.NetWorth);
        HttpLeaderboards.Instance?.FlushPending();
    }

    private void ExitResult()
    {
        if (exitingRunResult)
            return;

        exitingRunResult = true;
        YandexGamesSdk.ShowRunResultAd(() =>
        {
            exitingRunResult = false;
            CloseRunModal();
            WorldRun.Current = WorldRun.Stage.Menu;
            runSubmitted = false;
            ShowMenu();
        });
    }

    private void ToggleSound()
    {
        GameAudioSettings.ToggleSound();
        UpdateSoundIcon();
    }

    private void UpdateSoundIcon()
    {
        soundButton.image.sprite = GameAudioSettings.SoundEnabled ? soundOn : soundOff;
    }

    private void Update()
    {
        if (helpOverlay != null && helpOverlay.gameObject.activeSelf)
        {
            if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
                DismissHelp();
            return;
        }

        if (runModal != null)
        {
            return;
        }
        if (Keyboard.current == null || !Keyboard.current.escapeKey.wasPressedThisFrame)
            return;

        if (leaderboardModal.activeInHierarchy)
            CloseLeaderboard();
        else if (modal.gameObject.activeInHierarchy)
            CloseModal();
        else if (mapScreen.activeInHierarchy)
            ShowMenu();
    }

    private void BeginMapHelp()
    {
        if (helpOverlay == null || !mapScreen.activeInHierarchy || runModal != null ||
            modal.gameObject.activeInHierarchy || leaderboardModal.activeInHierarchy)
            return;

        cityBeforeHelp = selected;
        mapHelpActive = true;
        ShowHelp(HelpStep.MapRoute, ShowCityEarningsHelp);
    }

    private void ShowCityEarningsHelp()
    {
        OpenTown(0);
        ShowHelp(HelpStep.CityEarnings, ShowCityLeaderboardButtonHelp);
    }

    private void ShowCityLeaderboardButtonHelp() =>
        ShowHelp(HelpStep.LeaderboardButton, ShowCityLeaderboardHelp);

    private void ShowCityLeaderboardHelp()
    {
        OpenLeaderboard(leaderboardButton, cityBoard: true, returnToTown: true);
        ShowHelp(HelpStep.CityLeaderboard, ShowCityPlayHelp);
    }

    private void ShowCityPlayHelp()
    {
        CloseLeaderboard();
        // Dry Creek remains inspectable after clearing it. Play points to the current city.
        if (!CanPlayTown(selected) && WorldRun.Current == WorldRun.Stage.Map)
            SelectTown(WorldRun.City);

        CloseModal();
        ShowHelp(HelpStep.PlayTown, () =>
        {
            bool canPlay = mapPlay.IsInteractable();
            helpOverlay.gameObject.SetActive(false);
            mapHelpActive = false;
            if (canPlay)
                PlaySelectedCity();
            else
                mapHelpButton.Select();
        });
    }

    private void BeginShopHelp()
    {
        if (helpOverlay != null && runModal == runShopModal)
            ShowHelp(HelpStep.ShopBalance, DismissHelp);
    }

    private RectTransform HelpTarget(HelpStep step, out RectTransform[] visible)
    {
        visible = null;
        switch (step)
        {
            case HelpStep.MapRoute:
                visible = System.Array.ConvertAll(townButtons, button => (RectTransform)button.transform);
                return visible[0];
            case HelpStep.CityEarnings:
                return cityEarningsPanel;
            case HelpStep.LeaderboardButton:
                return (RectTransform)leaderboardButton.transform;
            case HelpStep.CityLeaderboard:
                visible = new[] { cityLeaderboardPanel };
                return (RectTransform)leaderboardClose.transform;
            case HelpStep.PlayTown:
                return (RectTransform)mapPlay.transform;
            default:
                return shopBalance;
        }
    }

    private void ShowHelp(HelpStep step, System.Action advance)
    {
        RectTransform focus = HelpTarget(step, out RectTransform[] visible);
        helpOverlay.Show(step, focus, visible, () =>
        {
            GameAudioSettings.PlayButtonClick(buttonClick);
            advance();
        });
    }

#if UNITY_EDITOR
    private (GameObject view, bool active)[] helpPreviewViews;

    public void PreviewHelpStep(HelpStep step, string text)
    {
        helpPreviewViews ??= System.Array.ConvertAll(new[]
        {
            menuScreen, mapScreen, modal.gameObject, leaderboardModal, runShopModal, runResultModal
        }, view => (view, view.activeSelf));
        menuScreen.SetActive(false);
        mapScreen.SetActive(true);
        modal.gameObject.SetActive(step is HelpStep.CityEarnings or HelpStep.LeaderboardButton);
        leaderboardModal.SetActive(step == HelpStep.CityLeaderboard);
        runShopModal.SetActive(step == HelpStep.ShopBalance);
        runResultModal.SetActive(false);
        RectTransform focus = HelpTarget(step, out RectTransform[] visible);
        helpOverlay.Preview(step, focus, visible, text);
    }

    public void ClearHelpPreview()
    {
        if (helpPreviewViews == null)
            return;

        helpOverlay.ClearPreview();
        foreach (var (view, active) in helpPreviewViews)
            view.SetActive(active);
        helpPreviewViews = null;
    }
#endif

    private void DismissHelp()
    {
        helpOverlay.gameObject.SetActive(false);
        if (mapHelpActive)
        {
            mapHelpActive = false;
            leaderboardModal.SetActive(false);
            modal.gameObject.SetActive(false);
            SelectTown(cityBeforeHelp);
            mapHelpButton.Select();
        }
        else
        {
            shopHelpButton.Select();
        }
    }

    private void OpenTown(int index)
    {
        SelectTown(index);
        modal.gameObject.SetActive(true);
        close.Select();
    }

    private void OpenLeaderboard(Button origin, bool cityBoard = false, bool returnToTown = false)
    {
        leaderboardOrigin = origin;
        returnToTownModal = returnToTown;
        activeBoard = cityBoard ? LevelSystem.CityBoardId(selected) : HttpLeaderboards.RichestBoard;
        ApplyLeaderboardTitle();

        modal.gameObject.SetActive(false);
        leaderboardModal.SetActive(true);
        RenderLeaderboard();
        LeaderboardCache.Refresh(activeBoard);
        leaderboardClose.Select();
    }

    private void OnLeaderboardChanged(string board)
    {
        if (board == activeBoard && leaderboardModal.activeInHierarchy)
            RenderLeaderboard();
    }

    private void ApplyLocalizedTexts()
    {
        if (mapPlayLabel == null || !LocalizationTables.IsReady)
            return;

        SceneTextLocalizer.Apply();
        for (int i = 0; i < townNames.Length; i++)
            townNames[i].text = LocalizationTables.Get("city_" + LevelSystem.CityBoardId(i)).ToUpperInvariant();

        SelectTown(selected);
        if (runModal == runShopModal)
            RefreshShopBalance(runShopModal.transform.Find("Panel"));
        else if (runModal == runResultModal)
            RefreshRunResultTitle(runResultModal.transform.Find("Panel"));
        if (helpOverlay != null)
            helpOverlay.RefreshText();
        if (leaderboardModal.activeInHierarchy)
        {
            ApplyLeaderboardTitle();
            RenderLeaderboard();
        }
    }

    private void ApplyLeaderboardTitle()
    {
        leaderboardTitle.text = activeBoard == HttpLeaderboards.RichestBoard
            ? LocalizationTables.Get("net_worth_leaderboard", leaderboardTitle.text)
            : townNames[selected].text;
    }

    private void RenderLeaderboard()
    {
        bool cached = LeaderboardCache.TryGet(activeBoard, out var page);
        var entries = cached && page.Ok ? page.Entries : null;
        // The Worker returns the top three and up to three entries around the player.
        int count = Mathf.Min(6, entries?.Length ?? 0);
        leaderboardStatus.gameObject.SetActive(count == 0);
        if (count == 0)
        {
            if (!HttpLeaderboards.OnlineAccessAllowed || (cached && !page.Ok))
                leaderboardStatus.text = LocalizationTables.Get("leaderboard_unavailable");
            else if (!cached)
                leaderboardStatus.text = LocalizationTables.Get("leaderboard_loading");
            else
                leaderboardStatus.text = LocalizationTables.Get(LocalizationTables.Keys.LeaderboardEmpty);
        }

        for (int i = 0; i < count; i++)
        {
            if (i == leaderboardRows.Count)
                AddLeaderboardRow(i);

            var row = leaderboardRows[i];
            row[0].text = entries[i].Rank.ToString();
            row[1].text = entries[i].Name;
            row[2].text = "$" + entries[i].Score;
        }

        for (int i = 0; i < leaderboardRows.Count; i++)
            foreach (var cell in leaderboardRows[i])
                cell.gameObject.SetActive(i < count);
    }

    private void AddLeaderboardRow(int index)
    {
        var row = new TextMeshProUGUI[leaderboardColumns.Length];
        for (int i = 0; i < leaderboardColumns.Length; i++)
        {
            var heading = leaderboardColumns[i];
            var cell = Instantiate(heading, heading.transform.parent, false);
            cell.name = "Leaderboard row " + (index + 1) + " column " + (i + 1);
            cell.richText = false;
            cell.enableAutoSizing = true;
            cell.fontSizeMin = 12f;
            cell.fontSizeMax = 32f;
            cell.overflowMode = TextOverflowModes.Ellipsis;
            cell.rectTransform.anchoredPosition = heading.rectTransform.anchoredPosition
                                                 + Vector2.down * (70f + index * 60f);
            row[i] = cell;
        }
        leaderboardRows.Add(row);
    }

    private void CloseLeaderboard()
    {
        leaderboardModal.SetActive(false);
        modal.gameObject.SetActive(returnToTownModal);
        if (returnToTownModal || leaderboardOrigin == totalNetWorthLeaderboard)
            leaderboardOrigin.Select();
        else
            townButtons[selected].Select();
    }

    private void SelectTown(int index)
    {
        selected = index;
        for (int i = 0; i < highlights.Length; i++)
            highlights[i].enabled = i == index;

        mapName.text = modalName.text = townNames[index].text;
        mapMoney.text = modalMoney.text = "$" + CityProgress.GetBestDollars(index);
        mapStars.sprite = modalStars.sprite = ratings[Mathf.Clamp(CityProgress.GetStars(index), 0, ratings.Length - 1)];
        totalBalance.text = "$" + (WorldRun.Current == WorldRun.Stage.Menu ? CityProgress.BestRun : WorldRun.NetWorth);
        portrait.sprite = townPortraits[index].sprite;
        bool locked = !CanPlayTown(index);
        portrait.color = townPortraits[index].color;
        bool secured = IsTownSecured(index);
        mapPlayLabel.text = modalPlayLabel.text =
            LocalizationTables.Get(secured ? "secured" : (locked ? "locked" : "play"));
        mapPlay.interactable = modalPlay.interactable = !locked;
        mapPlayIcon.sprite = secured ? citySecuredIcon : locked ? lockedPlayIcon : mapPlaySprite;
        modalPlayIcon.sprite = secured ? citySecuredIcon : locked ? lockedPlayIcon : modalPlaySprite;
    }

    private static bool CanPlayTown(int index) => WorldRun.Current == WorldRun.Stage.Menu
        ? CityProgress.IsUnlocked(index)
        : WorldRun.Current == WorldRun.Stage.Map && index == WorldRun.City;

    private static bool IsTownSecured(int index) =>
        WorldRun.Current != WorldRun.Stage.Menu && index < WorldRun.SecuredCities;

    private void RefreshTownAccess()
    {
        for (int town = 0; town < townLocks.Length; town++)
        {
            bool unlocked = CanPlayTown(town);
            bool secured = IsTownSecured(town);
            townLocks[town].sprite = secured ? citySecuredIcon : lockedPlayIcon;
            townLocks[town].enabled = !unlocked || secured;
            townPortraits[town].color = unlocked || secured
                ? Color.white
                : new Color(LockedBrightness, LockedBrightness, LockedBrightness);
        }
    }

    private void CloseModal()
    {
        modal.gameObject.SetActive(false);
        townButtons[selected].Select();
    }
}




