#if !UNITY_SERVER || UNITY_EDITOR
using UnityEngine;
using UnityEngine.UI;
using static MenuView;

// Credits and sound attributions share one scrollable page.
internal static class MenuCredits
{
    private static ScrollRect creditsScroll;

    internal static void AddPage(Button template, Transform canvas, Transform main, Button opener)
    {
        Image panel = CreateMenuPanel(canvas, "Credits");
        CreateCredits(panel.transform);
        BindPanel(template, main, opener, panel, () =>
        {
            Canvas.ForceUpdateCanvases();
            creditsScroll.verticalNormalizedPosition = 1f;
        });
    }

    private static void CreateCredits(Transform panel)
    {
        const string team = "<b>Evan Glasscock</b>\nTeam Lead, Programmer, Network Specialist, Technical Artist, Gameplay Director\n\n" +
            "<b>Ethan Stewart</b>\nCreative Director, Story Artist, Sprite Designer, Visual Effects\n\n" +
            "<b>William Dumpert</b>\nBackground and Environment Artist, Combat and Systems Designer\n\n" +
            "<b>Joshua Daratsianakis</b>\nMusic Writer, Sound Engineer, Technical Artist\n\n" +
            "<b>Aeron Ward</b>\nSound Effects Sourcing, Game Ideas, Playtesting";
        TextAsset attributions = Resources.Load<TextAsset>("MenuArt/SoundAttributions");
        GameObject viewport = new GameObject("Credits scroll view", typeof(RectTransform), typeof(Image), typeof(RectMask2D), typeof(ScrollRect));
        viewport.transform.SetParent(panel, false);
        viewport.GetComponent<Image>().color = new Color32(23, 32, 56, 241);
        var viewRect = (RectTransform)viewport.transform;
        viewRect.sizeDelta = new Vector2(1360, 660);
        viewRect.anchoredPosition = new Vector2(0, 6);

        GameObject content = new GameObject("Credits content", typeof(RectTransform),
            typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
        var contentRect = (RectTransform)content.transform;
        contentRect.SetParent(viewport.transform, false);
        contentRect.anchorMin = new Vector2(0, 1);
        contentRect.anchorMax = new Vector2(1, 1);
        contentRect.pivot = new Vector2(.5f, 1);
        contentRect.anchoredPosition = Vector2.zero;
        contentRect.sizeDelta = Vector2.zero;
        var layout = content.GetComponent<VerticalLayoutGroup>();
        layout.padding = new RectOffset(44, 44, 35, 35);
        layout.spacing = 20;
        layout.childControlWidth = layout.childControlHeight = true;
        layout.childForceExpandWidth = true;
        layout.childForceExpandHeight = false;
        content.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        Text credits = CreateCreditsText("Team credits", contentRect, team);
        credits.gameObject.AddComponent<LayoutElement>().minHeight = 620;
        Text heading = CreateCreditsText("Attributions heading", contentRect, "ATTRIBUTIONS");
        heading.fontSize = 36;
        CrystalText.Apply(heading, display: true);
        CreateCreditsText("Sound attributions", contentRect,
            attributions != null ? attributions.text : "Sound attribution information is unavailable.");

        creditsScroll = viewport.GetComponent<ScrollRect>();
        creditsScroll.viewport = viewRect;
        creditsScroll.content = contentRect;
        creditsScroll.horizontal = false;
        creditsScroll.movementType = ScrollRect.MovementType.Clamped;
        creditsScroll.scrollSensitivity = 45;

        Text hint = CreateControlsText("Scroll hint", panel, CrystalText.BodyFont, 25);
        hint.text = "Scroll for attributions";
        hint.rectTransform.sizeDelta = new Vector2(520, 44);
        hint.rectTransform.anchoredPosition = new Vector2(0, -370);
    }

    private static Text CreateCreditsText(string name, Transform parent, string content)
    {
        Text text = CreateControlsText(name, parent, CrystalText.BodyFont, 27);
        text.text = content;
        text.alignment = TextAnchor.UpperLeft;
        text.horizontalOverflow = HorizontalWrapMode.Wrap;
        text.supportRichText = true;
        return text;
    }

    internal static void ScrollCredits(float direction)
    {
        if (creditsScroll == null || !creditsScroll.isActiveAndEnabled || Mathf.Abs(direction) <= .2f)
            return;
        var selection = UnityEngine.EventSystems.EventSystem.current?.currentSelectedGameObject;
        if (selection != null && selection.transform.IsChildOf(creditsScroll.transform.parent))
            creditsScroll.verticalNormalizedPosition = Mathf.Clamp01(
                creditsScroll.verticalNormalizedPosition + direction * Time.unscaledDeltaTime * .65f);
    }

}
#endif
