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
        internal InputDevice LastDevice;
        internal PlayerNetworkBridge Fighter;
    }

    private readonly List<Member> members = new(MaxPlayers);
    private MatchManager match;
    private SceneLoader sceneLoader;
    private int setupLimit;
    private Action setupChanged;
    private int setupFrame;
    private int joinedDeviceFrame = -1;
    private bool paused;
    private float previousTimeScale;
    private bool previousAudioPause;

    internal bool JoinedDeviceThisFrame => joinedDeviceFrame == Time.frameCount;
    internal int Count => members.Count;
    internal bool InMatch => match != null && match.IsSpawned;
    internal bool IsPaused => paused;
    internal bool WaitingForDevice => InMatch && members.Exists(member => !Available(member.Device));
    internal bool RestrictNavigation => members.Count > 0 && (setupLimit != 0 || InMatch);
    internal InputDevice Primary => members.Count > 0 ? members[0].Device : null;

    private void Awake()
    {
        Current = this;
        sceneLoader = FindFirstObjectByType<SceneLoader>();
    }

    internal string NameAt(int index) => members[index].Name;
    internal void SetName(int index, string value) => members[index].Name = value;
    internal string DeviceLabel(int index) => members[index].Device?.displayName ?? "Disconnected";

    internal string[] Names()
    {
        var names = new string[members.Count];
        for (int i = 0; i < names.Length; i++) names[i] = members[i].Name.Trim();
        return names;
    }

    internal void Edit(int limit, Action changed)
    {
        setupLimit = limit;
        setupChanged = changed;
        setupFrame = Time.frameCount;
    }

    internal void StopEditing()
    {
        setupLimit = 0;
        setupChanged = null;
    }

    internal void AddKeyboard()
    {
        if (Keyboard.current != null && Mouse.current != null) Add(Keyboard.current);
    }

    internal void Remove(int index)
    {
        if (InMatch) return;
        members.RemoveAt(index);
        setupChanged?.Invoke();
    }

    private void Add(InputDevice device)
    {
        if (InMatch || members.Count >= setupLimit || members.Exists(member => member.Device == device)) return;
        joinedDeviceFrame = Time.frameCount;
        members.Add(new Member { Device = device, LastDevice = device, Name = "Player " + (members.Count + 1) });
        setupChanged?.Invoke();
    }

    internal bool CanEnter(int minimum, int maximum)
    {
        if (Count < minimum || Count > maximum) return false;
        return members.TrueForAll(member => Available(member.Device) && MatchManager.ValidName(member.Name));
    }

    private void Update()
    {
        if (setupLimit != 0 && Time.frameCount != setupFrame)
        {
            foreach (var device in InputSystem.devices)
            {
                if (!ControllerConfirm(device)) continue;
                var missing = members.Find(member => !Available(member.Device));
                if (missing != null && !members.Exists(member => member.Device == device))
                {
                    joinedDeviceFrame = Time.frameCount;
                    missing.Device = missing.LastDevice = device;
                    setupChanged?.Invoke();
                }
                else Add(device);
                break;
            }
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

        for (int i = 0; i < members.Count; i++)
        {
            var member = members[i];
            if (member.Device != null && !Available(member.Device))
            {
                member.Fighter?.PairLocalDevice(null);
                member.Device = null;
            }

            var fighter = match.GetPartyFighter(network.LocalClientId, i);
            if (fighter == member.Fighter) continue;
            if (member.Fighter != null) member.Fighter.PairLocalDevice(null);
            member.Fighter = fighter;
            fighter?.PairLocalDevice(Available(member.Device) ? member.Device : null);
        }

        bool waiting = WaitingForDevice;
        if (waiting)
        {
            foreach (var device in InputSystem.devices)
            {
                if (!Available(device) || !Confirm(device) || members.Exists(member => member.Device == device)) continue;
                var member = members.Find(candidate => !Available(candidate.Device) && candidate.LastDevice == device)
                    ?? members.Find(candidate => !Available(candidate.Device));
                member.Device = member.LastDevice = device;
                member.Fighter?.PairLocalDevice(device);
                break;
            }
        }

        bool active = match.CurrentPhase >= MatchManager.MatchPhase.Overview &&
            match.CurrentPhase < MatchManager.MatchPhase.MatchFinished;
        if (match.IsLocalGame && active && WaitingForDevice) Pause();
        else Resume();

        if (!waiting && match.CurrentPhase == MatchManager.MatchPhase.Overview && match.MatchTime >= match.PhaseDeadline)
        {
            for (int i = 0; i < members.Count; i++)
                if (Confirm(members[i].Device)) match.ReadyPartyMemberRpc(i);
        }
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
        foreach (var member in members) member.Fighter = null;
        match = null;
    }

    private void OnDestroy()
    {
        Resume();
        if (Current == this) Current = null;
    }

    private static bool Available(InputDevice device) => device != null && device.added && device.enabled &&
        (device is not Keyboard || Mouse.current != null && Mouse.current.enabled);

    private static bool Confirm(InputDevice device) =>
        device is Keyboard keyboard ? keyboard.spaceKey.wasPressedThisFrame : ControllerConfirm(device);

    internal static bool ControllerConfirm(InputDevice device)
    {
        if (device is Gamepad gamepad) return gamepad.buttonSouth.wasPressedThisFrame;
        if (device is not Joystick joystick) return false;
        bool rock = joystick.description.product?.IndexOf("Rock Candy Wired Controller for Nintendo Switch",
            StringComparison.OrdinalIgnoreCase) >= 0;
        return joystick.TryGetChildControl<ButtonControl>(rock ? "Button 2" : "Button 1")?.wasPressedThisFrame == true &&
            joystick.TryGetChildControl<ButtonControl>(rock ? "Button 1" : "Button 3") != null &&
            joystick.TryGetChildControl<ButtonControl>("Button 4") != null;
    }
}
