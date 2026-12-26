using UnityEngine;

/// <summary>
/// One state of the player's movement. A state is created for each transition and takes over its predecessor's
/// velocity and input; anything that only matters to one kind of movement lives in that state.
/// </summary>
public abstract class PlayerState
{
    public Vector2 velocity;
    public MovementInput input;
    /// <summary>Moving horizontally under the player's own control.</summary>
    public bool moving { get; private set; }
    /// <summary>The player has no control, and the rest of the player's own update waits.</summary>
    public virtual bool incapacitated => false;

    protected Player player;
    protected PlayerSpecialMoves specialMoves;
    protected PlayerAiming aiming;
    protected PlayerItems items;
    protected bool jumpHeld;
    protected bool jumpPressed;
    /// <summary>Another state has replaced this one, so the rest of this frame's update no longer applies.</summary>
    protected bool exited { get; private set; }

    /// <summary>The collider this state moves with.</summary>
    protected virtual BodyShape shape => player.bodyShape;

    public virtual void OnEnter(Player player, PlayerState previous)
    {
        this.player = player;
        if (previous == null)
        {
            specialMoves = player.GetComponent<PlayerSpecialMoves>();
            aiming = player.GetComponent<PlayerAiming>();
            items = player.GetComponent<PlayerItems>();
            return;
        }

        specialMoves = previous.specialMoves;
        aiming = previous.aiming;
        items = previous.items;
        velocity = previous.velocity;
        input = previous.input;
        moving = previous.moving;

        var next = shape;
        if (!next.Equals(previous.shape)) { player.SetShape(next); }
    }

    internal void Exit(PlayerState next)
    {
        exited = true;
        OnExit(next);
    }

    public virtual void OnExit(PlayerState next) { }

    /// <summary>
    /// Reads this frame's input and lets items and special moves act on it. Returns the state to switch to, or null
    /// to stay.
    /// </summary>
    public PlayerState Input()
    {
        input = player.ReadMovementInput();
        moving = Mathf.Abs(velocity.x) > 0.1f && input.x != 0;
        items.Tick(player.controller);
        specialMoves.Tick(player.controller);
        return exited ? null : Exits();
    }

    /// <summary>Where the player's surroundings and stick send it this frame, or null to stay.</summary>
    protected virtual PlayerState Exits() => null;

    /// <summary>
    /// What the buttons do this frame, on the state <see cref="Input"/> left the player in. Returns the state to
    /// switch to, or null to stay.
    /// </summary>
    public virtual PlayerState Act() => null;

    public abstract void Update();

    public virtual void FixedUpdate()
    {
        ApplyHorizontal();
        player.UpdateFacing(input.x);
        ApplyGravity();
        ApplyMovement();
    }

    protected bool jumpAllowed => specialMoves.active == null || specialMoves.active.allowJumping;

    protected bool wantsCrouch
    {
        get
        {
            var active = specialMoves.active;
            return !input.lockPosition && input.crouch && !player.spiderForm && (!active || active.allowCrouching);
        }
    }

    protected bool falling => player.gravityFlipped ? velocity.y >= 0 : velocity.y <= 0;

    protected bool lowFriction
    {
        get
        {
            var edges = player.controller2D;
            return !edges.resistConveyorsAndIce && edges.bottomEdge.tileParams != null && edges.bottomEdge.tileParams.Contains("lowFriction");
        }
    }

    /// <summary>Whether this state moves and stops like the player is standing on something.</summary>
    protected virtual bool onGround => player.grounded;
    /// <summary>The speed full input runs at.</summary>
    protected virtual float runSpeed => player.maxSpeed;
    protected virtual bool canRun => true;
    /// <summary>How quickly horizontal speed falls away without input.</summary>
    protected virtual float deceleration => onGround && aiming.aim == 0f ? 1f : 0.5f;
    /// <summary>Whether a ceiling hit stops the rise.</summary>
    protected virtual bool bumpsHead => true;

    /// <summary>Whether a jump from this state curls the player into a spin.</summary>
    protected virtual bool spinsOnJump
    {
        get
        {
            var active = specialMoves.active;
            return !player.spiderForm && (active == null || active.allowSpinJumping) &&
                (input.x != 0 || !player.CanStand(Vector3.zero));
        }
    }

    /// <summary>A jump of the player's own, from the ground, the air or a wall.</summary>
    protected AirPState Jump(bool fromAir, int airJumps)
    {
        if (fromAir) { FXManager.instance.SpawnFX(FXType.SmokePuffSmall, player.controller2D.bottomMiddle, true, false); }
        items.RunJumpActions();
        player.animatorAudio.PlayOneShot(player.jumpSound);

        var takeoff = new Takeoff { velocityY = player.maxJumpVeloctiy, airJumps = airJumps };
        return spinsOnJump ? new SpinPState(takeoff) : new AirPState(takeoff);
    }

    protected void ReadJump()
    {
        player.CalculateJump();
        jumpHeld = player.controller.GetButton(player.jumpString);
        jumpPressed = player.controller.GetButtonDown(player.jumpString);
    }

    /// <summary>Releasing jump early caps the rise at the short-hop speed.</summary>
    protected void ClampShortHop(bool held)
    {
        var min = player.minJumpVelocity;
        if (!held && (player.gravityFlipped ? velocity.y < min : velocity.y > min))
        {
            velocity.y = min;
        }
    }

    private void ApplyHorizontal()
    {
        var active = specialMoves.active;
        var slippery = lowFriction;
        var xThreshold = input.absX < input.absY ? 0.4f : 0.2; //makes aiming up easier
        var canMove = !input.lockPosition && (!active || active.allowMovement);
        if (canMove && canRun && !player.knockBack && !input.crouch && input.absX > xThreshold &&
            ((input.x > xThreshold && player.facing == Direction.Right) ||
            (input.x < -xThreshold && player.facing == Direction.Left)))
        {
            var modAxis = input.absX > 0.75f ? Mathf.Sign(input.x) : input.x;
            velocity.x = Mathf.Lerp(velocity.x, modAxis * runSpeed, 0.1f);
        }
        else if (velocity.x != 0 && (!active || active.allowDeceleration))
        {
            var decel = deceleration;
            if (slippery) decel *= 0.025f;
            velocity.x = Mathf.Lerp(velocity.x, 0, decel);
        }
    }

    private void ApplyGravity()
    {
        if (!specialMoves.active || specialMoves.active.allowGravity)
        {
            velocity.y += player.gravity * Time.deltaTime;
        }

        var minVelocityY = Physics2D.gravity.y * 3;
        velocity.y = Mathf.Clamp(velocity.y, minVelocityY, 100);
    }

    private void ApplyMovement()
    {
        if (player.morphing) { velocity.x = 0; } //Fix for morphing bug

        var modVelocity = velocity;

        if (player.slowed)
        {
            modVelocity.x *= 0.5f;
            if (modVelocity.y > 0) { modVelocity.y *= 0.5f; }
        }

        if (player.inLiquid)
        {
            if (player.environmentalResistances.HasFlag(EnvironmentalEffect.Underwater))
            {
                if (player.grounded)
                {
                    modVelocity.x *= 0.85f;
                }
            }
            else
            {
                modVelocity.x *= 0.5f;
                modVelocity.y *= Constants.startingWaterJumpMod;
            }
        }

        var controller2D = player.controller2D;
        controller2D.Move(modVelocity * Time.deltaTime);

        if (bumpsHead && controller2D.collisions.above) { player.StartHeadCheck(); }

        if (controller2D.collisions.below)
        {
            velocity.y = 0;
        }
    }
}
