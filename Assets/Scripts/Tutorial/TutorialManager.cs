using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// Runs the guided practice battle inside the standard <c>Encounter</c> scene when launched via <see cref="StartTraining"/>
/// (self-destructs immediately during normal map encounters). Initializes a sample character loadout plus a Bomb,
/// builds a step-by-step pixel-art overlay highlighting combat UI regions, and returns to <c>NewTutorialScene</c> when finished.
/// Executes before <see cref="TurnManager"/> and <see cref="ShopUIController"/> so <see cref="PlayerStats"/> and the training room are ready in <c>Awake</c>.
/// </summary>
[DefaultExecutionOrder(-1000)]
public class TutorialManager : MonoBehaviour
{
    [Header("Výbava hráča v tutoriáli")]
    [Tooltip("Postava, ktorej štartová výbava (životy, zbrane, stamina) sa v tutoriáli použije")]
    [SerializeField] private CharacterData character;
    [SerializeField] private ConsumableData bomb;

    [Header("Tréningový súboj")]
    [Tooltip("Room, ktorá sa v tutoriáli bojuje (T1_1Random_1 = jeden náhodný nepriateľ tieru 1 z Enemy Pool na TurnManageri)")]
    [SerializeField] private RoomData trainingRoom;

    [Header("Vzhľad (štýl hry)")]
    [Tooltip("Font textov tutoriálu (prázdne = PressStart2P, pixelový font hry)")]
    [SerializeField] private TMP_FontAsset font;
    [Tooltip("Kamenný rámik panelu")]
    [SerializeField] private Sprite panelSprite;
    [Tooltip("Kamenné tlačidlo (ako tlačidlo MENU)")]
    [SerializeField] private Sprite buttonSprite;
    [SerializeField] private Color highlightColor = new Color(1f, 0.85f, 0.2f, 1f);

    [Header("Hudba")]
    [Tooltip("Track z MusicLibrary, ktorý hrá počas celého tutoriálu dokola")]
    [SerializeField] private string musicTrack = "TutorialBackground";

    private const string DefaultFontPath = "Fonts & Materials/PressStart2P-Regular SDF";

    // --- TUTORIAL STEP DEFINITION ---

    private class Step
    {
        public string title;
        public string text;
        public Func<Rect?> target;   // Screen-space rectangle to frame with the blinking highlight (null = no highlight).
        public Func<bool> isDone;    // null = informational step advanced via NEXT; otherwise waits until the condition becomes true.
        public Action onEnter;
        public Action onSkip;
        public bool needsCombat;     // Automatically skipped if combat has already ended.
        public bool playerActs;      // Unlocks player combat input while this step is active.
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

    // Armed exclusively by StartTraining() so normal map encounters never activate TutorialManager.
    private static bool trainingRequested;

    /// <summary>
    /// Flags the upcoming <c>Encounter</c> load as a guided training battle and initiates the scene transition.
    /// </summary>
    public static void StartTraining()
    {
        if (LoadingScene.IsBusy) return;
        trainingRequested = true;
        LoadingScene.Load(SceneIds.Encounter);
    }

    private void Awake()
    {
        if (!trainingRequested)
        {
            Destroy(this);
            return;
        }
        trainingRequested = false;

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

        // Wait until combat grids finish generating and the player's first turn begins.
        while (playerTurnsStarted == 0 && !combatOver) yield return null;

        yield return RunSteps();
    }

    // --- COMBAT SETUP ---

    // Initializes a fresh character loadout (full HP, starting weapons, and stamina) plus a Bomb consumable to practice with.
    private void SetupPlayer()
    {
        stats = PlayerStats.EnsureInstance();
        if (character != null) stats.InitializeCharacter(character);
        if (bomb != null) stats.TryAddConsumable(bomb);
    }

    // Passes the configured training RoomData to TurnManager via EncounterSelection.
    private void SetupTrainingRoom()
    {
        if (trainingRoom == null) Debug.LogWarning("TutorialManager: nie je priradená Training Room - TurnManager vyberie náhodnú room.", this);

        EncounterSelection.NextRoom = trainingRoom;
        EncounterSelection.NextDifficulty = null;
    }

