using UnityEngine;
using UnityEngine.UI;

/// <summary>Displays the road painting underneath the fixed route in Menu170.</summary>
public sealed class TrailMapImage : MaskableGraphic
{
    [SerializeField] private Texture2D portrait;
    [SerializeField] private Texture2D landscape;
    [SerializeField] private Texture2D sideCard;
    private bool useSideCard;

    private bool Wide => rectTransform.rect.width > 1081f;
    public override Texture mainTexture => useSideCard ? sideCard : Wide ? landscape : portrait;

    internal void UseSideCard(bool value)
    {
        useSideCard = value;
        SetMaterialDirty();
        SetVerticesDirty();
    }

    protected override void OnRectTransformDimensionsChange()
    {
        base.OnRectTransformDimensionsChange();
        SetMaterialDirty();
    }

    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        Rect screen = rectTransform.rect;
        if (screen.height <= 0f || mainTexture == null)
            return;

        // The road centers in the two PNGs are measured from the top. Keep them
        // under the pins, showing the full sky and foreground above and below.
        Vector2 offset = rectTransform.anchoredPosition;
        if (useSideCard)
        {
            DrawLandscape(mesh, screen, offset);
            return;
        }
        bool wide = Wide;
        float width = wide ? 3500f : 1080f;
        float u0 = .5f + (screen.xMin + offset.x) / width;
        float u1 = .5f + (screen.xMax + offset.x) / width;
        AddRow(screen.yMax, 1f);
        AddRow(384f - offset.y, 1f - (wide ? 342f / 941f : 579f / 1672f));
        AddRow(170f - offset.y, 1f - (wide ? 423f / 941f : 719f / 1672f));
        AddRow(-44f - offset.y, 1f - (wide ? 507f / 941f : 865f / 1672f));
        AddRow(-258f - offset.y, 1f - (wide ? 591f / 941f : 1012f / 1672f));
        AddRow(screen.yMin, 0f);

        void AddRow(float y, float v)
        {
            int i = mesh.currentVertCount;
            mesh.AddVert(new Vector2(screen.xMin, y), color, new Vector2(u0, v));
            mesh.AddVert(new Vector2(screen.xMax, y), color, new Vector2(u1, v));
            if (i < 2)
                return;
            mesh.AddTriangle(i - 2, i - 1, i);
            mesh.AddTriangle(i, i - 1, i + 1);
        }
    }

    // Stretch only the outside scenery. The painted turns and the twelve live
    // buttons share the same 1920 x 1080 safe-area origin, even with a notch.
    private void DrawLandscape(VertexHelper mesh, Rect screen, Vector2 offset)
    {
        for (int row = 0; row < 4; row++)
        {
            float v = row switch { 0 => 0, 1 => .032f, 2 => .84f, _ => 1 };
            float y = row == 0 ? screen.yMin : row == 3 ? screen.yMax : (v - .5f) * 1080 - offset.y;
            for (int col = 0; col < 4; col++)
            {
                float u = col switch { 0 => 0, 1 => .02f, 2 => .8f, _ => 1 };
                float x = col == 0 ? screen.xMin : col == 3 ? screen.xMax : (u - .5f) * 1920 - offset.x;
                int i = mesh.currentVertCount;
                mesh.AddVert(new Vector2(x, y), color, new Vector2(u, v));
                if (row == 0 || col == 0)
                    continue;
                mesh.AddTriangle(i - 5, i - 1, i);
                mesh.AddTriangle(i - 5, i, i - 4);
            }
        }
    }
}
