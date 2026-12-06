#if !UNITY_SERVER || UNITY_EDITOR
using System.Linq;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using static MenuView;

// Draws every arc and chapter on one scrollable screen.
internal sealed class ComicTimeline : MonoBehaviour
{
    private const float FirstColumn = 360f;
    private const float ColumnStride = 448f;
    private const float CardWidth = 416f;
    private const float RailY = 58f;
    private ScrollRect scroll;
    private GameObject lastSelection;
    private readonly System.Collections.Generic.List<Sprite> covers = new();

    internal static void AddPage(Button template, Transform canvas, Transform main, Button opener)
    {
        Image archive = CreateMenuPanel(canvas, "Comics");
        var timeline = archive.gameObject.AddComponent<ComicTimeline>();
        var catalog = Resources.Load<ComicCatalog>("MenuArt/Comics/ComicCatalog");
        var firstChapter = timeline.Build(template, canvas, catalog);
        BindPanel(template, main, opener, archive, () => firstChapter?.Select());

        var replay = CreateMenuButton(template, archive.transform, "Replay Opening");
        var replayRect = (RectTransform)replay.transform;
        replayRect.anchorMin = replayRect.anchorMax = new Vector2(.5f, 0f);
        replayRect.anchoredPosition = new Vector2(0f, 56f);
        replayRect.sizeDelta = new Vector2(290f, 54f);
        replay.onClick.AddListener(() => MenuIntro.TryPlay(archive.gameObject.scene, () =>
        {
            if (replay != null && replay.isActiveAndEnabled) replay.Select();
        }));
    }

    private Button Build(Button template, Transform canvas, ComicCatalog catalog)
    {
        var arcs = catalog?.arcs?.Where(arc => arc != null && arc.chapters != null &&
            arc.chapters.Any(IsVisible)).ToArray();
        if (arcs == null || arcs.Length == 0)
        {
            var empty = CreateControlsText("No chapters", transform, CrystalText.BodyFont, 28);
            empty.text = "No comics available.";
            empty.rectTransform.sizeDelta = new Vector2(500, 64);
            return null;
        }

        var content = CreateScrollContent();
        var reader = ComicReader.Create(template, canvas, gameObject);
        Button first = null;
        int mostChapters = arcs.Max(arc => arc.chapters.Count(IsVisible));
        float cardHeight = mostChapters == 1 ? 306f : mostChapters == 2 ? 232f : 164f;
        float rowStride = cardHeight + 20f;
        float cardBottom = RailY + (mostChapters == 1 ? 85f : 32f);
        float lastColumn = FirstColumn + (arcs.Length - 1) * ColumnStride;
        const float railStart = 145f;
        float railEnd = Mathf.Max(railStart + 1190f, lastColumn + CardWidth / 2 + 54);
        Image rail = CreateImage("Comic timeline", content, null);
        rail.color = CrystalText.Accent;
        Place(rail.rectTransform, railStart, RailY, railEnd - railStart, 4);
        rail.rectTransform.pivot = new Vector2(0, .5f);
        for (int column = 0; column < arcs.Length; column++)
        {
            ComicArc arc = arcs[column];
            float x = FirstColumn + column * ColumnStride;
            int chapterCount = arc.chapters.Count(IsVisible);
            bool hasTitle = !string.IsNullOrWhiteSpace(arc.title);
            Image marker = CreateImage("Arc marker", content, null);
            marker.color = CrystalText.Accent;
            Place(marker.rectTransform, x, RailY, 17, 17);
            marker.rectTransform.pivot = new Vector2(.5f, .5f);
            marker.rectTransform.localRotation = Quaternion.Euler(0, 0, 45);

            bool titleOnCard = chapterCount == 1 && CardTitle(arc.chapters.First(IsVisible)) == arc.title;
            if (hasTitle && !titleOnCard)
            {
                var heading = CreateControlsText("Arc title", content, CrystalText.BodyFont, 25);
                heading.supportRichText = false;
                heading.text = arc.title;
                heading.resizeTextForBestFit = true;
                heading.resizeTextMinSize = 16;
                heading.resizeTextMaxSize = 25;
                CrystalText.Apply(heading);
                Place(heading.rectTransform, x - CardWidth / 2, 5, CardWidth, 36);
            }

            int row = 0;
            for (int index = 0; index < arc.chapters.Length; index++)
            {
                var chapter = arc.chapters[index];
                if (!IsVisible(chapter)) continue;
                int number = index + 1;
                float y = cardBottom + (chapterCount - 1 - row++) * rowStride;
                var button = AddChapter(template, content, chapter, x, y, cardHeight);
                button.onClick.AddListener(() => reader.Open(arc, chapter, number, button));
                if (first == null) first = button;
            }
        }
        content.sizeDelta = new Vector2(railEnd + 54, cardBottom + mostChapters * rowStride);
        return first;
    }

