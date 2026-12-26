using UnityEngine;

public class Controller2D : BoundsCheck
{
    float maxClimbAngle = 80;
    const float maxDescendAngle = 80;
    static readonly float MaxDescendTan = Mathf.Tan(maxDescendAngle * Mathf.Deg2Rad);

    public CollisionInfo collisions;
    public bool resistConveyorsAndIce;
    private bool _applyGravity;

    protected override void Start()
    {
        base.Start();
        collisions.faceDir = 1;
    }

    public override void FixedUpdate()
    {
        base.FixedUpdate();
        if (_applyGravity) { Move(transform.up * Physics2D.gravity.y * Time.deltaTime); }
    }

    public void SetGravity(bool toggle)
    {
        _applyGravity = toggle;
    }

    public void Move(Vector2 moveAmount, bool resetCollisions = true)
    {
        moveAmount = transform.InverseTransformDirection(moveAmount);

        UpdateRaycastOrigins();

        if (resetCollisions) { collisions.Reset(); }
        collisions.moveAmountOld = moveAmount;

        var previous = Physics2D.queriesHitTriggers;
        Physics2D.queriesHitTriggers = false;

        if (moveAmount.x != 0)
        {
            collisions.faceDir = (int)Mathf.Sign(moveAmount.x);
        }

        if (moveAmount.y < 0)
        {
            DescendSlope(ref moveAmount);
        }

        HorizontalCollisions(ref moveAmount);
        if (moveAmount.y != 0)
        {
            VerticalCollisions(ref moveAmount);
        }

        Physics2D.queriesHitTriggers = previous;

        //translating in a space rotated 180 degrees about y leaves float error in z
        var z = transform.position.z;
        transform.Translate(moveAmount, Space.Self);
        var position = transform.position;
        position.z = z;
        transform.position = position;
    }

    void HorizontalCollisions(ref Vector2 moveAmount)
    {
        float directionX = collisions.faceDir;
        var rayLength = Mathf.Abs(moveAmount.x) + skinWidth;

        if (Mathf.Abs(moveAmount.x) < skinWidth)
        {
            rayLength = 2 * skinWidth;
        }

        Vector2 rayOrigin;
        RaycastHit2D hit;

        for (var i = 0; i < horizontalRayCount; i++)
        {
            rayOrigin = (directionX == -1) ? bottomLeft : bottomRight;
            rayOrigin += _up * (horizontalRaySpacing * i);
            hit = Physics2D.Raycast(rayOrigin, _right * directionX, rayLength, collisionMask);

            //Debug.DrawRay(rayOrigin, _right * directionX, Color.red);

            if (hit)
            {
                if (hit.distance == 0)
                {
                    continue;
                }

                var slopeAngle = Vector2.Angle(hit.normal, _up);

                if (i == 0 && slopeAngle <= maxClimbAngle)
                {
                    if (collisions.descendingSlope)
                    {
                        collisions.descendingSlope = false;
                        moveAmount = collisions.moveAmountOld;
                    }
                    float distanceToSlopeStart = 0;
                    if (slopeAngle != collisions.slopeAngleOld)
                    {
                        distanceToSlopeStart = hit.distance - skinWidth;
                        moveAmount.x -= distanceToSlopeStart * directionX;
                    }
                    ClimbSlope(ref moveAmount, slopeAngle);
                    moveAmount.x += distanceToSlopeStart * directionX;
                }

                if (!collisions.climbingSlope || slopeAngle > maxClimbAngle)
                {
                    moveAmount.x = (hit.distance - skinWidth) * directionX;
                    rayLength = hit.distance;

                    if (collisions.climbingSlope)
                    {
                        moveAmount.y = Mathf.Tan(collisions.slopeAngle * Mathf.Deg2Rad) * Mathf.Abs(moveAmount.x);
                    }

                    collisions.left = directionX == -1;
                    collisions.right = directionX == 1;
                }
            }
        }
    }

