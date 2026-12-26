#if UNITY_EDITOR
public class ReplayInputBackend : IInputBackend
{
    private readonly IPlayerInput[] _players = new IPlayerInput[4];

    public ReplayInputBackend(ReplayPlayerInput player0)
    {
        _players[0] = player0;
        for (var i = 1; i < _players.Length; i++) _players[i] = new ReplayPlayerInput(i);
        systemPlayer = new ReplayPlayerInput(-1);
    }

    public IPlayerInput GetPlayer(int index) => _players[index];
    public IPlayerInput systemPlayer { get; }
    public IKeyboardInput keyboard => null;
    public bool supportsKeyboard => false;
    public bool GetAnyButton() => _players[0].GetAnyButton();
    public bool GetAnyButtonDown() => _players[0].GetAnyButtonDown();
    public void AssignPlayer1LastActiveController() { }
    public void RestoreDefaultAssignments() { }
    public bool ClaimPlayer2PressedController() => false;
    public void AssignSystemPlayerAllControllers() { }
    public void LoadBindings() { }
    public void SaveBindings() { }
}
#endif
