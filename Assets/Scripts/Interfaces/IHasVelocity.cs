using UnityEngine;

public interface IHasVelocity
{
    Transform transform { get; }
    Vector2 velocity { get; set; }
}
