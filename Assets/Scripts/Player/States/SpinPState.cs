using UnityEngine;

/// <summary>
/// Curled up in a spin for the whole arc, with the smaller spin collider. Only a spin clings to walls, and on the
/// ground it keeps rolling through a gap too low to stand in.
/// </summary>
public class SpinPState : AirPState
{
    private const float k_WallJumpReach = 0.3f;
    private const float k_Height = 1.75f;
    private static readonly int SpinJumping = Animator.StringToHash("SpinJumping");

    private PlayerAttack _attack;

    public SpinPState(Takeoff? takeoff = null) : base(takeoff) { }

    /// <summary>Against a wall with jump released: the next press wall jumps.</summary>
    public bool onWall { get; private set; }

    protected override BodyShape shape => new(Vector2.zero, new Vector2(player.bodyShape.size.x, k_Height));

    /// <summary>How far the standing collider's centre sits above the spin's, with the feet planted.</summary>
    private Vector2 landOffset
    {
        get
        {
            var body = player.bodyShape;
            return new Vector2(0, (body.size.y - k_Height) * 0.5f - body.offset.y);
        }
    }

    protected override float deceleration => 0.075f;
    protected override float airControlDecay => 0;
    protected override bool spinsOnJump => true;
    protected override bool hovers => !onWall && base.hovers;

    protected override bool canLand => falling && (input.absX < 0.1f || player.CanStand(landOffset));

    public override void OnEnter(Player player, PlayerState previous)
    {
        base.OnEnter(player, previous);
        if (previous is SpinPState spin)
        {
            onWall = spin.onWall;
            _attack = spin._attack;
            return;
        }

        _attack = player.GetComponent<PlayerAttack>();
        player.onSpinJumpStart?.Invoke();
        player.animator.SetBool(SpinJumping, true);
    }

    public override void OnExit(PlayerState next)
    {
        if (next is SpinPState) { return; }
        player.onSpinJumpEnd?.Invoke();
        player.animator.SetBool(SpinJumping, false);
    }

    protected override GroundedPState Land() => roomToStand ? base.Land() : new CrouchPState(true);

    public override PlayerState Act() => _attack.uncurlsSpin ? Uncurl() : base.Act();

    private PlayerState Uncurl() => roomToStand ? new AirPState() : new CrouchPState(true);

    protected override PlayerState Jumps()
    {
        if (aimCancels) { return new AirPState(); }
        if (!jumpsOpen) { return null; }

        var edges = player.controller2D;
        var wallDistance = edges.leftEdge.distance;
        var pushing = (player.facing == Direction.Right && input.x > 0) || (player.facing == Direction.Left && input.x < 0);
        var againstWall = wallDistance is > 0 and < k_WallJumpReach && pushing;
        var wallJump = onWall && againstWall && jumpHeld;
        onWall = againstWall && !jumpHeld && (onWall || PlayerManager.instance.allowWallJump);

        var next = AirJump();
        if (next == null && !wallJump) { return null; }

        onWall = false;
        if (next != null) { return next; }

        landingJumpBuffered = false;
        return Jump(true, airJumps);
    }

    /// <summary>Aiming uncurls a spin, where there is room to.</summary>
    private bool aimCancels
    {
        get
        {
            if (aiming.Resolve(input.x, input.y, moving, player.grounded, input.lockPosition) == 0) { return false; }
            return player.CanStand(player.controller2D.collisions.above ? -landOffset : Vector2.zero);
        }
    }

    private bool roomToStand
    {
        get
        {
            var edges = player.controller2D;
            var grounded = player.grounded;
            var offset = edges.collisions.above ? grounded ? Vector2.zero : -landOffset : grounded ? landOffset : Vector2.zero;
            return edges.TopDistance() + edges.bottomDistance() + k_Height >= player.bodyShape.size.y &&
                (!grounded || player.CanStand(offset));
        }
    }
}
