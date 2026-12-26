using System;
using UnityEngine;

public interface IHasOnDestroy
{
    Action onDestroy { get; set; }
    Transform transform { get; }
    void OnDestroy();
}
