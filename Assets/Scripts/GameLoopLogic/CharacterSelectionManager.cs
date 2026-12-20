using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.InputSystem;
using UnityEngine.UI;

public class CharacterSelectionManager : MonoBehaviour
{
    [Header("Aktuálne zvolená postava v menu")]
    public CharacterData selectedCharacter;

    [Header("Mapa")]
    [Tooltip("Z tohto presetu sa po stlačení Start vygeneruje mapa pre celú hru")]
    public MapPreset mapPreset;

    [Header("Predvolená postava (zvolená hneď po vstupe do scény)")]
    [Tooltip("Tlačidlo postavy, ktorého OnClick sa zavolá v Start (napr. IceCharacker). Prázdne = hľadá sa tlačidlo s menom začínajúcim na 'Ice'.")]
    public Button defaultCharacterButton;
    [Tooltip("Postava, ktorá sa zvolí, ak sa tlačidlo nenájde (IceCharacter).")]
    public CharacterData defaultCharacter;

    [Header("Štvorce zbraní (WeaponBackground1 / WeaponBackground2)")]
    [Tooltip("Štvorce, do ktorých sa vycentrujú ikony zbraní. Prázdne = nájdu sa automaticky podľa mena 'WeaponBackground'.")]
    [SerializeField] private List<RectTransform> weaponBoxes = new List<RectTransform>();
    [Tooltip("Akú časť štvorca môže zabrať ikona zbrane (väčšia ikona sa zmenší)")]
    [Range(0.3f, 1f)] [SerializeField] private float iconFillRatio = 0.8f;
    [Tooltip("Zapnuté = aj malé ikony sa zväčšia na iconFillRatio (všetky zbrane budú rovnako veľké)")]
    [SerializeField] private bool enlargeSmallIcons = false;
    [Tooltip("Akú časť štvorca môže zabrať grid zbrane pri hoveri")]
    [Range(0.3f, 1f)] [SerializeField] private float gridFillRatio = 0.8f;

    [Header("Cena zbrane v stamine (naľavo od štvorca)")]
    [Tooltip("Prefab políčka staminy (GridSlot)")]
    [SerializeField] private GameObject staminaGridSlotPrefab;
    [Tooltip("Prefab výplne staminy (SlotStamina)")]
    [SerializeField] private GameObject slotStaminaPrefab;
    [Tooltip("Veľkosť jedného políčka staminy voči výške štvorca")]
    [Range(0.05f, 0.5f)] [SerializeField] private float staminaSlotSizeRatio = 0.213f;
    [Tooltip("Medzera medzi stĺpcom staminy a ľavým okrajom štvorca (voči výške štvorca)")]
    [Range(0f, 0.5f)] [SerializeField] private float staminaColumnGapRatio = 0.06f;

    private class WeaponHoverEntry
    {
        public SpriteRenderer iconRenderer;
        public RectTransform parentRect;
        public Vector2 localCenter;
        public GridManager weaponGrid;
        public RectTransform box; // Štvorec, v ktorom zbraň leží (null = starý spôsob detekcie hoveru)
    }

    private readonly List<WeaponHoverEntry> weaponHoverEntries = new List<WeaponHoverEntry>();

    private void Start()
    {
        // Výber postavy = začiatok novej hry, stará mapa (ak nejaká ostala) sa zahodí
        MapRunState.Clear();

        if (MusicManager.Instance != null)
        {
            MusicManager.Instance.PlayMusic("CharacterSelBackground");
        }

        SetupWeaponHoverPreviews();

        SelectDefaultCharacter();
    }

    // Po vstupe do scény je už "zakliknutá" predvolená postava (Ice) - dá sa hneď stlačiť START GAME
    private void SelectDefaultCharacter()
    {
        Button button = defaultCharacterButton;
        if (button == null)
        {
            // Fallback: tlačidlo postavy, ktorého meno začína na "Ice"
            foreach (Button b in FindObjectsByType<Button>(FindObjectsInactive.Include))
            {
                if (b != null && b.name.StartsWith("Ice", System.StringComparison.OrdinalIgnoreCase))
                {
                    button = b;
                    break;
                }
            }
        }

        if (button != null)
        {
            // Rovnaký efekt ako klik (panely, SelectCharacter...), ale bez zvuku kliknutia
            InvokeWithoutSounds(button.onClick);

            AvatarOutline outline = button.GetComponent<AvatarOutline>();
            if (outline != null) outline.Select();
        }

        if (selectedCharacter == null && defaultCharacter != null)
        {
            SelectCharacter(defaultCharacter);
        }
    }

