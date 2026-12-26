using UnityEngine;
using System.Collections;
using System.Collections.Generic;
using System;
using System.Linq;
using UnityEngine.UI;

public class LayoutDebug : MonoBehaviour
{
    public static LayoutDebug instance;
    public RectTransform container;
    public DebugRoom roomUIPrefab;
    public GameMode gameMode;
    public Text roomCount;
    public Text stepCount;
    public string password;
    [Range(0, Constants.maxSeed)]
    public int seed;
    public bool clearLogOnRoomCountTest = true;
    public int highlightExpected = -1;

    [Tooltip("Draw each room from Resources/RoomTileMaps - export them from MegaBeast > Layout Generation > Export Room Tile Maps.")]
    public bool showTileMaps = true;

    public LayoutPattern pattern;

    public int fastSteps;
    public float stepTime = 0.1f;

    public RoomLayout currentLayout;
    public List<DebugRoom> debugRooms = new();

    public Sprite blank;

    public RectTransform area0Limits;
    public RectTransform area1Limits;
    public RectTransform area2Limits;
    public RectTransform area3Limits;
    public RectTransform beastGutsLimits;
    public RectTransform glitchLimits;
    
    public bool allAchievements;
    public List<AchievementID> achievements;

    public void Awake()
    {
        instance = this;        
    }

    private readonly List<Image> _pathDots = new();

    public void Start()
    {
        currentLayout = new RoomLayout();
    }

    public void GenerateLayout()
    {
#if UNITY_EDITOR
        Debug.ClearDeveloperConsole();
        UnityEditor.AssetDatabase.Refresh();
#endif
        StartCoroutine(StepThroughLevelGeneration());
    }

    public void BossRush()
    {
#if UNITY_EDITOR
        Debug.ClearDeveloperConsole();
        UnityEditor.AssetDatabase.Refresh();
#endif
        StartCoroutine(StepThroughBossRush());
    }

    public void ClassicBossRush()
    {
#if UNITY_EDITOR
        Debug.ClearDeveloperConsole();
        UnityEditor.AssetDatabase.Refresh();
#endif
        StartCoroutine(StepThroughClassicBossRush());
    }

