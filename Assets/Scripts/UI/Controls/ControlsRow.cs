using UnityEngine;
using UnityEngine.UI;

public class ControlsRow : MonoBehaviour
{
    private static readonly Color Unselected = new(0.6f, 0.6f, 0.6f, 1f);
    private static readonly Color StickColor = new(1f, 1f, 1f, 0.5f);
    private const float SelectedScale = 1.2f;

    public Text label;
    public ControlsSlot keyboardSlot;
    public ControlsSlot gamepadSlot;
    public Image stickGlyph;
    public Text value;

    public RebindableControl control { get; private set; }
    public bool isToggle { get; private set; }

    public void Setup(RebindableControl rebindable, bool showKeyboard)
    {
        control = rebindable;
        isToggle = false;
        label.text = rebindable.label;
        keyboardSlot.gameObject.SetActive(showKeyboard);
        gamepadSlot.gameObject.SetActive(rebindable.gamepadAssignable);
        stickGlyph.gameObject.SetActive(true);
        value.gameObject.SetActive(false);
    }

    public void SetupToggle(string text)
    {
        control = null;
        isToggle = true;
        label.text = text;
        keyboardSlot.gameObject.SetActive(false);
        gamepadSlot.gameObject.SetActive(false);
        stickGlyph.gameObject.SetActive(false);
        value.gameObject.SetActive(true);
    }

    public void SetToggleValue(bool on)
    {
        value.text = on ? "On" : "Off";
    }

    public ControlsSlot GetSlot(InputDeviceKind device) => device == InputDeviceKind.Keyboard ? keyboardSlot : gamepadSlot;

    public void Refresh(int playerIndex)
    {
        if (isToggle) { return; }

        if (keyboardSlot.gameObject.activeSelf) { keyboardSlot.Show(control.control, playerIndex, InputDeviceKind.Keyboard); }
        if (gamepadSlot.gameObject.activeSelf) { gamepadSlot.Show(control.control, playerIndex, InputDeviceKind.Gamepad); }

        var hasStick = GameInput.GetPlayer(playerIndex).TryGetStickGlyph(control.control, out var glyph) && glyph.sprite;
        stickGlyph.enabled = hasStick;
        if (hasStick)
        {
            stickGlyph.sprite = glyph.sprite;
            stickGlyph.color = StickColor;
        }
    }

    public void SetSelected(bool selected)
    {
        label.color = selected ? Color.white : Unselected;
        if (isToggle)
        {
            value.color = selected ? Color.white : Unselected;
            value.transform.localScale = selected ? Vector3.one * SelectedScale : Vector3.one;
        }

        if (!selected)
        {
            keyboardSlot.SetSelected(false);
            gamepadSlot.SetSelected(false);
        }
    }
}
