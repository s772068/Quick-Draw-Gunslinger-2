using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public partial class RoundController
{
    private const int LowerBarrel = 1, UpperBarrel = 2, BothBarrels = LowerBarrel | UpperBarrel;
    private const float SightSpacing = 66f; // Offset from the shared path, in enemy-local units.
    private bool UsingEcho => !IsTraining && twin != null && Gun == twin;

    private int _loadedSides, _queuedSides, _onTargetSides, _heldSides;
    private Vector3 _echoOrigin;
    private Image _lowerSight, _upperSight, _falconCharge;
    private GalleryAction _lowerFire, _upperFire;

    private void BindExtraControls()
    {
        if (WorldRun.FalconEquipped && !IsTraining)
        {
            var armor = gallery.Get<Image>("Top/Armor");
            _falconCharge = Instantiate(armor, armor.transform.parent, false);
            _falconCharge.name = "FalconCharge";
            _falconCharge.raycastTarget = false;
        }
        if (!UsingEcho && !IsRange)
            return;

        // Clone before binding the ordinary Fire button, so there is only one callback per side.
        _lowerFire = SideButton("LowerFire", LowerBarrel, "F");
        _upperFire = SideButton("UpperFire", UpperBarrel, "G");
        _lowerSight = SideSight("LowerSight");
        _upperSight = SideSight("UpperSight");
        ConfigureSights();
    }

    private void ConfigureSights()
    {
        crossfire.GetComponent<Image>().enabled = !UsingEcho;
        if (crossfire.TryGetComponent<SpriteRenderer>(out var oldReticle))
            oldReticle.enabled = false;
        _lowerSight.enabled = _upperSight.enabled = UsingEcho;
    }

    private GalleryAction SideButton(string name, int side, string letter)
    {
        var button = Instantiate(gallery.Part("Controls/Fire"), gallery.Part("Controls"), false);
        button.name = name;
        string path = "Controls/" + name;
        gallery.Write(path + "/Key/Letter", letter);
        // Two fingers need only overlap. Their releases need not land on the same frame.
        var trigger = button.gameObject.AddComponent<EventTrigger>();
        var down = new EventTrigger.Entry { eventID = EventTriggerType.PointerDown };
        down.callback.AddListener(_ =>
        {
            _heldSides |= side;
            if (_heldSides == BothBarrels && _loadedSides == BothBarrels)
                QueueSide(BothBarrels);
        });
        var up = new EventTrigger.Entry { eventID = EventTriggerType.PointerUp };
        up.callback.AddListener(_ => _heldSides &= ~side);
        trigger.triggers.Add(down);
        trigger.triggers.Add(up);
        var action = new GalleryAction(gallery, path, () => QueueSide(side));
        gallery.Show(path + "/Key", true);
        return action;
    }

    private Image SideSight(string label)
    {
        var go = new GameObject(label, typeof(RectTransform), typeof(Image));
        go.layer = crossfire.gameObject.layer;
        go.transform.SetParent(crossfire, false);
        var sight = go.GetComponent<Image>();
        sight.sprite = gallery.Art("icon_reticle");
        sight.raycastTarget = false;
        return sight;
    }

    private void UpdateFalconCharge()
    {
        if (_falconCharge == null)
            return;
        var armor = gallery.Part("Top/Armor");
        _falconCharge.rectTransform.anchoredPosition = armor.anchoredPosition + Vector2.up * 106f;
        _falconCharge.color = WorldRun.FalconCharged
            ? new Color32(123, 221, 255, 255) : new Color32(160, 160, 160, 85);
        _falconCharge.gameObject.SetActive(WorldRun.FalconEquipped);
    }

    private void LoadSides()
    {
        if (!UsingEcho)
            return;
        _loadedSides = BothBarrels;
        _queuedSides = _onTargetSides = _heldSides = 0;
    }

    private Vector3 SightOffset(int side) =>
        _enemyLayout.TransformVector(Vector3.up * (side == LowerBarrel ? -SightSpacing : SightSpacing));

    private void QueueSide(int side)
    {
        if (_paused || YandexGamesSdk.PlatformPaused || (_loadedSides & side) != side ||
            (_phase != Phase.Aimed && _phase != Phase.AimedAfterMiss))
            return;

        // Collect keyboard and multi-touch releases before the first hit can change focus.
        if (_queuedSides == 0)
            _echoOrigin = crossfire.position;
        _queuedSides |= side;
    }

    private void FlushSides()
    {
        int sides = _queuedSides & _loadedSides;
        _queuedSides = 0;
        if (sides != 0)
        {
            crossfire.position = _echoOrigin;
            FireVolley(sides);
        }
    }

    private void DisplaySides(bool aiming, bool canAct)
    {
        if (_lowerFire == null)
            return;
        bool split = aiming || _phase == Phase.Impact;
        gallery.Show("Controls/Fire", !UsingEcho);
        gallery.Show("Controls/LowerFire", UsingEcho);
        gallery.Show("Controls/UpperFire", UsingEcho && split);
        if (!UsingEcho)
            return;

        // Keep F in the same slot while cocking. G appears directly above it.
        // Both buttons fit below the targets in portrait and beside them in landscape.
        var controls = gallery.Part("Controls");
        float scale = controls.localScale.y;
        float x = gallery.IsLandscape ? 800f / scale : gallery.Part("Controls/Fire").anchoredPosition.x;
        float bottom = gallery.IsLandscape ? 154f : 136f;
        const float diameter = 210f;
        DisplaySide(_lowerSight, _lowerFire, LowerBarrel, "Controls/LowerFire");
        DisplaySide(_upperSight, _upperFire, UpperBarrel, "Controls/UpperFire");

        void DisplaySide(Image sight, GalleryAction button, int side, string path)
        {
            bool loaded = (_loadedSides & side) != 0;
            bool matched = loaded && (_onTargetSides & side) != 0;
            RectTransform control = gallery.Part(path);
            float y = bottom + (side == UpperBarrel ? diameter + 16f : 0f);
            control.localScale = Vector3.one * (diameter / (control.rect.height * scale));
            control.anchoredPosition = new Vector2(x, (y - controls.anchoredPosition.y) / scale);
            button.Display(!split ? GalleryState.Locked : !loaded ? GalleryState.Done :
                matched ? GalleryState.Active : GalleryState.Ready,
                loaded && aiming && canAct, false);

            sight.rectTransform.position = crossfire.position + SightOffset(side);
            sight.rectTransform.sizeDelta = Vector2.one * Mathf.Min(125f, crossfire.rect.width);
            sight.color = !loaded ? new Color(1f, 1f, 1f, .20f) :
                matched ? Color.white : new Color(1f, .85f, .52f, 1f);
        }
    }
}
