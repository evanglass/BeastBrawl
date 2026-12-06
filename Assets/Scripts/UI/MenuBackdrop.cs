#if !UNITY_SERVER || UNITY_EDITOR
using UnityEngine;
using UnityEngine.UI;

// A soft reveal and rising mist drawn between the backdrop and the menu controls.
internal sealed class MenuBackdrop : MaskableGraphic
{
    private const int Columns = 16;
    private const int Rows = 20;
    private static readonly Color Mist = new(.42f, .55f, .57f);
    private Image backdrop;
    private float openedAt;
    private float nextRefresh;
    private float opacity;

    internal void Configure(Image image)
    {
        backdrop = image;
        raycastTarget = false;
    }

    protected override void OnEnable()
    {
        base.OnEnable();
        Relight();
    }

    internal void Relight()
    {
        openedAt = Time.unscaledTime;
        nextRefresh = 0f;
    }

    private void Update()
    {
        if (backdrop == null) return;
        // The lobby can hide its artwork during countdown or dim it for the reconnect panel.
        float visible = backdrop.color.r == MenuTheme.BackgroundTint.r && backdrop.isActiveAndEnabled
            ? backdrop.color.a : 0f;
        float now = Time.unscaledTime;
        if (visible != opacity || (visible > 0f && now >= nextRefresh))
        {
            opacity = visible;
            nextRefresh = now + 1f / 24f;
            SetVerticesDirty();
        }
    }

    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        if (opacity <= 0f) return;

        Rect rect = GetPixelAdjustedRect();
        float time = Time.unscaledTime;
        float light = Mathf.SmoothStep(0f, 1f, (time - openedAt) / .75f);
        float shade = .24f * (1f - light);
        float rise = time * .065f;
        float lowMist = Mathf.Repeat(rise, 1.75f) - .35f;
        float highMist = Mathf.Repeat(rise + .875f, 1.75f) - .35f;

        var vertex = UIVertex.simpleVert;
        for (int column = 0; column <= Columns; column++)
        {
            float x = (float)column / Columns;
            float drift = .07f * Mathf.Sin(9f * x + .28f * time) + .043f * Mathf.Sin(19f * x - .21f * time);
            float fadeAtEdges = Mathf.Sin(Mathf.PI * x);
            for (int row = 0; row <= Rows; row++)
            {
                float y = (float)row / Rows;
                float fog = .14f * Band(y - lowMist - drift, .16f) +
                            .09f * Band(y - highMist + drift, .20f);
                fog *= light * Mathf.Lerp(.35f, 1f, fadeAtEdges);
                float alpha = shade + fog * (1f - shade);
                float tint = alpha > 0f ? fog / alpha : 0f;
                vertex.color = new Color(Mist.r * tint, Mist.g * tint, Mist.b * tint, alpha * opacity);
                vertex.position = new Vector2(rect.xMin + x * rect.width, rect.yMin + y * rect.height);
                mesh.AddVert(vertex);
            }
        }

        for (int column = 0; column < Columns; column++)
        {
            for (int row = 0; row < Rows; row++)
            {
                int corner = column * (Rows + 1) + row;
                int right = corner + Rows + 1;
                mesh.AddTriangle(corner, corner + 1, right);
                mesh.AddTriangle(right, corner + 1, right + 1);
            }
        }
    }

    private static float Band(float distance, float width) =>
        1f - Mathf.SmoothStep(0f, 1f, Mathf.Abs(distance) / width);
}
#endif
