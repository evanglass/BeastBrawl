using System;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

[DefaultExecutionOrder(-100)]
public sealed class LocalGameSession : MonoBehaviour
{
    internal const int MaxPlayers = 4;
    internal static LocalGameSession Current { get; private set; }

    private sealed class Member
    {
        internal string Name;
        internal InputDevice Device;
        internal Mouse Mouse;
        internal PlayerNetworkBridge Fighter;
    }

    private readonly List<Member> members = new(MaxPlayers);
    private MatchManager match;
    private SceneLoader sceneLoader;
    private int setupLimit;
    private Action setupChanged;
    private Func<bool> canJoinDuringSetup;
    private int setupFrame;
    private int joinedDeviceFrame = -1;
    private bool paused;
    private bool matchStarted;
    private float previousTimeScale;
    private bool previousAudioPause;

    internal bool JoinedDeviceThisFrame => joinedDeviceFrame == Time.frameCount;
    internal int Count => members.Count;
    internal bool InMatch => match != null && match.IsSpawned;
    internal bool IsPaused => paused;
    internal bool CanLeaveBeforeFight => !matchStarted && match != null && match.IsLocalGame;
    internal bool WaitingForDevice => InMatch && members.Exists(member => !Available(member));
    internal bool RestrictNavigation => members.Count > 0 && (setupLimit != 0 || InMatch);
    internal InputDevice Primary => members.Count > 0 && Available(members[0]) ? members[0].Device : null;
    internal Mouse PrimaryMouse => Primary is Keyboard ? members[0].Mouse : null;

    private void Awake()
    {
        Current = this;
        sceneLoader = FindFirstObjectByType<SceneLoader>();
    }

    internal string NameAt(int index) => members[index].Name;
    internal void SetName(int index, string value) => members[index].Name = value;
    internal string DeviceLabel(int index) => Available(members[index])
        ? members[index].Device is Keyboard ? "Keyboard & Mouse" : members[index].Device.displayName
        : "Controller disconnected";
    internal bool HasMissingDevice => members.Exists(member => !Available(member));
    internal bool HasKeyboard => members.Exists(member => member.Device is Keyboard);
    internal static bool IsController(InputDevice device) => device is Gamepad or Joystick;

    internal void AssignPrimary(InputDevice menuDevice)
    {
        if (Count != 0 || InMatch) return;
        var mouse = menuDevice as Mouse ?? Mouse.current;
        var device = IsController(menuDevice) || menuDevice is Keyboard ? menuDevice : Keyboard.current;
        if (!Connected(device) && Connected(Gamepad.current)) device = Gamepad.current;
        if (!Connected(device)) return;
        members.Add(new Member { Device = device, Mouse = device is Keyboard ? mouse : null, Name = "Player 1" });
    }

    internal string[] Names()
    {
        var names = new string[members.Count];
        for (int i = 0; i < names.Length; i++) names[i] = members[i].Name.Trim();
        return names;
    }

    internal void Edit(int limit, Action changed, Func<bool> canJoin = null)
    {
        setupLimit = limit;
        setupChanged = changed;
        canJoinDuringSetup = canJoin;
        setupFrame = Time.frameCount;
    }

    internal void StopEditing()
    {
        setupLimit = 0;
        setupChanged = null;
        canJoinDuringSetup = null;
    }

    internal void AddKeyboard()
    {
        if (HasKeyboard || !Connected(Keyboard.current) || !Connected(Mouse.current)) return;
        if (TryAdd(Keyboard.current, Mouse.current)) setupChanged?.Invoke();
    }

    internal void Remove(int index)
    {
        if (InMatch || index <= 0 || index >= members.Count) return;
        members.RemoveAt(index);
        setupChanged?.Invoke();
    }

    private bool TryAdd(InputDevice device, Mouse mouse = null)
    {
        if (InMatch || members.Count >= setupLimit || Owns(device)) return false;
        joinedDeviceFrame = Time.frameCount;
        int number = members.Count + 1;
        while (members.Exists(member => member.Name == "Player " + number)) number++;
        members.Add(new Member { Device = device, Mouse = mouse, Name = "Player " + number });
        return true;
    }

    private bool Owns(InputDevice device) => members.Exists(member => member.Device == device || member.Mouse == device);

    private bool TryReplace(InputDevice device)
    {
        if (Owns(device)) return false;
        // A different controller can stand in for a missing controller, but never
        // takes over the keyboard slot just because its mouse was unplugged.
        var missing = members.Find(member => IsController(member.Device) && !Available(member));
        if (missing == null) return false;
        missing.Device = device;
        joinedDeviceFrame = Time.frameCount;
        return true;
    }

    internal bool CanEnter(int minimum, int maximum)
    {
        if (Count < minimum || Count > maximum) return false;
        return members.TrueForAll(member => Available(member) && MatchManager.ValidName(member.Name));
    }

