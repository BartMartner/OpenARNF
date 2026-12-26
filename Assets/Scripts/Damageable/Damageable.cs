using UnityEngine;
using System.Collections;
using System.Collections.Generic;
using Random = UnityEngine.Random;
using UnityEngine.Events;
using System.Linq;
using UnityEngine.Serialization;

[RequireComponent(typeof(Flasher))]
[RequireComponent(typeof(AnimatorAudio))]
public class Damageable : MonoBehaviour, IDamageable, IReceivesStatusEffects, ILiquidSensitive
{
    public DamageableState state { get; set; }

    [Header("Health and Damage")]
    [SerializeField, FormerlySerializedAs("health")] private float _health = 1;
    [SerializeField, FormerlySerializedAs("maxHealth")] private float _maxHealth;

    public virtual float health
    {
        get => _health;
        set => _health = value;
    }

    public virtual float maxHealth
    {
        get => _maxHealth;
        set => _maxHealth = value;
    }

    public bool ignoreRepeatedDamageSource;
    public bool notTargetable;
    public bool targetable => !notTargetable;
    private GameObject _lastDamageSource;

    protected bool _aegisActive;
    public bool aegisActive => _aegisActive;

    public float aegisTime { get; protected set; }
    public float deathTime = 0f;
    protected float _deathCounter;

    [EnumFlags]
    public DamageType immunities;
    [EnumFlags]
    public DamageType vulnerabilities;
    [EnumFlags]
    public DamageType resistances;

    public StatusEffectsType[] statusImmunities;
    public Dictionary<StatusEffectsType, StatusEffect> statusEffects = new();
    private HashSet<StatusEffectsType> _statusEffectsToRemove = new();
    public bool invincible;

    [Header("Death")]
    public FXType deathFX;
    public Collider2D deathFXBoundsOverride;
    public int deathFXAmount = 1;
    public bool destroyOnDeath = true;
    public UnityEvent onStartDeath;
    public UnityEvent onEndDeath;
    public float onHurtLimit = 0.25f;
    public UnityEvent onHurt;
    public Damageable linkedDamageable;

    [Header("Sounds")]
    public AudioClip hurtSound;
    public AudioClip immuneSound;
    public AudioClip deathSound;
    public AudioClip deathEndSound;
    private float _onHurtTimer;

    [Header("Visuals")]
    public Animator animator;
    public bool flashOnHurt = true;

    protected Flasher _flasher;
    public Flasher flasher => _flasher;

    protected AnimatorAudio _animatorAudio;
    public AnimatorAudio animatorAudio => _animatorAudio;

    /// <summary>The body sprite. Gathered by the <see cref="Flasher"/>, which owns the renderers.</summary>
    public SpriteRenderer mainRenderer => _flasher.mainRenderer;

    protected Collider2D _collider2D;
    public Collider2D collider2D => _collider2D;

    public Transform altPosition;
    public virtual Vector3 position => altPosition ? altPosition.position : transform.position;

    public bool inLiquid { get; set; }
    public bool electrifiesWater => false;

    protected virtual void Awake()
    {
        _collider2D = GetComponent<Collider2D>();
        _flasher = GetComponent<Flasher>();
        _animatorAudio = GetComponent<AnimatorAudio>();
        state = DamageableState.Alive;
        if (!animator) { animator = GetComponentInChildren<Animator>(); }
        maxHealth = health;
    }

    protected virtual void Start() { }

    // Update is called once per frame
    protected virtual void Update()
    {
        _lastDamageSource = null;

        if (_onHurtTimer > 0) { _onHurtTimer -= Time.unscaledDeltaTime; }

        switch (state)
        {
            case DamageableState.Dead:
                return;
            case DamageableState.Dying:
                _deathCounter += Time.deltaTime;
                if (_deathCounter > deathTime)
                {
                    state = DamageableState.Dead;
                    EndDeath();
                }
                break;
            case DamageableState.Alive:
                UpdateAlive();

                if(statusEffects.Count > 0)
                {                    
                    foreach (var effect in statusEffects.Values)
                    {
                        if (effect.lifeSpan > 0)
                        {
                            effect.Update();
                        }
                        else
                        {
                            effect.Remove();
                            _statusEffectsToRemove.Add(effect.type);
                            //Debug.Log("removing status effect");
                        }
                    }

                    if (_statusEffectsToRemove.Count > 0)
                    {
                        foreach (var effect in _statusEffectsToRemove)
                        {
                            statusEffects.Remove(effect);
                        }
                        _statusEffectsToRemove.Clear();
                    }
                }
                break;
        }
    }

    protected virtual void UpdateAlive()
    {
        if (health <= 0) { StartDeath(); }
    }

    protected IEnumerator Aegis(float aegisTime)
    {
        _aegisActive = true;
        yield return new WaitForSeconds(aegisTime);
        _aegisActive = false;
    }

