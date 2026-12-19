using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;


// Popup po výhre. Celé UI (tlačidlá, panely, farby, font) sa skladá v Unity -
// skript iba zapína/vypína objekty a tlačidlá sa napájajú cez On Click v Inspectore.
public class VictoryRewardUI : MonoBehaviour
{
    // Iné skripty (PauseMenu) sa môžu opýtať, či ESC práve patrí tomuto popupu
    public static bool WantsEscape => active != null && active.HandlesEscape;
    public static bool EscapeConsumedThisFrame => escapeConsumedFrame == Time.frameCount;

    private static VictoryRewardUI active;
    private static int escapeConsumedFrame = -1;

    [Header("References")]
    [Tooltip("Panel popupu (VictoryPopup) - na začiatku vypnutý, zapne sa pri výhre")]
    [SerializeField] private GameObject popup;

    [Tooltip("Text vedľa obrázka peňazí - vypíše sa doň, koľko zlata hráč získal")]
    [SerializeField] private TextMeshProUGUI goldText;

    [Tooltip("Ak nie je priradený, nájde sa automaticky")]
    [SerializeField] private TurnManager turnManager;

    [Header("Odmena po boji (hráč si vyberie jednu)")]
    [Tooltip("Koľko Max HP políčok pridá odmena Max HP")]
    [SerializeField] private int maxHpCellsReward = 3;

    [Tooltip("Tlačidlo Max HP (On Click -> OnClickMaxHp)")]
    [SerializeField] private GameObject maxHpButton;

    [Tooltip("Tlačidlo Element cell (On Click -> OnClickElementMenu)")]
    [SerializeField] private GameObject elementButton;

    [Tooltip("Tlačidlo Weapon upgrade (On Click -> OnClickWeapon)")]
    [SerializeField] private GameObject weaponButton;

    [Tooltip("Panel s tlačidlami Lava / Ice / Nature / Rock (On Click -> OnClickLava, OnClickIce, ...)")]
    [SerializeField] private GameObject elementChoicesPanel;

    [Tooltip("Rodič odmien (VictoryRewards) - skryje sa celý aj s textom, keď si hráč odmenu vyberie a použije")]
    [SerializeField] private GameObject rewardsGroup;

    private Canvas canvas;
    private bool rewardClaimed;
    private bool isTargeting;     // Hráč práve umiestňuje odmenu na grid (popup je skrytý)
    private int maxHpCellsLeft;   // Zvyšné Max HP políčka (ak hráč zruší umiestňovanie v polovici)
    private int rewardPicksLeft;  // Koľko odmien si hráč ešte môže vybrať (Medium room = 2, vždy zo všetkých)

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


    // rewardPicks = koľkokrát si hráč vyberie odmenu (pri každom výbere sú na výber všetky odmeny)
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
            // ESC zruší umiestňovanie (pravý klik ho ruší priamo v RewardTargetingController)
            if (escPressed && targeting != null && targeting.IsTargeting)
            {
                escapeConsumedFrame = Time.frameCount;
                targeting.CancelTargeting();
            }

            // Umiestňovanie bolo zrušené - vrátime popup s výberom odmien
            if (targeting == null || !targeting.IsTargeting)
            {
                isTargeting = false;
                SetPopupVisible(true);
                if (maxHpCellsLeft < maxHpCellsReward) ShowMaxHpOnly(); // Časť Max HP už je pridaná - ostáva iba dokončiť ju
                else ShowRewardChoices();
            }
            return;
        }

        // ESC vo výbere živlu = späť na hlavné odmeny
        if (escPressed && InElementChoices)
        {
            escapeConsumedFrame = Time.frameCount;
            ShowRewardChoices();
        }
    }

    // --- STAVY POPUPU (iba zapína/vypína objekty zo scény) ---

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

    // --- ON CLICK (napojiť v Inspectore) ---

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

    // Napojiť na On Click tlačidla "Continue" - vráti hráča na mapu
    public void OnClickContinue()
    {
        if (isTargeting) return;
        if (RewardTargetingController.Instance != null) RewardTargetingController.Instance.CancelTargeting();
        if (ResolveTurnManager()) turnManager.ContinueAfterVictory();
    }

    // --- ODMENY ---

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
            // Ďalšie políčko - targeting pokračuje, popup ostáva skrytý
            RewardTargetingController.Instance.StartAddMaxHpTargeting(OnMaxHpCellPlaced);
            return;
        }
        FinishReward();
    }

    // Skryje popup, aby hráč videl svoj grid a zbrane
    private void BeginTargeting()
    {
        isTargeting = true;
        SetPopupVisible(false);
    }

    private void FinishReward()
    {
        isTargeting = false;
        rewardPicksLeft--;

        // Ďalší výber (Medium room) - znova sú na výber všetky odmeny, aj tá istá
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
