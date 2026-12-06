#if !UNITY_SERVER || UNITY_EDITOR
using BeastBrawl.Music;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

/// <summary>Local audio options and controls, available without pausing the match.</summary>
public sealed class LocalAudioSettingsUI : MonoBehaviour
{
    private const string MusicKey = "FeralFighters.MusicVolume";
    private const string EffectsKey = "FeralFighters.EffectsVolume";
    private BeastBrawlMusicManager music;
    private CharacterSfxManager effects;
    private float musicVolume;
    private float effectsVolume;
    private Image overlay;
    private GameObject panel;
    private GameObject audioPage;
    private GameObject controlsPage;
    private GameObject serverPage;
    private Button serverTab;
    private Button nextServer;
    private Button checkServer;
    private Text serverName;
    private Text serverAddress;
    private Text serverStatus;
    private LANController lan;
    private CanvasGroup serverToast;
    private Coroutine toastRoutine;
    private enum Tab { Audio, Controls, Servers }
    private Tab currentTab;
    private Button audioTab;
    private Button controlsTab;
    private RectTransform tabMarker;
    private Button returnFocus;
    private Button backButton;
    private Button quitButton;
    private Text quitLabel;
    private MatchManager match;
    private bool confirmQuit;
    private Font font;
    private Button openButton;
    private Slider musicSlider;
    private Slider effectsSlider;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Create()
    {
        if (FindFirstObjectByType<LocalAudioSettingsUI>() != null) return;
        GameObject root = new GameObject("Local options", typeof(RectTransform));
        DontDestroyOnLoad(root);
        root.AddComponent<LocalAudioSettingsUI>();
    }

