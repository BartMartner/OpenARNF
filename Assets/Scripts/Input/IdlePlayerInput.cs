using System;

/// <summary>A player's input with every button and axis released. Bindings still answer as the real input does.</summary>
public class IdlePlayerInput : IPlayerInput
{
    public readonly IPlayerInput held;

    public IdlePlayerInput(IPlayerInput held) { this.held = held; }

    public int id => held.id;
    public int gamepadCount => held.gamepadCount;
    public IKeyboardInput keyboard => held.keyboard;
    public InputDeviceKind lastActiveDeviceKind => held.lastActiveDeviceKind;
    public string deviceName => held.deviceName;

    public bool GetButton(string action) => false;
    public bool GetButtonDown(string action) => false;
    public bool GetButtonUp(string action) => false;
    public float GetAxis(string action) => 0;
    public bool GetAnyButton() => false;
    public bool GetAnyButtonDown() => false;

    public bool TryGetGlyph(string control, bool exactMatchOnly, out ControlGlyph glyph) => held.TryGetGlyph(control, exactMatchOnly, out glyph);
    public bool TryGetBindingGlyph(string control, InputDeviceKind device, out ControlGlyph glyph) => held.TryGetBindingGlyph(control, device, out glyph);
    public bool TryGetStickGlyph(string control, out ControlGlyph glyph) => held.TryGetStickGlyph(control, out glyph);

    public bool GetSticksSwapped(ControlCategory category) => held.GetSticksSwapped(category);
    public void SetSticksSwapped(ControlCategory category, bool swapped) => held.SetSticksSwapped(category, swapped);

    public bool isRebinding => held.isRebinding;
    public void BeginRebind(string control, InputDeviceKind device, Action<RebindResult> onComplete) => held.BeginRebind(control, device, onComplete);
    public void CancelRebind() => held.CancelRebind();
    public void ClearBinding(string control, InputDeviceKind device) => held.ClearBinding(control, device);
    public void ResetBindings() => held.ResetBindings();
}
