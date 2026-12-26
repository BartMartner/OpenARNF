using UnityEngine;
using System;
using Newtonsoft.Json;
using Random = UnityEngine.Random;
using System.Threading;

public class SaveGameManager : MonoBehaviour
{
    public static readonly Version version = new(1, 7, 0, 38);
    public static SaveGameManager instance;
    private SaveFileData _saveFileData = new();
    public SaveFileData saveFileData => _saveFileData;

    private int _selectedSaveSlot = -1;
    public Action OnSelectedSaveSlotChanged;
    public int selectedSaveSlot
    {
        get => _selectedSaveSlot;
        set
        {
            _selectedSaveSlot = value;
            OnSelectedSaveSlotChanged?.Invoke();
            GameInput.LoadBindings();
        }
    }

    public static bool beastGutsUnlocked => activeSlot != null && activeSlot.achievements.Contains(AchievementID.BeastGuts);

    private float timeSinceLastSave;

    public static SaveSlotData activeSlot
    {
        get
        {
            if (!instance)
            {
                return null;
            }
            else
            {
                SaveSlotData data;
                if (!instance.saveFileData.saveSlots.TryGetValue(instance.selectedSaveSlot, out data) || data == null)
                {
                    if (instance.selectedSaveSlot == -1) return null;

                    data = new SaveSlotData();
                    data.slotNumber = instance.selectedSaveSlot;
                    instance.saveFileData.saveSlots[instance.selectedSaveSlot] = data;
                    instance.SaveData();
                }
                return data;
            }
        }
    }

    public static DeathmatchSettings deathmatchSettings
    {
        get
        {
            var slot = activeSlot;
            if (activeSlot == null)
            {
                return null;
            }
            else
            {
                return activeSlot.deathmatchSettings;
            }
        }
    }

    public static int fightNumber
    {
        get
        {
            if (activeSlot != null)
            {
                return activeSlot.totalDeaths;
            }
            else
            {
                return 0;
            }
        }
    }

    public static SaveGameData activeGame
    {
        get
        {
            if(activeSlot != null && !DeathmatchManager.instance)
            {
                return activeSlot.activeGameData;
            }
            else
            {
                return null;
            }
        }
    }

    public DateTime sessionStart;
    public Action onSave;

    private bool _saving;
    public bool saving => _saving;
    private bool _needToSave;
    private bool _forceSave;
    private bool _needSaveLayout;
    private bool _needOnSave;
    private string _saveGameFileKey;
    private FileService _fileService;
    private bool _saveAllSlots;

#if ARCADE
    public int credits;
#endif

    private void Awake()
    {
        if (instance == null)
        {
            DontDestroyOnLoad(gameObject);
            instance = this;
        }
        else if (instance != this)
        {
            Destroy(gameObject);
            return;
        }

#if STEAM
        _fileService = new SteamFileService();
#else
        _fileService = new FileService();
#endif

        _fileService.Initialize();

        _saveGameFileKey = "SaveFile";
        LoadSaveFile();
    }

