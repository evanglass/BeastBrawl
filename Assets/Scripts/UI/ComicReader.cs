#if !UNITY_SERVER || UNITY_EDITOR
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using static MenuView;

// One reader serves all chapters and preserves the selected card when closed.
internal sealed class ComicReader : MonoBehaviour
{
    private GameObject timeline;
    private Button chapterCard;
    private Button back;
    private Button previous;
    private Button next;
    private Text heading;
    private Text caption;
    private Text placeholder;
    private Text pageNumber;
    private Image page;
    private Texture2D[] pages;
    private int index;

    internal static ComicReader Create(Button template, Transform canvas, GameObject timeline)
    {
        var panel = CreateMenuPanel(canvas, "Comic reader", showTitle: false);
        var reader = panel.gameObject.AddComponent<ComicReader>();
        reader.timeline = timeline;
        reader.Build(template);
        return reader;
    }

    private void Build(Button template)
    {
        heading = CreateControlsText("Comic title", transform, CrystalText.BodyFont, 64);
        heading.rectTransform.anchoredPosition = new Vector2(0, 430);
        heading.rectTransform.sizeDelta = new Vector2(1380, 98);
        heading.resizeTextForBestFit = true;
        heading.resizeTextMinSize = 26;
        heading.resizeTextMaxSize = 64;
        heading.supportRichText = false;
        CrystalText.Apply(heading, display: true);

        page = CreateImage("Full comic page", transform, null);
        page.preserveAspect = true;
        page.rectTransform.anchorMin = new Vector2(.13f, .13f);
        page.rectTransform.anchorMax = new Vector2(.87f, .84f);
        page.rectTransform.offsetMin = page.rectTransform.offsetMax = Vector2.zero;

        placeholder = CreateControlsText("Coming soon message", transform, CrystalText.BodyFont, 52);
        placeholder.supportRichText = false;
        placeholder.rectTransform.sizeDelta = new Vector2(900, 130);
        CrystalText.Apply(placeholder);

        caption = CreateControlsText("Chapter caption", transform, CrystalText.BodyFont, 25);
        caption.supportRichText = false;
        caption.rectTransform.anchorMin = new Vector2(.23f, 0);
        caption.rectTransform.anchorMax = new Vector2(.77f, 0);
        caption.rectTransform.anchoredPosition = new Vector2(0, 63);
        caption.rectTransform.sizeDelta = new Vector2(0, 42);

        pageNumber = CreateControlsText("Page number", transform, CrystalText.BodyFont, 22);
        pageNumber.rectTransform.anchorMin = pageNumber.rectTransform.anchorMax = new Vector2(.5f, 0);
        pageNumber.rectTransform.anchoredPosition = new Vector2(0, 31);
        pageNumber.rectTransform.sizeDelta = new Vector2(170, 30);

        back = CreateBack(template, transform, Close);
        previous = PageButton(template, "Previous", -312, -1);
        next = PageButton(template, "Next", 312, 1);
    }

    internal void Open(ComicArc arc, ComicChapter chapter, int number, Button opener)
    {
        chapterCard = opener;
        string chapterTitle = ChapterTitle(chapter);
        heading.text = (string.IsNullOrWhiteSpace(arc.title) ? chapterTitle : arc.title).ToUpperInvariant();
        caption.text = $"Chapter {number} - {chapterTitle}";
        CrystalText.Apply(caption, (Color32)chapter.captionColor);
        timeline.SetActive(false);
        transform.SetAsLastSibling();
        gameObject.SetActive(true);
        heading.gameObject.SetActive(!chapter.comingSoon);
        caption.gameObject.SetActive(!chapter.comingSoon);
        page.gameObject.SetActive(!chapter.comingSoon);
        placeholder.gameObject.SetActive(chapter.comingSoon);
        if (chapter.comingSoon)
        {
            placeholder.text = chapterTitle;
            previous.gameObject.SetActive(false);
            next.gameObject.SetActive(false);
            pageNumber.gameObject.SetActive(false);
            back.Select();
            return;
        }
        pages = chapter.pages.Where(texture => texture != null).ToArray();
        ShowPage(0, pages.Length > 1 ? next : back);
    }

    private Button PageButton(Button template, string label, float x, int step)
    {
        Button button = CreateMenuButton(template, transform, label, () =>
        {
            int destination = Mathf.Clamp(index + step, 0, pages.Length - 1);
            ShowPage(destination, step < 0 ? previous : next);
        });
        RectTransform rect = (RectTransform)button.transform;
        rect.anchorMin = rect.anchorMax = new Vector2(.5f, 0);
        rect.anchoredPosition = new Vector2(x, 55);
        rect.sizeDelta = new Vector2(155, 48);
        return button;
    }

    private void ShowPage(int destination, Button focus)
    {
        index = destination;
        ReleasePage();
        page.sprite = MakeSprite(pages[index]);
        bool multiple = pages.Length > 1;
        previous.gameObject.SetActive(multiple);
        next.gameObject.SetActive(multiple);
        pageNumber.gameObject.SetActive(multiple);
        previous.interactable = index > 0;
        next.interactable = index < pages.Length - 1;
        pageNumber.text = $"{index + 1} / {pages.Length}";
        if (!focus.IsInteractable()) focus = previous.IsInteractable() ? previous : next;
        focus.Select();
    }

    private void Close()
    {
        ReleasePage();
        gameObject.SetActive(false);
        timeline.SetActive(true);
        chapterCard.Select();
    }

    private void ReleasePage()
    {
        if (page == null || page.sprite == null) return;
        Destroy(page.sprite);
        page.sprite = null;
    }

    private void OnDestroy() => ReleasePage();

    internal static string ChapterTitle(ComicChapter chapter) =>
        string.IsNullOrWhiteSpace(chapter.title) ? "Untitled chapter" : chapter.title;

    internal static Sprite MakeSprite(Texture2D texture, Rect crop = default)
    {
        texture.filterMode = FilterMode.Point;
        if (crop.width <= 0 || crop.height <= 0 || crop.xMin < 0 || crop.yMin < 0 ||
            crop.xMax > texture.width || crop.yMax > texture.height)
            crop = new Rect(0, 0, texture.width, texture.height);
        return Sprite.Create(texture, crop, new Vector2(.5f, .5f));
    }
}
#endif
