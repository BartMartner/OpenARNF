using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

/// <summary>
/// The one-off effects major items grant: the bolt and hurt handlers PlayerItems subscribes, the
/// temporary buffs, and cloaking. Most of these are event targets rather than things called directly -
/// PlayerItems wires them up when the item is collected and unwires them when it is dropped.
/// </summary>
[RequireComponent(typeof(Player))]
[RequireComponent(typeof(PlayerFollowers))]
[RequireComponent(typeof(PlayerStats))]
[RequireComponent(typeof(PlayerAttack))]
public class PlayerPowers : MonoBehaviour
{
    //where the Bolt Helm fires from
    public Transform helmPoint;

    [Header("Cloaking")]
    public Material cloakMaterial;
    public AudioClip cloakSound;
    public AudioClip decloakSound;

    public bool cloaked { get; private set; }

    private StatusEffect _toxinEffect;
    private int _wadjetKillCount;

    private readonly Dictionary<int, Material> _followerMaterials = new();

    public List<TemporaryStatMod> tempStatMods = new();
    private int _currentModFlash;

    private Player _player;
    private PlayerFollowers _followerGroup;
    private PlayerStats _stats;
    private PlayerAttack _attack;
    private Flasher _flasher;
    private AnimatorAudio _animatorAudio;

    private void Awake()
    {
        _player = GetComponent<Player>();
        _followerGroup = GetComponent<PlayerFollowers>();
        _stats = GetComponent<PlayerStats>();
        _attack = GetComponent<PlayerAttack>();
        _flasher = GetComponent<Flasher>();
        _animatorAudio = GetComponent<AnimatorAudio>();
    }

    /// <summary>
    /// Cycles the tint through one active buff per frame, so several at once read as alternating
    /// colours rather than fighting over the flash.
    /// </summary>
    public void TickModFlash()
    {
        if (_flasher.flashing || tempStatMods.Count == 0) { return; }

        if (_currentModFlash >= tempStatMods.Count) { _currentModFlash = 0; }
        var currentMod = tempStatMods[_currentModFlash];
        if (currentMod.rank > 0) { _flasher.StartFlash(1, 0.5f, currentMod.flashColor, 0.25f, true); }
        _currentModFlash++;
    }

    public void HiveShell()
    {
        StartCoroutine(WaitSpawnNanobot());
    }

    public IEnumerator WaitSpawnNanobot()
    {
        yield return new WaitForSeconds(0.25f);
        if (AudioManager.instance) { AudioManager.instance.PlayClipAtPoint(AudioManager.instance.tweep03, transform.position); }
        _followerGroup.SpawnNanobot(transform.position);
    }

    public void BoltHelm(ProjectileStats stats, AimingInfo aimingInfo, int arcShots, float fireArc)
    {
        AudioManager.instance.PlayClipAtPoint(_attack.attackSound, helmPoint.position, 0.5f);
        if (arcShots > 0)
        {
            ProjectileManager.instance.ArcShoot(stats, helmPoint.position, aimingInfo.direction, arcShots, fireArc);
        }
        else
        {
            ProjectileManager.instance.Shoot(stats, new AimingInfo(helmPoint.position, aimingInfo.direction));
        }
    }

    public void PowerJump()
    {
        var burst = Instantiate( Resources.Load<BaseEvent>("ItemFX/JumpBurst"), _player.controller2D.bottomMiddle, Quaternion.identity);
        var damage = burst.GetComponentInChildren<DamageCreatureTrigger>(true);
        damage.damage = 5 * _stats.damageMultiplier;
        if (_player.team != Team.Player) { Constants.SetCollisionForTeam(damage.collider2D, _player.team); }
        burst.StartEvent();
        burst.onEventEnd.AddListener(() => Destroy(burst.gameObject));
    }

    public void ToxinPauldrons()
    {
        if (_toxinEffect == null) { _toxinEffect = StatusEffect.CopyOf(ResourcePrefabManager.instance.LoadStatusEffect("StatusEffects/NormalPoison")); }
        ProjectileManager.instance.SpawnDamageCloud(_toxinEffect, _player, 3, _player.team, 5);
    }

    public void HiveBolt(Enemy enemy)
    {
        if (enemy == null)
        {
            _followerGroup.SpawnNanobot(transform.position);
        }
        else
        {
            _followerGroup.SpawnNanobot(enemy.position);
        }
    }

    public void ShieldBolt(Enemy enemy)
    {
        _wadjetKillCount++;
        if (_wadjetKillCount >= 7) { AddTempShield(15); }
    }

    public void AddTempShield(float time)
    {
        var tempShield = gameObject.AddComponent<TemporaryShield>();
        tempShield.Equip(time);
    }

    public void AddTempStatMod(PlayerStatType statType, float rank)
    {
        var sign = Mathf.Sign(rank);
        var statMod = tempStatMods.FirstOrDefault(s => s.statType == statType && Mathf.Sign(s.rank) == sign);
        if (!statMod) { statMod = gameObject.AddComponent<TemporaryStatMod>(); }
        statMod.Equip(statType, rank);
    }

    public void Cloak()
    {
        cloaked = true;
        _player.mainRenderer.material = cloakMaterial;
        _flasher.SetDefaultFlashColor(Color.black, 0.25f);
        _flasher.StartFlash(1, 1, Color.white, 1, true);
        _player.notTargetable = true;
        _animatorAudio.PlayOneShot(cloakSound);
        foreach (var f in _followerGroup.followers)
        {
            if (f.mainRenderer)
            {
                _followerMaterials[f.followerIndex] = f.mainRenderer.material;
                f.mainRenderer.material = cloakMaterial;
            }
        }
    }

    public void Decloak(bool sound)
    {
        cloaked = false;
        _player.mainRenderer.material = _player.defaultMaterial;
        _player.notTargetable = false;
        _flasher.SetDefaultFlashColor(Color.white, 0);

        if (sound)
        {
            _flasher.StartFlash(1, 1, Color.white, 1, true);
            _animatorAudio.PlayOneShot(decloakSound);
        }

        Material m;
        foreach (var f in _followerGroup.followers)
        {
            if (f && f.mainRenderer && _followerMaterials.TryGetValue(f.followerIndex, out m))
            {
                f.mainRenderer.material = m;
            }
        }
        _followerMaterials.Clear();
    }
}
