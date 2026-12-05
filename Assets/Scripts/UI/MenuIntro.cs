#if !UNITY_SERVER || UNITY_EDITOR
using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using static MenuView;

// The first-launch comic animation has its own timing and input.
internal sealed class MenuIntro : MonoBehaviour
{
    private static bool played;
    internal static bool Active { get; private set; }
    private bool skipRequested;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetSession() => played = Active = false;

    internal static void PlayOnce(Scene scene)
    {
        if (played) return;
        Sprite background = MenuTheme.LoadArt("Background");
        Sprite comic = MenuTheme.LoadArt("Comic");
        if (background == null || comic == null) return;
        played = Active = true;
        GameObject presentation = new GameObject("Local intro presentation", typeof(RectTransform));
        SceneManager.MoveGameObjectToScene(presentation, scene);
        var intro = presentation.AddComponent<MenuIntro>();
        intro.StartCoroutine(intro.PlayIntro(background, comic));
    }

    private void Update()
    {
        if (Keyboard.current?.spaceKey.wasPressedThisFrame == true ||
            LocalGameSession.ControllerConfirm(Gamepad.current) || LocalGameSession.ControllerConfirm(Joystick.current))
            skipRequested = true;
    }

    private IEnumerator PlayIntro(Sprite background, Sprite comic)
    {
        Canvas canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 30000;
        CanvasScaler scaler = gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = .5f;
        gameObject.AddComponent<GraphicRaycaster>();
        RectTransform screen = (RectTransform)transform;
        Image backdrop = CreateImage("Intro background", transform, background);
        Stretch(backdrop.rectTransform);
        backdrop.raycastTarget = true; // Block menu buttons during the intro.
        Image page = CreateImage("Comic", transform, comic);
        page.rectTransform.anchorMin = page.rectTransform.anchorMax = new Vector2(.5f, .5f);

        Image hintBackground = CreateImage("Skip prompt background", transform, null);
        hintBackground.rectTransform.anchorMin = hintBackground.rectTransform.anchorMax = new Vector2(.5f, 1f);
        hintBackground.rectTransform.anchoredPosition = new Vector2(0, -42);
        hintBackground.rectTransform.sizeDelta = new Vector2(420, 52);
        hintBackground.color = new Color(.035f, .055f, .075f, .85f);
        CanvasGroup hintGroup = hintBackground.gameObject.AddComponent<CanvasGroup>();
        Text hint = CreateControlsText("Skip prompt", hintBackground.transform, CrystalText.BodyFont, 25);
        hint.text = "PRESS SPACE OR CONFIRM TO SKIP";
        Stretch(hint.rectTransform);
        // Pixel rectangles are measured from the top left of the 512 x 640 source page.
        Rect[] panels = { new Rect(18, 17, 185, 142), new Rect(208, 17, 286, 142),
            new Rect(18, 171, 320, 144), new Rect(343, 171, 151, 144),
            new Rect(18, 327, 154, 143), new Rect(176, 327, 318, 143),
            new Rect(18, 480, 287, 143), new Rect(312, 480, 182, 143) };
        yield return null; // Let the overlay canvas determine its screen dimensions.
        Vector3 previous = PanelView(panels[0], screen.rect.size);
        SetPage(page.rectTransform, previous);
        for (int i = 0; i < panels.Length && !skipRequested; i++)
        {
            Vector3 target = PanelView(panels[i], screen.rect.size);
            if (i > 0) yield return MovePage(page.rectTransform, previous, target, 2.2f);
            yield return WaitForIntro(1.7f);
            previous = target;
        }
        if (!skipRequested)
        {
            Vector3 fullPage = PanelView(new Rect(0, 0, 512, 640), screen.rect.size);
            yield return MovePage(page.rectTransform, previous, fullPage, 3f);
            yield return WaitForIntro(2f);
        }
        float t = 0;
        while (t < .8f)
        {
            t += Time.unscaledDeltaTime;
            float a = 1 - Mathf.Clamp01(t / .8f);
            page.color = new Color(1, 1, 1, a);
            backdrop.color = new Color(1, 1, 1, a);
            hintGroup.alpha = a;
            yield return null;
        }
        Destroy(gameObject);
    }

    private void OnDestroy() => Active = false;

    private static Vector3 PanelView(Rect panel, Vector2 screen)
    {
        float scale = Mathf.Min(screen.x * .86f / panel.width, screen.y * .78f / panel.height);
        return new Vector3((256f - panel.center.x) * scale, (panel.center.y - 320f) * scale, scale);
    }
    private static void SetPage(RectTransform page, Vector3 view)
    {
        page.sizeDelta = new Vector2(512 * view.z, 640 * view.z);
        page.anchoredPosition = new Vector2(view.x, view.y);
    }
    private IEnumerator WaitForIntro(float duration)
    {
        float elapsed = 0;
        while (elapsed < duration && !skipRequested)
        {
            elapsed += Time.unscaledDeltaTime;
            yield return null;
        }
    }

    private IEnumerator MovePage(RectTransform page, Vector3 from, Vector3 to, float duration)
    {
        float elapsed = 0;
        while (elapsed < duration && !skipRequested)
        {
            elapsed += Time.unscaledDeltaTime;
            float t = Mathf.SmoothStep(0, 1, Mathf.Clamp01(elapsed / duration));
            SetPage(page, Vector3.Lerp(from, to, t));
            yield return null;
        }
        if (!skipRequested) SetPage(page, to);
    }
}
#endif
