using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.InputSystem;
using UnityEngine.UI;

public class CharacterSelectionManager : MonoBehaviour
{
    [Header("Character currently selected in the menu")]
    public CharacterData selectedCharacter;

    [Header("Map")]
    [Tooltip("When Start is pressed, the map for the whole run is generated from this preset.")]
    public MapPreset mapPreset;

    [Header("Default character (selected right after entering the scene)")]
    [Tooltip("Character button whose OnClick is invoked in Start (e.g. IceCharacker). Empty = looks for a button whose name starts with 'Ice'.")]
    public Button defaultCharacterButton;
    [Tooltip("Character selected if the button is not found (IceCharacter).")]
    public CharacterData defaultCharacter;

    [Header("Weapon boxes (WeaponBackground1 / WeaponBackground2)")]
    [Tooltip("Boxes the weapon icons are centered in. Empty = found automatically by the name 'WeaponBackground'.")]
    [SerializeField] private List<RectTransform> weaponBoxes = new List<RectTransform>();
    [Tooltip("How much of the box a weapon icon may take up (a bigger icon is scaled down).")]
    [Range(0.3f, 1f)] [SerializeField] private float iconFillRatio = 0.8f;
    [Tooltip("On = small icons are also scaled up to iconFillRatio (all weapons end up the same size).")]
    [SerializeField] private bool enlargeSmallIcons = false;
    [Tooltip("How much of the box the weapon grid may take up on hover.")]
    [Range(0.3f, 1f)] [SerializeField] private float gridFillRatio = 0.8f;

    [Header("Weapon stamina cost (left of the box)")]
    [Tooltip("Stamina slot prefab (GridSlot).")]
    [SerializeField] private GameObject staminaGridSlotPrefab;
    [Tooltip("Stamina fill prefab (SlotStamina).")]
    [SerializeField] private GameObject slotStaminaPrefab;
    [Tooltip("Size of one stamina slot relative to the box height.")]
    [Range(0.05f, 0.5f)] [SerializeField] private float staminaSlotSizeRatio = 0.213f;
    [Tooltip("Gap between the stamina column and the left edge of the box (relative to the box height).")]
    [Range(0f, 0.5f)] [SerializeField] private float staminaColumnGapRatio = 0.06f;

    private class WeaponHoverEntry
    {
        public SpriteRenderer iconRenderer;
        public RectTransform parentRect;
        public Vector2 localCenter;
        public GridManager weaponGrid;
        public RectTransform box; // The box the weapon sits in (null = old hover detection)
    }

    private readonly List<WeaponHoverEntry> weaponHoverEntries = new List<WeaponHoverEntry>();

    private void Start()
    {
        // Selecting a character starts a new run, so any leftover map is thrown away
        MapRunState.Clear();

        if (MusicManager.Instance != null)
        {
            MusicManager.Instance.PlayMusic("CharacterSelBackground");
        }

        SetupWeaponHoverPreviews();

        SelectDefaultCharacter();
    }