    private static void InvokeWithoutSounds(UnityEvent evt)
    {
        int count = evt.GetPersistentEventCount();
        List<int> muted = new List<int>();
        for (int i = 0; i < count; i++)
        {
            if (evt.GetPersistentTarget(i) is AudioSource)
            {
                muted.Add(i);
                evt.SetPersistentListenerState(i, UnityEventCallState.Off);
            }
        }

        evt.Invoke();

        foreach (int i in muted)
        {
            evt.SetPersistentListenerState(i, UnityEventCallState.RuntimeOnly);
        }
    }

    private void Update()
    {
        if (Mouse.current == null || weaponHoverEntries.Count == 0) return;

        Vector2 screenPos = Mouse.current.position.ReadValue();
        Camera cam = Camera.main;

        foreach (WeaponHoverEntry entry in weaponHoverEntries)
        {
            if (entry.iconRenderer == null || entry.weaponGrid == null || entry.parentRect == null) continue;

            if (!entry.parentRect.gameObject.activeInHierarchy)
            {
                if (!entry.iconRenderer.enabled) entry.iconRenderer.enabled = true;
                if (entry.weaponGrid.gameObject.activeSelf) entry.weaponGrid.gameObject.SetActive(false);
                continue;
            }

            bool isHovered = false;
            if (entry.box != null)
            {
                // Hover = myš je kdekoľvek v štvorci zbrane
                isHovered = RectTransformUtility.RectangleContainsScreenPoint(entry.box, screenPos, GetCanvasCamera(entry.box));
            }
            else if (RectTransformUtility.ScreenPointToLocalPointInRectangle(entry.parentRect, screenPos, cam, out Vector2 localPoint))
            {
                const float halfSize = 125f;
                isHovered = Mathf.Abs(localPoint.x - entry.localCenter.x) <= halfSize
                         && Mathf.Abs(localPoint.y - entry.localCenter.y) <= halfSize;
            }

            if (entry.iconRenderer.enabled == isHovered)
            {
                entry.iconRenderer.enabled = !isHovered;
            }
            if (entry.weaponGrid.gameObject.activeSelf != isHovered)
            {
                entry.weaponGrid.gameObject.SetActive(isHovered);
            }
        }
    }

    private void SetupWeaponHoverPreviews()
    {
        weaponHoverEntries.Clear();
        Canvas.ForceUpdateCanvases();
        ResolveWeaponBoxes();

        GridPreset[] allPresets = Resources.FindObjectsOfTypeAll<GridPreset>();
        CharacterData[] allCharacters = Resources.FindObjectsOfTypeAll<CharacterData>();
        SpriteRenderer[] allRenderers = FindObjectsByType<SpriteRenderer>(FindObjectsInactive.Include);

        foreach (SpriteRenderer sr in allRenderers)
        {
            if (sr == null || sr.transform.parent == null) continue;
            if (!sr.name.EndsWith("Weapon1") && !sr.name.EndsWith("Weapon2")) continue;

            RectTransform parentRect = sr.transform.parent as RectTransform;
            if (parentRect == null) continue;

            GridManager hpGrid = null;
            foreach (GridManager gm in sr.transform.parent.GetComponentsInChildren<GridManager>(true))
            {
                if (gm != null && gm.gameObject.name != "WeaponGrid")
                {
                    hpGrid = gm;
                    break;
                }
            }
            if (hpGrid == null) continue;

            GridPreset weaponPreset = FindWeaponPresetForRenderer(sr, allPresets, allCharacters);

            // Štvorec pre ikonu zbrane (Weapon1 -> WeaponBackground1, Weapon2 -> WeaponBackground2)
            RectTransform box = FindBoxForIcon(sr);
            Vector2 boxCenter = Vector2.zero;
            Vector2 boxSize = Vector2.zero;
            if (box != null)
            {
                GetWorldRect(box, out boxCenter, out boxSize);
                CenterIconInBox(sr, parentRect, boxCenter, boxSize);
                if (weaponPreset != null) CreateStaminaCostColumn(sr, weaponPreset, boxCenter, boxSize, hpGrid);
            }

            if (weaponPreset == null) continue;

            GameObject gridObj = new GameObject("WeaponGrid");
            gridObj.transform.SetParent(sr.transform.parent, false);
            gridObj.transform.localRotation = Quaternion.identity;

            GridManager weaponGrid = gridObj.AddComponent<GridManager>();
            weaponGrid.isPlayerGrid = true;
            weaponGrid.CopyPrefabsFrom(hpGrid);
            weaponGrid.SetShowMaxHpOutline(false);
            weaponGrid.SetSinglePreset(weaponPreset);
            weaponGrid.GenerateSingleGrid(weaponPreset);

            if (box != null)
            {
                FitGridInBox(weaponGrid, weaponPreset, boxCenter, boxSize, sr.transform.position.z);
            }
            else
            {
                // Fallback (scéna bez štvorcov): pôvodné umiestnenie vedľa HP gridu
                gridObj.transform.localPosition = new Vector3(
                    sr.transform.localPosition.x,
                    hpGrid.transform.localPosition.y,
                    hpGrid.transform.localPosition.z
                );
                float baseScale = hpGrid.transform.localScale.x > 0f ? hpGrid.transform.localScale.x : 90f;
                int maxDim = Mathf.Max(weaponPreset.width, weaponPreset.height, 4);
                float gridScale = baseScale * (4f / maxDim);
                gridObj.transform.localScale = new Vector3(gridScale, gridScale, gridScale);
            }

            gridObj.SetActive(false);

            weaponHoverEntries.Add(new WeaponHoverEntry
            {
                iconRenderer = sr,
                parentRect = parentRect,
                localCenter = new Vector2(sr.transform.localPosition.x, sr.transform.localPosition.y),
                weaponGrid = weaponGrid,
                box = box
            });
        }
    }

