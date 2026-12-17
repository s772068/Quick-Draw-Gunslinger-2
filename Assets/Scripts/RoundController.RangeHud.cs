using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Events;

public partial class RoundController
{
    private RectTransform _rangeHud, _rangeRefresh, _rangeShop, _rangeContinue;
    private RectTransform _rangeUpgrade, _rangeStatusPlate;
    private Image _rangeIcon;
    private Text _rangeName, _rangeStatus;
    private int _rangeRemaining = -1;
    private bool? _rangeWide;

    private void BindRangeHud()
    {
        _rangeHud = new GameObject("Range", typeof(RectTransform)).GetComponent<RectTransform>();
        _rangeHud.gameObject.layer = gallery.gameObject.layer;
        _rangeHud.SetParent(gallery.transform, false);
        _rangeHud.SetSiblingIndex(gallery.Part("Shade").GetSiblingIndex());
        _rangeHud.anchorMin = Vector2.zero;
        _rangeHud.anchorMax = Vector2.one;
        _rangeHud.sizeDelta = Vector2.zero;

        var plate = RangeImage("Weapon", _rangeHud, gallery.Get<Image>("Top/Wait").sprite, 442, 122);
        plate.type = Image.Type.Sliced;
        FromTop(plate.rectTransform, 0, 108);
        _rangeIcon = RangeImage("Icon", plate.transform, null, 92, 92);
        _rangeIcon.rectTransform.anchoredPosition = new Vector2(-146, 0);
        _rangeIcon.preserveAspect = true;
        _rangeName = RangeText(plate.transform, 262, 88, 42);
        _rangeName.rectTransform.anchoredPosition = new Vector2(49, 0);
        RangeArrow(-1);
        RangeArrow(1);

        var strip = RangeImage("Status", _rangeHud, gallery.Get<Image>("Top/Bounty").sprite, 680, 86);
        strip.type = Image.Type.Sliced;
        _rangeStatusPlate = strip.rectTransform;
        _rangeStatus = RangeText(strip.transform, 594, 62, 38);
        _rangeStatus.color = new Color32(66, 34, 22, 255);

        _rangeShop = RangeAction("Shop", 264, () => LeaveRange(false));
        _rangeRefresh = RangeAction("Refresh", 286, () => ChangeRangeWeapon(0));
        _rangeContinue = RangeAction("Continue", 386, () => LeaveRange(true));
        _rangeUpgrade = RangeAction("Upgrade", 392, ToggleRangeUpgrade);
    }

    private static void FromTop(RectTransform item, float x, float depth)
    {
        item.anchorMin = item.anchorMax = new Vector2(.5f, 1f);
        item.anchoredPosition = new Vector2(x, -depth);
    }

    private static Image RangeImage(string label, Transform parent, Sprite sprite, float width, float height)
    {
        var go = new GameObject(label, typeof(RectTransform), typeof(Image));
        go.layer = parent.gameObject.layer;
        var image = go.GetComponent<Image>();
        image.rectTransform.SetParent(parent, false);
        image.rectTransform.sizeDelta = new Vector2(width, height);
        image.raycastTarget = false;
        image.sprite = sprite;
        return image;
    }

    private Text RangeText(Transform parent, float width, float height, int fontSize)
    {
        var text = Instantiate(gallery.Get<Text>("Pause/Resume/Label"), parent, false);
        text.rectTransform.anchoredPosition = Vector2.zero;
        text.rectTransform.sizeDelta = new Vector2(width, height);
        text.resizeTextMinSize = 23;
        text.resizeTextMaxSize = text.fontSize = fontSize;
        text.raycastTarget = false;
        return text;
    }

    private void RangeArrow(int direction)
    {
        var button = Instantiate(gallery.Get<Button>("Top/Pause"), _rangeHud, false);
        button.name = direction < 0 ? "Previous" : "Next";
        FromTop((RectTransform)button.transform, direction * 296, 108);
        var icon = button.transform.Find("Icon").GetComponent<Image>();
        icon.sprite = gallery.Art("icon_next_ivory");
        icon.rectTransform.sizeDelta = new Vector2(58, 58);
        icon.rectTransform.localScale = new Vector3(direction, 1, 1);
        button.navigation = new Navigation { mode = Navigation.Mode.None };
        button.onClick.AddListener(() => ChangeRangeWeapon(direction));
    }

