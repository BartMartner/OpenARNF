using UnityEngine;

/// <summary>
/// Everything the animator needs to know about the player, snapshotted at the moment it is handed
/// over. The two ticks run at different points in the update and several of these change in between, so
/// each call takes its own snapshot rather than sharing one.
/// </summary>
public struct PlayerAnimationState
{
    public PlayerSpecialMovement activeSpecialMove;
    public EnvironmentalEffect environmentalResistances;
    public Vector2 velocity;
    public Direction facing;
    public bool moving;
    public bool onGround;
    public bool justLanded;
    public bool charging;
    public bool spiderForm;
    public bool fatigued;
    public bool onWall;
    public bool attacking;
    public bool slowed;
    public bool inLiquid;
}

/// <summary>
/// Pushes the player's state onto the animator each frame. Nothing here decides anything - it reads
/// what it is given and mirrors it into parameters, so the movement code never has to know the
/// animator exists.
///
/// One-shot triggers (Crouch, CrouchImmediate, SpinDash) and the spider morph coroutines stay where
/// they fire, because they belong to the moment of a transition rather than to per-frame state.
/// </summary>
[RequireComponent(typeof(PlayerAiming))]
public class PlayerAnimatorDriver : MonoBehaviour
{
    private static readonly int Aiming = Animator.StringToHash("Aiming");
    private static readonly int Moving = Animator.StringToHash("Moving");
    private static readonly int OnGround = Animator.StringToHash("OnGround");
    private static readonly int Crouching = Animator.StringToHash("Crouching");
    private static readonly int VelocityY = Animator.StringToHash("VelocityY");
    private static readonly int Landing = Animator.StringToHash("Landing");
    private static readonly int SpinJumping = Animator.StringToHash("SpinJumping");
    private static readonly int SpecialMovement = Animator.StringToHash("SpecialMovement");
    private static readonly int Fatigued = Animator.StringToHash("Fatigued");
    private static readonly int Fatigue = Animator.StringToHash("Fatigue");
    private static readonly int OnWall = Animator.StringToHash("OnWall");

    //the speeds the run cycle was authored against, in units per second
    public float runSpeed = 8.25f;
    public float spiderFormSpeed = 4.25f;

    private Animator _animator;
    private PlayerAiming _aiming;

    private void Awake()
    {
        //GetComponentInChildren, matching how Damageable resolves the same reference
        _animator = GetComponentInChildren<Animator>();
        _aiming = GetComponent<PlayerAiming>();
    }

    /// <summary>
    /// Playback rate, so a run cycle keeps pace with actual horizontal speed. Called early in the
    /// update, before the crouch and aim work.
    /// </summary>
    public void TickSpeed(PlayerAnimationState state)
    {
        if (state.activeSpecialMove == null && state.onGround && state.moving)
        {
            _animator.speed = Mathf.Abs(state.velocity.x) /
                (state.spiderForm ? spiderFormSpeed : runSpeed);
            if (state.slowed) { _animator.speed *= 0.5f; }
            if (state.inLiquid)
            {
                _animator.speed *= !state.environmentalResistances.HasFlag(EnvironmentalEffect.Underwater) ? 0.75f : 0.5f;
            }
        }
        else
        {
            _animator.speed = 1;
        }
    }

    public void TickParameters(PlayerAnimationState state)
    {
        var activeSpecialMove = state.activeSpecialMove;

        if (activeSpecialMove == null || !activeSpecialMove.supressMorph)
        {
            if (state.spiderForm)
            {
                _animator.SetLayerWeight(2, 1);
                _animator.SetLayerWeight(1, 0);
            }
            else
            {
                _animator.SetLayerWeight(1, state.facing == Direction.Left ? 1 : 0);
                _animator.SetLayerWeight(2, 0);
            }
        }

        _animator.SetBool(Moving, state.moving);
        _animator.SetBool(OnGround, state.onGround);
        _animator.SetFloat(VelocityY, state.velocity.y);
        _animator.SetBool(Landing, state.justLanded);
        _animator.SetBool(Fatigued, state.fatigued);
        _animator.SetBool(OnWall, state.onWall);

        //Aiming
        var aim = _aiming.aim;
        var p5Aim = (state.attacking || state.charging);
        if (state.moving && state.onGround)
        {
            switch (aim)
            {
                case 1:
                    _animator.SetFloat(Aiming, 1);
                    break;
                case -1:
                    _animator.SetFloat(Aiming, -1);
                    break;
                default:
                    _animator.SetFloat(Aiming, p5Aim ? 0.5f : 0);
                    break;
            }
        }
        else
        {
            if (p5Aim && aim == 0 && !state.onGround)
            {
                _animator.SetFloat(Aiming, 0.5f);
            }
            else
            {
                _animator.SetFloat(Aiming, aim);
            }
        }
    }

    public void SetFatigue(bool fatigued, float amount)
    {
        _animator.SetBool(Fatigued, fatigued);
        _animator.SetFloat(Fatigue, amount);
    }

    /// <summary>
    /// Used for the Mega Beast's tractor beam
    /// </summary>
    public void SetInAir()
    {
        _animator.SetBool(Moving, false);
        _animator.SetBool(OnGround, false);
        _animator.SetBool(Crouching, false);
        _animator.SetFloat(VelocityY, 1);
        _animator.SetBool(Landing, false);
        _animator.SetBool(SpinJumping, false);
        _animator.SetBool(SpecialMovement, false);
        _animator.SetFloat(Aiming, 0);
        _animator.SetBool(Fatigued, false);
        _animator.SetFloat(Fatigue, 0);
    }

    public void Reset(bool spiderForm)
    {
        _animator.SetLayerWeight(1, 0);
        _animator.SetLayerWeight(2, spiderForm ? 1 : 0);
        _animator.SetBool(Moving, false);
        _animator.SetBool(OnGround, true);
        _animator.SetBool(Crouching, false);
        _animator.SetFloat(VelocityY, 0);
        _animator.SetBool(Landing, false);
        _animator.SetBool(SpinJumping, false);
        _animator.SetBool(SpecialMovement, false);
        _animator.SetFloat(Aiming, 0);
        _animator.SetBool(Fatigued, false);
        _animator.SetFloat(Fatigue, 0);
    }
}
