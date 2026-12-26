using UnityEngine;

public class Parallax : ParallaxLayer
{
    [Range(0,1)]
    public float amount;

    protected override void Place(Vector3 cameraPosition)
    {
        if (amount == 1)
        {
            var position = cameraPosition;
            position.z = originalLocalPosition.z;
            transform.position = position;
        }
        else if (amount != 0)
        {
            var position = Vector3.Lerp(transform.parent.TransformPoint(originalLocalPosition), cameraPosition, amount);
            position.z = originalLocalPosition.z;
            transform.position = position;
        }
    }
}
