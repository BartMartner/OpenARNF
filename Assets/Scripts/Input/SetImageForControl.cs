using System.Linq;
using UnityEngine;
using UnityEngine.UI;

[RequireComponent(typeof(Image))]
public class SetImageForControl : MonoBehaviour
{
    public string control;
    private Image _image;
    public bool useSystemPlayer;
    public int playerID = 0;
    public InputDeviceKind device;
    private static Sprite[] _keySprites;
    private Vector3 _defaultSize;

    /// <summary>Shows every player-owned control image under <paramref name="root"/> for <paramref name="player"/>'s devices.</summary>
    public static void ShowFor(GameObject root, Player player)
    {
        foreach (var image in root.GetComponentsInChildren<SetImageForControl>(true))
        {
            if (image.useSystemPlayer) continue;
            image.playerID = player.controller.id;
            image.SetImage();
        }
    }

    public void Start()
    {
        SetImage();
        if (PauseMenu.instance) { PauseMenu.instance.onHide += SetImage; }
    }

    public void SetImage()
    {
        if (string.IsNullOrEmpty(control)) { return; }

        var p = useSystemPlayer ? GameInput.systemPlayer : GameInput.GetPlayer(playerID);
        ControlGlyph glyph;
        if (device != InputDeviceKind.None)
        {
            if (!p.TryGetBindingGlyph(control, device, out glyph))
            {
                SetKeyboardText("---");
                return;
            }
        }
        else if (!p.TryGetGlyph(control, true, out glyph))
        {
            return;
        }

        if (glyph.device == InputDeviceKind.Gamepad)
        {
            var text = GetComponentInChildren<Text>();
            if (text)
            {
                Destroy(text.gameObject);
            }

            if (!glyph.sprite)
            {
                if (!string.IsNullOrEmpty(glyph.keyName))
                {
                    SetKeyboardText(glyph.keyName);
                    return;
                }

                Debug.LogWarning("No glyph found for action " + control);
                return;
            }

            if (!_image)
            {
                _image = GetComponent<Image>();
                _defaultSize = _image.rectTransform.sizeDelta;
            }
            else if (_defaultSize == Vector3.zero)
            {
                _defaultSize = _image.rectTransform.sizeDelta;
            }
            else
            {
                _image.rectTransform.sizeDelta = _defaultSize;
            }

            _image.sprite = glyph.sprite;
            transform.rotation = Quaternion.identity;
        }
        else if (glyph.device == InputDeviceKind.Keyboard)
        {
            SetKeyboardText(glyph.keyName);
        }
    }

    public void SetKeyboardText(string name)
    {
        if (!_image)
        {
            _image = GetComponent<Image>();
            _defaultSize = _image.rectTransform.sizeDelta;
        }
        else if (_defaultSize == Vector3.zero)
        {
            _defaultSize = _image.rectTransform.sizeDelta;
        }

        _keySprites ??= Resources.LoadAll<Sprite>("Sprites/UI/Buttons");
        var sprites = _keySprites;
        var text = GetComponentInChildren<Text>();
        Vector2 imageSize = _defaultSize;

        if (name == "Up Arrow")
        {
            _image.sprite = sprites.FirstOrDefault((s) => s.name == "KeyUp");
            if (text) Destroy(text.gameObject);
        }
        else if (name == "Down Arrow")
        {
            _image.sprite = sprites.FirstOrDefault((s) => s.name == "KeyDown");
            if (text) Destroy(text.gameObject);
        }
        else if (name == "Left Arrow")
        {
            _image.sprite = sprites.FirstOrDefault((s) => s.name == "KeyLeft");
            if (text) Destroy(text.gameObject);
        }
        else if (name == "Right Arrow")
        {
            _image.sprite = sprites.FirstOrDefault((s) => s.name == "KeyRight");
            if (text) Destroy(text.gameObject);
        }
        else
        {
            if (name.Length == 1)
            {
                _image.sprite = sprites.FirstOrDefault((s) => s.name == "Key");
            }
            else
            {
                var sprite = sprites.FirstOrDefault((s) => name.Length <= 3 ? s.name == "KeyLarge" : s.name == "KeyVeryLarge");
                _image.sprite = sprite;
                if (_defaultSize == Vector3.zero)
                {
                    imageSize = sprite.bounds.size * sprite.pixelsPerUnit;
                }
                else
                {
                    imageSize.x = _defaultSize.x * sprite.bounds.extents.x;
                }
                _image.rectTransform.sizeDelta = imageSize;
            }

            if (!text)
            {
                var textObject = new GameObject();
                textObject.name = "Text";
                textObject.transform.SetParent(transform);
                text = textObject.AddComponent<Text>();
                text.alignByGeometry = true;
            }

            text.alignment = TextAnchor.MiddleCenter;
            text.transform.localRotation = Quaternion.identity;
            
            var rectTransform = text.GetComponent<RectTransform>();
            rectTransform.anchoredPosition = Vector2.zero;
            rectTransform.sizeDelta = imageSize;
            rectTransform.localScale = Vector3.one;
            text.resizeTextMinSize = 0;
            text.resizeTextForBestFit = true;
            
            if(name == "Escape")
            {
                name = "Esc";
            }
            
            text.text = name;            
            text.font = Resources.Load<Font>("Fonts/uni0553-webfont");
            text.color = Color.black;
        }
    }


    private void OnDestroy()
    {
        if(PauseMenu.instance)
        {
            PauseMenu.instance.onHide -= SetImage;
        }
    }
}