    // --- MUSIC ---

    // Loops TutorialBackground throughout the practice battle (TurnManager leaves tutorial music uninterrupted).
    private void PlayTutorialMusic()
    {
        if (MusicManager.Instance == null || string.IsNullOrEmpty(musicTrack)) return;
        if (MusicManager.Instance.MusicSource != null) MusicManager.Instance.MusicSource.loop = true;
        MusicManager.Instance.PlayMusic(musicTrack);
    }

    // --- TUTORIAL SEQUENCE ---
    // Detailed rules (health, elements, weapon controls, item categories) are covered in NewTutorialScene;
    // the practice battle focuses concisely on pointing out live UI elements and letting the player try each action.

    private void BuildSteps()
    {
        InfoStep("Training battle",
            "Try out what you learned in one quick fight.");

        InfoStep("This is you",
            "If you lose all your cells the run is over.", PlayerGridRect);
        InfoStep("The enemy",
            "Destroy <b>all</b> enemy cells to win the fight.", EnemyGridRect);
        InfoStep("Stamina",
            "Your stamina refills every turn.", StaminaRect);

        ActionStep("Attack!",
            "Hit the enemy with a weapon.",
            WeaponsAndEnemyRect, () => weaponsUsed > weaponsAtStepStart, onEnter: () => weaponsAtStepStart = weaponsUsed);
        ActionStep("Throw the Bomb",
            "Use the <b>Bomb</b> on the enemy.",
            ConsumablesAndEnemyRect, () => bomb == null || !stats.consumables.Contains(bomb));

        ActionStep("End your turn",
            "Done? Click <b>End Turn</b>.",
            EndTurnRect, () => playerTurnsStarted >= 2 || turnManager.State == TurnState.EnemyTurn,
            onSkip: ForceEndTurn);
        WaitStep("Enemy turn",
            "<color=#C27BFF>Purple cells</color> show where the enemy hits.",
            PlayerGridRect, () => playerTurnsStarted >= 2);

        ActionStep("Finish it!",
            "Destroy the enemy. End your turn when you run out of stamina.",
            EnemyGridRect, () => combatOver);

        InfoStep("After a fight",
            "Pick a reward, then choose your path on the map.");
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

    // Passive step keeping input locked until an in-game event completes (such as the enemy's turn).
    private void WaitStep(string title, string text, Func<Rect?> target, Func<bool> isDone)
    {
        steps.Add(new Step { title = title, text = text, target = target, isDone = isDone, needsCombat = true });
    }

    // --- STEP EXECUTION ---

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

                // Unlock combat controls only during interactive player-action steps.
                turnManager.InputLocked = !step.playerActs;
                yield return null;
            }

            turnManager.InputLocked = true;

            // Brief pause after an action completes so the player can observe its effect before advancing.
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

        // Return to the tutorial rules scene (or fall back to the main menu if the rules scene is not in Build Settings).
        if (LoadingScene.GetBuildIndex(SceneIds.TutorialRulesName) >= 0) LoadingScene.Load(SceneIds.TutorialRulesName);
        else LoadingScene.Load(SceneIds.Menu);
    }

    private Step CurrentStep => displayedStep;
    private Step displayedStep;

    private void Update()
    {
        if (panel == null || displayedStep == null) return;

        // Allow advancing informational steps via Enter or Space as well.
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
        nextButtonLabel.text = step.isFinal ? "RULES" : "NEXT";
        skipStepButton.gameObject.SetActive(waitsForGame);
        exitButton.gameObject.SetActive(!step.isFinal);

        // Short prompt indicating whether the player should act now or wait for an event.
        hintLabel.text = step.playerActs ? "YOUR MOVE" : (waitsForGame ? "WAIT..." : "");

        UpdateHighlight();
    }

