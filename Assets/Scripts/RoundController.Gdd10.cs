using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// GDD 1.0: city run, round config, aim trajectory, $ / stars.
/// </summary>
public partial class RoundController
{
    [SerializeField] private Sprite[] cityResultStars;

    private readonly CityRun _cityRun = new CityRun();
    private AimTrajectory.Path _aimPath;
    private AimTrajectory.DoublePass _sweep;
    private Sprite _sweepPose;
    private bool _aimPathReady;
    private float _aimDistance;
    private float _aimShakeTime;
    private int _aimFocus;
    private Vector2 _aimFrom;
    private float _aimBlend;
    private float _aimBlendDuration;
    private RoundDefinition _activeRound;
    private LevelDefinition _activeLevel;
    private Image _backgroundImage;
    private float _levelStartTime;
    private float _bellTime;
    private float _pullTime;
    private bool _loggedBellToPull;
    private float _hitboxEnterTime;
    private bool _hasHitboxEnter;
    private string _roundBellPull = "";
    private string _roundPullHitbox = "";
    private string _roundTimeToMiddle = "";
    private string _roundHitboxShot = "";
    private string _roundShotResult;
    private readonly List<BalanceRow> _balanceRows = new List<BalanceRow>();
    private ILogHandler _yandexLogHandler;
    private int _restartCity;
    private int _restartRound = 1;
    private int _restartDollars;
    private float _restartBest = float.MaxValue;
    private bool _restartReady;
    private bool _crossfireWasOverHitbox;

    private void BindGdd10()
    {
        EnsureLevelSystemPresent();
        CacheBackground();

        int city = IsRange ? WorldRun.City : PlayerPrefs.GetInt(MainMenuController.SelectedCityPrefsKey, 0);
        city = Mathf.Clamp(city, 0, WorldRun.LastCity);
        if (WorldRun.Current == WorldRun.Stage.Menu && !TrainingSession.Pending)
        {
            // Opening GameScene directly in the editor skips the menu's run setup.
            WorldRun.Begin(city);
            WorldRun.Current = WorldRun.Stage.Duel;
        }
        if (!_cityRun.Active)
            _cityRun.Begin(city);

        ApplyRoundPresentation();
        RefreshRoundStartLabels();
        RefreshHudCounters();
    }

    private static void EnsureLevelSystemPresent()
    {
        if (LevelSystem.Instance != null)
            return;
        var existing = UnityEngine.Object.FindFirstObjectByType<LevelSystem>();
        if (existing != null)
            return;
        // Runtime fallback if scene object missing.
        var go = new GameObject("LevelSystem");
        go.AddComponent<LevelSystem>();
        go.AddComponent<ScoreSystem>();
    }

    private void CacheBackground()
    {
        if (_backgroundImage != null)
            return;
        var go = GameObject.Find("Background");
        if (go != null)
            _backgroundImage = go.GetComponent<Image>();
    }

    private void ApplyRoundPresentation()
    {
        _activeLevel = IsRange ? FindTrainingLevel() : LevelSystem.Instance != null
            ? LevelSystem.Instance.GetLevel(_cityRun.CityIndex)
            : null;
        _activeRound = IsRange ? _rangeTargets[0] : _activeLevel != null ? _activeLevel.GetRound(_cityRun.RoundNumber) : null;

        if (_activeRound != null)
        {
            enemyMissChance = _activeRound.enemyMissChance;
            _activeShotSprite = _activeRound.enemyShotSprite;
            HideShotFlash();
            if (_activeRound.enemySprite != null && enemyBodyImage != null)
            {
                enemyBodyImage.sprite = _activeRound.enemySprite;
                enemyBodySprite = _activeRound.enemySprite;
                _enemyIdleSprite = _activeRound.enemySprite;
            }
        }

        ClearDebugShots();

        if (_activeLevel != null)
            ApplyLevelBackground(_activeLevel.backgroundHorizontal, _activeLevel.backgroundVertical);

        ResetTargetTiming();
        SyncHitMask();
        RefreshHitboxDebug();
    }

    private void ApplyLevelBackground(Sprite horizontal, Sprite vertical)
    {
        CacheBackground();
        OrientationBackground orientation = _backgroundImage != null
            ? _backgroundImage.GetComponent<OrientationBackground>()
            : null;
        if (orientation != null)
        {
            orientation.UseLevelSprites(horizontal, vertical);
            return;
        }

        if (_backgroundImage == null)
            return;

        bool landscape = Screen.width >= Screen.height;
        Sprite bg = landscape ? horizontal : vertical;
        if (bg != null)
            _backgroundImage.sprite = bg;
    }

