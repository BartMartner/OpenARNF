using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

public class InputSystemPlayerInput : IPlayerInput
{
    private readonly int _id;
    private readonly InputActionAsset _actions;
    private readonly Dictionary<string, InputAction> _actionsByName = new();
    private readonly InputSystemBackend _backend;
    private readonly List<InputDevice> _devices = new();
    private readonly InputSystemRebinder _rebinder;
    private InputSystemKeyboard _keyboard;

    public InputSystemPlayerInput(InputSystemBackend backend, int id, InputActionAsset template, params string[] enabledMaps)
    {
        _backend = backend;
        _id = id;
        _actions = Object.Instantiate(template);
        _actions.name = template.name + " " + id;
        _actions.devices = new InputDevice[0];

        foreach (var action in _actions)
        {
            _actionsByName[action.name] = action;
        }

        _rebinder = new InputSystemRebinder(_actions, _actionsByName);

        foreach (var mapName in enabledMaps)
        {
            _actions.FindActionMap(mapName, true).Enable();
        }
    }

    public int id => _id;
    public IReadOnlyList<InputDevice> devices => _devices;

    public int gamepadCount
    {
        get
        {
            var count = 0;
            foreach (var device in _devices)
            {
                if (device is Gamepad) { count++; }
            }

            return count;
        }
    }

    public IKeyboardInput keyboard
    {
        get
        {
            var keyboards = _devices.Where(d => d is Keyboard).ToList();
            if (keyboards.Count == 0) { return null; }

            var current = (Keyboard)(_backend.GetLastUsedDevice(keyboards) ?? keyboards[0]);
            if (_keyboard == null || _keyboard.keyboard != current) { _keyboard = new InputSystemKeyboard(current); }
            return _keyboard;
        }
    }

    public InputDeviceKind lastActiveDeviceKind
    {
        get
        {
            var device = _backend.GetLastUsedDevice(_devices);
            return device == null ? InputDeviceKind.None : InputSystemBackend.ToKind(device);
        }
    }

    public string deviceName
    {
        get
        {
            var device = GetPromptDevice();
            return device == null ? null : InputSystemGlyphResolver.GetDeviceName(device);
        }
    }

    public void SetDevices(IEnumerable<InputDevice> devices)
    {
        var next = devices.ToList();
        _devices.Clear();
        _devices.AddRange(next);
        _actions.devices = _devices.ToArray();
    }

    public void AddDevice(InputDevice device)
    {
        if (_devices.Contains(device)) { return; }

        _devices.Add(device);
        _actions.devices = _devices.ToArray();
    }

    public void RemoveDevice(InputDevice device)
    {
        if (_devices.Remove(device)) { _actions.devices = _devices.ToArray(); }
    }

    public bool HasGamepad() => gamepadCount > 0;

    public InputAction FindAction(string action) => _actionsByName.TryGetValue(action, out var a) ? a : null;

    public bool GetButton(string action) => TryGet(action, out var a) && a.IsPressed();
    public bool GetButtonDown(string action) => TryGet(action, out var a) && a.WasPressedThisFrame();
    public bool GetButtonUp(string action) => TryGet(action, out var a) && a.WasReleasedThisFrame();
    public float GetAxis(string action) => TryGet(action, out var a) ? a.ReadValue<float>() : 0f;

    public bool GetAnyButton()
    {
        foreach (var device in _devices)
        {
            if (InputSystemBackend.AnyButton(device, false)) { return true; }
        }

        return false;
    }

    public bool GetAnyButtonDown()
    {
        foreach (var device in _devices)
        {
            if (InputSystemBackend.AnyButton(device, true)) { return true; }
        }

        return false;
    }

    public bool TryGetGlyph(string control, bool exactMatchOnly, out ControlGlyph glyph)
    {
        glyph = default;
        if (string.IsNullOrEmpty(control)) { return false; }
        if (!_actionsByName.TryGetValue(RebindableControls.GetActionName(control), out var action)) { return false; }
        if (exactMatchOnly && !action.enabled) { return false; }

        var device = GetPromptDevice();
        return device != null && InputSystemGlyphResolver.TryGetGlyph(device, action, control, exactMatchOnly, out glyph);
    }

    public bool isRebinding => _rebinder.isRebinding;

    public bool TryGetBindingGlyph(string control, InputDeviceKind device, out ControlGlyph glyph)
    {
        glyph = default;
        if (device != InputDeviceKind.Gamepad && device != InputDeviceKind.Keyboard) { return false; }
        if (!_rebinder.TryGetPath(control, device, out var path)) { return false; }

        return InputSystemGlyphResolver.TryBuildGlyph(path, device, GetGamepadSource(device), out glyph);
    }

    public bool TryGetStickGlyph(string control, out ControlGlyph glyph)
    {
        glyph = default;
        var path = _rebinder.FindStickPath(control);
        return path != null && InputSystemGlyphResolver.TryBuildGlyph(path, InputDeviceKind.Gamepad, GetGamepadSource(InputDeviceKind.Gamepad), out glyph);
    }

    public bool GetSticksSwapped(ControlCategory category) => _rebinder.GetSticksSwapped(category);
    public void SetSticksSwapped(ControlCategory category, bool swapped) => _rebinder.SetSticksSwapped(category, swapped);

    private InputDevice GetPromptDevice()
    {
        return _backend.GetLastUsedDevice(_devices.Where(d => d is Gamepad || d is Keyboard).ToList())
            ?? _devices.FirstOrDefault(d => d is Gamepad)
            ?? _devices.FirstOrDefault(d => d is Keyboard);
    }

    private InputDevice GetGamepadSource(InputDeviceKind device)
    {
        if (device != InputDeviceKind.Gamepad) { return null; }

        var gamepads = _devices.Where(d => d is Gamepad).ToList();
        return _backend.GetLastUsedDevice(gamepads) ?? gamepads.FirstOrDefault();
    }

    public void BeginRebind(string control, InputDeviceKind device, System.Action<RebindResult> onComplete) => _rebinder.Begin(control, device, onComplete);
    public RebindResult Bind(string control, InputDeviceKind device, string path) => _rebinder.Bind(control, device, path);
    public void CancelRebind() => _rebinder.Cancel();
    public void ClearBinding(string control, InputDeviceKind device) => _rebinder.Clear(control, device);
    public void ResetBindings() => _rebinder.ResetAll();

    public string SaveBindingOverrides() => _actions.SaveBindingOverridesAsJson();

    public void LoadBindingOverrides(string json)
    {
        _actions.RemoveAllBindingOverrides();
        if (!string.IsNullOrEmpty(json)) { _actions.LoadBindingOverridesFromJson(json); }
    }

    private bool TryGet(string action, out InputAction inputAction)
    {
        if (_actionsByName.TryGetValue(action, out inputAction)) { return true; }

        Debug.LogError("No input action named " + action);
        return false;
    }
}
