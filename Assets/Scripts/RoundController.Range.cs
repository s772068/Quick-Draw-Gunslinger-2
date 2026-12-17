using UnityEngine;
using UnityEngine.InputSystem;

public partial class RoundController
{
    [Header("Shooting range")]
    [SerializeField] private Sprite rangeDummy;
    [SerializeField] private Sprite rangeBarrel;

    private const float RangeSpacing = 218f;
    private static readonly WorldRun.Item[] RangeWeapons =
    {
        WorldRun.Item.Worn, WorldRun.Item.Twin, WorldRun.Item.Eagle,
        WorldRun.Item.Storm, WorldRun.Item.NewGun
    };

    private bool IsRange { get; set; }
    private int _rangeIndex, _barrelMask;
    private bool _leavingRange;
    private bool _rangeWornUpgrade, _rangeNewUpgrade;
    private bool RangeColtSelected => RangeWeapon is WorldRun.Item.Worn or WorldRun.Item.NewGun;
    private RoundDefinition[] _rangeTargets;
    private WorldRun.Item RangeWeapon => RangeWeapons[_rangeIndex];

    private void PrepareRange()
    {
        // Keep the five independent targets out of the campaign's level list.
        _rangeTargets = new RoundDefinition[5];
        for (int i = 0; i < _rangeTargets.Length; ++i)
        {
            var slot = new GameObject("PracticeTarget" + i);
            slot.transform.SetParent(transform, false);
            _rangeTargets[i] = slot.AddComponent<RoundDefinition>();
        }
        _rangeTargets[0].companions = new[]
        {
            _rangeTargets[1], _rangeTargets[2], _rangeTargets[3], _rangeTargets[4]
        };

        // Start with the equipped gun, then keep the practice selection local.
        _rangeIndex = Mathf.Max(0, System.Array.IndexOf(RangeWeapons, WorldRun.Equipped));
        _rangeWornUpgrade = WorldRun.HasItem(WorldRun.Item.BaseUpgrade);
        _rangeNewUpgrade = WorldRun.HasItem(WorldRun.Item.NewUpgrade);
        ScatterRangeTargets();
    }

    private void ScatterRangeTargets()
    {
        // Pick two distinct slots without repeating the previous pair.
        int mask;
        do
        {
            int a = Random.Range(0, _rangeTargets.Length);
            int b = Random.Range(0, _rangeTargets.Length - 1);
            if (b >= a)
                ++b;
            mask = (1 << a) | (1 << b);
        } while (mask == _barrelMask);
        _barrelMask = mask;
        for (int i = 0; i < _rangeTargets.Length; ++i)
        {
            bool barrel = (mask & (1 << i)) != 0;
            var target = _rangeTargets[i];
            target.enemyId = barrel ? "range_barrel" : "range_dummy";
            target.enemySprite = barrel ? rangeBarrel : rangeDummy;
            target.lives = barrel ? 1 : Random.Range(1, 4);
        }
    }

    private void PlaceRangeTargets()
    {
        for (int i = 0; i < _targets.Count; ++i)
        {
            var target = _targets[i];
            var sprite = target.Definition.enemySprite;
            float height = sprite == rangeBarrel ? 266f : 400f;
            target.Size = new Vector2(height * sprite.rect.width / sprite.rect.height, height);
            target.Home = new Vector2((i - 2) * RangeSpacing, -207f + height * .5f);
        }
    }

    private void StartRangeVolley()
    {
        _heldSides = _onTargetSides = 0;
        ConfigureSights();
        ApplyGunArt();
        _bellFired = true;
        _phase = Phase.BellShown;
        RefreshMenuButtonInteractable();
    }

    private void FinishRangeVolley()
    {
        // Skip the campaign result, score, leaderboard and interstitial paths.
        _phase = Phase.Finished;
        _gunAim?.SetAiming(false);
        SetVisible(playerGun, false);
        enemyBodyImage.enabled = false;
        PlatformGameplay.Stop();
    }

    private void ToggleRangeUpgrade()
    {
        if (!IsRange || !RangeColtSelected || _paused || _leavingRange || YandexGamesSdk.PlatformPaused)
            return;

        if (RangeWeapon == WorldRun.Item.Worn)
            _rangeWornUpgrade = !_rangeWornUpgrade;
        else
            _rangeNewUpgrade = !_rangeNewUpgrade;

        // Keep the same curve, timing, remaining lives and loaded gun for comparison.
        // A new focus will fit its own path when the hit animation ends.
        if (_aimPathReady && _aimFocus == _focus && _focus < _targets.Count && _targets[_focus].Lives > 0)
            FitSweepToOpponent();
        UpdateRangeUpgrade();
    }

    private void ChangeRangeWeapon(int direction)
    {
        if (_paused || _leavingRange || YandexGamesSdk.PlatformPaused)
            return;
        _rangeIndex = (_rangeIndex + direction + RangeWeapons.Length) % RangeWeapons.Length;
        // Switching guns restores the same layout so the player can compare them.
        // Only the refresh action rolls a new arrangement and new health.
        if (direction == 0)
            ScatterRangeTargets();
        else
        {
            // Pull sounds can differ even when the previous gun was already warmed.
            PreloadAudioClips();
            _audioWarmed = false;
        }
        PlatformGameplay.Stop();
        EnterWaitingToStart();
    }

    private bool RangeKeyboard(Keyboard keyboard)
    {
        if (keyboard.leftArrowKey.wasPressedThisFrame)
            ChangeRangeWeapon(-1);
        else if (keyboard.rightArrowKey.wasPressedThisFrame)
            ChangeRangeWeapon(1);
        else if (keyboard.nKey.wasPressedThisFrame)
            ChangeRangeWeapon(0);
        else
            return _leavingRange;
        return true;
    }

    private void LeaveRange(bool continueRun)
    {
        if (_leavingRange || YandexGamesSdk.PlatformPaused || WorldRun.Current != WorldRun.Stage.Range)
            return;
        _leavingRange = true;
        PlatformGameplay.Stop();
        if (continueRun)
        {
            WorldRun.Current = WorldRun.Stage.Map;
            MainMenuController.StartCity(WorldRun.City, "GameScene");
        }
        else
        {
            WorldRun.Current = WorldRun.Stage.Shop;
            OnPauseExitClicked();
        }
    }
}