    private void CaptureRestartSnapshot()
    {
        if (!_cityRun.Active)
            return;

        _restartCity = _cityRun.CityIndex;
        _restartRound = _cityRun.RoundNumber;
        _restartDollars = _cityRun.RunDollars;
        _restartBest = _cityRun.BestFactTime;
        _restartReady = true;
    }

#if UNITY_EDITOR
    // Skip the rest of this city from any duel phase, including the pre-bell intro.
    private void EditorWinCity()
    {
        if (!_cityRun.Active || _activeLevel == null || _activeLevel.rounds == null)
            return;

        if (WorldRun.Current == WorldRun.Stage.Duel)
        {
            // Already defeated enemies are included in CashAtStake. Count each
            // remaining opponent once, regardless of its number of lives.
            int remaining = 0;
            foreach (var target in _targets)
                if (target.Lives > 0)
                    remaining++;
            for (int i = _cityRun.RoundNumber; i < _activeLevel.rounds.Length; i++)
            {
                var round = _activeLevel.rounds[i];
                if (round == null)
                    continue;
                remaining++;
                if (round.companions != null)
                    foreach (var companion in round.companions)
                        if (companion != null)
                            remaining++;
            }

            CommitCityRewards(CashAtStake + remaining * ScoreSystem.MaxBounty(_cityRun.CityIndex));
        }
        else if (!IsPanelShowing(levelCompletePanel))
            return;

        // Follow the same route as the victory panel's Continue button.
        StopAllCoroutines();
        _phase = Phase.Finished;
        _outcome = RoundOutcome.Win;
        OnPauseExitClicked();
    }

    private void EditorRestartRound()
    {
        if (IsPanelShowing(levelCompletePanel))
            return;
        Time.timeScale = 1f;
        AudioListener.pause = false;
        _paused = false;
        GamePauseGate.IsUserPaused = false;

        if (_restartReady)
            _cityRun.Restore(_restartCity, _restartRound, _restartDollars, _restartBest);
        else if (!_cityRun.Active)
        {
            int city = PlayerPrefs.GetInt(MainMenuController.SelectedCityPrefsKey, 0);
            _cityRun.Begin(Mathf.Clamp(city, 0, WorldRun.LastCity));
        }

        if (_enemyMissRoutine != null)
        {
            StopCoroutine(_enemyMissRoutine);
            _enemyMissRoutine = null;
        }

        if (_enemyMissRoot != null)
            _enemyMissRoot.SetActive(false);

        EnterWaitingToStart();
        SetPanelActive(roundStartPanel, false);
        OnStartClicked();
    }
#endif

    private void DebugEvent(string message)
    {
#if UNITY_EDITOR
        if (!_hitboxDebugVisible)
            return;
        Debug.Log(message);
#endif
    }

    private void TimingDebugEvent(string message)
    {
#if UNITY_EDITOR
        if (!_timingDebugEnabled)
            return;
        Debug.Log(message);
#endif
    }

    private void LogRoundOpponent()
    {
        string name = _activeRound != null ? _activeRound.LocalizedEnemyName : "?";
        DebugEvent("Противник: " + name);
    }

    private void LogLevelStartToBell()
    {
        if (_levelStartTime <= 0f || _bellTime <= 0f)
            return;
        float seconds = Mathf.Max(0f, _bellTime - _levelStartTime);
        DebugEvent("Старт → Bell: " + seconds.ToString("0.000", CultureInfo.InvariantCulture) + " с");
    }

    private void LogBellToDraw()
    {
        DebugEvent("Bell → Draw: " + FactTimeFromBell().ToString("0.000", CultureInfo.InvariantCulture) + " с");
    }

    private void LogPlayerReaction(bool hit)
    {
        string outcome = hit ? "попадание" : "промах";
        DebugEvent("Pull → выстрел игрока: "
                  + FactTimeFromPull().ToString("0.000", CultureInfo.InvariantCulture)
                  + " с (" + outcome + ")");
        LogHitboxToShot(hit);
    }

