using UnityEngine;
using UnityEngine.EventSystems;

// Keep click handling on the parent town button. The hint never captures input.
public sealed class BossPosterHover : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
{
    internal RectTransform Hint { get; set; }

    public void OnPointerEnter(PointerEventData data)
    {
        if (Hint == null)
            return;
        Hint.gameObject.SetActive(true);
        PositionHint();
    }

    private void LateUpdate()
    {
        if (Hint != null && Hint.gameObject.activeSelf)
            PositionHint();
    }

    // Follow the town's pulse and orientation changes in the map's own space.
    private void PositionHint()
    {
        var poster = (RectTransform)transform;
        Hint.position = poster.TransformPoint(new Vector3(poster.rect.xMax + 10f, 0f, 0f));
    }

    public void OnPointerExit(PointerEventData data) => Hide();
    private void OnDisable() => Hide();

    internal void Hide()
    {
        if (Hint != null)
            Hint.gameObject.SetActive(false);
    }
}
