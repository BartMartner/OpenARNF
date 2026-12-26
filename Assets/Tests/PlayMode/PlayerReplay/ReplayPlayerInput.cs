#if UNITY_EDITOR
using System;
using System.Collections.Generic;

/// <summary>
/// Plays a recording back as a player's input. With no recording it is an idle controller. A strict input
/// records every action it was asked for that the recording does not carry. With a live source, each new frame is
/// sampled from it into the recording first, so the game reads exactly what gets saved.
/// </summary>
public class ReplayPlayerInput : IPlayerInput
{
    private readonly PlayerReplayRecording _recording;
    private readonly bool _strict;
    private readonly IPlayerInput _live;

    public int frame = -1;
    public readonly HashSet<string> misses = new();

    public ReplayPlayerInput(int id, PlayerReplayRecording recording = null, bool strict = false, IPlayerInput live = null)
    {
        this.id = id;
        _recording = recording;
        _strict = strict;
        _live = live;
    }

    public void Advance()
    {
        frame++;
        if (_live == null || frame < _recording.frames) return;

        var axes = new float[PlayerReplayRecording.axisChannels.Length];
        for (var i = 0; i < axes.Length; i++) axes[i] = _live.GetAxis(PlayerReplayRecording.axisChannels[i]);
        var buttons = new bool[PlayerReplayRecording.buttonChannels.Length];
        for (var i = 0; i < buttons.Length; i++) buttons[i] = _live.GetButton(PlayerReplayRecording.buttonChannels[i]);
        _recording.Append(axes, buttons);
    }

    public int id { get; }
    public int gamepadCount => _recording != null ? 1 : 0;
    public IKeyboardInput keyboard => null;
    public InputDeviceKind lastActiveDeviceKind => InputDeviceKind.Gamepad;
    public string deviceName => null;

    public bool GetButton(string action) => ButtonAt(frame, action);
    public bool GetButtonDown(string action) => ButtonAt(frame, action) && !ButtonAt(frame - 1, action);
    public bool GetButtonUp(string action) => !ButtonAt(frame, action) && ButtonAt(frame - 1, action);

    public float GetAxis(string action)
    {
        if (_recording == null) return 0;
        var index = PlayerReplayRecording.AxisIndex(action);
        if (index < 0)
        {
            Miss(action);
            return 0;
        }

        return _recording.Axis(frame, index);
    }

    public bool GetAnyButton() => AnyButton(frame);
    public bool GetAnyButtonDown() => AnyButton(frame) && !AnyButton(frame - 1);

    private bool AnyButton(int f)
    {
        if (_recording == null) return false;
        for (var i = 0; i < PlayerReplayRecording.buttonChannels.Length; i++)
        {
            if (_recording.Button(f, i)) return true;
        }

        return false;
    }

    private bool ButtonAt(int f, string action)
    {
        if (_recording == null) return false;
        var index = PlayerReplayRecording.ButtonIndex(action);
        if (index < 0)
        {
            Miss(action);
            return false;
        }

        return _recording.Button(f, index);
    }

    private void Miss(string action)
    {
        if (_strict) misses.Add(action);
    }

    public bool TryGetGlyph(string control, bool exactMatchOnly, out ControlGlyph glyph)
    {
        glyph = default;
        return false;
    }

    public bool TryGetBindingGlyph(string control, InputDeviceKind device, out ControlGlyph glyph)
    {
        glyph = default;
        return false;
    }

    public bool TryGetStickGlyph(string control, out ControlGlyph glyph)
    {
        glyph = default;
        return false;
    }

    public bool GetSticksSwapped(ControlCategory category) => false;
    public void SetSticksSwapped(ControlCategory category, bool swapped) { }
    public bool isRebinding => false;
    public void BeginRebind(string control, InputDeviceKind device, Action<RebindResult> onComplete) { }
    public void CancelRebind() { }
    public void ClearBinding(string control, InputDeviceKind device) { }
    public void ResetBindings() { }
}
#endif
