using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.TestTools.TestRunner.Api;
using UnityEngine;

/// <summary>
/// Baselines need play mode, so the PlayerReplay tests write them: these items mark which recordings to bless
/// (see <see cref="PlayerReplayBaselines.blessing"/>) and run those tests through the Test Runner API. A blessed
/// test still fails on its smoke checks and expect lines, and writes nothing then.
///
/// Headless (Editor closed):
///   Unity.exe -batchmode -nographics -projectPath &lt;project&gt; -executeMethod PlayerReplayMenu.RegenerateAllHeadless -logFile &lt;log&gt;
/// It exits 0 when every test passed, 1 otherwise.
///
/// Live recordings (<see cref="PlayerReplayRecorderWindow"/>) start here too: the recording header crosses the domain
/// reload into play mode in SessionState, and Verify reloads scripts once if the test list predates the new file.
/// </summary>
[InitializeOnLoad]
public static class PlayerReplayMenu
{
    private const string k_Menu = "MegaBeast/Player Replay/";
    private const string k_Category = "PlayerReplay";
    private const string k_ExitKey = "PlayerReplay.ExitWhenDone";
    private const int k_ExitDelayFrames = 10;
    private const string k_LiveKey = "PlayerReplay.Live";
    private const string k_StartSceneKey = "PlayerReplay.RestoreStartScene";
    private const string k_VerifyPendingKey = "PlayerReplay.VerifyPending";
    private const string k_VerifyingKey = "PlayerReplay.Verifying";
    private const string k_VerifyResultKey = "PlayerReplay.VerifyResult";
    private const string k_VerifyReloadedKey = "PlayerReplay.VerifyReloaded";

    static PlayerReplayMenu()
    {
        ScriptableObject.CreateInstance<TestRunnerApi>().RegisterCallbacks(new BlessCallbacks());
        EditorApplication.playModeStateChanged += OnPlayModeStateChanged;

        if (SessionState.GetString(k_VerifyPendingKey, "").Length > 0 && !EditorApplication.isPlayingOrWillChangePlaymode)
        {
            EditorApplication.delayCall += StartVerify;
        }
    }

    public static string verifyResult => SessionState.GetString(k_VerifyResultKey, "");
    public static bool verifying => SessionState.GetString(k_VerifyPendingKey, "").Length > 0 ||
                                    SessionState.GetString(k_VerifyingKey, "").Length > 0;

    /// <summary>Enters play mode on the recording's course and records player 0 from the real controller.</summary>
    public static void Record(PlayerReplayRecording header)
    {
        SessionState.SetString(k_LiveKey, header.ToText());
        SessionState.SetBool(k_StartSceneKey, true);
        EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(header.scene);
        EditorApplication.EnterPlaymode();
    }

    /// <summary>Replays a recording against its baseline and reports whether the match was exact.</summary>
    public static void Verify(string name)
    {
        SessionState.SetString(k_VerifyPendingKey, name);
        SessionState.SetString(k_VerifyResultKey, $"Verifying {name}...");
        SessionState.EraseBool(k_VerifyReloadedKey);
        StartVerify();
    }

    private static void StartVerify()
    {
        var name = SessionState.GetString(k_VerifyPendingKey, "");
        if (name.Length == 0 || EditorApplication.isPlayingOrWillChangePlaymode) return;
        if (EditorApplication.isCompiling || EditorApplication.isUpdating)
        {
            EditorApplication.delayCall += StartVerify;
            return;
        }

        SessionState.EraseString(k_VerifyPendingKey);
        SessionState.SetString(k_VerifyingKey, name);
        var filter = new Filter { testMode = TestMode.PlayMode, groupNames = new[] { RecordingFilter(name) } };
        ScriptableObject.CreateInstance<TestRunnerApi>().Execute(new ExecutionSettings(filter));
    }

