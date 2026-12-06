#if !UNITY_SERVER || UNITY_EDITOR
using UnityEngine;
using UnityEngine.UI;
using static MenuView;

internal sealed class QuitConfirmation : MonoBehaviour
{
    private static readonly Vector2 CardSize = new(560f, 260f);
    private RectTransform card;
    private CanvasGroup menu;
    private Button opener;
    private Button back;

    internal static bool IsOpen => FindFirstObjectByType<QuitConfirmation>() != null;

    internal static void Bind(RectTransform canvas, CanvasGroup menu, Button opener)
    {
        Image overlay = CreateImage("Quit confirmation", canvas, null);
        Stretch(overlay.rectTransform);
        overlay.color = new Color32(9, 10, 20, 172);
        overlay.raycastTarget = true;
        overlay.gameObject.SetActive(false);

        var dialog = overlay.gameObject.AddComponent<QuitConfirmation>();
        dialog.menu = menu;
        dialog.opener = opener;

        Image panel = CreateImage("Quit confirmation panel", overlay.transform, null);
        panel.color = new Color32(15, 30, 46, 255);
        MenuTheme.StyleLightCard(panel, 1f);
        dialog.card = panel.rectTransform;
        dialog.card.sizeDelta = CardSize;

        Text question = CreateControlsText("Quit confirmation question", panel.transform, CrystalText.DisplayFont, 34);
        question.text = "Are you sure you want to quit?";
        question.rectTransform.anchoredPosition = new Vector2(0f, 43f);
        question.rectTransform.sizeDelta = new Vector2(480f, 94f);
        CrystalText.Apply(question, CrystalText.WarmWhite, display: true);

        dialog.back = CreateBack(opener, panel.transform, dialog.Close, dock: false);
        ((RectTransform)dialog.back.transform).anchoredPosition = new Vector2(-111f, -50f);
        Button confirm = CreateMenuButton(opener, panel.transform, "Quit", y: -50f);
        var confirmRect = (RectTransform)confirm.transform;
        confirmRect.anchoredPosition = new Vector2(111f, -50f);
        confirmRect.sizeDelta = new Vector2(176f, 59f);
        Text label = confirm.GetComponentInChildren<Text>();
        label.fontSize = 27;
        CrystalText.Apply(label, CrystalText.WarmWhite, display: true);
        MenuTheme.StyleButton(confirm);
        confirm.GetComponent<MenuControlHighlight>()?.SetRestingLabelColor(CrystalText.WarmWhite);

        dialog.back.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnRight = confirm };
        confirm.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnLeft = dialog.back };
        confirm.onClick = opener.onClick;
        opener.onClick = new Button.ButtonClickedEvent();
        opener.onClick.AddListener(dialog.Open);
    }

    private void Open()
    {
        menu.interactable = menu.blocksRaycasts = false;
        transform.SetAsLastSibling();
        gameObject.SetActive(true);
        FitCard();
        back.Select();
    }

    private void Close()
    {
        gameObject.SetActive(false);
        menu.interactable = menu.blocksRaycasts = true;
        opener.Select();
    }

    private void OnRectTransformDimensionsChange()
    {
        if (card != null) FitCard();
    }

    private void FitCard()
    {
        Vector2 available = ((RectTransform)transform).rect.size * .9f;
        float scale = Mathf.Min(1f, Mathf.Min(available.x / CardSize.x, available.y / CardSize.y));
        card.localScale = Vector3.one * scale;
    }
}
#endif
