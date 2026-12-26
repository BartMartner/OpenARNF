using System.Collections;
using UnityEngine;

/// <summary>
/// Drives the _FlashColor and _FlashAmount shader properties across every sprite under this object,
/// which is how anything in the game tints itself - damage flashes, status effect tints, charge
/// pulses, the item collect rainbow.
///
/// A default colour and amount sit underneath the flashes: <see cref="SetDefaultFlashColor"/> is what
/// a status effect uses to hold a tint, and every flash returns to it when it finishes.
/// </summary>
public class Flasher : MonoBehaviour
{
    //public because a few places tint one renderer directly rather than the whole set
    public static readonly int FlashColor = Shader.PropertyToID("_FlashColor");
    public static readonly int FlashAmount = Shader.PropertyToID("_FlashAmount");

    //left empty, every SpriteRenderer under this object is used
    [SerializeField] private SpriteRenderer[] _renderers;

    public SpriteRenderer[] renderers => _renderers;

    /// <summary>The first sprite under this object, which is the body of whatever this is.</summary>
    public SpriteRenderer mainRenderer => _renderers is { Length: > 0 } ? _renderers[0] : null;

    private bool _flashing;
    public bool flashing => _flashing;

    private Color _defaultFlashColor = Color.white;
    private float _defaultFlashAmount;

    /// <summary>
    /// Resolved in Awake rather than Start because Damageable and its subclasses read
    /// <see cref="mainRenderer"/> from their own Start, and Start order between components is not
    /// defined. Every Awake runs before any Start.
    /// </summary>
    private void Awake()
    {
        if (_renderers == null || _renderers.Length == 0)
        {
            _renderers = GetComponentsInChildren<SpriteRenderer>(true);
        }
    }

    private void SetFlashColor(Color color, float amount)
    {
        if (_renderers == null)
        {
            Debug.LogWarning(gameObject.name + " Flasher has null _renderers Array");
            return;
        }

        for (var i = 0; i < _renderers.Length; i++)
        {
            var renderer = _renderers[i];
            if (renderer != null)
            {
                renderer.material.SetColor(FlashColor, color);
                renderer.material.SetFloat(FlashAmount, amount);
            }
        }
    }

    /// <summary>
    /// The tint a flash returns to. Applied immediately unless a flash is running, which would
    /// otherwise fight it for the frame.
    /// </summary>
    public void SetDefaultFlashColor(Color color, float amount)
    {
        if (_renderers == null)
        {
            Debug.LogWarning(gameObject.name + " Flasher has null _renderers Array");
            return;
        }

        _defaultFlashColor = color;
        _defaultFlashAmount = amount;

        if (!flashing) { SetFlashColor(color, amount); }
    }

    public void StartFlash(int flashes, float time, Color color, float amount, bool fade)
    {
        if (fade)
        {
            StartCoroutine(FadeFlash(flashes, time, color, amount));
        }
        else
        {
            StartCoroutine(Flash(flashes, time, color, amount));
        }
    }

    public IEnumerator FadeColor(float time, Color color, float amount, bool to)
    {
        if (_renderers == null || _renderers.Length == 0)
        {
            yield break;
        }

        _flashing = true;

        var timer = 0f;
        while (timer < time)
        {
            timer += Time.deltaTime;
            SetFlashColor(color, to ? Mathf.Lerp(0, amount, timer / time) : Mathf.Lerp(amount, 0, timer / time));
            yield return null;
        }
    }

    protected virtual IEnumerator FadeFlash(int flashes, float time, Color color, float amount)
    {
        if (_renderers == null || _renderers.Length == 0)
        {
            yield break;
        }

        _flashing = true;
        var flashCounter = 0;

        while (flashCounter < flashes)
        {
            flashCounter++;
            var timer = 0f;
            while (timer < time)
            {
                timer += Time.deltaTime;
                SetFlashColor(color, Mathf.Lerp(amount, 0, timer / time));
                yield return null;
            }
        }

        StopFlash();
    }

    protected virtual IEnumerator Flash(int flashes, float time, Color color, float amount)
    {
        if (_renderers == null || _renderers.Length == 0)
        {
            yield break;
        }

        _flashing = true;
        var flashCounter = 0;

        while (flashCounter < flashes)
        {
            flashCounter++;
            SetFlashColor(color, amount);
            yield return new WaitForSeconds(time * 0.5f);
            SetFlashColor(_defaultFlashColor, _defaultFlashAmount);
            yield return new WaitForSeconds(time * 0.5f);
        }

        StopFlash();
    }

    public virtual void StartMultiColorFlash(float timePerFlash, Color32[] colors, float amount, bool fade)
    {
        StartCoroutine(MultiColorFlash(timePerFlash, colors, amount, fade));
    }

    protected virtual IEnumerator MultiColorFlash(float timePerFlash, Color32[] colors, float amount, bool fade)
    {
        if (_renderers == null || _renderers.Length == 0)
        {
            yield break;
        }

        _flashing = true;

        foreach (var color in colors)
        {
            //fade picks Flash, not FadeFlash - the opposite sense to StartFlash above. Every caller
            //passes true, so multi colour flashes blink rather than fade. Left as it is deliberately.
            if (fade)
            {
                yield return StartCoroutine(Flash(1, timePerFlash, color, amount));
            }
            else
            {
                yield return StartCoroutine(FadeFlash(1, timePerFlash, color, amount));
            }
        }

        StopFlash();
    }

    /// <summary>
    /// Sets the tint straight away, outside any flash. The colour is only written when there is an
    /// amount to show it at, so fading to nothing does not change the hue on the way down.
    /// </summary>
    public void SetFlash(Color color, float amount)
    {
        if (_renderers == null) { return; }

        foreach (var renderer in _renderers)
        {
            if (renderer == null) { continue; }
            if (amount > 0) { renderer.material.SetColor(FlashColor, color); }
            renderer.material.SetFloat(FlashAmount, amount);
        }
    }

    /// <summary>
    /// Clears the flag without touching the tint or stopping a running flash, for a respawn that
    /// resets everything anyway.
    /// </summary>
    public void ClearFlashing()
    {
        _flashing = false;
    }

    public void StopFlash()
    {
        SetFlashColor(_defaultFlashColor, _defaultFlashAmount);
        _flashing = false;
    }
}