    // --- ŠTVORCE ZBRANÍ ---

    private void ResolveWeaponBoxes()
    {
        weaponBoxes.RemoveAll(b => b == null);
        if (weaponBoxes.Count > 0) return;

        foreach (RectTransform rt in FindObjectsByType<RectTransform>(FindObjectsInactive.Include))
        {
            if (rt != null && rt.name.StartsWith("WeaponBackground")) weaponBoxes.Add(rt);
        }
    }

    // Stred a veľkosť štvorca vo svetových súradniciach
    private static void GetWorldRect(RectTransform rt, out Vector2 center, out Vector2 size)
    {
        Vector3[] corners = new Vector3[4];
        rt.GetWorldCorners(corners); // 0 = ľavý dolný, 2 = pravý horný
        center = (corners[0] + corners[2]) * 0.5f;
        size = new Vector2(Mathf.Abs(corners[2].x - corners[0].x), Mathf.Abs(corners[2].y - corners[0].y));
    }

    private RectTransform FindBoxForIcon(SpriteRenderer icon)
    {
        string suffix = icon.name.EndsWith("Weapon1") ? "1" : (icon.name.EndsWith("Weapon2") ? "2" : null);
        if (suffix != null)
        {
            foreach (RectTransform box in weaponBoxes)
            {
                if (box != null && box.name.EndsWith(suffix)) return box;
            }
        }

        if (!TryGetSpriteWorldBounds(icon, out Vector3 iconCenter, out _)) iconCenter = icon.transform.position;

        RectTransform best = null;
        float bestDist = float.MaxValue;
        foreach (RectTransform box in weaponBoxes)
        {
            if (box == null) continue;
            GetWorldRect(box, out Vector2 c, out _);
            float dist = ((Vector2)iconCenter - c).sqrMagnitude;
            if (dist < bestDist)
            {
                bestDist = dist;
                best = box;
            }
        }
        return best;
    }

    // Skutočný stred a veľkosť obrázka zbrane vo svete (nezávisle od pivotu spritu a od toho, či je panel zapnutý)
    private static bool TryGetSpriteWorldBounds(SpriteRenderer sr, out Vector3 center, out Vector2 size)
    {
        center = Vector3.zero;
        size = Vector2.zero;
        if (sr == null || sr.sprite == null) return false;

        Bounds b = sr.sprite.bounds;
        Vector3 localCenter = b.center;
        if (sr.flipX) localCenter.x = -localCenter.x;
        if (sr.flipY) localCenter.y = -localCenter.y;

        center = sr.transform.TransformPoint(localCenter);
        Vector3 lossy = sr.transform.lossyScale;
        size = new Vector2(Mathf.Abs(b.size.x * lossy.x), Mathf.Abs(b.size.y * lossy.y));
        return size.x > 0.0001f && size.y > 0.0001f;
    }

