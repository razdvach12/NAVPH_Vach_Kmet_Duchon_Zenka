using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using TMPro;

public class ShopSlotUI : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
{
    public Image iconImage;
    public TextMeshProUGUI nameText;
    public TextMeshProUGUI priceText;
    public Button buyButton;

    [Tooltip("Ďalšie tlačidlá, ktoré robia to isté ako buyButton (napr. viditeľný BUY button). Ak je prázdne, automaticky sa nájde child 'BuyButton2'.")]
    public Button[] extraBuyButtons;

    [Tooltip("Ak je zapnuté (alebo ak chýba priceText, napr. v ChestScene), predmet je zadarmo")]
    public bool isFreeReward = false;

    [Header("Náhľad gridu pri hoveri (zbrane a tvarové consumables)")]
    [Tooltip("Maximálna lokálna mierka náhľadového gridu v Canvase (väčšie gridy sa zmenšia do plochy ikonky)")]
    public float previewMaxLocalScale = 95f;
    [Tooltip("Akú časť plochy ikonky môže náhľadový grid zabrať")]
    [Range(0.5f, 1.2f)] public float previewFillRatio = 0.92f;
    [Tooltip("O koľko zvýšiť Sorting Order náhľadového gridu, aby bol vždy nad kartou predmetu")]
    public int previewSortingOrderBoost = 10;

    [HideInInspector]
    public ItemData assignedItem;

    // Predmety s priceIncreasePerPurchase > 0 po kúpe v obchode nezmiznú, ale zdražejú (platí iba počas tejto návštevy obchodu)
    private int priceIncrease;

    // Zvuk kúpy - pôvodne sa púšťal pri každom kliknutí (OnClick -> AudioSource.Play v Inspectore).
    // Teraz sa toto volanie vypne a zvuk zahrá len pri úspešnej kúpe.
    private readonly System.Collections.Generic.List<AudioSource> purchaseSounds = new System.Collections.Generic.List<AudioSource>();

    // Náhľad tvaru (gridu) namiesto ikonky pri hoveri - pre Health Potion sa vylosuje 1 pevný tvar pri zobrazení v shope
    private GridPreset previewShape;
    private bool previewUseWeaponVisual = true;
    private GridManager previewGrid;
    private GridPreset activeTrimmedCopy;
    private bool isHovered;
    private bool iconHiddenForPreview;
    private Color iconOriginalColor = Color.white;
    private float iconOriginalAlphaThreshold;
    private static GridManager cachedTemplateGrid;

    // Aktuálna cena vrátane zdraženia a zliav z relikvií (asset sa nemení)
    public int CurrentPrice
    {
        get
        {
            if (assignedItem == null) return 0;
            int basePrice = assignedItem.price + priceIncrease;
            if (isFreeReward || assignedItem.price <= 0) return 0;
            return PlayerStats.Instance != null
                ? PlayerStats.Instance.GetDiscountedPrice(basePrice, assignedItem.itemType)
                : basePrice;
        }
    }

    private void OnEnable()
    {
        if (PlayerStats.Instance != null)
            PlayerStats.Instance.OnRelicsChanged += UpdatePriceText;
        UpdatePriceText();
    }

    private void OnDisable()
    {
        if (PlayerStats.Instance != null)
            PlayerStats.Instance.OnRelicsChanged -= UpdatePriceText;

        isHovered = false;
        HideGridPreview();

        // Kúpený predmet / prepnutie sekcie slot vypne - bublina s popisom by inak ostala visieť
        ItemDescriptionBubble.Hide(this);
    }

    private void OnDestroy()
    {
        DiscardTrimmedCopy();
    }

    private bool IsRepeatable => assignedItem != null && assignedItem.priceIncreasePerPurchase > 0;

    // Po kúpe: opakovateľný predmet zdražie a ostane, ostatné zmiznú. Vráti true, ak predmet ostal v slote.
    private bool TryKeepAfterPurchase(bool free)
    {
        if (free || !IsRepeatable) return false;

        priceIncrease += assignedItem.priceIncreasePerPurchase;
        UpdatePriceText();
        return true;
    }

