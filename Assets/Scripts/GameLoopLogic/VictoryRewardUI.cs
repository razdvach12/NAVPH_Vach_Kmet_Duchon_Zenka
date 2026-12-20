using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;


// Post-victory reward popup allowing the player to view earned gold, pick one or more grid/weapon upgrades,
// and return to the map. Driven by toggling pre-authored scene panels and Inspector OnClick callbacks.
public class VictoryRewardUI : MonoBehaviour
{
    // Allows PauseMenu to query whether ESC is currently owned by this reward popup.
    public static bool WantsEscape => active != null && active.HandlesEscape;
    public static bool EscapeConsumedThisFrame => escapeConsumedFrame == Time.frameCount;

    private static VictoryRewardUI active;
    private static int escapeConsumedFrame = -1;

    [Header("References")]
    [Tooltip("Popup panel (VictoryPopup) - inactive at start, turned on on victory.")]
    [SerializeField] private GameObject popup;

    [Tooltip("Text next to the money image - shows how much gold the player earned.")]
    [SerializeField] private TextMeshProUGUI goldText;

    [Tooltip("Found automatically if not assigned.")]
    [SerializeField] private TurnManager turnManager;

    [Header("Reward after combat (the player picks one)")]
    [Tooltip("How many Max HP cells the Max HP reward adds.")]
    [SerializeField] private int maxHpCellsReward = 3;

    [Tooltip("Max HP button (On Click -> OnClickMaxHp).")]
    [SerializeField] private GameObject maxHpButton;

    [Tooltip("Element cell button (On Click -> OnClickElementMenu).")]
    [SerializeField] private GameObject elementButton;

    [Tooltip("Weapon upgrade button (On Click -> OnClickWeapon).")]
    [SerializeField] private GameObject weaponButton;

    [Tooltip("Panel with the Lava / Ice / Nature / Rock buttons (On Click -> OnClickLava, OnClickIce, ...).")]
    [SerializeField] private GameObject elementChoicesPanel;

    [Tooltip("Parent of the rewards (VictoryRewards) - hidden completely, text included, once the player picks and uses a reward.")]
    [SerializeField] private GameObject rewardsGroup;

    private Canvas canvas;
    private bool rewardClaimed;
    private bool isTargeting;     // True while the popup is hidden so the player can place a reward on the grid.
    private int maxHpCellsLeft;   // Remaining Max HP cells to place if multi-cell placement is cancelled mid-way.
    private int rewardPicksLeft;  // Remaining reward selections (e.g., Medium rooms grant 2 picks from the full menu).

    private bool InElementChoices => elementChoicesPanel != null && elementChoicesPanel.activeSelf;
    private bool HandlesEscape => !rewardClaimed && (isTargeting || InElementChoices);

    private void Awake()
    {
        if (turnManager == null) turnManager = FindAnyObjectByType<TurnManager>();
        if (popup != null) popup.SetActive(false);
        canvas = GetComponent<Canvas>();
    }

    private void OnDestroy()
    {
        if (active == this) active = null;
    }


    // Opens the victory popup displaying goldReward and granting rewardPicks upgrade selections.
    public void Show(int goldReward, int rewardPicks = 1)
    {
        gameObject.SetActive(true);
        active = this;

        if (goldText != null) goldText.text = $"+{goldReward}";
        if (popup != null) popup.SetActive(true);

        rewardClaimed = false;
        isTargeting = false;
        maxHpCellsLeft = maxHpCellsReward;
        rewardPicksLeft = Mathf.Max(1, rewardPicks);
        if (rewardsGroup != null) rewardsGroup.SetActive(true);
        RewardTargetingController.EnsureInstance();
        ShowRewardChoices();
    }

    private void Update()
    {
        if (rewardClaimed || PauseMenu.IsPaused) return;

        bool escPressed = Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame;
        RewardTargetingController targeting = RewardTargetingController.Instance;

        if (isTargeting)
        {
            // ESC cancels placement (right-click cancellation is handled directly inside RewardTargetingController).
            if (escPressed && targeting != null && targeting.IsTargeting)
            {
                escapeConsumedFrame = Time.frameCount;
                targeting.CancelTargeting();
            }

            // Placement was cancelled - restore the reward selection popup.
            if (targeting == null || !targeting.IsTargeting)
            {
                isTargeting = false;
                SetPopupVisible(true);
                if (maxHpCellsLeft < maxHpCellsReward) ShowMaxHpOnly(); // Some Max HP cells were already placed; only allow finishing them.
                else ShowRewardChoices();
            }
            return;
        }

        // ESC inside the element submenu returns to the top-level reward choices.
        if (escPressed && InElementChoices)
        {
            escapeConsumedFrame = Time.frameCount;
            ShowRewardChoices();
        }
    }