    private static void OnPlayModeStateChanged(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.EnteredPlayMode)
        {
            var header = SessionState.GetString(k_LiveKey, "");
            if (header.Length == 0) return;
            SessionState.EraseString(k_LiveKey);
            PlayerReplayLiveSession.Begin(PlayerReplayRecording.Parse(header, requireFrames: false));
        }
        else if (state == PlayModeStateChange.EnteredEditMode && SessionState.GetBool(k_StartSceneKey, false))
        {
            SessionState.EraseBool(k_StartSceneKey);
            EditorSceneManager.playModeStartScene = null;
            AssetDatabase.Refresh();
        }
    }

    private static string RecordingFilter(string name) =>
        Regex.Escape(nameof(PlayerReplayTests.MatchesBaseline) + "(\"" + name + "\")") + "$";

    [MenuItem(k_Menu + "Regenerate All Baselines")]
    public static void RegenerateAll() => Bless(PlayerReplayBaselines.blessAll, null);

    [MenuItem(k_Menu + "Regenerate Baseline For Selected Recording")]
    public static void RegenerateSelected()
    {
        var name = SelectedRecording();
        Bless(name, new[] { RecordingFilter(name) });
    }

    [MenuItem(k_Menu + "Regenerate Baseline For Selected Recording", true)]
    private static bool CanRegenerateSelected() => SelectedRecording() != null && !EditorApplication.isPlayingOrWillChangePlaymode;

    [MenuItem(k_Menu + "Regenerate All Baselines", true)]
    private static bool CanRegenerateAll() => !EditorApplication.isPlayingOrWillChangePlaymode;

    [MenuItem(k_Menu + "Clear Baselines")]
    public static void ClearBaselines()
    {
        var baselines = Directory.Exists(PlayerReplayBaselines.baselinesFolder)
            ? Directory.GetFiles(PlayerReplayBaselines.baselinesFolder, "*" + PlayerReplayBaselines.baselineSuffix)
            : new string[0];
        foreach (var path in baselines) AssetDatabase.DeleteAsset(path.Replace('\\', '/'));
        Debug.Log($"Cleared {baselines.Length} player replay baselines. Comparison is disarmed; the PlayerReplay " +
                  "tests still replay every recording as a smoke test. Regenerate to re-arm it.");
    }

    public static void RegenerateAllHeadless()
    {
        SessionState.SetBool(k_ExitKey, true);
        RegenerateAll();
    }

    private static void Bless(string names, string[] groupNames)
    {
        PlayerReplayBaselines.blessing = names;
        var filter = new Filter
        {
            testMode = TestMode.PlayMode,
            categoryNames = new[] { k_Category },
            groupNames = groupNames
        };
        ScriptableObject.CreateInstance<TestRunnerApi>().Execute(new ExecutionSettings(filter));
    }

    private static string SelectedRecording()
    {
        var path = AssetDatabase.GetAssetPath(Selection.activeObject);
        if (string.IsNullOrEmpty(path) || !path.StartsWith(PlayerReplayBaselines.recordingsFolder + "/") ||
            !path.EndsWith(PlayerReplayBaselines.recordingSuffix))
        {
            return null;
        }

        var file = Path.GetFileName(path);
        return file.Substring(0, file.Length - PlayerReplayBaselines.recordingSuffix.Length);
    }

    private class BlessCallbacks : ICallbacks
    {
        public void RunStarted(ITestAdaptor testsToRun) { }
        public void TestStarted(ITestAdaptor test) { }
        public void TestFinished(ITestResultAdaptor result) { }

        public void RunFinished(ITestResultAdaptor result)
        {
            var verifying = SessionState.GetString(k_VerifyingKey, "");
            if (verifying.Length > 0)
            {
                SessionState.EraseString(k_VerifyingKey);
                var test = Leaves(result).FirstOrDefault(r => r.FullName.EndsWith("(\"" + verifying + "\")"));
                if (test == null && !SessionState.GetBool(k_VerifyReloadedKey, false))
                {
                    // The test list is built when scripts load, so a recording saved since then is not in it yet.
                    SessionState.SetBool(k_VerifyReloadedKey, true);
                    SessionState.SetString(k_VerifyPendingKey, verifying);
                    SessionState.SetString(k_VerifyResultKey, $"Reloading scripts so the test list includes {verifying}...");
                    EditorUtility.RequestScriptReload();
                    return;
                }

                ReportVerify(verifying, test);
            }

            if (string.IsNullOrEmpty(PlayerReplayBaselines.blessing)) return;
            PlayerReplayBaselines.blessing = null;
            AssetDatabase.Refresh();

            var failed = Leaves(result).Where(r => r.TestStatus == TestStatus.Failed).ToList();
            var report = $"Player replay bless run: {result.PassCount} passed, {result.FailCount} failed.";
            foreach (var test in failed) report += $"\n  {test.FullName}: {test.Message}";
            if (failed.Count > 0) Debug.LogError(report);
            else Debug.Log(report);

            if (!SessionState.GetBool(k_ExitKey, false)) return;
            SessionState.EraseBool(k_ExitKey);
            var code = failed.Count > 0 || result.PassCount == 0 ? 1 : 0;
            ExitAfter(k_ExitDelayFrames, code);
        }

        /// <summary>The runner removes its temporary InitTestScene after RunFinished; exiting at once leaves it in Assets.</summary>
        private static void ExitAfter(int frames, int code)
        {
            EditorApplication.delayCall += () =>
            {
                if (frames > 0) ExitAfter(frames - 1, code);
                else EditorApplication.Exit(code);
            };
        }

        private static void ReportVerify(string name, ITestResultAdaptor test)
        {
            string report;
            if (test == null)
            {
                report = $"{name}: no test ran. Is {PlayerReplayBaselines.RecordingPath(name)} there?";
                Debug.LogError("[PlayerReplay] " + report);
            }
            else if (test.TestStatus == TestStatus.Passed && test.Message != null && test.Message.Contains("exactly"))
            {
                report = $"{name}: replay matches the live recording exactly. Its baseline is blessed.";
                Debug.Log("[PlayerReplay] " + report);
            }
            else
            {
                report = $"{name}: replay does not match the live recording exactly, so its baseline cannot be trusted.\n{test.Message}";
                Debug.LogError("[PlayerReplay] " + report);
            }

            SessionState.SetString(k_VerifyResultKey, report);
        }

        private static System.Collections.Generic.IEnumerable<ITestResultAdaptor> Leaves(ITestResultAdaptor result)
        {
            if (!result.HasChildren) return new[] { result };
            return result.Children.SelectMany(Leaves);
        }
    }
}
