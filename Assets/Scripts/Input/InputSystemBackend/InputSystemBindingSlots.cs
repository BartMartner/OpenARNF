using System.Collections.Generic;
using UnityEngine.InputSystem;

/// <summary>
/// Locates the bindings that make up one rebindable control on one kind of device. Bindings carry their
/// device in their binding group, so a slot that has been cleared can still be found.
/// </summary>
public static class InputSystemBindingSlots
{
    public const string KeyboardGroup = "Keyboard";
    public const string GamepadGroup = "Gamepad";
    public const string KeyboardPrefix = "<Keyboard>/";
    public const string GamepadPrefix = "<Gamepad>/";

    public static string GetGroup(InputDeviceKind device) => device == InputDeviceKind.Gamepad ? GamepadGroup : KeyboardGroup;
    public static string GetPrefix(InputDeviceKind device) => device == InputDeviceKind.Gamepad ? GamepadPrefix : KeyboardPrefix;

    public static void FindSlot(InputAction action, string control, string group, List<int> indexes)
    {
        indexes.Clear();
        var pole = RebindableControls.GetPole(control);
        var partName = pole == ControlPole.Negative ? "negative" : "positive";
        var bindings = action.bindings;
        for (var i = 0; i < bindings.Count; i++)
        {
            var binding = bindings[i];
            if (binding.groups != group) { continue; }

            if (pole == ControlPole.None)
            {
                if (!binding.isComposite && !binding.isPartOfComposite) { indexes.Add(i); }
            }
            else if (binding.isPartOfComposite && binding.name == partName)
            {
                indexes.Add(i);
            }
        }
    }

    /// <summary>
    /// For a gamepad stick bound to an axis action, the path of the stick direction that matches a pole,
    /// such as "&lt;Gamepad&gt;/rightStick/up" for the positive side of "&lt;Gamepad&gt;/rightStick/y".
    /// </summary>
    public static string FindStickDirectionPath(InputAction action, ControlPole pole)
    {
        if (pole == ControlPole.None) { return null; }

        var bindings = action.bindings;
        for (var i = 0; i < bindings.Count; i++)
        {
            var binding = bindings[i];
            if (binding.groups != GamepadGroup || binding.isComposite || binding.isPartOfComposite) { continue; }

            var path = binding.effectivePath;
            if (string.IsNullOrEmpty(path) || !path.Contains("Stick/")) { continue; }

            var positive = pole == ControlPole.Positive;
            if (path.EndsWith("/x")) { return path.Substring(0, path.Length - 1) + (positive ? "right" : "left"); }
            if (path.EndsWith("/y")) { return path.Substring(0, path.Length - 1) + (positive ? "up" : "down"); }
        }

        return null;
    }

    /// <summary>
    /// The index of the binding that drives an axis action from a gamepad stick, or -1.
    /// </summary>
    public static int FindStickBinding(InputAction action)
    {
        var bindings = action.bindings;
        for (var i = 0; i < bindings.Count; i++)
        {
            var binding = bindings[i];
            if (binding.groups == GamepadGroup && !binding.isComposite && !binding.isPartOfComposite &&
                !string.IsNullOrEmpty(binding.path) && binding.path.Contains("Stick/"))
            {
                return i;
            }
        }

        return -1;
    }

    public static string FirstPath(InputAction action, List<int> indexes)
    {
        foreach (var index in indexes)
        {
            var path = action.bindings[index].effectivePath;
            if (!string.IsNullOrEmpty(path)) { return path; }
        }

        return null;
    }
}
