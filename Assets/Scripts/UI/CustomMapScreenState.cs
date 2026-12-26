using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Lists the built-in and player-made <see cref="CustomMaps"/> as buttons cloned from a template, and starts a run on
/// the one picked.
/// </summary>
public class CustomMapScreenState : ScreenState
{
    public ScreenState previousState;
    public GameObject newGameAreYouSure;

    /// <summary>An inactive button with a Text child, cloned once per map under its parent.</summary>
    public Button mapButtonTemplate;

    /// <summary>An inactive label, cloned above each group of maps.</summary>
    public Text headingTemplate;

    /// <summary>Shown in place of the list when there are no maps.</summary>
    public Text noMapsMessage;

    private MenuOptions _menuOptions;
    private bool _skipUpdate;
    private readonly List<Button> _mapButtons = new();
    private readonly List<Text> _headings = new();

    protected override void Start()
    {
        base.Start();
        _menuOptions = GetComponentInChildren<MenuOptions>();
        _menuOptions.parentScreenState = this;
    }

    public override void AppearStart()
    {
        RefreshMaps();
        base.AppearStart();
    }

    private void RefreshMaps()
    {
        foreach (var row in _mapButtons.Cast<Component>().Concat(_headings))
        {
            if (row) Destroy(row.gameObject);
        }

        _mapButtons.Clear();
        _headings.Clear();
        mapButtonTemplate.gameObject.SetActive(false);
        headingTemplate.gameObject.SetActive(false);

        var builtIn = CustomMaps.BuiltInIds();
        var playerMade = CustomMaps.Paths();

        if (builtIn.Count > 0) AddHeading("Built-In Maps");
        AddMaps(builtIn);
        if (builtIn.Count > 0 && playerMade.Count > 0) AddHeading("Your Maps");
        AddMaps(playerMade);

        if (noMapsMessage)
        {
            noMapsMessage.gameObject.SetActive(_mapButtons.Count == 0);
            noMapsMessage.text = "No maps found in\n" + CustomMaps.Folder;
        }

        if (!_menuOptions) _menuOptions = GetComponentInChildren<MenuOptions>();
        var options = new List<Button>(_mapButtons);
        _menuOptions.menuOptions = options;
        if (options.Count > 0) _menuOptions.SelectOption(options[0]);
    }

    private void AddMaps(List<string> maps)
    {
        foreach (var map in maps)
        {
            var button = Instantiate(mapButtonTemplate, mapButtonTemplate.transform.parent);
            button.name = CustomMaps.DisplayName(map);
            button.GetComponentInChildren<Text>(true).text = button.name;
            button.onClick.RemoveAllListeners();
            button.onClick.AddListener(() => NewGame(map));
            button.gameObject.SetActive(true);
            _mapButtons.Add(button);
        }
    }

    private void AddHeading(string text)
    {
        var heading = Instantiate(headingTemplate, headingTemplate.transform.parent);
        heading.name = text;
        heading.text = text;
        heading.gameObject.SetActive(true);
        _headings.Add(heading);
    }

    public override void ReadyUpdate()
    {
        if (_skipUpdate) return;

        if (_controller.GetButtonDown("UICancel"))
        {
            UISounds.instance.Cancel();
            GoToState(previousState);
        }
    }

    public void NewGame(string path)
    {
        if (SaveGameManager.activeGame != null)
        {
            StartCoroutine(WaitForNewGameConfirm(path));
        }
        else
        {
            StartNewGame(path);
        }
    }

    public void StartNewGame(string path)
    {
        Debug.Log("New Game on Slot: " + SaveGameManager.instance.selectedSaveSlot + " with custom map " + path);
        GameInput.AssignPlayer1LastActiveController();
        SaveGameManager.instance.NewGame(GameMode.Normal, customMap: path);
        SaveGameManager.instance.Save(false, true);
        SceneManager.LoadScene("NewGame");
    }

    public IEnumerator WaitForNewGameConfirm(string path)
    {
        _skipUpdate = true;
        newGameAreYouSure.gameObject.SetActive(true);

        yield return null;

        var finished = false;
        while (!finished)
        {
            if (_controller.GetButtonDown("UISubmit"))
            {
                finished = true;
                UISounds.instance.Confirm();
                StartNewGame(path);
            }
            else if (_controller.GetButtonDown("UICancel"))
            {
                UISounds.instance.Cancel();
                finished = true;
            }

            yield return false;
        }

        _skipUpdate = false;
        newGameAreYouSure.gameObject.SetActive(false);
    }
}
