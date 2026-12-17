using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

public partial class RoundController
{
    private const float GroupSpacing = 180f;
    private const float RewardDuration = .44f;
    private readonly List<DuelTarget> _targets = new();
    private readonly List<int> _frontOrder = new();
    private int _focus, _shotsUsed, _encounterDollars, _impactAmount;
    private int CashAtStake => _cityRun.RunDollars + _encounterDollars;
    private float _winningTime, _impactStarted, _enemyPause;
    private Text _rewardLabel;
    private RectTransform _rewardPlate;
    private Image _equipmentBadge;
    private RoundDefinition _lastShooter;
    private bool _landedShot, _paidHit;
    private int _contacts;
    private int _firstContact;
    private int _lastBounty;
    private string _lastTitle;
    private float AreaRadius => !IsTraining && Gun != null ? Gun.areaRadius : 0f;
    private bool CanFireAgain => UsingEcho ? _loadedSides != 0 :
        Gun != null && (Gun.shotsPerPull == 0 || _shotsUsed < Gun.shotsPerPull);
    private RoundDefinition FocusedOpponent => _focus < _targets.Count ? _targets[_focus].Definition : _activeRound;
    private int GangId(int round) => (WorldRun.GangOffset + (_cityRun.CityIndex * 5 + round) * 29) % 64;
    private string EncounterName(RoundDefinition round, int number) =>
        round != null && round.gangLeader ? GalleryView.Copy(round.enemyId + "_gang") :
        round != null && round.companions != null && round.companions.Length > 0
            ? GalleryView.Gang(GangId(number))
            : round?.LocalizedEnemyName ?? LocalizationTables.Get("enemy");

    private sealed class DuelTarget
    {
        public RoundDefinition Definition;
        public Image Standby;
        public Text Health;
        public TargetOutline Outline;
        public bool InRange;
        public int Hits;
        public bool Struck;
        public bool HasFired;
        public Sprite Pose => HasFired && Definition.enemyShotSprite != null
            ? Definition.enemyShotSprite : Definition.enemySprite;
        public Vector2 Home, Size;
        public float NextShot;
        public float Depth = 1f;
        public int ShownLives = -1;
        public int Lives;
        public float FirstTouch = -1;
        public Sprite MaskSprite;
        public List<Rect> OpaqueSpans;

        public void Touch()
        {
            if (FirstTouch < 0)
                FirstTouch = Time.time;
        }

        public int Dollars(int city, float timeScale)
        {
            int cap = ScoreSystem.MaxBounty(city);
            if (FirstTouch < 0)
                return cap;
            float floor = city < 5 ? .65f : .2f;
            float fraction = Mathf.Max(floor, 1f - .22f * (Time.time - FirstTouch) / timeScale);
            return Mathf.RoundToInt(cap * fraction);
        }
    }

    private void BeginEncounter()
    {
        ClearCover();
        _loadedSides = _queuedSides = 0;
        foreach (var old in _targets)
        {
            old.Outline?.Release();
            if (old.Standby != null)
                Destroy(old.Standby.gameObject);
            if (old.Health != null)
                Destroy(old.Health.gameObject);
        }
        _targets.Clear();
        _frontOrder.Clear();
        _contacts = 0;
        enemyBodyImage.color = Color.white;
        enemyBody.localScale = Vector3.one;
        _lastTitle = null;
        _landedShot = false;
        _aimPathReady = false;
        _focus = _shotsUsed = _encounterDollars = 0;
        _rewardPlate.gameObject.SetActive(false);
        _equipmentBadge.gameObject.SetActive(false);
        _feintUntil = 0;
        _lastShooter = null;
        if (_activeRound == null)
            return;

        if (!IsRange && Gun != null && Gun != gun && Gun.badge != null)
        {
            _equipmentBadge.sprite = Gun.badge;
            _equipmentBadge.gameObject.SetActive(true);
        }
        AddTarget(_activeRound);
        if (_activeRound.companions != null)
            foreach (var ally in _activeRound.companions)
                if (ally != null)
                    AddTarget(ally);
        PlaceGroup();
        if (_activeRound.coverSprite != null)
            PlaceCover(_targets[0], _activeRound.coverSprite);
        _lastStageScale = -1;
        ApplyDuelLayout();
        FocusOpponent();
    }

