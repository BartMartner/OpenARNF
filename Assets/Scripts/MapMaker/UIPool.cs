using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Rows of one prefab under one parent, reused: showing n rows activates the first n, instantiating only when
/// more are needed than have ever been shown, and hides the rest.
/// </summary>
public sealed class UIPool<T> where T : Component
{
    private readonly T _prefab;
    private readonly Transform _parent;
    private readonly List<T> _rows = new();

    public UIPool(T prefab, Transform parent)
    {
        _prefab = prefab;
        _parent = parent;
    }

    /// <summary>Shows exactly <paramref name="count"/> rows and returns them, in order.</summary>
    public IReadOnlyList<T> Show(int count)
    {
        while (_rows.Count < count) _rows.Add(Object.Instantiate(_prefab, _parent));
        for (var i = 0; i < _rows.Count; i++) _rows[i].gameObject.SetActive(i < count);
        return _rows;
    }
}
