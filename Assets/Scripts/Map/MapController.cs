using System.Collections;
using System.Collections.Generic;
using UnityEngine;

// Coordinates the overworld map scene: renders the active MapRunState, applies character-specific
// hand sprites holding the map, drives Fog-of-War visibility and camera scrolling, and loads encounter/event scenes when nodes are clicked.
public class MapController : MonoBehaviour
{
	[Header("References")]
	[Tooltip("Used only if the map has not been generated yet (e.g. MapScene started directly in the editor). Normally the map is generated when leaving character selection.")]
	public MapPreset fallbackPreset;
	public MapRenderer mapRenderer;
	public RectTransform mapContent; // The scrollable panel containing the map

	[Header("Hands based on the character")]
	[Tooltip("Hand holding the map. If not assigned, an object named RightHand is looked up.")]
	public UnityEngine.UI.Image handImage;
	[Tooltip("Finger pointing at the map. If not assigned, an object named Prsticek is looked up.")]
	public UnityEngine.UI.Image fingerImage;
	[Tooltip("Left hand behind the map. If not assigned, LeftHand/Hand is looked up.")]
	public UnityEngine.UI.Image leftHandImage;
	[Tooltip("Left thumb over the map. If not assigned, LeftHand/Finger is looked up.")]
	public UnityEngine.UI.Image leftThumbImage;

	[Header("Visibility & Scroll Settings")]
	[Tooltip("If off, the map opens straight at the bottom without the intro pan from the boss.")]
	public bool playIntroPan = false;
	[Tooltip("How many steps ahead the player can see (2 or 3)")]
	public int visionRange = 3;
	[Tooltip("Duration of the intro scroll from top (Boss) to bottom (Start)")]
	public float introPanDuration = 3.0f;
	[Tooltip("Vertical offset to keep the current node nicely centered on screen")]
	public float verticalScreenOffset = -250f;
	[Tooltip("How long to wait after clicking a node (map scroll) before the scene starts loading.")]
	public float enterNodeDelay = 0.5f;
	[Tooltip("More negative number = the camera starts higher above the Boss at the start of the intro.")]
	public float introTopOffset = -150f;

	private bool canPlayerClick = false;

	// Active MapController instance while MapScene is loaded (null outside MapScene).
	private static MapController active;

	// True only while the player is idle on the map ready to select their next node
	// (excludes intro pan, node-entry scrolling, and post-boss transitions; gates manual saving).
	public static bool IsWaitingForPlayer => active != null && active.canPlayerClick;

	private void Awake() => active = this;

	private void OnDestroy()
	{
		if (active == this) active = null;
	}

	private List<MapNodeData> AllNodes => MapRunState.Nodes;

	void Start()
	{
		// Continue map music seamlessly if it is already playing (e.g., started right after a combat victory).
		if (MusicManager.Instance != null) MusicManager.Instance.PlayMusic("MapBackground");

		ApplyCharacterHands();

		// Automatically attach JournalSlide if none was manually placed in the scene.
		if (FindAnyObjectByType<JournalSlide>() == null) gameObject.AddComponent<JournalSlide>();

		if (!MapRunState.HasActiveMap)
		{
			Debug.LogWarning("MapController: the map hasn't been generated yet (scene started directly?) - generating from Fallback Preset.");
			MapRunState.StartNewRun(fallbackPreset);
			if (!MapRunState.HasActiveMap) return;
		}

		mapRenderer.RenderMap(AllNodes, OnNodeClicked);

		// Returning after defeating the boss finishes the run.
		if (MapRunState.CurrentNode != null && MapRunState.CurrentNode.type == NodeType.Boss)
		{
			StartCoroutine(FinishRunRoutine());
			return;
		}

		if (playIntroPan && !MapRunState.IntroPlayed)
		{
			StartCoroutine(IntroScrollRoutine());
		}
		else
		{
			// Returning from a room - snap directly to the current node and set Fog of War immediately without replaying the intro.
			mapContent.anchoredPosition = GetScrollPositionFor(MapRunState.CurrentNode);
			UpdateFogOfWar(updateFogVisual: true, instantFog: true);
			canPlayerClick = true;
		}
	}

