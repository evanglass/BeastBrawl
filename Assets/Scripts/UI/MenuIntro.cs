#if !UNITY_SERVER || UNITY_EDITOR
using System.Collections;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using static MenuView;

internal sealed class MenuIntro : MonoBehaviour
{
    private const string SeenKey = "FeralFighter.OpeningComicSeen";
    private const float ShotHold = 1.7f;
    private const float ShotMove = 2.2f;
    private const float FullPageMove = 3f;
    private const float FullPageHold = 2f;
    private const float ManualMove = .38f;
    private static readonly Rect[] Panels =
    {
        new(18, 17, 185, 142), new(208, 17, 286, 142), new(18, 171, 320, 144),
        new(343, 171, 151, 144), new(18, 327, 154, 143), new(176, 327, 318, 143),
        new(18, 480, 287, 143), new(312, 480, 182, 143)
    };

    internal static bool Active { get; private set; }
    private System.Action onFinished;
    private Sprite art;
    private Image page;
    private CanvasGroup overlay;
    private Button previous;
    private Button next;
    private Text counter;
    private Rect screenRect;
    private Coroutine cameraMove;
    private int index;
    private float nextShotAt;
    private bool fullPage;
    private bool canAdvance;
    private bool closing;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetSession() => Active = false;

    internal static bool PlayOnce(Scene scene, MainMenuLayout menu)
    {
        if (PlayerPrefs.GetInt(SeenKey) != 0 || !TryPlay(scene, () =>
            {
                if (menu != null) menu.RevealAfterComic();
            })) return false;

        menu.HideForComic();
        PlayerPrefs.SetInt(SeenKey, 1);
        PlayerPrefs.Save();
        return true;
    }

    internal static bool TryPlay(Scene scene, System.Action onFinished)
    {
        if (Active) return false;
        var arc = Resources.Load<ComicArc>("MenuArt/Comics/IntroArc");
        var texture = arc?.chapters?.FirstOrDefault(chapter => chapter != null && !chapter.comingSoon)
            ?.pages?.FirstOrDefault(image => image != null);
        if (texture == null) return false;

        Active = true;
        var presentation = new GameObject("Opening comic", typeof(RectTransform));
        SceneManager.MoveGameObjectToScene(presentation, scene);
        var intro = presentation.AddComponent<MenuIntro>();
        intro.onFinished = onFinished;
        intro.art = ComicReader.MakeSprite(texture);
        intro.StartCoroutine(intro.Open());
        return true;
    }

    private IEnumerator Open()
    {
        var canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 30000;
        canvas.pixelPerfect = true;
        var scaler = gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = .5f;
        gameObject.AddComponent<GraphicRaycaster>();
        overlay = gameObject.AddComponent<CanvasGroup>();

        Image backdrop = CreateImage("Comic backdrop", transform, null);
        MenuTheme.StyleBackground(backdrop);
        backdrop.raycastTarget = true;
        Stretch(backdrop.rectTransform);
        page = CreateImage("Opening comic artwork", transform, art);
        page.color = Color.clear;

        var controls = new GameObject("Comic navigation", typeof(RectTransform), typeof(CanvasGroup));
        controls.transform.SetParent(transform, false);
        var footer = (RectTransform)controls.transform;
        footer.anchorMin = footer.anchorMax = new Vector2(.5f, 0f);
        footer.anchoredPosition = new Vector2(0f, 65f);
        footer.sizeDelta = new Vector2(600f, 62f);
        var controlsFade = controls.GetComponent<CanvasGroup>();
        controlsFade.alpha = 0f;
        controlsFade.blocksRaycasts = false;
        previous = AddButton("Previous", footer, -210f, () => Advance(-1));
        next = AddButton("Next", footer, 40f, () => Advance(1));
        AddButton("Skip", footer, 220f, Finish);
        counter = CreateControlsText("Panel number", footer, CrystalText.DisplayFont, 23);
        counter.rectTransform.anchoredPosition = new Vector2(-84f, 0f);
        counter.rectTransform.sizeDelta = new Vector2(90f, 52f);
        RefreshControls();

        Image cover = CreateImage("Opening fade", transform, null);
        cover.color = Color.black;
        Stretch(cover.rectTransform);
        LocalMusicDirector.BeginMenuStartup();

        yield return null;
        FitPanel();
        for (float time = 0f; time < 1.5f && !closing; time += Time.unscaledDeltaTime)
        {
            float sceneFade = Ease((time - .2f) / 1.15f);
            cover.color = new Color(0f, 0f, 0f, 1f - sceneFade);
            page.color = new Color(1f, 1f, 1f, Ease((time - .5f) / .9f));
            controlsFade.alpha = Ease((time - .6f) / .65f);
            controlsFade.blocksRaycasts = controlsFade.alpha > .4f;
            yield return null;
        }
        if (closing) yield break;
        cover.gameObject.SetActive(false);
        page.color = Color.white;
        controlsFade.alpha = 1f;
        controlsFade.blocksRaycasts = true;
        canAdvance = true;
        nextShotAt = Time.unscaledTime + ShotHold;
    }

