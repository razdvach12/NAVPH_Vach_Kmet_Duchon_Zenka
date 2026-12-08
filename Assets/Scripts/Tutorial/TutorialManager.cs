using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// Interaktívny tutoriál v TutorialScene (kópia Encounter scény).
// Pripraví ľahký súboj a v krátkych krokoch vysvetlí hru (zvýrazní, o čom sa práve hovorí). Na konci vráti hráča do menu.
// Akčný krok sa dá preskočiť (SKIP), celý tutoriál ukončiť (EXIT). Vzhľad: kamenný rámik + pixelový font ako zvyšok hry.
// Awake musí bežať PRED TurnManagerom a ShopUIControllerom - pripraví PlayerStats a tréningovú room.
[DefaultExecutionOrder(-1000)]
public class TutorialManager : MonoBehaviour
{
    [Header("Výbava hráča v tutoriáli")]
    [Tooltip("Z tejto postavy sa vezmú zbrane a portrét")]
    [SerializeField] private CharacterData character;
    [SerializeField] private int tutorialStamina = 6;
    [SerializeField] private ConsumableData bomb;
    [SerializeField] private ConsumableData healthPotion;
    [Tooltip("Relikvie, ktoré hráč v tutoriáli má (napr. Shield of Courage, Fast Feather)")]
    [SerializeField] private List<ItemData> relics = new List<ItemData>();

    [Header("Tréningový nepriateľ")]
    [SerializeField] private string enemyName = "Training Golem";
    [SerializeField] private Sprite enemySprite;

    [Header("Vzhľad (štýl hry)")]
    [Tooltip("Font textov tutoriálu (prázdne = PressStart2P, pixelový font hry)")]
    [SerializeField] private TMP_FontAsset font;
    [Tooltip("Kamenný rámik panelu (prázdne = big_UI_anebo_weapon_select_pozadi)")]
    [SerializeField] private Sprite panelSprite;
    [Tooltip("Kamenné tlačidlo (prázdne = blank, ako tlačidlo MENU)")]
    [SerializeField] private Sprite buttonSprite;
    [SerializeField] private Color highlightColor = new Color(1f, 0.85f, 0.2f, 1f);

    [Header("Hudba")]
    [Tooltip("Track z MusicLibrary, ktorý hrá počas celého tutoriálu dokola")]
    [SerializeField] private string musicTrack = "TutorialBackground";

    private const string DefaultFontPath = "Fonts & Materials/PressStart2P-Regular SDF";

    // --- KROKY TUTORIÁLU ---

    private class Step
    {
        public string title;
        public string text;
        public Func<Rect?> target;   // Čo zvýrazniť (obdĺžnik na obrazovke), null = nič
        public Func<bool> isDone;    // null = informačný krok (tlačidlo Next), inak čaká na akciu hráča
        public Action onEnter;
        public Action onSkip;
        public bool needsCombat;     // Po skončení súboja sa krok automaticky preskočí
        public bool playerActs;      // Počas kroku je ovládanie hráča odomknuté
        public bool isFinal;
    }

    private readonly List<Step> steps = new List<Step>();
    private int currentIndex = -1;
    private bool advanceRequested;
    private bool exiting;

    private TurnManager turnManager;
    private ShopUIController shopUI;
    private PlayerStats stats;

    private int playerTurnsStarted;
    private int weaponsUsed;
    private bool combatOver;
    private bool playerDefeated;

    // UI
    private RectTransform canvasRect;
    private Canvas tutorialCanvas;
    private RectTransform panel;
    private RectTransform frame;
    private Image[] frameBars;
    private TextMeshProUGUI progressLabel;
    private TextMeshProUGUI titleLabel;
    private TextMeshProUGUI bodyLabel;
    private TextMeshProUGUI hintLabel;
    private Button nextButton;
    private TextMeshProUGUI nextButtonLabel;
    private Button skipStepButton;
    private Button exitButton;

