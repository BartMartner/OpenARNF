#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;

/// <summary>
/// A frame-indexed input recording. Text format: header lines ("key value"), then "@frame" lines that change
/// channels from that frame on ("H=0.5", "+Jump", "-Jump"), and optional "expect @frame column=value" lines.
/// </summary>
public class PlayerReplayRecording
{
    public static readonly string[] axisChannels = { "Horizontal", "Vertical", "WeaponsHorizontal", "WeaponsVertical" };

    public static readonly string[] buttonChannels =
    {
        "Jump", "Attack", "SpecialMove", "ActivatedItem", "LockPosition", "WeaponWheel",
        "AngleUp", "AngleDown", "WeaponsCancel", "PageLeft", "PageRight"
    };

    private static readonly string[] _axisShortNames = { "H", "V", "WH", "WV" };

    private static readonly Dictionary<string, string> _axisAliases = new()
    {
        { "H", "Horizontal" }, { "V", "Vertical" }, { "WH", "WeaponsHorizontal" }, { "WV", "WeaponsVertical" }
    };

    public string name;
    public string scene;
    public string station;
    public string prefab = "Assets/Prefabs/Player.prefab";
    public List<string> items = new();
    public bool wallJump = true;
    public int seed = 1;
    public float dt = 1f / 60f;
    public int frames;
    public string sha1;
    public readonly List<string> expects = new();

    private readonly List<float[]> _axes = new();
    private readonly List<bool[]> _buttons = new();

    public float Axis(int frame, int channel) => frame < 0 || frames == 0 ? 0 : _axes[Math.Min(frame, frames - 1)][channel];
    public bool Button(int frame, int channel) => frame >= 0 && frames > 0 && _buttons[Math.Min(frame, frames - 1)][channel];

    public static int AxisIndex(string action) => Array.IndexOf(axisChannels, action);
    public static int ButtonIndex(string action) => Array.IndexOf(buttonChannels, action);

    public string DescribeInput(int frame)
    {
        var parts = new List<string>();
        for (var i = 0; i < axisChannels.Length; i++)
        {
            var value = Axis(frame, i);
            if (value != 0) parts.Add(axisChannels[i] + "=" + value.ToString("R", CultureInfo.InvariantCulture));
        }

        for (var i = 0; i < buttonChannels.Length; i++)
        {
            if (Button(frame, i)) parts.Add(buttonChannels[i]);
        }

        return parts.Count == 0 ? "-" : string.Join(" ", parts);
    }

    /// <summary>Adds the next frame of a live recording.</summary>
    public void Append(float[] axes, bool[] buttons)
    {
        _axes.Add(axes);
        _buttons.Add(buttons);
        frames = _axes.Count;
    }

    public void Truncate(int count)
    {
        if (count >= frames) return;
        _axes.RemoveRange(count, frames - count);
        _buttons.RemoveRange(count, frames - count);
        frames = count;
    }

    public string ToText()
    {
        var sb = new StringBuilder();
        sb.Append("# MegaBeast player replay v1\n");
        Header(sb, "scenario", name);
        Header(sb, "scene", scene);
        Header(sb, "station", station);
        Header(sb, "prefab", prefab);
        Header(sb, "items", items.Count == 0 ? "-" : string.Join(" ", items));
        Header(sb, "wallJump", wallJump ? "true" : "false");
        Header(sb, "seed", seed.ToString(CultureInfo.InvariantCulture));
        Header(sb, "dt", dt.ToString("R", CultureInfo.InvariantCulture));
        Header(sb, "frames", frames.ToString(CultureInfo.InvariantCulture));

        for (var frame = 0; frame < frames; frame++)
        {
            var tokens = new List<string>();
            for (var i = 0; i < axisChannels.Length; i++)
            {
                var value = _axes[frame][i];
                if (frame == 0 ? i < 2 || value != 0 : value != _axes[frame - 1][i])
                {
                    tokens.Add(_axisShortNames[i] + "=" + value.ToString("R", CultureInfo.InvariantCulture));
                }
            }

            for (var i = 0; i < buttonChannels.Length; i++)
            {
                var down = _buttons[frame][i];
                if (down != (frame > 0 && _buttons[frame - 1][i])) tokens.Add((down ? "+" : "-") + buttonChannels[i]);
            }

            if (tokens.Count > 0) sb.Append(("@" + frame).PadRight(6)).Append(string.Join(" ", tokens)).Append('\n');
        }

        foreach (var expect in expects) sb.Append("expect ").Append(expect).Append('\n');
        return sb.ToString();
    }

