using UnityEngine;

public abstract class PlayerSpecialMovement : ScriptableObject
{
    protected Player _player;
    protected PlayerStats _stats;
    protected PlayerSpecialMoves _specialMoves;
    protected PlayerItems _items;
    protected AnimatorAudio _animatorAudio;
    protected int _priority;
    public int priorty => _priority;

    protected bool _allowAttack;
    public bool allowAttack => _allowAttack;

    protected bool _allowJumping;
    public bool allowJumping => _allowJumping;

    protected bool _allowSpinJumping = true;
    public bool allowSpinJumping => _allowSpinJumping;

    protected bool _allowKnockback;
    public bool allowKnockback => _allowKnockback;

    protected bool _allowCrouching;
    public bool allowCrouching => _allowCrouching;

    protected bool _allowMovement;
    public bool allowMovement => _allowMovement;

    protected bool _allowTurning = true;
    public bool allowTurning => _allowTurning;

    protected bool _allowDeceleration = true;
    public bool allowDeceleration => _allowDeceleration;

    protected bool _allowGravity = true;
    public bool allowGravity => _allowGravity;

    protected bool _supressMorph = false;
    public bool supressMorph => _supressMorph;

    protected bool _complete;
    public bool complete => _complete;

    /// <summary>
    /// A ScriptableObject cannot GetComponent, so the player resolves these once here and subclasses
    /// use them directly rather than reaching back through _player each time.
    /// </summary>
    public virtual void Initialize(Player player)
    {
        _player = player;
        _stats = player.GetComponent<PlayerStats>();
        _specialMoves = player.GetComponent<PlayerSpecialMoves>();
        _items = player.GetComponent<PlayerItems>();
        _animatorAudio = player.GetComponent<AnimatorAudio>();
    }

    public abstract bool TryToActivate();

    /// <summary>Shrinks the player into a move's own collider, standing rather than crouched or spinning.</summary>
    protected void SetLowShape(Vector2 offset, Vector2 size)
    {
        if (_player.crouching || _player.spinJumping) { _player.SetState(new StandPState()); }
        _player.SetShape(new BodyShape(offset, size));
    }

    /// <summary>Back to the body's collider at the end of a move, snapped to the floor, crouched if down is held.</summary>
    protected void StandUpFromLowShape()
    {
        _player.SetShape(_player.bodyShape);
        var position = _player.transform.position;
        position.y += _player.gravityFlipped ? -2 : 2;
        _player.transform.position = position;
        _player.controller2D.Move(-_player.transform.up * 2);

        var x = Mathf.Sin(_player.GetXAxis() * Mathf.PI * 0.5f);
        var y = _player.GetYAxis();
        var crouch = y < -0.1f && Mathf.Abs(y) - Mathf.Abs(x) > 0.1f;
        _player.SetState(crouch ? new CrouchPState(true) : new StandPState());
    }

    public abstract void DeathStop();

    public abstract void OnPause();

    public abstract void OnUnpause();
}
