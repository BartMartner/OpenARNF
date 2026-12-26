using System.Collections;
using UnityEngine;
using UnityEngine.Events;

public class JumpWithPlayer : MonoBehaviour
{
    public bool jumping;
    public float maxJumpHeight = Constants.startingMaxJumpHeight;
    public float minJumpHeight = 0.5f;
    public float timeToJumpApex = Constants.startingJumpTime;
    public float delay = 0.1f;

    private Vector2 _velocity;
    public Vector2 velocity => _velocity;

    public UnityEvent onJumpStart;
    public UnityEvent onJumpEnd;

    private float _gravity;
    private float _maxJumpVelocity;
    private float _minJumpVelocity;
    private Controller2D _controller2D;
    private Room _room;

    private void Start ()
    {
        _controller2D = GetComponent<Controller2D>();
        _room = GetComponentInParent<Room>() ?? LayoutManager.RoomAt(transform.position);
	}

    private void Update ()
    {
        var player = LayoutManager.Entrant(_room);
        if (!player || player.state != DamageableState.Alive) return;
        if (jumping || !player.controller.GetButton(player.jumpString)) return;
        Debug.Log("Jump");
        StartCoroutine(Jump(player));
    }

    private void CalculateJump()
    {
        _gravity = -(2 * maxJumpHeight) / Mathf.Pow(timeToJumpApex, 2);
        _maxJumpVelocity = Mathf.Abs(_gravity) * timeToJumpApex;
        _minJumpVelocity = Mathf.Sqrt(2 * Mathf.Abs(_gravity) * minJumpHeight);
    }

    private IEnumerator Jump(Player player)
    {
        jumping = true;

        yield return new WaitForSeconds(delay);

        CalculateJump();

        onJumpStart.Invoke();

        _velocity.y = _maxJumpVelocity;

        while(player && player.controller.GetButton(player.jumpString) && !_controller2D.topEdge.touching)
        {
            _velocity.y += _gravity * Time.deltaTime;
            _controller2D.Move(_velocity * Time.deltaTime);
            yield return null;
        }

        if (velocity.y > _minJumpVelocity)
        {
            _velocity.y = _minJumpVelocity;
        }

        while(!_controller2D.bottomEdge.touching)
        {
            _velocity.y += (player ? player.gravity : _gravity) * Time.deltaTime;
            _controller2D.Move(_velocity * Time.deltaTime);
            yield return null;
        }

        onJumpEnd.Invoke();

        _velocity = Vector2.zero;
        jumping = false;
    }
}
