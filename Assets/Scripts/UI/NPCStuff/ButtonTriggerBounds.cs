using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

public class ButtonTriggerBounds : MonoBehaviour
{
    private readonly List<Player> _playersInside = new();
    private Player _player;
    /// <summary>The player who last submitted.</summary>
    public Player player => _player;
    private bool _buttonHintVisible;
    public SpriteRenderer buttonHint;
    private SetSpriteForControl _hintGlyph;
    private Player _hintPlayer;
    public UnityEvent onSubmit;
    private IEnumerator _buttonFadeIn;
    private IEnumerator _buttonFadeOut;

    protected virtual void Awake()
    {
        gameObject.layer = LayerMask.NameToLayer("PlayerOnly");
        buttonHint.color = Color.clear;   
        _hintGlyph = buttonHint.GetComponent<SetSpriteForControl>();
    }

    protected virtual IEnumerator Start()
    {
        yield return null;
        var text = buttonHint.GetComponentInChildren<TextMesh>();
        if (text) text.color = Color.clear;
    }

    // Update is called once per frame
    public void Update()
    {
        if(Time.timeScale == 0) return;

        _playersInside.RemoveAll(p => !p);

        Player hintPlayer = null;
        Player submitter = null;
        foreach (var p in _playersInside)
        {
            if (!CanSubmit(p)) continue;
            if (!hintPlayer) { hintPlayer = p; }
            if (!submitter && p.controller.GetButtonDown("SpecialMove")) { submitter = p; }
        }

        if (hintPlayer)
        {
            if (hintPlayer != _hintPlayer)
            {
                _hintPlayer = hintPlayer;
                _buttonHintVisible = false;
            }

            if (buttonHint && !_buttonHintVisible)
            {
                if (_hintGlyph)
                {
                    _hintGlyph.playerId = hintPlayer.controller.id;
                    _hintGlyph.SetSprite();
                }

                StopButtonCoroutines();
                _buttonFadeIn = ButtonHintFadeIn();
                StartCoroutine(_buttonFadeIn);
            }

            if (submitter)
            {
                _player = submitter;
                OnSubmit();
            }
        }
        else if (buttonHint && _buttonHintVisible)
        {
            FadeOut();
        }

        buttonHint.transform.rotation = Quaternion.identity;
    }

    private static bool CanSubmit(Player player)
    {
        var map = Automap.Of(player);
        return player.grounded && !player.teleporting &&
               player.GetComponent<PlayerSpecialMoves>().active == null &&
               !NPCDialogueManager.instance.dialogueActive &&
               (!map || !map.gridSelectMode);
    }

    public void StopButtonCoroutines()
    {
        if(_buttonFadeIn != null)
        {
            StopCoroutine(_buttonFadeIn);
            _buttonFadeIn = null;
        }

        if(_buttonFadeOut != null)
        {
            StopCoroutine(_buttonFadeOut);
            _buttonFadeOut = null;
        }
    }

    public virtual void OnSubmit() { if (onSubmit != null) { onSubmit.Invoke(); } }

    public void FadeOut()
    {
        StopButtonCoroutines();
        _buttonFadeOut = ButtonHintFadeOut();
        StartCoroutine(_buttonFadeOut);
    }

    private void OnTriggerEnter2D(Collider2D collision)
    {
        var player = collision.GetComponent<Player>();
        if (player && !_playersInside.Contains(player)) { _playersInside.Add(player); }
    }

    private void OnTriggerExit2D(Collider2D collision)
    {
        var player = collision.GetComponent<Player>();
        if (player && _playersInside.Remove(player) && _playersInside.Count == 0)
        {
            StopButtonCoroutines();
            if (buttonHint && gameObject.activeInHierarchy) { StartCoroutine(ButtonHintFadeOut()); }
        }
    }

    public IEnumerator ButtonHintFadeIn()
    {
        _buttonHintVisible = true;
        var text = buttonHint.GetComponentInChildren<TextMesh>();

        var timer = 0f;
        var startingColorHint = buttonHint.color;
        var startingTextColor = text ? text.color : Color.clear;
        var time = (1 -buttonHint.color.a) * 0.5f;
        while (timer < time)
        {
            timer += Time.unscaledDeltaTime;
            buttonHint.color = Color.Lerp(startingColorHint, Color.white, timer / time);
            if (text) text.color = Color.Lerp(startingTextColor, Color.black, timer / time);
            yield return null;
        }
        buttonHint.color = Color.white;
    }

    public IEnumerator ButtonHintFadeOut()
    {
        _buttonHintVisible = false;        

        var text = buttonHint.GetComponentInChildren<TextMesh>();

        var timer = 0f;
        var startingColorHint = buttonHint.color;
        var startingTextColor = text ? text.color : Color.clear;
        var time = (startingColorHint.a) * 0.5f;
        while (timer < time)
        {
            timer += Time.unscaledDeltaTime;
            buttonHint.color = Color.Lerp(startingColorHint, Color.clear, timer / time);
            if (text) text.color = Color.Lerp(startingTextColor, Color.clear, timer / time);
            yield return null;
        }
        buttonHint.color = Color.clear;
    }
}