    private void AddTarget(RoundDefinition definition)
    {
        var target = new DuelTarget { Definition = definition, Lives = IsTraining ? 1 : Mathf.Max(1, definition.lives) };
        if (_targets.Count > 0)
        {
            var image = new GameObject(definition.name, typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            image.rectTransform.SetParent(_enemyLayout, false);
            image.gameObject.layer = _enemyLayout.gameObject.layer;
            image.raycastTarget = false;
            image.color = IsTraining ? new Color(.73f, .73f, .73f, 1f) : Color.white;
            image.sprite = definition.enemySprite;
            target.Standby = image;
            if (!IsTraining)
                target.Outline = new TargetOutline();
        }
        if (IsRange || target.Lives > 1)
        {
            // The foreground hand can cover the feet of the rightmost opponent.
            // Place lives just above that layer, in the same units as the bodies.
            var label = Instantiate(_rewardLabel, _crossfireLayout, false);
            label.rectTransform.anchorMin = label.rectTransform.anchorMax = _crossfireLayout.pivot;
            label.rectTransform.SetAsFirstSibling();
            label.name = "Lives";
            label.rectTransform.sizeDelta = new Vector2(306, 66);
            label.color = new Color32(255, 242, 206, 255);
            var border = label.gameObject.AddComponent<Outline>();
            border.effectColor = new Color32(66, 34, 22, 255);
            border.effectDistance = new Vector2(3, -3);
            target.Health = label;
        }
        _targets.Add(target);
    }

    private void PlaceGroup()
    {
        if (IsRange)
        {
            PlaceRangeTargets();
            return;
        }
        if (_activeRound.gangLeader && _targets.Count == 4)
        {
            PlaceBossGang();
            return;
        }
        // Keep both centres inside a single sweep, including the shortest aim radius.
        // Tighter spacing allows both silhouettes to share opaque pixels.
        bool pair = !IsTraining && _targets.Count == 2;
        float spacing = IsTraining ? 0f : pair
            ? Random.Range(108f, Mathf.Min(224f, CurrentAimRadius() * .94f)) : GroupSpacing;
        int near = pair ? Random.Range(0, 2) : -1;
        for (int i = 0; i < _targets.Count; ++i)
        {
            var target = _targets[i];
            var sprite = target.Definition.enemySprite;
            if (pair)
                target.Depth = i == near ? Random.Range(.94f, 1f) : Random.Range(.74f, .9f);
            else if (_targets.Count >= 3 && i % 2 == 1)
                target.Depth = .86f;
            var original = sprite != null && sprite.pixelsPerUnit == 200f
                ? sprite.rect.size * .5f : _enemyLayout.rect.size;
            target.Size = original * target.Depth;
            float x = (i - (_targets.Count - 1) * .5f) * spacing;
            float floor = -_enemyLayout.rect.height * .5f + (1f - target.Depth) * 214f;
            target.Home = new Vector2(x, floor + target.Size.y * .5f);
        }
    }

    private Image TargetBody(int index) => index == _focus ? enemyBodyImage : _targets[index].Standby;

    // The closest feet are drawn last and get first claim on a point hit.
    // Reapply this ordering when the shared focus image changes owners.
    private void StackOpponents()
    {
        _frontOrder.Clear();
        for (int i = _focus; i < _targets.Count; ++i)
            if (_targets[i].Lives > 0 && (!IsTraining || i == _focus))
                _frontOrder.Add(i);
        _frontOrder.Sort((a, b) =>
        {
            var left = _targets[a];
            var right = _targets[b];
            int order = (left.Home.y - left.Size.y * .5f).CompareTo(right.Home.y - right.Size.y * .5f);
            return order != 0 ? order : a.CompareTo(b);
        });
        for (int n = _frontOrder.Count - 1; n >= 0; --n)
        {
            int i = _frontOrder[n];
            TargetBody(i).transform.SetAsLastSibling();
            if (i == 0 && CoverIntact)
                _cover.transform.SetAsLastSibling();
        }
    }

    private void FocusOpponent()
    {
        for (int i = 0; i < _targets.Count; i++)
        {
            var target = _targets[i];
            bool current = i == _focus;
            if (target.Standby != null)
                target.Standby.enabled = !IsTraining && !current && target.Lives > 0;
            if (target.Health != null)
                target.Health.enabled = target.Lives > 0;
            target.InRange = target.Struck = false;
            if (target.Lives == 0)
                continue;

            var image = TargetBody(i);
            var body = image.rectTransform;
            if (!current)
                image.sprite = target.Pose;
            body.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, target.Size.x);
            body.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, target.Size.y);
            body.anchoredPosition = target.Home;
            body.localScale = Vector3.one;
            if (!current && target.Outline != null)
                PrepareArea(target, target.Standby, false);
        }

