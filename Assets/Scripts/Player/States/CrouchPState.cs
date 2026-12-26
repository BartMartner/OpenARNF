using UnityEngine;

/// <summary>
/// Crouched, with the crouch collider. Briefly after crouching the player can neither move nor stand. Off the
/// ground it falls crouched until there is room to stand.
/// </summary>
public class CrouchPState : GroundedPState
{
    private const float k_SettleTime = 0.1f;
    private static readonly int Crouch = Animator.StringToHash("Crouch");
    private static readonly int CrouchImmediate = Animator.StringToHash("CrouchImmediate");
    private static readonly int Crouching = Animator.StringToHash("Crouching");

    private readonly bool _immediate;
    private float _crouchedAt;
    private bool _settling = true;

    /// <param name="immediate">Snap straight into the crouch pose, as out of a spin or a special move.</param>
    public CrouchPState(bool immediate = false)
    {
        _immediate = immediate;
    }

    protected override BodyShape shape
    {
        get
        {
            var body = player.bodyShape;
            return new BodyShape(new Vector2(body.offset.x, -0.5f), new Vector2(body.size.x, 2));
        }
    }

    protected override bool canRun => !_settling && player.CanStand(Vector3.zero);

    public override void OnEnter(Player player, PlayerState previous)
    {
        base.OnEnter(player, previous);
        _crouchedAt = Time.time;
        player.animator.SetTrigger(_immediate ? CrouchImmediate : Crouch);
        player.animator.SetBool(Crouching, true);
    }

    public override void OnExit(PlayerState next) => player.animator.SetBool(Crouching, false);

    protected override PlayerState Exits() => base.Exits() ?? (standsUp ? new StandPState(true) : null);

    protected override PlayerState Airborne() => player.CanStand(Vector3.zero) ? new AirPState() : null;

    private bool standsUp
    {
        get
        {
            if (_settling) { return false; }
            var wants = moving && !lowFriction || !input.lockPosition && (input.y > 0.1f || lowFriction && input.absX > input.absY);
            return wants && player.CanStand(Vector3.zero);
        }
    }

    public override void Update()
    {
        if (_settling && Time.time - _crouchedAt >= k_SettleTime) { _settling = false; }
        base.Update();
    }
}
