using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public class CoOpJoinScreenState : ScreenState
{
    [SerializeField] private Text _player1Device;

    private ScreenState _previousState;
    private bool _continueGame;

    public void Open(ScreenState from, bool continueGame)
    {
        _previousState = from;
        _continueGame = continueGame;
        from.GoToState(this);
    }

    public override void AppearStart()
    {
        GameInput.AssignPlayer1LastActiveController();
        ShowPlayer1Device();
        GameInput.DevicesChanged += ShowPlayer1Device;
    }

    protected override void OnDisable()
    {
        base.OnDisable();
        GameInput.DevicesChanged -= ShowPlayer1Device;
    }

    private void ShowPlayer1Device()
    {
        _player1Device.text = "Player 1: " + (GameInput.GetPlayer(0).deviceName ?? "No Controller");
    }

    public override void ReadyUpdate()
    {
        if (_controller.GetButtonDown("UICancel"))
        {
            UISounds.instance.Cancel();
            GoToState(_previousState);
        }
        else if (GameInput.ClaimPlayer2PressedController())
        {
            UISounds.instance.Confirm();
            ready = false;
            if (_continueGame)
            {
                Debug.Log("Continue Co-Op Game on Slot: " + SaveGameManager.instance.selectedSaveSlot);
                SceneManager.LoadScene("MainScene");
            }
            else
            {
                Debug.Log("New Co-Op Game on Slot: " + SaveGameManager.instance.selectedSaveSlot);
                SaveGameManager.instance.NewGame(GameMode.TrueCoOp);
                SaveGameManager.instance.Save(false, true);
                SceneManager.LoadScene("NewGame");
            }
        }
    }
}