    private void Awake()
    {
        musicVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(MusicKey, 1f));
        effectsVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(EffectsKey, 1f));
        font = CrystalText.BodyFont;
        Canvas canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 20000;
        CanvasScaler scaler = gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = .5f;
        gameObject.AddComponent<GraphicRaycaster>();

        openButton = MakeButton("Options", transform, new Vector2(130, -50), new Vector2(210, 58), true);
        openButton.onClick.AddListener(Toggle);
        openButton.gameObject.SetActive(false);

        overlay = MakeImage("Options overlay", transform, new Color32(9, 10, 20, 112));
        Stretch(overlay.rectTransform, Vector2.zero, Vector2.one);
        Image background = MakeImage("Options panel", overlay.transform, new Color(.035f, .055f, .075f, .92f));
        MenuTheme.StyleLightCard(background, .92f);
        background.rectTransform.anchorMin = background.rectTransform.anchorMax =
            background.rectTransform.pivot = new Vector2(.5f, .5f);
        Place(background.rectTransform, Vector2.zero, new Vector2(840, 610));
        panel = background.gameObject;

        Text heading = MakeText("OPTIONS", panel.transform, 48);
        Place(heading.rectTransform, new Vector2(0, 241), new Vector2(500, 58));
        MenuTheme.StyleTitle(heading);

        audioTab = MakeButton("Audio", panel.transform, new Vector2(-255, 154), new Vector2(230, 52), false);
        audioTab.onClick.AddListener(() => ShowTab(Tab.Audio));
        controlsTab = MakeButton("Controls", panel.transform, new Vector2(0, 154), new Vector2(230, 52), false);
        controlsTab.onClick.AddListener(() => ShowTab(Tab.Controls));
        serverTab = MakeButton("Servers", panel.transform, new Vector2(255, 154), new Vector2(230, 52), false);
        serverTab.onClick.AddListener(() => ShowTab(Tab.Servers));
        Image marker = MakeImage("Selected tab", panel.transform, CrystalText.Accent);
        marker.raycastTarget = false;
        tabMarker = marker.rectTransform;

        audioPage = CreatePage("Audio options");
        controlsPage = CreatePage("Controls help");
        serverPage = CreatePage("Online server options");
        serverName = CreateServerLabel("Selected server", 62, 33);
        serverAddress = CreateServerLabel("Server address", 12, 22);
        serverStatus = CreateServerLabel("Server status", -45, 25);
        nextServer = MakeButton("Change Server", serverPage.transform, new Vector2(-150, -125), new Vector2(270, 54), false);
        nextServer.onClick.AddListener(() =>
        {
            lan?.CycleServer();
            CheckServer();
        });
        checkServer = MakeButton("Check Connection", serverPage.transform, new Vector2(150, -125), new Vector2(270, 54), false);
        checkServer.onClick.AddListener(CheckServer);

        Image toast = MakeImage("Server availability notice", transform, new Color32(12, 25, 42, 247));
        MenuTheme.StyleLightCard(toast, .97f);
        toast.raycastTarget = false;
        toast.rectTransform.anchorMin = toast.rectTransform.anchorMax = new Vector2(.5f, 1f);
        Place(toast.rectTransform, new Vector2(0, -112), new Vector2(770, 124));
        Text toastTitle = MakeText(LANController.ServerUnavailableMessage, toast.transform, 32);
        CrystalText.Apply(toastTitle, display: true);
        Place(toastTitle.rectTransform, new Vector2(0, 24), new Vector2(720, 47));
        Text toastDetail = MakeText(LANController.ServerUnavailableDetail, toast.transform, 24);
        Place(toastDetail.rectTransform, new Vector2(0, -22), new Vector2(720, 39));
        serverToast = toast.gameObject.AddComponent<CanvasGroup>();
        serverToast.blocksRaycasts = false;
        serverToast.interactable = false;
        toast.gameObject.SetActive(false);
        Text guide = MakeText("Control bindings", controlsPage.transform, 29);
        guide.text = "A / D    Move left / right\nSpace    Jump\nClick    Attack\nT    Transform with a full beast meter\n\nPress Attack repeatedly to recover when unconscious.";
        guide.alignment = TextAnchor.MiddleLeft;
        guide.horizontalOverflow = HorizontalWrapMode.Wrap;
        Place(guide.rectTransform, new Vector2(0, -25), new Vector2(680, 306));

        musicSlider = CreateSlider("Music", 50, musicVolume, value =>
        {
            musicVolume = value;
            PlayerPrefs.SetFloat(MusicKey, value);
            if (music != null) music.SetMasterVolume(value);
        });
        effectsSlider = CreateSlider("Sound effects", -66, effectsVolume, value =>
        {
            effectsVolume = value;
            PlayerPrefs.SetFloat(EffectsKey, value);
            if (effects != null) effects.SetMasterVolume(value);
        });
        backButton = MakeButton("Back", panel.transform, new Vector2(-283, -238), new Vector2(176, 66), false);
        MenuTheme.StyleBackButton(backButton, dock: false);
        backButton.onClick.AddListener(Close);

        quitButton = MakeButton("Quit Match", panel.transform, new Vector2(272, -238), new Vector2(195, 54), false);
        quitLabel = quitButton.GetComponentInChildren<Text>();
        quitButton.onClick.AddListener(QuitMatch);
        RefreshQuitButton();
        ShowTab(Tab.Audio, selectTab: false);
        overlay.gameObject.SetActive(false);
    }

    public bool IsOpen => overlay != null && overlay.gameObject.activeSelf;

    private bool IsInMatch => match != null && match.IsSpawned &&
        match.CurrentPhase is MatchManager.MatchPhase.Overview or MatchManager.MatchPhase.RoundCountdown
            or MatchManager.MatchPhase.Fighting or MatchManager.MatchPhase.RoundResults;

    private bool ShowGameplayButton => match != null && match.IsSpawned &&
        match.CurrentPhase is MatchManager.MatchPhase.RoundCountdown or MatchManager.MatchPhase.Fighting;

    public void Toggle()
    {
        if (IsOpen) Close();
        else OpenFrom(openButton.isActiveAndEnabled ? openButton :
            EventSystem.current?.currentSelectedGameObject?.GetComponent<Button>());
    }

    internal void OpenFrom(Button opener)
    {
        returnFocus = opener;
        RefreshQuitButton();
        overlay.gameObject.SetActive(true);
        ShowTab(Tab.Audio);
    }

    public void Close()
    {
        // Drop UI focus in a match so the next input goes straight back to play.
        EventSystem.current?.SetSelectedGameObject(null);
        overlay.gameObject.SetActive(false);
        confirmQuit = false;
        PlayerPrefs.Save();
        if (!IsInMatch && returnFocus != null && returnFocus != openButton && returnFocus.isActiveAndEnabled)
            returnFocus.Select();
        returnFocus = null;
    }

    private GameObject CreatePage(string name)
    {
        var page = new GameObject(name, typeof(RectTransform));
        page.transform.SetParent(panel.transform, false);
        Stretch((RectTransform)page.transform, Vector2.zero, Vector2.one);
        return page;
    }

    private void ShowTab(Tab tab, bool selectTab = true)
    {
        currentTab = tab;
        audioPage.SetActive(tab == Tab.Audio);
        controlsPage.SetActive(tab == Tab.Controls);
        serverPage.SetActive(tab == Tab.Servers);
        Place(tabMarker, new Vector2(((int)tab - 1) * 255, 118), new Vector2(200, 4));
        if (tab == Tab.Servers) CheckServer();
        SetTabNavigation();
        if (selectTab) (tab == Tab.Audio ? audioTab : tab == Tab.Controls ? controlsTab : serverTab).Select();
    }

    private Text CreateServerLabel(string label, float y, int size)
    {
        var text = MakeText(label, serverPage.transform, size);
        Place(text.rectTransform, new Vector2(0, y), new Vector2(730, 45));
        text.resizeTextForBestFit = true;
        text.resizeTextMinSize = 16;
        text.resizeTextMaxSize = size;
        return text;
    }

    private void CheckServer()
    {
        if (lan == null) lan = FindFirstObjectByType<LANController>();
        if (lan == null) return;
        StartCoroutine(lan.CheckOnlineAvailability(null, refresh: true));
        RefreshServerPage();
    }

    private void RefreshServerPage()
    {
        if (lan == null) return;
        string status = lan.OnlineStatus switch
        {
            LANController.ServerStatus.Available => $"Available · {lan.ServerResponseMilliseconds:0} ms",
            LANController.ServerStatus.Checking => "Checking connection…",
            LANController.ServerStatus.Incompatible => "Server version doesn’t match this game.",
            LANController.ServerStatus.Unreachable => "Server unavailable.",
            _ => "Connection not checked."
        };
        if (serverStatus.text != status) serverStatus.text = status;
        if (serverName.text != lan.ServerName) serverName.text = lan.ServerName;
        string address = lan.ServerBase?.AbsoluteUri.TrimEnd('/') ?? "";
        if (serverAddress.text != address) serverAddress.text = address;
        bool canChange = lan.CanChangeServer;
        bool canCheck = lan.ServerBase != null && lan.OnlineStatus != LANController.ServerStatus.Checking;
        if (nextServer.interactable != canChange || checkServer.interactable != canCheck)
        {
            nextServer.interactable = canChange;
            checkServer.interactable = canCheck;
            SetTabNavigation();
        }
    }

    internal static void ShowServerUnavailable()
    {
        var options = FindFirstObjectByType<LocalAudioSettingsUI>();
        if (options == null) return;
        if (options.toastRoutine != null) options.StopCoroutine(options.toastRoutine);
        options.toastRoutine = options.StartCoroutine(options.ServerNotice());
    }

    private System.Collections.IEnumerator ServerNotice()
    {
        serverToast.gameObject.SetActive(true);
        serverToast.alpha = 1f;
        yield return new WaitForSecondsRealtime(3f);
        for (float elapsed = 0; elapsed < .3f; elapsed += Time.unscaledDeltaTime)
        {
            serverToast.alpha = 1f - elapsed / .3f;
            yield return null;
        }
        serverToast.gameObject.SetActive(false);
        toastRoutine = null;
    }

    private void QuitMatch()
    {
        if (!IsInMatch) return;
        if (!confirmQuit)
        {
            confirmQuit = true;
            quitLabel.text = "Confirm Quit";
            return;
        }

        var loader = FindFirstObjectByType<SceneLoader>();
        if (loader == null) return;
        Close();
        loader.ReturnToMenu();
    }

    private void RefreshQuitButton()
    {
        bool show = IsInMatch;
        if (quitButton.gameObject.activeSelf != show)
            quitButton.gameObject.SetActive(show);
        quitLabel.text = confirmQuit && show ? "Confirm Quit" : "Quit Match";
        SetTabNavigation();
    }

    private void SetTabNavigation()
    {
        Selectable serverControl = nextServer.interactable ? nextServer :
            checkServer.interactable ? checkServer : backButton;
        Selectable first = currentTab == Tab.Audio ? musicSlider : currentTab == Tab.Servers ? serverControl : backButton;
        Selectable last = currentTab == Tab.Audio ? effectsSlider : currentTab == Tab.Servers ? serverControl : controlsTab;
        Button quit = quitButton.gameObject.activeSelf ? quitButton : null;
        SetNavigation(audioTab, null, first, right: controlsTab);
        SetNavigation(controlsTab, null, first, left: audioTab, right: serverTab);
        SetNavigation(serverTab, null, first, left: controlsTab);
        SetNavigation(nextServer, serverTab, backButton, right: checkServer.interactable ? checkServer : null);
        SetNavigation(checkServer, serverTab, backButton, left: nextServer.interactable ? nextServer : null);
        SetNavigation(musicSlider, audioTab, effectsSlider);
        SetNavigation(effectsSlider, musicSlider, backButton);
        SetNavigation(backButton, last == backButton ? serverTab : last, null, right: quit);
        SetNavigation(quitButton, last == backButton ? serverTab : last, null, left: backButton);
    }

    private static void SetNavigation(Selectable item, Selectable up, Selectable down,
        Selectable left = null, Selectable right = null)
    {
        var navigation = item.navigation;
        navigation.mode = Navigation.Mode.Explicit;
        navigation.selectOnUp = up;
        navigation.selectOnDown = down;
        navigation.selectOnLeft = left;
        navigation.selectOnRight = right;
        item.navigation = navigation;
    }

    private void Update()
    {
        if (match == null) match = FindFirstObjectByType<MatchManager>();
        bool show = ShowGameplayButton;
        if (openButton.gameObject.activeSelf != show) openButton.gameObject.SetActive(show);
        if (IsOpen && quitButton.gameObject.activeSelf != IsInMatch) RefreshQuitButton();
        if (IsOpen && currentTab == Tab.Servers) RefreshServerPage();
        if (music == null)
        {
            music = FindFirstObjectByType<BeastBrawlMusicManager>();
            if (music != null) music.SetMasterVolume(musicVolume);
        }
        if (effects == null)
        {
            effects = FindFirstObjectByType<CharacterSfxManager>();
            if (effects != null) effects.SetMasterVolume(effectsVolume);
        }
    }

    private Slider CreateSlider(string label, float y, float initial, UnityEngine.Events.UnityAction<float> changed)
    {
        Text text = MakeText(label, audioPage.transform, 27);
        Place(text.rectTransform, new Vector2(-120, y + 22), new Vector2(260, 40));
        GameObject go = new GameObject(label + " slider", typeof(RectTransform), typeof(Slider));
        go.transform.SetParent(audioPage.transform, false);
        RectTransform sliderRect = go.GetComponent<RectTransform>();
        Place(sliderRect, new Vector2(55, y - 17), new Vector2(380, 40));
        Image track = MakeImage("Track", go.transform, new Color(.18f, .24f, .28f, 1));
        Stretch(track.rectTransform, new Vector2(0, .35f), new Vector2(1, .65f));
        Image fill = MakeImage("Fill", track.transform, new Color(.4f, .72f, .69f, 1));
        Stretch(fill.rectTransform, Vector2.zero, Vector2.one);
        GameObject handleArea = new GameObject("Handle area", typeof(RectTransform));
        handleArea.transform.SetParent(go.transform, false);
        Stretch(handleArea.GetComponent<RectTransform>(), Vector2.zero, Vector2.one);
        handleArea.GetComponent<RectTransform>().offsetMin = new Vector2(10, 0);
        handleArea.GetComponent<RectTransform>().offsetMax = new Vector2(-10, 0);
        Image handle = MakeImage("Handle", handleArea.transform, Color.white);
        handle.rectTransform.sizeDelta = new Vector2(22, 36);
        Slider slider = go.GetComponent<Slider>();
        slider.minValue = 0;
        slider.maxValue = 1;
        slider.fillRect = fill.rectTransform;
        slider.handleRect = handle.rectTransform;
        slider.targetGraphic = track;
        go.AddComponent<LocalControllerSelection>().outlineTarget = track;
        var colors = slider.colors;
        colors.normalColor = new Color(.5f, .5f, .5f, 1f);
        colors.highlightedColor = Color.white;
        colors.selectedColor = Color.white;
        colors.colorMultiplier = 2f;
        slider.colors = colors;
        slider.SetValueWithoutNotify(initial);
        slider.onValueChanged.AddListener(changed);
        // The track receives pointer events even when clicking away from the handle.
        handle.raycastTarget = true;
        track.raycastTarget = true;
        return slider;
    }

    private Button MakeButton(string label, Transform parent, Vector2 position, Vector2 size, bool topLeft)
    {
        Image image = MakeImage(label + " button", parent, new Color(.145f, .227f, .369f, 1));
        RectTransform rect = image.rectTransform;
        if (topLeft) rect.anchorMin = rect.anchorMax = new Vector2(0, 1);
        Place(rect, position, size);
        Button button = image.gameObject.AddComponent<Button>();
        button.targetGraphic = image;
        Text text = MakeText(label, image.transform, 25);
        Stretch(text.rectTransform, Vector2.zero, Vector2.one);
        MenuTheme.StyleButton(button);
        return button;
    }

    private Text MakeText(string name, Transform parent, int size)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        go.transform.SetParent(parent, false);
        Text text = go.GetComponent<Text>();
        text.font = font;
        text.fontSize = size;
        text.text = name;
        text.alignment = TextAnchor.MiddleCenter;
        text.color = Color.white;
        text.raycastTarget = false;
        return text;
    }

    private static Image MakeImage(string name, Transform parent, Color color)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.transform.SetParent(parent, false);
        Image image = go.GetComponent<Image>();
        image.color = color;
        return image;
    }

    private static void Place(RectTransform rect, Vector2 position, Vector2 size)
    {
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
    }

    private static void Stretch(RectTransform rect, Vector2 min, Vector2 max)
    {
        rect.anchorMin = min;
        rect.anchorMax = max;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
    }
}

public sealed class LocalControllerSelection : MonoBehaviour, ISelectHandler, IDeselectHandler
{
    public Graphic outlineTarget;
    private Outline outline;

    public void OnSelect(BaseEventData eventData)
    {
        if (outlineTarget == null) return;
        if (outline == null) outline = outlineTarget.gameObject.AddComponent<Outline>();
        outline.effectColor = new Color(.4f, 1f, .8f, 1f);
        outline.effectDistance = new Vector2(3f, 3f);
        outline.enabled = true;
    }

    public void OnDeselect(BaseEventData eventData)
    {
        if (outline != null) outline.enabled = false;
    }
}
#endif
