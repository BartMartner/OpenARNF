using UnityEngine;

/// <summary>On the ground. Every grounded state extends this and inherits jumping and landing.</summary>
public abstract class GroundedPState : PlayerState
{
    private const float k_LandingTime = 1 / 9f;
    private const int k_FramesAirborneToLand = 6;

    private int _framesAirborne;
    private bool _jumpBuffered;
    private float _landingTimer;

    /// <summary>Briefly after a hard landing the player cannot run or crouch.</summary>
    public bool justLanded => _landingTimer > 0;

    protected override bool onGround => true;
    protected override float runSpeed => justLanded ? 0 : player.maxSpeed;

    public override void OnEnter(Player player, PlayerState previous)
    {
        base.OnEnter(player, previous);
        if (previous is AirPState air)
        {
            _framesAirborne = air.framesAirborne;
            _jumpBuffered = air.landingJumpBuffered;
        }
        else if (previous is GroundedPState grounded)
        {
            _landingTimer = grounded._landingTimer;
        }
    }

    protected override PlayerState Exits() => base.Exits() ?? (player.grounded ? null : Airborne());

    /// <summary>The state to leave for once the ground has gone, or null to stay.</summary>
    protected virtual PlayerState Airborne() => new AirPState();

    public override PlayerState Act()
    {
        if (!jumpAllowed || !player.grounded) { return null; }

        ReadJump();
        ClampShortHop(jumpHeld);

        if (!jumpHeld) { _jumpBuffered = false; }
        return jumpPressed || _jumpBuffered ? Jump(false, 0) : null;
    }

    public override void Update()
    {
        HandleSpiderUnmorph();
        player.TickCombat();
        Land();
    }

    private void HandleSpiderUnmorph()
    {
        var active = specialMoves.active;
        if (player.spiderForm && input.absY > input.absX && input.y > 0.25f && (active == null || !active.supressMorph))
        {
            player.ToggleSpiderForm();
        }
    }

    private void Land()
    {
        if (_landingTimer > 0) { _landingTimer -= Time.deltaTime; }

        if (player.controller2D.bottomEdge.justTouched && !justLanded && _framesAirborne > k_FramesAirborneToLand)
        {
            player.animatorAudio.PlayOneShot(player.landingSound);
            if (player.controller2D.bottomEdge.angle == 0) { _landingTimer = k_LandingTime; }
        }

        _framesAirborne = 0;
        if (player.controller2D.CheckBottomCorners(true))
        {
            player.SetLastSafePosition();
        }
    }
}