	// Swaps map-holding hand and pointing finger sprites to match the currently selected CharacterData.
	private void ApplyCharacterHands()
	{
		CharacterData character = PlayerStats.Instance != null ? PlayerStats.Instance.selectedCharacter : null;
		if (character == null) return; // Direct Editor launch of MapScene keeps the default scene hand sprites.

		if (handImage == null) handImage = FindImageByName("RightHand");
		if (fingerImage == null) fingerImage = FindImageByName("Prsticek");

		if (handImage != null && character.mapHandSprite != null) handImage.sprite = character.mapHandSprite;
		if (fingerImage != null && character.mapFingerSprite != null) fingerImage.sprite = character.mapFingerSprite;

		// Left hand (palm behind the map + thumb overlapping the map edge).
		if (leftHandImage == null) leftHandImage = FindChildImage("LeftHand", "Hand");
		if (leftThumbImage == null) leftThumbImage = FindChildImage("LeftHand", "Finger");

		SwapSpriteKeepingPlacement(leftHandImage, character.mapLeftHandSprite);
		SwapSpriteKeepingPlacement(leftThumbImage, character.mapLeftThumbSprite);
	}

	// Hand sprites are trimmed from identically sized source canvases (512x512), giving each character a different crop rect.
	// Recomputes the Image's RectTransform size and position from the crop-rect delta so swapped hands never stretch or shift.
	private static void SwapSpriteKeepingPlacement(UnityEngine.UI.Image image, Sprite newSprite)
	{
		if (image == null || newSprite == null || image.sprite == newSprite) return;

		Sprite oldSprite = image.sprite;
		RectTransform rt = image.rectTransform;
		if (oldSprite == null || oldSprite.rect.width <= 0f || oldSprite.rect.height <= 0f)
		{
			image.sprite = newSprite;
			return;
		}

		Rect oldTex = oldSprite.rect;
		Rect newTex = newSprite.rect;
		Rect current = rt.rect;

		// Local UI units per source texture pixel.
		float sx = current.width / oldTex.width;
		float sy = current.height / oldTex.height;

		// New sprite bounds in the Image's local space (origin at pivot).
		Vector2 newMin = new Vector2(
			current.xMin + (newTex.x - oldTex.x) * sx,
			current.yMin + (newTex.y - oldTex.y) * sy);
		Vector2 newSize = new Vector2(newTex.width * sx, newTex.height * sy);

		// Shift the pivot into the new bounds in parent space.
		Vector2 newPivotLocal = newMin + Vector2.Scale(rt.pivot, newSize);
		Vector3 shift = rt.localRotation * Vector3.Scale(newPivotLocal, rt.localScale);

		rt.anchoredPosition += new Vector2(shift.x, shift.y);
		rt.sizeDelta += newSize - current.size;
		image.sprite = newSprite;
	}

	private static UnityEngine.UI.Image FindChildImage(string parentName, string childName)
	{
		foreach (UnityEngine.UI.Image image in FindObjectsByType<UnityEngine.UI.Image>(FindObjectsInactive.Include))
		{
			if (image.name == childName && image.transform.parent != null && image.transform.parent.name == parentName) return image;
		}
		Debug.LogWarning($"MapController: object '{parentName}/{childName}' for the character's left hand was not found in the scene.");
		return null;
	}

	private static UnityEngine.UI.Image FindImageByName(string objectName)
	{
		foreach (UnityEngine.UI.Image image in FindObjectsByType<UnityEngine.UI.Image>(FindObjectsInactive.Include))
		{
			if (image.name == objectName) return image;
		}
		Debug.LogWarning($"MapController: object '{objectName}' for the character's hand was not found in the scene.");
		return null;
	}

	private Vector2 GetScrollPositionFor(MapNodeData node)
	{
		if (node == null) return new Vector2(0, verticalScreenOffset);
		return new Vector2(0, -node.uiPosition.y + verticalScreenOffset);
	}