    public void Update()
    {
        if(currentLayout != null)
        {
            //var axis = ReInput.controllers.Mouse.GetAxis(2);
            //if (_canvasScaler.scaleFactor < 8 && axis > 0)
            //{
            //    _canvasScaler.scaleFactor += Time.deltaTime * 4;
            //    _canvasScaler.scaleFactor = Mathf.Clamp(_canvasScaler.scaleFactor, 0.01f, 7);
            //}
            //else if (axis < 0 && _canvasScaler.scaleFactor > 0.01f)
            //{
            //    _canvasScaler.scaleFactor += Time.deltaTime * -4;
            //    _canvasScaler.scaleFactor = Mathf.Clamp(_canvasScaler.scaleFactor, 0.01f, 7);
            //}

            var offset = new Vector2(currentLayout.width / 2f, currentLayout.height / 2f);

            while (debugRooms.Count < currentLayout.roomAbstracts.Count)
            {
                var room = Instantiate(roomUIPrefab, container, true);
                debugRooms.Add(room);
            }

            for (var i = 0; i < debugRooms.Count; i++)
            {
                var room = debugRooms[i];
                if (i < currentLayout.roomAbstracts.Count)
                {
                    room.gameObject.SetActive(true);
                    var roomAbstract = currentLayout.roomAbstracts[i];
                    room.MatchAbstract(roomAbstract, offset);
                    if (highlightExpected >= 0)
                    {
                        room.highlight.gameObject.SetActive(roomAbstract.expectedCapabilitiesIndex == highlightExpected);
                        room.highlight.color = new Color(0, 1, 0, 0.2f);
                    }
                    else
                    {
                        room.highlight.gameObject.SetActive(true);
                        Color color = ExpCapColor(roomAbstract.expectedCapabilitiesIndex);
                        color.a = 0.15f;
                        room.highlight.color = color;
                        var hRect = room.highlight.GetComponent<RectTransform>();

                        if (roomAbstract.specialExpectedCapabilities != null)
                        {
                            room.specialExpected.gameObject.SetActive(true);
                            room.specialExpected.sprite = room.highlight.sprite;

                            float minX = 10000;
                            float maxX = 0;
                            float minY = 10000;
                            float maxY = 0;
                            var exp = 0;
                            foreach (var kvp in roomAbstract.specialExpectedCapabilities)
                            {
                                var pos = kvp.Key;
                                exp = kvp.Value;
                                if (pos.x < minX) { minX = pos.x; }
                                if (pos.x > maxX) { maxX = pos.x; }
                                if (pos.y < minY) { minY = pos.y; }
                                if (pos.y > maxY) { maxY = pos.y; }
                            }

                            color = LayoutDebug.ExpCapColor(exp);
                            color.a = 0.15f;
                            room.specialExpected.color = color;

                            var r = room.specialExpected.GetComponent<RectTransform>();
                            r.anchorMax = new Vector2((maxX+1f) / roomAbstract.width, (maxY+1f) / roomAbstract.height);
                            r.anchorMin = new Vector2(minX / roomAbstract.width, minY / roomAbstract.height);

                            minX = 10000;
                            maxX = 0;
                            minY = 10000;
                            maxY = 0;
                            for (var x = 0; x < roomAbstract.width; x++)
                            {
                                for (var y = 0; y < roomAbstract.height; y++)
                                {
                                    var key = new Int2D(x, y);
                                    if (!roomAbstract.specialExpectedCapabilities.ContainsKey(key))
                                    {
                                        if (x < minX) { minX = x; }
                                        if (x > maxX) { maxX = x; }
                                        if (y < minY) { minY = y; }
                                        if (y > maxY) { maxY = y; }
                                    }
                                }
                            }

                            hRect.anchorMax = new Vector2((maxX + 1f) / roomAbstract.width, (maxY + 1f) / roomAbstract.height);
                            hRect.anchorMin = new Vector2(minX / roomAbstract.width, minY / roomAbstract.height);
                        }
                        else
                        {
                            room.specialExpected.gameObject.SetActive(false);
                            hRect.anchorMin = Vector2.zero;
                            hRect.anchorMax = Vector2.one;
                        }
                    }
                }
                else
                {
                    room.gameObject.SetActive(false);
                }
            }

            if (currentLayout.environmentLimits != null)
            {
                foreach (var limit in currentLayout.environmentLimits)
                {
                    RectTransform rect = null;
                    switch (limit.Key)
                    {
                        case EnvironmentType.Surface:
                        case EnvironmentType.ForestSlums:
                            rect = area0Limits;
                            break;
                        case EnvironmentType.Cave:
                        case EnvironmentType.CoolantSewers:
                            rect = area1Limits;
                            break;
                        case EnvironmentType.Factory:
                        case EnvironmentType.CrystalMines:
                            rect = area2Limits;
                            break;
                        case EnvironmentType.BuriedCity:
                            rect = area3Limits;
                            break;
                        case EnvironmentType.BeastGuts:
                            rect = beastGutsLimits;
                            break;
                        case EnvironmentType.Glitch:
                            rect = glitchLimits;
                            break;
                    }

                    var sprite = LayoutMapStyle.instance.EnvironmentPattern(limit.Key);

                    if (rect != null)
                    {
                        rect.sizeDelta = Vector2.Scale(limit.Value.size, DebugRoom.roomUnit);
                        rect.anchoredPosition = Vector2.Scale(new Vector2(limit.Value.min.x - offset.x, limit.Value.yMax - offset.y - 1), DebugRoom.roomUnit);
                        if (sprite != null)
                        {
                            var rectImage = rect.GetComponent<Image>();
                            rectImage.sprite = sprite;
                        }
                    }
                }
            }
        }
    }

