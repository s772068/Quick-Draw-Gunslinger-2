using UnityEngine;

public partial class RoundController
{
    private RectTransform _enemyLayout;
    private RectTransform _crossfireLayout;
    private Vector3 _enemyDesignScale;
    private Vector3 _crossfireDesignScale;
    private Vector3 _gunDesignScale;
    private Vector2 _lastStageCenter;
    private Vector2 _lastStageSize;
    private float _lastStageScale;
    private float _lastSafeWidth;
    private float _duelLayoutScale = 1f;
    // Reserve room for the larger sweep even when the practice upgrade is on.
    private float LayoutAimRadius => IsRange && RangeColtSelected ? Gun.aimRadius : CurrentAimRadius();
    private Vector2 MissMessagePosition => gallery.IsLandscape
        ? new Vector2(516f, -300f) : new Vector2(0f, -474f);

    private void CaptureDuelLayout()
    {
        _enemyLayout = enemyBody.parent as RectTransform;
        _crossfireLayout = crossfire.parent as RectTransform;
        _enemyDesignScale = _enemyLayout.localScale;
        _crossfireDesignScale = _crossfireLayout.localScale;
        _gunDesignScale = playerGunRect.localScale;
        ApplyDuelLayout();
    }

    private void ApplyDuelLayout()
    {
        // The layout in 25_Duel uses a 370 x 555 character and a 128 px reticle.
        // Scale the two parent spaces together, keeping all aim samples in enemy-local units.
        var stage = (RectTransform)gallery.transform;
        var center = stage.anchoredPosition;
        var size = stage.rect.size;
        float scale = stage.localScale.x;
        float width = gallery.SafeWidth;
        if (_lastStageCenter == center && _lastStageSize == size &&
            Mathf.Approximately(scale, _lastStageScale) && Mathf.Approximately(width, _lastSafeWidth))
            return;

        _lastStageCenter = center;
        _lastStageSize = size;
        _lastStageScale = scale;
        _lastSafeWidth = width;
        bool wide = gallery.IsLandscape;
        gallery.Part("Ready").anchoredPosition = wide ? new Vector2(0, size.y / 2 - 100)
            : _targets.Count > 1 ? new Vector2(0, 435) : new Vector2(-358.4f, 97.07f);
        if (_enemyMissRect != null && _galleryBound)
        {
            _enemyMissRect.anchoredPosition += MissMessagePosition - _enemyMissHomePos;
            _enemyMissHomePos = MissMessagePosition;
        }

        // Dry Creek's landscape mock frames the church bell beside the signal.
        // The existing AspectRatioFitter continues to cover the viewport.
        if (_backgroundImage != null)
        {
            bool frameBell = wide && !IsTraining && !IsRange && _cityRun.CityIndex == 0;
            var bg = _backgroundImage.rectTransform;
            bg.pivot = frameBell ? new Vector2(0, .82f) : Vector2.one * .5f;
            bg.localScale = frameBell ? Vector3.one * (2058f / 1920f) : Vector3.one;
        }

        // Top is anchored to the upper edge, Fire to the lower edge. Preserve
        // both authored X positions and the gap between the two status icons.
        var armor = gallery.Part("Top/Armor");
        var feint = gallery.Part("Top/Feint");
        var fire = gallery.Part("Controls/Fire");
        Vector3 middle = Vector3.Lerp(stage.TransformPoint(stage.rect.center), fire.position, .5f);
        float y = armor.parent.InverseTransformPoint(middle).y;
        // Echo uses the lower right column for its two triggers.
        if (wide && UsingEcho)
            y += 286f;
        float halfGap = (armor.anchoredPosition.y - feint.anchoredPosition.y) * .5f;
        armor.anchoredPosition = new Vector2(armor.anchoredPosition.x, y + halfGap);
        feint.anchoredPosition = new Vector2(feint.anchoredPosition.x, y - halfGap);

        // Fit the whole sweep from either outside slot. The ordinary reticle stays
        // 128 units wide, while the area ring scales with the opponent silhouettes.
        float outerSlot = 0f;
        float widest = _enemyLayout.rect.width;
        foreach (var target in _targets)
        {
            outerSlot = Mathf.Max(outerSlot, Mathf.Abs(target.Home.x));
            widest = Mathf.Max(widest, target.Size.x);
        }
        float radius = AimTrajectory.SweepRadius(widest, LayoutAimRadius);
        float reach = outerSlot + radius * AimTrajectory.ShakeLimit + AreaRadius;
        float space = width * .5f - 10f - (AreaRadius > 0 ? 0f : 64f);
        float bodyScale = Mathf.Min(555f / 504f, space / reach);
        if (IsRange && wide)
            bodyScale = Mathf.Min(bodyScale, .94f);
        if (_activeRound != null && _activeRound.gangLeader)
            bodyScale = Mathf.Min(bodyScale, .94f);
        _duelLayoutScale = scale * bodyScale;
        _enemyLayout.anchoredPosition = _crossfireLayout.anchoredPosition =
            center + Vector2.up * ((wide ? 15f : 26.5f) * scale);
        _enemyLayout.localScale = _enemyDesignScale * _duelLayoutScale;
        _crossfireLayout.localScale = _crossfireDesignScale * _duelLayoutScale;
        // The circular band of icon_reticle has a radius of 66 px in the 197 px PNG.
        // The four strokes outside that band are only decoration.
        const float band = 66f / 197f;
        crossfire.sizeDelta = Vector2.one * (AreaRadius > 0f ? AreaRadius / band : 128f / bodyScale);
        float typeScale = Mathf.Max(1f, .86f / bodyScale);
        foreach (var target in _targets)
        {
            if (target.Health == null)
                continue;
            var label = target.Health.rectTransform;
            label.localScale = Vector3.one * typeScale;
            // Separate labels even where two bodies overlap. Keep their left-to-right order.
            int column = 0;
            foreach (var other in _targets)
                if (other.Home.x < target.Home.x)
                    column++;
            float lane = IsRange ? RangeSpacing : _targets.Count >= 3 ? 210f : 284f;
            label.sizeDelta = new Vector2((lane - 12f) / typeScale, 66);
            label.anchoredPosition = new Vector2((column - (_targets.Count - 1) * .5f) * lane, LivesY(bodyScale));
        }

        // Align the foreground art with the existing scene rig, retaining its animation offset.
        float handScale = 380f / Mathf.Max(1f, playerGunRect.rect.width);
        Vector3 offset = playerGunRect.localPosition - _gunRestLocalPos;
        // Keep the foreground clear of the center and the action controls.
        if (wide)
            handScale *= .78f;
        playerGunRect.localScale = _gunDesignScale * (handScale * scale);
        _gunRestLocalPos = new Vector3(center.x + (wide ? 403f : 344f) * scale,
            center.y + ((wide ? 64f : 331f) - size.y / 2f) * scale, 0f);
        _gunRestLocalPos.y = HandRestY(_gunRestLocalPos, scale);
        playerGunRect.localPosition = _gunRestLocalPos + offset;
    }