    private RectTransform RangeAction(string label, int width, UnityAction handler)
    {
        var button = Instantiate(gallery.Get<Button>("Pause/Resume"), _rangeHud, false);
        button.name = label;
        var rect = (RectTransform)button.transform;
        rect.sizeDelta = new Vector2(width, 120);
        button.image.pixelsPerUnitMultiplier = 1.5f;
        button.transform.Find("Icon").gameObject.SetActive(false);
        var text = button.transform.Find("Label").GetComponent<Text>();
        text.rectTransform.anchoredPosition = new Vector2(0, 6);
        text.rectTransform.sizeDelta = new Vector2(width - 48, 65);
        text.resizeTextMinSize = 22;
        text.resizeTextMaxSize = 38;
        button.navigation = new Navigation { mode = Navigation.Mode.None };
        button.onClick.AddListener(handler);
        return rect;
    }

    private void UpdateRangeUpgrade()
    {
        _rangeUpgrade.gameObject.SetActive(RangeColtSelected);
        if (!RangeColtSelected)
            return;

        bool on = ColtUpgraded;
        gallery.Write("Range/Upgrade/Label", GalleryView.Copy(on ? "range_upgrade_on" : "range_upgrade_off"));
        _rangeUpgrade.GetComponent<Image>().color = on ? Color.white : new Color32(175, 181, 190, 255);
    }

    private void LocalizeRange()
    {
        gallery.Write("Pause/Round", GalleryView.Copy("range"));
        gallery.Write("Pause/End/Label", GalleryView.Copy("back_shop"));
        gallery.Write("Range/Shop/Label", GalleryView.Copy("shop"));
        gallery.Write("Range/Refresh/Label", GalleryView.Copy("range_refresh"));
        gallery.Write("Range/Continue/Label", GalleryView.Copy("range_continue"));
        string key = RangeWeapon == WorldRun.Item.NewGun ? "item_2" : "item_" + RangeWeapon;
        _rangeName.text = GalleryView.Copy(key);
        _rangeIcon.sprite = Gun.badge;
        UpdateRangeUpgrade();
        _rangeWide = null;
        _rangeRemaining = -1;
        if (_lowerFire != null)
        {
            string fire = gallery.Get<Text>("Controls/Fire/Caption").text;
            gallery.Write("Controls/LowerFire/Caption", fire);
            gallery.Write("Controls/UpperFire/Caption", fire);
        }
    }

    private void RefreshRangeHud(bool visible)
    {
        _rangeHud.gameObject.SetActive(visible);
        if (!visible)
            return;
        bool wide = gallery.IsLandscape;
        if (_rangeWide != wide)
        {
            _rangeWide = wide;
            FromTop(_rangeShop, wide ? -554 : -355, wide ? 108 : 355);
            FromTop(_rangeRefresh, wide ? -565 : -61, wide ? 254 : 355);
            FromTop(_rangeContinue, wide ? 572 : 294, wide ? 243 : 355);
            // In portrait, share the target counter's row. Keep the sight area clear.
            bool shareRow = !wide && RangeColtSelected;
            FromTop(_rangeStatusPlate, shareRow ? -209f : 0f, 226f);
            _rangeStatusPlate.sizeDelta = new Vector2(shareRow ? 552f : 680f, 86f);
            _rangeStatus.rectTransform.sizeDelta = new Vector2(shareRow ? 466f : 594f, 62f);
            FromTop(_rangeUpgrade, wide ? 572f : 289f, wide ? 108f : 228f);
            _rangeUpgrade.sizeDelta = new Vector2(392f, wide ? 120f : 100f);
        }
        int remaining = 0;
        foreach (var target in _targets)
            if (target.Lives > 0)
                remaining++;
        if (_rangeRemaining == remaining)
            return;
        _rangeRemaining = remaining;
        _rangeStatus.text = remaining == 0 ? GalleryView.Copy("range_clear") :
            GalleryView.Format("range_progress", _targets.Count - remaining);
    }
}
