using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.UI;

[DefaultExecutionOrder(-100)]
public sealed class LocalGameSession : MonoBehaviour
{
    private const int SlotCount = MatchManager.PlayersPerMatch;
    private static LocalGameSession instance;
    private static GameObject mainMenu;
    private static Button localGameButton;

    private readonly InputDevice[] controllers = new InputDevice[SlotCount];
    private readonly PlayerNetworkBridge[] fighters = new PlayerNetworkBridge[SlotCount];
    private readonly Text[] slotLabels = new Text[SlotCount];
    private readonly bool[] waitForRelease = new bool[SlotCount];
    private LANController host;
    private MatchManager match;
    private SceneLoader sceneLoader;
    private GameObject panel;
    private Text heading;
    private Text instruction;
    private Button startButton;
    private Button backButton;
    private Font font;
    private bool settingUp;
    private bool primaryJoined;
    private bool playing;
    private bool reconnecting;
    private float previousTimeScale;
    private bool previousAudioPause;
    private int openedFrame;
    private int confirmHandledFrame = -1;

    internal static bool IsPaused => instance != null && instance.reconnecting;
    internal static bool RestrictMenuControllers =>
        (mainMenu != null && mainMenu.activeInHierarchy) ||
        (instance != null && (instance.settingUp || instance.playing));
    internal static InputDevice MenuController
    {
        get
        {
            if (instance != null && (instance.settingUp || instance.playing))
                return instance.controllers[0];

            foreach (InputDevice device in InputSystem.devices)
                if (IsSupported(device))
                    return device;

            return null;
        }
    }

    internal static bool SuppressMenuConfirm =>
        instance != null && (instance.confirmHandledFrame == Time.frameCount ||
            (instance.playing && !instance.reconnecting && instance.match != null &&
                instance.match.CurrentPhase == MatchManager.MatchPhase.Overview));

    internal static Button PreferredMenuButton =>
        instance != null && instance.panel.activeSelf
            ? (instance.startButton.isActiveAndEnabled && instance.startButton.interactable
                ? instance.startButton : instance.backButton)
            : null;

    internal static Button ModalBackButton =>
        instance != null && instance.panel.activeSelf ? instance.backButton : null;

    internal static void RegisterMenu(GameObject menu, Button button)
    {
        mainMenu = menu;
        localGameButton = button;
        button.onClick.AddListener(Open);
    }

    private static void Open()
    {
        if (instance == null)
        {
            var root = new GameObject("Local Game", typeof(RectTransform));
            DontDestroyOnLoad(root);
            instance = root.AddComponent<LocalGameSession>();
        }

        if (instance.playing)
            return;

        instance.openedFrame = Time.frameCount;
        instance.controllers[0] = MenuController;
        instance.settingUp = true;
        mainMenu.SetActive(false);
        instance.UpdatePanel("LOCAL GAME", "Press confirm on each controller to join.", "Back", true);
        instance.backButton.Select();
    }

    private void Awake()
    {
        font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        var canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 21000;
        var scaler = gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = .5f;
        gameObject.AddComponent<GraphicRaycaster>();

        var overlay = MakeImage("Local Game Panel", transform, new Color(.035f, .055f, .075f, .96f));
        overlay.rectTransform.anchorMin = Vector2.zero;
        overlay.rectTransform.anchorMax = Vector2.one;
        overlay.rectTransform.sizeDelta = Vector2.zero;
        panel = overlay.gameObject;
        heading = MakeText(panel.transform, "", 58, new Vector2(0, 265), new Vector2(1100, 85));
        instruction = MakeText(panel.transform, "", 32, new Vector2(0, 180), new Vector2(1100, 60));

        for (int i = 0; i < SlotCount; i++)
        {
            var card = MakeImage($"Player {i + 1} Slot", panel.transform, new Color(.13f, .23f, .34f));
            Place(card.rectTransform, new Vector2((i - 1.5f) * 270, 10), new Vector2(250, 205));
            MakeText(card.transform, $"PLAYER {i + 1}", 32, new Vector2(0, 49), new Vector2(220, 50));
            slotLabels[i] = MakeText(card.transform, "", 27, new Vector2(0, -36), new Vector2(218, 96));
        }

        startButton = MakeButton("Start Local Match Button", "Start Match", new Vector2(182, -202), StartMatch);
        backButton = MakeButton("Local Game Back Button", "Back", new Vector2(-182, -202), GoBack);
        panel.SetActive(false);
    }

