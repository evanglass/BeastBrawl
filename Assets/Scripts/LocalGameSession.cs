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
    private readonly PlayerVisual.Character[] characters =
    {
        PlayerVisual.Character.Eagle,
        PlayerVisual.Character.Bear,
        PlayerVisual.Character.Cougar,
        PlayerVisual.Character.Snake
    };
    private readonly bool[] waitForRelease = new bool[SlotCount];
    private LANController host;
    private MatchManager match;
    private SceneLoader sceneLoader;
    private LobbyUI lobby;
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

    internal static Button PreferredMenuButton => instance != null && instance.lobby != null
        ? instance.lobby.PreferredLocalButton : null;

    internal static Button ModalBackButton => instance != null && instance.lobby != null
        ? instance.lobby.LocalBackButton : null;

    internal bool IsSettingUp => settingUp;
    internal bool CanStart => settingUp && AllControllersJoined();
    internal bool HasController(int slot) => controllers[slot] != null && (slot != 0 || !settingUp || primaryJoined);
    internal PlayerVisual.Character GetCharacter(int slot) => characters[slot];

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
            var root = new GameObject("Local Game");
            DontDestroyOnLoad(root);
            instance = root.AddComponent<LocalGameSession>();
        }

        if (instance.playing)
            return;

        instance.lobby = FindFirstObjectByType<LobbyUI>();
        if (instance.lobby == null)
            return;

        instance.openedFrame = Time.frameCount;
        instance.controllers[0] = MenuController;
        for (int slot = 0; slot < SlotCount - 1; slot++)
        {
            int other = UnityEngine.Random.Range(slot, SlotCount);
            (instance.characters[slot], instance.characters[other]) =
                (instance.characters[other], instance.characters[slot]);
        }

        instance.settingUp = true;
        mainMenu.SetActive(false);
        instance.lobby.ShowLocalControllers(instance);
    }

    private void Update()
    {
        if (settingUp && Time.frameCount != openedFrame)
        {
            RemoveUnavailableControllers();
            if (controllers[0] == null)
                controllers[0] = FirstUnassignedController();
            JoinSetupControllers();
        }

        if (!playing || sceneLoader.IsReturningToMenu || match == null || !match.IsSpawned)
            return;

        if (match.CurrentPhase == MatchManager.MatchPhase.MatchFinished ||
            match.CurrentPhase == MatchManager.MatchPhase.Aborted)
        {
            if (reconnecting)
            {
                Resume();
                lobby.HideLocalControllers();
            }
            return;
        }

        if (RemoveUnavailableControllers() && !reconnecting)
            PauseForControllers();

        if (reconnecting)
        {
            ReclaimControllers();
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

    internal void StartMatch()
    {
        if (!settingUp || !AllControllersJoined())
            return;

        host = FindFirstObjectByType<LANController>();
        sceneLoader = FindFirstObjectByType<SceneLoader>();
        if (host == null || sceneLoader == null || !host.StartLocalGame())
        {
            lobby.ShowLocalStartError();
            return;
        }

        match = FindFirstObjectByType<MatchManager>();
        playing = true;
        settingUp = false;
        Array.Clear(waitForRelease, 0, SlotCount);
        lobby.HideLocalControllers();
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

        lobby.ShowLocalControllers(this);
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
        lobby.HideLocalControllers();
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

    internal void GoBack()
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
        if (instance.lobby != null)
            instance.lobby.HideLocalControllers();
        instance.lobby = null;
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
}