    // --- BUBLINA S POPISOM (ShopScene) ---
    // Hover nad ktoroukoľvek časťou predmetu (ikona, názov, tlačidlo...) ukáže bublinu obchodníka.
    // Prepnutie ikonky na grid rieši iba IconHoverRelay priamo na iconImage (nie BUY tlačidlo).

    private void Awake() => ItemDescriptionBubble.Hide();

    public void OnPointerEnter(PointerEventData eventData) => ItemDescriptionBubble.Show(this);
    public void OnPointerExit(PointerEventData eventData) => ItemDescriptionBubble.Hide(this);

    private void OnIconPointerEnter()
    {
        isHovered = true;
        ShowGridPreview();
    }

    private void OnIconPointerExit()
    {
        isHovered = false;
        HideGridPreview();
    }

    private void HookIconHover()
    {
        if (iconImage == null) return;
        if (previewShape != null) iconImage.raycastTarget = true;

        IconHoverRelay relay = iconImage.GetComponent<IconHoverRelay>();
        if (relay == null) relay = iconImage.gameObject.AddComponent<IconHoverRelay>();
        relay.owner = this;
    }

    private class IconHoverRelay : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        public ShopSlotUI owner;

        public void OnPointerEnter(PointerEventData eventData)
        {
            if (owner != null) owner.OnIconPointerEnter();
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            if (owner != null) owner.OnIconPointerExit();
        }
    }

    public void SetItem(ItemData newItem)
    {
        HideGridPreview();
        assignedItem = newItem;
        priceIncrease = 0;

        ResolveChildReferencesIfNeeded();
        RebuildPreviewShapes();

        if (assignedItem != null)
        {
            gameObject.SetActive(true);

            if (iconImage != null)
            {
                iconImage.gameObject.SetActive(true);
                iconImage.sprite = assignedItem.icon;
                iconImage.preserveAspect = true;
                if (isFreeReward) iconImage.raycastTarget = true;
                HookIconHover();
            }
            if (nameText != null) nameText.text = assignedItem.itemName;
            UpdatePriceText();

            // V truhlici (isFreeReward) dvojklik na kartu/ikonu zobrazí popis v hráčovej bubline.
            // V obchode majú popis na hover u obchodníka, hráčova bublina tam slúži len pre vlastný inventár.
            UpdatePlayerInfoTrigger(isFreeReward);
            
            HookBuyButton(buyButton);

            if (extraBuyButtons != null)
            {
                foreach (Button extra in extraBuyButtons)
                {
                    HookBuyButton(extra);
                }
            }

            if (isHovered && previewShape != null)
            {
                ShowGridPreview();
            }
        } 
        else
        {
            isHovered = false;
            UpdatePlayerInfoTrigger(false);
            gameObject.SetActive(false);
        }
    }

    private void RebuildPreviewShapes()
    {
        previewShape = null;
        previewUseWeaponVisual = true;
        if (assignedItem == null) return;

        if (assignedItem.weaponGridPreset != null)
        {
            previewShape = assignedItem.weaponGridPreset;
            previewUseWeaponVisual = true;
        }
        else if (assignedItem is ConsumableData consumable && consumable.consumableShapes != null && consumable.consumableShapes.Length > 0)
        {
            // Vyberieme 1 pevný tvar pre tento slot v shope (napr. Health Potion si drží 1 konkrétny grid)
            var validShapes = new System.Collections.Generic.List<GridPreset>();
            foreach (GridPreset shape in consumable.consumableShapes)
            {
                if (shape != null) validShapes.Add(shape);
            }

            if (validShapes.Count > 0)
            {
                previewShape = validShapes[Random.Range(0, validShapes.Count)];
                // Health Potion zobrazuje červené Basic HP štvorčeky, Bomba zbraňové štvorčeky
                previewUseWeaponVisual = consumable.consumableEffect != ConsumableEffect.HealPlayer;
            }
        }
    }

    private static bool CanModifyAlphaHitTest(Image img)
    {
        return img != null && img.sprite != null && img.sprite.texture != null && img.sprite.texture.isReadable;
    }

    private void ShowGridPreview()
    {
        if (iconImage == null || previewShape == null || !gameObject.activeInHierarchy) return;

        GridManager template = FindTemplateGridManager();
        if (template == null) return;

        Transform previewParent = iconImage.transform.parent != null ? iconImage.transform.parent : transform;
        if (previewGrid == null)
        {
            GameObject gridObj = new GameObject("WeaponGrid");
            gridObj.transform.SetParent(previewParent, false);
            gridObj.transform.localRotation = Quaternion.identity;

            previewGrid = gridObj.AddComponent<GridManager>();
            previewGrid.isPlayerGrid = true;
            previewGrid.CopyPrefabsFrom(template);
            previewGrid.SetShowMaxHpOutline(false);
        }
        else if (previewGrid.transform.parent != previewParent)
        {
            previewGrid.transform.SetParent(previewParent, false);
        }

        previewGrid.gameObject.SetActive(true);
        RenderCurrentPreviewShape();

        if (!iconHiddenForPreview)
        {
            iconOriginalColor = iconImage.color;
            // Ikonku skryjeme cez alfa = 0 (nie enabled = false), aby naďalej stabilne prijímala hover bez blikania
            iconImage.color = new Color(iconOriginalColor.r, iconOriginalColor.g, iconOriginalColor.b, 0f);
            iconHiddenForPreview = true;

            // alphaHitTestMinimumThreshold sa smie meniť len pri textúrach s isReadable = true (inak Unity hodí výnimku)
            iconOriginalAlphaThreshold = 0f;
            if (CanModifyAlphaHitTest(iconImage) && iconImage.alphaHitTestMinimumThreshold > 0f)
            {
                iconOriginalAlphaThreshold = iconImage.alphaHitTestMinimumThreshold;
                iconImage.alphaHitTestMinimumThreshold = 0f;
            }
        }
    }

    private void RenderCurrentPreviewShape()
    {
        if (previewGrid == null || iconImage == null || previewShape == null) return;

        DiscardTrimmedCopy();
        activeTrimmedCopy = previewShape.CreateTrimmedCopy();

        previewGrid.SetForceWeaponVisual(previewUseWeaponVisual);
        previewGrid.GenerateSingleGrid(activeTrimmedCopy);
        // Zabráni duplicitnému vygenerovaniu v GridManager.Start() na ďalšom frame
        previewGrid.SetSinglePreset(null);

        foreach (Collider2D col in previewGrid.GetComponentsInChildren<Collider2D>(true))
        {
            col.enabled = false;
        }

        if (previewSortingOrderBoost != 0)
        {
            foreach (SpriteRenderer sr in previewGrid.GetComponentsInChildren<SpriteRenderer>(true))
            {
                sr.sortingOrder += previewSortingOrderBoost;
            }
        }

        // Umiestnenie a rovnomerné škálovanie v lokálnych súradniciach Canvasu (rovnako ako v ChoosingCharacterScene)
        RectTransform iconRect = iconImage.rectTransform;
        Transform previewParent = previewGrid.transform.parent;

        Vector3 centerLocal = previewParent != null
            ? previewParent.InverseTransformPoint(iconRect.TransformPoint(iconRect.rect.center))
            : iconRect.localPosition;

        Vector2 iconSize = new Vector2(
            Mathf.Abs(iconRect.rect.width * iconRect.localScale.x),
            Mathf.Abs(iconRect.rect.height * iconRect.localScale.y)
        );
        if (iconSize.x <= 1f || iconSize.y <= 1f)
        {
            iconSize = new Vector2(
                Mathf.Abs(iconRect.sizeDelta.x * iconRect.localScale.x),
                Mathf.Abs(iconRect.sizeDelta.y * iconRect.localScale.y)
            );
        }

        int cols = Mathf.Max(1, previewGrid.TotalWidth);
        int rows = Mathf.Max(1, previewGrid.TotalHeight);
        float spacing = previewGrid.Spacing > 0.001f ? previewGrid.Spacing : 0.65f;
        float fitX = iconSize.x > 0.01f ? (iconSize.x * previewFillRatio) / (cols * spacing) : previewMaxLocalScale;
        float fitY = iconSize.y > 0.01f ? (iconSize.y * previewFillRatio) / (rows * spacing) : previewMaxLocalScale;
        float scale = Mathf.Min(previewMaxLocalScale, fitX, fitY);

        previewGrid.transform.localPosition = new Vector3(centerLocal.x, centerLocal.y, 0f);
        previewGrid.transform.localRotation = Quaternion.identity;
        previewGrid.transform.localScale = new Vector3(scale, scale, scale);
    }

    private void HideGridPreview()
    {
        if (previewGrid != null && previewGrid.gameObject.activeSelf)
        {
            previewGrid.gameObject.SetActive(false);
        }

        DiscardTrimmedCopy();

        if (iconHiddenForPreview && iconImage != null)
        {
            iconImage.color = iconOriginalColor;
            if (iconOriginalAlphaThreshold > 0f && CanModifyAlphaHitTest(iconImage))
            {
                iconImage.alphaHitTestMinimumThreshold = iconOriginalAlphaThreshold;
            }
        }
        iconOriginalAlphaThreshold = 0f;
        iconHiddenForPreview = false;
    }

    private void DiscardTrimmedCopy()
    {
        if (activeTrimmedCopy != null)
        {
            Destroy(activeTrimmedCopy);
            activeTrimmedCopy = null;
        }
    }

    private static GridManager FindTemplateGridManager()
    {
        if (cachedTemplateGrid != null && cachedTemplateGrid.GridSlotPrefab != null)
        {
            return cachedTemplateGrid;
        }

        GridManager[] all = FindObjectsByType<GridManager>(FindObjectsInactive.Include);
        foreach (GridManager gm in all)
        {
            if (gm != null && gm.isPlayerGrid && gm.gameObject.name != "WeaponGrid" && gm.GridSlotPrefab != null)
            {
                cachedTemplateGrid = gm;
                return cachedTemplateGrid;
            }
        }
        return null;
    }

    private void UpdatePlayerInfoTrigger(bool enable)
    {
        DoubleClickInfoTrigger trigger = GetComponent<DoubleClickInfoTrigger>();
        if (enable && assignedItem != null)
        {
            if (trigger == null) trigger = gameObject.AddComponent<DoubleClickInfoTrigger>();
            trigger.enabled = true;
            trigger.ignoreClicksOnButtons = true;
            trigger.SetItem(assignedItem);
        }
        else if (trigger != null)
        {
            trigger.Clear();
            trigger.enabled = false;
        }
    }

    // Napojí tlačidlo na kúpu predmetu. RemoveAllListeners maže iba listenery pridané z kódu,
    // takže zvuk kliknutia nastavený v Inspectore (OnClick -> AudioSource.Play) ostane zachovaný.
    private void HookBuyButton(Button btn)
    {
        if (btn == null) return;

        btn.interactable = true;
        btn.gameObject.SetActive(true);
        btn.onClick.RemoveAllListeners();
        btn.onClick.AddListener(TryBuyItem);

        // Zvuk kliknutia z Inspectora (AudioSource.Play) vypneme a zapamätáme si ho pre úspešnú kúpu
        for (int i = 0; i < btn.onClick.GetPersistentEventCount(); i++)
        {
            if (btn.onClick.GetPersistentMethodName(i) != "Play") continue;
            if (btn.onClick.GetPersistentTarget(i) is AudioSource source)
            {
                btn.onClick.SetPersistentListenerState(i, UnityEngine.Events.UnityEventCallState.Off);
                if (!purchaseSounds.Contains(source)) purchaseSounds.Add(source);
            }
        }

        // Odmena zadarmo (truhlica) sa berie, nekupuje
        if (isFreeReward)
        {
            TMP_Text label = btn.GetComponentInChildren<TMP_Text>(true);
            if (label != null) label.text = "COLLECT";
        }
    }

    public void ResolveChildReferencesIfNeeded()
    {
        if (extraBuyButtons == null || extraBuyButtons.Length == 0)
        {
            // BuyButton2 je BasicButton prefab: klik zachytí vnútorný child "Button" (má Image), preto
            // berieme všetky Buttony v jeho hierarchii (koreňový Button bez grafiky klik nikdy nedostane, takže nekúpi 2x)
            Transform btn2Tr = transform.Find("BuyButton2");
            if (btn2Tr != null) extraBuyButtons = btn2Tr.GetComponentsInChildren<Button>(true);
        }

        if (iconImage == null)
        {
            Transform iconTr = transform.Find("ItemIcon") ?? transform.Find("IconImage");
            if (iconTr != null) iconImage = iconTr.GetComponent<Image>();
        }

        if (nameText == null)
        {
            Transform nameTr = transform.Find("ItemName") ?? transform.Find("NameText");
            if (nameTr != null) nameText = nameTr.GetComponent<TextMeshProUGUI>();
        }

        if (buyButton == null)
        {
            Transform btnTr = transform.Find("BuyButton") ?? transform.Find("ChooseButton");
            if (btnTr != null) buyButton = btnTr.GetComponent<Button>();
            if (buyButton == null) buyButton = GetComponentInChildren<Button>(true);
        }
    }

    private void UpdatePriceText()
    {
        if (priceText == null || assignedItem == null) return;

        if (isFreeReward || assignedItem.price <= 0)
            priceText.text = "";
        else
            priceText.text = $"{CurrentPrice}";
    }

    // Zvuk úspešnej kúpy / prevzatia odmeny
    private void PlayPurchaseSound()
    {
        foreach (AudioSource source in purchaseSounds)
        {
            if (source == null || source.clip == null) continue;

            // Kúpený predmet sa hneď skryje (SetItem(null)) a s ním by sa zvuk prerušil -
            // preto ho zahráme cez dočasný samostatný AudioSource s rovnakými nastaveniami
            GameObject go = new GameObject("PurchaseSound");
            AudioSource a = go.AddComponent<AudioSource>();
            a.clip = source.clip;
            a.volume = source.volume;
            a.pitch = source.pitch;
            a.outputAudioMixerGroup = source.outputAudioMixerGroup;
            a.spatialBlend = 0f;
            a.Play();
            Destroy(go, source.clip.length / Mathf.Max(0.01f, Mathf.Abs(source.pitch)) + 0.1f);
            return; // stačí jeden (BUY tlačidlá v slote majú ten istý zvuk)
        }
    }

    // Málo peňazí - obchodník sa vysmeje
    private void OnNotEnoughMoney(PlayerStats stats)
    {
        int missing = Mathf.Max(1, CurrentPrice - (stats != null ? stats.money : 0));
        MerchantTaunt.Taunt(this, missing);
    }

    public void TryBuyItem()
    {
        if (assignedItem == null) return;

        PlayerStats stats = PlayerStats.EnsureInstance();
        bool free = isFreeReward || priceText == null || assignedItem.price <= 0;

        // --- ŠPECIÁLNA LOGIKA PRE UPGRADY GRIDU (ADD MAX HP / CHANGE ELEMENT) ---
        if (assignedItem.itemType == ItemType.Upgrade)
        {
            if (!free && stats.money < CurrentPrice)
            {
                Debug.Log("Nemáš dosť goldov na tento upgrade!");
                OnNotEnoughMoney(stats);
                return;
            }

            // Stamina upgrade sa aplikuje hneď, bez výberu políčka
            if (assignedItem.upgradeEffect == UpgradeEffect.MaxStamina)
            {
                if (RewardTargetingController.Instance != null && RewardTargetingController.Instance.IsTargeting)
                {
                    RewardTargetingController.Instance.CancelTargeting();
                }
                stats.AddMaxStamina(assignedItem.GetMaxStaminaUpgradeAmount());
                CompleteUpgradePurchase();
                return;
            }

            RewardTargetingController targeting = RewardTargetingController.EnsureInstance();
            BlockElement targetElement = ConvertElementType(assignedItem.elementType);

            if (assignedItem.upgradeEffect == UpgradeEffect.WeaponSize)
            {
                // Bonus Weapon size: hráč vyberie zbraň a miesto pre nové políčko
                targeting.StartAddWeaponCellTargeting(CompleteUpgradePurchase);
            }
            else if (targetElement == BlockElement.None)
            {
                // Reward Type A: Add Max HP Cell (červený Basic štvorček)
                targeting.StartAddMaxHpTargeting(CompleteUpgradePurchase);
            }
            else
            {
                // Reward Type B: Change Cell Element (Lava, Ice, Nature, Rock)
                targeting.StartChangeElementTargeting(targetElement, CompleteUpgradePurchase);
            }
            return;
        }

        // Ak sme mali rozkliknutý targeting z iného slotu, zrušíme ho
        if (RewardTargetingController.Instance != null && RewardTargetingController.Instance.IsTargeting)
        {
            RewardTargetingController.Instance.CancelTargeting();
        }

        if (stats != null)
        {
            // --- KONTROLA LIMITOV (Zbrane, Potiony - max 4; Relikvie - každá len raz) ---
            if (assignedItem.itemType == ItemType.Weapon && stats.unlockedWeapons.Count >= 4)
            {
                Debug.Log("Máš plný arzenál! Nemôžeš niesť viac ako 4 zbrane.");
                return; 
            }

            if (assignedItem.itemType == ItemType.Consumable && stats.consumables.Count >= 4)
            {
                Debug.Log("Máš plný inventár potionov! Nemôžeš niesť viac ako 4 potiony.");
                return;
            }

            // Relikvie: bez limitu počtu, ale každý druh len raz
            if (assignedItem.itemType == ItemType.Relic && stats.HasRelicItem(assignedItem))
            {
                Debug.Log($"Relikviu {assignedItem.itemName} už máš! Každú relikviu môžeš mať len raz.");
                return;
            }
            // ------------------------------------------------

            int paidPrice = CurrentPrice;
            if (free || stats.TrySpendMoney(paidPrice))
            {
                Debug.Log(free
                    ? $"Vyberám odmenu: {assignedItem.itemName}."
                    : $"Kupujem {assignedItem.itemName} za {paidPrice} goldov.");

                ItemData itemToAdd = CreatePurchasedItemWithLockedShape(assignedItem);
                stats.AddPurchasedItem(itemToAdd);
                PlayPurchaseSound();

                // Opakovateľný predmet ostane v obchode a zdražie
                // (zbraň nie - tú už hráč má, takže v obchode viac nemá byť)
                if (assignedItem.itemType != ItemType.Weapon && TryKeepAfterPurchase(free)) return;

                SetItem(null);

                if (ShopManager.Instance != null)
                {
                    ShopManager.Instance.CheckIfSectionsAreEmpty();
                }

                if (ChestRewardManager.Instance != null)
                {
                    ChestRewardManager.Instance.OnRewardClaimed(this);
                }
            }
            else
            {
                Debug.Log("Nemáš dosť goldov na tento predmet!");
                OnNotEnoughMoney(stats);
            }
        }
    }

    private void CompleteUpgradePurchase()
    {
        if (assignedItem == null) return;

        PlayerStats stats = PlayerStats.EnsureInstance();
        bool free = isFreeReward || priceText == null || assignedItem.price <= 0;

        if (!free)
        {
            if (!stats.TrySpendMoney(CurrentPrice))
            {
                Debug.Log("Nemáš dosť goldov na tento upgrade!");
                OnNotEnoughMoney(stats);
                return;
            }
        }

        Debug.Log($"Aplikovaný upgrade: {assignedItem.itemName}");
        PlayPurchaseSound();

        // Opakovateľný predmet v obchode ostane a zdražie (v truhle odmena zmizne ako doteraz)
        if (TryKeepAfterPurchase(free)) return;

        SetItem(null);

        if (ShopManager.Instance != null)
        {
            ShopManager.Instance.CheckIfSectionsAreEmpty();
        }

        if (ChestRewardManager.Instance != null)
        {
            ChestRewardManager.Instance.OnRewardClaimed(this);
        }
    }

    // Ak si hráč kúpi consumable s viacerými tvarmi (napr. Health Potion), dostane presne ten 1 tvar, ktorý videl v shope
    private ItemData CreatePurchasedItemWithLockedShape(ItemData item)
    {
        if (item is ConsumableData consumable && previewShape != null
            && consumable.consumableShapes != null && consumable.consumableShapes.Length > 1)
        {
            ConsumableData copy = Instantiate(consumable);
            copy.name = consumable.name;
            copy.consumableShapes = new[] { previewShape };
            copy.sourceAsset = consumable.sourceAsset != null ? consumable.sourceAsset : consumable;
            return copy;
        }
        return item;
    }

    public static BlockElement ConvertElementType(ElementType elementType)
    {
        switch (elementType)
        {
            case ElementType.Lava: return BlockElement.Lava;
            case ElementType.Ice: return BlockElement.Ice;
            case ElementType.Nature: return BlockElement.Nature;
            case ElementType.Rock: return BlockElement.Rock;
            default: return BlockElement.None;
        }
    }
}