using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

public partial class RoundController
{
    private enum TrainingAllow { None, Draw, Pull, Fire }

    private bool _trainingActive;
    private bool _trainingSilent;
    private bool _trainingFrozen;
    private bool _trainingAwaitingMiddle;
    private bool _lessonComplete;
    private bool _repeatLesson;
    private TrainingAllow _trainingAllowed;
    private const float LessonCueSeconds = 1.5f;
    private Image _lessonShade;
    private Text _litWait;
    private float _lessonWaitStart, _lessonActionStart;

    private void BindGdd12Training()
    {
        if (!TrainingSession.ConsumePending())
        {
            _trainingActive = false;
            return;
        }

        _trainingActive = true;
        _trainingSilent = TrainingSession.SilentModals;

        ApplyTrainingLevelPresentation();
    }

    private bool IsTraining => _trainingActive;
    private bool TrainingPaused => _paused || YandexGamesSdk.PlatformPaused;

    private void ApplyTrainingLevelPresentation()
    {
        LevelDefinition training = FindTrainingLevel();
        if (training == null)
            return;

        _activeLevel = training;
        _activeRound = training.GetRound(1);
        if (_activeRound != null)
        {
            enemyMissChance = 1f;
            _activeShotSprite = null;
            if (_activeRound.enemySprite != null && enemyBodyImage != null)
            {
                enemyBodyImage.sprite = _activeRound.enemySprite;
                enemyBodySprite = _activeRound.enemySprite;
                _enemyIdleSprite = _activeRound.enemySprite;
            }
        }

        if (_activeLevel != null)
            ApplyLevelBackground(_activeLevel.backgroundHorizontal, _activeLevel.backgroundVertical);
        SyncHitMask();
    }

    private static LevelDefinition FindTrainingLevel()
    {
        if (LevelSystem.Instance != null)
        {
            for (int i = 0; i < LevelSystem.Instance.LevelCount; i++)
            {
                LevelDefinition level = LevelSystem.Instance.GetLevel(i);
                if (level != null && level.cityId == "training")
                    return level;
            }
        }

        var all = FindObjectsByType<LevelDefinition>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < all.Length; i++)
        {
            if (all[i] != null && all[i].cityId == "training")
                return all[i];
        }

