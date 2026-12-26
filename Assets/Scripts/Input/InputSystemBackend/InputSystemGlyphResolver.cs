using System.Collections.Generic;
using UnityEngine.InputSystem;

public static class InputSystemGlyphResolver
{
    private static readonly List<int> Slot = new();

    public static GamepadFamily GetFamily(InputDevice device)
    {
        var layout = device.layout;
        if (layout.Contains("DualShock") || layout.Contains("DualSense") || layout.Contains("PS4") || layout.Contains("PS5"))
        {
            return GamepadFamily.PlayStation;
        }

        if (layout.Contains("Switch") || layout.Contains("NPad") || layout.Contains("Joycon"))
        {
            return GamepadFamily.Switch;
        }

        return GamepadFamily.Xbox;
    }

    public static string GetDeviceName(InputDevice device)
    {
        if (device is Keyboard) { return "Keyboard"; }

        switch (GetFamily(device))
        {
            case GamepadFamily.PlayStation: return "PlayStation Controller";
            case GamepadFamily.Switch: return "Switch Controller";
            default: return device.layout.Contains("XInput") ? "Xbox Controller" : "Gamepad";
        }
    }

    /// <summary>
    /// Builds the glyph for the binding of a control on a device. With a pole control that has no direct binding,
    /// falls back to the first direct binding of the action unless exactMatchOnly is set.
    /// </summary>
    public static bool TryGetGlyph(InputDevice device, InputAction action, string control, bool exactMatchOnly, out ControlGlyph glyph)
    {
        var kind = device is Gamepad ? InputDeviceKind.Gamepad : InputDeviceKind.Keyboard;
        var path = FindPath(action, control, kind, exactMatchOnly);
        return TryBuildGlyph(path, kind, device, out glyph);
    }

    public static bool TryBuildGlyph(string path, InputDeviceKind kind, InputDevice device, out ControlGlyph glyph)
    {
        glyph = default;
        if (string.IsNullOrEmpty(path)) { return false; }

        var prefix = InputSystemBindingSlots.GetPrefix(kind);
        if (!path.StartsWith(prefix)) { return false; }

        glyph.device = kind;
        if (kind == InputDeviceKind.Gamepad)
        {
            var family = device != null ? GetFamily(device) : GamepadFamily.Xbox;
            var control = path.Substring(prefix.Length);
            glyph.sprite = GamepadGlyphSet.GetGlyph(family, control);
            if (!glyph.sprite) { glyph.keyName = GamepadGlyphSet.GetFallbackName(control); }
        }
        else
        {
            glyph.keyName = InputControlPath.ToHumanReadableString(path, InputControlPath.HumanReadableStringOptions.OmitDevice);
        }

        return true;
    }

    private static string FindPath(InputAction action, string control, InputDeviceKind kind, bool exactMatchOnly)
    {
        var group = InputSystemBindingSlots.GetGroup(kind);
        InputSystemBindingSlots.FindSlot(action, control, group, Slot);
        var path = InputSystemBindingSlots.FirstPath(action, Slot);
        if (path != null || exactMatchOnly || RebindableControls.GetPole(control) == ControlPole.None) { return path; }

        InputSystemBindingSlots.FindSlot(action, action.name, group, Slot);
        return InputSystemBindingSlots.FirstPath(action, Slot);
    }
}