    private void Awake()
    {
        turnManager = FindAnyObjectByType<TurnManager>();
        if (turnManager == null)
        {
            Debug.LogError("TutorialManager: v scéne chýba TurnManager.");
            enabled = false;
            return;
        }

        turnManager.HandleCombatEndExternally = true;
        turnManager.InputLocked = true;
        turnManager.onPlayerTurnStart.AddListener(() => playerTurnsStarted++);
        turnManager.onVictory.AddListener(() => combatOver = true);
        turnManager.onDefeat.AddListener(() => { combatOver = true; playerDefeated = true; });
        turnManager.WeaponUsed += OnWeaponUsed;

        SetupPlayer();
        SetupTrainingRoom();
    }

    private void OnDestroy()
    {
        if (turnManager != null) turnManager.WeaponUsed -= OnWeaponUsed;
    }

    private void OnWeaponUsed() => weaponsUsed++;

    private IEnumerator Start()
    {
        shopUI = FindAnyObjectByType<ShopUIController>();
        PlayTutorialMusic();
        BuildUI();
        BuildSteps();

        // Počkáme, kým sa vygenerujú gridy a začne prvý ťah hráča
        while (playerTurnsStarted == 0 && !combatOver) yield return null;

        yield return RunSteps();
    }

    // --- PRÍPRAVA SÚBOJA ---

    private void SetupPlayer()
    {
        stats = PlayerStats.EnsureInstance();
        if (character != null) stats.InitializeCharacter(character);

        stats.maxStamina = tutorialStamina;
        stats.playerHealthPreset = BuildPreset("TutorialPlayerHp", new[]
        {
            "........",
            "..BBBB..",
            ".BLBBIB.",
            ".BBBBBB.",
            ".NBBBBR.",
            ".BBBBBB.",
            "..BBBB..",
            "........"
        }, (x, y) => 2);

        // Hráč začína trochu zranený, aby mal čo liečiť Health Potionom
        GridPreset hp = stats.playerHealthPreset;
        stats.playerCurrentHp = new int[hp.width * hp.height];
        for (int x = 0; x < hp.width; x++)
        {
            for (int y = 0; y < hp.height; y++)
            {
                CellSetup cell = hp.GetCell(x, y);
                if (cell.element != BlockElement.None) stats.playerCurrentHp[y * hp.width + x] = cell.thickness;
            }
        }
        foreach (Vector2Int damaged in new[] { new Vector2Int(2, 3), new Vector2Int(3, 3), new Vector2Int(4, 5), new Vector2Int(3, 6) })
        {
            stats.playerCurrentHp[damaged.y * hp.width + damaged.x] = 1;
        }

        stats.consumables.Clear();
        if (bomb != null) stats.TryAddConsumable(bomb);
        if (healthPotion != null) stats.TryAddConsumable(healthPotion);

        stats.relics.Clear();
        foreach (ItemData relic in relics)
        {
            if (relic != null) stats.AddPurchasedItem(relic);
        }
    }

    private void SetupTrainingRoom()
    {
        GridPreset body = BuildPreset("TrainingGolem", new[]
        {
            ".BBB.",
            "BLBIB",
            "BBRBB",
            "BNBBB",
            ".BBB."
        }, (x, y) => (x >= 1 && x <= 3 && y >= 1 && y <= 3) ? 2 : 1);
        body.weaponIcon = enemySprite;

        GridPreset poke = BuildPreset("Poke", new[] { "B", "B" }, (x, y) => 1);

        EnemyData enemy = ScriptableObject.CreateInstance<EnemyData>();
        enemy.name = enemyName;
        enemy.enemyName = enemyName;
        enemy.enemySprite = enemySprite;
        enemy.tier = 1;
        enemy.bodyPreset = body;
        enemy.goldReward = 0;
        enemy.attacks = new List<EnemyAttack> { new EnemyAttack { pattern = poke, targeting = EnemyTargeting.Random } };

        Vector2Int board = turnManager.enemyGrid != null ? turnManager.enemyGrid.BoardSize : new Vector2Int(20, 8);
        RoomData room = ScriptableObject.CreateInstance<RoomData>();
        room.name = "TutorialRoom";
        room.difficulty = RoomDifficulty.Easy;
        room.slots = new List<RoomSlot>
        {
            new RoomSlot
            {
                tier = 1,
                fixedEnemy = enemy,
                position = new Vector2Int(Mathf.Max(0, (board.x - body.width) / 2), Mathf.Max(0, (board.y - body.height) / 2))
            }
        };

        EncounterSelection.NextRoom = room;
        EncounterSelection.NextDifficulty = null;
    }

