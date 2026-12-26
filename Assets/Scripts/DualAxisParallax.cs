using UnityEngine;

public class DualAxisParallax : ParallaxLayer
{
    [Range(0,1)]
    public float xAmount;
    [Range(0, 1)]
    public float yAmount;

    protected override void Place(Vector3 cameraPosition)
    {
        var original = transform.parent ? transform.parent.TransformPoint(originalLocalPosition) : originalLocalPosition;
        transform.position = new Vector3(Mathf.Lerp(original.x, cameraPosition.x, xAmount), Mathf.Lerp(original.y, cameraPosition.y, yAmount), originalLocalPosition.z);
    }
}