    private Button AddButton(string label, Transform parent, float x, UnityEngine.Events.UnityAction action)
    {
        var image = CreateImage(label + " comic button", parent, null);
        image.raycastTarget = true;
        image.rectTransform.anchoredPosition = new Vector2(x, 0f);
        image.rectTransform.sizeDelta = new Vector2(155f, 54f);
        var button = image.gameObject.AddComponent<Button>();
        button.targetGraphic = image;
        var text = CreateControlsText("Label", image.transform, CrystalText.DisplayFont, 23);
        text.text = label;
        Stretch(text.rectTransform);
        CrystalText.Apply(text, CrystalText.WarmWhite, display: true);
        MenuTheme.StyleButton(button);
        button.onClick.AddListener(action);
        return button;
    }

    private void Update()
    {
        if (closing) return;
        var keyboard = Keyboard.current;
        var gamepad = Gamepad.current;
        var joystick = Joystick.current;
        if (keyboard?.escapeKey.wasPressedThisFrame == true ||
            gamepad?.buttonEast.wasPressedThisFrame == true ||
            joystick?.TryGetChildControl<ButtonControl>(LocalControllerMenus.IsRockCandy(joystick) ? "Button 3" : "Button 2")
                ?.wasPressedThisFrame == true)
        {
            Finish();
            return;
        }

        if (keyboard?.leftArrowKey.wasPressedThisFrame == true || gamepad?.dpad.left.wasPressedThisFrame == true)
            Advance(-1);
        else if (keyboard?.spaceKey.wasPressedThisFrame == true || keyboard?.enterKey.wasPressedThisFrame == true ||
            keyboard?.rightArrowKey.wasPressedThisFrame == true || gamepad?.dpad.right.wasPressedThisFrame == true ||
            LocalGameSession.ControllerConfirm(gamepad) || LocalGameSession.ControllerConfirm(joystick))
            Advance(1);
        else if (canAdvance && Time.unscaledTime >= nextShotAt)
            Advance(1, automatic: true);
    }

    private void LateUpdate()
    {
        if (page != null && ((RectTransform)transform).rect != screenRect) FitPanel();
    }

    private void FitPanel()
    {
        screenRect = ((RectTransform)transform).rect;
        if (cameraMove != null) StopCoroutine(cameraMove);
        cameraMove = null;
        SetView(PanelView(CurrentShot()));
    }

    private void Advance(int step, bool automatic = false)
    {
        if (!canAdvance || closing || (!fullPage && index + step < 0)) return;
        if (fullPage && step > 0)
        {
            Finish();
            return;
        }

        if (fullPage)
            fullPage = false;
        else if (index + step == Panels.Length)
            fullPage = true;
        else
            index += step;

        float duration = automatic ? (fullPage ? FullPageMove : ShotMove) : ManualMove;
        if (cameraMove != null) StopCoroutine(cameraMove);
        cameraMove = StartCoroutine(MovePanel(PanelView(CurrentShot()), duration));
        nextShotAt = Time.unscaledTime + duration + (fullPage ? FullPageHold : ShotHold);
        RefreshControls();
    }

    private Rect CurrentShot() =>
        fullPage ? new Rect(0f, 0f, art.rect.width, art.rect.height) : Panels[index];

    private void RefreshControls()
    {
        previous.interactable = index > 0;
        next.GetComponentInChildren<Text>().text = fullPage ? "Continue" : "Next";
        counter.text = fullPage ? "Full page" : $"{index + 1} / {Panels.Length}";
    }

    private Vector3 PanelView(Rect panel)
    {
        float fit = Mathf.Min(screenRect.width * .86f / panel.width, screenRect.height * .72f / panel.height);
        return new Vector3((art.rect.width * .5f - panel.center.x) * fit,
            (panel.center.y - art.rect.height * .5f) * fit + screenRect.height * .045f, fit);
    }

    private void SetView(Vector3 view)
    {
        page.rectTransform.sizeDelta = art.rect.size * view.z;
        page.rectTransform.anchoredPosition = new Vector2(view.x, view.y);
    }

    private IEnumerator MovePanel(Vector3 target, float duration)
    {
        RectTransform rect = page.rectTransform;
        Vector3 start = new(rect.anchoredPosition.x, rect.anchoredPosition.y, rect.sizeDelta.x / art.rect.width);
        for (float time = 0f; time < duration; time += Time.unscaledDeltaTime)
        {
            SetView(Vector3.Lerp(start, target, Ease(time / duration)));
            yield return null;
        }
        SetView(target);
        cameraMove = null;
    }

    private void Finish()
    {
        if (closing) return;
        closing = true;
        overlay.interactable = false;
        if (cameraMove != null) StopCoroutine(cameraMove);
        StartCoroutine(Exit());
    }

    private IEnumerator Exit()
    {
        LocalMusicDirector.EndMenuStartup();
        for (float time = 0f; time < .55f; time += Time.unscaledDeltaTime)
        {
            overlay.alpha = 1f - Ease(time / .55f);
            yield return null;
        }
        Active = false;
        gameObject.SetActive(false);
        onFinished?.Invoke();
        Destroy(gameObject);
    }

    private void OnDestroy()
    {
        Active = false;
        LocalMusicDirector.EndMenuStartup();
        if (art != null) Destroy(art);
    }

    private static float Ease(float time) => Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(time));
}
#endif
