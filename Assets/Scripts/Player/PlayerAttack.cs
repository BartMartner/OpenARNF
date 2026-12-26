using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

/// <summary>
/// Firing the blaster: the attack button, the shot coroutines and the charge shot.
///
/// The timers are deliberately not plain cooldowns. _timeSinceLastAttack accumulates while the button
/// is held and carries the overshoot into the next shot, so the fire rate does not drift with frame
/// rate, and it runs at double speed once the button is released so tapping recovers faster than
/// holding. Energy weapons run their own attacks and only borrow DummyAttack for that timing.
/// </summary>
[RequireComponent(typeof(Player))]
[RequireComponent(typeof(PlayerAiming))]
[RequireComponent(typeof(PlayerWeaponWheel))]
[RequireComponent(typeof(PlayerSpecialMoves))]
public class PlayerAttack : MonoBehaviour
{
    public AudioClip attackSound;
    public AudioClip attackSoundX1p5 { get; set; }
    public AudioClip attackSoundX2 { get; set; }
    public int arcShots;
    public float fireArc;
    public float attackDelay = 0.4f;
    public ProjectileStats projectileStats;
    private ProjectileStats _originalProjectileStats;

    [Header("Charging")]
    public bool canCharge;
    public AudioSource chargingSound;
    public Animator chargingFX;

    public Color chargeColor = Constants.blasterGreen;
    private const float _maxChargeDamage = 3f;
    private const float _maxChargeSize = 2;

    public bool attacking;
    public bool boltAttacking;

    private bool _justAttacked;
    public bool justAttacked => _justAttacked;

    private bool _charging;
    public bool charging => _charging;

    private float _timeSinceLastAttack;
    private float _timeSinceLastBolt;

    private Dictionary<float, AudioClip> _attackSounds;
    public Dictionary<float, AudioClip> attackSounds => _attackSounds;

    public Action<ProjectileStats, AimingInfo, int, float> onBolt;

    private Player _player;
    private PlayerAiming _aiming;
    private PlayerWeaponWheel _weaponWheel;
    private PlayerStats _stats;
    private PlayerItems _items;
    private PlayerSpecialMoves _specialMoves;
    private Flasher _flasher;
    private AnimatorAudio _animatorAudio;
    private Action<Enemy> _onKillEnemy;

    private void Awake()
    {
        _player = GetComponent<Player>();
        _items = GetComponent<PlayerItems>();
        _specialMoves = GetComponent<PlayerSpecialMoves>();
        _flasher = GetComponent<Flasher>();
        _animatorAudio = GetComponent<AnimatorAudio>();
        _aiming = GetComponent<PlayerAiming>();
        _weaponWheel = GetComponent<PlayerWeaponWheel>();
        _stats = GetComponent<PlayerStats>();
        _attackSounds = new Dictionary<float, AudioClip>() { { 1, attackSound } };
        _originalProjectileStats = new ProjectileStats(projectileStats);
    }

    public void ResetProjectileStats()
    {
        projectileStats = new ProjectileStats(_originalProjectileStats);
    }

    public void SetProjectileTeam(Team team)
    {
        projectileStats.team = team;
        _originalProjectileStats.team = team;
    }

    /// <summary>
    /// Back to the blaster, with no item modifiers. chargeColor is deliberately not reset here -
    /// the original did not, and it is cleared on the item-removal path instead.
    /// </summary>
    public void ResetToDefaults()
    {
        arcShots = 0;
        fireArc = 0;
        canCharge = false;

        attackSound = Resources.Load<AudioClip>("Sounds/Projectiles/BlasterBoltShoot");
        attackSoundX1p5 = null;
        attackSoundX2 = null;

        _attackSounds.Clear();
        _attackSounds.Add(1, attackSound);

        _onKillEnemy = null;
    }

    /// <summary>Clears every in-flight attack flag, for a respawn.</summary>
    public void ResetState()
    {
        _justAttacked = false;
        _charging = false;
        attacking = false;
        boltAttacking = false;
    }

    /// <summary>Selecting a weapon restarts the fire-rate timer.</summary>
    public void ResetAttackTimer()
    {
        _timeSinceLastAttack = 0;
    }