    // Vytvorí grid z textu: B = Basic, L = Lava, I = Ice, N = Nature, R = Rock, . = prázdne
    private static GridPreset BuildPreset(string presetName, string[] rows, Func<int, int, int> thickness)
    {
        GridPreset preset = ScriptableObject.CreateInstance<GridPreset>();
        preset.name = presetName;
        preset.height = rows.Length;
        preset.width = rows[0].Length;
        preset.actionType = CellSetup.Gridtype.Character;
        preset.cells = new CellSetup[preset.width * preset.height];

        for (int y = 0; y < preset.height; y++)
        {
            for (int x = 0; x < preset.width; x++)
            {
                BlockElement element = rows[y][x] switch
                {
                    'B' => BlockElement.Basic,
                    'L' => BlockElement.Lava,
                    'I' => BlockElement.Ice,
                    'N' => BlockElement.Nature,
                    'R' => BlockElement.Rock,
                    _ => BlockElement.None
                };
                preset.cells[y * preset.width + x] = new CellSetup { element = element, thickness = Mathf.Clamp(thickness(x, y), 1, 3) };
            }
        }
        return preset;
    }

    // --- HUDBA ---

    // TutorialBackground hrá dokola počas celého tutoriálu (TurnManager v tutoriáli hudbu nemení)
    private void PlayTutorialMusic()
    {
        if (MusicManager.Instance == null || string.IsNullOrEmpty(musicTrack)) return;
        if (MusicManager.Instance.MusicSource != null) MusicManager.Instance.MusicSource.loop = true;
        MusicManager.Instance.PlayMusic(musicTrack);
    }

    // --- OBSAH TUTORIÁLU (krátke kroky, málo textu) ---

    private void BuildSteps()
    {
        InfoStep("Welcome!",
            "Learn the basics in one quick fight.\nGoal of the game: reach the end of the map and beat the <b>Boss</b>.");

        InfoStep("This is you",
            "Every cell is a piece of your health. Lose them all and the run is over.", PlayerGridRect);
        InfoStep("The enemy",
            "Destroy <b>all</b> enemy cells to win the fight.", EnemyGridRect);
        InfoStep("Stamina",
            "Weapons and items cost stamina. It refills every turn.", StaminaRect);

        ActionStep("Attack!",
            "Click a weapon, aim at the enemy and <b>left click</b>.\n<b>Right click</b> rotates the weapon.",
            WeaponsAndEnemyRect, () => weaponsUsed > weaponsAtStepStart, onEnter: () => weaponsAtStepStart = weaponsUsed);
        ActionStep("Throw the Bomb",
            "Items are used once. Click the <b>Bomb</b> and place it on the enemy.",
            ConsumablesAndEnemyRect, () => bomb == null || !stats.consumables.Contains(bomb));
        InfoStep("Relics",
            "Relics give you a passive bonus for the whole run.", RelicsRect);

        ActionStep("End your turn",
            "Done? Click <b>End Turn</b>.",
            EndTurnRect, () => playerTurnsStarted >= 2 || turnManager.State == TurnState.EnemyTurn,
            onSkip: ForceEndTurn);
        WaitStep("Enemy turn",
            "<color=#FF5555>Red cells</color> show where the enemy hits.",
            PlayerGridRect, () => playerTurnsStarted >= 2);

        InfoStep("Elements",
            "Colored cells have powers that trigger after their owner's turn:\n" +
            "<color=#FF8A3D>Lava</color> burns  <color=#7FD4FF>Ice</color> dodges  " +
            "<color=#7CD66B>Nature</color> grows  <color=#C9B79C>Rock</color> hardens", PlayerGridRect);

        ActionStep("Heal up",
            "Use the <b>Health Potion</b> on <b>your own</b> cells.",
            ConsumablesAndPlayerRect, () => healthPotion == null || !stats.consumables.Contains(healthPotion));

        ActionStep("Finish it!",
            "Destroy the golem. End your turn when you run out of stamina.",
            EnemyGridRect, () => combatOver);

        InfoStep("After a fight",
            "Pick a reward, then choose your path on the map: fights, shops, chests and rests.");
        steps.Add(new Step
        {
            title = "You are ready!",
            text = "Good luck on your first run!",
            isFinal = true
        });
    }