    private void Update()
    {
        if (settingUp && Time.frameCount != openedFrame)
        {
            RemoveUnavailableControllers();
            if (controllers[0] == null)
                controllers[0] = FirstUnassignedController();
            JoinSetupControllers();
            RefreshSlots();
        }

        if (!playing || sceneLoader.IsReturningToMenu || match == null || !match.IsSpawned)
            return;

        if (match.CurrentPhase == MatchManager.MatchPhase.MatchFinished ||
            match.CurrentPhase == MatchManager.MatchPhase.Aborted)
        {
            if (reconnecting)
            {
                Resume();
                panel.SetActive(false);
            }
            return;
        }

        if (RemoveUnavailableControllers() && !reconnecting)
            PauseForControllers();

        if (reconnecting)
        {
            ReclaimControllers();
            RefreshSlots();
            return;
        }

        if (match.CurrentPhase == MatchManager.MatchPhase.Overview && match.MatchTime >= match.PhaseDeadline)
        {
            for (int slot = 0; slot < SlotCount; slot++)
                if (ConfirmControl(controllers[slot])?.wasPressedThisFrame == true)
                    match.ReadyLocalPlayer(slot);
        }
    }

    private void JoinSetupControllers()
    {
        if (controllers[0] != null && ConfirmControl(controllers[0])?.wasPressedThisFrame == true && !primaryJoined)
        {
            primaryJoined = true;
            confirmHandledFrame = Time.frameCount;
        }

        foreach (InputDevice device in InputSystem.devices)
        {
            if (!IsSupported(device) || Array.IndexOf(controllers, device) >= 0 ||
                ConfirmControl(device)?.wasPressedThisFrame != true)
                continue;

            int slot = Array.IndexOf(controllers, null, 1);
            if (slot < 0)
                break;
            controllers[slot] = device;
        }
    }

    private InputDevice FirstUnassignedController()
    {
        foreach (InputDevice device in InputSystem.devices)
            if (IsSupported(device) && Array.IndexOf(controllers, device) < 0)
                return device;
        return null;
    }

    private bool RemoveUnavailableControllers()
    {
        bool lostController = false;
        for (int slot = 0; slot < SlotCount; slot++)
        {
            InputDevice device = controllers[slot];
            if (device == null || (device.added && device.enabled))
                continue;

            controllers[slot] = null;
            waitForRelease[slot] = false;
            if (slot == 0)
                primaryJoined = false;
            if (fighters[slot] != null)
                fighters[slot].PairLocalController(null);
            lostController = true;
        }
        return lostController;
    }

    private void StartMatch()
    {
        if (!settingUp || !AllControllersJoined())
            return;

        host = FindFirstObjectByType<LANController>();
        sceneLoader = FindFirstObjectByType<SceneLoader>();
        if (host == null || sceneLoader == null || !host.StartLocalGame())
        {
            instruction.text = "Could not start the local host. Try again.";
            return;
        }

        match = FindFirstObjectByType<MatchManager>();
        playing = true;
        settingUp = false;
        Array.Clear(waitForRelease, 0, SlotCount);
        panel.SetActive(false);
        try
        {
            if (match != null && match.SpawnLocalFighters(this))
                return;
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
        }

        Debug.LogError("Could not initialize the four local fighters.");
        sceneLoader.ReturnToMenu();
    }

    internal void PairFighter(int slot, PlayerNetworkBridge fighter)
    {
        fighters[slot] = fighter;
        fighter.PairLocalController(controllers[slot]);
    }

    private void PauseForControllers()
    {
        reconnecting = true;
        previousTimeScale = Time.timeScale;
        previousAudioPause = AudioListener.pause;
        Time.timeScale = 0f;
        AudioListener.pause = true;
        foreach (PlayerNetworkBridge fighter in fighters)
            if (fighter != null)
                fighter.ClearBufferedInput();

        UpdatePanel("CONTROLLER DISCONNECTED", "Press confirm on a controller to reclaim the next missing slot.", "Return to Menu", false);
        backButton.Select();
    }

    private void ReclaimControllers()
    {
        foreach (InputDevice device in InputSystem.devices)
        {
            if (!IsSupported(device) || Array.IndexOf(controllers, device) >= 0 ||
                ConfirmControl(device)?.wasPressedThisFrame != true)
                continue;

            int slot = Array.IndexOf(controllers, null);
            if (slot < 0)
                break;

            controllers[slot] = device;
            waitForRelease[slot] = true;
            PairFighter(slot, fighters[slot]);
            confirmHandledFrame = Time.frameCount;
        }

        for (int slot = 0; slot < SlotCount; slot++)
        {
            if (controllers[slot] == null || (waitForRelease[slot] && ConfirmControl(controllers[slot])?.isPressed == true))
                return;

            waitForRelease[slot] = false;
        }

        Resume();
        panel.SetActive(false);
    }

