using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;

public partial class RoundController
{
    [SerializeField] private Image gunFlash;

    public event Action CrossfireEnterHitbox;
    public event Action CrossfireLeaveHitbox;

    private readonly TargetOutline _activeOutline = new();
    private Coroutine _gunFlashRoutine;
    private float? _firstHitboxEnter;
    private float? _firstHitboxLeave;

    private void SetCrossfireOnTarget(bool on)
    {
        _crossfireWasOverHitbox = on;
        _coverOutline.Show(on && _coverInRange);
        bool direct = on && (IsTraining || _targets.Count == 0 || (_focus < _targets.Count && _targets[_focus].InRange));
        if (direct)
            _activeOutline.Prepare(enemyBody, _hitMaskSource, _hitMask, opaqueAlphaThreshold);
        _activeOutline.Show(direct);
        foreach (var target in _targets)
            target.Outline?.Show(on && target.InRange && target.Standby.enabled);
    }

    private void ReleaseTargetOutline()
    {
        _coverOutline.Release();
        _activeOutline.Release();
        foreach (var target in _targets)
            target.Outline?.Release();
    }

    // One cached halo for each visible silhouette. All use the same alpha
    // threshold as the shot. Each halo belongs to its own RectTransform.
    private sealed class TargetOutline
    {
        private Image view;
        private Texture2D texture;
        private Sprite art;

        public void Show(bool visible)
        {
            if (view != null && view.enabled != visible)
                view.enabled = visible;
        }

        public void Prepare(RectTransform parent, Sprite silhouette, Texture2D mask, float threshold)
        {
            if (mask == null || silhouette == art)
                return;
            Release();
            if (view == null)
            {
                var go = new GameObject("CrossfireOnTarget", typeof(RectTransform), typeof(Image));
                go.layer = parent.gameObject.layer;
                go.transform.SetParent(parent, false);
                view = go.GetComponent<Image>();
                view.raycastTarget = false;
                view.enabled = false;
            }

            // Build a padded alpha mask at a fixed maximum resolution so the glow
            // is inexpensive to generate and can extend outside the sprite rect.
            const int radius = 6;
            const byte opaque = 255;
            float scale = 256f / Mathf.Max(mask.width, mask.height);
            int bodyWidth = Mathf.Max(1, Mathf.RoundToInt(mask.width * scale));
            int bodyHeight = Mathf.Max(1, Mathf.RoundToInt(mask.height * scale));
            int width = bodyWidth + 2 * radius;
            int height = bodyHeight + 2 * radius;
            var alpha = new byte[width * height];
            for (int y = 0; y < bodyHeight; y++)
            for (int x = 0; x < bodyWidth; x++)
            {
                if (mask.GetPixelBilinear((x + 0.5f) / bodyWidth, (y + 0.5f) / bodyHeight).a >= threshold)
                    alpha[(y + radius) * width + x + radius] = opaque;
            }

            var glow = new byte[alpha.Length];
            var kernel = new byte[(2 * radius + 1) * (2 * radius + 1)];
            int kernelWidth = 2 * radius + 1;
            for (int dy = -radius; dy <= radius; dy++)
            for (int dx = -radius; dx <= radius; dx++)
            {
                float distance = Mathf.Sqrt(dx * dx + dy * dy);
                if (distance <= 0f || distance >= radius)
                    continue;
                float falloff = 1f - Mathf.SmoothStep(0f, 1f, (distance - 1f) / (radius - 1f));
                kernel[(dy + radius) * kernelWidth + dx + radius] = (byte)Mathf.RoundToInt(opaque * falloff);
            }

            for (int y = radius; y < height - radius; y++)
            for (int x = radius; x < width - radius; x++)
            {
                int source = y * width + x;
                if (alpha[source] == 0 || (alpha[source - 1] == opaque && alpha[source + 1] == opaque
                    && alpha[source - width] == opaque && alpha[source + width] == opaque))
                    continue;

                for (int ky = 0; ky < kernelWidth; ky++)
                for (int kx = 0; kx < kernelWidth; kx++)
                {
                    byte opacity = kernel[ky * kernelWidth + kx];
                    int target = source + (ky - radius) * width + kx - radius;
                    if (alpha[target] == 0 && glow[target] < opacity)
                        glow[target] = opacity;
                }
            }

            var pixels = new Color32[glow.Length];
            for (int i = 0; i < pixels.Length; i++)
                pixels[i] = new Color32(opaque, opaque, opaque, glow[i]);
            texture = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            art = silhouette;
            view.sprite = Sprite.Create(texture, new Rect(0, 0, width, height),
                new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
            RectTransform rect = view.rectTransform;
            rect.anchorMin = new Vector2(-radius / (float)bodyWidth, -radius / (float)bodyHeight);
            rect.anchorMax = Vector2.one - rect.anchorMin;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }

        public void Release()
        {
            if (view != null && view.sprite != null)
            {
                UnityEngine.Object.Destroy(view.sprite);
                view.sprite = null;
                view.enabled = false;
            }
            if (texture != null)
                UnityEngine.Object.Destroy(texture);
            texture = null;
            art = null;
        }
    }

    private void ShowGunFlash()
    {
        if (gunFlash == null)
            return;
        HideGunFlash();
        gunFlash.gameObject.SetActive(true);
        _gunFlashRoutine = StartCoroutine(GunFlashRoutine());
    }

    private IEnumerator GunFlashRoutine()
    {
        yield return new WaitForSeconds(0.5f);
        gunFlash.gameObject.SetActive(false);
        _gunFlashRoutine = null;
    }

    private void HideGunFlash()
    {
        if (_gunFlashRoutine != null)
        {
            StopCoroutine(_gunFlashRoutine);
            _gunFlashRoutine = null;
        }
        if (gunFlash != null)
            gunFlash.gameObject.SetActive(false);
    }
}
