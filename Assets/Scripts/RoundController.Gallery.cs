using System.Globalization;
using UnityEngine;
using UnityEngine.UI;

public partial class RoundController
{
    [SerializeField] private GalleryView gallery;
    private bool _galleryBound;
    private float _pulseUntil;
    private float _feintUntil;
    private float _introTimeLeft;
    private int _cityStars;
    private bool _newCityBest;
    private int _lessonStep;
    private RectTransform _pullView;
    private GalleryAction _drawView, _cockView, _fireView;
    private string _shownSignal = "Intro";
    private bool _showingGraduation;
    private bool _finalTrophyBound;

    private enum GalleryState { Locked, Active, Done, Ready }

    // Keep references to the frequently changing action graphics. The input handlers
    // are the same ones used by the keyboard and by the original onClick bindings.
    private sealed class GalleryAction
    {
        private readonly GalleryView view;
        private readonly Button button;
        private readonly Image icon;
        private readonly Text caption;
        private readonly GameObject check;
        private readonly GameObject pointer;
        private GalleryState? state;

        internal GalleryAction(GalleryView view, string path, UnityEngine.Events.UnityAction click)
        {
            this.view = view;
            button = view.Bind(path, click);
            icon = view.Get<Image>(path + "/Icon");
            caption = view.Get<Text>(path + "/Caption");
            check = view.Part(path + "/Done").gameObject;
            pointer = view.Part(path + "/Pointer").gameObject;
            view.Show(path + "/Key", !YandexGamesSdk.IsMobileDevice);
        }

        internal void Display(GalleryState next, bool enabled, bool suggest)
        {
            button.interactable = enabled;
            if (pointer.activeSelf != suggest)
                pointer.SetActive(suggest);
            if (state == next)
                return;

            state = next;
            bool faded = next == GalleryState.Done || next == GalleryState.Locked;
            check.SetActive(next == GalleryState.Done);
            button.image.sprite = view.Art(next switch
            {
                GalleryState.Ready => "action_ready",
                GalleryState.Active => "action_active",
                GalleryState.Done => "action_done",
                _ => "action_locked"
            });
            button.image.color = new Color(1f, 1f, 1f, faded ? .87f : 1f);
            icon.color = new Color(1f, 1f, 1f, faded ? .44f : 1f);
            caption.color = next == GalleryState.Ready ? new Color32(66, 34, 22, 255)
                : faded ? new Color32(249, 230, 198, 215) : new Color32(255, 249, 232, 255);
        }
    }

    private void BindGallery()
    {
        if (IsRange)
            BindRangeHud();
        BindExtraControls();
        _drawView = new GalleryAction(gallery, "Controls/Draw", OnDrawClicked);
        _cockView = new GalleryAction(gallery, "Controls/Pull", OnPullClicked);
        _fireView = new GalleryAction(gallery, "Controls/Fire", OnFireClicked);
        _pullView = gallery.Part("Controls/Pull");
        _rewardPlate = gallery.Part("Top/Bounty");
        _rewardLabel = gallery.Get<Text>("Top/Bounty/Amount");
        _equipmentBadge = gallery.Get<Image>("Top/Equipment");
        gallery.Bind("Sound", OnSoundClicked);
        gallery.Bind("Top/Pause", OnMenuClicked);
        gallery.Bind("Graduation/Play", StartFirstDuel);
        gallery.Bind("Graduation/Again", () => { if (!TrainingPaused) _repeatLesson = true; });
        gallery.Bind("Win/Next", OnNextRoundGdd10);
        gallery.Bind("Win/End", OnAbortToMapClicked);
        gallery.Bind("Bank/Next", OnPauseExitClicked);
        SpaceHint.Attach(gallery, "Graduation/Play", "Win/Next", "Bank/Next", "Pause/Resume", "Confirm/Resume");
        gallery.Bind("Pause/Resume", OnPauseContinueClicked);
        gallery.Bind("Pause/End", OnPauseMapAbortClicked);
        gallery.Bind("Confirm/End", OnAbortConfirmedClicked);
        gallery.Bind("Confirm/Resume", () =>
        {
            OnNoClicked();
            if (_paused)
                ClosePauseMenu();
            else
                gallery.Get<Button>("Win/Next").Select();
        });

        roundWinPanel = gallery.Part("Win").gameObject;
        levelCompletePanel = _seriesSummary = gallery.Part("Bank").gameObject;
        pauseMenuRoot = gallery.Part("Pause").gameObject;
        areYouSureAbortPanel = _areYouSure = gallery.Part("Confirm").gameObject;
        if (crossfire != null && crossfire.TryGetComponent(out Image reticle))
        {
            reticle.sprite = gallery.Art("icon_reticle");
            reticle.color = Color.white;
            reticle.preserveAspect = true;
        }

        if (_enemyMissRect != null)
        {
            _enemyMissRect.SetParent(gallery.Part("Top"), false);
            _enemyMissRect.anchorMin = _enemyMissRect.anchorMax = new Vector2(.5f, 1f);
            _enemyMissRect.pivot = new Vector2(.5f, .5f);
            _enemyMissRect.sizeDelta = new Vector2(640f, 74f);
            _enemyMissHomePos = MissMessagePosition;
            _enemyMissRect.anchoredPosition = _enemyMissHomePos;
        }
        if (_enemyShotDelayDebug != null && _enemyShotDelayDebug.transform.parent is RectTransform timeDebug)
        {
            timeDebug.SetParent(gallery.Part("Top"), false);
            timeDebug.anchorMin = timeDebug.anchorMax = timeDebug.pivot = Vector2.one * .5f;
            timeDebug.anchoredPosition = new Vector2(365, 229);
        }
        gallery.UpdateSound();
        _galleryBound = true;
    }

