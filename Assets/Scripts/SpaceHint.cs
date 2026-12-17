using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

[RequireComponent(typeof(Button))]
public sealed class SpaceHint : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
{
    private Text hint;
    private Button action;
    private Font overlayFont;

    internal static void Attach(GalleryView gallery, params string[] paths)
    {
        foreach (var path in paths)
            gallery.Part(path).gameObject.AddComponent<SpaceHint>();
    }

    private void Awake() => action = GetComponent<Button>();

    // The map tour covers the actual Play button with a transparent hit area.
    internal void OnOverlay(Font font)
    {
        overlayFont = font;
        enabled = font != null;
    }

    public void OnPointerEnter(PointerEventData data)
    {
        if (!action.IsInteractable() || Application.isMobilePlatform)
            return;
        if (!hint)
        {
            Font font = overlayFont != null ? overlayFont : GetComponentInChildren<Text>(true)?.font;
            if (font == null)
                return;
            hint = new GameObject("Space", typeof(RectTransform), typeof(Text), typeof(Outline)).GetComponent<Text>();
            hint.gameObject.layer = gameObject.layer;
            var rt = hint.rectTransform;
            rt.SetParent(transform, false);
            bool below = overlayFont != null;
            rt.anchorMin = rt.anchorMax = new Vector2(.5f, below ? 0f : 1f);
            rt.sizeDelta = new Vector2(280, 56);
            rt.anchoredPosition = Vector2.up * (below ? -19 : 19);
            hint.font = font;
            hint.alignment = TextAnchor.MiddleCenter;
            hint.fontSize = 34;
            hint.color = new Color32(255, 242, 206, 255);
            hint.raycastTarget = false;
            var outline = hint.GetComponent<Outline>();
            outline.effectColor = new Color32(66, 34, 22, 255);
            outline.effectDistance = new Vector2(3, -3);
        }
        hint.text = "[ " + GalleryView.Copy("space") + " ]";
        hint.enabled = true;
    }

    public void OnPointerExit(PointerEventData data) => Hide();
    private void OnDisable() => Hide();
    private void Hide()
    {
        if (hint)
            hint.enabled = false;
    }
}