    private void Update()
    {
        if (setupLimit != 0 && Time.frameCount != setupFrame && canJoinDuringSetup?.Invoke() != false)
        {
            bool changed = false;
            for (int i = members.Count - 1; i > 0; i--)
            {
                if (!Available(members[i]) || !ControllerBack(members[i].Device)) continue;
                members.RemoveAt(i);
                changed = true;
            }
            foreach (var device in InputSystem.devices)
            {
                if (!Connected(device) || !ControllerConfirm(device)) continue;
                changed |= TryReplace(device) || TryAdd(device);
            }
            if (changed) setupChanged?.Invoke();
        }

        if (sceneLoader?.ReturningToMenu == true) return;
        var network = NetworkManager.Singleton;
        if (network == null || !network.IsConnectedClient)
        {
            if (match != null) ClearMatch();
            return;
        }

        if (match == null) match = FindFirstObjectByType<MatchManager>();
        if (match == null || !match.IsSpawned) return;
        if (!match.HasPairedParty(network.LocalClientId))
        {
            if (paused || members.Exists(member => member.Fighter != null)) ClearMatch();
            else match = null;
            return;
        }

        bool hadMissingDevice = WaitingForDevice;
        if (hadMissingDevice)
        {
            foreach (var device in InputSystem.devices)
                if (Connected(device) && ControllerConfirm(device)) TryReplace(device);
        }

        for (int i = 0; i < members.Count; i++)
        {
            var member = members[i];
            var fighter = match.GetPartyFighter(network.LocalClientId, i);
            if (fighter != member.Fighter)
            {
                if (member.Fighter != null) member.Fighter.PairLocalDevice(null);
                member.Fighter = fighter;
            }

            bool available = Available(member);
            // Check the actual paired devices: returning controllers keep their slot, but
            // a replacement needs to be explicitly paired even if the fighter is unchanged.
            if (fighter != null && (available
                ? !fighter.IsPairedTo(member.Device, member.Mouse) : fighter.HasLocalInput))
                fighter.PairLocalDevice(available ? member.Device : null, member.Mouse);
        }

        matchStarted |= match.CurrentPhase >= MatchManager.MatchPhase.RoundCountdown;
        bool active = match.CurrentPhase >= MatchManager.MatchPhase.Overview &&
            match.CurrentPhase < MatchManager.MatchPhase.MatchFinished;
        if (match.IsLocalGame && active && WaitingForDevice) Pause();
        else Resume();

#if !UNITY_SERVER || UNITY_EDITOR
        if (FindFirstObjectByType<LocalAudioSettingsUI>()?.IsOpen == true) return;
#endif
        if (CanLeaveBeforeFight && LeaveBeforeFight())
            return;
        if (hadMissingDevice || WaitingForDevice) return;
        bool overview = match.CurrentPhase == MatchManager.MatchPhase.Overview &&
            match.MatchTime >= match.PhaseDeadline;
        for (int i = 0; i < members.Count; i++)
            if (overview && Confirm(members[i].Device)) match.ReadyPartyMemberRpc(i);
    }

    private bool LeaveBeforeFight()
    {
        if (sceneLoader == null) return false;
        bool left = false;
        for (int i = members.Count - 1; i > 0; i--)
        {
            var member = members[i];
            if (!Available(member) || !ControllerBack(member.Device)) continue;
            if (member.Fighter != null) member.Fighter.PairLocalDevice(null);
            members.RemoveAt(i);
            left = true;
        }
        // The advertised roster is fixed once the host creates its lobby.
        // Return to setup through the usual shutdown path with the remaining party.
        if (left) sceneLoader.ReturnToMenu();
        return left;
    }

    private void Pause()
    {
        if (paused) return;
        paused = true;
        previousTimeScale = Time.timeScale;
        previousAudioPause = AudioListener.pause;
        foreach (var member in members) member.Fighter?.ClearBufferedInput();
        Time.timeScale = 0f;
        AudioListener.pause = true;
    }

    private void Resume()
    {
        if (!paused) return;
        Time.timeScale = previousTimeScale;
        AudioListener.pause = previousAudioPause;
        paused = false;
    }

    internal void ClearMatch()
    {
        Resume();
        foreach (var member in members)
        {
            if (member.Fighter != null) member.Fighter.PairLocalDevice(null);
            member.Fighter = null;
        }
        matchStarted = false;
        match = null;
    }

    private void OnDestroy()
    {
        Resume();
        if (Current == this) Current = null;
    }

    private static bool Connected(InputDevice device) => device != null && device.added && device.enabled;

    private static bool Available(Member member) => Connected(member.Device) &&
        (member.Device is not Keyboard || Connected(member.Mouse));

    internal static bool ControllerBack(InputDevice device) => device switch
    {
        Gamepad pad => pad.buttonEast.wasPressedThisFrame,
        Joystick joystick => JoystickButton(joystick, IsRockCandy(joystick) ? 3 : 2),
        _ => false
    };

    private static bool JoystickButton(Joystick joystick, int number) =>
        joystick.TryGetChildControl<ButtonControl>("Button " + number)?.wasPressedThisFrame == true;

    internal static bool IsRockCandy(Joystick joystick) =>
        joystick?.description.product?.IndexOf("Rock Candy Wired Controller for Nintendo Switch",
            StringComparison.OrdinalIgnoreCase) >= 0;

    private static bool Confirm(InputDevice device) =>
        device is Keyboard keyboard ? keyboard.spaceKey.wasPressedThisFrame : ControllerConfirm(device);

    internal static bool ControllerConfirm(InputDevice device)
    {
        if (device is Gamepad gamepad) return gamepad.buttonSouth.wasPressedThisFrame;
        if (device is not Joystick joystick) return false;
        bool rock = IsRockCandy(joystick);
        return joystick.TryGetChildControl<ButtonControl>(rock ? "Button 2" : "Button 1")?.wasPressedThisFrame == true &&
            joystick.TryGetChildControl<ButtonControl>(rock ? "Button 1" : "Button 3") != null &&
            joystick.TryGetChildControl<ButtonControl>("Button 4") != null;
    }
}
