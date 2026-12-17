using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

public partial class RoundController
{
    private Image _cover;
    private List<Rect> _coverSpans;
    private readonly TargetOutline _coverOutline = new();
    private bool _coverInRange, _brokeCover;
    private bool CoverIntact => _cover != null && _cover.gameObject.activeSelf;

    private void PlaceBossGang()
    {
        // The guard's feet are in front of the barrels, below both back rows.
        for (int i = 0; i < _targets.Count; i++)
        {
            var target = _targets[i];
            (float x, float height, float floor) = i switch
            {
                0 => (0f, 558f, -260f),
                1 => (116f, 372f, -288f),
                2 => (-214f, 428f, -226f),
                _ => (298f, 399f, -206f)
            };
            var sprite = target.Definition.enemySprite;
            float aspect = sprite != null ? sprite.rect.width / sprite.rect.height : .65f;
            target.Size = new Vector2(height * aspect, height);
            target.Home = new Vector2(x, floor + height * .5f);
        }
    }

    private void PlaceCover(DuelTarget leader, Sprite sprite)
    {
        var go = new GameObject("Barrels", typeof(RectTransform), typeof(Image));
        go.layer = _enemyLayout.gameObject.layer;
        _cover = go.GetComponent<Image>();
        _cover.raycastTarget = false;
        _cover.sprite = sprite;
        var rt = _cover.rectTransform;
        rt.SetParent(_enemyLayout, false);
        rt.sizeDelta = new Vector2(leader.Size.x * 1.04f, leader.Size.y * .5f);
        rt.anchoredPosition = leader.Home - Vector2.up * (leader.Size.y * .25f);
        var mask = ReadSpritePixels(sprite);
        if (mask != null)
        {
            _coverSpans = ReadSpans(mask, rt.rect);
            _coverOutline.Prepare(rt, sprite, mask, opaqueAlphaThreshold);
            Destroy(mask);
        }
    }

    private bool TouchesCover(Vector3 world)
    {
        var rt = _cover.rectTransform;
        Vector2 point = rt.InverseTransformPoint(world);
        // A ring centred above the rim can still hit the exposed half.
        if (point.y > rt.rect.yMax)
            return false;
        if (_coverSpans == null)
            return rt.rect.Contains(point);
        foreach (var span in _coverSpans)
            if (TouchesSpan(span, point, AreaRadius))
                return true;
        return false;
    }

    private void ClearCover()
    {
        _coverInRange = _brokeCover = false;
        _coverSpans = null;
        _coverOutline.Release();
        if (_cover == null)
            return;
        Destroy(_cover.gameObject);
        _cover = null;
    }
}
