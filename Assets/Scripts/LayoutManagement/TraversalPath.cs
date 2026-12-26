using System;
using Newtonsoft.Json;
using UnityEngine;

[Serializable]
public class TraversalPath
{
    public TraversalPathPoint from;
    public TraversalPathPoint to;
    [JsonProperty(PropertyName = "lim")]
    public TraversalLimitations limitations;
    [JsonProperty(PropertyName = "recip")]
    public bool reciprocal;

    public bool FitsDirection(Vector2 direction, bool tightFit)
    {
        var toMid = to.GetMidPoint();
        var fromMid = from.GetMidPoint();
        var pathDirection = new Vector2(Extensions.SignOrZero(toMid.x - fromMid.x), Extensions.SignOrZero(toMid.y - fromMid.y));

        if (((!tightFit && pathDirection.x == 0) || Mathf.Approximately(pathDirection.x, Extensions.SignOrZero(direction.x))) && ((!tightFit && pathDirection.y == 0) || Mathf.Approximately(pathDirection.y, Extensions.SignOrZero(direction.y))))
        {
            return true;
        }

        if (!reciprocal) return false;
        
        pathDirection = new Vector2(Extensions.SignOrZero(fromMid.x - toMid.x), Extensions.SignOrZero(fromMid.y - toMid.y));
        return ((!tightFit && pathDirection.x == 0) || Mathf.Approximately(pathDirection.x, Extensions.SignOrZero(direction.x))) && ((!tightFit && pathDirection.y == 0) || Mathf.Approximately(pathDirection.y, Extensions.SignOrZero(direction.y)));

    }
}