#if !UNITY_SERVER || UNITY_EDITOR
using System.Collections;
using System.Linq;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

internal sealed class MainMenuLayout : MonoBehaviour
{
    private const float LogoHeight = 323f;
    private const float LogoWidth = 714f;
    private const float PrimaryHeight = 60f;
    private const float SecondaryHeight = 49f;
    private const float ButtonGap = 7f;

    private RectTransform menu;
    private RectTransform heading;
    private RectTransform logo;
    private Button[] buttons;
    private CanvasGroup logoFade;
    private CanvasGroup[] buttonFades;
    private CanvasGroup interaction;
    private Vector2 viewport;
    private Rect safeArea;
    private float compositionHeight;

    internal void Configure(RectTransform title, RectTransform artwork, Button[] actions)
    {
        menu = (RectTransform)transform;
        heading = title;
        logo = artwork;
        buttons = actions.Where(button => button != null && button.gameObject.activeSelf).ToArray();
        interaction = gameObject.AddComponent<CanvasGroup>();
        logoFade = logo.gameObject.AddComponent<CanvasGroup>();
        buttonFades = new CanvasGroup[buttons.Length];
        compositionHeight = LogoHeight + 22f + PrimaryHeight +
            Mathf.Max(0, buttons.Length - 1) * (SecondaryHeight + ButtonGap);

        float top = compositionHeight * .5f;
        heading.anchoredPosition = new Vector2(0f, top - LogoHeight * .5f);
        logo.sizeDelta = new Vector2(LogoWidth, LogoHeight);
        top -= LogoHeight + 22f;
        for (int i = 0; i < buttons.Length; i++)
        {
            Button button = buttons[i];
            float height = i == 0 ? PrimaryHeight : SecondaryHeight;
            var rect = (RectTransform)button.transform;
            rect.sizeDelta = new Vector2(i == 0 ? 388f : 340f, height);
            rect.anchoredPosition = new Vector2(0f, top - height * .5f);
            top -= height + ButtonGap;

            var label = button.GetComponentInChildren<Text>(true);
            if (label != null)
            {
                label.fontSize = i == 0 ? 30 : 25;
                CrystalText.Apply(label, CrystalText.WarmWhite, display: true);
                button.GetComponent<MenuControlHighlight>()?.SetRestingLabelColor(CrystalText.WarmWhite);
            }
            var navigation = new Navigation { mode = Navigation.Mode.Explicit,
                selectOnUp = i > 0 ? buttons[i - 1] : null,
                selectOnDown = i + 1 < buttons.Length ? buttons[i + 1] : null };
            button.navigation = navigation;
            buttonFades[i] = button.gameObject.AddComponent<CanvasGroup>();
        }
        FitViewport();
    }

    internal void HideForComic()
    {
        interaction.interactable = interaction.blocksRaycasts = false;
        logoFade.alpha = 0f;
        foreach (var fade in buttonFades) fade.alpha = 0f;
    }

    internal void ShowImmediately()
    {
        interaction.interactable = interaction.blocksRaycasts = true;
        logoFade.alpha = 1f;
        foreach (var fade in buttonFades) fade.alpha = 1f;
        SelectPrimaryIfNeeded();
    }

    internal void RevealAfterComic() => StartCoroutine(Reveal());

    private IEnumerator Reveal()
    {
        float duration = .24f + Mathf.Max(0, buttonFades.Length - 1) * .055f + .2f;
        for (float t = 0f; t < duration; t += Time.unscaledDeltaTime)
        {
            logoFade.alpha = FadeAt(t, .26f);
            for (int i = 0; i < buttonFades.Length; i++)
                buttonFades[i].alpha = FadeAt(t - .24f - i * .055f, .2f);
            yield return null;
        }
        ShowImmediately();
    }

    private static float FadeAt(float elapsed, float duration) =>
        Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / duration));

    private void Start() => SelectPrimaryIfNeeded();
    private void OnEnable()
    {
        if (interaction != null) SelectPrimaryIfNeeded();
    }

    private void LateUpdate() => FitViewport();

    private void FitViewport()
    {
        if (menu == null) return;
        Rect area = Screen.safeArea;
        Vector2 rect = menu.rect.size;
        if (viewport == rect && safeArea == area) return;
        viewport = rect;
        safeArea = area;
        Vector2 screen = new(Mathf.Max(1, Screen.width), Mathf.Max(1, Screen.height));
        if (area.width <= 0 || area.height <= 0) area = new Rect(Vector2.zero, screen);
        Vector2 available = Vector2.Scale(rect, area.size / screen);
        float fit = Mathf.Min(1f, available.x * .88f / LogoWidth, available.y * .88f / compositionHeight);
        menu.localScale = Vector3.one * fit;
        menu.anchoredPosition = Vector2.Scale(rect, area.center / screen - Vector2.one * .5f);
    }

    internal void SelectPrimaryIfNeeded()
    {
        var events = EventSystem.current;
        if (events == null || interaction?.interactable != true || buttons.Length == 0 ||
            events.currentSelectedGameObject != null && events.currentSelectedGameObject.activeInHierarchy) return;
        buttons[0].Select();
    }
}
#endif