    void VerticalCollisions(ref Vector2 moveAmount)
    {
        var directionY = Mathf.Sign(moveAmount.y);
        var rayLength = Mathf.Abs(moveAmount.y) + skinWidth;

        Vector2 rayOrigin;
        RaycastHit2D hit;
        var climbTan = collisions.climbingSlope ? Mathf.Tan(collisions.slopeAngle * Mathf.Deg2Rad) : 0f;

        for (var i = 0; i < verticalRayCount; i++)
        {
            rayOrigin = (directionY == -1) ? bottomLeft : topLeft;
            rayOrigin += _right * (verticalRaySpacing * i + moveAmount.x);
            hit = Physics2D.Raycast(rayOrigin, _up * directionY, rayLength, collisionMask);

            //Debug.DrawRay(rayOrigin, _up * directionY, Color.red);

            if (hit)
            {
                var down = moveAmount.y < 0;

                moveAmount.y = (hit.distance - skinWidth) * directionY;
                rayLength = hit.distance;

                if (collisions.climbingSlope)
                {
                    moveAmount.x = moveAmount.y / climbTan * Mathf.Sign(moveAmount.x);
                }

                collisions.below = directionY == -1;
                collisions.above = directionY == 1;
            }
        }

        if (collisions.climbingSlope)
        {
            var directionX = Mathf.Sign(moveAmount.x);
            rayLength = Mathf.Abs(moveAmount.x) + skinWidth;
            rayOrigin = ((directionX == -1) ? bottomLeft : bottomRight) + _up * moveAmount.y;
            hit = Physics2D.Raycast(rayOrigin, _right * directionX, rayLength, collisionMask);

            if (hit)
            {
                var slopeAngle = Vector2.Angle(hit.normal, _up);
                if (slopeAngle != collisions.slopeAngle)
                {
                    moveAmount.x = (hit.distance - skinWidth) * directionX;
                    collisions.slopeAngle = slopeAngle;
                }
            }
        }
    }

    void ClimbSlope(ref Vector2 moveAmount, float slopeAngle)
    {
        var moveDistance = Mathf.Abs(moveAmount.x);
        var climbmoveAmountY = Mathf.Sin(slopeAngle * Mathf.Deg2Rad) * moveDistance;

        if (moveAmount.y <= climbmoveAmountY)
        {
            moveAmount.y = climbmoveAmountY;
            moveAmount.x = Mathf.Cos(slopeAngle * Mathf.Deg2Rad) * moveDistance * Mathf.Sign(moveAmount.x);
            collisions.below = true;
            collisions.climbingSlope = true;
            collisions.slopeAngle = slopeAngle;
        }
    }

    void DescendSlope(ref Vector2 moveAmount)
    {
        var directionX = Mathf.Sign(moveAmount.x);
        var rayOrigin = (directionX == -1) ? bottomRight : bottomLeft;
        // No hit beyond this can pass the descend check below, since slopeAngle is capped at maxDescendAngle.
        var rayLength = 2 * skinWidth + MaxDescendTan * Mathf.Abs(moveAmount.x);
        var hit = Physics2D.Raycast(rayOrigin, -_up, rayLength, collisionMask);

        if (hit)
        {
            var transformedNormal = transform.InverseTransformDirection(hit.normal);
            var slopeAngle = Vector2.Angle(hit.normal, _up);
            if (slopeAngle != 0 && slopeAngle <= maxDescendAngle)
            {
                if (Mathf.Sign(transformedNormal.x) == directionX)
                {
                    if (hit.distance - skinWidth <= Mathf.Tan(slopeAngle * Mathf.Deg2Rad) * Mathf.Abs(moveAmount.x))
                    {
                        var moveDistance = Mathf.Abs(moveAmount.x);
                        var descendmoveAmountY = Mathf.Sin(slopeAngle * Mathf.Deg2Rad) * moveDistance;
                        moveAmount.x = Mathf.Cos(slopeAngle * Mathf.Deg2Rad) * moveDistance * Mathf.Sign(moveAmount.x);
                        moveAmount.y -= descendmoveAmountY;

                        collisions.slopeAngle = slopeAngle;
                        collisions.descendingSlope = true;
                        collisions.below = true;
                    }
                }
            }
        }
    }

    public struct CollisionInfo
    {
        public bool above, below;
        public bool left, right;

        public bool climbingSlope;
        public bool descendingSlope;
        public float slopeAngle, slopeAngleOld;
        public Vector2 moveAmountOld;
        public int faceDir;

        public void Reset()
        {
            above = below = false;
            left = right = false;
            climbingSlope = false;
            descendingSlope = false;

            slopeAngleOld = slopeAngle;
            slopeAngle = 0;
        }
    }

}