    // When the scene opens, the default character (Ice) is already "clicked", so START GAME can be pressed right away
    private void SelectDefaultCharacter()
    {
        Button button = defaultCharacterButton;
        if (button == null)
        {
            // Fallback: the character button whose name starts with "Ice"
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
            // Same effect as a click (panels, SelectCharacter...), but without the click sound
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
                // Hover = the mouse is anywhere inside the weapon box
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

            // Box for the weapon icon (Weapon1 -> WeaponBackground1, Weapon2 -> WeaponBackground2)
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
                // Fallback (scene without boxes): the original placement next to the HP grid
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

    // --- WEAPON BOXES ---

    private void ResolveWeaponBoxes()
    {
        weaponBoxes.RemoveAll(b => b == null);
        if (weaponBoxes.Count > 0) return;

        foreach (RectTransform rt in FindObjectsByType<RectTransform>(FindObjectsInactive.Include))
        {
            if (rt != null && rt.name.StartsWith("WeaponBackground")) weaponBoxes.Add(rt);
        }
    }

    // Center and size of the box in world coordinates
    private static void GetWorldRect(RectTransform rt, out Vector2 center, out Vector2 size)
    {
        Vector3[] corners = new Vector3[4];
        rt.GetWorldCorners(corners); // 0 = bottom left, 2 = top right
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

    // Real center and size of the weapon image in the world (independent of the sprite pivot and of whether the panel is active)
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

    // Moves the weapon icon (and scales it down if it is too big) so its image sits exactly in the center of the box
    private void CenterIconInBox(SpriteRenderer icon, RectTransform parentRect, Vector2 boxCenter, Vector2 boxSize)
    {
        if (!TryGetSpriteWorldBounds(icon, out _, out Vector2 iconSize)) return;

        Transform iconTr = icon.transform;
        Vector3 origIconLocalPos = iconTr.localPosition;
        Vector3 origIconLocalScale = iconTr.localScale;
        float localBoxCenterX = parentRect.InverseTransformPoint(new Vector3(boxCenter.x, boxCenter.y, parentRect.position.z)).x;

        // The icon's children (e.g. TitleText with the weapon name) are moved directly under the character's UI panel,
        // so they don't shrink with the weapon and work the same way on inactive character panels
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

    // The weapon grid (on hover) is centered in the box and scaled down so it doesn't stick out
    private void FitGridInBox(GridManager grid, GridPreset preset, Vector2 boxCenter, Vector2 boxSize, float z)
    {
        float spacing = grid.Spacing > 0.0001f ? grid.Spacing : 1f;
        // Small weapons aren't blown up across the whole box - we always count with at least 4 cells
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

    // --- WEAPON STAMINA COST ---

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

    // Creates a vertical column of stamina slots left of the box (same prefabs as the player's stamina) - count = weapon cost
    private void CreateStaminaCostColumn(SpriteRenderer icon, GridPreset weapon, Vector2 boxCenter, Vector2 boxSize, GridManager hpGrid)
    {
        ResolveStaminaPrefabs(hpGrid);

        int cost = Mathf.Max(0, weapon.staminaCost);
        if (cost == 0 || staminaGridSlotPrefab == null) return;

        Transform parent = icon.transform.parent; // Character panel - the column is hidden together with it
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

    // Stamina slots are display only: no colliders, and drawn on the same layer as the weapon icon (above the box)
    private static void PrepareDisplayOnly(GameObject obj, SpriteRenderer icon)
    {
        foreach (Collider2D col in obj.GetComponents<Collider2D>()) col.enabled = false;

        // Called before the fill is put into the slot, so each renderer is adjusted only once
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

    // Shared method for any character
    public void SelectCharacter(CharacterData character)
    {
        if (character == null) return;

        selectedCharacter = character;
        Debug.Log($"Selected hero: {character.characterName}");

        // The character's values (gold, HP grid, weapons...) are stored in PlayerStats right after selecting
        PlayerStats.EnsureInstance().InitializeCharacter(character);

        // The cursor switches to the selected character's color right away
        ClassCursor.Refresh();

        UpdateStartingValueTexts(character);
    }

    // The texts in the character panel (CoinsText = gold, StaminaText = stamina) were typed by hand in the scene and didn't match.
    // Now they are always overwritten from the character preset (startingGold / startingStamina) - change them only in the StartingStat preset.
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
            Debug.LogWarning("No character is selected!");
            return;
        }

        // The map was already generated by this click (double click during loading) - don't generate it again
        if (MapRunState.HasActiveMap && LoadingScene.IsBusy) return;

        // A new run replaces the old saved game
        SaveSystem.DeleteSave();

        PlayerStats.EnsureInstance().InitializeCharacter(selectedCharacter);

        // New run = new map, which stays the same until the end of the run.
        // It is generated even if loading is already running (e.g. if the button's OnClick also calls SwitchToScene before this) -
        // the map scene reads the map only after loading, so it will be ready in time.
        MapRunState.StartNewRun(mapPreset);

        LoadingScene.Load(SceneIds.Map); // if loading is already running, this call is ignored
    }

    public void OnClickBackToMenuButton()
    {
        MapRunState.Clear();
        LoadingScene.Load(SceneIds.Menu);
    }
}