    private static void Header(StringBuilder sb, string key, string value) => sb.Append(key.PadRight(12)).Append(value).Append('\n');

    public static PlayerReplayRecording Load(string path)
    {
        var text = File.ReadAllText(path);
        var recording = Parse(text);
        recording.sha1 = Sha1(text);
        if (string.IsNullOrEmpty(recording.name)) recording.name = Path.GetFileName(path).Split('.')[0];
        return recording;
    }

    /// <summary>Line endings are normalised first, so a checkout's autocrlf does not make a baseline stale.</summary>
    public static string Sha1(string text)
    {
        using var sha = SHA1.Create();
        var hash = sha.ComputeHash(Encoding.UTF8.GetBytes(text.Replace("\r\n", "\n")));
        return BitConverter.ToString(hash).Replace("-", "").ToLowerInvariant();
    }

    /// <param name="requireFrames">False accepts a header with no frames yet, as a live recording starts.</param>
    public static PlayerReplayRecording Parse(string text, bool requireFrames = true)
    {
        var recording = new PlayerReplayRecording();
        var changes = new SortedDictionary<int, List<string>>();

        foreach (var raw in text.Replace("\r\n", "\n").Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith("#")) continue;

            var tokens = line.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            if (tokens[0].StartsWith("@"))
            {
                var frame = int.Parse(tokens[0].Substring(1), CultureInfo.InvariantCulture);
                if (!changes.TryGetValue(frame, out var list)) changes[frame] = list = new List<string>();
                for (var i = 1; i < tokens.Length; i++) list.Add(tokens[i]);
                continue;
            }

            var value = tokens.Length > 1 ? line.Substring(tokens[0].Length).Trim() : "";
            switch (tokens[0])
            {
                case "scenario": recording.name = value; break;
                case "scene": recording.scene = value; break;
                case "station": recording.station = value; break;
                case "prefab": recording.prefab = value; break;
                case "items":
                    recording.items.Clear();
                    if (value != "-") recording.items.AddRange(value.Split((char[])null, StringSplitOptions.RemoveEmptyEntries));
                    break;
                case "wallJump": recording.wallJump = bool.Parse(value); break;
                case "seed": recording.seed = int.Parse(value, CultureInfo.InvariantCulture); break;
                case "dt": recording.dt = float.Parse(value, CultureInfo.InvariantCulture); break;
                case "frames": recording.frames = int.Parse(value, CultureInfo.InvariantCulture); break;
                case "expect": recording.expects.Add(value); break;
                default: throw new FormatException("Unknown replay header: " + line);
            }
        }

        if (requireFrames && recording.frames <= 0) throw new FormatException("A replay needs a positive frame count.");
        recording.Expand(changes);
        return recording;
    }

    private void Expand(SortedDictionary<int, List<string>> changes)
    {
        var axes = new float[axisChannels.Length];
        var buttons = new bool[buttonChannels.Length];

        for (var frame = 0; frame < frames; frame++)
        {
            if (changes.TryGetValue(frame, out var list))
            {
                foreach (var token in list) Apply(token, axes, buttons);
            }

            _axes.Add((float[])axes.Clone());
            _buttons.Add((bool[])buttons.Clone());
        }
    }

    private static void Apply(string token, float[] axes, bool[] buttons)
    {
        if (token[0] == '+' || token[0] == '-')
        {
            var index = ButtonIndex(token.Substring(1));
            if (index < 0) throw new FormatException("Unknown button: " + token);
            buttons[index] = token[0] == '+';
            return;
        }

        var equals = token.IndexOf('=');
        if (equals < 0) throw new FormatException("Unknown replay token: " + token);
        var name = token.Substring(0, equals);
        if (_axisAliases.TryGetValue(name, out var full)) name = full;
        var axis = AxisIndex(name);
        if (axis < 0) throw new FormatException("Unknown axis: " + token);
        axes[axis] = float.Parse(token.Substring(equals + 1), CultureInfo.InvariantCulture);
    }
}
#endif
