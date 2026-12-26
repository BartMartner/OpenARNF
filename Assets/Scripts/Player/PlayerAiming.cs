using UnityEngine;

/// <summary>
/// Resolves which of the eight directions the player is aiming, and turns that into a firing origin
/// and direction. <see cref="aim"/> is the discrete level the animator and the weapons read:
/// -2 straight down, -1 down-diagonal, 0 forward, 1 up-diagonal, 2 straight up.
///
/// Driven from <see cref="Player.UpdateAlive"/> rather than its own Update, so it stays behind the
/// same gates and keeps its place in the update order.
/// </summary>
[RequireComponent(typeof(Player))]
[RequireComponent(typeof(PlayerWeaponWheel))]
public class PlayerAiming : MonoBehaviour
{
    private Player _player;
    private PlayerWeaponWheel _weaponWheel;
    private PlayerAttack _attack;

    public Transform shootPoint;
    public Transform shootPointUp;
    public Transform shootPointDown;
    public Transform shootPointAngleUp;
    public Transform shootPointAngleDown;
    public Transform shootPointSpin;

    public int aim { get; set; }

    public bool rotaryShot { get; set; }
    private int _rotaryShotCount;

    private void Awake()
    {
        _player = GetComponent<Player>();
        _weaponWheel = GetComponent<PlayerWeaponWheel>();
        _attack = GetComponent<PlayerAttack>();
    }

    public void ResetToDefaults()
    {
        rotaryShot = false;
    }

    public void Tick(float xAxis, float yAxis, bool moving, bool onGround, bool lockPosition)
    {
        aim = Resolve(xAxis, yAxis, moving, onGround, lockPosition);

        //CanStand raycasts and draws debug geometry, so it stays behind the aim == 2 short circuit
        if (aim == 2 && _player.grounded && !_player.CanStand(Vector3.zero))
        {
            aim = 1;
        }
    }

    /// <summary>The aim this frame's input asks for, without changing <see cref="aim"/>.</summary>
    public int Resolve(float xAxis, float yAxis, bool moving, bool onGround, bool lockPosition)
    {
        var angleUpButton = _player.controller.GetButton("AngleUp");
        var angleDownButton = _player.controller.GetButton("AngleDown");

        if (_player.confused)
        {
            (angleDownButton, angleUpButton) = (angleUpButton, angleDownButton);
        }

        return ResolveAim(aim, xAxis, yAxis, angleUpButton, angleDownButton, moving, onGround,
            lockPosition, _player.crouching);
    }

    /// <summary>
    /// The eight-direction resolution on its own, with no player state behind it.
    /// <paramref name="currentAim"/> is required rather than incidental: aiming straight down while
    /// grounded, not locked and not crouching leaves the aim untouched, so the previous value carries.
    /// </summary>
    public static int ResolveAim(int currentAim, float xAxis, float yAxis, bool angleUp, bool angleDown,
        bool moving, bool onGround, bool lockPosition, bool crouching)
    {
        var aim = currentAim;

        if (angleUp && angleDown && !(moving && onGround))
        {
            aim = 2;
        }
        else if (angleUp)
        {
            aim = 1;
        }
        else if (angleDown)
        {
            aim = -1;
        }
        else
        {
            /*
             *    0
             *   7 1
             *  6   2
             *   5 3
             *    4
             */
            var aimAngle = 2;
            if (xAxis != 0 || yAxis != 0)
            {
                var dir = new Vector2(xAxis, yAxis).normalized;
                var angle = Vector2.SignedAngle(Vector2.up, dir);
                if (angle < 0) { angle = -angle; }
                else { angle = 360 - angle; }
                var modAngle = angle + 22.5;
                if (modAngle >= 360) { modAngle -= 360; }
                var t = modAngle / 360f;
                aimAngle = (int)(8 * t);
            }

            if (aimAngle == 2 || aimAngle == 6)
            {
                aim = 0;
            }
            else
            {
                if (aimAngle == 0)
                {
                    aim = moving && onGround ? 1 : 2;
                }
                else if (aimAngle == 1 || aimAngle == 7)
                {
                    aim = 1;
                }
                else if (aimAngle == 3 || aimAngle == 5)
                {
                    aim = -1;
                }
                else if (aimAngle == 4)
                {
                    if(!onGround)
                    {
                        aim = -2;
                    }
                    else if (lockPosition)
                    {
                        aim = -1;
                    }
                    else if (crouching)
                    {
                        aim = 0;
                    }
                }
            }
        }

        return aim;
    }

    public AimingInfo GetAimingInfo()
    {
        var transform = _player.transform;
        var direction = transform.right;
        var origin = shootPoint.position;
        var nearWall = false;

        if (!_player.spiderForm)
        {
            if (_player.spinJumping)
            {
                origin = shootPointSpin.position;
                direction = (shootPointSpin.position - transform.position).normalized;
            }
            else
            {
                switch (aim)
                {
                    case -2:
                        direction = Vector3.down;
                        origin = shootPointDown.position;
                        break;
                    case -1:
                        direction = (transform.right + Vector3.down).normalized;
                        origin = shootPointAngleDown.position;
                        break;
                    case 1:
                        direction = (transform.right + Vector3.up).normalized;
                        origin = shootPointAngleUp.position;
                        break;
                    case 2:
                        direction = Vector3.up;
                        origin = shootPointUp.position;
                        break;
                    default:
                        if (_player.crouching)
                        {
                            origin.y += _player.gravityFlipped ? 0.3125f : -0.3125f; //down 5 pixels to make it under tiles
                        }
                        break;
                }
            }
        }

        if (_player.gravityFlipped)
        {
            direction.y *= -1;
        }

        if (_player.controller2D.rightEdge.near)
        {
            var p = origin - direction * 0.5f;
            var hit = Physics2D.Raycast(p, direction, 1f, Constants.defaultMask);
            if (hit.collider)
            {
                nearWall = true;
                origin = (Vector3)hit.point - direction * 0.5f;
            }
        }

        if (_player.crouching)
        {
            origin.y += _player.gravityFlipped ? 0.625f : -0.625f;
        }
        else if (_player.spiderForm)
        {
            origin.y += _player.gravityFlipped ? 1.125f : -1.125f;
        }

        if (rotaryShot && !_attack.canCharge && !_weaponWheel.selected)
        {
            _rotaryShotCount = (_rotaryShotCount + 1) % 4;
            var dirMod = 0;
            if(_rotaryShotCount == 0) { dirMod = 1; }
            else if(_rotaryShotCount == 2) { dirMod = -1; }
            var perpDir = (Vector3)Vector2.Perpendicular(direction);
            origin += perpDir * (0.125f) * dirMod;
        }

        var info = new AimingInfo(origin, direction) { nearWall = nearWall, };
        return info;
    }
}