    private int weaponsAtStepStart;

    private void InfoStep(string title, string text, Func<Rect?> target = null)
    {
        steps.Add(new Step { title = title, text = text, target = target });
    }

    private void ActionStep(string title, string text, Func<Rect?> target, Func<bool> isDone,
        Action onEnter = null, Action onSkip = null)
    {
        steps.Add(new Step
        {
            title = title, text = text, target = target, isDone = isDone,
            onEnter = onEnter, onSkip = onSkip, needsCombat = true, playerActs = true
        });
    }

    // Krok bez akcie hráča - čaká, kým sa niečo v hre stane (napr. ťah nepriateľa)
    private void WaitStep(string title, string text, Func<Rect?> target, Func<bool> isDone)
    {
        steps.Add(new Step { title = title, text = text, target = target, isDone = isDone, needsCombat = true });
    }

    // --- PRIEBEH ---

    private IEnumerator RunSteps()
    {
        for (currentIndex = 0; currentIndex < steps.Count; currentIndex++)
        {
            Step step = steps[currentIndex];
            if (step.needsCombat && combatOver) continue;

            advanceRequested = false;
            step.onEnter?.Invoke();
            ShowStep(step);

            while (!advanceRequested)
            {
                if (playerDefeated)
                {
                    yield return ShowDefeat();
                    yield break;
                }
                if (step.isDone != null && (step.isDone() || (step.needsCombat && combatOver))) break;

                // Ovládanie je odomknuté iba počas krokov, kde má hráč niečo urobiť
                turnManager.InputLocked = !step.playerActs;
                yield return null;
            }

            turnManager.InputLocked = true;

            // Krátka pauza, aby hráč videl výsledok svojej akcie
            if (step.isDone != null && !advanceRequested) yield return new WaitForSeconds(0.6f);
        }
    }

    private IEnumerator ShowDefeat()
    {
        turnManager.InputLocked = true;
        ShowStep(new Step
        {
            title = "Defeated!",
            text = "Only practice. Now try a real run!",
            isFinal = true
        });
        yield break;
    }

    private void ForceEndTurn()
    {
        turnManager.InputLocked = false;
        turnManager.EndPlayerTurn();
    }

    private void OnNextClicked()
    {
        Step step = CurrentStep;
        if (step != null && step.isFinal)
        {
            ExitTutorial();
            return;
        }
        advanceRequested = true;
    }

    private void OnSkipStepClicked()
    {
        CurrentStep?.onSkip?.Invoke();
        advanceRequested = true;
    }

    private void ExitTutorial()
    {
        if (exiting) return;
        exiting = true;

        if (turnManager != null) turnManager.InputLocked = true;
        LoadingScene.Load(SceneIds.Menu);
    }

    private Step CurrentStep => displayedStep;
    private Step displayedStep;

    private void Update()
    {
        if (panel == null || displayedStep == null) return;

        // Enter / medzerník = Next (iba pri informačných krokoch)
        if (Keyboard.current != null && displayedStep.isDone == null
            && (Keyboard.current.enterKey.wasPressedThisFrame || Keyboard.current.spaceKey.wasPressedThisFrame))
        {
            OnNextClicked();
        }

        UpdateHighlight();
    }

    // --- UI ---

    private void ShowStep(Step step)
    {
        displayedStep = step;

        int number = steps.IndexOf(step) + 1;
        progressLabel.text = number > 0 ? $"{number}/{steps.Count}" : "";
        titleLabel.text = step.title;
        bodyLabel.text = step.text;

        bool waitsForGame = step.isDone != null;
        nextButton.gameObject.SetActive(!waitsForGame);
        nextButtonLabel.text = step.isFinal ? "MENU" : "NEXT";
        skipStepButton.gameObject.SetActive(waitsForGame);
        exitButton.gameObject.SetActive(!step.isFinal);

        // Krátka nápoveda, či hráč má niečo urobiť, alebo počkať
        hintLabel.text = step.playerActs ? "YOUR MOVE" : (waitsForGame ? "WAIT..." : "");

        UpdateHighlight();
    }