    private string CityName => _activeLevel != null ? _activeLevel.LocalizedName : GalleryView.Town(_cityRun.CityIndex);

    private void RefreshCashAtStake()
    {
        int cash = CashAtStake;
        gallery.Write("Top/Duel/Amount", "$" + cash);
        gallery.Write("Confirm/Loss", GalleryView.Format("burn", cash, CityName));
        gallery.Write("Confirm/Total", GalleryView.Format("will_bank", WorldRun.NetWorth));
        gallery.Write("Confirm/End/Label", GalleryView.Format("lose_exit", cash));
    }

    private void LocalizeDuel()
    {
        gallery.Localize();
        _lastTitle = null;
        if (IsRange)
        {
            LocalizeRange();
            return;
        }
        if (IsTraining)
        {
            gallery.Write("Top/Bell/Text", gallery.Get<Text>("Controls/Draw/Caption").text);
            gallery.Write("Pause/Round", GalleryView.Copy("lesson"));
            gallery.Write("Pause/End/Label", GalleryView.Copy("home"));
            return;
        }

        string city = CityName;
        int round = _cityRun.RoundNumber;
        int left = 5 - round;
        string roundNumber = GalleryView.Format("round", round);
        string title = city + "  ·  " + roundNumber;
        int cash = _cityRun.RunDollars;
        var icon = gallery.Get<Image>("Top/Duel/TownIcon");
        icon.sprite = _activeLevel != null ? _activeLevel.townIcon : null;
        icon.enabled = icon.sprite != null;
        gallery.Write("Top/Duel/Town", city.ToUpperInvariant());
        gallery.Write("Top/Duel/Round", roundNumber);
        RefreshCashAtStake();
        string introName = EncounterName(_activeRound, round);
        gallery.Write("Top/Intro/Text", introName);
        string tip = _targets.Count > 1 ? "any_order" : (_cityRun.CityIndex, round) switch
        {
            (0, 1) => "two_passes",
            (0, 2) => "early_reward",
            _ => "wins_" + (left + 1)
        };
        if (UsingEcho)
        {
            string fire = gallery.Get<Text>("Controls/Fire/Caption").text;
            gallery.Write("Controls/LowerFire/Caption", fire);
            gallery.Write("Controls/UpperFire/Caption", fire);
            if (round == 1)
                tip = YandexGamesSdk.IsMobileDevice ? "echo_touch" : "echo_keys";
        }
        if (_activeRound != null && _activeRound.coverSprite != null)
            tip = "cover_tip";
        gallery.Write("Top/Intro/Hint", GalleryView.Copy(tip));
        gallery.Write("Pause/Round", title);

        if (_outcome != RoundOutcome.Win)
            return;
        if (left == 0)
        {
            bool last = _cityRun.CityIndex == WorldRun.LastCity;
            gallery.Write("Bank/Round", title);
            gallery.Stars("Bank", _cityStars);
            gallery.Write("Bank/Amount", "+$" + cash);
            gallery.Write("Bank/Record", _newCityBest ? GalleryView.Copy("record")
                : GalleryView.Format("best", CityProgress.GetBestDollars(_cityRun.CityIndex)));
            gallery.Picture("Bank/Next/Icon", last ? "icon_trophy" : "icon_next_ivory");
            if (last && !_finalTrophyBound)
            {
                _finalTrophyBound = true;
                gallery.BindIcon("Bank/Next/Icon", () =>
                {
                    WorldMapPreview.RunLeaderboardOnLoad = true;
                    OnPauseExitClicked();
                });
            }
            gallery.Write("Bank/Next/Label", GalleryView.Copy(last ? "totals" : "visit"));
            gallery.Write("Bank/Hint", _cityRun.CityIndex == 5 ? GalleryView.Copy("falcon_won") :
                last ? GalleryView.Copy("complete") :
                GalleryView.Format("up_next", GalleryView.Town(_cityRun.CityIndex + 1)));
            return;
        }

        var next = _activeLevel?.GetRound(round + 1);
        string seconds = _cityRun.LastFactTime.ToString("0.00", CultureInfo.InvariantCulture);
        if (LocalizationTables.IsRussian)
            seconds = seconds.Replace('.', ',');
        gallery.Write("Win/Round", title);
        gallery.Picture("Win/Progress", "progress_724_" + round);
        gallery.Write("Win/Earned", "+$" + _cityRun.LastRoundDollars);
        gallery.Write("Win/Time", LocalizationTables.Format("seconds_short", seconds));
        gallery.Write("Win/Sum", "$" + cash);
        gallery.Write("Win/Hint", GalleryView.Copy("remaining_" + left));
        gallery.Write("Win/Next/Label", GalleryView.Format("next", EncounterName(next, round + 1)));
    }

