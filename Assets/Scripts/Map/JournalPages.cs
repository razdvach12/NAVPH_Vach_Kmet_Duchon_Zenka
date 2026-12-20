using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Manages multi-page navigation inside the map Journal UI, binding previous/next arrows and side tabs,
// toggling per-page object groups, and offsetting/tinting bookmark tabs to highlight the active page.
public class JournalPages : MonoBehaviour
{
	[Serializable]
	public class JournalPage
	{
		public string pageName;
		[Tooltip("Objects that should be visible on this page (they can stay directly inside the PlayerSection prefab).")]
		public GameObject[] objects;
	}

	[Header("Pages (in order 1, 2, 3)")]
	public JournalPage[] pages;

	[Header("Arrows (page turning)")]
	public GameObject prevButtonObject;
	public GameObject nextButtonObject;

	[Header("Tabs (in the same order as the pages)")]
	[Tooltip("Drag in the PurpleSectionButton, RedSectionButton and BlueSectionButton objects directly.")]
	public GameObject[] tabButtonObjects;

	[Header("Stats texts")]
	[Tooltip("Drag in a TMP text (e.g. StaminaText from Page1_UI).")]
	public TMP_Text staminaText;

	[Header("Behavior")]
	[Tooltip("If on, the arrow on the last page jumps to the first one (and the other way around).")]
	public bool wrapAround = false;

	[Header("Active tab highlight")]
	[Tooltip("How many pixels the active side tab sticks out (e.g. X = -12 to move it left, 0 = no offset).")]
	public Vector2 activeTabOffset = new Vector2(-12f, 0f);
	public bool tintInactiveTabs = true;
	public Color inactiveTabColor = new Color(0.75f, 0.72f, 0.65f, 1f);

	private int currentPageIndex = 0;
	private Button prevButton;
	private Button nextButton;
	private RectTransform[] tabRects;
	private Vector2[] tabBasePositions;
	private Image[][] tabImages;
	private Color[][] tabBaseColors;

	private void Awake()
	{
		if (prevButtonObject != null)
		{
			prevButton = prevButtonObject.GetComponentInChildren<Button>(true);
			if (prevButton != null) prevButton.onClick.AddListener(PreviousPage);
		}

		if (nextButtonObject != null)
		{
			nextButton = nextButtonObject.GetComponentInChildren<Button>(true);
			if (nextButton != null) nextButton.onClick.AddListener(NextPage);
		}

		if (tabButtonObjects != null && tabButtonObjects.Length > 0)
		{
			int count = tabButtonObjects.Length;
			tabRects = new RectTransform[count];
			tabBasePositions = new Vector2[count];
			tabImages = new Image[count][];
			tabBaseColors = new Color[count][];

			for (int i = 0; i < count; i++)
			{
				GameObject tabObj = tabButtonObjects[i];
				if (tabObj == null) continue;

				tabRects[i] = tabObj.GetComponent<RectTransform>();
				if (tabRects[i] != null)
					tabBasePositions[i] = tabRects[i].anchoredPosition;

				tabImages[i] = tabObj.GetComponentsInChildren<Image>(true);
				tabBaseColors[i] = new Color[tabImages[i].Length];
				for (int j = 0; j < tabImages[i].Length; j++)
				{
					tabBaseColors[i][j] = tabImages[i][j].color;
				}

				Button btn = tabObj.GetComponentInChildren<Button>(true);
				if (btn != null)
				{
					int pageIndex = i;
					btn.onClick.AddListener(() => ShowPage(pageIndex));
				}
			}
		}
	}

	private void Start()
	{
		// Wait one frame so ShopUIController on PlayerLayoutController can generate HP and loadout slots while all page objects are still active.
		StartCoroutine(InitializeAfterLayout());
	}

	private IEnumerator InitializeAfterLayout()
	{
		yield return null;
		UpdateStaminaText();
		ShowPage(0);
	}

	private void UpdateStaminaText()
	{
		if (staminaText == null || PlayerStats.Instance == null) return;

		staminaText.text = $"{PlayerStats.Instance.maxStamina}x";
	}

	// Advances to the next journal page (wrapping to the first page if wrapAround is enabled).
	public void NextPage()
	{
		if (pages == null || pages.Length == 0) return;

		int next = currentPageIndex + 1;
		if (next >= pages.Length)
			next = wrapAround ? 0 : pages.Length - 1;

		ShowPage(next);
	}

	// Returns to the previous journal page (wrapping to the last page if wrapAround is enabled).
	public void PreviousPage()
	{
		if (pages == null || pages.Length == 0) return;

		int prev = currentPageIndex - 1;
		if (prev < 0)
			prev = wrapAround ? pages.Length - 1 : 0;

		ShowPage(prev);
	}

	// Activates the objects belonging to page index, hides all other page groups, and refreshes tab/arrow visuals.
	public void ShowPage(int index)
	{
		if (pages == null || pages.Length == 0) return;

		currentPageIndex = Mathf.Clamp(index, 0, pages.Length - 1);

		for (int i = 0; i < pages.Length; i++)
		{
			if (pages[i]?.objects == null) continue;
			foreach (GameObject obj in pages[i].objects)
			{
				if (obj != null) obj.SetActive(false);
			}
		}

		if (pages[currentPageIndex]?.objects != null)
		{
			foreach (GameObject obj in pages[currentPageIndex].objects)
			{
				if (obj != null) obj.SetActive(true);
			}
		}

		UpdateNavigationVisuals();
	}

	private void UpdateNavigationVisuals()
	{
		if (!wrapAround)
		{
			if (prevButton != null)
				prevButton.interactable = currentPageIndex > 0;

			if (nextButton != null)
				nextButton.interactable = currentPageIndex < pages.Length - 1;
		}

		if (tabRects == null) return;

		for (int i = 0; i < tabRects.Length; i++)
		{
			bool isActive = (i == currentPageIndex);

			if (tabRects[i] != null && activeTabOffset != Vector2.zero)
			{
				tabRects[i].anchoredPosition = tabBasePositions[i] + (isActive ? activeTabOffset : Vector2.zero);
			}

			if (tintInactiveTabs && tabImages[i] != null)
			{
				for (int j = 0; j < tabImages[i].Length; j++)
				{
					if (tabImages[i][j] == null) continue;
					tabImages[i][j].color = isActive ? tabBaseColors[i][j] : tabBaseColors[i][j] * inactiveTabColor;
				}
			}
		}
	}
}