    // Presunie (a pri prílišnej veľkosti zmenší) ikonu zbrane tak, aby bol jej obrázok presne v strede štvorca
    private void CenterIconInBox(SpriteRenderer icon, RectTransform parentRect, Vector2 boxCenter, Vector2 boxSize)
    {
        if (!TryGetSpriteWorldBounds(icon, out _, out Vector2 iconSize)) return;

        Transform iconTr = icon.transform;
        Vector3 origIconLocalPos = iconTr.localPosition;
        Vector3 origIconLocalScale = iconTr.localScale;
        float localBoxCenterX = parentRect.InverseTransformPoint(new Vector3(boxCenter.x, boxCenter.y, parentRect.position.z)).x;

        // Deti ikony (napr. TitleText s názvom zbrane) presunieme priamo pod UI panel postavy,
        // aby sa nezmenšili so zbraňou a fungovali rovnako aj na vypnutých paneloch postáv
        var children = new List<Transform>();
        for (int i = 0; i < iconTr.childCount; i++) children.Add(iconTr.GetChild(i));
        foreach (Transform child in children)
        {
            if (child is RectTransform childRect)
            {
                Vector2 origAnchored = childRect.anchoredPosition;
                Vector3 origScale = childRect.localScale;
                float targetLocalY = origIconLocalPos.y + origIconLocalScale.y * origAnchored.y;

                childRect.SetParent(parentRect, false);
                childRect.anchorMin = new Vector2(0.5f, 0.5f);
                childRect.anchorMax = new Vector2(0.5f, 0.5f);
                childRect.pivot = new Vector2(0.5f, 0.5f);
                childRect.localRotation = Quaternion.identity;
                childRect.localScale = new Vector3(
                    origIconLocalScale.x * origScale.x,
                    origIconLocalScale.y * origScale.y,
                    1f
                );
                childRect.anchoredPosition3D = new Vector3(localBoxCenterX, targetLocalY, 0f);

                TMP_Text tmp = childRect.GetComponent<TMP_Text>();
                if (tmp != null)
                {
                    Vector4 m = tmp.margin;
                    float side = Mathf.Max(0f, -m.x, -m.z);
                    tmp.margin = new Vector4(-side, m.y, -side, m.w);
                }
            }
            else
            {
                Vector3 p = child.position;
                child.SetParent(parentRect, true);
                child.position = new Vector3(boxCenter.x, p.y, p.z);
            }
        }

        float fitFactor = Mathf.Min(boxSize.x * iconFillRatio / iconSize.x, boxSize.y * iconFillRatio / iconSize.y);
        if (!enlargeSmallIcons) fitFactor = Mathf.Min(1f, fitFactor);
        if (fitFactor > 0.0001f && !Mathf.Approximately(fitFactor, 1f))
        {
            iconTr.localScale *= fitFactor;
        }

        if (TryGetSpriteWorldBounds(icon, out Vector3 iconCenter, out _))
        {
            iconTr.position += new Vector3(boxCenter.x - iconCenter.x, boxCenter.y - iconCenter.y, 0f);
        }
    }

    // Grid zbrane (pri hoveri) sa vycentruje do štvorca a zmenší tak, aby z neho nevytŕčal
    private void FitGridInBox(GridManager grid, GridPreset preset, Vector2 boxCenter, Vector2 boxSize, float z)
    {
        float spacing = grid.Spacing > 0.0001f ? grid.Spacing : 1f;
        // Malé zbrane sa nenafúknu cez celý štvorec - počítame aspoň s 4 políčkami
        float cols = Mathf.Max(preset.width, 4) * spacing;
        float rows = Mathf.Max(preset.height, 4) * spacing;

        float worldScale = Mathf.Min(boxSize.x * gridFillRatio / cols, boxSize.y * gridFillRatio / rows);
        SetWorldScale(grid.transform, worldScale);
        grid.transform.position = new Vector3(boxCenter.x, boxCenter.y, z);
    }