    private void RefreshDuelView()
    {
        bool confirming = IsPanelShowing(areYouSureAbortPanel);
        bool dialog = confirming || _paused || IsPanelShowing(roundWinPanel) || IsPanelShowing(levelCompletePanel);
        bool show = !dialog && !_lessonComplete;
        if (IsRange)
            RefreshRangeHud(show);
        if (IsTraining)
            ShowLessonCues(show);
        bool canAct = show && !YandexGamesSdk.PlatformPaused;
        bool intro = !IsTraining && !IsRange && _phase == Phase.WaitingToStart;
        if (intro && canAct)
        {
            _introTimeLeft -= Time.deltaTime;
            if (_introTimeLeft <= 0f)
            {
                OnStartClicked();
                intro = false;
            }
        }

        gallery.Show("Shade", dialog);
        gallery.Show("Top", show);
        UpdateEncounterHud(show);
        gallery.Show("Controls", show && (!IsRange || _phase != Phase.Finished));
        gallery.Show("Footer", show);
        gallery.Show("Graduation", _lessonComplete);
        if (_showingGraduation != _lessonComplete)
        {
            _showingGraduation = _lessonComplete;
            if (_lessonComplete)
                gallery.Get<Button>("Graduation/Play").Select();
        }
        if (enemyBodyImage != null)
            enemyBodyImage.enabled = !_lessonComplete && (IsTraining || _phase != Phase.Finished);

        if (!show || _phase == Phase.Finished)
        {
            _heldSides = 0;
            gallery.Show("Ready", false);
            if (_phase == Phase.Finished)
            {
                SetVisible(playerGun, false);
                SetVisible(crossfire != null ? crossfire.gameObject : null, false);
            }
            return;
        }

        bool waiting = _phase == Phase.WaitingForBell;
        bool draw = _phase == Phase.BellShown;
        bool pull = _phase == Phase.Drawn;
        bool miss = _phase == Phase.MissRecovery && !_repullRequested;
        bool aim = _phase == Phase.Aimed || _phase == Phase.AimedAfterMiss || _repullRequested;
        gallery.Show("Top/Lesson", IsTraining);
        gallery.Show("Top/Duel", !IsTraining && !IsRange);
        gallery.Show("Top/Armor", !IsTraining && WorldRun.HasArmorCharge);
        UpdateFalconCharge();
        gallery.Show("Top/Feint", !IsTraining && WorldRun.HasFeint);
        gallery.Get<Button>("Top/Pause").interactable = canAct && !intro;

        bool onTarget = aim && _crossfireWasOverHitbox && (!IsTraining || TrainingFireAvailable);
        if (IsTraining)
        {
            int step = waiting ? 1 : draw ? 2 : _focus == 0 ? 3 : pull ? 4 : 5;
            if (_lessonStep != step)
            {
                gallery.Picture("Top/Lesson/Progress", "lesson_" + step);
                _lessonStep = step;
            }
        }

        bool dodged = !IsTraining && waiting && Time.time < _feintUntil;
        string signal = IsRange ? null : intro ? "Intro" : dodged ? "FeintUsed" : waiting ? "Wait" : draw ? "Bell" :
            miss ? "Miss" : IsTraining && pull && _focus > 0 ? "Repull" :
            IsTraining && !_trainingSilent && pull ? "Pull" :
            IsTraining && !_trainingSilent && aim && !onTarget ? "Aim" : null;
        if (_shownSignal != signal)
        {
            if (_shownSignal != null)
                gallery.Show("Top/" + _shownSignal, false);
            _shownSignal = signal;
            if (signal != null)
                gallery.Show("Top/" + signal, true);
            gallery.Show("Top/Wait/Note", IsTraining);
            gallery.Show("Top/Wait/Hint", IsTraining);
        }
        gallery.Show("Ready", onTarget && !IsRange);
        _drawView.Display(draw ? GalleryState.Active : pull || aim || miss ? GalleryState.Done : GalleryState.Locked,
            canAct && (draw || (waiting && !IsTraining)), IsTraining && draw);
        _cockView.Display(pull || miss ? GalleryState.Active : aim ? GalleryState.Done : GalleryState.Locked,
            canAct && (pull || miss), (IsTraining && pull) || miss);
        _fireView.Display(aim ? GalleryState.Ready : GalleryState.Locked,
            canAct && aim && (!IsTraining || TrainingFireAvailable), false);
        DisplaySides(aim, canAct);

        float pulse = miss ? Mathf.Clamp01((_pulseUntil - Time.time) / .52f) : 0f;
        if (!IsTraining)
            _pullView.localScale = Vector3.one * (1f + Mathf.Sin(pulse * Mathf.PI) * .10f);
    }
}
