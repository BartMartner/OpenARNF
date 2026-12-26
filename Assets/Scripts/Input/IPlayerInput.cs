using System;
using System.Collections.Generic;
using UnityEngine;

public enum InputDeviceKind
{
    None,
    Keyboard,
    Mouse,
    Gamepad,
    Other
}

public struct ControlGlyph
{
    public InputDeviceKind device;
    public Sprite sprite;
    public string keyName;
}

public enum RebindOutcome
{
    Bound,
    Cancelled
}

public struct RebindResult
{
    public RebindOutcome outcome;
    public List<string> clearedControls;
}

public interface IKeyboardInput
{
    bool GetKey(KeyCode key);
    bool GetKeyDown(KeyCode key);
    void GetKeysDown(List<KeyCode> keys);
}

public interface IPlayerInput
{
    int id { get; }
    int gamepadCount { get; }
    IKeyboardInput keyboard { get; }
    InputDeviceKind lastActiveDeviceKind { get; }

    /// <summary>The display name of the controller or keyboard the player is using, or null without one.</summary>
    string deviceName { get; }

    bool GetButton(string action);
    bool GetButtonDown(string action);
    bool GetButtonUp(string action);
    float GetAxis(string action);
    bool GetAnyButton();
    bool GetAnyButtonDown();

    /// <summary>
    /// Finds the binding of a control on the device the player last used. Returns false when nothing is bound.
    /// With exactMatchOnly, only active bindings that bind the control directly are considered.
    /// </summary>
    bool TryGetGlyph(string control, bool exactMatchOnly, out ControlGlyph glyph);

    /// <summary>
    /// Finds the binding of a control on one kind of device. Returns false when the control is unbound on it.
    /// </summary>
    bool TryGetBindingGlyph(string control, InputDeviceKind device, out ControlGlyph glyph);

    /// <summary>
    /// The stick that drives a control, for display: the matching stick direction for the two halves of an axis
    /// action, or the whole stick for a control that is driven by one.
    /// </summary>
    bool TryGetStickGlyph(string control, out ControlGlyph glyph);

    bool GetSticksSwapped(ControlCategory category);
    void SetSticksSwapped(ControlCategory category, bool swapped);

    bool isRebinding { get; }

    /// <summary>
    /// Listens for the next press on the given kind of device and binds it to the control, clearing any other
    /// control in the same category that was bound to it. onComplete reports which controls were cleared.
    /// </summary>
    void BeginRebind(string control, InputDeviceKind device, Action<RebindResult> onComplete);
    void CancelRebind();
    void ClearBinding(string control, InputDeviceKind device);
    void ResetBindings();
}
