#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

/// <summary>
/// Virtual devices for driving players from an Editor playtest. A device given to a player becomes their only
/// device, and presses go through the Input System as a real device's would, so bindings, device kinds and glyphs
/// all apply. Presses are named by input action; a negative value presses the negative side of an axis.
/// </summary>
public class PlaytestInput : MonoBehaviour
{
    private static PlaytestInput _instance;

    private readonly Dictionary<int, InputDevice> _devices = new();
    private readonly Dictionary<InputDevice, Dictionary<InputControl, float>> _held = new();
    private readonly List<InputControl> _released = new();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Reset() => _instance = null;

    private static PlaytestInput instance
    {
        get
        {
            if (_instance) { return _instance; }

            var go = new GameObject(nameof(PlaytestInput));
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<PlaytestInput>();
            return _instance;
        }
    }

    public static Gamepad GiveGamepad(int player) => (Gamepad)Give(player, InputSystem.AddDevice<Gamepad>("PlaytestGamepad" + player));
    public static Keyboard GiveKeyboard(int player) => (Keyboard)Give(player, InputSystem.AddDevice<Keyboard>("PlaytestKeyboard" + player));

    public static void Press(int player, string action, int frames = 1, float value = 1f)
    {
        var (device, control, written) = Find(player, action, value);
        instance.StartCoroutine(instance.PressFor(device, control, written, frames));
    }

    public static void Hold(int player, string action, float value = 1f)
    {
        var (device, control, written) = Find(player, action, value);
        instance.Set(device, control, written);
    }

    public static void Release(int player, string action, float value = 1f)
    {
        var (device, control, _) = Find(player, action, value);
        instance.Set(device, control, 0f);
    }

    public static void RemoveAll()
    {
        if (_instance) { _instance.RemoveDevices(); }
    }

    private static InputDevice Give(int player, InputDevice device)
    {
        for (var i = 0; i < InputSystemBackend.PlayerCount; i++) { Player(i).RemoveDevice(device); }

        var self = instance;
        if (self._devices.TryGetValue(player, out var old)) { self.Remove(old); }

        Player(player).SetDevices(new[] { device });
        self._devices[player] = device;
        self._held[device] = new Dictionary<InputControl, float>();
        GameInput.NotifyDevicesChanged();
        GameInput.NotifyBindingsChanged();
        return device;
    }

    private static InputSystemPlayerInput Player(int player) =>
        GameInput.GetPlayer(player) as InputSystemPlayerInput ?? throw new InvalidOperationException("Playtest input needs the Input System backend");

    /// <summary>The control the player's binding for the action reads on their virtual device, and the value to write to it.</summary>
    private static (InputDevice, InputControl, float) Find(int player, string action, float value)
    {
        if (!instance._devices.TryGetValue(player, out var device))
        {
            throw new InvalidOperationException($"Player {player} has no playtest device; call GiveGamepad or GiveKeyboard first");
        }

        var inputAction = Player(player).FindAction(action) ?? throw new ArgumentException("No input action named " + action);
        var side = value < 0 ? "negative" : "positive";
        InputControl part = null;
        foreach (var binding in inputAction.bindings)
        {
            if (binding.isComposite) { continue; }

            var control = InputControlPath.TryFindControl(device, binding.effectivePath);
            if (control == null) { continue; }
            if (!binding.isPartOfComposite) { return (device, control, value); }
            if (part == null && binding.name == side) { part = control; }
        }

        if (part != null) { return (device, part, 1f); }
        throw new ArgumentException($"{action} has no {(value < 0 ? "negative " : "")}binding on {device.name}");
    }

    private IEnumerator PressFor(InputDevice device, InputControl control, float value, int frames)
    {
        Set(device, control, value);
        for (var i = 0; i < Mathf.Max(1, frames); i++) { yield return null; }
        Set(device, control, 0f);
    }

    private void Set(InputDevice device, InputControl control, float value) => _held[device][control] = value;

    /// <summary>
    /// Events queued from outside the player loop (an Editor callback) reach the Editor's input state, not the
    /// game's, so state is queued here. It is sent every frame while held, which also outlasts a focus-change reset.
    /// </summary>
    private void Update()
    {
        foreach (var (device, held) in _held)
        {
            if (held.Count == 0 || !device.added) { continue; }

            using (StateEvent.From(device, out var eventPtr))
            {
                foreach (var (control, value) in held) { control.WriteValueFromObjectIntoEvent(eventPtr, value); }
                InputSystem.QueueEvent(eventPtr);
            }

            _released.Clear();
            foreach (var (control, value) in held) { if (value == 0f) { _released.Add(control); } }
            foreach (var control in _released) { held.Remove(control); }
        }
    }

    private void Remove(InputDevice device)
    {
        _held.Remove(device);
        if (device.added) { InputSystem.RemoveDevice(device); }
    }

    private void RemoveDevices()
    {
        foreach (var device in _devices.Values) { Remove(device); }
        _devices.Clear();
    }

    private void OnDestroy() => RemoveDevices();
}
#endif