    private static void SetWorldScale(Transform t, float worldScale)
    {
        Vector3 parentScale = t.parent != null ? t.parent.lossyScale : Vector3.one;
        float sx = Mathf.Abs(parentScale.x) > 0.000001f ? worldScale / Mathf.Abs(parentScale.x) : worldScale;
        float sy = Mathf.Abs(parentScale.y) > 0.000001f ? worldScale / Mathf.Abs(parentScale.y) : worldScale;
        float sz = Mathf.Abs(parentScale.z) > 0.000001f ? worldScale / Mathf.Abs(parentScale.z) : worldScale;
        t.localScale = new Vector3(sx, sy, sz);
    }

    private static Camera GetCanvasCamera(RectTransform rt)
    {
        Canvas canvas = rt.GetComponentInParent<Canvas>();
        if (canvas == null) return Camera.main;
        Canvas root = canvas.rootCanvas;
        if (root.renderMode == RenderMode.ScreenSpaceOverlay) return null;
        return root.worldCamera != null ? root.worldCamera : Camera.main;
    }

    // --- CENA ZBRANE V STAMINE ---

    private void ResolveStaminaPrefabs(GridManager hpGrid)
    {
        if (staminaGridSlotPrefab == null && hpGrid != null) staminaGridSlotPrefab = hpGrid.GridSlotPrefab;

#if UNITY_EDITOR
        if (staminaGridSlotPrefab == null)
        {
            staminaGridSlotPrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Grid/Hp/GridSlot.prefab");
        }
        if (slotStaminaPrefab == null)
        {
            slotStaminaPrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Grid/SlotStamina.prefab");
        }
#endif
    }

    // Naľavo od štvorca vytvorí zvislý stĺpec políčok staminy (rovnaké prefaby ako stamina hráča) - počet = cena zbrane
    private void CreateStaminaCostColumn(SpriteRenderer icon, GridPreset weapon, Vector2 boxCenter, Vector2 boxSize, GridManager hpGrid)
    {
        ResolveStaminaPrefabs(hpGrid);

        int cost = Mathf.Max(0, weapon.staminaCost);
        if (cost == 0 || staminaGridSlotPrefab == null) return;

        Transform parent = icon.transform.parent; // Panel postavy - stĺpec sa skryje spolu s ním
        string columnName = icon.name + "_StaminaCost";
        Transform old = parent.Find(columnName);
        if (old != null) Destroy(old.gameObject);

        float z = icon.transform.position.z;
        float slotWorldSize = Mathf.Min(boxSize.y * staminaSlotSizeRatio, boxSize.y * 0.96f / cost);
        float slotSpacing = slotWorldSize * 1.016f;
        float x = boxCenter.x - boxSize.x * 0.5f - boxSize.y * staminaColumnGapRatio - slotWorldSize * 0.5f;
        float topY = boxCenter.y + (cost - 1) * 0.5f * slotSpacing;

        GameObject column = new GameObject(columnName);
        column.transform.SetParent(parent, false);
        column.transform.position = new Vector3(x, boxCenter.y, z);

        for (int i = 0; i < cost; i++)
        {
            GameObject slotObj = Instantiate(staminaGridSlotPrefab, column.transform, false);
            slotObj.name = i == 0 ? "GridSlot" : $"GridSlot ({i})";
            slotObj.transform.localRotation = Quaternion.identity;

            SpriteRenderer slotSr = slotObj.GetComponent<SpriteRenderer>();
            float spriteSize = slotSr != null && slotSr.sprite != null ? slotSr.sprite.bounds.size.x : 1f;
            SetWorldScale(slotObj.transform, slotWorldSize / Mathf.Max(0.0001f, spriteSize));
            slotObj.transform.position = new Vector3(x, topY - i * slotSpacing, z);
            PrepareDisplayOnly(slotObj, icon);

            if (slotStaminaPrefab == null) continue;

            GameObject staminaObj = Instantiate(slotStaminaPrefab, slotObj.transform, false);
            staminaObj.name = "SlotStamina";
            staminaObj.transform.localPosition = new Vector3(0f, 0f, -0.1f);
            staminaObj.transform.localRotation = Quaternion.identity;
            staminaObj.transform.localScale = new Vector3(0.9181709f, 0.9181709f, 0.9181709f);
            PrepareDisplayOnly(staminaObj, icon);
        }
    }