    private static Color32 ExpCapColor(int expCap)
    {
        switch (expCap)
        {
            case 1:
                return Color.red;
            case 2:
                return new Color(1, 0.45f, 0);
            case 3:
                return Color.yellow;                
            case 4:
                return Color.green;                
            case 5:
                return Color.cyan;                
            case 6:
                return Color.blue;                
            case 7:
                return Color.magenta;
            default:
                return Color.clear;
        }
    }

    private IEnumerator StepThroughLevelGeneration()
    {
        var layoutGenerator = new LayoutGenerator();

        currentLayout = new RoomLayout
        {
            gameMode = gameMode
        };

        var steps = 0;
        var achievementList = achievements;

        if (allAchievements)
        {
            achievementList = Enum.GetValues(typeof(AchievementID)).Cast<AchievementID>().ToList();
            achievementList.Remove(AchievementID.None);
        }   

        List<MajorItem> itemOrder = null;

        if(!string.IsNullOrEmpty(password))
        {
            var parameters = SeedHelper.KeyToParameters(password);
            if(parameters != null)
            {
                seed = parameters.seed;
                gameMode = parameters.gameMode;
                itemOrder = parameters.traversalItems;
                achievementList = SeedHelper.MergeAchievements(achievementList, parameters.achievements);
            }
        }

        var watcher = new DebugLayoutObserver
        {
            verbose = stepTime > 0,
            breakOnFailedAttempt = stepTime > 0,
        };
        layoutGenerator.observer = watcher;
        foreach (var unused in layoutGenerator.PopulateLayout(seed, currentLayout, achievementList, itemOrder, null, pattern, 1))
        {
            steps++;
            stepCount.text = $"Steps: {steps}";
            if (stepTime > 0 && steps > fastSteps)
            {
                yield return new WaitForSeconds(stepTime);
            }

            if (watcher.path != null && stepTime > 0)
            {
                var path = watcher.path;
                var count = _pathDots.Count > path.Count ? _pathDots.Count : path.Count;
                var offset = new Vector2(-currentLayout.width / 2f, -currentLayout.height / 2f) + new Vector2(0.5f, -0.5f);
                for (var i = 0; i < count; i++)
                {
                    if(i >= _pathDots.Count)
                    {
                        var dot = new GameObject($"Dot {_pathDots.Count}").AddComponent<Image>();
                        dot.rectTransform.SetParent(container);
                        dot.sprite = blank;
                        dot.rectTransform.sizeDelta = Vector2.one * (DebugRoom.roomUnit.y * 0.5f);
                        dot.color = Color.green;
                        _pathDots.Add(dot);
                    }

                    var d = _pathDots[i];
                    if (i < path.Count)
                    {
                        d.rectTransform.SetAsLastSibling();
                        d.gameObject.SetActive(true);
                        d.rectTransform.anchoredPosition = Vector2.Scale(path[i].Vector2() + offset, DebugRoom.roomUnit);
                    }
                    else
                    {
                        d.gameObject.SetActive(false);
                    }
                }
            }
        }
        roomCount.text = $"Room Count: {currentLayout.roomAbstracts.Count}";

        password = currentLayout.password;
    }

    private IEnumerator StepThroughBossRush()
    {
        var layoutGenerator = new LayoutGenerator();
        currentLayout = new RoomLayout();

        var steps = 0;

        var chevos = allAchievements ? null : achievements;
        foreach (var unused in layoutGenerator.BossRush(seed, currentLayout, chevos))
        {
            steps++;
            stepCount.text = $"Steps: {steps}";
            if (stepTime > 0 && steps > fastSteps)
            {
                yield return new WaitForSeconds(stepTime);
            }
        }
    }

    private IEnumerator StepThroughClassicBossRush()
    {
        var layoutGenerator = new LayoutGenerator();
        currentLayout = new RoomLayout();

        var steps = 0;

        foreach (var unused in layoutGenerator.ClassicBossRush(seed, currentLayout, achievements))
        {
            steps++;
            stepCount.text = $"Steps: {steps}";
            if (stepTime > 0 && steps > fastSteps)
            {
                yield return new WaitForSeconds(stepTime);
            }
        }
    }
}