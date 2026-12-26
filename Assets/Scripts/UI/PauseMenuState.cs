public class PauseMenuState : ScreenState
{
    public SettingsScreenState settingsState;

    public void Settings()
    {
#if !ARCADE
        GoToState(settingsState);
#endif
    }
}
