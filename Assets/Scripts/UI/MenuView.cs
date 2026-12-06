#if !UNITY_SERVER || UNITY_EDITOR
using UnityEngine;
using UnityEngine.UI;
using static MenuTheme;

// Creates the common controls used by the menu screens.
internal static class MenuView
{
    internal static Image CreateMenuPanel(Transform canvas, string name, bool showTitle = true)
    {
        Image panel = CreateImage(name + " Panel", canvas, null);
        Stretch(panel.rectTransform);
        panel.color = new Color32(23, 32, 56, 255);
        StyleBackground(panel);
        panel.raycastTarget = true;
        if (showTitle)
        {
            Text heading = CreateControlsText(name + " heading", panel.transform, CrystalText.BodyFont, 64);
            heading.text = name.ToUpperInvariant();
            heading.rectTransform.anchoredPosition = new Vector2(0, 430);
            heading.rectTransform.sizeDelta = new Vector2(1000, 98);
            StyleTitle(heading);
        }
        panel.gameObject.SetActive(false);
        return panel;
    }

    internal static Button CreateMenuButton(Button template, Transform parent, string name, System.Action action = null, float y = 0)
    {
        Button button = Object.Instantiate(template, parent, false);
        button.name = name + " Button";
        ((RectTransform)button.transform).anchoredPosition = new Vector2(0, y);
        button.GetComponentInChildren<Text>(true).text = name;
        button.onClick = new Button.ButtonClickedEvent();
        if (action != null) button.onClick.AddListener(() => action());
        return button;
    }

    internal static Button CreateBack(Button template, Transform parent, System.Action action, bool dock = true)
    {
        Button back = CreateMenuButton(template, parent, "Back", action);
        back.gameObject.AddComponent<MenuBackAction>();
        StyleBackButton(back, dock);
        return back;
    }

    internal static Button BindPanel(Button template, Transform parent, Button opener, Image panel, System.Action opened = null)
    {
        Button back = CreateBack(template, panel.transform, () =>
        {
            panel.gameObject.SetActive(false);
            parent.gameObject.SetActive(true);
            opener.Select();
        });
        opener.onClick.AddListener(() =>
        {
            parent.gameObject.SetActive(false);
            panel.transform.SetAsLastSibling();
            panel.gameObject.SetActive(true);
            back.Select();
            opened?.Invoke();
        });
        return back;
    }

    internal static Text CreateControlsText(string name, Transform parent, Font font, int size)
    {
        GameObject item = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        item.transform.SetParent(parent, false);
        Text text = item.GetComponent<Text>();
        text.font = CrystalText.BodyFont ?? font;
        text.fontSize = size;
        text.alignment = TextAnchor.MiddleCenter;
        text.color = Color.white;
        text.raycastTarget = false;
        return text;
    }

    internal static Image CreateImage(string name, Transform parent, Sprite sprite)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.transform.SetParent(parent, false);
        Image image = go.GetComponent<Image>();
        image.sprite = sprite;
        image.raycastTarget = false;
        return image;
    }

    internal static void Stretch(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
    }

}
#endif