	private IEnumerator IntroScrollRoutine()
	{
		canPlayerClick = false;

		// Start viewing the Boss at the top (move MapContent down)
		Vector2 startScrollPos = new Vector2(0, -MapRunState.BossNode.uiPosition.y + introTopOffset);
		// End viewing the 0th floor at the bottom
		Vector2 endScrollPos = GetScrollPositionFor(null);

		// Park the fog above the Boss during the initial preview
		float fogStartY = MapRunState.BossNode.uiPosition.y + mapRenderer.fogIntroStartPadding;
		if (mapRenderer.fogOfWar != null)
		{
			mapRenderer.fogOfWar.HideAboveMap(fogStartY);
		}

		mapContent.anchoredPosition = startScrollPos;
		// Wait until the loading screen overlay completely clears so the player sees the entire intro pan.
		yield return new WaitWhile(() => LoadingScene.IsBusy);
		yield return new WaitForSeconds(1.0f); // Pause briefly on the Boss

		// Start rolling the fog down in sync with the camera pan
		if (mapRenderer.fogOfWar != null)
		{
			float initialMaxVisibleY = GetMaxNodeYUpToFloor(visionRange - 1);
			mapRenderer.fogOfWar.PlayIntro(fogStartY, initialMaxVisibleY, introPanDuration);
		}

		float elapsed = 0f;
		while (elapsed < introPanDuration)
		{
			elapsed += Time.deltaTime;
			float t = Mathf.SmoothStep(0f, 1f, elapsed / introPanDuration);
			mapContent.anchoredPosition = Vector2.Lerp(startScrollPos, endScrollPos, t);
			yield return null;
		}
		mapContent.anchoredPosition = endScrollPos;

		// Switch hidden nodes to Fog-of-War icons while they are covered by the fog overshoot
		UpdateFogOfWar(updateFogVisual: false);

		// Wait until the fog finishes its bounce-back to the exact visibility line
		if (mapRenderer.fogOfWar != null)
		{
			yield return new WaitWhile(() => mapRenderer.fogOfWar.IsAnimating);
		}

		MapRunState.IntroPlayed = true;
		canPlayerClick = true;
	}

	private float GetMaxNodeYUpToFloor(int maxFloor)
	{
		float maxY = 0f;
		foreach (var node in AllNodes)
		{
			if (node.y <= maxFloor && node.uiPosition.y > maxY)
				maxY = node.uiPosition.y;
		}
		return maxY;
	}

	private void OnNodeClicked(MapNodeData clickedNode)
	{
		if (!canPlayerClick) return;

		MapNodeData current = MapRunState.CurrentNode;

		// First move: must click a node on the 0th floor
		if (current == null)
		{
			if (clickedNode.y == 0)
				MovePlayerToNode(clickedNode);
		}
		// Subsequent moves: must click a connected node on the next floor
		else
		{
			if (current.nextNodes.Contains(clickedNode))
				MovePlayerToNode(clickedNode);
		}
	}

	private void MovePlayerToNode(MapNodeData targetNode)
	{
		canPlayerClick = false; // Prevent duplicate clicks while scrolling and loading.

		// Play route-selection sound effect.
		if (MusicManager.Instance != null) MusicManager.Instance.PlaySound("TakingRoute");

		MapRunState.CurrentNode = targetNode;
		targetNode.isVisited = true;

		Debug.Log($"Player entered node: {targetNode.type} at Floor {targetNode.y}");

		// Recalculate visibility (2-3 steps ahead) and smoothly glide the fog up
		UpdateFogOfWar(updateFogVisual: true, instantFog: false);

		// Smoothly scroll the map so the player stays in view, then load the room
		StopAllCoroutines();
		StartCoroutine(EnterNodeRoutine(targetNode));
	}

	private IEnumerator EnterNodeRoutine(MapNodeData node)
	{
		yield return SmoothScrollMap(GetScrollPositionFor(node));

		float remaining = enterNodeDelay - 0.4f;
		if (remaining > 0f) yield return new WaitForSeconds(remaining);

		LoadSceneForNode(node);
	}

	// Dispatches scene loading based on the entered node's type.
	private void LoadSceneForNode(MapNodeData node)
	{
		LoadSceneForType(node.type, node);
	}

	// Pool of room types a Mystery ("?") node can randomly resolve into (excludes Shop, Boss, and MediumEncounter).
	private static readonly NodeType[] MysteryOutcomes =
	{
		NodeType.Encounter,
		NodeType.Treasure,
		NodeType.Rest
	};

