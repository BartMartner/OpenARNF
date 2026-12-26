using UnityEngine;
using UnityEngine.UI;

public class PressStartText : MonoBehaviour
{
    private Text _startText;
    private SetImageForControl _button;
    private IPlayerInput _controller;
    private InputDeviceKind _lastActive;

    private void Awake()
    {
        _controller = GameInput.systemPlayer;
        _startText = GetComponentInChildren<Text>();
        _button = GetComponentInChildren<SetImageForControl>();
        _lastActive = _controller.gamepadCount > 0 ? InputDeviceKind.Gamepad : InputDeviceKind.Keyboard;
        SetText();
    }

    private void Update()
    {
        if (_controller != null)
        {
            var lastActive = _controller.lastActiveDeviceKind;
            if (lastActive != InputDeviceKind.None && _lastActive != lastActive)
            {
                _lastActive = lastActive;
                SetText();
            }
        }
    }

    public void SetText()
    {       
        if (_lastActive == InputDeviceKind.Keyboard)
        {
            _startText.text = "Press Any Key";
            _startText.rectTransform.anchoredPosition = Vector2.zero;
            _button.gameObject.SetActive(false);
        }
        else
        {
            _startText.text = "Press";
            _startText.rectTransform.anchoredPosition = new Vector2(-8, 0);
            _button.gameObject.SetActive(true);
            _button.SetImage();
        }
    }
}
