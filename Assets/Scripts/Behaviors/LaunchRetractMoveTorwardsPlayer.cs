using System.Collections;
using UnityEngine;
using UnityEngine.Events;

public class LaunchRetractMoveTorwardsPlayer : MonoBehaviour, IPausable, IPlacementGizmos
{
    public float speed = 1f;
    public float retractDistance;
    public float retractSpeed = 1f;
    public float launchDistance = 5f;
    public float launchSpeed = 5f;
    private float _maxDistance;
    public Transform anchor;
    private Controller2D _controller2D;
    private bool _lerping;

    public UnityEvent onLauchStart;
    public UnityEvent onLauchEnd;
    public UnityEvent onRetractStart;
    public UnityEvent onRertactEnd;

    // Use this for initialization
    private void Awake ()
    {
        _controller2D = GetComponent<Controller2D>();
	}
	
	// Update is called once per frame
	private void Update ()
    {
        var target = PlayerManager.instance.GetClosestPlayer(transform.position);
        if (!target) return;
        var direction = (target.transform.position - transform.position).normalized;
        var newPosition = transform.position + direction * (speed * Time.deltaTime);
        var distanceFromAnchor = Vector3.Distance(newPosition, anchor.position);
        if (distanceFromAnchor > _maxDistance)
        {
            direction = (anchor.position - newPosition).normalized;
            newPosition += direction * (distanceFromAnchor - _maxDistance);
        }

        if (_controller2D)
        {
            var movement = newPosition - transform.position;
            if (movement != Vector3.zero)
            {
                _controller2D.Move(movement);
            }
        }
        else
        {
            transform.position = newPosition;
        }
    }

    public void OnDrawGizmosSelected()
    {
        DrawPlacementGizmos(transform.position, transform.rotation);
    }

    public void DrawPlacementGizmos(Vector3 origin, Quaternion rotation)
    {
        if (!anchor) { return; }

        var anchorPoint = origin + rotation * (anchor.position - transform.position);
        Extensions.DrawCircle(anchorPoint, retractDistance);
        Extensions.DrawCircle(anchorPoint, launchDistance);
    }

    public void LaunchAtPlayer()
    {
        if (!_lerping && !Mathf.Approximately(_maxDistance, launchDistance))
        {
            StartCoroutine(LerpMaxDistance(launchDistance, launchSpeed, onLauchStart, onLauchEnd));
        }
    }

    public void Retract()
    {
        StartCoroutine(LerpMaxDistance(retractDistance, retractSpeed, onRetractStart, onRertactEnd));
    }

    public IEnumerator LerpMaxDistance(float newMaxDistance, float changeSpeed, UnityEvent onStart, UnityEvent onEnd)
    {
        _lerping = true;

        if(onStart != null)
        {
            onStart.Invoke();
        }

        var origSpeed = speed;
        speed = changeSpeed;
        while(!Mathf.Approximately(_maxDistance, newMaxDistance))
        {
            _maxDistance = Mathf.MoveTowards(_maxDistance, newMaxDistance, changeSpeed * Time.deltaTime);
            yield return null;
        }
        speed = origSpeed;

        if(onEnd != null)
        {
            onEnd.Invoke();
        }

        _lerping = false;
    }


    public void Pause()
    {
        enabled = false;
    }

    public void Unpause()
    {
        enabled = true;
    }
}
