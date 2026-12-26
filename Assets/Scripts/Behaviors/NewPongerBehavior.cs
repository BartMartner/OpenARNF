using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

public class NewPongerBehavior : BaseMovementBehaviour, IPlacementGizmos, IEntryThreat
{
    public float speed = 5f;
    public Vector3 startingDirection = new(1, 1, 0);
    public bool randomStartingDirection = true;
    public float acceleration;
    public float minSpeed;
    public float waitTime;
    public UnityEvent onWaitStart;
    public UnityEvent onSwitchDirections;

    private float _currentSpeed;
    public float currentSpeed => _currentSpeed;

    private Vector3 _direction;
    public Vector3 direction => _direction;

    private float _yDirection;
    private float _xDirection;
    private Controller2D _controller2D;
    private bool _switchingDirections;

    public bool smartPonging;
    public float smarts;

    [Header("Sinusodal")]
    public float sineAmplitude;
    public float sinePeriod;
    private float _sineTime;
    private float _sine;
    private float _lastSine;
    private bool _wait;

    protected override void Start()
    {
        base.Start();
        _controller2D = GetComponent<Controller2D>();
        if (randomStartingDirection)
        {
            _direction = new Vector3
            {
                x = Random.value > 0.5f ? 1 : -1,
                y = Random.value > 0.5f ? 1 : -1
            };
        }
        else
        {
            _direction = startingDirection;
        }

        _direction.Normalize();
        _yDirection = Mathf.Abs(_direction.y);
        _xDirection = Mathf.Abs(_direction.x);
    }

    private void FixedUpdate()
    {
        if(!_switchingDirections && (_controller2D.collisions.above || _controller2D.collisions.below || _controller2D.collisions.right || _controller2D.collisions.left))
        {
            StartCoroutine(SwitchDirections());
        }

        if (_wait) return;

        if (acceleration != 0)
        {
            if (_currentSpeed < speed * _slowMod)
            {
                _currentSpeed += acceleration * Time.deltaTime;
            }
            else
            {
                _currentSpeed = speed * _slowMod;
            }
        }
        else
        {
            _currentSpeed = speed * _slowMod;
        }

        if (sinePeriod > 0 && sineAmplitude != 0)
        {
            _sineTime += Time.deltaTime / sinePeriod;
            if (_sineTime > 1) { _sineTime = 0; }
            _lastSine = _sine;
            _sine = Mathf.Sin(_sineTime * (2 * Mathf.PI)); //multiply by speed, because that's the distance moved in that amount of time
            var movement = Vector3.right * (_currentSpeed * Time.deltaTime) + Vector3.up * ((_sine - _lastSine) * sineAmplitude);
            movement = Quaternion.FromToRotation(Vector3.right, _direction) * movement;
            _controller2D.Move(transform.rotation * movement);
        }
        else
        {
            _controller2D.Move(transform.rotation * _direction * (Time.deltaTime * _currentSpeed));
        }
    }

    public IEnumerator SwitchDirections()
    {
        _switchingDirections = true;

        var above = _controller2D.collisions.above;
        var below = _controller2D.collisions.below;
        var left = _controller2D.collisions.left;
        var right = _controller2D.collisions.right;
        var ySwitch = above || below;
        var xSwitch = left || right;
        
        if (waitTime > 0)
        {
            if(onWaitStart != null)
            {
                onWaitStart.Invoke();
            }

            _wait = true;
            yield return new WaitForSeconds(waitTime);
            _wait = false;
        }

        if (onSwitchDirections != null)
        {
            onSwitchDirections.Invoke();
        }

        _currentSpeed = minSpeed;

        if(xSwitch && ySwitch)
        {
            _direction.y = _direction.y < 0 ? _yDirection : -_yDirection;
            _direction.x = _direction.x < 0 ? _xDirection : -_xDirection;
        }
        else if (smartPonging && PlayerManager.instance.GetClosestPlayerTransform(transform.position) is var target && target)
        {
            var playerDelta = (target.position - transform.position);
            var playerDirection = playerDelta.normalized;
            var playerDistance = playerDelta.magnitude;
            var playerSeen = !Physics2D.Raycast(transform.position, playerDirection, playerDistance, _controller2D.collisionMask);

            if (ySwitch)
            {
                _direction.y = above ? -_yDirection : _yDirection;
            }
            else
            {
                if (playerSeen || smarts == 0)
                {
                    _direction.y = playerDirection.y > 0 ? _yDirection : -_yDirection;
                }
                else
                {
                    _direction.y = _direction.y < 0 ? -_yDirection : _yDirection;
                }
            }

            if (xSwitch)
            {
                _direction.x = right ? -_xDirection : _xDirection;
            }
            else
            {
                if (playerSeen || smarts == 0)
                {
                    _direction.x = playerDirection.x > 0 ? _xDirection : -_xDirection;
                }
                else
                {
                    _direction.x = _direction.x < 0 ? -_xDirection : _xDirection;
                }
            }

            _direction.Normalize();
            if (smarts > 0 && playerSeen)
            {
                _direction.y = Mathf.Sign(_direction.y) * Mathf.Lerp(Mathf.Abs(_direction.y), Mathf.Abs(playerDirection.y), smarts);
                _direction.x = Mathf.Sign(_direction.x) * Mathf.Lerp(Mathf.Abs(_direction.x), Mathf.Abs(playerDirection.x), smarts);
            }
        }
        else
        {
            if (ySwitch)
            {
                _direction.y = above ? -_yDirection : _yDirection;
            }
            else
            {
                _direction.y = _direction.y < 0 ? -_yDirection : _yDirection;
            }

            if (xSwitch)
            {
                _direction.x = right ? -_xDirection : _xDirection;
            }
            else
            {
                _direction.x = _direction.x < 0 ? -_xDirection : _xDirection;
            }

            _direction.Normalize();
        }

        while ((_controller2D.collisions.below && _direction.y > 0) ||
             (_controller2D.collisions.left && _direction.x > 0) ||
             (_controller2D.collisions.right && _direction.x < 0) ||
             (_controller2D.collisions.above && _direction.y < 0))
        {
            yield return null;
        }

        _switchingDirections = false;
    }    

    public void OnDrawGizmosSelected()
    {
        DrawPlacementGizmos(transform.position, transform.rotation);
    }

    public void DescribeEntryThreats(in EntryThreatContext context, List<EntryThreat> threats)
    {
        EntryThreat.Pong(threats, this, context, randomStartingDirection, startingDirection);
    }

    public void DrawPlacementGizmos(Vector3 origin, Quaternion rotation)
    {
        var time = 0f;
        var lastPoint = origin;
        var sineTime = 0f;
        var sine = 0f;
        var frame = 1 / 60f;
        var forward = rotation * Vector3.right;

        while (time < sinePeriod)
        {
            time += frame;

            sineTime += frame / sinePeriod;

            if (sineTime > 1) { sineTime = 0; }

            var lastSine = sine;
            sine = Mathf.Sin(sineTime * (2 * Mathf.PI));

            var movement = (forward * speed * frame) + Vector3.up * (sine - lastSine) * sineAmplitude;

            Debug.DrawLine(lastPoint, lastPoint + movement);
            lastPoint = lastPoint + movement;
        }
    }
}