    private void NoteTimingHitboxEntered()
    {
        _hitboxEnterTime = Time.time;
        _hasHitboxEnter = true;
        if (_pullTime <= 0f)
            return;
        float seconds = Mathf.Max(0f, _hitboxEnterTime - _pullTime);
        _roundPullHitbox = FormatSeconds(seconds);
        TimingDebugEvent("Pull → Hitbox: " + _roundPullHitbox + " с");
    }

    private void LogHitboxToShot(bool hit)
    {
        if (!_hasHitboxEnter && hit)
            NoteTimingHitboxEntered();
        _roundHitboxShot = "";
        _roundShotResult = hit ? "hit" : "miss";
        if (_hasHitboxEnter)
        {
            float seconds = Mathf.Max(0f, Time.time - _hitboxEnterTime);
            _roundHitboxShot = FormatSeconds(seconds);
            TimingDebugEvent("Hitbox → shot: " + _roundHitboxShot + " с (" + _roundShotResult + ")");
        }
    }

    private void ResetTargetTiming()
    {
        _loggedBellToPull = false;
        _hasHitboxEnter = false;
        _firstHitboxEnter = null;
        _firstHitboxLeave = null;
        _roundBellPull = "";
        _roundPullHitbox = "";
        _roundTimeToMiddle = "";
        _roundHitboxShot = "";
        _roundShotResult = null;
        SetCrossfireOnTarget(false);
    }

    private void RecordBalanceRound(RoundOutcome outcome)
    {
        if (TimingDebugActive)
            _balanceRows.Add(CreateBalanceRow(_roundShotResult ?? outcome.ToString()));
    }

    private BalanceRow CreateBalanceRow(string result)
    {
        return new BalanceRow
        {
            Round = _cityRun.RoundNumber,
            BellPull = _roundBellPull,
            PullHitbox = _roundPullHitbox,
            HitboxHit = _roundHitboxShot,
            HitboxDuration = _firstHitboxLeave.HasValue && _firstHitboxEnter.HasValue
                ? FormatSeconds(_firstHitboxLeave.Value - _firstHitboxEnter.Value)
                : "",
            TimeToMiddle = _roundTimeToMiddle,
            Result = result
        };
    }

    private static string FormatSeconds(float seconds)
    {
        return seconds.ToString("0.000", CultureInfo.InvariantCulture);
    }

    private bool TimingDebugActive
    {
        get
        {
#if UNITY_EDITOR
            return _timingDebugEnabled;
#else
            return false;
#endif
        }
    }

    private void SetTimingDebug(bool enabled)
    {
        if (enabled)
        {
            _balanceRows.Clear();
            SilenceYandexLogs();
            Debug.Log("Режим балансировки включен");
            return;
        }

        try
        {
            if (_firstHitboxLeave.HasValue && (_phase == Phase.Aimed
                || _phase == Phase.AimedAfterMiss || _phase == Phase.MissRecovery))
                _balanceRows.Add(CreateBalanceRow(_roundShotResult ?? ""));
            WriteBalanceCsv();
        }
        finally
        {
            RestoreYandexLogs();
        }
    }

    private void SilenceYandexLogs()
    {
        if (_yandexLogHandler != null)
            return;
        _yandexLogHandler = Debug.unityLogger.logHandler;
        Debug.unityLogger.logHandler = new YandexLogSilence(_yandexLogHandler);
    }

    private void RestoreYandexLogs()
    {
        if (_yandexLogHandler == null)
            return;
        Debug.unityLogger.logHandler = _yandexLogHandler;
        _yandexLogHandler = null;
    }

    private void WriteBalanceCsv()
    {
        string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Docs", "balance_log"));
        Directory.CreateDirectory(dir);
        string path = Path.Combine(dir, "balance_" + DateTime.Now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture) + ".csv");
        var sb = new StringBuilder();
        sb.AppendLine("round,timetomiddle,bell-pull,pull-hitbox,hitbox-hit,result,hitbox-enter-leave");
        for (int i = 0; i < _balanceRows.Count; i++)
        {
            BalanceRow row = _balanceRows[i];
            sb.Append(row.Round.ToString(CultureInfo.InvariantCulture));
            sb.Append(',');
            sb.Append(row.TimeToMiddle);
            sb.Append(',');
            sb.Append(row.BellPull);
            sb.Append(',');
            sb.Append(row.PullHitbox);
            sb.Append(',');
            sb.Append(row.HitboxHit);
            sb.Append(',');
            sb.Append(row.Result);
            sb.Append(',');
            sb.Append(row.HitboxDuration);
            sb.AppendLine();
        }

