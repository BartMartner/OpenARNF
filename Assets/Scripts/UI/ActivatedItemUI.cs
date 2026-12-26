using UnityEngine;
using UnityEngine.UI;

public class ActivatedItemUI : MonoBehaviour
{
    public Image icon;
    public Image xButton;
    private Image _background;
    public Player player;
    private Player _itemsOwner;
    private PlayerItems _items;
    private InputDeviceKind _glyphDevice;
    private bool _glyphStale;

    public void Start()
    {
        _background = GetComponent<Image>();
        GameInput.BindingsChanged += MarkGlyphStale;
    }

    private void OnDestroy() => GameInput.BindingsChanged -= MarkGlyphStale;

    private void MarkGlyphStale() => _glyphStale = true;

    private void Update ()
    {
        if (player)
        {
            if (_itemsOwner != player)
            {
                _itemsOwner = player;
                _items = player.GetComponent<PlayerItems>();
                _glyphStale = true;
            }

            //the glyph follows the device the player last touched
            var device = player.controller.lastActiveDeviceKind;
            if (_glyphStale || device != _glyphDevice)
            {
                _glyphStale = false;
                _glyphDevice = device;
                SetImageForControl.ShowFor(xButton.gameObject, player);
            }

            if (_items.activatedItem)
            {
                _background.enabled = true;
                icon.gameObject.SetActive(true);
                icon.sprite = _items.activatedItem.icon;
                xButton.gameObject.SetActive(_items.activatedItem.Usable());
            }
            else
            {
                xButton.gameObject.SetActive(false);
                _background.enabled = false;
                icon.gameObject.SetActive(false);
            }
        }
	}
}