    private void UpdateHighlight()
    {
        Rect? target = displayedStep?.target?.Invoke();
        bool hasTarget = target.HasValue && target.Value.width > 1f && target.Value.height > 1f;
        frame.gameObject.SetActive(hasTarget);

        // Panel dáme na opačnú stranu obrazovky, ako je zvýraznená vec (stred 16:9 obrazu, nie celej obrazovky)
        Camera uiCam = tutorialCanvas != null && tutorialCanvas.renderMode != RenderMode.ScreenSpaceOverlay ? tutorialCanvas.worldCamera : null;
        float middleY = uiCam != null ? uiCam.pixelRect.center.y : Screen.height * 0.5f;
        bool targetInLowerHalf = hasTarget && target.Value.center.y < middleY;
        SetPanelAtTop(targetInLowerHalf);

        // Pixelové "skokové" blikanie (nie plynulé) - sedí k pixel-art štýlu
        bool blinkOn = Mathf.Repeat(Time.unscaledTime * 2f, 1f) < 0.5f;

        if (hintLabel != null && hintLabel.text.Length > 0)
        {
            Color hc = highlightColor;
            hc.a = blinkOn ? 1f : 0.55f;
            hintLabel.color = hc;
        }

        if (!hasTarget) return;

        const float padding = 14f;
        Rect r = target.Value;
        RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, r.min, uiCam, out Vector2 min);
        RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, r.max, uiCam, out Vector2 max);
        frame.anchoredPosition = (min + max) * 0.5f;
        frame.sizeDelta = new Vector2(Mathf.Abs(max.x - min.x) + padding * 2f, Mathf.Abs(max.y - min.y) + padding * 2f);

        Color c = highlightColor;
        c.a = blinkOn ? 1f : 0.45f;
        foreach (Image bar in frameBars) bar.color = c;
    }

    private void SetPanelAtTop(bool top)
    {
        float y = top ? 1f : 0f;
        panel.anchorMin = new Vector2(0.5f, y);
        panel.anchorMax = new Vector2(0.5f, y);
        panel.pivot = new Vector2(0.5f, y);
        panel.anchoredPosition = new Vector2(0f, top ? -20f : 20f);
    }

    private void BuildUI()
    {
        ResolveStyleAssets();

        var canvasGo = new GameObject("TutorialCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        canvasGo.transform.SetParent(transform, false);
        Canvas canvas = canvasGo.GetComponent<Canvas>();
        tutorialCanvas = canvas;
        Camera cam = Camera.main;
        if (cam != null)
        {
            // Camera canvas - ostane vo vnútri 16:9 obrazu (ResolutionManager robí čierne pásy na iných pomeroch strán)
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = cam;
            canvas.planeDistance = Mathf.Max(cam.nearClipPlane + 0.05f, 0.5f);
        }
        else
        {
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        }
        canvas.sortingOrder = 1500; // Nad hrou aj nad ostatným UI (prepnuté Overlay canvasy majú +1000)
        CanvasScaler scaler = canvasGo.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 1f; // Podľa výšky - rovnako ako kamera a ostatné canvasy
        canvasRect = canvasGo.GetComponent<RectTransform>();

        // Rámik zvýraznenia (4 hrubé pixelové pásiky okolo cieľa)
        frame = CreateRect("Highlight", canvasRect);
        frame.anchorMin = frame.anchorMax = frame.pivot = new Vector2(0.5f, 0.5f);
        const float t = 8f;
        frameBars = new[]
        {
            CreateBar(frame, new Vector2(0, 1), new Vector2(1, 1), new Vector2(-t, 0), new Vector2(t, t)),
            CreateBar(frame, new Vector2(0, 0), new Vector2(1, 0), new Vector2(-t, -t), new Vector2(t, 0)),
            CreateBar(frame, new Vector2(0, 0), new Vector2(0, 1), new Vector2(-t, 0), new Vector2(0, 0)),
            CreateBar(frame, new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 0), new Vector2(t, 0))
        };

        // Panel: kamenný rámik ako ostatné panely v hre
        panel = CreateRect("Panel", canvasRect);
        panel.sizeDelta = new Vector2(1180f, 250f);
        Image panelBg = panel.gameObject.AddComponent<Image>();
        ApplyStoneSprite(panelBg, panelSprite, 0.22f, new Color(0.16f, 0.15f, 0.17f, 0.97f));

        titleLabel = CreateText(panel, "Title", 30, Color.white, TextAlignmentOptions.TopLeft);
        SetRect(titleLabel.rectTransform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(44, -84), new Vector2(-170, -40));

        progressLabel = CreateText(panel, "Progress", 16, new Color(1f, 1f, 1f, 0.45f), TextAlignmentOptions.TopRight);
        SetRect(progressLabel.rectTransform, new Vector2(1, 1), new Vector2(1, 1), new Vector2(-170, -70), new Vector2(-44, -44));

        bodyLabel = CreateText(panel, "Body", 19, new Color(0.92f, 0.92f, 0.92f), TextAlignmentOptions.TopLeft);
        bodyLabel.textWrappingMode = TextWrappingModes.Normal;
        bodyLabel.lineSpacing = 22f;
        SetRect(bodyLabel.rectTransform, new Vector2(0, 0), new Vector2(1, 1), new Vector2(44, 96), new Vector2(-44, -100));

        hintLabel = CreateText(panel, "Hint", 16, highlightColor, TextAlignmentOptions.BottomLeft);
        SetRect(hintLabel.rectTransform, new Vector2(0, 0), new Vector2(0.5f, 0), new Vector2(44, 36), new Vector2(0, 66));

        // Tlačidlá v štýle MENU: vpravo NEXT / SKIP, vedľa nich EXIT
        nextButton = CreateButton(panel, "NEXT", OnNextClicked);
        nextButtonLabel = nextButton.GetComponentInChildren<TextMeshProUGUI>();
        PlaceButton(nextButton, offset: 40f, width: 200f);

        skipStepButton = CreateButton(panel, "SKIP", OnSkipStepClicked);
        PlaceButton(skipStepButton, offset: 40f, width: 200f);

        exitButton = CreateButton(panel, "EXIT", ExitTutorial);
        PlaceButton(exitButton, offset: 256f, width: 170f);
    }

    // Font a sprity v štýle hry - ak nie sú priradené v Inspectore, nájdu sa samé
    private void ResolveStyleAssets()
    {
        if (font == null) font = Resources.Load<TMP_FontAsset>(DefaultFontPath);
#if UNITY_EDITOR
        if (panelSprite == null) panelSprite = LoadEditorSprite("Assets/UI/Buttons/big_UI_anebo_weapon_select_pozadi.png");
        if (buttonSprite == null) buttonSprite = LoadEditorSprite("Assets/UI/Buttons/blank.png");
#endif
    }