    // Políčka staminy sú len na zobrazenie: bez kolízií a vykreslené v rovnakej vrstve ako ikona zbrane (nad štvorcom)
    private static void PrepareDisplayOnly(GameObject obj, SpriteRenderer icon)
    {
        foreach (Collider2D col in obj.GetComponents<Collider2D>()) col.enabled = false;

        // Volá sa ešte pred vložením výplne do políčka, takže sa každý renderer upraví len raz
        foreach (SpriteRenderer sr in obj.GetComponentsInChildren<SpriteRenderer>(true))
        {
            sr.sortingLayerID = icon.sortingLayerID;
            sr.sortingOrder = icon.sortingOrder + sr.sortingOrder;
        }
    }

    private static GridPreset FindWeaponPresetForRenderer(SpriteRenderer sr, GridPreset[] allPresets, CharacterData[] allCharacters)
    {
        if (sr.sprite != null)
        {
            foreach (CharacterData ch in allCharacters)
            {
                if (ch == null || ch.startingWeapons == null) continue;
                foreach (GridPreset wp in ch.startingWeapons)
                {
                    if (wp != null && wp.weaponIcon == sr.sprite) return wp;
                }
            }

            foreach (GridPreset p in allPresets)
            {
                if (p != null && p.weaponIcon == sr.sprite) return p;
            }
        }

        int weaponIndex = sr.name.EndsWith("Weapon1") ? 0 : 1;
        string prefix = sr.name.Replace("Weapon1", "").Replace("Weapon2", "");
        foreach (CharacterData ch in allCharacters)
        {
            if (ch == null || ch.startingWeapons == null || weaponIndex >= ch.startingWeapons.Count) continue;
            if (ch.name.StartsWith(prefix, System.StringComparison.OrdinalIgnoreCase)
                || (ch.characterName != null && ch.characterName.StartsWith(prefix, System.StringComparison.OrdinalIgnoreCase)))
            {
                return ch.startingWeapons[weaponIndex];
            }
        }

        return null;
    }

    // Univerzálna metóda pre hociktorú postavu
    public void SelectCharacter(CharacterData character)
    {
        if (character == null) return;

        selectedCharacter = character;
        Debug.Log($"Zvolený hrdina: {character.characterName}");

        // Hodnoty postavy (goldy, HP grid, zbrane...) sú v PlayerStats uložené hneď po výbere
        PlayerStats.EnsureInstance().InitializeCharacter(character);

        // Kurzor sa hneď prepne na farbu zvolenej postavy
        ClassCursor.Refresh();

        UpdateStartingValueTexts(character);
    }

    // Texty v paneli postavy (CoinsText = goldy, StaminaText = stamina) boli v scéne napísané ručne a nesedeli.
    // Teraz sa vždy prepíšu podľa presetu postavy (startingGold / startingStamina) - menia sa iba v StartingStat presete.
    private void UpdateStartingValueTexts(CharacterData character)
    {
        foreach (TMP_Text text in FindObjectsByType<TMP_Text>(FindObjectsInactive.Include))
        {
            if (text.gameObject.scene != gameObject.scene) continue;

            if (text.name == "CoinsText") text.text = $"{character.startingGold} ";
            else if (text.name == "StaminaText") text.text = $"{character.startingStamina}x ";
        }
    }


    public void OnClickStartButton()
    {
        if (selectedCharacter == null)
        {
            Debug.LogWarning("Nie je vybraná žiadna postava!");
            return;
        }

        // Mapa už bola vygenerovaná týmto klikom (dvojklik počas loadingu) - negenerujeme ju znova
        if (MapRunState.HasActiveMap && LoadingScene.IsBusy) return;

        // Nová hra nahrádza starú uloženú hru
        SaveSystem.DeleteSave();

        PlayerStats.EnsureInstance().InitializeCharacter(selectedCharacter);

        // Nová hra = nová mapa, ostane rovnaká až do konca hry.
        // Generuje sa aj keď loading už beží (napr. ak tlačidlo volá v OnClick aj SwitchToScene pred týmto) -
        // mapová scéna si mapu prečíta až po načítaní, takže stihne byť pripravená.
        MapRunState.StartNewRun(mapPreset);

        LoadingScene.Load(SceneIds.Map); // ak loading už beží, toto volanie sa ignoruje
    }

    public void OnClickBackToMenuButton()
    {
        MapRunState.Clear();
        LoadingScene.Load(SceneIds.Menu);
    }
}