        _contacts = 0;
        StackOpponents();
        enemyBodyImage.color = Color.white;
        var active = FocusedOpponent;
        _activeShotSprite = active.enemyShotSprite;
        enemyBodySprite = _enemyIdleSprite = active.enemySprite;
        enemyBodyImage.sprite = _targets[_focus].Pose;
        HideShotFlash();
        SetCrossfireOnTarget(false);
        SyncHitMask();
        _activeOutline.Prepare(enemyBody, _hitMaskSource, _hitMask, opaqueAlphaThreshold);
        if (AreaRadius > 0)
            PrepareArea(_targets[_focus], enemyBodyImage, true);
        RefreshHitboxDebug();
        _firstHitboxEnter = _firstHitboxLeave = null;
    }

    private void UpdateEncounterHud(bool show)
    {
        if (_rewardPlate == null || _targets.Count == 0)
            return;
        bool impact = _phase == Phase.Impact && _landedShot;
        bool visible = show && !IsTraining && _phase != Phase.Finished;
        bool showBounty = visible && !IsRange;
        if (_rewardPlate.gameObject.activeSelf != showBounty)
            _rewardPlate.gameObject.SetActive(showBounty);
        foreach (var foe in _targets)
        {
            if (!foe.Health)
                continue;
            foe.Health.enabled = visible && foe.Lives > 0;
            if (foe.Health.enabled && (foe.ShownLives != foe.Lives || (!IsRange && _lastTitle == null)))
            {
                foe.ShownLives = foe.Lives;
                string count = foe.Lives + "/" + foe.Definition.lives;
                foe.Health.text = IsRange ? count : GalleryView.Copy("hp") + " " + count;
            }
        }
        if (!visible)
            return;

        float t = impact ? Mathf.Clamp01((Time.time - _impactStarted) / RewardDuration) : 0;
        if (IsRange)
        {
            if (impact)
                AnimateImpact(t);
            return;
        }
        float zoom = Mathf.SmoothStep(0, 1, t);
        _rewardPlate.localScale = Vector3.one * (1f + .5f * zoom);
        _rewardPlate.anchoredPosition = gallery.BountyHome - Vector2.up * (55f * zoom);
        _rewardLabel.color = impact ? new Color32(10, 124, 69, 255) : new Color32(66, 34, 22, 255);
        if (impact)
            AnimateImpact(t);

        if (impact ? _brokeCover && _impactAmount == 0 : _coverInRange && _contacts == 0)
        {
            _lastTitle = null;
            _rewardLabel.text = GalleryView.Copy(impact ? "cover_hit" : "cover");
            return;
        }

        int city = _cityRun.CityIndex;
        var target = _targets[_contacts > 0 ? _firstContact : _focus];
        int dollars = target.Dollars(city, RoundTimeScale);
        string title = GalleryView.Copy("bounty");
        if (impact)
        {
            title = _paidHit ? "+" : string.Empty;
            dollars = _impactAmount;
        }
        else if (_contacts > 1)
        {
            title = GalleryView.Copy("bounty") + " ×" + _contacts;
            dollars = 0;
            foreach (var foe in _targets)
                if (foe.InRange)
                    dollars += foe.Dollars(city, RoundTimeScale);
        }
        if (dollars == _lastBounty && title == _lastTitle)
            return;
        _lastTitle = title;
        _lastBounty = dollars;
        _rewardLabel.text = title + (impact ? "$" : "   $") + dollars;
    }

    private void AnimateImpact(float t)
    {
        for (int i = _focus; i < _targets.Count; i++)
        {
            var target = _targets[i];
            if (!target.Struck)
                continue;
            var body = i == _focus ? enemyBodyImage : target.Standby;
            float kick = Mathf.Sin(t * Mathf.PI);
            float fade = target.Lives == 0 ? Mathf.SmoothStep(0, 1, t) : 0f;
            body.rectTransform.anchoredPosition = target.Home + Vector2.up * (14 * kick - 30 * fade);
            body.rectTransform.localScale = Vector3.one * (1f - .05f * kick - .10f * fade);
            body.color = new Color(1f, 1f - .24f * kick, 1f - .28f * kick, 1f - fade);
        }
    }

    // One snapshot drives the white outlines, reward preview, and damage.
    private bool UpdateContacts(int firingSides = 0)
    {
        int sides = !UsingEcho ? LowerBarrel : firingSides != 0 ? firingSides : _loadedSides;
        var center = firingSides == 0 ? crossfire.position : _echoOrigin;
        _coverInRange = false;
        _onTargetSides = 0;
        _contacts = 0;
        int lowerHits = 0, upperHits = 0;
        foreach (int i in _frontOrder)
        {
            var target = _targets[i];
            bool current = i == _focus;
            target.Hits = 0;
            if (target.Lives > 0)
            {
                for (int side = LowerBarrel; side <= UpperBarrel; side <<= 1)
                {
                    if ((sides & side) == 0)
                        continue;
                    if (AreaRadius <= 0f && (side == LowerBarrel ? lowerHits : upperHits) >= 2)
                        continue;
                    Vector3 point = UsingEcho ? center + SightOffset(side) : center;
                    bool protectedBoss = i == 0 && CoverIntact;
                    if (protectedBoss && TouchesCover(point))
                    {
                        _coverInRange = true;
                        _onTargetSides |= side;
                        continue;
                    }
                    bool hit = current && AreaRadius == 0 && !UsingEcho && !protectedBoss
                        ? IsCrossfireOverOpaqueEnemy() : AreaTouches(target, current, point, protectedBoss);
                    if (!hit)
                        continue;
                    if (side == LowerBarrel)
                        lowerHits++;
                    else
                        upperHits++;
                    target.Hits++;
                    _onTargetSides |= side;
                }
            }
            target.InRange = target.Hits > 0;
            if (!target.InRange)
                continue;
            if (_contacts++ == 0)
                _firstContact = i;
            target.Touch();
        }
        return _contacts > 0 || _coverInRange;
    }

    // One horizontal run per contiguous set of opaque pixels. A circle touching
    // even the corner of a single pixel scores. Transparent gaps stay empty.
    private List<Rect> ReadSpans(Texture2D mask, Rect area)
    {
        var spans = new List<Rect>();
        if (mask == null)
            return spans;
        var pixels = mask.GetPixels32();
        float dx = area.width / mask.width, dy = area.height / mask.height;
        float threshold = opaqueAlphaThreshold * 255f;
        for (int y = 0; y < mask.height; y++)
        {
            int row = y * mask.width;
            int x = 0;
            while (x < mask.width)
            {
                while (x < mask.width && pixels[row + x].a < threshold)
                    x++;
                int start = x;
                while (x < mask.width && pixels[row + x].a >= threshold)
                    x++;
                if (x != start)
                    spans.Add(new Rect(area.xMin + start * dx, area.yMin + y * dy, (x - start) * dx, dy));
            }
        }
        return spans;
    }

    private void PrepareArea(DuelTarget target, Image image, bool active)
    {
        if (image == null || image.sprite == null)
            return;
        if (target.MaskSprite == image.sprite && target.OpaqueSpans != null)
            return;
        if (active)
            SyncHitMask();
        Texture2D mask = active ? _hitMask : ReadSpritePixels(image.sprite);
        target.OpaqueSpans = ReadSpans(mask, image.rectTransform.rect);
        target.MaskSprite = image.sprite;
        if (!active && mask != null)
        {
            target.Outline?.Prepare(image.rectTransform, image.sprite, mask, opaqueAlphaThreshold);
            Destroy(mask);
        }
    }

    // Keep the original crossing heights wherever possible. If a pose has
    // a transparent gap, aim inside the nearest opaque run of the same mask.
    private Vector2 OpaquePassPoint(Vector2 desired)
    {
        if (_hitMask == null)
            return desired;
        Vector2 uv = Rect.PointToNormalized(enemyBody.rect, desired);
        int x = Mathf.Clamp((int)(uv.x * _hitMask.width), 0, _hitMask.width - 1);
        int y = Mathf.Clamp((int)(uv.y * _hitMask.height), 0, _hitMask.height - 1);
        if (_hitMask.GetPixel(x, y).a >= opaqueAlphaThreshold)
            return desired;

        var target = _targets[_focus];
        PrepareArea(target, enemyBodyImage, true);
        float nearest = float.PositiveInfinity;
        Vector2 point = desired;
        foreach (var span in target.OpaqueSpans)
        {
            float inset = Mathf.Min(12f, span.width * .5f);
            var candidate = new Vector2(Mathf.Clamp(desired.x, span.xMin + inset, span.xMax - inset),
                span.center.y);
            float distance = (candidate - desired).sqrMagnitude;
            if (distance >= nearest)
                continue;
            nearest = distance;
            point = candidate;
        }
        return point;
    }

    private bool AreaTouches(DuelTarget target, bool active, Vector3 world, bool protectedBoss)
    {
        var image = active ? enemyBodyImage : target.Standby;
        if (image == null || image.sprite == null)
            return false;
        var rt = image.rectTransform;
        Vector2 point = rt.InverseTransformPoint(world);
        float radius = AreaRadius;
        if (Mathf.Abs(point.x) > rt.rect.width * .5f + radius ||
            Mathf.Abs(point.y) > rt.rect.height * .5f + radius)
            return false;
        PrepareArea(target, image, active);
        foreach (var span in target.OpaqueSpans)
        {
            if (protectedBoss && span.center.y < rt.rect.center.y)
                continue;
            if (TouchesSpan(span, point, radius))
                return true;
        }
        return false;
    }

    private static bool TouchesSpan(Rect span, Vector2 point, float radius)
    {
        if (radius <= 0f)
            return span.Contains(point);
        float dy = Mathf.Clamp(point.y, span.yMin, span.yMax) - point.y;
        float dx = Mathf.Clamp(point.x, span.xMin, span.xMax) - point.x;
        return dx * dx + dy * dy <= radius * radius;
    }

    private void ResolveEncounterHit()
    {
        _winningTime = FactTimeFromBell();
        // All contacts use the same pre-impact cover state, including a paired shot.
        _brokeCover = _coverInRange;
        if (_brokeCover)
        {
            _cover.gameObject.SetActive(false);
            _coverInRange = false;
            PlaySfx(sfxArmorHit);
        }
        _impactAmount = 0;
        int earned = 0;
        foreach (int i in _frontOrder)
        {
            var target = _targets[i];
            target.Struck = target.InRange;
            if (!target.Struck)
                continue;
            int amount = IsRange ? 0 : target.Dollars(_cityRun.CityIndex, RoundTimeScale);
            _impactAmount += amount;
            target.Lives = Mathf.Max(0, target.Lives - target.Hits);
            if (target.Lives == 0)
            {
                if (i == 0 && _cover != null)
                    _cover.gameObject.SetActive(false);
                _encounterDollars += amount;
                earned += amount;
            }
        }
        _paidHit = earned > 0;
        if (IsRange)
            PlaySfx(sfxArmorHit);
        if (_paidHit)
            _impactAmount = earned;
        _contacts = 0;
        if (_paidHit)
        {
            RefreshCashAtStake();
            PlaySfx(sfxEnemyDie);
        }
        _phase = Phase.Impact;
        _landedShot = true;
        _impactStarted = Time.time;
        _repullRequested = false;
        SetCrossfireOnTarget(false);
        SetVisible(crossfire.gameObject, false);
        SetAimDim(false);
        _crossfireRoutine = StartCoroutine(AfterImpact());
    }

    private IEnumerator AfterImpact()
    {
        yield return new WaitForSeconds(RewardDuration + .08f);
        _crossfireRoutine = null;
        _enemyPause += Time.time - _impactStarted;
        _landedShot = false;
        while (_focus < _targets.Count && _targets[_focus].Lives == 0)
            _focus++;
        if (_focus == _targets.Count)
        {
            if (IsRange)
                FinishRangeVolley();
            else
                FinishRound(RoundOutcome.Win);
            yield break;
        }

        // Do not charge the reward animation to a surviving opponent.
        foreach (var target in _targets)
            if (target.Lives > 0 && target.FirstTouch >= 0)
                target.FirstTouch += Time.time - _impactStarted;
        FocusOpponent();
        _phase = Phase.Drawn;
        if (CanFireAgain)
        {
            _phase = Phase.Aimed;
            SetVisible(crossfire.gameObject, true);
            SetAimDim(true);
            ResumeAimAfterHit();
        }
        else
        {
            _shotsUsed = 0;
            if (_gunAim != null)
                _gunAim.SetAiming(false);
            SetActionState(_pullActions, ActionVisualState.Active);
            SetActionState(_fireActions, ActionVisualState.Inactive);
            SetIndicatorVisual(pullButton, ActionVisualState.Active);
            SetIndicatorVisual(fireButton, ActionVisualState.Inactive);
        }
    }

    private IEnumerator ResumeAfterMiss()
    {
        yield return new WaitForSeconds(.14f);
        _phase = Phase.AimedAfterMiss;
        _crossfireRoutine = StartCoroutine(Gdd10AimLoopRoutine());
    }
}
