#if !UNITY_SERVER || UNITY_EDITOR
using UnityEngine;
using UnityEngine.UI;
using static MenuView;

// Shared menu artwork and control styles.
internal static class MenuTheme
{
    internal static readonly Color BackgroundTint = new(.7f, .7f, .7f, 1f);
    private static Sprite background;
    private static Sprite darkButtonTile, lightButtonTile, backPlaque, backPlaqueFocus;

    internal static Sprite LoadArt(string name)
    {
        Texture2D texture = Resources.Load<Texture2D>("MenuArt/" + name);
        if (texture == null) return null;
        texture.filterMode = FilterMode.Point;
        return Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), new Vector2(.5f, .5f));
    }

    internal static void StyleButton(Button button) =>
        StyleControl(button, button.GetComponentInChildren<Text>(true));

    internal static void StyleInput(InputField input) => StyleControl(input, null);

    private static void StyleControl(Selectable control, Text label)
    {
        if (control.targetGraphic is not Image image) return;

        if (!LoadCharacterTiles()) return;

        control.transition = Selectable.Transition.None;
        image.overrideSprite = null;
        image.color = Color.white;
        image.CrossFadeColor(Color.white, 0f, true, true);
        image.canvasRenderer.SetColor(Color.white);
        image.type = Image.Type.Sliced;
        image.pixelsPerUnitMultiplier = 2.5f;
        if (label != null) label.canvasRenderer.SetColor(Color.white);
        if (!control.TryGetComponent(out MenuControlHighlight highlight))
            highlight = control.gameObject.AddComponent<MenuControlHighlight>();
        highlight.Configure(control, image, darkButtonTile, lightButtonTile, label);
    }

    private static bool LoadCharacterTiles()
    {
        if (darkButtonTile == null || lightButtonTile == null)
        {
            Texture2D tiles = Resources.Load<Texture2D>("MenuArt/CharacterTiles");
            if (tiles == null || tiles.width < 374 || tiles.height < 228) return false;
            tiles.filterMode = FilterMode.Point;

            // Keep the Ready Up corners square and stretch the middle to fit each button.
            Vector4 border = new(30f, 30f, 30f, 30f);
            Vector2 pivot = new(.5f, .5f);
            darkButtonTile = Sprite.Create(tiles, new Rect(0, 0, 187, 228), pivot, 100f, 0, SpriteMeshType.FullRect, border);
            lightButtonTile = Sprite.Create(tiles, new Rect(187, 0, 187, 228), pivot, 100f, 0, SpriteMeshType.FullRect, border);
        }
        return true;
    }

    internal static void StyleLightCard(Image image, float opacity)
    {
        if (!LoadCharacterTiles()) return;
        image.sprite = lightButtonTile;
        image.type = Image.Type.Sliced;
        image.pixelsPerUnitMultiplier = 2.5f;
        image.color = new Color(1, 1, 1, Mathf.Clamp01(opacity));
    }

    internal static void StyleBackButton(Button button, bool dock = true)
    {
        if (backPlaque == null) backPlaque = LoadArt("BackPlaque");
        if (backPlaqueFocus == null) backPlaqueFocus = LoadArt("BackPlaqueFocus");
        if (backPlaque == null || backPlaqueFocus == null || button.targetGraphic is not Image image) return;

        var rect = image.rectTransform;
        if (dock)
        {
            rect.anchorMin = rect.anchorMax = Vector2.zero;
            rect.pivot = Vector2.zero;
            rect.anchoredPosition = new Vector2(30, 34);
        }
        rect.sizeDelta = new Vector2(176, 66);
        button.transition = Selectable.Transition.None;
        image.type = Image.Type.Simple;
        image.preserveAspect = true;
        image.overrideSprite = null;
        image.color = Color.white;
        image.CrossFadeColor(Color.white, 0f, true, true);
        image.canvasRenderer.SetColor(Color.white);

        var label = button.GetComponentInChildren<Text>(true);
        if (label != null)
        {
            label.text = "Back";
            label.color = new Color32(235, 237, 233, 255);
            label.fontSize = 25;
            label.alignment = TextAnchor.MiddleCenter;
            Stretch(label.rectTransform);
            label.rectTransform.offsetMin = new Vector2(51, 0);
            label.rectTransform.offsetMax = new Vector2(-16, 4);
        }
        if (!button.TryGetComponent(out MenuControlHighlight highlight))
            highlight = button.gameObject.AddComponent<MenuControlHighlight>();
        highlight.Configure(button, image, backPlaque, backPlaqueFocus, null);
    }

    internal static void StyleTitle(Text label)
    {
        if (label.rectTransform.Find("Crystal title") != null) return;
        string key = label.text.Trim().ToUpperInvariant().Replace(' ', '-');
        Texture2D texture = Resources.Load<Texture2D>("MenuArt/CrystalTitles/" + key);
        if (texture == null)
        {
            CrystalText.Apply(label, display: true);
            return;
        }

        texture.filterMode = FilterMode.Point;
        Sprite sprite = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), new Vector2(.5f, .5f));
        Image art = CreateImage("Crystal title", label.transform, sprite);
        var rect = art.rectTransform;
        rect.anchorMin = new Vector2(0f, .5f);
        rect.anchorMax = new Vector2(1f, .5f);
        rect.anchoredPosition = Vector2.zero;
        rect.sizeDelta = new Vector2(0f, label.fontSize * 1.05f);
        art.preserveAspect = true;
        label.enabled = false;
    }

    internal static void StyleBackground(Image image)
    {
        if (background == null) background = LoadArt("Background");
        if (background == null) return;
        image.sprite = background;
        image.color = BackgroundTint;
        if (image.transform.Find("Backdrop atmosphere") != null) return;
        var atmosphere = new GameObject("Backdrop atmosphere", typeof(RectTransform), typeof(CanvasRenderer));
        atmosphere.transform.SetParent(image.transform, false);
        atmosphere.transform.SetAsFirstSibling();
        Stretch((RectTransform)atmosphere.transform);
        atmosphere.AddComponent<MenuBackdrop>().Configure(image);
    }

}
#endif
