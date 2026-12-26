using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.Utilities;

public class InputSystemBackend : IInputBackend
{
    public const int PlayerCount = 4;
    private const string ActionsResource = "GameInputActions";

    private readonly Dictionary<InputDevice, double> _lastUsed = new();
    private InputSystemPlayerInput[] _players;
    private InputSystemPlayerInput _systemPlayer;
    private InputSystemDeviceAssignment _assignment;
    private InputSystemKeyboard _keyboard;
    private IDisposable _anyButtonSubscription;
    private bool _initialized;

    /// <summary>
    /// With domain reload off the backend outlives play mode, but the action assets it instantiated do not, so each
    /// play session starts from a new backend.
    /// </summary>
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Reset()
    {
        (GameInput.backend as InputSystemBackend)?.Shutdown();
        GameInput.backend = null;
    }

    private void Shutdown()
    {
        if (!_initialized) { return; }

        _anyButtonSubscription?.Dispose();
        InputSystem.onDeviceChange -= _assignment.OnDeviceChange;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterAssembliesLoaded)]
    private static void Register()
    {
        if (GameInput.backend == null) { GameInput.backend = new InputSystemBackend(); }
    }

    public IPlayerInput GetPlayer(int index)
    {
        Initialize();
        return index >= 0 && index < _players.Length ? _players[index] : null;
    }

    public IPlayerInput systemPlayer
    {
        get
        {
            Initialize();
            return _systemPlayer;
        }
    }

    public bool supportsKeyboard => Keyboard.current != null;

    public IKeyboardInput keyboard
    {
        get
        {
            var current = Keyboard.current;
            if (current == null) { return null; }
            if (_keyboard == null || _keyboard.keyboard != current) { _keyboard = new InputSystemKeyboard(current); }
            return _keyboard;
        }
    }

    public bool GetAnyButton()
    {
        foreach (var device in InputSystem.devices)
        {
            if (AnyButton(device, false)) { return true; }
        }

        return false;
    }

    public bool GetAnyButtonDown()
    {
        foreach (var device in InputSystem.devices)
        {
            if (AnyButton(device, true)) { return true; }
        }

        return false;
    }

    public void AssignPlayer1LastActiveController()
    {
        Initialize();
        _assignment.AssignPlayer1LastActiveDevice();
    }

    public void RestoreDefaultAssignments()
    {
        Initialize();
        _assignment.RestoreDefaultAssignments();
    }

    public bool ClaimPlayer2PressedController()
    {
        Initialize();
        return _assignment.ClaimPlayer2PressedDevice();
    }

    public void AssignSystemPlayerAllControllers()
    {
        Initialize();
        _assignment.AssignSystemPlayerAllDevices();
    }

    public void LoadBindings()
    {
        Initialize();
        ApplySavedBindings();
    }

    public void SaveBindings()
    {
        Initialize();
        var slot = SaveGameManager.activeSlot;
        if (slot == null) { return; }

        for (var i = 0; i < _players.Length; i++)
        {
            var json = _players[i].SaveBindingOverrides();
            if (string.IsNullOrEmpty(json))
            {
                slot.inputBindings.Remove(GetBindingsKey(i));
            }
            else
            {
                slot.inputBindings[GetBindingsKey(i)] = json;
            }
        }
    }

    public InputDevice GetLastUsedDevice(IReadOnlyList<InputDevice> devices)
    {
        InputDevice latest = null;
        var latestTime = double.MinValue;
        foreach (var device in devices)
        {
            if (_lastUsed.TryGetValue(device, out var time) && time > latestTime)
            {
                latest = device;
                latestTime = time;
            }
        }

        return latest;
    }

    public static InputDeviceKind ToKind(InputDevice device)
    {
        switch (device)
        {
            case Keyboard _: return InputDeviceKind.Keyboard;
            case Mouse _: return InputDeviceKind.Mouse;
            case Gamepad _: return InputDeviceKind.Gamepad;
            default: return InputDeviceKind.Other;
        }
    }

    public static bool AnyButton(InputDevice device, bool pressedThisFrame)
    {
        if (device is Keyboard keyboard)
        {
            if (!pressedThisFrame) { return keyboard.anyKey.isPressed; }

            foreach (var key in keyboard.allKeys)
            {
                if (key.wasPressedThisFrame) { return true; }
            }

            return false;
        }

        foreach (var control in device.allControls)
        {
            if (control is ButtonControl button && !button.synthetic &&
                (pressedThisFrame ? button.wasPressedThisFrame : button.isPressed))
            {
                return true;
            }
        }

        return false;
    }

    private void Initialize()
    {
        if (_initialized) { return; }
        _initialized = true;

        var template = Resources.Load<InputActionAsset>(ActionsResource);
        _players = new InputSystemPlayerInput[PlayerCount];
        for (var i = 0; i < PlayerCount; i++)
        {
            _players[i] = new InputSystemPlayerInput(this, i, template, "Default", "CoOp", "UI");
        }

        _systemPlayer = new InputSystemPlayerInput(this, 9999999, template, "UI");

        _anyButtonSubscription = InputSystem.onAnyButtonPress.Call(control => _lastUsed[control.device] = Time.realtimeSinceStartupAsDouble);
        _assignment = new InputSystemDeviceAssignment(this, _players, _systemPlayer);
        _assignment.AssignInitialDevices();
        InputSystem.onDeviceChange += _assignment.OnDeviceChange;
        ApplySavedBindings();
    }

    private void ApplySavedBindings()
    {
        var slot = SaveGameManager.activeSlot;
        for (var i = 0; i < _players.Length; i++)
        {
            string json = null;
            if (slot != null) { slot.inputBindings.TryGetValue(GetBindingsKey(i), out json); }
            _players[i].LoadBindingOverrides(json);
        }

        GameInput.NotifyBindingsChanged();
    }

    private static string GetBindingsKey(int playerIndex) => "player" + playerIndex;
}