    private RectTransform CreateScrollContent()
    {
        var viewport = CreateImage("Timeline viewport", transform, null);
        viewport.color = Color.clear;
        viewport.raycastTarget = true;
        viewport.rectTransform.anchorMin = new Vector2(.115f, .5f);
        viewport.rectTransform.anchorMax = new Vector2(.885f, .84f);
        viewport.rectTransform.offsetMin = new Vector2(0, -260);
        viewport.rectTransform.offsetMax = Vector2.zero;
        viewport.gameObject.AddComponent<RectMask2D>();

        var content = (RectTransform)new GameObject("Arcs and chapters", typeof(RectTransform)).transform;
        content.SetParent(viewport.transform, false);
        Place(content, 0, 0, 0, 0);
        scroll = viewport.gameObject.AddComponent<ScrollRect>();
        scroll.viewport = viewport.rectTransform;
        scroll.content = content;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = 48;
        return content;
    }

    private Button AddChapter(Button template, RectTransform content, ComicChapter chapter,
        float x, float y, float height)
    {
        var button = CreateMenuButton(template, content, CardTitle(chapter));
        Place((RectTransform)button.transform, x - CardWidth / 2, y, CardWidth, height);
        Text label = button.GetComponentInChildren<Text>(true);
        label.supportRichText = false;
        label.fontSize = 28;
        label.resizeTextForBestFit = true;
        label.resizeTextMinSize = 14;
        label.resizeTextMaxSize = 28;
        if (chapter.comingSoon)
        {
            Stretch(label.rectTransform);
            label.rectTransform.offsetMin = new Vector2(22, 18);
            label.rectTransform.offsetMax = new Vector2(-22, -18);
            return button;
        }

        label.rectTransform.anchorMin = new Vector2(0, 0);
        label.rectTransform.anchorMax = new Vector2(1, 0);
        bool fullSize = height == 306f;
        label.rectTransform.anchoredPosition = new Vector2(0, fullSize ? 35 : 26);
        label.rectTransform.sizeDelta = new Vector2(-44, fullSize ? 46 : 38);

        Texture2D cover = chapter.thumbnail != null ? chapter.thumbnail : chapter.pages.First(texture => texture != null);
        Sprite sprite = ComicReader.MakeSprite(cover, chapter.thumbnailCrop);
        covers.Add(sprite);
        Image art = CreateImage("Chapter thumbnail", button.transform, sprite);
        art.preserveAspect = true;
        art.rectTransform.anchorMin = new Vector2(0, 0);
        art.rectTransform.anchorMax = new Vector2(1, 1);
        art.rectTransform.offsetMin = new Vector2(21, fullSize ? 77 : 49);
        art.rectTransform.offsetMax = new Vector2(-21, -25);
        return button;
    }

    private void LateUpdate()
    {
        if (scroll == null) return;
        var selected = EventSystem.current?.currentSelectedGameObject;
        if (selected == lastSelection) return;
        lastSelection = selected;
        if (selected == null || !selected.transform.IsChildOf(scroll.content)) return;

        // Controller and keyboard navigation should reveal a newly focused card.
        var bounds = RectTransformUtility.CalculateRelativeRectTransformBounds(scroll.viewport, selected.transform);
        Rect view = scroll.viewport.rect;
        Vector2 shift = new(
            Mathf.Max(0, view.xMin - bounds.min.x) - Mathf.Max(0, bounds.max.x - view.xMax),
            Mathf.Max(0, view.yMin - bounds.min.y) - Mathf.Max(0, bounds.max.y - view.yMax));
        scroll.StopMovement();
        scroll.content.anchoredPosition += shift;
    }

    private void OnDestroy()
    {
        foreach (Sprite cover in covers) Destroy(cover);
    }

    private static bool IsVisible(ComicChapter chapter) =>
        chapter != null && (chapter.comingSoon || chapter.pages?.Any(texture => texture != null) == true);

    private static string CardTitle(ComicChapter chapter) =>
        string.IsNullOrWhiteSpace(chapter.cardTitle) ? ComicReader.ChapterTitle(chapter) : chapter.cardTitle;

    private static void Place(RectTransform rect, float x, float y, float width, float height)
    {
        rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.zero;
        rect.anchoredPosition = new Vector2(x, y);
        rect.sizeDelta = new Vector2(width, height);
    }
}
#endif