    public void Tick()
    {
        var controller = _player.controller;
        var attackString = _player.attackString;
        var activeSpecialMove = _specialMoves.active;

        var attackDown = controller.GetButton(attackString);
        //used to make attack coroutine frame rate independent
        if ((attackDown && (activeSpecialMove == null || activeSpecialMove.allowAttack)))
        {
            _timeSinceLastAttack = _timeSinceLastAttack + Time.deltaTime;
            _timeSinceLastBolt = _timeSinceLastBolt + Time.deltaTime;
        }
        else
        {
            _timeSinceLastAttack = 0f;
            _timeSinceLastBolt = 0f;
        }

        if ((activeSpecialMove == null || activeSpecialMove.allowAttack) && attackDown)
        {
            if (!attacking && !_charging)
            {
                if (_weaponWheel.selected == null)
                {
                    BasicAttack();
                }
                else
                {
                    if (_player.energy > 0 && _weaponWheel.selected.Usable())
                    {
                        _weaponWheel.selected.OnAttackDown();
                    }
                    else
                    {
                        _weaponWheel.Select(-1);
                        _animatorAudio.audioSource.PlayOneShot(_weaponWheel.weaponFail);
                    }
                }
            }

            if (!boltAttacking && onBolt != null)
            {
                StartCoroutine(OnBoltCaller(projectileStats));
            }
        }

        if (_weaponWheel.selected != null && controller.GetButtonUp(attackString))
        {
            _weaponWheel.selected.OnAttackUp();
        }
    }

    /// <summary>
    /// Whether this frame's attack input uncurls a spin: a press with a weapon that does not allow spinning, the
    /// release of a charged shot, or a release the selected weapon fires on.
    /// </summary>
    public bool uncurlsSpin
    {
        get
        {
            var controller = _player.controller;
            var attackString = _player.attackString;
            if (_charging) { return !controller.GetButton(attackString); }

            var selected = _weaponWheel.selected;
            var activeSpecialMove = _specialMoves.active;
            if ((activeSpecialMove == null || activeSpecialMove.allowAttack) && controller.GetButton(attackString) &&
                !attacking && (selected == null || !selected.allowSpinJumping))
            {
                return true;
            }

            return selected != null && controller.GetButtonUp(attackString) && selected.uncurlsOnAttackUp;
        }
    }

    public void BasicAttack()
    {
        if (canCharge && (SaveGameManager.activeSlot == null || SaveGameManager.activeSlot.shotCharging))
        {
            StartCoroutine(ChargeAttack());
        }
        else
        {
            _animatorAudio.PlayOneShot(attackSound);
            StartCoroutine(Attack(projectileStats, attackDelay));
        }
    }

    /// <summary>
    /// Occupies the attack timing without firing anything, for the energy weapons that shoot their
    /// own projectiles but still want the blaster's cadence.
    /// </summary>
    public void DummyAttack(float attackDelay)
    {
        StartCoroutine(DummyAttackRoutine(attackDelay));
    }

    private IEnumerator DummyAttackRoutine(float attackDelay)
    {
        attacking = true;
        _justAttacked = true;
        yield return null;
        _justAttacked = false;

        var timer = _timeSinceLastAttack;
        while (timer < attackDelay)
        {
            timer += _player.controller.GetButton(_player.attackString) ? Time.deltaTime : Time.deltaTime * 2;
            yield return null;
        }
        _timeSinceLastAttack = timer - attackDelay;

        attacking = false;
    }

    public IEnumerator OnBoltCaller(ProjectileStats stats)
    {
        boltAttacking = true;

        var aimingInfo = _aiming.GetAimingInfo();
        CalculatePreAttack(stats);

        onBolt(stats, aimingInfo, arcShots, fireArc);

        var timer = _timeSinceLastBolt;
        while (timer < attackDelay)
        {
            timer += _player.controller.GetButton(_player.attackString) ? Time.deltaTime : Time.deltaTime * 2;
            yield return null;
        }
        _timeSinceLastBolt = timer - attackDelay;

        boltAttacking = false;
    }

