using System.Linq;
using UnityEngine;

[RequireComponent(typeof(SpriteRenderer))]
public class SetSpriteForControl : MonoBehaviour
{
    public string control;
    public int playerId = 0;
    private SpriteRenderer _spriteRenderer;

    public void Start()
    {
        SetSprite();
        GameInput.BindingsChanged += SetSprite;
    }

    public void SetSprite()
    {
        if (string.IsNullOrEmpty(control)) { return; }

        var p = GameInput.GetPlayer(playerId);
        if (!p.TryGetGlyph(control, false, out var glyph)) { return; }

        if (glyph.device == InputDeviceKind.Gamepad)
        {
            var text = GetComponentInChildren<TextMesh>();
            if (text)
            {
                Destroy(text.gameObject);
            }

            if (!glyph.sprite)
            {
                Debug.LogWarning("No glyph found for action " + control);
                return;
            }

            if (!_spriteRenderer)
            {
                _spriteRenderer = GetComponent<SpriteRenderer>();
            }

            _spriteRenderer.sprite = glyph.sprite;
            transform.rotation = Quaternion.identity;
        }
        else if (glyph.device == InputDeviceKind.Keyboard)
        {
            SetKeyboardText(glyph.keyName);
        }
    }

    public void SetKeyboardText(string name)
    {
        if (!_spriteRenderer)
        {
            _spriteRenderer = GetComponent<SpriteRenderer>();
        }

        var sprites = Resources.LoadAll<Sprite>("Sprites/UI/Buttons");
        var text = GetComponentInChildren<TextMesh>();

        if (name == "Up Arrow")
        {
            _spriteRenderer.sprite = sprites.FirstOrDefault((s) => s.name == "KeyUp");
            if(text) Destroy(text.gameObject);
        }
        else if (name == "Down Arrow")
        {
            _spriteRenderer.sprite = sprites.FirstOrDefault((s) => s.name == "KeyDown");
            if (text) Destroy(text.gameObject);
        }
        else if (name == "Left Arrow")
        {
            _spriteRenderer.sprite = sprites.FirstOrDefault((s) => s.name == "KeyLeft");
            if (text) Destroy(text.gameObject);
        }
        else if (name == "Right Arrow")
        {
            _spriteRenderer.sprite = sprites.FirstOrDefault((s) => s.name == "KeyRight");
            if (text) Destroy(text.gameObject);
        }
        else
        {
            if (name.Length == 1)
            {
                _spriteRenderer.sprite = sprites.FirstOrDefault((s) => s.name == "Key");
            }
            else if (name.Length <= 3)
            {
                _spriteRenderer.sprite = sprites.FirstOrDefault((s) => s.name == "KeyLarge");
            }
            else
            {
                _spriteRenderer.sprite = sprites.FirstOrDefault((s) => s.name == "KeyVeryLarge");
            }

            if (!text)
            {
                var textObject = new GameObject();
                textObject.name = "Text";
                textObject.transform.SetParent(transform);
                textObject.transform.localPosition = new Vector2(0.05f, 0.1f);
                text = textObject.AddComponent<TextMesh>();
            }

            var renderer = text.GetComponent<Renderer>();
            renderer.sortingLayerID = _spriteRenderer.sortingLayerID;
            renderer.sortingOrder = _spriteRenderer.sortingOrder + 1;
            text.alignment = TextAlignment.Center;
            text.anchor = TextAnchor.MiddleCenter;
            text.text = name;
            var font = Resources.Load<Font>("Fonts/uni0553-webfont");
            text.font = font;
            text.color = new Color(0,0,0, _spriteRenderer.color.a);
            renderer.material = font.material;
            text.transform.localRotation = Quaternion.identity;
            text.transform.localScale = new Vector3(0.075f, 0.075f, 1);

            text.fontSize = 100;
        }
    }

    public void OnDestroy()
    {
        GameInput.BindingsChanged -= SetSprite;
    }
}