    // --- POPUP VIEW STATES (toggles scene objects only) ---

    private void ShowRewardChoices()
    {
        SetButtons(maxHp: true, element: true, weapon: true, elementChoices: false);
    }

    private void ShowElementChoices()
    {
        SetButtons(maxHp: false, element: false, weapon: false, elementChoices: true);
    }

    private void ShowMaxHpOnly()
    {
        SetButtons(maxHp: true, element: false, weapon: false, elementChoices: false);
    }

    private void HideAllChoices()
    {
        SetButtons(maxHp: false, element: false, weapon: false, elementChoices: false);
    }

    private void SetButtons(bool maxHp, bool element, bool weapon, bool elementChoices)
    {
        if (maxHpButton != null) maxHpButton.SetActive(maxHp);
        if (elementButton != null) elementButton.SetActive(element);
        if (weaponButton != null) weaponButton.SetActive(weapon);
        if (elementChoicesPanel != null) elementChoicesPanel.SetActive(elementChoices);
    }

    // --- ON CLICK CALLBACKS (wired in the Inspector) ---

    public void OnClickMaxHp()
    {
        if (!CanChoose()) return;
        BeginTargeting();
        RewardTargetingController.Instance.StartAddMaxHpTargeting(OnMaxHpCellPlaced);
    }

    public void OnClickElementMenu()
    {
        if (!CanChoose()) return;
        ShowElementChoices();
    }

    public void OnClickWeapon()
    {
        if (!CanChoose()) return;
        BeginTargeting();
        RewardTargetingController.Instance.StartAddWeaponCellTargeting(FinishReward);
    }

    public void OnClickLava() => StartElementReward(BlockElement.Lava);
    public void OnClickIce() => StartElementReward(BlockElement.Ice);
    public void OnClickNature() => StartElementReward(BlockElement.Nature);
    public void OnClickRock() => StartElementReward(BlockElement.Rock);

    // Inspector callback for the Continue button; returns the player to the map (or FinalScene after a boss).
    public void OnClickContinue()
    {
        if (isTargeting) return;
        if (RewardTargetingController.Instance != null) RewardTargetingController.Instance.CancelTargeting();
        if (ResolveTurnManager()) turnManager.ContinueAfterVictory();
    }

    // --- REWARD PLACEMENT FLOW ---

    private bool CanChoose() => !rewardClaimed && !isTargeting;

    private void StartElementReward(BlockElement element)
    {
        if (!CanChoose()) return;
        BeginTargeting();
        RewardTargetingController.Instance.StartChangeElementTargeting(element, FinishReward);
    }

    private void OnMaxHpCellPlaced()
    {
        maxHpCellsLeft--;
        if (maxHpCellsLeft > 0)
        {
            // Continue targeting for the next Max HP cell while keeping the popup hidden.
            RewardTargetingController.Instance.StartAddMaxHpTargeting(OnMaxHpCellPlaced);
            return;
        }
        FinishReward();
    }

    // Hides the popup canvas so the player can interact unobstructed with their grid and weapons.
    private void BeginTargeting()
    {
        isTargeting = true;
        SetPopupVisible(false);
    }

    private void FinishReward()
    {
        isTargeting = false;
        rewardPicksLeft--;

        // If additional picks remain (e.g., Medium room), re-open the full reward choice menu.
        if (rewardPicksLeft > 0)
        {
            maxHpCellsLeft = maxHpCellsReward;
            SetPopupVisible(true);
            ShowRewardChoices();
            return;
        }

        rewardClaimed = true;
        HideAllChoices();
        if (rewardsGroup != null) rewardsGroup.SetActive(false);
        SetPopupVisible(true);
    }

    private void SetPopupVisible(bool visible)
    {
        if (canvas != null) canvas.enabled = visible;
        else if (popup != null) popup.SetActive(visible);
    }

    private bool ResolveTurnManager()
    {
        if (turnManager == null) turnManager = FindAnyObjectByType<TurnManager>();
        return turnManager != null;
    }
}
