#if UNITY_EDITOR
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;

/// <summary>One row per frame of what a player can observe: position, velocity, collisions, collider, animator, hp/energy.</summary>
public class PlayerReplayDigest
{
    private readonly Player _player;
    private readonly BoxCollider2D _box;
    private readonly List<string> _columns = new();
    private readonly List<string> _rows = new();
    private readonly StringBuilder _row = new();
    private bool _first = true;

    public PlayerReplayDigest(Player player)
    {
        _player = player;
        _box = player.GetComponent<BoxCollider2D>();
    }

    public int count => _rows.Count;

    public void Capture(int frame, int fixedSteps)
    {
        _row.Clear();
        var p = _player;
        var c = p.controller2D.collisions;

        Add("f", frame);
        Add("fs", fixedSteps);
        Add("px", p.transform.position.x);
        Add("py", p.transform.position.y);
        Add("vx", p.velocity.x);
        Add("vy", p.velocity.y);
        Add("face", p.facing.ToString());
        Add("rot", Mathf.RoundToInt(p.transform.eulerAngles.y) + "," + Mathf.RoundToInt(p.transform.eulerAngles.z));
        Add("coll", (c.below ? "B" : ".") + (c.above ? "A" : ".") + (c.left ? "L" : ".") + (c.right ? "R" : "."));
        Add("box", F(_box.size.x) + "," + F(_box.size.y) + "," + F(_box.offset.x) + "," + F(_box.offset.y));
        Add("ylook", p.mainCamera ? p.mainCamera.yLookMod : 0f);
        AddAnimator(p.animator);
        Add("hp", p.health);
        Add("en", p.energy);

        _rows.Add(_row.ToString());
        _first = false;
    }

    private void AddAnimator(Animator animator)
    {
        if (!animator)
        {
            Add("anim", "-");
            return;
        }

        Add("anim", animator.GetCurrentAnimatorStateInfo(0).shortNameHash);
        foreach (var parameter in animator.parameters)
        {
            var column = "a." + parameter.name;
            switch (parameter.type)
            {
                case AnimatorControllerParameterType.Float: Add(column, animator.GetFloat(parameter.nameHash)); break;
                case AnimatorControllerParameterType.Int: Add(column, animator.GetInteger(parameter.nameHash)); break;
                default: Add(column, animator.GetBool(parameter.nameHash)); break;
            }
        }
    }

    public string ToText(string header)
    {
        var sb = new StringBuilder();
        sb.Append(header.TrimEnd()).Append('\n');
        sb.Append(string.Join(" ", _columns)).Append('\n');
        foreach (var row in _rows) sb.Append(row).Append('\n');
        return sb.ToString();
    }

    private static string F(float value) => value.ToString("G9", CultureInfo.InvariantCulture);

    private void Add(string column, float value) => Add(column, F(value));
    private void Add(string column, int value) => Add(column, value.ToString(CultureInfo.InvariantCulture));
    private void Add(string column, bool value) => Add(column, value ? "1" : "0");

    private void Add(string column, string value)
    {
        if (_first) _columns.Add(column);
        if (_row.Length > 0) _row.Append(' ');
        _row.Append(value);
    }
}
#endif
