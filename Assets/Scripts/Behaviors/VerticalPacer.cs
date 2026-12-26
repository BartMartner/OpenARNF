using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

public class VerticalPacer : BaseMovementBehaviour, IPlacementGizmos, IEntryThreat
{
    public float speed = 5f;
    public bool up;
    public UnityEvent onChangeDirection;

    [Tooltip("Range of 0 means pace until collision")]
    [Range(0,24)]
    public float range;

    private Controller2D _controller2D;
    private Vector3 _lastDirectionFlipPosition;
    
    protected void Awake()
    {
        _controller2D = GetComponent<Controller2D>();
        _lastDirectionFlipPosition = transform.position + (up ? -1 : 1) * transform.up* range * 0.5f;

        if(!_controller2D && range <= 0)
        {
            Debug.LogWarning(gameObject.name + "'s vertical pacer found no _controller2D and has a range of 0");
        }
    }

    public void Update()
    {
        bool changeDirection;

        if (_controller2D)
        {
            if (_controller2D.topEdge.touching && _controller2D.bottomEdge.touching)
            {
                return;
            }

            _controller2D.Move((up ? transform.up : -transform.up) * (speed * _slowMod * Time.deltaTime));

            changeDirection = (up && _controller2D.topEdge.touching) || (!up && _controller2D.bottomEdge.touching) || (range > 0 && Vector3.Distance(transform.position, _lastDirectionFlipPosition) > range);
        }
        else
        {
            transform.position += (up ? transform.up : -transform.up) * (speed * _slowMod * Time.deltaTime);
            changeDirection = (range > 0 && Vector3.Distance(transform.position, _lastDirectionFlipPosition) > range);
        }

        if (!changeDirection) return;
        onChangeDirection.Invoke();
        up = !up;
        _lastDirectionFlipPosition = transform.position;
    }

    private void OnDrawGizmosSelected()
    {
        DrawPlacementGizmos(transform.position, transform.rotation);
    }

    public void DrawPlacementGizmos(Vector3 origin, Quaternion rotation)
    {
        if (range <= 0) { return; }

        var axis = rotation * Vector3.up;
        var gizmoUp = origin + axis * 0.5f * range;
        var gizmoDown = origin - axis * 0.5f * range;
        Debug.DrawLine(origin, gizmoUp);
        Debug.DrawLine(gizmoUp - Vector3.right * 0.5f, gizmoUp + Vector3.right * 0.5f);
        Debug.DrawLine(origin, gizmoDown);
        Debug.DrawLine(gizmoDown - Vector3.right * 0.5f, gizmoDown + Vector3.right * 0.5f);
    }

    public void DescribeEntryThreats(in EntryThreatContext context, List<EntryThreat> threats)
    {
        var axis = context.rotation * Vector3.up;
        threats.Add(EntryThreat.Heading(this, context.origin, up ? axis : -axis));
    }
}
