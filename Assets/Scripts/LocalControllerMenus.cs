#if !UNITY_SERVER || UNITY_EDITOR
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.Utilities;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>Local controller navigation for the existing menu event systems.</summary>
[DefaultExecutionOrder(-90)]
public sealed class LocalControllerMenus : MonoBehaviour
{
    private InputActionMap restrictedMap;
    private InputAction restrictedSubmit;
    private InputDevice restrictedController;
    private Keyboard restrictedKeyboard;
    private Mouse restrictedMouse;
    private readonly HashSet<InputAction> configured = new HashSet<InputAction>();
    private readonly HashSet<InputAction> configuredHat = new HashSet<InputAction>();
    private readonly Dictionary<InputActionAsset, bool> configuredPlayers = new Dictionary<InputActionAsset, bool>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Create()
    {
        InputSystem.RegisterProcessor<RockHatUp>("rockHatUp");
        InputSystem.RegisterProcessor<RockHatDown>("rockHatDown");
        InputSystem.RegisterProcessor<RockHatLeft>("rockHatLeft");
        InputSystem.RegisterProcessor<RockHatRight>("rockHatRight");
        if (FindFirstObjectByType<LocalControllerMenus>() != null) return;
        var root = new GameObject("Local controller menus");
        DontDestroyOnLoad(root);
        root.AddComponent<LocalControllerMenus>();
    }

    private void Update()
    {
        ConfigurePlayerController();
        EventSystem events = EventSystem.current;
        if (events == null || !events.isActiveAndEnabled) return;
        var input = events.GetComponent<InputSystemUIInputModule>();
        if (input == null || !input.isActiveAndEnabled) return;
        InputAction submit = input.submit?.action;
        InputAction move = input.move?.action;
        ConfigureSubmit(submit);
        ConfigureNavigate(move);
        ConfigureCancel(input.cancel?.action);

        bool restricted = LocalGameSession.RestrictMenuControllers;
        InputDevice primary = restricted ? LocalGameSession.MenuController : null;
        Gamepad gamepad = restricted ? primary as Gamepad : Gamepad.current;
        Joystick joystick = restricted ? primary as Joystick : Joystick.current;
        RestrictMenuInput(restricted ? move?.actionMap : null, restricted ? submit : null, primary);
        bool rock = LocalGameSession.IsRockCandy(joystick);
        if (rock) ConfigureHat(move, false);
        SetHatEnabled(move, rock);
        if (restricted && MenuPresentation.IsIntroActive) return;

        Button modalButton = LocalGameSession.PreferredMenuButton;
        if (modalButton == null && PausePressed(gamepad, joystick))
        {
            var settings = FindFirstObjectByType<LocalAudioSettingsUI>();
            if (settings != null) settings.Toggle();
            return;
        }

        if (BackPressed(gamepad, joystick) && TryGoBack()) return;

        bool confirm = LocalGameSession.ConfirmControl(restricted ? primary : joystick)?.wasPressedThisFrame == true;
        if (!confirm && !ControllerUsed(gamepad, joystick)) return;
        var selected = events.currentSelectedGameObject;
        if (modalButton != null && (selected == null || selected.transform.parent != modalButton.transform.parent))
        {
            modalButton.Select();
            return;
        }

        if (selected != null && selected.activeInHierarchy)
        {
            var selectable = selected.GetComponent<Selectable>();
            if (selectable != null && selectable.IsInteractable())
            {
                if (confirm && !LocalGameSession.SuppressMenuConfirm)
                    ExecuteEvents.Execute(selected, new BaseEventData(events), ExecuteEvents.submitHandler);
                return;
            }
        }

        // Don't capture controller input for gameplay just because Settings exists.
        bool inMenu = SceneManager.GetSceneByName("MainMenu").isLoaded;
        var match = FindFirstObjectByType<MatchManager>();
        bool ready = match != null && match.IsSpawned &&
            match.CurrentPhase == MatchManager.MatchPhase.Overview;
        bool results = match != null && match.IsSpawned &&
            (match.CurrentPhase == MatchManager.MatchPhase.RoundResults || match.CurrentPhase == MatchManager.MatchPhase.MatchFinished);
        if (!results)
            foreach (var item in FindObjectsByType<Button>(FindObjectsSortMode.None))
                if (item.name == "Return To Menu Button" && item.isActiveAndEnabled && item.IsInteractable()) { results = true; break; }
        if (!inMenu && !ready && !results) return;

        Selectable fallback = null;
        foreach (var item in FindObjectsByType<Selectable>(FindObjectsSortMode.None))
        {
            if (!(item is Button) || !item.isActiveAndEnabled || !item.IsInteractable()) continue;
            string name = item.name;
            if (name == "Ready Button" || name == "Join Online Button" || name == "Online Game Button" || name == "Return To Menu Button")
            { fallback = item; break; }
            if (fallback == null && name != "Settings button") fallback = item;
        }
        if (fallback != null) events.SetSelectedGameObject(fallback.gameObject);
    }

