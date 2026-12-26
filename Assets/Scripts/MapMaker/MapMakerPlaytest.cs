using UnityEngine.SceneManagement;

/// <summary>
/// Opens the map maker, and runs started from it: they play in <see cref="SaveGameManager.PlaytestSlot"/>, and
/// leaving one - by quitting, pressing Escape, dying back to the menu, or finishing - returns to the map maker
/// instead of the start screen.
/// </summary>
public static class MapMakerPlaytest
{
    public const string MapMakerScene = "MapMaker";
    public const string StartScene = "StartScreen";

    public static bool active => SaveGameManager.instance && SaveGameManager.instance.playtesting;

    public static void OpenMapMaker()
    {
        GameInput.AssignPlayer1LastActiveController();
        SceneManager.LoadScene(MapMakerScene);
    }

    /// <summary>
    /// Starts a run of the map file at <paramref name="path"/> in a fresh playtest slot. False when there is no
    /// save manager, as when the map maker scene is opened on its own in the editor.
    /// </summary>
    public static bool Start(string path, GameMode mode)
    {
        if (!SaveGameManager.instance || !SaveGameManager.instance.BeginPlaytest()) return false;

        SaveGameManager.instance.NewGame(mode, customMap: path);
        SaveGameManager.instance.Save(false, true);
        SceneManager.LoadScene("NewGame");
        return true;
    }

    /// <summary>Leaves a run: back to the map maker after a playtest, to the start screen otherwise.</summary>
    public static void LeaveRun()
    {
        if (active)
        {
            SaveGameManager.instance.EndPlaytest();
            SceneManager.LoadScene(MapMakerScene);
            return;
        }

        SceneManager.LoadScene(StartScene);
    }
}
