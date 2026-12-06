#if !UNITY_SERVER || UNITY_EDITOR
using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using static MenuView;

internal sealed class StudioOpening : MonoBehaviour
{
    private const float Duration = 3f;
    private const float FadeDuration = .3f;
    private static bool shown;

    internal static bool Active { get; private set; }

    private Sprite mark;
    private bool passedToComic;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetSession()
    {
        shown = false;
        Active = false;
    }

    internal static bool PlayOnce(Scene scene, MainMenuLayout menu)
    {
        if (shown) return false;
        shown = Active = true;
        menu.HideForComic();

        var card = new GameObject("Pickle Jar Studio card", typeof(RectTransform));
        SceneManager.MoveGameObjectToScene(card, scene);
        var opening = card.AddComponent<StudioOpening>();
        opening.StartCoroutine(opening.Present(scene, menu));
        return true;
    }

    private IEnumerator Present(Scene scene, MainMenuLayout menu)
    {
        var canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 30001;
        canvas.pixelPerfect = true;
        var scaler = gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
        gameObject.AddComponent<GraphicRaycaster>();

        Image black = CreateImage("Studio black background", transform, null);
        black.color = Color.black;
        black.raycastTarget = true;
        Stretch(black.rectTransform);

        var artwork = new GameObject("Studio artwork", typeof(RectTransform), typeof(CanvasGroup));
        artwork.transform.SetParent(transform, false);
        var visibility = artwork.GetComponent<CanvasGroup>();
        visibility.alpha = 0f;
        visibility.blocksRaycasts = false;

        mark = MenuTheme.LoadArt("PickleJarStudio");
        if (mark != null)
        {
            Image jar = CreateImage("Pickle jar logo", artwork.transform, mark);
            jar.preserveAspect = true;
            jar.rectTransform.sizeDelta = mark.rect.size * 6f;
            jar.rectTransform.anchoredPosition = new Vector2(0f, 42f);
        }

        Text name = CreateControlsText("Studio name", artwork.transform, CrystalText.DisplayFont, 48);
        name.text = "Pickle Jar Studio";
        name.rectTransform.sizeDelta = new Vector2(800f, 84f);
        name.rectTransform.anchoredPosition = new Vector2(0f, mark == null ? 0f : -90f);
        CrystalText.Apply(name, CrystalText.WarmWhite, display: true);

        LocalMusicDirector.BeginMenuStartup();
        yield return null;
        float startedAt = Time.unscaledTime;
        while (Time.unscaledTime - startedAt < Duration)
        {
            float elapsed = Time.unscaledTime - startedAt;
            visibility.alpha = Mathf.SmoothStep(0f, 1f, Mathf.Min(elapsed, Duration - elapsed) / FadeDuration);
            yield return null;
        }

        if (menu != null)
        {
            passedToComic = MenuIntro.PlayOnce(scene, menu);
            if (!passedToComic)
            {
                var backdrop = menu.transform.parent.Find("Background/Backdrop atmosphere");
                if (backdrop != null && backdrop.TryGetComponent(out MenuBackdrop atmosphere)) atmosphere.Relight();
                menu.RevealAfterComic();
            }
        }
        gameObject.SetActive(false);
        Destroy(gameObject);
    }

    private void OnDestroy()
    {
        Active = false;
        if (!passedToComic) LocalMusicDirector.EndMenuStartup();
        if (mark != null) Destroy(mark);
    }
}
#endif