        return null;
    }

    private void EnterTrainingInsteadOfRoundStart()
    {
        StartCoroutine(TrainingSequenceRoutine());
    }

    private IEnumerator TrainingSequenceRoutine()
    {
        while (true)
        {
            _lessonComplete = _repeatLesson = false;
            yield return PlayTrainingAttempt();
            while (TrainingPaused)
                yield return null;
            _lessonComplete = true;
            TrainingSession.IsFirstLaunch = false;
            while (!_repeatLesson)
                yield return null;
            _trainingSilent = true;
        }
    }

    private void StartFirstDuel()
    {
        if (!_lessonComplete || TrainingPaused)
            return;
        TrainingSession.MarkCompletedAndExit();
        MainMenuController.StartNewRun();
    }

    private IEnumerator PlayTrainingAttempt()
    {
        _phase = Phase.WaitingForBell;
        _bellFired = false;
        _trainingAllowed = TrainingAllow.None;
        _trainingFrozen = false;
        _trainingAwaitingMiddle = false;
        StopBellRoutine();
        StopCrossfireRoutine();
        StopEnemyRoutine();
        BeginEncounter();
        StopGunFxRoutine();
        SetVisible(playerGun, false);
        SetVisible(crossfire != null ? crossfire.gameObject : null, false);
        HideGunFlash();
        ResetTargetTiming();
        SetAimDim(false);
        ResetCrossfireToStart();
        SetBellState(fired: false);
        RestoreEnemyIdleArt();
        ResetGunPose();
        if (_gunAim != null)
        {
            _gunAim.Unfreeze();
            _gunAim.SetAiming(false);
        }

        RefreshTrainingActions();
        RefreshMenuButtonInteractable();
        WarmUpAudio();
        NoteLevelStartTime();
        _lessonWaitStart = Time.time;
        // The highlight and the bell use the same clock, including user and SDK pauses.
        while (Time.time - _lessonWaitStart < 2f * LessonCueSeconds || TrainingPaused)
            yield return null;

        _bellFired = true;
        _phase = Phase.BellShown;
        MarkDuelTimer();
        NoteBellTime();
        LogLevelStartToBell();
        PlaySfx(sfxBell);
        SetBellState(fired: true);
        PlatformGameplay.Start();

        _trainingAllowed = TrainingAllow.Draw;
        _lessonActionStart = Time.time;
        while (_phase == Phase.BellShown)
            yield return null;

        // The lesson has one bell and one Draw. Each opponent gets a separate
        // guided Pull / Fire cycle. No campaign rewards or enemy timers run here.
        while (_focus < _targets.Count)
        {
            yield return TrainingShot();
            float elapsed = 0f;
            while (elapsed < RewardDuration || TrainingPaused)
            {
                if (!TrainingPaused)
                    elapsed += Time.unscaledDeltaTime;
                AnimateImpact(Mathf.Clamp01(elapsed / RewardDuration));
                yield return null;
            }
            if (_focus == _targets.Count - 1)
                break;

            _focus++;
            _shotsUsed = 0;
            FocusOpponent();
            if (_gunAim != null)
                _gunAim.SetAiming(false);
            _phase = Phase.Drawn;
        }
        FinishRound(RoundOutcome.Win);
        yield return TrainingWait(1.5f - RewardDuration);
    }

    private IEnumerator TrainingShot()
    {
        _trainingAllowed = TrainingAllow.Pull;
        _lessonActionStart = Time.time;
        _trainingAwaitingMiddle = true;
        _trainingFrozen = !_trainingSilent && _focus == 0;
        RefreshTrainingActions();
        while (_phase == Phase.Drawn)
            yield return null;

        _trainingAllowed = TrainingAllow.None;
        if (_trainingFrozen)
            yield return TrainingWait(2f);
        _trainingFrozen = false;
        while (_trainingAwaitingMiddle && _phase == Phase.Aimed)
            yield return null;
        if (_phase == Phase.Aimed)
        {
            _trainingAllowed = TrainingAllow.Fire;
            while (_phase == Phase.Aimed)
                yield return null;
        }
        _trainingAllowed = TrainingAllow.None;
    }

    private void HitTrainingTarget()
    {
        _phase = Phase.Impact;
        _trainingAllowed = TrainingAllow.None;
        _trainingAwaitingMiddle = false;
        _targets[_focus].Lives = 0;
        _targets[_focus].Struck = true;
        SetCrossfireOnTarget(false);
        SetVisible(crossfire.gameObject, false);
        SetAimDim(false);
    }

    private void ShowLessonCues(bool visible)
    {
        var wait = gallery.Get<Text>("Top/Wait/Text");
        if (_lessonShade == null)
        {
            var shade = new GameObject("BellFocus", typeof(RectTransform), typeof(Image));
            shade.layer = gallery.gameObject.layer;
            _lessonShade = shade.GetComponent<Image>();
            _lessonShade.raycastTarget = false;
            gallery.AttachFullScreen(_lessonShade.rectTransform);
            // Only the lettering stays at full brightness, even on a wide display.
            _litWait = Instantiate(wait, _lessonShade.transform, false);
            _litWait.rectTransform.anchorMin = _litWait.rectTransform.anchorMax = Vector2.one * .5f;
            _litWait.raycastTarget = false;
        }

        float elapsed = Time.time - _lessonWaitStart;
        bool waiting = _phase == Phase.WaitingForBell;
        bool dark = visible && waiting && elapsed < LessonCueSeconds;
        _lessonShade.gameObject.SetActive(dark);
        if (dark)
        {
            float fade = Mathf.SmoothStep(0f, 1f, (LessonCueSeconds - elapsed) / .16f);
            _lessonShade.color = new Color(0f, 0f, 0f, .72f * fade);
            _litWait.text = wait.text;
            _litWait.rectTransform.sizeDelta = wait.rectTransform.rect.size;
            _litWait.rectTransform.position = wait.rectTransform.position;
        }
        float t = Mathf.Clamp01((elapsed - LessonCueSeconds) / LessonCueSeconds);
        wait.rectTransform.localScale = Vector3.one * (waiting ? 1f + .045f * (1f - Mathf.Cos(4f * Mathf.PI * t)) : 1f);
        float pulse = 1f + .055f * (1f - Mathf.Cos(2f * Mathf.PI * (Time.time - _lessonActionStart)));
        gallery.Part("Controls/Draw").localScale = Vector3.one * (_phase == Phase.BellShown ? pulse : 1f);
        _pullView.localScale = Vector3.one * (_focus == 0 && _phase == Phase.Drawn ? pulse : 1f);
    }

    private void NotifyTrainingLeftToMenu()
    {
        if (_trainingActive)
            TrainingSession.MarkCompletedAndExit();
    }

    private IEnumerator TrainingWait(float seconds)
    {
        float elapsed = 0f;
        while (elapsed < seconds || TrainingPaused)
        {
            yield return null;
            if (!TrainingPaused)
                elapsed += Time.unscaledDeltaTime;
        }
    }

    private bool TrainingBlocksAction(TrainingAllow needed)
    {
        if (!IsTraining)
            return false;
        if (needed == TrainingAllow.Fire)
            return !TrainingFireAvailable;
        return _trainingAllowed != needed;
    }

    private bool TrainingFireAvailable => _phase == Phase.Aimed && !TrainingPaused
        && (_trainingAllowed == TrainingAllow.Fire
            || (_trainingAwaitingMiddle && !_trainingFrozen && _crossfireWasOverHitbox));

    private void RefreshTrainingActions()
    {
        bool aimed = _phase == Phase.Aimed;
        var allowed = TrainingPaused ? TrainingAllow.None : _trainingAllowed;
        SetTrainingAction(_drawActions, drawButton, allowed == TrainingAllow.Draw && _phase == Phase.BellShown, _phase == Phase.Drawn || aimed);
        SetTrainingAction(_pullActions, pullButton, allowed == TrainingAllow.Pull && _phase == Phase.Drawn, aimed);
        SetTrainingAction(_fireActions, fireButton, TrainingFireAvailable, pressed: false);
    }

    private void SetTrainingAction(List<TouchActionButton> actions, Button indicator, bool active, bool pressed)
    {
        var state = pressed ? ActionVisualState.Pressed : ActionVisualState.Inactive;
        if (active)
            state = ActionVisualState.Active;
        SetActionState(actions, state);
        SetIndicatorVisual(indicator, state);
    }

    private void OnTrainingReachedMiddle()
    {
        if (!_trainingActive || !_trainingAwaitingMiddle)
            return;
        _trainingAwaitingMiddle = false;
    }
}