    public virtual bool Hurt(float damage, GameObject source = null, DamageType damageType = DamageType.Generic, bool ignoreAegis = false)
    {
        //if aegis is active and ignoreAegis is false, don't hurt the damageable
        if (health <= 0 || state != DamageableState.Alive || invincible || (_aegisActive && !ignoreAegis)) { return false; }

        if (immunities != 0 && immunities.HasFlag(damageType))
        {
            OnImmune(damageType);
            return false;
        }

        if (ignoreRepeatedDamageSource && _lastDamageSource == source) { return false; }

        _lastDamageSource = source;

        if (linkedDamageable) { linkedDamageable.Hurt(damage, source, damageType, true); }

        if (vulnerabilities != 0)
        {
            foreach (var d in damageType.GetFlags())
            {
                if (vulnerabilities.HasFlag(d)) { damage *= 2; }
            }
        }

        if (resistances != 0)
        {
            foreach (var d in damageType.GetFlags())
            {
                if (resistances.HasFlag(d)) { damage *= 0.5f; }
            }
        }

        HandleDamage(damage);

        if (flashOnHurt && !_flasher.flashing) { _flasher.StartFlash(1, 0.2f, Constants.damageFlashColor, 0.5f, false); }

        if (_onHurtTimer <= 0)
        {
            if (onHurt != null) { onHurt.Invoke(); }
            _onHurtTimer = onHurtLimit;
            if (hurtSound && (health > 0 || !deathSound)) { _animatorAudio.PlayOneShot(hurtSound); }
        }

        if (!_aegisActive && !ignoreAegis && aegisTime > 0 )
        {
            StartCoroutine(Aegis(aegisTime));
        }

        return true;
    }

    public void ApplyStatusEffect(StatusEffect statusEffect, Team team)
    {
        if (statusImmunities.Contains(statusEffect.type)) return;
        if (inLiquid && statusEffect.type == StatusEffectsType.Burn) return;

        if (!statusEffects.ContainsKey(statusEffect.type))
        {
            var copy = StatusEffect.CopyOf(statusEffect);
            copy.team = team;
            copy.Add(this);
            statusEffects.Add(statusEffect.type, copy);
        }
        else
        {
            statusEffects[statusEffect.type].Stack(statusEffect);
        }
    }

    public virtual void ApplyStatusEffects(IEnumerable<StatusEffect> newStatusEffects, Team team)
    {
        foreach (var effect in newStatusEffects) { ApplyStatusEffect(effect, team); }
    }

    public virtual void HandleDamage(float damageAmount) { health -= damageAmount; }

    public virtual void OnImmune(DamageType damageType)
    {
        if (damageType == DamageType.Generic) { _flasher.StartFlash(1, 0.4f, Color.white, 0.5f, true); }
        if (immuneSound) { _animatorAudio.PlayOneShot(immuneSound); }
    }

    public virtual void StartDeath()
    {
        if (state != DamageableState.Alive) { return; }

        health = 0;
        state = DamageableState.Dying;
        _deathCounter = 0;

        if (deathSound) { AudioManager.instance.PlayOneShot(deathSound); }
      
        if (deathFX != FXType.None)
        {
            if (deathFXAmount > 1)
            {
                StartCoroutine(SpawnDeathFXOvertime());
            }
            else
            {
                FXManager.instance.SpawnFX(deathFX, position);
            }
        }

        if (onStartDeath != null) { onStartDeath.Invoke(); }
    }

    public IEnumerator SpawnDeathFXOvertime()
    {
        var delay = new WaitForSeconds(deathTime / deathFXAmount);
        Bounds area;

        for (var a = 0; a < deathFXAmount; a++)
        {    
            if (deathFXBoundsOverride)
            {
                area = deathFXBoundsOverride.bounds;
            }
            else
            {
                area = _collider2D ? _collider2D.bounds : new Bounds(position, new Vector3(1, 1, 0));
            }
            
            FXManager.instance.SpawnFX(deathFX, Extensions.randomInsideBounds(area));
            yield return delay;
        }
    }

    public IEnumerator FadeOut(float time, bool destroy)
    {
        var timer = 0f;

        //Turn on fade
        foreach (var renderer in _flasher.renderers)
        {
            renderer.material.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            renderer.material.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            renderer.material.SetInt("_ZWrite", 0);
            renderer.material.DisableKeyword("_ALPHATEST_ON");
            renderer.material.EnableKeyword("_ALPHABLEND_ON");
            renderer.material.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            renderer.material.renderQueue = 3000;
        }

        while (timer < time)
        {
            timer += Time.deltaTime;
            foreach (var renderer in _flasher.renderers)
            {
                if (renderer != null)
                {
                    renderer.color = Color.Lerp(Color.white, Color.clear, timer / time);
                }
            }
            yield return null;
        }

        if (destroy) { Destroy(gameObject); }
    }

    public virtual void EndDeath()
    {
        if (deathEndSound) { AudioManager.instance.PlayOneShot(deathEndSound); }
        if (onEndDeath != null) { onEndDeath.Invoke(); }
        if (destroyOnDeath) { Destroy(gameObject); }
    }

    public virtual void DestroySelf(float delay) { Destroy(gameObject, delay); }

    public void SetInvincible(bool value) { invincible = value; }
    public void SetTargetable(bool value) { notTargetable = !value; }

    public Vector3 GetRandomFXPosition()
    {
        Vector2 fxPosition;

        if(deathFXBoundsOverride != null)
        {
            fxPosition = Extensions.randomInsideBounds(deathFXBoundsOverride.bounds);
        }
        else if (collider2D)
        {
            fxPosition = Extensions.randomInsideBounds(collider2D.bounds);
        }
        else
        {
            fxPosition = (Vector2)position + Random.insideUnitCircle;
        }

        fxPosition.y += 0.5f;
        return fxPosition;
    }

    public virtual bool OnEnterLiquid(Water water)
    {
        foreach (var s in statusEffects)
        {
            if (s.Key == StatusEffectsType.Burn) { s.Value.lifeSpan = 0; }
        }

        return !statusImmunities.Contains(StatusEffectsType.Burn);
    }

    public virtual void OnExitLiquid() { }
}