    private static bool BackPressed(Gamepad gamepad, Joystick joystick)
    {
        if (gamepad != null && gamepad.buttonEast.wasPressedThisFrame) return true;
        var right = joystick?.TryGetChildControl<ButtonControl>(LocalGameSession.IsRockCandy(joystick) ? "Button 3" : "Button 2");
        return right != null && right.wasPressedThisFrame;
    }

    private static bool TryGoBack()
    {
        Button back = LocalGameSession.ModalBackButton;
        if (back != null)
        {
            back.onClick.Invoke();
            return true;
        }

        var settings = FindFirstObjectByType<LocalAudioSettingsUI>();
        if (settings != null && settings.IsOpen) { settings.Close(); return true; }
        if (!SceneManager.GetSceneByName("MainMenu").isLoaded) return false;
        foreach (string name in new[] { "Close Controls Button", "Close Credits Button", "Close Attributions Button", "Join Back Button", "Back Button" })
        {
            foreach (var button in FindObjectsByType<Button>(FindObjectsSortMode.None))
            {
                if (button.name != name || !button.isActiveAndEnabled || !button.IsInteractable()) continue;
                button.onClick.Invoke();
                return true;
            }
        }
        return false;
    }

    private void ConfigureSubmit(InputAction action)
    {
        if (action == null || !configured.Add(action)) return;
        ReplaceBindings(action, "<Keyboard>/enter", "<Keyboard>/numpadEnter", "<Keyboard>/space", "<Gamepad>/buttonSouth");
    }

    private void ConfigureCancel(InputAction action)
    {
        if (action == null || !configured.Add(action)) return;
        // Controller Back is handled once by TryGoBack; avoid generic joystick
        // wildcard bindings treating every controller button as Cancel.
        ReplaceBindings(action, "<Keyboard>/escape");
    }

    private void ConfigureNavigate(InputAction action)
    {
        if (action == null || !configured.Add(action)) return;
        AddBindings(action, "<Gamepad>/leftStick", "<Joystick>/stick");
    }

    private void RestrictMenuInput(InputActionMap map, InputAction submit, InputDevice controller)
    {
        if (restrictedSubmit != submit)
        {
            SetGamepadSubmitEnabled(restrictedSubmit, true);
            restrictedSubmit = submit;
            SetGamepadSubmitEnabled(restrictedSubmit, false);
        }

        if (map == restrictedMap && controller == restrictedController &&
            Keyboard.current == restrictedKeyboard && Mouse.current == restrictedMouse)
            return;

        if (restrictedMap != null && restrictedMap != map)
            restrictedMap.devices = null;

        restrictedMap = map;
        restrictedController = controller;
        restrictedKeyboard = Keyboard.current;
        restrictedMouse = Mouse.current;

        if (map == null)
            return;

        var devices = new List<InputDevice>(3);
        if (restrictedKeyboard != null) devices.Add(restrictedKeyboard);
        if (restrictedMouse != null) devices.Add(restrictedMouse);
        if (controller != null) devices.Add(controller);
        map.devices = new ReadOnlyArray<InputDevice>(devices.ToArray());
    }

    private static void SetGamepadSubmitEnabled(InputAction submit, bool enabled)
    {
        if (submit == null)
            return;

        // ConfigureSubmit appends the sole enabled gamepad binding at the end.
        int index = submit.bindings.Count - 1;
        if (enabled) submit.RemoveBindingOverride(index);
        else submit.ApplyBindingOverride(index, new InputBinding { overridePath = "" });
    }

    private static void AddBindings(InputAction action, params string[] paths)
    {
        bool enabled = action.enabled;
        if (enabled) action.Disable();
        foreach (string path in paths)
        {
            bool found = false;
            foreach (var binding in action.bindings)
                if (!binding.isPartOfComposite && binding.path == path) { found = true; break; }
            if (!found) action.AddBinding(path);
        }
        if (enabled) action.Enable();
    }

    private static void ReplaceBindings(InputAction action, params string[] paths)
    {
        bool enabled = action.enabled;
        if (enabled) action.Disable();
        int count = action.bindings.Count;
        for (int i = 0; i < count; i++) action.ApplyBindingOverride(i, new InputBinding { overridePath = "" });
        foreach (string path in paths) action.AddBinding(path);
        if (enabled) action.Enable();
    }

