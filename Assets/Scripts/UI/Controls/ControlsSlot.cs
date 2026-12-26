using System.Collections;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// One binding cell of the controls screen: the glyph for a control on one kind of device.
/// </summary>
public class ControlsSlot : MonoBehaviour
{
    private static readonly Color Unselected = new(0.6f, 0.6f, 0.6f, 1f);
    private static readonly Color Flash = new(1f, 0.15f, 0.15f, 1f);
    private const float FlashDuration = 1f;
    private const float SelectedScale = 1.2f;

    public Button button;
    public Image glyphImage;
    public SetImageForControl glyph;
    public Text listeningText;

    private Coroutine _flash;
    private bool _flashing;
    private bool _selected;

    public void Show(string control, int playerIndex, InputDeviceKind device)
    {
        SetListening(false);
        glyph.control = control;
        glyph.playerID = playerIndex;
        glyph.device = device;
        glyph.SetImage();
    }

    public void SetSelected(bool selected)
    {
        _selected = selected;
        transform.localScale = selected ? Vector3.one * SelectedScale : Vector3.one;
        ApplyColor(1f);
    }

    public void SetListening(bool listening)
    {
        listeningText.gameObject.SetActive(listening);
        glyphImage.enabled = !listening;
        foreach (var text in glyph.GetComponentsInChildren<Text>(true))
        {
            if (text != listeningText) { text.enabled = !listening; }
        }
    }

    public void StartFlash()
    {
        if (_flash != null) { StopCoroutine(_flash); }
        _flashing = true;
        _flash = StartCoroutine(FlashRoutine());
    }

    private IEnumerator FlashRoutine()
    {
        var timer = 0f;
        while (timer < FlashDuration)
        {
            timer += Time.unscaledDeltaTime;
            ApplyColor(Mathf.Clamp01(timer / FlashDuration));
            yield return null;
        }

        _flashing = false;
        _flash = null;
        ApplyColor(1f);
    }

    private void ApplyColor(float flashProgress)
    {
        var baseColor = _selected ? Color.white : Unselected;
        glyphImage.color = _flashing ? Color.Lerp(Flash, baseColor, flashProgress) : baseColor;
    }

    private void OnDisable()
    {
        _flash = null;
        _flashing = false;
    }
}
