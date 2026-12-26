#if UNITY_EDITOR
using System.Collections;
using System.Diagnostics;
using System.Globalization;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Plays one recording: waits out the warm-up, lines the frame up with the fixed-step pattern, builds the rig,
/// and captures a digest row per recorded frame.
/// </summary>
public class PlayerReplayRunner
{
    private const int k_MaxAlignFrames = 12;
    /// <summary>Frames under the fixed delta before aligning, so the step pattern no longer reflects real time.</summary>
    private const int k_SettleFrames = 6;
    private const double k_RemainderTolerance = 1e-5;

    public string digest { get; private set; }
    public string failure { get; private set; }
    public string misses { get; private set; }
    public double msPerFrame { get; private set; }

    /// <summary>Ends a live run at the next frame.</summary>
    public bool stopRequested { get; set; }
    public int framesCaptured => _digestRows?.count ?? 0;
    public MainCamera camera { get; private set; }

    private PlayerReplayDigest _digestRows;

    public static IEnumerator LoadScene(string path)
    {
        var operation = EditorSceneManager.LoadSceneAsyncInPlayMode(path, new LoadSceneParameters(LoadSceneMode.Single));
        while (!operation.isDone) yield return null;
        for (var i = 0; i < 10; i++) yield return null;
    }

    /// <param name="live">Records this controller into the recording until <see cref="stopRequested"/>.</param>
    public IEnumerator Run(PlayerReplayRecording recording, int warmupFrames, IPlayerInput live = null)
    {
        Time.captureDeltaTime = recording.dt;
        for (var i = 0; i < k_SettleFrames + warmupFrames; i++) yield return null;

        // How far the clock is ahead of the last fixed step depends on how long the session has run, and the frame
        // and fixed deltas drift apart slowly. One corrective frame puts the remainder mid-way between the two
        // deltas, where the step pattern cannot slip during a run.
        var target = (recording.dt + Time.fixedDeltaTime) / 2;
        Time.captureDeltaTime = (float)(target + Time.fixedDeltaTime - (Time.timeAsDouble - Time.fixedTimeAsDouble));
        yield return null;
        Time.captureDeltaTime = recording.dt;
        var remainder = Time.timeAsDouble - Time.fixedTimeAsDouble;
        if (System.Math.Abs(remainder - target) > k_RemainderTolerance)
        {
            failure = $"Could not steer the fixed-step remainder: {remainder:R}, wanted {target:R}.";
            yield break;
        }

        var aligned = 0;
        while (PlayerReplayLoop.fixedSteps != 0)
        {
            if (++aligned > k_MaxAlignFrames)
            {
                failure = "Never saw a frame without a fixed step.";
                yield break;
            }

            yield return null;
        }

        var rig = new PlayerReplayRig();
        rig.Build(recording, live);
        camera = rig.camera;
        var digestRows = _digestRows = new PlayerReplayDigest(rig.player);
        // The rig's Start methods run on the frame after it is built, and PlayerManager.Start resets allowWallJump.
        // Frame 0 then follows a frame with no fixed step, so every replay sees the same step pattern.
        var framesBuilt = 0;
        var started = false;

        PlayerReplayLoop.onAdvance = () =>
        {
            if (started) rig.input.Advance();
        };

        PlayerReplayLoop.onSample = () =>
        {
            if (!started)
            {
                if (framesBuilt < 2 && ++framesBuilt == 2) rig.Setup(recording);
                else if (framesBuilt == 2 && PlayerReplayLoop.fixedSteps == 0) started = true;
                return;
            }

            if (rig.input.frame < 0 || rig.input.frame >= recording.frames) return;
            digestRows.Capture(rig.input.frame, PlayerReplayLoop.fixedSteps);
        };

        var stopwatch = Stopwatch.StartNew();
        while (live != null ? !stopRequested : digestRows.count < recording.frames)
        {
            if (rig.player.state != DamageableState.Alive)
            {
                failure = "Player left the Alive state at frame " + rig.input.frame + ".";
                break;
            }

            if (Time.timeScale != 1)
            {
                failure = "Time.timeScale changed to " + Time.timeScale + " at frame " + rig.input.frame + ".";
                break;
            }

            yield return null;
        }

        stopwatch.Stop();
        msPerFrame = stopwatch.Elapsed.TotalMilliseconds / Mathf.Max(1, digestRows.count);

        PlayerReplayLoop.onAdvance = null;
        PlayerReplayLoop.onSample = null;
        if (live != null)
        {
            recording.Truncate(digestRows.count);
            recording.sha1 = PlayerReplayRecording.Sha1(recording.ToText());
        }

        misses = string.Join(" ", rig.input.misses);
        if (failure == null && misses.Length > 0) failure = "Player 0 read actions the recording does not carry: " + misses + ".";
        digest = digestRows.ToText(Header(recording));
        rig.Teardown();
        yield return null;
        Time.captureDeltaTime = 0;
    }

    private static string Header(PlayerReplayRecording recording)
    {
        return "# " + recording.name + " recording=" + recording.sha1 + " prefab=" + recording.prefab + " station=" + recording.station +
               " dt=" + recording.dt.ToString("R", CultureInfo.InvariantCulture) +
               " fixedDt=" + Time.fixedDeltaTime.ToString("R", CultureInfo.InvariantCulture) +
               " seed=" + recording.seed;
    }
}
#endif
