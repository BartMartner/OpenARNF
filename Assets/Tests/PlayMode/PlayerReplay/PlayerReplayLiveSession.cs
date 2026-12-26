#if UNITY_EDITOR
using System.Collections;
using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Records a recording from a real controller in play mode, through the same rig, timing and digest as a replay.
/// Saving writes the recording and the live digest as its baseline; replaying it must then match exactly.
/// </summary>
public class PlayerReplayLiveSession : MonoBehaviour
{
    public static PlayerReplayLiveSession current { get; private set; }

    public PlayerReplayRecording recording { get; private set; }
    public string status { get; private set; } = "Starting";
    public int frames => _runner?.framesCaptured ?? 0;
    public bool isRecording => _recordingStarted && !_finished;

    private PlayerReplayRunner _runner;
    private bool _recordingStarted;
    private bool _finished;
    private bool _discard;
    private Camera _camera;
    private int _vSyncCount;
    private int _targetFrameRate;

    public static void Begin(PlayerReplayRecording recording)
    {
        var host = new GameObject(nameof(PlayerReplayLiveSession));
        DontDestroyOnLoad(host);
        current = host.AddComponent<PlayerReplayLiveSession>();
        current.recording = recording;
        current.StartCoroutine(current.Run());
    }

    public void Stop()
    {
        if (_runner != null) _runner.stopRequested = true;
    }

    /// <summary>Stops without writing the recording or its baseline.</summary>
    public void Discard()
    {
        _discard = true;
        Stop();
    }

    /// <summary>The camera renders to a texture that only Core puts on screen, so the session shows it itself.</summary>
    private void OnGUI()
    {
        var mainCamera = _runner?.camera;
        if (Event.current.type != EventType.Repaint || !mainCamera) return;
        if (!_camera) _camera = mainCamera.GetComponent<Camera>();
        if (_camera && _camera.targetTexture)
        {
            var screen = new Rect(0, 0, Screen.width, Screen.height);
            GUI.DrawTexture(screen, Texture2D.blackTexture, ScaleMode.StretchToFill, false);
            GUI.DrawTexture(screen, _camera.targetTexture, ScaleMode.ScaleToFit, false);
        }
    }

    private IEnumerator Run()
    {
        _vSyncCount = QualitySettings.vSyncCount;
        _targetFrameRate = Application.targetFrameRate;
        QualitySettings.vSyncCount = 0;
        Application.targetFrameRate = Mathf.RoundToInt(1 / recording.dt);
        PlayerReplayLoop.Install();

        var live = GameInput.GetPlayer(0);
        yield return PlayerReplayRunner.LoadScene(recording.scene);

        _runner = new PlayerReplayRunner();
        _recordingStarted = true;
        status = "Recording";
        yield return _runner.Run(recording, 0, live);
        _finished = true;

        PlayerReplayLoop.Uninstall();
        QualitySettings.vSyncCount = _vSyncCount;
        Application.targetFrameRate = _targetFrameRate;

        if (_discard)
        {
            status = "Discarded";
            Debug.Log($"[PlayerReplay] Live recording {recording.name} was discarded.");
        }
        else if (_runner.failure != null)
        {
            status = "Not saved: " + _runner.failure;
            Debug.LogError($"[PlayerReplay] Live recording {recording.name} was not saved: {_runner.failure}");
        }
        else
        {
            File.WriteAllText(PlayerReplayBaselines.RecordingPath(recording.name), recording.ToText());
            PlayerReplayBaselines.WriteBaseline(recording.name, _runner.digest);
            status = $"Saved {recording.frames} frames";
            Debug.Log($"[PlayerReplay] Saved {recording.frames} frames to {PlayerReplayBaselines.RecordingPath(recording.name)} " +
                      "with the live digest as its baseline. Verify it before relying on it.");
        }

        EditorApplication.isPlaying = false;
    }

    private void OnDestroy()
    {
        if (current == this) current = null;
    }
}
#endif