        File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
        _balanceRows.Clear();
        Debug.Log("Создан файл: " + path);
    }

    private struct BalanceRow
    {
        public int Round;
        public string BellPull;
        public string PullHitbox;
        public string HitboxHit;
        public string HitboxDuration;
        public string TimeToMiddle;
        public string Result;
    }

    private sealed class YandexLogSilence : ILogHandler
    {
        private readonly ILogHandler _inner;

        public YandexLogSilence(ILogHandler inner)
        {
            _inner = inner;
        }

        public void LogFormat(LogType logType, UnityEngine.Object context, string format, params object[] args)
        {
            string rendered = format;
            if (args != null && args.Length > 0)
            {
                try { rendered = string.Format(format, args); }
                catch (FormatException) { rendered = format; }
            }

            if (IsYandexMessage(rendered))
                return;
            _inner.LogFormat(logType, context, format, args);
        }

        public void LogException(Exception exception, UnityEngine.Object context)
        {
            if (exception != null && IsYandexMessage(exception.Message))
                return;
            _inner.LogException(exception, context);
        }

        private static bool IsYandexMessage(string message)
        {
            if (string.IsNullOrEmpty(message))
                return false;
            return message.IndexOf("Yandex", StringComparison.OrdinalIgnoreCase) >= 0
                   || message.IndexOf("LoadingAPI", StringComparison.OrdinalIgnoreCase) >= 0
                   || message.IndexOf("GameplayAPI", StringComparison.OrdinalIgnoreCase) >= 0;
        }
    }

    private void LogEnemyShot(bool missed)
    {
        string outcome = missed ? "промах" : "попадание";
        DebugEvent("Bell → выстрел противника: "
                  + FactTimeFromBell().ToString("0.000", CultureInfo.InvariantCulture)
                  + " с (" + outcome + ")");
    }

    private float FactTimeFromPull()
    {
        if (_pullTime <= 0f)
            return 0f;
        return Mathf.Max(0f, Time.time - _pullTime);
    }

    private void LogBellToPull()
    {
        string seconds = FormatSeconds(FactTimeFromBell());
        _roundBellPull = seconds;
        DebugEvent("Bell → Pull: " + seconds + " с");
        TimingDebugEvent("Bell → Pull: " + seconds + " с");
    }

    private void LogMiddleCrossed()
    {
        DebugEvent("Прицел над MiddlePoint: "
                  + FactTimeFromBell().ToString("0.000", CultureInfo.InvariantCulture)
                  + " с от Bell");
    }

    private bool CrossedPass(float prev, float next, float mark)
    {
        float loop = _aimPath.TotalLength;
        if (loop < 0.01f)
            return prev < mark && next >= mark;

        if (mark <= prev)
        {
            float laps = Mathf.Floor((prev - mark) / loop) + 1f;
            mark += laps * loop;
        }

        return next >= mark;
    }

    private void RefreshRoundStartLabels()
    {
        if (roundStartPanel == null)
            return;
        string city = _activeLevel != null ? _activeLevel.LocalizedName : LocalizationTables.Get("city_" + LevelSystem.CityBoardId(_cityRun.CityIndex));
        string enemy = _activeRound != null ? _activeRound.LocalizedEnemyName : LocalizationTables.Get("enemy");
        SetChildText(roundStartPanel, "TitleLine/CityName", city);
        SetChildText(roundStartPanel, "CityName", city);
        SetChildText(roundStartPanel, "RoundLabel", _cityRun.RoundNumber + " / 5");
        string numberedEnemy = $"{enemy} ({_cityRun.RoundNumber} / 5)";
        SetChildText(roundStartPanel, "EnemyName", numberedEnemy);
        SetChildText(roundStartPanel, "EnemyLine/EnemyName", numberedEnemy);
        SetChildText(roundStartPanel, "Best/BestValue", "$" + CityProgress.GetBestDollars(_cityRun.CityIndex));
        SetChildText(roundStartPanel, "RunDollars", LocalizationTables.Get("gain_if_leave"));
        SetChildText(roundStartPanel, "RunDollarsValue", "$" + _cityRun.RunDollars);
    }

    private void RefreshHudCounters()
    {
        SetNamedText("RunDollarsHud", "$" + _cityRun.RunDollars);
        SetNamedText("RoundHud", _cityRun.RoundNumber + " / 5");
        // Reuse old counter slots if present.
        SetNamedText("SureScore", "$" + _cityRun.RunDollars);
        SetNamedText("FastestScore", _cityRun.RoundNumber + "/5");
    }

    private void NoteLevelStartTime()
    {
        _levelStartTime = Time.time;
    }

    private void NoteBellTime()
    {
        _bellTime = Time.time;
    }

    private void NotePullTime()
    {
        _pullTime = Time.time;
    }

    private float FactTimeFromBell()
    {
        if (_bellTime <= 0f)
            return 0f;
        return Mathf.Max(0f, Time.time - _bellTime);
    }

    // Scale only the duel clocks. Keep the serialized curves, lesson, bell,
    // interface and final town at their authored timings.
    private float RoundTimeScale
    {
        get
        {
            if (IsTraining || WorldMapPreview.Progression == WorldMapPreview.DifficultyProgression.Original)
                return 1f;
            int step = _cityRun.CityIndex * 5 + _cityRun.RoundNumber - 1;
            return Mathf.Lerp(2f, 1f, step / (5f * WorldRun.LastCity));
        }
    }

    private float RollTimeToMiddle()
    {
        float min = Mathf.Min(timeToMiddleRange.x, timeToMiddleRange.y);
        float max = Mathf.Max(timeToMiddleRange.x, timeToMiddleRange.y);
        if (max <= min)
            return Mathf.Max(0.05f, min);
        return UnityEngine.Random.Range(min, max);
    }

    private float CurrentEnemyReactionTime()
    {
        if (_activeRound != null)
            return _activeRound.EnemyReactionTime * RoundTimeScale;
        return 2.2f * RoundTimeScale;
    }

    private bool ColtUpgraded
    {
        get
        {
            if (IsTraining)
                return false;
            if (Gun == gun)
                return IsRange ? _rangeWornUpgrade : WorldRun.HasItem(WorldRun.Item.BaseUpgrade);
            return Gun == gunslingersColt &&
                (IsRange ? _rangeNewUpgrade : WorldRun.HasItem(WorldRun.Item.NewUpgrade));
        }
    }

    private float CurrentAimRadius()
    {
        GunDefinition activeGun = Gun;
        float scale = ColtUpgraded ? .9f : 1f;
        return Mathf.Max(40f, (activeGun != null ? activeGun.aimRadius : 300f) * scale);
    }

    private void StartGdd10AimLoop()
    {
        StopCrossfireRoutine();
        NotePullTime();
        _hasHitboxEnter = false;
        if (!_loggedBellToPull)
        {
            _loggedBellToPull = true;
            LogBellToPull();
        }

        // Only the first Pull of an encounter creates a path. Subsequent
        // Pulls continue at the distance and shake phase of the last hit.
        if (_aimPathReady)
        {
            ResumeAimAfterHit();
            return;
        }

        float timeToMiddle = RollTimeToMiddle() * RoundTimeScale;
        _roundTimeToMiddle = FormatSeconds(timeToMiddle);
        if (TimingDebugActive)
            TimingDebugEvent("TimeToMiddle: " + _roundTimeToMiddle + " с");
        if (IsTraining)
            _aimPath = AimTrajectory.Build(enemyBody, CurrentAimRadius(), timeToMiddle, waypointSelection);
        else
        {
            _sweep = new AimTrajectory.DoublePass(waypointSelection, timeToMiddle);
            FitSweepToOpponent();
        }
        _aimPathReady = true;
        _aimFocus = _focus;
        _aimBlend = 1f;
        _aimDistance = 0f;
        _aimShakeTime = Time.time;
        RefreshAimDebug();
        if (crossfire != null)
        {
            // Crossfire lives in enemy parent space typically; convert middle-local to crossfire parent.
            Vector3 world = enemyBody != null ? enemyBody.TransformPoint(_aimPath.Start) : (Vector3)_aimPath.Start;
            if (crossfire.parent != null)
                crossfire.position = world;
            else
                crossfire.localPosition = _aimPath.Start;
            NoteCrossfireOverHitbox();
        }

        _crossfireRoutine = StartCoroutine(Gdd10AimLoopRoutine());
    }

    private void FitSweepToOpponent()
    {
        SyncHitMask();
        _sweepPose = _hitMaskSource;
        Vector2 middle = AimTrajectory.MiddlePointLocal(enemyBody);
        Vector2 first = middle - Vector2.up * (enemyBody.rect.height * .18f);
        // Avoid the notch between the two barrels on the first pass.
        // Keep the second pass on the exposed upper silhouette.
        if (_focus == 0 && CoverIntact)
            first = enemyBody.rect.center + new Vector2(0, -enemyBody.rect.height * .105f);
        first = OpaquePassPoint(first);
        middle = OpaquePassPoint(middle);

        // Preserve the elapsed movement time before the return pass, and
        // the phase of the closing arc after it, when the sprite changes.
        var old = _aimPath;
        _aimPath = _sweep.Fit(enemyBody.rect, CurrentAimRadius(), first, middle);
        if (!_aimPathReady)
            return;

        float distance = Mathf.Repeat(_aimDistance, old.TotalLength);
        _aimDistance = distance <= old.LengthToMiddle
            ? distance / old.LengthToMiddle * _aimPath.LengthToMiddle
            : Mathf.Lerp(_aimPath.LengthToMiddle, _aimPath.TotalLength,
                Mathf.InverseLerp(old.LengthToMiddle, old.TotalLength, distance));
        RefreshAimDebug();
    }

    private void ResumeAimAfterHit()
    {
        if (_aimFocus != _focus)
        {
            // The shared enemy transform has moved. Keep the last screen
            // position and blend into the continuing sweep on its new center.
            _aimFocus = _focus;
            _aimFrom = enemyBody.InverseTransformPoint(crossfire.position);
            _aimBlend = 0f;
            if (IsTraining)
            {
                _aimPath.Recenter(AimTrajectory.MiddlePointLocal(enemyBody));
                RefreshAimDebug();
            }
            else
            {
                FitSweepToOpponent();
                // Finish switching targets by the next crossing.
                float next = _aimDistance < _aimPath.LengthToFirst ? _aimPath.LengthToFirst :
                    _aimDistance < _aimPath.LengthToMiddle ? _aimPath.LengthToMiddle :
                    _aimPath.TotalLength + _aimPath.LengthToFirst;
                _aimBlendDuration = Mathf.Min(.28f, (next - _aimDistance) / _aimPath.Speed);
            }
        }
        NoteCrossfireOverHitbox();
        UpdateAimDimHole();
        _crossfireRoutine = StartCoroutine(Gdd10AimLoopRoutine());
    }

    private IEnumerator Gdd10AimLoopRoutine()
    {
        if (!_aimPathReady || crossfire == null)
            yield break;

        while (_phase == Phase.Aimed || _phase == Phase.AimedAfterMiss)
        {
            if (_paused || _trainingFrozen || YandexGamesSdk.PlatformPaused)
            {
                yield return null;
                continue;
            }

            if (_trainingActive && _focus > 0)
            {
                // The guided shot stops at the next middle without looping
                // back through the first shot's starting point.
                _aimBlend = Mathf.Min(1f, _aimBlend + Time.deltaTime / .85f);
                crossfire.position = enemyBody.TransformPoint(Vector2.Lerp(_aimFrom, _aimPath.Middle,
                    Mathf.SmoothStep(0f, 1f, _aimBlend)));
                UpdateAimDimHole();
                NoteCrossfireOverHitbox();
                if (_aimBlend >= 1f)
                {
                    OnTrainingReachedMiddle();
                    break;
                }
                yield return null;
                continue;
            }

            if (!IsTraining && _sweepPose != _hitMaskSource)
                FitSweepToOpponent();

            float prevDistance = _aimDistance;
            _aimDistance += _aimPath.Speed * Time.deltaTime;
            _aimShakeTime += Time.deltaTime / RoundTimeScale;
            bool atMiddle = CrossedPass(prevDistance, _aimDistance, _aimPath.LengthToMiddle);
            if (atMiddle)
            {
                LogMiddleCrossed();
                if (_trainingActive)
                {
                    _aimDistance = _aimPath.LengthToMiddle;
                    Vector2 middleLocal = _aimPath.Middle;
                    Vector3 middleWorld = enemyBody != null
                        ? enemyBody.TransformPoint(middleLocal)
                        : (Vector3)middleLocal;
                    crossfire.position = middleWorld;
                    UpdateAimDimHole();
                    NoteCrossfireOverHitbox();
                    OnTrainingReachedMiddle();
                    while (_phase == Phase.Aimed || _phase == Phase.AimedAfterMiss)
                        yield return null;
                    break;
                }
            }

            // Present the actual opaque point for the crossing frame even
            // when the frame step straddles it. Keep the movement clock running.
            bool atFirst = !IsTraining && CrossedPass(prevDistance, _aimDistance, _aimPath.LengthToFirst);
            Vector2 localOnEnemy = atMiddle ? _aimPath.Middle : atFirst ? _aimPath.First :
                AimTrajectory.SampleAtDistance(_aimPath, _aimDistance);

            // Shake perpendicular to travel.
            float shake = Mathf.Sin(_aimShakeTime * crossfireShakeFrequency * Mathf.PI * 2f)
                          * crossfireShakeIntensity;
            if (!IsTraining)
            {
                float dx = Mathf.Min(Mathf.Abs(localOnEnemy.x - _aimPath.First.x),
                    Mathf.Abs(localOnEnemy.x - _aimPath.Middle.x));
                shake *= Mathf.Clamp01(dx / 110f);
                if (Gun == gunslingersColt && ColtUpgraded)
                    shake *= .25f;
            }
            Vector2 tangent = AimTrajectory.SampleAtDistance(_aimPath, _aimDistance + 4f) - localOnEnemy;
            Vector2 perp = tangent.sqrMagnitude > 0.0001f
                ? new Vector2(-tangent.y, tangent.x).normalized
                : Vector2.right;
            Vector2 shaken = AimTrajectory.ClampToAllowedCircle(_aimPath, localOnEnemy + perp * shake);
            if (_aimBlend < 1f)
            {
                _aimBlend = atFirst || atMiddle ? 1f : Mathf.Min(1f, _aimBlend + Time.deltaTime / _aimBlendDuration);
                shaken = Vector2.Lerp(_aimFrom, shaken, Mathf.SmoothStep(0f, 1f, _aimBlend));
            }

            Vector3 world = enemyBody != null ? enemyBody.TransformPoint(shaken) : (Vector3)shaken;
            crossfire.position = world;
            UpdateAimDimHole();
            NoteCrossfireOverHitbox();
            yield return null;
        }

        _crossfireRoutine = null;
    }


    private void PresentRoundWinGdd10()
    {
        _cityRun.RegisterWin(_winningTime, _encounterDollars);
        _encounterDollars = 0;
        RefreshHudCounters();
        if (_cityRun.IsFinalRound)
        {
            CommitCityClearAndShowLevelComplete();
            return;
        }

        SetPanelActive(roundWinPanel, true);
        gallery.Get<Button>("Win/Next").Select();
        LocalizeDuel();
    }

    private void PresentRoundLoseGdd10()
    {
        WorldRun.Lose(CashAtStake, _outcome == RoundOutcome.FalseStart,
            _lastShooter ?? FocusedOpponent, _backgroundImage != null ? _backgroundImage.sprite : null);
        if (_activeRound != null && _activeRound.gangLeader)
            WorldRun.LostToLeader = _activeRound.enemyId;
        else if (_targets.Count > 1)
            WorldRun.LostToGang = GangId(_cityRun.RoundNumber);
        _cityRun.Clear();
        OnPauseExitClicked();
    }

    private void CommitCityClearAndShowLevelComplete()
    {
        // Commit before showing frame 18. The button below only changes scenes.
        if (!_cityRun.IsFinalRound || WorldRun.Current != WorldRun.Stage.Duel)
            return;
        CommitCityRewards(_cityRun.RunDollars);
        SetPanelActive(roundWinPanel, false);
        SetPanelActive(levelCompletePanel, true);
        gallery.Get<Button>("Bank/Next").Select();
        LocalizeDuel();
    }

    private void CommitCityRewards(int earned)
    {
        int city = _cityRun.CityIndex;
        _cityStars = _activeLevel != null ? _activeLevel.StarsForTotal(earned)
            : (ScoreSystem.Instance != null ? ScoreSystem.Instance.StarsForTotal(earned) : 0);
        _newCityBest = earned > CityProgress.GetBestDollars(city);
        CityProgress.CommitCityClear(city, earned, _cityStars, _cityRun.BestFactTime);
        WorldRun.CompleteCity(earned);
        PlayerPrefs.Save();
        if (HttpLeaderboards.SupportsScoreSubmission && PlayerIdentity.HasNickname)
            HttpLeaderboards.Instance?.FlushPending();
    }

    private string _completionBoard;
    private bool _completionDeliveryFailed;

    private void BindCompletionLeaderboardButton()
    {
        var icon = levelCompletePanel?.transform.Find("RecordedPanel/LeaderboardIcon")?.GetComponent<Image>();
        if (icon == null)
            return;

        var button = icon.GetComponent<Button>();
        if (button == null)
            button = icon.gameObject.AddComponent<Button>();
        button.targetGraphic = icon;
        button.onClick.AddListener(OpenCompletionLeaderboard);
    }

    private void OpenCompletionLeaderboard()
    {
        if (string.IsNullOrEmpty(_completionBoard) || !IsPanelShowing(levelCompletePanel))
            return;

        WorldMapPreview.CityLeaderboardOnLoad = _cityRun.CityIndex;
        OnPauseExitClicked();
    }

    private void ShowCompletionLeaderboard()
    {
        _completionBoard = LevelSystem.CityBoardId(_cityRun.CityIndex);
        _completionDeliveryFailed = false;
        SetChildActive(levelCompletePanel, "RecordedPanel", true);
        RefreshCompletionLeaderboard();
        LeaderboardCache.Refresh(_completionBoard);
    }

    private void OnCompletionBoardChanged(string board)
    {
        if (board == _completionBoard)
            RefreshCompletionLeaderboard();
    }

    private void OnCompletionDeliveryCompleted(string board, bool success)
    {
        if (board != _completionBoard)
            return;

        _completionDeliveryFailed = !success;
        RefreshCompletionLeaderboard();
    }

    private void RefreshCompletionLeaderboard()
    {
        if (string.IsNullOrEmpty(_completionBoard) || !IsPanelShowing(levelCompletePanel))
            return;

        bool hasPage = LeaderboardCache.TryGet(_completionBoard, out var page);
        int rank = hasPage && page.Ok ? page.UserRank : 0;
        SetChildText(levelCompletePanel, "RecordedPanel/Text", rank > 0
            ? LocalizationTables.Format("rank_number", rank)
            : LocalizationTables.Get("rank_missing"));

        if (HttpLeaderboards.SupportsScoreSubmission && !PlayerIdentity.HasNickname)
            return;

        bool pending = HttpLeaderboards.HasPendingRecord(_completionBoard);
        string status = !HttpLeaderboards.SupportsScoreSubmission
            ? LocalizationTables.Get("local_result")
            : pending
            ? (_completionDeliveryFailed
                ? LocalizationTables.Get("submission_retry")
                : LocalizationTables.Get("submitting_score"))
            : (rank > 0 ? LocalizationTables.Get("score_on_leaderboard") : string.Empty);
        SetChildText(levelCompletePanel, "SubmitLine/Nickname", status);
        SetChildActive(levelCompletePanel, "SubmitLine", status.Length > 0);
        SetChildActive(levelCompletePanel, "SubmitLine/Nickname", status.Length > 0);
    }

    private void OnNextRoundGdd10()
    {
        if (_paused || YandexGamesSdk.PlatformPaused || _cityRun.IsFinalRound ||
            roundWinPanel == null || !roundWinPanel.activeInHierarchy)
            return;
        _cityRun.AdvanceRound();
        SetPanelActive(roundWinPanel, false);
        EnterWaitingToStart();
    }

    private void OnRetryCityGdd10()
    {
        if (_paused || YandexGamesSdk.PlatformPaused)
            return;
        int city = PlayerPrefs.GetInt(MainMenuController.SelectedCityPrefsKey, _cityRun.CityIndex);
        _cityRun.Begin(city);
        ApplyRoundPresentation();
        RefreshRoundStartLabels();
        RefreshHudCounters();
        EnterWaitingToStart();
        SetPanelActive(roundLosePanel, false);
        SetPanelActive(levelCompletePanel, false);
        SetPanelActive(roundStartPanel, true);
    }

    private void OnNextCityGdd10()
    {
        int next = _cityRun.CityIndex + 1;
        if (!CityProgress.IsUnlocked(next))
            return;
        PlayerPrefs.SetInt(MainMenuController.SelectedCityPrefsKey, next);
        PlayerPrefs.Save();
        _cityRun.Begin(next);
        ApplyRoundPresentation();
        RefreshRoundStartLabels();
        RefreshHudCounters();
        SetPanelActive(levelCompletePanel, false);
        EnterWaitingToStart();
        SetPanelActive(roundStartPanel, true);
    }
}
