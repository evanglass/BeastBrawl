using UnityEngine;
using UnityEngine.UI;

internal static class CrystalText
{
    // Keep the Apollo accent and use a cooler purple for results names.
    internal static readonly Color32 WarmWhite = new(244, 232, 211, 255);
    internal static readonly Color32 Accent = new(218, 134, 62, 255);
    internal static readonly Color32 PlayerName = new(167, 128, 220, 255);
    private static readonly Color32 Shadow = new(52, 28, 39, 255);
    private static Font displayFont;
    private static Font bodyFont;

    internal static Font DisplayFont => displayFont != null ? displayFont :
        displayFont = Resources.Load<Font>("MenuArt/FeralCrystal");
    internal static Font BodyFont => bodyFont != null ? bodyFont :
        bodyFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

    internal static void ApplyFont(Text label, bool display = false)
    {
        if (label != null)
            label.font = display ? DisplayFont ?? BodyFont : BodyFont;
    }

    internal static void Apply(Text label, Color32? color = null, bool display = false)
    {
        if (label == null) return;
        ApplyFont(label, display);
        label.color = color ?? Accent;
        var outline = label.GetComponent<Outline>() ?? label.gameObject.AddComponent<Outline>();
        outline.effectColor = Shadow;
        outline.effectDistance = new Vector2(1f, -1f);
    }
}