    private float HandRestY(Vector2 rest, float scale)
    {
        if (_targets.Count == 0)
            return rest.y;

        // Bound every sweep and the blends between them once per layout.
        // The hand stays at the same height when focus changes mid-duel.
        float right = float.NegativeInfinity;
        float bottom = float.PositiveInfinity;
        float radius = LayoutAimRadius;
        foreach (var target in _targets)
        {
            var body = new Rect(target.Home - target.Size * .5f, target.Size);
            Vector2 middle = AimTrajectory.MiddlePointLocal(body);
            right = Mathf.Max(right, middle.x);
            bottom = Mathf.Min(bottom, middle.y);
            if (!IsTraining)
                radius = AimTrajectory.SweepRadius(body.width, radius);
        }

        Vector2 origin = _enemyLayout.localPosition;
        Vector2 bodyScale = _enemyLayout.localScale;
        float dx = Mathf.Max(0f, rest.x - (origin.x + right * bodyScale.x));
        float sweep = radius * AimTrajectory.ShakeLimit * Mathf.Max(bodyScale.x, bodyScale.y);
        // Half the diagonal covers the centered sprite at every rotation.
        // Reserve the ordinary reticle's 64-unit radius plus 16 units of air.
        float hand = .5f * Vector2.Scale(playerGunRect.rect.size, playerGunRect.localScale).magnitude;
        float motion = Gun != null ? Mathf.Max(Gun.gunRecoilAmount, Gun.gunShakeAmount) : 28f;
        float distance = sweep + hand + motion + 80f * scale + (UsingEcho ? SightSpacing * bodyScale.y : 0f);
        if (dx >= distance)
            return rest.y;

        float dy = Mathf.Sqrt(distance * distance - dx * dx);
        return Mathf.Min(rest.y, origin.y + bottom * bodyScale.y - dy);
    }

    private float LivesY(float scale)
    {
        float bottom = IsRange ? 0f : -_enemyLayout.rect.height * .5f;
        foreach (var target in _targets)
            bottom = Mathf.Min(bottom, target.Home.y - target.Size.y * .5f);
        return bottom - 34f * Mathf.Max(1f, .86f / scale);
    }
}
