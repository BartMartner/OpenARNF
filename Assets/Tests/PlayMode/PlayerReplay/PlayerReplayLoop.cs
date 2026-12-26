#if UNITY_EDITOR
using System;
using UnityEngine.LowLevel;
using UnityEngine.PlayerLoop;

/// <summary>
/// Hooks into the player loop: advances replay input at the end of PreUpdate, after the Input System's update, counts fixed steps, and samples
/// at the start of PostLateUpdate, after every Update, coroutine and LateUpdate of the frame.
/// </summary>
public static class PlayerReplayLoop
{
    private struct ReplayAdvance { }
    private struct ReplayFixedStep { }
    private struct ReplaySample { }

    public static Action onAdvance;
    public static Action onSample;

    /// <summary>Fixed steps run so far in the current frame.</summary>
    public static int fixedSteps { get; private set; }

    private static bool _installed;

    public static void Install()
    {
        if (_installed) return;
        var loop = PlayerLoop.GetCurrentPlayerLoop();
        Append(ref loop, typeof(PreUpdate), new PlayerLoopSystem { type = typeof(ReplayAdvance), updateDelegate = Advance });
        Prepend(ref loop, typeof(FixedUpdate), new PlayerLoopSystem { type = typeof(ReplayFixedStep), updateDelegate = FixedStep });
        Prepend(ref loop, typeof(PostLateUpdate), new PlayerLoopSystem { type = typeof(ReplaySample), updateDelegate = Sample });
        PlayerLoop.SetPlayerLoop(loop);
        _installed = true;
    }

    public static void Uninstall()
    {
        if (!_installed) return;
        var loop = PlayerLoop.GetCurrentPlayerLoop();
        Remove(ref loop, typeof(ReplayAdvance));
        Remove(ref loop, typeof(ReplayFixedStep));
        Remove(ref loop, typeof(ReplaySample));
        PlayerLoop.SetPlayerLoop(loop);
        _installed = false;
        onAdvance = null;
        onSample = null;
    }

    private static void Advance() => onAdvance?.Invoke();

    private static void FixedStep() => fixedSteps++;

    private static void Sample()
    {
        onSample?.Invoke();
        fixedSteps = 0;
    }

    private static void Prepend(ref PlayerLoopSystem root, Type phase, PlayerLoopSystem system) => Insert(ref root, phase, system, false);

    private static void Append(ref PlayerLoopSystem root, Type phase, PlayerLoopSystem system) => Insert(ref root, phase, system, true);

    private static void Insert(ref PlayerLoopSystem root, Type phase, PlayerLoopSystem system, bool atEnd)
    {
        for (var i = 0; i < root.subSystemList.Length; i++)
        {
            if (root.subSystemList[i].type != phase) continue;
            var list = root.subSystemList[i].subSystemList ?? Array.Empty<PlayerLoopSystem>();
            var updated = new PlayerLoopSystem[list.Length + 1];
            var index = atEnd ? list.Length : 0;
            Array.Copy(list, 0, updated, 0, index);
            updated[index] = system;
            Array.Copy(list, index, updated, index + 1, list.Length - index);
            root.subSystemList[i].subSystemList = updated;
            return;
        }

        throw new InvalidOperationException("Player loop has no " + phase.Name + " phase.");
    }

    private static void Remove(ref PlayerLoopSystem root, Type type)
    {
        for (var i = 0; i < root.subSystemList.Length; i++)
        {
            var list = root.subSystemList[i].subSystemList;
            if (list == null) continue;
            var index = Array.FindIndex(list, s => s.type == type);
            if (index < 0) continue;
            var updated = new PlayerLoopSystem[list.Length - 1];
            Array.Copy(list, 0, updated, 0, index);
            Array.Copy(list, index + 1, updated, index, list.Length - index - 1);
            root.subSystemList[i].subSystemList = updated;
        }
    }
}
#endif