	private void LoadSceneForType(NodeType type, MapNodeData node)
	{
		MapPreset preset = MapRunState.Preset;

		switch (type)
		{
			case NodeType.Encounter:
				EncounterSelection.NextRoom = null;
				EncounterSelection.NextDifficulty = preset != null ? preset.GetEncounterDifficulty(node.y) : RoomDifficulty.Easy;
				LoadingScene.Load(SceneIds.Encounter);
				break;

			case NodeType.MediumEncounter:
				EncounterSelection.NextRoom = null;
				EncounterSelection.NextDifficulty = RoomDifficulty.Medium;
				LoadingScene.Load(SceneIds.Encounter);
				break;

			case NodeType.Boss:
				if (preset != null && preset.bossRoom != null)
					EncounterSelection.NextRoom = preset.bossRoom;
				else
					EncounterSelection.NextDifficulty = RoomDifficulty.Boss;
				LoadingScene.Load(SceneIds.Encounter);
				break;

			case NodeType.Shop:
				LoadingScene.Load(SceneIds.Shop);
				break;

			case NodeType.Treasure:
				LoadingScene.Load(SceneIds.Chest);
				break;

			case NodeType.Rest:
				LoadingScene.Load(SceneIds.Meadow);
				break;

			// Mystery ("?") resolves uniformly at random into one of MysteryOutcomes.
			case NodeType.Mystery:
				NodeType outcome = MysteryOutcomes[Random.Range(0, MysteryOutcomes.Length)];
				Debug.Log($"Mystery -> {outcome}");
				LoadSceneForType(outcome, node);
				break;
		}
	}

	// Fallback completion flow if the player returns to MapScene after defeating the Boss node.
	private IEnumerator FinishRunRoutine()
	{
		canPlayerClick = false;
		mapContent.anchoredPosition = GetScrollPositionFor(MapRunState.CurrentNode);
		UpdateFogOfWar(updateFogVisual: true, instantFog: true);

		// Wait for any active loading transition to finish so our subsequent Load call is not ignored.
		yield return new WaitWhile(() => LoadingScene.IsBusy);
		yield return new WaitForSeconds(1.5f);

		Debug.Log("Boss defeated - end of the game, returning to the menu.");
		SaveSystem.DeleteSave();
		MapRunState.Clear();
		LoadingScene.Load(SceneIds.Menu);
	}

	private IEnumerator SmoothScrollMap(Vector2 targetAnchoredPos)
	{
		Vector2 startPos = mapContent.anchoredPosition;
		float elapsed = 0f;
		while (elapsed < 0.4f)
		{
			elapsed += Time.deltaTime;
			mapContent.anchoredPosition = Vector2.Lerp(startPos, targetAnchoredPos, elapsed / 0.4f);
			yield return null;
		}
		mapContent.anchoredPosition = targetAnchoredPos;
	}

	private void UpdateFogOfWar(bool updateFogVisual = true, bool instantFog = false)
	{
		var visibleNodes = new HashSet<MapNodeData>();
		var clickableNodes = new HashSet<MapNodeData>();
		MapNodeData current = MapRunState.CurrentNode;

		// Compute the highest floor currently visible to the player:
		// before picking a starting node, floors 0 through (visionRange - 1) are visible;
		// when standing on floor Y, everything up to floor (Y + visionRange) is visible.
		int maxVisibleFloor = (current == null) ? (visionRange - 1) : (current.y + visionRange);

		foreach (var node in AllNodes)
		{
			// Permanently reveal all nodes up to maxVisibleFloor (as well as any visited nodes).
			if (node.y <= maxVisibleFloor || node.isVisited)
			{
				node.isRevealed = true;
			}

			// Once revealed, a node remains permanently visible for the rest of the run.
			if (node.isRevealed)
			{
				visibleNodes.Add(node);
			}
		}

		// Clickable nodes are either floor 0 at the start of the run or outgoing neighbors of the current node.
		if (current == null)
		{
			foreach (var node in AllNodes)
			{
				if (node.y == 0) clickableNodes.Add(node);
			}
		}
		else
		{
			foreach (var next in current.nextNodes)
			{
				clickableNodes.Add(next);
			}
		}

		mapRenderer.UpdateAllNodeVisuals(AllNodes, visibleNodes, clickableNodes, current, updateFogVisual, instantFog);
	}
}