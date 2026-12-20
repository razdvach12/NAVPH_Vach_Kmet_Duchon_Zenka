using UnityEngine;

// Serializable configuration for a single cell inside a GridPreset.
[System.Serializable]
public struct CellSetup
{
    public BlockElement element; // None = empty cell; otherwise Basic, Lava, Ice, Rock, or Nature.
    [Range(1, 3)]
    public int thickness;        // Cell HP or damage thickness (1 to 3).

    public enum Gridtype
    {
        Character,
        Weapon,
        Heal
    }
}

// ScriptableObject defining a 2D cell pattern used for character/enemy health grids, weapon footprints, or healing consumables.
[CreateAssetMenu(fileName = "NewGridPreset", menuName = "Combat/Grid Preset")]
public class GridPreset : ScriptableObject
{
    public int width = 5;
    public int height = 5;

    [Header("Weapon visuals in the UI")]
    public Sprite weaponIcon;
    
    [Header("Grid type:")]
    public CellSetup.Gridtype actionType = CellSetup.Gridtype.Character;
    public int staminaCost = 1;
    
    // Flattened 1D array storing the 2D grid (length = width * height, row-major).
    public CellSetup[] cells = new CellSetup[25];

    public CellSetup GetCell(int x, int y)
    {
        int index = y * width + x;
        if (cells != null && index >= 0 && index < cells.Length)
            return cells[index];
        
        return new CellSetup { element = BlockElement.None, thickness = 1 };
    }

    // Creates a temporary runtime copy rotated 90 degrees clockwise without modifying the source asset.
    public GridPreset CreateRotatedClockwise()
    {
        GridPreset rotated = CreateInstance<GridPreset>();
        rotated.name = name;
        rotated.width = height;
        rotated.height = width;
        rotated.weaponIcon = weaponIcon;
        rotated.actionType = actionType;
        rotated.staminaCost = staminaCost;
        rotated.cells = new CellSetup[width * height];

        // Map (x, y) -> (height - 1 - y, x) with rows ordered top-to-bottom.
        for (int x = 0; x < width; x++)
        {
            for (int y = 0; y < height; y++)
            {
                rotated.cells[x * rotated.width + (height - 1 - y)] = GetCell(x, y);
            }
        }

        return rotated;
    }

    // Creates a runtime copy surrounded by pad empty border cells (e.g., to allow adding cells along a weapon's edge).
    public GridPreset CreatePaddedCopy(int pad = 1)
    {
        GridPreset copy = CreateEmptyCopy(width + 2 * pad, height + 2 * pad);
        for (int x = 0; x < width; x++)
        {
            for (int y = 0; y < height; y++)
            {
                copy.cells[(y + pad) * copy.width + (x + pad)] = GetCell(x, y);
            }
        }
        return copy;
    }

    // Creates a runtime copy cropped tightly to the minimal bounding rectangle of all non-empty cells.
    public GridPreset CreateTrimmedCopy()
    {
        int minX = width, minY = height, maxX = -1, maxY = -1;
        for (int x = 0; x < width; x++)
        {
            for (int y = 0; y < height; y++)
            {
                if (GetCell(x, y).element == BlockElement.None) continue;
                minX = Mathf.Min(minX, x); maxX = Mathf.Max(maxX, x);
                minY = Mathf.Min(minY, y); maxY = Mathf.Max(maxY, y);
            }
        }
        if (maxX < 0) return CreatePaddedCopy(0); // Empty preset - nothing to trim.

        GridPreset copy = CreateEmptyCopy(maxX - minX + 1, maxY - minY + 1);
        for (int x = 0; x < copy.width; x++)
        {
            for (int y = 0; y < copy.height; y++)
            {
                copy.cells[y * copy.width + x] = GetCell(x + minX, y + minY);
            }
        }
        return copy;
    }

    // Returns the total damage across all active cells in this weapon preset (sum of cell thicknesses).
    public int GetTotalDamage()
    {
        int total = 0;
        if (cells == null) return total;
        foreach (CellSetup cell in cells)
        {
            if (cell.element != BlockElement.None) total += cell.thickness;
        }
        return total;
    }

    // Increments staminaCost if total weapon damage exceeds the threshold for its current tier
    // (cost 2 caps at 8 total damage; cost 3 caps at 15). Returns true if the cost increased.
    public bool ApplyDamageStaminaIncrease()
    {
        if (GetTotalDamage() <= GetDamageStaminaLimit()) return false;

        staminaCost++;
        return true;
    }

    // Returns true if adding +1 damage from the next weapon upgrade would push this weapon into a higher stamina cost tier.
    public bool WouldNextUpgradeIncreaseStamina()
    {
        return GetTotalDamage() + 1 > GetDamageStaminaLimit();
    }

    // Maximum total weapon damage allowed before staminaCost increases to the next tier.
    private int GetDamageStaminaLimit()
    {
        return staminaCost switch
        {
            2 => 8,
            3 => 15,
            _ => int.MaxValue
        };
    }

    public void SetCell(int x, int y, CellSetup cell)
    {
        int index = y * width + x;
        if (cells != null && x >= 0 && x < width && y >= 0 && index < cells.Length)
            cells[index] = cell;
    }

    private GridPreset CreateEmptyCopy(int newWidth, int newHeight)
    {
        GridPreset copy = CreateInstance<GridPreset>();
        copy.name = name;
        copy.width = newWidth;
        copy.height = newHeight;
        copy.weaponIcon = weaponIcon;
        copy.actionType = actionType;
        copy.staminaCost = staminaCost;
        copy.cells = new CellSetup[newWidth * newHeight];
        for (int i = 0; i < copy.cells.Length; i++)
        {
            copy.cells[i] = new CellSetup { element = BlockElement.None, thickness = 1 };
        }
        return copy;
    }

    // Automatically resizes the flattened cell array when width or height is modified in the Inspector.
    private void OnValidate()
    {
        int targetSize = Mathf.Max(1, width * height);
        if (cells == null || cells.Length != targetSize)
        {
            System.Array.Resize(ref cells, targetSize);
            for (int i = 0; i < cells.Length; i++)
            {
                if (cells[i].thickness == 0) cells[i].thickness = 1;
            }
        }
    }
}