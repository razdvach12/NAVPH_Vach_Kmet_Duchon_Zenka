using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Manages multi-page navigation inside the map Journal UI, binding previous/next arrows and side tabs,
/// toggling per-page object groups, and offsetting/tinting bookmark tabs to highlight the active page.
/// </summary>
public class JournalPages : MonoBehaviour
{
	[Serializable]
	public class JournalPage
	{
		public string pageName;
		[Tooltip("Objekty, ktoré majú byť na tejto strane viditeľné (môžu ostať priamo vnútri PlayerSection prefubu)")]
		public GameObject[] objects;
	}

	[Header("Stránky (v poradí 1, 2, 3)")]
	public JournalPage[] pages;

	[Header("Šípky (listovanie)")]
	public GameObject prevButtonObject;
	public GameObject nextButtonObject;

	[Header("Záložky (v rovnakom poradí ako stránky)")]
	[Tooltip("Pretiahni priamo objekty PurpleSectionButton, RedSectionButton, BlueSectionButton")]
	public GameObject[] tabButtonObjects;

	[Header("Stats texty")]
	[Tooltip("Pretiahni TMP text (napr. StaminaText z Page1_UI)")]
	public TMP_Text staminaText;

	[Header("Správanie")]
	[Tooltip("Ak zapnuté, šípka z poslednej strany skočí na prvú (a naopak)")]
	public bool wrapAround = false;

	[Header("Zvýraznenie aktívnej záložky")]
	[Tooltip("O koľko pixelov sa aktívna bočná záložka povysunie (napr. X = -12 pre posun doľava, 0 = bez posunu)")]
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

	/// <summary>
	/// Advances to the next journal page (wrapping to the first page if <see cref="wrapAround"/> is enabled).
	/// </summary>
	public void NextPage()
	{
		if (pages == null || pages.Length == 0) return;

		int next = currentPageIndex + 1;
		if (next >= pages.Length)
			next = wrapAround ? 0 : pages.Length - 1;

		ShowPage(next);
	}

	/// <summary>
	/// Returns to the previous journal page (wrapping to the last page if <see cref="wrapAround"/> is enabled).
	/// </summary>
	public void PreviousPage()
	{
		if (pages == null || pages.Length == 0) return;

		int prev = currentPageIndex - 1;
		if (prev < 0)
			prev = wrapAround ? pages.Length - 1 : 0;

		ShowPage(prev);
	}

	/// <summary>
	/// Activates the objects belonging to page <paramref name="index"/>, hides all other page groups, and refreshes tab/arrow visuals.
	/// </summary>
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