    private void UpdateHighlight()
    {
        Rect? target = displayedStep?.target?.Invoke();
        bool hasTarget = target.HasValue && target.Value.width > 1f && target.Value.height > 1f;
        frame.gameObject.SetActive(hasTarget);

        // Dock the instruction panel on the opposite vertical half of the 16:9 viewport from the highlighted target.
        Camera uiCam = tutorialCanvas != null && tutorialCanvas.renderMode != RenderMode.ScreenSpaceOverlay ? tutorialCanvas.worldCamera : null;
        float middleY = uiCam != null ? uiCam.pixelRect.center.y : Screen.height * 0.5f;
        bool targetInLowerHalf = hasTarget && target.Value.center.y < middleY;
        SetPanelAtTop(targetInLowerHalf);

        // Discrete two-state blink matching the game's pixel-art aesthetic.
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
        if (font == null) font = Resources.Load<TMP_FontAsset>(DefaultFontPath);

        var canvasGo = new GameObject("TutorialCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        canvasGo.transform.SetParent(transform, false);
        Canvas canvas = canvasGo.GetComponent<Canvas>();
        tutorialCanvas = canvas;
        Camera cam = Camera.main;
        if (cam != null)
        {
            // Use ScreenSpaceCamera so the tutorial UI stays bounded inside ResolutionManager's 16:9 letterboxed viewport.
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = cam;
            canvas.planeDistance = Mathf.Max(cam.nearClipPlane + 0.05f, 0.5f);
        }
        else
        {
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        }
        canvas.sortingOrder = 1500; // Render above gameplay and converted Overlay canvases (+1000).
        CanvasScaler scaler = canvasGo.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 1f; // Match height to align with the camera and other canvases.
        canvasRect = canvasGo.GetComponent<RectTransform>();

        // Highlight frame composed of 4 thick pixel bars surrounding the target rect.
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

        // Instruction panel styled with the game's 9-sliced stone border.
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

        // Bottom-right stone buttons: NEXT / SKIP on the right, EXIT beside them.
        nextButton = CreateButton(panel, "NEXT", OnNextClicked);
        nextButtonLabel = nextButton.GetComponentInChildren<TextMeshProUGUI>();
        PlaceButton(nextButton, offset: 40f, width: 200f);

        skipStepButton = CreateButton(panel, "SKIP", OnSkipStepClicked);
        PlaceButton(skipStepButton, offset: 40f, width: 200f);

        exitButton = CreateButton(panel, "EXIT", ExitTutorial);
        PlaceButton(exitButton, offset: 256f, width: 170f);
    }

    // Configures a runtime 9-sliced stone border sprite so corners stay crisp pixel art without stretching.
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
        // Scale border pixels ~4x to match the texel density of the game's stone UI buttons.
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

    // Creates a stone-framed button with dark pixel text and automatic ButtonFeedback hover/click bounce.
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

    // Anchors a button in the bottom-right corner of the panel at the given horizontal offset from the right edge.
    private static void PlaceButton(Button button, float offset, float width)
    {
        RectTransform rect = (RectTransform)button.transform;
        rect.anchorMin = rect.anchorMax = new Vector2(1f, 0f);
        rect.pivot = new Vector2(1f, 0f);
        rect.sizeDelta = new Vector2(width, 64f);
        rect.anchoredPosition = new Vector2(-offset, 26f);
    }

    // --- SCREEN-SPACE HIGHLIGHT RECT HELPERS ---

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

    private Rect? WeaponsRect() => SlotsRect(shopUI != null ? shopUI.WeaponSlotObjects : null);
    private Rect? ConsumablesRect() => SlotsRect(shopUI != null ? shopUI.ConsumableSlotObjects : null);

    private Rect? WeaponsAndEnemyRect() => Union(WeaponsRect(), EnemyGridRect());
    private Rect? ConsumablesAndEnemyRect() => Union(ConsumablesRect(), EnemyGridRect());

    private Rect? EndTurnRect()
    {
        var parts = new List<Component>();
        foreach (EndTurnButton button in FindObjectsByType<EndTurnButton>(FindObjectsInactive.Exclude))
        {
            if (button.isActiveAndEnabled) parts.Add(button);
        }
        return ScreenRectOf(parts);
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

    // Computes the combined screen-space bounding rectangle enclosing a set of Canvas UI elements and/or 2D world renderers.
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

        // Canvas UI RectTransform.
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

        // World-space 2D object — project its combined Renderer (or Collider2D) bounds into screen space.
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
