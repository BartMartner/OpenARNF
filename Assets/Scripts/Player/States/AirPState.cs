using UnityEngine;

/// <summary>How an airborne arc starts: a jump of the player's own, or a launch.</summary>
public struct Takeoff
{
    public float velocityY;
    /// <summary>How long the rise ignores the jump button and carries on to full height.</summary>
    public float uncuttableTime;
    /// <summary>Air jumps used once the arc starts; null keeps the count from the previous state.</summary>
    public int? airJumps;
}

/// <summary>
/// Airborne, for the whole arc: rising from a jump or a launch, or falling. Every airborne state extends this and
/// inherits its air bookkeeping.
/// </summary>
public class AirPState : PlayerState
{
    private const float k_MinAirControl = 0.45f;

    private readonly Takeoff? _takeoff;
    protected int airJumps;
    protected float hoverTimer;
    protected float uncuttableTime;
    private float _airControl = 1;

    /// <param name="takeoff">Null for an arc that just carries on, such as walking off a ledge.</param>
    public AirPState(Takeoff? takeoff = null)
    {
        _takeoff = takeoff;
    }

    public int framesAirborne { get; private set; }
    /// <summary>Jump was pressed close above the floor and is still held, so it fires on landing.</summary>
    public bool landingJumpBuffered { get; protected set; }
    /// <summary>Carried upward by a takeoff that has not yet turned into a fall.</summary>
    public bool rising { get; protected set; }

    protected virtual float airControlDecay => 0.5f;

    /// <summary>Whether touching the ground ends the arc.</summary>
    protected virtual bool canLand => falling;

    protected virtual bool hovers => player.canHover && airJumps >= player.maxAirJumps && hoverTimer > 0;

    public override void OnEnter(Player player, PlayerState previous)
    {
        base.OnEnter(player, previous);
        if (previous is AirPState air)
        {
            airJumps = air.airJumps;
            hoverTimer = air.hoverTimer;
            _airControl = air._airControl;
            framesAirborne = air.framesAirborne;
            landingJumpBuffered = air.landingJumpBuffered;
            rising = air.rising;
            uncuttableTime = air.uncuttableTime;
        }
        else
        {
            hoverTimer = player.hoverTime;
        }

        if (_takeoff is not { } takeoff) { return; }
        velocity.y = takeoff.velocityY;
        uncuttableTime = takeoff.uncuttableTime;
        if (takeoff.airJumps.HasValue) { airJumps = takeoff.airJumps.Value; }
        rising = true;
    }

    protected override PlayerState Exits() => base.Exits() ?? (player.grounded && canLand ? Land() : null);

    protected virtual GroundedPState Land() => wantsCrouch ? new CrouchPState() : new StandPState();

    public override PlayerState Act()
    {
        if (uncuttableTime > 0)
        {
            uncuttableTime = player.controller2D.topEdge.touching ? 0 : uncuttableTime - Time.deltaTime;
        }

        if (rising && canLand)
        {
            rising = false;
            uncuttableTime = 0;
        }

        if (!jumpAllowed) { return null; }

        ReadJump();
        if (hovers && jumpPressed) { return new HoverPState(); }

        ClampShortHop(jumpHeld || uncuttableTime > 0);
        return Jumps();
    }

    /// <summary>The jumps this arc allows once the short hop is settled.</summary>
    protected virtual PlayerState Jumps() => jumpsOpen ? AirJump() : null;

    /// <summary>A rise that can still be cut short only jumps again with an air jump to spend.</summary>
    protected bool jumpsOpen => canLand || airJumps < player.maxAirJumps;

    protected PlayerState AirJump()
    {
        var edges = player.controller2D;
        var nearFloor = edges.bottomEdge.near && uncuttableTime <= 0;
        var ceilingBlocks = edges.topEdge.touching && !edges.bottomEdge.touching;
        if (!jumpHeld) { landingJumpBuffered = false; }
        if (!jumpPressed || ceilingBlocks) { return null; }

        if (player.maxAirJumps > 0 && (airJumps < player.maxAirJumps || nearFloor))
        {
            landingJumpBuffered = false;
            return Jump(true, airJumps + 1);
        }

        if (nearFloor) { landingJumpBuffered = true; }
        return null;
    }

    public override void Update()
    {
        player.TickCombat();
        framesAirborne++;
    }

    protected override float runSpeed => onGround ? player.maxSpeed : player.maxSpeed * _airControl;

    public override void FixedUpdate()
    {
        if (!player.grounded && _airControl > k_MinAirControl)
        {
            _airControl -= Time.fixedDeltaTime * airControlDecay;
        }

        base.FixedUpdate();
    }
}