    public void LoadSaveFile()
    {
        sessionStart = DateTime.UtcNow;

        var json = _fileService.Read(_saveGameFileKey);
        if (!string.IsNullOrEmpty(json))
        {
            _saveFileData = SaveFileLoader.ReadSaveFile(json);
            var wiped = SaveFileLoader.LoadSlots(_saveFileData,
                i => _fileService.Read(SlotFileName(i)),
                i => _fileService.Read(SlotLayoutFileName(i)));

            foreach (var i in wiped)
            {
                _fileService.Write(SlotFileName(i), JsonConvert.SerializeObject(_saveFileData.saveSlots[i], Formatting.None, JsonSettings.write));
                _fileService.Delete(SlotLayoutFileName(i));
            }
        }
        else
        {
            _saveFileData = new SaveFileData();
            _saveFileData.dirty = true;
            SaveData();
        }

        var currentResolution = Screen.currentResolution;
        if (_saveFileData.fullScreen)
        {
            Screen.SetResolution(currentResolution.width, currentResolution.height, true);
#if !UNITY_EDITOR
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
#endif
        }
        else
        {
            Screen.SetResolution(_saveFileData.resolution.x, _saveFileData.resolution.y, false);
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        if (saveFileData.vSync)
        {
            Application.targetFrameRate = 60;
            QualitySettings.vSyncCount = 1;
        }
        else
        {
            Application.targetFrameRate = -1;
            QualitySettings.vSyncCount = 0;
        }

        AudioListener.volume = SaveGameManager.instance.saveFileData.soundVolume;

        _saveFileData.saveSlots[-1] = null;
    }

    /// <summary>
    /// The hidden slot playtests run in. It lives only in memory: never loaded, never written, never listed.
    /// </summary>
    public const int PlaytestSlot = 3;

    private int _slotBeforePlaytest = -1;

    public bool playtesting => selectedSaveSlot == PlaytestSlot;

    /// <summary>
    /// Selects a fresh playtest slot copied from the selected slot, so a playtest sees the player's unlocks and
    /// settings and nothing it does reaches their own slot. With no slot selected the playtest slot starts empty.
    /// Starting another playtest discards the last one.
    /// </summary>
    public bool BeginPlaytest()
    {
        EndPlaytest();

        var source = activeSlot;
        saveFileData.saveSlots[PlaytestSlot] = source != null
            ? source.CopyWithoutRun(PlaytestSlot)
            : new SaveSlotData { slotNumber = PlaytestSlot };
        _slotBeforePlaytest = selectedSaveSlot;
        selectedSaveSlot = PlaytestSlot;
        return true;
    }

    /// <summary>Discards the playtest slot and selects the slot it was copied from.</summary>
    public void EndPlaytest()
    {
        if (!playtesting) return;

        saveFileData.saveSlots.Remove(PlaytestSlot);
        selectedSaveSlot = _slotBeforePlaytest;
        _slotBeforePlaytest = -1;
    }

    public string SlotFileName(int slotNumber)
    {
        return _saveGameFileKey + "Slot" + slotNumber;
    }

    public string SlotLayoutFileName(int slotNumber)
    {
        return _saveGameFileKey + "Slot" + slotNumber + "Layout";
    }

    //TODO: add option to pass in seed
    public void NewGame(GameMode gameMode, bool raceMode = false, string customMap = null)
    {
        onSave = null;

        activeSlot.activeGameData = new SaveGameData();
        activeSlot.activeGameData.gameMode = gameMode;
        activeSlot.activeGameData.raceMode = raceMode;
        activeSlot.activeGameData.customMap = customMap;

        if(gameMode == GameMode.BossRush)
        {
            activeSlot.activeGameData.healthUpsCollected = 1;
            activeSlot.activeGameData.energyUpsCollected = 1;
            activeSlot.activeGameData.shotSpeedUpsCollected = 1;
            activeSlot.activeGameData.speedUpsCollected = 1;
            activeSlot.activeGameData.damageUpsCollected = 1;
            activeSlot.activeGameData.attackUpsCollected = 1;
        }

        activeSlot.activeGameData.seed = Random.Range(0, Constants.maxSeed);
        activeSlot.activeGameData.playerHealth = gameMode == GameMode.TrueCoOp
            ? Constants.startingHealth * PlayerStats.StartingHealthMultiplier(gameMode)
            : Constants.startingHealth * 0.5f;

        if (customMap == null && activeSlot.totalRuns < uint.MaxValue)
        {
            activeSlot.totalRuns++;
        }

        _saveFileData.dirty = true;
        SaveData();
    }

    public void ClearActiveGame()
    {
        if (activeSlot != null)
        {
            activeSlot.activeGameData = null;
            _saveFileData.dirty = true;
            _needToSave = true;
            _needOnSave = true;
            _forceSave = true;
        }
    }

    private void LateUpdate()
    {
        timeSinceLastSave += Time.unscaledDeltaTime;

        if (_saving) return;

#if ARCADE
        if (GameInput.GetKeyDown(KeyCode.Alpha5))
        {
            Debug.Log("EXTRA LIFE!");
            credits++;
        }
#endif

        if (_needOnSave && onSave != null)
        {
            onSave();
            _needOnSave = false;
        }

        if (_needToSave && (timeSinceLastSave >= 9f || _forceSave))
        {
            //Debug.Log("Attempt to save. Forced = " + _forceSave);
            _needToSave = false;

            if (_forceSave)
            {
                saveFileData.dirty = true;
                _forceSave = false;
            }

            timeSinceLastSave = 0;

            try
            {
                if (!saveFileData.fullScreen)
                {
                    saveFileData.resolution = new Int2D(Screen.width, Screen.height);
                }

                var saveThread = new Thread(SaveData);
                saveThread.Start();
            }
            catch (Exception exc)
            {
                Debug.LogError(exc.ToString());
            }
        }
    }

    private void SaveData()
    {
        try
        {
            _saving = true;

            string json;
            var versionString = version.ToString();
            if (saveFileData.lastVersion != versionString)
            {
                saveFileData.lastVersion = versionString;                
            }

            if (saveFileData.dirty)
            {
                Debug.Log("Saving " + _saveGameFileKey);
                lock (saveFileData)
                {
                    json = JsonConvert.SerializeObject(saveFileData, Formatting.None, JsonSettings.write);
                }

                _fileService.Write(_saveGameFileKey, json);
                saveFileData.dirty = false;
            }

            SaveSlotData data;
            if (saveFileData.saveSlots.TryGetValue(selectedSaveSlot, out data) && data != null &&
                data.slotNumber != PlaytestSlot)
            {
                lock (data)
                {
                    json = JsonConvert.SerializeObject(data, Formatting.None, JsonSettings.write);
                }

                _fileService.Write(SlotFileName(data.slotNumber), json);
                
                if(_needSaveLayout && data.activeGameData != null && data.activeGameData.layout != null)
                {
                    lock(data.activeGameData.layout)
                    {
                        json = JsonConvert.SerializeObject(data.activeGameData.layout, Formatting.None, JsonSettings.write);
                    }
                    _fileService.Write(SlotLayoutFileName(data.slotNumber), json);
                    _needSaveLayout = false;
                }
            }

            _saving = false;
        }
        catch (Exception exc)
        {
            Debug.LogError(exc.ToString());            
            _saving = false;
        }
    }

    public void DeleteSlot(int slotNumber)
    {
        _fileService.Delete(SlotFileName(slotNumber));
        _fileService.Delete(SlotLayoutFileName(slotNumber));
        saveFileData.saveSlots.Remove(slotNumber);
        _needToSave = true;        
        _forceSave = true;
        selectedSaveSlot = -1;
    }

    /// <summary>
    /// marks _needToSave true, cause SaveGameManager to save in LateUpdate
    /// </summary>
    public void Save(bool saveLayout = false, bool forceSave = false)
    {
        if (!DeathmatchManager.instance)
        {
            _needToSave = true;
            _needOnSave = true;
            _forceSave = forceSave ? true : _forceSave;
            _needSaveLayout = saveLayout ? true : _needSaveLayout;
        }
    }  

    public void OnDestroy()
    {
        if(_fileService != null)
        {
            _fileService.OnDestroy();
        }

        if (instance == this)
        {
            instance = null;
        }
    }
}