    private void Resume()
    {
        if (!reconnecting)
            return;

        Time.timeScale = previousTimeScale;
        AudioListener.pause = previousAudioPause;
        reconnecting = false;
    }

    private bool AllControllersJoined()
    {
        if (!primaryJoined)
            return false;

        foreach (InputDevice device in controllers)
            if (device == null || !device.added || !device.enabled)
                return false;
        return true;
    }

    private void GoBack()
    {
        if (playing)
            sceneLoader.ReturnToMenu();
        else
            End();
    }

    internal static void End()
    {
        if (instance == null || (!instance.settingUp && !instance.playing))
            return;

        instance.Resume();
        if (instance.host != null)
            instance.host.EndLocalGame();
        Array.Clear(instance.controllers, 0, SlotCount);
        Array.Clear(instance.fighters, 0, SlotCount);
        Array.Clear(instance.waitForRelease, 0, SlotCount);
        instance.host = null;
        instance.match = null;
        instance.sceneLoader = null;
        instance.playing = false;
        instance.settingUp = false;
        instance.primaryJoined = false;
        instance.panel.SetActive(false);
        if (mainMenu != null)
        {
            mainMenu.SetActive(true);
            localGameButton.Select();
        }
    }

    private void OnDestroy()
    {
        Resume();
        if (instance == this)
            instance = null;
    }

    private void UpdatePanel(string title, string description, string back, bool setup)
    {
        heading.text = title;
        instruction.text = description;
        startButton.gameObject.SetActive(setup);
        backButton.GetComponentInChildren<Text>().text = back;
        Place((RectTransform)backButton.transform, new Vector2(setup ? -182 : 0, -202), new Vector2(340, 68));
        panel.SetActive(true);
        RefreshSlots();
    }

    private void RefreshSlots()
    {
        for (int i = 0; i < SlotCount; i++)
        {
            InputDevice device = controllers[i];
            slotLabels[i].text = device == null ? (settingUp ? "Press confirm to join" : "Reconnect controller") :
                settingUp && i == 0 && !primaryJoined ? "Press confirm to join" : device.displayName;
        }
        bool canStart = settingUp && AllControllersJoined();
        if (canStart && !startButton.interactable)
        {
            startButton.interactable = true;
            startButton.Select();
        }
        else
            startButton.interactable = canStart;
    }

    internal static bool IsRockCandy(Joystick joystick) =>
        joystick != null && joystick.description.product != null &&
        joystick.description.product.IndexOf("Rock Candy Wired Controller for Nintendo Switch", StringComparison.OrdinalIgnoreCase) >= 0;

    internal static ButtonControl ConfirmControl(InputDevice device) =>
        device is Gamepad gamepad ? gamepad.buttonSouth :
        device is Joystick joystick ? joystick.TryGetChildControl<ButtonControl>(IsRockCandy(joystick) ? "Button 2" : "Button 1") : null;

    private static bool IsSupported(InputDevice device) =>
        device.added && device.enabled && (device is Gamepad ||
            (device is Joystick joystick && ConfirmControl(device) != null &&
                joystick.TryGetChildControl<ButtonControl>(IsRockCandy(joystick) ? "Button 1" : "Button 3") != null &&
                joystick.TryGetChildControl<ButtonControl>("Button 4") != null));

    private Button MakeButton(string name, string label, Vector2 position, UnityEngine.Events.UnityAction callback)
    {
        var image = MakeImage(name, panel.transform, new Color(.19f, .32f, .49f));
        Place(image.rectTransform, position, new Vector2(340, 68));
        var button = image.gameObject.AddComponent<Button>();
        button.targetGraphic = image;
        button.onClick.AddListener(callback);
        MakeText(button.transform, label, 30, Vector2.zero, new Vector2(310, 58));
        return button;
    }

    private static Image MakeImage(string name, Transform parent, Color color)
    {
        var image = new GameObject(name, typeof(RectTransform), typeof(Image)).GetComponent<Image>();
        image.transform.SetParent(parent, false);
        image.color = color;
        return image;
    }

    private Text MakeText(Transform parent, string label, int size, Vector2 position, Vector2 dimensions)
    {
        var text = new GameObject("Label", typeof(RectTransform), typeof(Text)).GetComponent<Text>();
        text.transform.SetParent(parent, false);
        text.font = font;
        text.text = label;
        text.fontSize = size;
        text.alignment = TextAnchor.MiddleCenter;
        text.raycastTarget = false;
        Place(text.rectTransform, position, dimensions);
        return text;
    }

    private static void Place(RectTransform rect, Vector2 position, Vector2 dimensions)
    {
        rect.anchoredPosition = position;
        rect.sizeDelta = dimensions;
    }
}
