using UnityEngine;
using UnityEngine.UI;

public sealed class MapHelpArrow : MaskableGraphic
{
    [SerializeField, Min(0f)] private float shaftWidth = 6f;
    [SerializeField, Min(0f)] private float headLength = 15f;

    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        Rect bounds = rectTransform.rect;
        float center = bounds.center.x;
        float halfShaft = Mathf.Min(shaftWidth, bounds.width) * 0.5f;
        float neck = Mathf.Max(bounds.yMin, bounds.yMax - headLength);

        mesh.AddVert(new Vector2(center - halfShaft, bounds.yMin), color, Vector2.zero);
        mesh.AddVert(new Vector2(center - halfShaft, neck), color, Vector2.zero);
        mesh.AddVert(new Vector2(center + halfShaft, neck), color, Vector2.zero);
        mesh.AddVert(new Vector2(center + halfShaft, bounds.yMin), color, Vector2.zero);
        mesh.AddTriangle(0, 1, 2);
        mesh.AddTriangle(0, 2, 3);

        mesh.AddVert(new Vector2(bounds.xMin, neck), color, Vector2.zero);
        mesh.AddVert(new Vector2(center, bounds.yMax), color, Vector2.zero);
        mesh.AddVert(new Vector2(bounds.xMax, neck), color, Vector2.zero);
        mesh.AddTriangle(4, 5, 6);
    }
}
