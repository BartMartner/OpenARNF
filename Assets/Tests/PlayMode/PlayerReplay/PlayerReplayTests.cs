#if UNITY_EDITOR
using System.Collections;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

/// <summary>
/// Replays every recording and compares its digest with the checked-in baseline. A recording with no baseline
/// still runs as a smoke test. MegaBeast > Player Replay regenerates baselines by running these tests in bless mode.
/// </summary>
[Category("PlayerReplay")]
public class PlayerReplayTests
{
    private const string k_CanaryRecording = "Mixed";
    private static readonly int[] k_CanaryWarmups = { 0, 7 };

    public static string[] Recordings() => PlayerReplayBaselines.RecordingNames();

    [OneTimeSetUp]
    public void InstallLoop() => PlayerReplayLoop.Install();

    [OneTimeTearDown]
    public void UninstallLoop()
    {
        PlayerReplayLoop.Uninstall();
        Time.captureDeltaTime = 0;
    }

    [UnityTest]
    public IEnumerator MatchesBaseline([ValueSource(nameof(Recordings))] string name)
    {
        var recording = PlayerReplayRecording.Load(PlayerReplayBaselines.RecordingPath(name));
        yield return PlayerReplayRunner.LoadScene(recording.scene);

        var runner = new PlayerReplayRunner();
        yield return runner.Run(recording, 0);
        var actualPath = runner.digest != null ? PlayerReplayBaselines.SaveActual(name, runner.digest) : null;
        Assert.IsNull(runner.failure, name + ": " + runner.failure);

        var unmet = PlayerReplayComparer.CheckExpectations(recording, runner.digest);
        Assert.IsEmpty(unmet, name + " missed its expect lines:\n  " + string.Join("\n  ", unmet));

        var timing = $"{recording.frames} frames, {runner.msPerFrame:0.00} ms/frame";
        var baselinePath = PlayerReplayBaselines.BaselinePath(name);

        if (PlayerReplayBaselines.IsBlessing(name))
        {
            PlayerReplayBaselines.WriteBaseline(name, runner.digest);
            Pass($"{name}: blessed {baselinePath} ({timing}).");
        }

        if (!File.Exists(baselinePath))
        {
            Pass($"{name}: baseline comparison disarmed (no {baselinePath}); replayed as a smoke test ({timing}). " +
                 "MegaBeast > Player Replay > Regenerate All Baselines re-arms it.");
        }

        var comparison = PlayerReplayComparer.Compare(File.ReadAllText(baselinePath), runner.digest, recording,
            "baseline", "actual");
        if (comparison.failure != null)
        {
            Assert.Fail(comparison.failure + $"\n  actual digest: {actualPath}\n  baseline: {baselinePath}");
        }

        Pass($"{name} {comparison.summary} ({timing}).");
    }

    [UnityTest]
    public IEnumerator Replay_IsDeterministic()
    {
        var recording = PlayerReplayRecording.Load(PlayerReplayBaselines.RecordingPath(k_CanaryRecording));
        yield return PlayerReplayRunner.LoadScene(recording.scene);

        string first = null;
        foreach (var warmup in k_CanaryWarmups)
        {
            var runner = new PlayerReplayRunner();
            yield return runner.Run(recording, warmup);
            Assert.IsNull(runner.failure, $"{k_CanaryRecording} warm-up {warmup}: {runner.failure}");

            if (first == null)
            {
                first = runner.digest;
                continue;
            }

            var path = PlayerReplayBaselines.SaveActual(k_CanaryRecording + ".warmup" + warmup, runner.digest);
            var comparison = PlayerReplayComparer.Compare(first, runner.digest, recording,
                "warm-up " + k_CanaryWarmups[0], "warm-up " + warmup, tolerant: false);
            Assert.IsNull(comparison.failure, "Replay is not deterministic: " + comparison.failure + "\n  digest: " + path);
        }
    }

    private static void Pass(string message)
    {
        Debug.Log("[PlayerReplay] " + message);
        Assert.Pass(message);
    }
}
#endif