#if UNITY_EDITOR
    private static Sprite LoadEditorSprite(string path)
    {
        foreach (UnityEngine.Object asset in UnityEditor.AssetDatabase.LoadAllAssetsAtPath(path))
        {
            if (asset is Sprite sprite) return sprite;
        }
        return null;
    }
#endif

    // Kamenný sprite roztiahnutý ako 9-slice (okraje sa nedeformujú, ostanú pixelové)
    private static void ApplyStoneSprite(Image image, Sprite source, float borderFraction, Color fallbackColor)
    {
        if (source == null)
        {
            image.color = fallbackColor;
            return;
        }

        Rect r = source.rect;
        float bx = Mathf.Round(r.width * borderFraction);
        float by = Mathf.Round(r.height * borderFraction);
        Sprite sliced = Sprite.Create(source.texture, r, new Vector2(0.5f, 0.5f), source.pixelsPerUnit, 0,
            SpriteMeshType.FullRect, new Vector4(bx, by, bx, by));
        sliced.name = source.name + "_Sliced";

        image.sprite = sliced;
        image.type = Image.Type.Sliced;
        image.fillCenter = true;
        image.color = Color.white;
        // Pixely rámika sa zväčšia ~4x - hrúbka ako na kamenných tlačidlách v hre
        image.pixelsPerUnitMultiplier = 0.25f;
    }

    private static RectTransform CreateRect(string objectName, Transform parent)
    {
        var go = new GameObject(objectName, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return go.GetComponent<RectTransform>();
    }

    private static void SetRect(RectTransform rect, Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax)
    {
        rect.anchorMin = anchorMin;
        rect.anchorMax = anchorMax;
        rect.offsetMin = offsetMin;
        rect.offsetMax = offsetMax;
    }

    private static Image CreateBar(RectTransform parent, Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax)
    {
        RectTransform rect = CreateRect("Bar", parent);
        SetRect(rect, anchorMin, anchorMax, offsetMin, offsetMax);
        Image img = rect.gameObject.AddComponent<Image>();
        img.raycastTarget = false;
        return img;
    }

    private TextMeshProUGUI CreateText(Transform parent, string objectName, float size, Color color, TextAlignmentOptions alignment)
    {
        RectTransform rect = CreateRect(objectName, parent);
        TextMeshProUGUI text = rect.gameObject.AddComponent<TextMeshProUGUI>();
        if (font != null) text.font = font;
        text.fontSize = size;
        text.color = color;
        text.alignment = alignment;
        text.richText = true;
        text.raycastTarget = false;
        return text;
    }

    // Tlačidlo ako MENU v hre: kamenný rámik, čierny pixelový text, odozva cez ButtonFeedback
    private Button CreateButton(Transform parent, string label, UnityEngine.Events.UnityAction onClick)
    {
        RectTransform rect = CreateRect(label + "Button", parent);
        Image img = rect.gameObject.AddComponent<Image>();
        ApplyStoneSprite(img, buttonSprite, 0.2f, new Color(0.45f, 0.45f, 0.47f));
        Button button = rect.gameObject.AddComponent<Button>();
        button.targetGraphic = img;
        ColorBlock colors = button.colors;
        colors.highlightedColor = new Color(0.9f, 0.9f, 0.9f);
        colors.pressedColor = new Color(0.7f, 0.7f, 0.7f);
        button.colors = colors;
        button.onClick.AddListener(onClick);

        TextMeshProUGUI text = CreateText(rect, "Text", 20, Color.black, TextAlignmentOptions.Center);
        text.text = label;
        SetRect(text.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);

        ButtonFeedbackInstaller.Attach(button);
        return button;
    }

    // Tlačidlá sú vpravo dole v paneli (offset = vzdialenosť od pravého okraja)
    private static void PlaceButton(Button button, float offset, float width)
    {
        RectTransform rect = (RectTransform)button.transform;
        rect.anchorMin = rect.anchorMax = new Vector2(1f, 0f);
        rect.pivot = new Vector2(1f, 0f);
        rect.sizeDelta = new Vector2(width, 64f);
        rect.anchoredPosition = new Vector2(-offset, 26f);
    }

    // --- ZVÝRAZNENIE: obdĺžnik na obrazovke ---

    private Rect? PlayerGridRect() => turnManager.playerGrid != null ? ScreenRectOf(turnManager.playerGrid.GetComponentsInChildren<SlotValue>()) : null;

    private Rect? EnemyGridRect()
    {
        if (turnManager.enemyGrid == null) return null;
        var alive = new List<Component>();
        foreach (SlotValue block in turnManager.enemyGrid.GetComponentsInChildren<SlotValue>())
        {
            if (block.IsAlive) alive.Add(block);
        }
        return ScreenRectOf(alive);
    }

    private Rect? StaminaRect() => turnManager.StaminaContainer != null ? ScreenRectOf(new Component[] { turnManager.StaminaContainer }) : null;

    private Rect? PortraitsRect()
    {
        if (shopUI == null) return null;
        var parts = new List<Component>();
        if (shopUI.CharacterPortraitImage != null) parts.Add(shopUI.CharacterPortraitImage);
        if (shopUI.EnemyPortraitImages != null)
        {
            foreach (Image img in shopUI.EnemyPortraitImages)
            {
                if (img != null && img.enabled && img.sprite != null) parts.Add(img);
            }
        }
        return ScreenRectOf(parts);
    }

    private Rect? WeaponsRect() => SlotsRect(shopUI != null ? shopUI.WeaponSlotObjects : null);
    private Rect? ConsumablesRect() => SlotsRect(shopUI != null ? shopUI.ConsumableSlotObjects : null);
    private Rect? RelicsRect() => SlotsRect(shopUI != null ? shopUI.RelicSlotObjects : null);

    private Rect? WeaponsAndEnemyRect() => Union(WeaponsRect(), EnemyGridRect());
    private Rect? ConsumablesAndEnemyRect() => Union(ConsumablesRect(), EnemyGridRect());
    private Rect? ConsumablesAndPlayerRect() => Union(ConsumablesRect(), PlayerGridRect());

    private Rect? EndTurnRect()
    {
        var parts = new List<Component>();
        foreach (EndTurnButton button in FindObjectsByType<EndTurnButton>(FindObjectsInactive.Exclude))
        {
            if (button.isActiveAndEnabled) parts.Add(button);
        }
        return ScreenRectOf(parts);
    }

    // Prvé živé políčko daného živlu - najprv u hráča, potom u nepriateľa
    private Rect? ElementRect(BlockElement element)
    {
        foreach (GridManager grid in new[] { turnManager.playerGrid, turnManager.enemyGrid })
        {
            if (grid == null) continue;
            foreach (SlotValue block in grid.GetComponentsInChildren<SlotValue>())
            {
                if (block.IsAlive && block.element == element) return ScreenRectOf(new Component[] { block });
            }
        }
        return PlayerGridRect();
    }

    private static Rect? SlotsRect(GameObject[] slots)
    {
        if (slots == null) return null;
        var parts = new List<Component>();
        foreach (GameObject slot in slots)
        {
            if (slot != null && slot.activeInHierarchy) parts.Add(slot.transform);
        }
        return ScreenRectOf(parts);
    }

    private static Rect? Union(Rect? a, Rect? b)
    {
        if (!a.HasValue) return b;
        if (!b.HasValue) return a;
        return Rect.MinMaxRect(Mathf.Min(a.Value.xMin, b.Value.xMin), Mathf.Min(a.Value.yMin, b.Value.yMin),
                               Mathf.Max(a.Value.xMax, b.Value.xMax), Mathf.Max(a.Value.yMax, b.Value.yMax));
    }

    // Spojí obdĺžniky na obrazovke všetkých daných objektov (UI aj 2D sprity v scéne)
    private static Rect? ScreenRectOf(IEnumerable<Component> parts)
    {
        Rect? result = null;
        foreach (Component part in parts)
        {
            if (part == null || !part.gameObject.activeInHierarchy) continue;
            result = Union(result, ScreenRectOf(part));
        }
        return result;
    }

    private static Rect? ScreenRectOf(Component part)
    {
        Camera worldCam = Camera.main;

        // UI objekt v Canvase
        Canvas canvas = part.GetComponentInParent<Canvas>();
        if (canvas != null && part.transform is RectTransform rect)
        {
            Canvas root = canvas.rootCanvas;
            Camera cam = root.renderMode == RenderMode.ScreenSpaceOverlay ? null : (root.worldCamera != null ? root.worldCamera : worldCam);
            Vector3[] corners = new Vector3[4];
            rect.GetWorldCorners(corners);
            Rect? r = null;
            foreach (Vector3 corner in corners)
            {
                Vector2 p = RectTransformUtility.WorldToScreenPoint(cam, corner);
                r = Union(r, new Rect(p, Vector2.zero));
            }
            return r;
        }

        // 2D objekt v scéne - hranice jeho rendererov (alebo collidera)
        if (worldCam == null) return null;
        Bounds? bounds = null;
        foreach (Renderer renderer in part.GetComponentsInChildren<Renderer>())
        {
            if (!renderer.enabled || !renderer.gameObject.activeInHierarchy) continue;
            if (bounds.HasValue) { Bounds b = bounds.Value; b.Encapsulate(renderer.bounds); bounds = b; }
            else bounds = renderer.bounds;
        }
        if (!bounds.HasValue)
        {
            Collider2D col = part.GetComponentInChildren<Collider2D>();
            if (col == null) return null;
            bounds = col.bounds;
        }

        Vector3 min = worldCam.WorldToScreenPoint(bounds.Value.min);
        Vector3 max = worldCam.WorldToScreenPoint(bounds.Value.max);
        return Rect.MinMaxRect(Mathf.Min(min.x, max.x), Mathf.Min(min.y, max.y), Mathf.Max(min.x, max.x), Mathf.Max(min.y, max.y));
    }
}
