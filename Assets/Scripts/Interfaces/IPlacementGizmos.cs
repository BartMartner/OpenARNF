using UnityEngine;

/// <summary>
/// A behaviour whose selection gizmos can be drawn at a given origin and rotation. Implementations may be
/// called on prefab assets and must not write fields.
/// </summary>
public interface IPlacementGizmos
{
    void DrawPlacementGizmos(Vector3 origin, Quaternion rotation);
}