    private static bool PausePressed(Gamepad gamepad, Joystick joystick)
    {
        if (gamepad != null && gamepad.startButton.wasPressedThisFrame) return true;
        var start = joystick?.TryGetChildControl<ButtonControl>(LocalGameSession.IsRockCandy(joystick) ? "Button 13" : "Button 10");
        return start != null && start.wasPressedThisFrame;
    }

    private static bool ControllerUsed(Gamepad gamepad, Joystick joystick)
    {
        if (gamepad != null && (gamepad.leftStick.ReadValue().sqrMagnitude > .25f ||
            gamepad.dpad.ReadValue().sqrMagnitude > .25f || gamepad.buttonSouth.wasPressedThisFrame)) return true;
        if (joystick == null) return false;
        if (joystick.stick.ReadValue().sqrMagnitude > .25f) return true;
        if (LocalGameSession.IsRockCandy(joystick))
        {
            var hat = joystick.TryGetChildControl<AxisControl>("Axis 8");
            if (hat != null && hat.ReadValue() >= -1.1f && hat.ReadValue() <= 1.1f) return true;
        }
        return LocalGameSession.ConfirmControl(joystick)?.wasPressedThisFrame == true;
    }

    private void ConfigurePlayerController()
    {
        foreach (var player in FindObjectsByType<PlayerInput>(FindObjectsSortMode.None))
        {
            if (!player.isActiveAndEnabled || player.actions == null) continue;
            Joystick joystick = null;
            foreach (var device in player.devices) if (device is Joystick found) { joystick = found; break; }
            if (joystick == null) continue;
            bool rock = LocalGameSession.IsRockCandy(joystick);
            if (configuredPlayers.TryGetValue(player.actions, out bool previous) && previous == rock) continue;
            configuredPlayers[player.actions] = rock;
            OverrideJoystick(player.actions.FindAction("Jump"), rock ? "Button 2" : "Button 1");
            OverrideJoystick(player.actions.FindAction("Punch"), rock ? "Button 1" : "Button 3");
            OverrideJoystick(player.actions.FindAction("Beast"), "Button 4");
            InputAction move = player.actions.FindAction("Move");
            if (rock) ConfigureHat(move, true);
            SetHatEnabled(move, rock);
        }
    }

    private static void OverrideJoystick(InputAction action, string control)
    {
        if (action == null) return;
        for (int i = 0; i < action.bindings.Count; i++)
            if (action.bindings[i].path != null && action.bindings[i].path.StartsWith("<Joystick>/Button "))
                action.ApplyBindingOverride(i, new InputBinding { overridePath = "<Joystick>/" + control });
    }

    private static void SetHatEnabled(InputAction action, bool enabled)
    {
        if (action == null) return;
        for (int i = 0; i < action.bindings.Count; i++)
        {
            var binding = action.bindings[i];
            if (binding.processors?.StartsWith("rockHat") != true)
                continue;
            if (enabled && binding.overridePath != null)
                action.RemoveBindingOverride(i);
            else if (!enabled && binding.overridePath == null)
                action.ApplyBindingOverride(i, new InputBinding { overridePath = "" });
        }
    }

    private void ConfigureHat(InputAction action, bool grouped)
    {
        if (action == null || !configuredHat.Add(action)) return;
        bool enabled = action.enabled;
        if (enabled) action.Disable();
        string group = grouped ? "Joystick" : null;
        action.AddCompositeBinding("2DVector")
            .With("Up", "<Joystick>/Axis 8", groups: group, processors: "rockHatUp")
            .With("Down", "<Joystick>/Axis 8", groups: group, processors: "rockHatDown")
            .With("Left", "<Joystick>/Axis 8", groups: group, processors: "rockHatLeft")
            .With("Right", "<Joystick>/Axis 8", groups: group, processors: "rockHatRight");
        if (enabled) action.Enable();
    }
}

// Rock Candy's unstandardized Web HID reports the D-pad as a hat axis;
// values above 1 are neutral, and the eight directions run from -1 to 1.
public sealed class RockHatUp : InputProcessor<float> { public override float Process(float v, UnityEngine.InputSystem.InputControl c) => v >= -1.1f && v < -.75f || v > .85f && v < 1.1f ? 1f : 0f; }
public sealed class RockHatRight : InputProcessor<float> { public override float Process(float v, UnityEngine.InputSystem.InputControl c) => v >= -.8f && v <= -.28f ? 1f : 0f; }
public sealed class RockHatDown : InputProcessor<float> { public override float Process(float v, UnityEngine.InputSystem.InputControl c) => v >= -.25f && v <= .3f ? 1f : 0f; }
public sealed class RockHatLeft : InputProcessor<float> { public override float Process(float v, UnityEngine.InputSystem.InputControl c) => v >= .3f && v <= .85f ? 1f : 0f; }
#endif