    public IEnumerator Attack(ProjectileStats stats, float attackDelay)
    {
        attacking = true;
        _justAttacked = true;
        yield return null;
        _justAttacked = false;

        var aimingInfo = _aiming.GetAimingInfo();
        CalculatePreAttack(stats);

        if (arcShots > 0)
        {
            ProjectileManager.instance.ArcShoot(stats, aimingInfo.origin, aimingInfo.direction, arcShots, fireArc);
        }
        else
        {
            ProjectileManager.instance.Shoot(stats, aimingInfo);
        }

        var timer = _timeSinceLastAttack;
        while (timer < attackDelay)
        {
            timer += _player.controller.GetButton(_player.attackString) ? Time.deltaTime : Time.deltaTime * 2;
            yield return null;
        }
        _timeSinceLastAttack = timer - attackDelay;

        attacking = false;
    }

    public void AddOnKillEnemy(Action<Enemy> handler) => _onKillEnemy += handler;

    public void RemoveOnKillEnemy(Action<Enemy> handler) => _onKillEnemy -= handler;

    private void OnHurtEnemy(IDamageable damageable)
    {
        if (_onKillEnemy != null)
        {
            var enemy = damageable.gameObject.GetComponent<Enemy>();
            if (enemy && enemy.health <= 0) { StartCoroutine(CheckForKill(enemy)); }
        }
    }

    private IEnumerator CheckForKill(Enemy enemy)
    {
        yield return null; //wait a frame
        if (enemy.state != DamageableState.Alive) { _onKillEnemy(enemy); }
    }

    public void CalculatePreAttack(ProjectileStats stats)
    {
        if (_items.healthBooster) { _stats.CalculateAttackDelay(); }
        _stats.CalculateShotSpeed();
        _stats.CalculateShotSize();
        _stats.CalculateDamage();

        //calculate PreShotInvisTime
        stats.preShotInvisTime = 0.48f / stats.speed;
        if (_onKillEnemy == null)
        {
            stats.onHurt = null;
        }
        else
        {
            stats.onHurt = OnHurtEnemy;
        }

        if (stats.size >= 4 && AchievementManager.instance)
        {
            AchievementManager.instance.TryEarnAchievement(AchievementID.SwellBolt);
        }
    }

    public IEnumerator ChargeAttack()
    {
        var timer = 0f;
        var flashTimer = 0f;
        var cFlashing = false;
        _charging = true;

        while (_player.controller.GetButton(_player.attackString))
        {
            if (timer > 0.05f && !chargingFX.gameObject.activeInHierarchy)
            {
                chargingFX.gameObject.SetActive(true);
                chargingFX.logWarnings = false;
                chargingSound.Play();
            }

            if (timer < _stats.chargeTime)
            {
                timer += Time.deltaTime;
            }
            else
            {
                timer = _stats.chargeTime;
            }

            var progress = timer / _stats.chargeTime;
            flashTimer += Time.deltaTime;
            var aimingInfo = _aiming.GetAimingInfo();
            chargingFX.transform.position = aimingInfo.origin + aimingInfo.direction * 0.5f;
            chargingFX.SetFloat("Charge", progress);
            chargingSound.pitch = Mathf.Lerp(1f, 5, progress);
            if (flashTimer > Mathf.Lerp(0.25f, 0.05f, progress))
            {
                flashTimer = 0f;
                if (cFlashing)
                {
                    cFlashing = false;
                    _flasher.SetFlash(chargeColor, 0);
                }
                else
                {
                    cFlashing = true;
                    _flasher.SetFlash(chargeColor, progress * 0.5f);
                }
            }
            yield return null;
        }

        _flasher.SetFlash(chargeColor, 0);

        _charging = false;

        var chargeRatio = timer / _stats.chargeTime;
        var damageMod = 1 + Mathf.Clamp(chargeRatio * _maxChargeDamage - 1, 0, _maxChargeDamage - 1);
        var sizeMod = 1 + Mathf.Clamp(chargeRatio * _maxChargeSize - 1, 0, _maxChargeSize - 1);
        var chargeStats = new ProjectileStats(projectileStats);
        chargeStats.damage *= damageMod;
        chargeStats.size *= sizeMod;

        if (chargeRatio > 0.5f)
        {
            chargeStats.penetrative = true;
        }

        chargingSound.Stop();
        chargingFX.gameObject.SetActive(false);

        var sound = _attackSounds.OrderBy(k => Mathf.Abs(k.Key - chargeStats.size)).First().Value;
        _animatorAudio.PlayOneShot(sound);

        StartCoroutine(Attack(chargeStats, Mathf.Clamp(attackDelay - timer, 0, attackDelay)));
    }
}
