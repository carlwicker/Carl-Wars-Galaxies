using TMPro;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

public sealed class PlayerInteraction : NetworkBehaviour
{
    private enum MenuContext
    {
        Pickup,
        UseItem,
        GlowCube,
        PowerCubeVendor
    }

    private const int GridColumns = 6;
    internal const float ItemInteractionRange = 2f;
    private const int InteractionCircleSegments = 64;
    private const float InteractionIndicatorLineWidth = 0.05f;
    internal const float PistolRange = 10f;
    private const int PistolCircleSegments = 256;
    private const float PistolIndicatorGroundOffset = 0.15f;
    // The host's player carries shared lighting settings to clients, including late joiners.
    private readonly NetworkVariable<double> lightingTimeOffset = new NetworkVariable<double>(SceneLighting.DefaultTimeOffsetSeconds);
    private readonly NetworkVariable<float> sunBrightness = new NetworkVariable<float>(1f);
    internal const float SlotSize = 86f;
    private const float SlotSpacing = 6f;
    private static Rect InventoryPanel => new Rect(12f, 90f,
        Mathf.Min(12f + GridColumns * (SlotSize + SlotSpacing) + 12f, Mathf.Max(0f, Screen.width - 24f)),
        Mathf.Min(62f + 4f * (SlotSize + SlotSpacing) + 12f, Mathf.Max(0f, Screen.height - 102f)));
    private static GUISkin inventorySkin;
    private static GUIStyle inventorySlotStyle;
    private static GUISkin playerInventorySkin;
    private static GUIStyle playerInventoryPanelStyle;
    private static GUIStyle playerInventoryControlStyle;
    private static Texture2D playerInventoryBackground;

    [SerializeField] private PlayerInventory inventory;
    [SerializeField] private PlayerChat playerChat;
    [SerializeField] private Transform visualRoot;
    private readonly RaycastHit[] raycastHits = new RaycastHit[32];
    private Camera mainCamera;
    private VehicleInteraction vehicleInteraction;
    private PlayerCombat playerCombat;
    private PlayerHAM playerHAM;
    private SelectionOutline selectionOutline;
    private GameObject interactionRangeIndicator;
    private Material interactionIndicatorMaterial;
    private LineRenderer pistolRangeIndicator;
    private Collider pistolRangeGround;
    private Vector3 pistolRangeLastPosition;
    private bool pistolRangePositionSet;
    private bool inventoryOpen;
    private bool characterSheetOpen;
    private bool craftingOpen;
    private bool garageOpen;
    private bool missionTerminalOpen;
    private bool shuttleTerminalOpen;
    private bool padTerminalOpen;
    private bool housingTerminalOpen;
    private bool housingManagementOpen;
    private bool housingTileOpen;
    private bool housingLightOpen;
    private bool housingStorageOpen;
    private GarageTerminal selectedGarage;
    private string[] garageSpawnNames;
    private Vector2 garageScroll;
    private MissionTerminalMarker selectedMissionTerminal;
    private PadTerminalMarker selectedPadTerminal;
    private FixedString64Bytes[] storedShips;
    private bool storedShipsLoadFailed;
    private Vector2 padScroll;
    private ShuttlePort selectedShuttlePort;
    private CraftingTerminal selectedTerminal;
    private HousingTerminal selectedHousingTerminal;
    private HousingStructure selectedHousingStructure;
    private HousingStructure selectedTileHouse;
    private int selectedHouseTile = -1;
    private HousingStructure selectedLightHouse;
    private HousingStructure selectedStorageHouse;
    private int selectedStorageTile = -1;
    private Vector2 housingStoragePlayerScroll;
    private Vector2 housingStorageScroll;
    private HousingStructure ownedInterior;
    private HousingStructure ownedHouse;
    private int selectedWallLight = -1;
    private string housingDepositAmount = "1000";
    private string housingName = string.Empty;
    private bool confirmHousingRemoval;
    private string housingPanelMessage = string.Empty;
    private int placingHousingDeedSlot = -1;
    private CraftingSchematic selectedSchematic;
    private int selectedMetal = -1;
    private int selectedPetrochemicals = -1;
    private int selectedPrototype = -1;
    private string surveyMessage = "Ready - select Survey.";
    private Vector2 craftingScroll;
    private bool radialMenuOpen;
    public bool DidHandleEscapeThisFrame { get; private set; }
    private bool isDraggingItem;
    private int draggedSlotIndex = -1;
    private MenuContext menuContext;
    private WorldPickup selectedPickup;
    private GlowCube selectedGlowCube;
    private PowerCubeVendor selectedPowerCubeVendor;
    private int selectedSlot;
    private int selectedInventorySlot = -1;
    private Vector2 inventoryScrollPosition;
    private Vector2 waypointScrollPosition;
    private bool waypointTabSelected;
    private Vector2 radialCenter;
    private Rect radialBounds;

    public Transform SelectedTarget => selectionOutline != null ? selectionOutline.Target : null;
    internal double LightingTimeOffset => lightingTimeOffset.Value;
    internal float SunBrightness => sunBrightness.Value;
    public bool IsCombatInputBlocked => inventoryOpen || characterSheetOpen || craftingOpen || garageOpen || missionTerminalOpen
        || shuttleTerminalOpen || padTerminalOpen || housingTerminalOpen || housingManagementOpen
        || housingTileOpen || housingLightOpen || housingStorageOpen || placingHousingDeedSlot >= 0 || radialMenuOpen
        || (vehicleInteraction != null && vehicleInteraction.IsVehicleMenuOpen);
    internal bool IsPlayerInventoryOpen => inventoryOpen;

    internal void SetPlayerInventoryOpen(bool open)
    {
        inventoryOpen = open;
        CloseRadialMenu();
    }

    internal void SetLightingTimeOffset(double offset)
    {
        if (!IsSpawned || !IsServer || !IsOwner || OwnerClientId != NetworkManager.ServerClientId)
        {
            Debug.LogError("Only the session host can change the time of day.", this);
            return;
        }
        lightingTimeOffset.Value = offset;
    }

    internal void SetSunBrightness(float brightness)
    {
        if (!IsSpawned || !IsServer || !IsOwner || OwnerClientId != NetworkManager.ServerClientId)
        {
            Debug.LogError("Only the session host can change sun brightness.", this);
            return;
        }
        sunBrightness.Value = brightness;
    }

    public void SetVehicleRiderHeight(float height)
    {
        if (visualRoot == null)
        {
            Debug.LogError("Cannot adjust rider height because the player visual root is not assigned.", this);
            return;
        }

        CharacterController controller = GetComponent<CharacterController>();
        float halfPlayerHeight = controller != null ? controller.height * 0.5f : 1f;
        visualRoot.localPosition = Vector3.up * (height == 0f ? 0f : height - halfPlayerHeight);
    }

    private void Awake()
    {
        if (inventory == null) inventory = GetComponent<PlayerInventory>();
        if (playerChat == null) playerChat = GetComponent<PlayerChat>();
        vehicleInteraction = GetComponent<VehicleInteraction>();
        playerCombat = GetComponent<PlayerCombat>();
        playerHAM = GetComponent<PlayerHAM>();
    }

    public override void OnNetworkSpawn()
    {
        if (!IsOwner) return;

        interactionRangeIndicator = new GameObject("Item Interaction Range");
        interactionRangeIndicator.transform.SetParent(transform, false);

        CharacterController controller = GetComponent<CharacterController>();
        Vector3 capsuleBottom = controller != null
            ? controller.center + Vector3.down * (controller.height * 0.5f)
            : Vector3.down;
        interactionRangeIndicator.transform.localPosition = capsuleBottom + Vector3.up * 0.015f;

        LineRenderer circle = interactionRangeIndicator.AddComponent<LineRenderer>();
        circle.useWorldSpace = false;
        circle.loop = true;
        circle.positionCount = InteractionCircleSegments;
        circle.startWidth = InteractionIndicatorLineWidth;
        circle.endWidth = InteractionIndicatorLineWidth;
        circle.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        circle.receiveShadows = false;

        for (int i = 0; i < InteractionCircleSegments; i++)
        {
            float angle = 2f * Mathf.PI * i / InteractionCircleSegments;
            circle.SetPosition(i, new Vector3(
                Mathf.Cos(angle) * ItemInteractionRange,
                0f,
                Mathf.Sin(angle) * ItemInteractionRange));
        }

        Shader lineShader = Shader.Find("Sprites/Default");
        if (lineShader == null)
        {
            Debug.LogError("Cannot display the item interaction range because the line shader is unavailable.", this);
            return;
        }

        interactionIndicatorMaterial = new Material(lineShader);
        Color indicatorColor = new Color(0.8f, 0.8f, 0.8f);
        interactionIndicatorMaterial.color = Color.white;
        circle.startColor = indicatorColor;
        circle.endColor = indicatorColor;
        circle.material = interactionIndicatorMaterial;

        GameObject labelObject = new GameObject("Interaction Label");
        labelObject.transform.SetParent(interactionRangeIndicator.transform, false);
        labelObject.transform.localPosition = new Vector3(0f, 0.05f, ItemInteractionRange - 0.2f);
        labelObject.transform.localScale = Vector3.one * 0.04f;

        TextMeshPro label = labelObject.AddComponent<TextMeshPro>();
        label.font = TMP_Settings.defaultFontAsset;
        label.fontSize = 48f;
        label.alignment = TextAlignmentOptions.Center;
        label.textWrappingMode = TextWrappingModes.NoWrap;
        label.rectTransform.sizeDelta = new Vector2(12f, 3f);
        label.text = "action";
        label.color = Color.white;
        labelObject.AddComponent<LookAtCamera>();
        labelObject.AddComponent<NameplateBackground>();

        CreatePistolRangeIndicator();
    }

    private void CreatePistolRangeIndicator()
    {
        GameObject indicator = new GameObject("Pistol Range (10m)");
        indicator.transform.SetParent(transform, false);
        pistolRangeIndicator = indicator.AddComponent<LineRenderer>();
        pistolRangeIndicator.useWorldSpace = true;
        pistolRangeIndicator.loop = true;
        pistolRangeIndicator.positionCount = PistolCircleSegments;
        pistolRangeIndicator.startWidth = 0.05f;
        pistolRangeIndicator.endWidth = 0.05f;
        pistolRangeIndicator.startColor = Color.green;
        pistolRangeIndicator.endColor = Color.green;
        pistolRangeIndicator.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        pistolRangeIndicator.receiveShadows = false;
        pistolRangeIndicator.sharedMaterial = interactionIndicatorMaterial;

        UnevenGround ground = FindAnyObjectByType<UnevenGround>();
        pistolRangeGround = ground != null ? ground.GetComponent<Collider>() : null;
        if (pistolRangeGround == null)
            Debug.LogWarning("Pistol range indicator could not find terrain; using the player's ground height.", this);

        UpdatePistolRangeIndicator();
    }

    private void LateUpdate()
    {
        if (pistolRangeIndicator != null && (!pistolRangePositionSet || transform.position != pistolRangeLastPosition))
            UpdatePistolRangeIndicator();
    }

    private void UpdatePistolRangeIndicator()
    {
        Vector3 center = transform.position;
        CharacterController controller = GetComponent<CharacterController>();
        float fallbackHeight = controller != null
            ? transform.TransformPoint(controller.center + Vector3.down * (controller.height * 0.5f)).y
            : center.y;

        for (int i = 0; i < PistolCircleSegments; i++)
        {
            float angle = 2f * Mathf.PI * i / PistolCircleSegments;
            Vector3 point = new Vector3(center.x + Mathf.Cos(angle) * PistolRange,
                fallbackHeight, center.z + Mathf.Sin(angle) * PistolRange);
            if (pistolRangeGround != null)
            {
                Bounds bounds = pistolRangeGround.bounds;
                Ray ray = new Ray(new Vector3(point.x, bounds.max.y + 1f, point.z), Vector3.down);
                if (pistolRangeGround.Raycast(ray, out RaycastHit hit, bounds.size.y + 2f))
                    point.y = hit.point.y;
            }
            point.y += PistolIndicatorGroundOffset;
            pistolRangeIndicator.SetPosition(i, point);
        }

        pistolRangeLastPosition = center;
        pistolRangePositionSet = true;
    }

    public override void OnNetworkDespawn()
    {
        if (selectionOutline != null) selectionOutline.SetTarget(null);
        CloseRadialMenu();

        if (interactionRangeIndicator != null)
        {
            Destroy(interactionRangeIndicator);
            interactionRangeIndicator = null;
        }

        if (pistolRangeIndicator != null)
        {
            Destroy(pistolRangeIndicator.gameObject);
            pistolRangeIndicator = null;
            pistolRangePositionSet = false;
            pistolRangeGround = null;
        }

        if (interactionIndicatorMaterial != null)
        {
            Destroy(interactionIndicatorMaterial);
            interactionIndicatorMaterial = null;
        }
    }

    internal static bool IsWithinItemInteractionRange(Vector3 playerPosition, Vector3 itemPosition)
    {
        Vector3 offset = itemPosition - playerPosition;
        offset.y = 0f;
        return offset.sqrMagnitude <= ItemInteractionRange * ItemInteractionRange;
    }

    private void Update()
    {
        DidHandleEscapeThisFrame = false;
        if (!IsOwner) return;

        if (playerChat != null && playerChat.IsExitMenuOpen)
            return;

        if (playerChat != null && playerChat.IsChatActive)
        {
            CloseRadialMenu();
            return;
        }

        ownedInterior = inventory != null && inventory.IsReady
            ? HousingStructure.FindOwnedInterior(inventory.LocalPlayerId, transform.position) : null;
        ownedHouse = inventory != null && inventory.IsReady
            ? HousingStructure.FindOwnedHouse(inventory.LocalPlayerId, transform.position) : null;
        if (craftingOpen && (selectedTerminal == null || !selectedTerminal.isActiveAndEnabled
            || !IsWithinItemInteractionRange(transform.position, selectedTerminal.transform.position)
            || !selectedTerminal.IsWithinRange(transform.position)))
            craftingOpen = false;
        if (garageOpen && (selectedGarage == null || !selectedGarage.CanInteract(transform.position)))
            garageOpen = false;
        if (missionTerminalOpen && (selectedMissionTerminal == null || selectedMissionTerminal.Garage == null
            || !selectedMissionTerminal.Garage.CanInteractWithMissionTerminal(transform.position)))
            missionTerminalOpen = false;
        if (shuttleTerminalOpen && (selectedShuttlePort == null
            || !selectedShuttlePort.CanInteract(transform.position)))
            shuttleTerminalOpen = false;
        if (padTerminalOpen && (selectedPadTerminal == null || selectedPadTerminal.Garage == null
            || !selectedPadTerminal.Garage.CanInteractWithPadTerminal(selectedPadTerminal.PadIndex, transform.position)))
            padTerminalOpen = false;
        if (housingTerminalOpen && (selectedHousingTerminal == null
            || !selectedHousingTerminal.IsWithinRange(transform.position)))
            housingTerminalOpen = false;
        if (housingManagementOpen && (selectedHousingStructure == null
            || !selectedHousingStructure.IsWithinRange(transform.position)))
            housingManagementOpen = false;
        if (housingTileOpen && (selectedTileHouse == null || selectedTileHouse.FloorTilesLocked
            || !selectedTileHouse.ContainsPlayer(transform.position)))
        {
            housingTileOpen = false;
            if (selectedTileHouse != null && selectionOutline != null
                && selectedTileHouse.TryGetFloorTile(selectionOutline.Target, out _))
                selectionOutline.SetTarget(null);
        }
        if (housingLightOpen && (selectedLightHouse == null
            || !selectedLightHouse.ContainsPlayer(transform.position)))
            housingLightOpen = false;
        if (housingStorageOpen && (selectedStorageHouse == null || inventory == null
            || selectedStorageHouse.OwnerPlayerId != inventory.LocalPlayerId
            || !selectedStorageHouse.CanAccessStorageTerminal(selectedStorageTile, transform.position)))
            housingStorageOpen = false;
        UpdateFloorTileHighlight();

        if (radialMenuOpen && menuContext != MenuContext.UseItem && !IsWorldMenuTargetValid())
            CloseRadialMenu();

        // Check if radial menu should close due to mouse movement
        if (radialMenuOpen && radialBounds.width > 0)
        {
            Mouse inputMouse = Mouse.current;
            if (inputMouse != null)
            {
                Vector2 mousePosition = inputMouse.position.ReadValue();
                Vector2 guiPosition = new Vector2(mousePosition.x, Screen.height - mousePosition.y);
                
                if (!radialBounds.Contains(guiPosition))
                {
                    CloseRadialMenu();
                }
            }
        }

        Keyboard keyboard = Keyboard.current;
        if (keyboard != null)
        {
            if (keyboard.escapeKey.wasPressedThisFrame)
            {
                DidHandleEscapeThisFrame = placingHousingDeedSlot >= 0
                    || housingStorageOpen || housingLightOpen || housingTileOpen
                    || housingManagementOpen || housingTerminalOpen || characterSheetOpen
                    || missionTerminalOpen || padTerminalOpen || shuttleTerminalOpen
                    || garageOpen || craftingOpen || radialMenuOpen || inventoryOpen;
                if (placingHousingDeedSlot >= 0)
                {
                    placingHousingDeedSlot = -1;
                }
                else if (housingStorageOpen)
                {
                    housingStorageOpen = false;
                }
                else if (housingLightOpen)
                {
                    housingLightOpen = false;
                }
                else if (housingTileOpen)
                {
                    housingTileOpen = false;
                }
                else if (housingManagementOpen)
                {
                    housingManagementOpen = false;
                }
                else if (housingTerminalOpen)
                {
                    housingTerminalOpen = false;
                }
                else if (characterSheetOpen)
                {
                    characterSheetOpen = false;
                }
                else if (missionTerminalOpen)
                {
                    missionTerminalOpen = false;
                }
                else if (padTerminalOpen)
                {
                    padTerminalOpen = false;
                }
                else if (shuttleTerminalOpen)
                {
                    shuttleTerminalOpen = false;
                }
                else if (garageOpen)
                {
                    garageOpen = false;
                }
                else if (craftingOpen)
                {
                    craftingOpen = false;
                }
                else if (radialMenuOpen)
                {
                    CloseRadialMenu();
                }
                else
                {
                    inventoryOpen = false;
                }
                return;
            }

            if (keyboard.iKey.wasPressedThisFrame && !radialMenuOpen)
            {
                if (vehicleInteraction == null || !vehicleInteraction.IsRidingVehicle)
                {
                    inventoryOpen = !inventoryOpen;
                    Debug.Log($"Inventory toggled: {inventoryOpen}");
                }
            }

            if (keyboard.pKey.wasPressedThisFrame && !radialMenuOpen)
                characterSheetOpen = !characterSheetOpen;

        }

        Mouse mouse = Mouse.current;
        if (mouse == null) return;

        if (placingHousingDeedSlot >= 0 && mouse.leftButton.wasPressedThisFrame)
        {
            Vector2 mousePosition = mouse.position.ReadValue();
            Vector2 guiPosition = new Vector2(mousePosition.x, Screen.height - mousePosition.y);
            if (CreditsHudPanel.Contains(guiPosition)) return;
            if (mainCamera == null || !mainCamera.isActiveAndEnabled) mainCamera = Camera.main;
            if (mainCamera == null) return;
            Ray placementRay = mainCamera.ScreenPointToRay(mousePosition);
            int placementHitCount = Physics.RaycastNonAlloc(placementRay, raycastHits, 200f,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            int closestPlacementHit = -1;
            float closestPlacementDistance = float.MaxValue;
            for (int i = 0; i < placementHitCount; i++)
            {
                Transform hitTransform = raycastHits[i].collider.transform;
                if (hitTransform == transform || hitTransform.IsChildOf(transform)) continue;
                if (raycastHits[i].distance < closestPlacementDistance)
                {
                    closestPlacementHit = i;
                    closestPlacementDistance = raycastHits[i].distance;
                }
            }
            if (closestPlacementHit >= 0)
            {
                if (inventory != null)
                    inventory.RequestPlaceHousingDeed(
                        placingHousingDeedSlot, raycastHits[closestPlacementHit].point);
                placingHousingDeedSlot = -1;
            }
            return;
        }

        if (mouse.leftButton.wasPressedThisFrame)
        {
            Vector2 mousePosition = mouse.position.ReadValue();
            Vector2 guiPosition = new Vector2(mousePosition.x, Screen.height - mousePosition.y);
            if ((vehicleInteraction == null || !vehicleInteraction.IsVehicleMenuOpen)
                && (vehicleInteraction == null || !vehicleInteraction.IsPointerOverRiderControls(guiPosition))
                && (playerCombat == null || !playerCombat.IsPointerOverActionBar(guiPosition))
                && (playerHAM == null || !playerHAM.IsPointerOverHud(guiPosition))
                && !SceneLighting.IsPointerOverControls(guiPosition)
                && !(inventory != null && inventory.IsReady && CreditsHudPanel.Contains(guiPosition))
                && !(inventory != null && inventory.IsReady
                    && !string.IsNullOrEmpty(inventory.DeliveryMissionSummary)
                    && DeliveryMissionSummaryPanel.Contains(guiPosition))
                && !(characterSheetOpen
                    && UIDragManager.GetRect("character-sheet", CharacterSheetPanel).Contains(guiPosition))
                && !(inventoryOpen && UIDragManager.GetRect("player-inventory", InventoryPanel, 32f)
                    .Contains(guiPosition))
                && !(craftingOpen
                    && UIDragManager.GetRect("crafting-terminal", CraftingPanel).Contains(guiPosition))
                && !(garageOpen && UIDragManager.GetRect("garage-terminal", GaragePanel).Contains(guiPosition))
                && !(missionTerminalOpen
                    && UIDragManager.GetRect("mission-terminal", MissionPanel).Contains(guiPosition))
                && !(shuttleTerminalOpen
                    && UIDragManager.GetRect("shuttle-terminal", ShuttlePanel).Contains(guiPosition))
                && !(padTerminalOpen && UIDragManager.GetRect("pad-terminal", PadPanel).Contains(guiPosition))
                && !(housingTerminalOpen
                    && UIDragManager.GetRect("housing-terminal", HousingTerminalPanel).Contains(guiPosition))
                && !(housingManagementOpen
                    && UIDragManager.GetRect("housing-management", HousingManagementPanel).Contains(guiPosition))
                && !(housingTileOpen
                    && UIDragManager.GetRect("housing-floor-tile", HousingFloorTilePanel).Contains(guiPosition))
                && !(housingLightOpen
                    && UIDragManager.GetRect("housing-wall-light", HousingWallLightPanel).Contains(guiPosition))
                && !(housingStorageOpen
                    && UIDragManager.GetRect("housing-storage", HousingStoragePanel).Contains(guiPosition))
                && !(ownedInterior != null && HousingFloorLockButton.Contains(guiPosition))
                && !(ownedHouse != null && HousingManagementButton.Contains(guiPosition))
                && !(inventory != null && inventory.IsSurveyingToolActive
                    && UIDragManager.GetRect("survey-panel", SurveyPanel,
                        new Rect(0f, 0f, 22f, SurveyPanel.height)).Contains(guiPosition))
                && !(radialMenuOpen && radialBounds.Contains(guiPosition)))
            {
                SelectWorldTarget(mousePosition, guiPosition);
            }
        }

        if (isDraggingItem && !mouse.leftButton.isPressed)
        {
            isDraggingItem = false;
            draggedSlotIndex = -1;
            return;
        }

        // Cancel drag on right-click
        if (isDraggingItem && mouse.rightButton.wasPressedThisFrame)
        {
            isDraggingItem = false;
            draggedSlotIndex = -1;
            return;
        }
    }

    private void SelectWorldTarget(Vector2 mousePosition, Vector2 guiPosition)
    {
        if (mainCamera == null || !mainCamera.isActiveAndEnabled)
        {
            mainCamera = Camera.main;
        }

        if (mainCamera == null) return;

        Ray ray = mainCamera.ScreenPointToRay(mousePosition);
        RaycastHit[] targetHits = Physics.RaycastAll(
            ray,
            Mathf.Infinity,
            Physics.DefaultRaycastLayers,
            QueryTriggerInteraction.Collide);

        Collider closestCollider = null;
        float closestDistance = float.MaxValue;
        Collider closestVisibleCollider = null;
        float closestVisibleDistance = float.MaxValue;
        for (int i = 0; i < targetHits.Length; i++)
        {
            Collider hitCollider = targetHits[i].collider;
            if (hitCollider == null) continue;
            if (hitCollider.isTrigger && hitCollider.GetComponentInParent<NpcCombatant>() == null
                && hitCollider.GetComponentInParent<TerminalCombatTarget>() == null) continue;

            Transform hitTransform = hitCollider.transform;
            if (hitTransform == transform || hitTransform.IsChildOf(transform)) continue;
            if (targetHits[i].distance < closestDistance)
            {
                closestCollider = hitCollider;
                closestDistance = targetHits[i].distance;
            }
            HousingStructure hitHouse = hitCollider.GetComponentInParent<HousingStructure>();
            if ((hitHouse == null || !hitHouse.IsHiddenCutawayCollider(hitCollider))
                && targetHits[i].distance < closestVisibleDistance)
            {
                closestVisibleCollider = hitCollider;
                closestVisibleDistance = targetHits[i].distance;
            }
        }
        if (closestCollider != null && closestVisibleCollider != null)
        {
            HousingStructure hiddenHouse = closestCollider.GetComponentInParent<HousingStructure>();
            WorldPickup visiblePickup = closestVisibleCollider.GetComponentInParent<WorldPickup>();
            if (hiddenHouse != null && hiddenHouse.IsHiddenCutawayCollider(closestCollider)
                && hiddenHouse.ContainsPlayer(transform.position)
                && ((closestVisibleCollider.GetComponentInParent<HousingStructure>() == hiddenHouse
                    && (hiddenHouse.TryGetFloorTile(closestVisibleCollider.transform, out _)
                        || hiddenHouse.TryGetWallLight(closestVisibleCollider.transform, out _)
                        || hiddenHouse.TryGetStorageTerminal(closestVisibleCollider.transform, out _)))
                    || (visiblePickup != null && visiblePickup.CanBePickedUp
                        && hiddenHouse.ContainsPlayer(visiblePickup.transform.position))))
                closestCollider = closestVisibleCollider;
        }

        Transform target = null;
        if (closestCollider != null)
        {
            Vehicle vehicle = closestCollider.GetComponentInParent<Vehicle>();
            WorldPickup pickup = closestCollider.GetComponentInParent<WorldPickup>();
            GlowCube glowCube = closestCollider.GetComponentInParent<GlowCube>();
            CraftingTerminal terminal = closestCollider.GetComponentInParent<CraftingTerminal>();
            PowerCubeVendor vendor = closestCollider.GetComponentInParent<PowerCubeVendor>();
            ShuttlePort shuttlePort = closestCollider.GetComponentInParent<ShuttlePort>();
            GarageTerminal garage = closestCollider.GetComponentInParent<GarageTerminal>();
            HousingTerminal housingTerminal = closestCollider.GetComponentInParent<HousingTerminal>();
            HousingStructure housingStructure = closestCollider.GetComponentInParent<HousingStructure>();
            MissionTerminalMarker mission = closestCollider.GetComponentInParent<MissionTerminalMarker>();
            PadTerminalMarker padTerminal = closestCollider.GetComponentInParent<PadTerminalMarker>();
            CombatDummy dummy = closestCollider.GetComponentInParent<CombatDummy>();
            NpcCombatant npc = closestCollider.GetComponentInParent<NpcCombatant>();
            TerminalCombatTarget terminalTarget = closestCollider.GetComponentInParent<TerminalCombatTarget>();
            if (terminalTarget != null && terminalTarget.IsAvailable)
            {
                target = terminalTarget.transform;
            }
            else if (npc != null && npc.IsAvailable)
            {
                target = npc.transform;
            }
            else if (vehicle != null)
            {
                target = vehicle.transform;
            }
            else if (pickup != null && pickup.CanBePickedUp)
            {
                target = pickup.transform;
            }
            else if (glowCube != null && glowCube.CanToggle)
            {
                target = glowCube.transform;
            }
            else if (terminal != null && terminal.isActiveAndEnabled)
            {
                target = terminal.transform;
            }
            else if (housingTerminal != null && housingTerminal.isActiveAndEnabled)
            {
                target = housingTerminal.transform;
            }
            else if (housingStructure != null && housingStructure.isActiveAndEnabled)
            {
                if (housingStructure.TryGetStorageTerminal(closestCollider.transform, out int storageTile))
                {
                    if (inventory != null && housingStructure.OwnerPlayerId == inventory.LocalPlayerId
                        && housingStructure.CanAccessStorageTerminal(storageTile, transform.position))
                    {
                        selectedStorageHouse = housingStructure;
                        selectedStorageTile = storageTile;
                        housingStorageOpen = true;
                        housingTileOpen = false;
                        housingLightOpen = false;
                        inventory.RequestHousingStorage(housingStructure.StructureId, storageTile);
                        return;
                    }
                    target = closestCollider.transform;
                }
                else if (housingStructure.ContainsPlayer(transform.position)
                    && housingStructure.TryGetWallLight(closestCollider.transform, out int lightIndex))
                {
                    SelectHousingInteriorTarget(closestCollider.transform);
                    selectedLightHouse = housingStructure;
                    selectedWallLight = lightIndex;
                    housingLightOpen = true;
                    housingTileOpen = false;
                    return;
                }
                else if (housingStructure.ContainsPlayer(transform.position)
                    && housingStructure.TryGetFloorTile(closestCollider.transform, out int tileIndex))
                {
                    housingLightOpen = false;
                    if (housingStructure.FloorTilesLocked)
                    {
                        housingTileOpen = false;
                        if (selectionOutline != null) selectionOutline.SetTarget(null);
                        return;
                    }
                    SelectHousingInteriorTarget(closestCollider.transform);
                    selectedTileHouse = housingStructure;
                    selectedHouseTile = tileIndex;
                    housingTileOpen = true;
                    return;
                }
                // Walls, roof and other structure parts can't be selected from inside.
                else if (!housingStructure.ContainsPlayer(transform.position))
                    target = housingStructure.transform;
            }
            else if (vendor != null && vendor.isActiveAndEnabled)
            {
                target = vendor.transform;
            }
            else if (shuttlePort != null && shuttlePort.isActiveAndEnabled)
            {
                target = shuttlePort.transform;
            }
            else if (padTerminal != null && padTerminal.isActiveAndEnabled && padTerminal.Garage != null)
            {
                target = padTerminal.transform;
            }
            else if (mission != null && mission.isActiveAndEnabled && mission.Garage != null)
            {
                target = mission.transform;
            }
            else if (garage != null && garage.isActiveAndEnabled)
            {
                target = garage.transform;
            }
            else if (dummy != null && dummy.IsSpawned && !dummy.IsDefeated)
            {
                target = dummy.transform;
            }
        }

        housingTileOpen = false;
        housingLightOpen = false;
        HandleWorldTargetClick(target, guiPosition);
    }

    private void SelectHousingInteriorTarget(Transform target)
    {
        CloseRadialMenu();
        if (selectionOutline == null)
        {
            selectionOutline = GetComponent<SelectionOutline>();
            if (selectionOutline == null) selectionOutline = gameObject.AddComponent<SelectionOutline>();
        }
        selectionOutline.SetTarget(target);
    }

    private void HandleWorldTargetClick(Transform target, Vector2 guiPosition)
    {
        if (target != null && selectionOutline != null && target == selectionOutline.Target
            && target.gameObject.activeInHierarchy)
        {
            TryOpenInteractionMenu(target, guiPosition);
            return;
        }

        CloseRadialMenu();
        if (selectionOutline == null)
        {
            selectionOutline = GetComponent<SelectionOutline>();
            if (selectionOutline == null) selectionOutline = gameObject.AddComponent<SelectionOutline>();
        }

        selectionOutline.SetTarget(target);
    }

    private void OnGUI()
    {
        if (!IsOwner || (playerChat != null && playerChat.IsChatActive)) return;

        if (inventoryOpen && (vehicleInteraction == null || !vehicleInteraction.IsVehicleMenuOpen))
        {
            DrawInventory();
        }

        if (radialMenuOpen)
        {
            DrawRadialMenu();
        }

        if (craftingOpen) DrawCrafting();
        if (characterSheetOpen) DrawCharacterSheet();
        if (garageOpen) DrawGarage();
        if (missionTerminalOpen) DrawMissionTerminal();
        if (shuttleTerminalOpen) DrawShuttleTerminal();
        if (padTerminalOpen) DrawPadTerminal();
        if (housingTerminalOpen) DrawHousingTerminal();
        if (housingManagementOpen) DrawHousingManagement();
        if (housingTileOpen) DrawHousingFloorTile();
        if (housingLightOpen) DrawHousingWallLight();
        if (housingStorageOpen) DrawHousingStorage();
        if (ownedInterior != null && inventory != null
            && GUI.Button(HousingFloorLockButton, ownedInterior.FloorTilesLocked ? "Unlock floor tiles" : "Lock floor tiles"))
            inventory.RequestHousingFloorLock(ownedInterior.StructureId, !ownedInterior.FloorTilesLocked);
        if (ownedHouse != null && GUI.Button(HousingManagementButton,
            housingManagementOpen ? "Close house management" : "Open house management"))
        {
            if (housingManagementOpen) housingManagementOpen = false;
            else OpenHousingManagement(ownedHouse);
        }
        if (placingHousingDeedSlot >= 0)
            GUI.Box(new Rect((Screen.width - 500f) * 0.5f, 18f, 500f, 34f),
                "House placement: click clear, level ground within 25m. Esc cancels.");
        if (inventory != null && inventory.IsReady)
        {
            Rect creditsPanel = CreditsHudPanel;
            Color previousColor = GUI.color;
            GUI.color = Color.black;
            GUI.DrawTexture(creditsPanel, Texture2D.whiteTexture);
            GUI.color = previousColor;
            GUI.Label(creditsPanel, $"CREDITS: {inventory.Credits}", PlayerHAM.BarValueStyle);

            if (!string.IsNullOrEmpty(inventory.DeliveryMissionSummary))
            {
                GUI.Label(DeliveryMissionSummaryPanel, inventory.DeliveryMissionSummary);
            }
        }

        if (inventory != null && inventory.IsSurveyingToolActive)
            DrawSurveyPanel();
        if (inventory != null && !string.IsNullOrEmpty(inventory.StatusMessage))
        {
            Rect statusPanel = UIDragManager.GetRect("inventory-status",
                new Rect(12f, Screen.height - 42f, 360f, 28f), 28f);
            GUI.Label(statusPanel, inventory.StatusMessage);
        }
    }

    private static Rect CraftingPanel => new Rect((Screen.width - 500f) * 0.5f, 90f, 500f, 500f);
    private static Rect CharacterSheetPanel => new Rect((Screen.width - 360f) * 0.5f, 60f, 360f, 520f);
    private static Rect GaragePanel => new Rect((Screen.width - 300f) * 0.5f, 90f, 300f, 260f);
    private static Rect MissionPanel => new Rect((Screen.width - 360f) * 0.5f, 90f, 360f, 210f);
    private static Rect ShuttlePanel => new Rect((Screen.width - 360f) * 0.5f, 90f, 360f, 240f);
    private static Rect PadPanel => new Rect((Screen.width - 420f) * 0.5f, 90f, 420f, 300f);
    private static Rect HousingTerminalPanel => new Rect((Screen.width - 400f) * 0.5f, 90f, 400f, 250f);
    private static Rect HousingManagementPanel => new Rect((Screen.width - 400f) * 0.5f, 90f, 400f, 430f);
    private static Rect HousingFloorTilePanel => new Rect((Screen.width - 320f) * 0.5f, 90f, 320f, 170f);
    private static Rect HousingWallLightPanel => new Rect((Screen.width - 300f) * 0.5f, 90f, 300f, 110f);
    private static Rect HousingStoragePanel => new Rect((Screen.width - 600f) * 0.5f, 90f,
        600f, Mathf.Min(500f, Screen.height - 100f));
    private static Rect HousingFloorLockButton => new Rect(Mathf.Max(12f, Screen.width - 210f), 90f, 198f, 28f);
    private Rect HousingManagementButton => new Rect(Mathf.Max(12f, Screen.width - 210f),
        ownedInterior != null ? 122f : 90f, 198f, 28f);

    private void OpenHousingManagement(HousingStructure structure)
    {
        CloseRadialMenu();
        selectedHousingStructure = structure;
        housingDepositAmount = "1000";
        housingName = structure.HouseName;
        confirmHousingRemoval = false;
        housingPanelMessage = string.Empty;
        housingManagementOpen = true;
    }
    private static Rect CreditsHudPanel => UIDragManager.GetRect("credits-summary",
        new Rect(12f, 64f, PlayerHAM.CompactBarWidth, 24f), 24f);
    private static Rect DeliveryMissionSummaryPanel => UIDragManager.GetRect("delivery-summary",
        new Rect(CreditsHudPanel.xMax + 8f, CreditsHudPanel.y, 460f, CreditsHudPanel.height),
        CreditsHudPanel.height);

    internal void ReceivePadShips(ulong garageId, int padIndex, FixedString64Bytes[] ships, bool success)
    {
        if (padTerminalOpen && selectedPadTerminal != null && selectedPadTerminal.Garage != null
            && selectedPadTerminal.Garage.NetworkObjectId == garageId && selectedPadTerminal.PadIndex == padIndex)
        {
            storedShips = ships;
            storedShipsLoadFailed = !success;
        }
    }

    private void DrawHousingTerminal()
    {
        Rect panel = UIDragManager.GetRect("housing-terminal", HousingTerminalPanel);
        GUILayout.BeginArea(panel, GUI.skin.box);
        GUILayout.Label("Housing Terminal - House Deeds");
        GUILayout.Label("Deeds are added to your inventory. Use a deed to place it on clear, level ground.");
        for (int size = 0; size < 3; size++)
        {
            string sizeName = HousingTerminal.GetSizeName(size);
            int price = HousingTerminal.GetDeedPrice(size);
            int upkeep = HousingTerminal.GetDailyMaintenance(size);
            string priceLabel = price == 0 ? "Free" : $"{price:N0} credits";
            GUILayout.BeginHorizontal();
            GUILayout.Label($"{sizeName} house - {priceLabel} ({upkeep:N0}/day upkeep)");
            if (inventory != null && GUILayout.Button("Buy", GUILayout.Width(70f)))
                inventory.RequestHousingDeed(size);
            GUILayout.EndHorizontal();
        }
        if (GUILayout.Button("Close")) housingTerminalOpen = false;
        GUILayout.EndArea();
    }

    private HousingStructure highlightedTileHouse;

    private void UpdateFloorTileHighlight()
    {
        HousingStructure desired = housingTileOpen ? selectedTileHouse : null;
        if (highlightedTileHouse != null && highlightedTileHouse != desired)
            highlightedTileHouse.SetHighlightedTile(-1);
        highlightedTileHouse = desired;
        if (desired != null) desired.SetHighlightedTile(selectedHouseTile);
    }

    private void DrawHousingFloorTile()
    {
        if (selectedTileHouse == null) return;
        Rect panel = UIDragManager.GetRect("housing-floor-tile", HousingFloorTilePanel);
        GUILayout.BeginArea(panel, GUI.skin.box);
        GUILayout.Label($"Floor tile {selectedHouseTile % HousingStructure.FloorGridSize + 1},"
            + $"{selectedHouseTile / HousingStructure.FloorGridSize + 1}");
        if (selectedTileHouse.IsStorageTerminal(selectedHouseTile))
            GUILayout.Label("Storage Terminal installed.");
        else if (selectedTileHouse.IsFloorTileOccupied(selectedHouseTile))
            GUILayout.Label("MT-01 Medical Terminal installed.");
        else
        {
            GUILayout.Label("Only the house owner can build.");
            if (GUILayout.Button("Build MT-01 Medical Terminal - 1,000 credits") && inventory != null)
                inventory.RequestBuildHousingMedicalTerminal(selectedTileHouse.StructureId, selectedHouseTile);
            if (GUILayout.Button("Build Storage Terminal - 1,000 credits") && inventory != null)
                inventory.RequestBuildHousingStorageTerminal(selectedTileHouse.StructureId, selectedHouseTile);
        }
        if (GUILayout.Button("Close")) housingTileOpen = false;
        GUILayout.EndArea();
    }

    private void DrawHousingStorage()
    {
        if (selectedStorageHouse == null || inventory == null) return;
        Rect panel = UIDragManager.GetRect("housing-storage", HousingStoragePanel);
        GUILayout.BeginArea(panel, GUI.skin.box);
        GUILayout.Label("Storage Terminal - click a stack to transfer it");
        if (!inventory.HasHousingStorageSnapshot(selectedStorageHouse.StructureId, selectedStorageTile))
            GUILayout.Label("Loading storage...");
        else
        {
            GUILayout.BeginHorizontal();
            GUILayout.BeginVertical(GUILayout.Width(panel.width * 0.47f));
            GUILayout.Label($"Inventory ({inventory.Slots.Count}/{PlayerInventory.MaximumSlots})");
            housingStoragePlayerScroll = GUILayout.BeginScrollView(housingStoragePlayerScroll);
            for (int i = 0; i < inventory.Slots.Count; i++)
            {
                InventorySlot slot = inventory.Slots[i];
                if (GUILayout.Button($"{slot.ItemName} x{slot.Count}  >"))
                    inventory.RequestHousingStorageTransfer(selectedStorageHouse.StructureId, selectedStorageTile, i, true, slot);
            }
            GUILayout.EndScrollView();
            GUILayout.EndVertical();
            GUILayout.BeginVertical();
            GUILayout.Label($"Storage ({inventory.HousingStorageItems.Length}/{HousingStructure.StorageTerminalSlots})");
            housingStorageScroll = GUILayout.BeginScrollView(housingStorageScroll);
            for (int i = 0; i < inventory.HousingStorageItems.Length; i++)
            {
                InventorySlot slot = inventory.HousingStorageItems[i];
                if (GUILayout.Button($"<  {slot.ItemName} x{slot.Count}"))
                    inventory.RequestHousingStorageTransfer(selectedStorageHouse.StructureId, selectedStorageTile, i, false, slot);
            }
            GUILayout.EndScrollView();
            GUILayout.EndVertical();
            GUILayout.EndHorizontal();
        }
        if (GUILayout.Button("Close")) housingStorageOpen = false;
        GUILayout.EndArea();
    }

    private void DrawHousingWallLight()
    {
        if (selectedLightHouse == null) return;
        int brightness = selectedLightHouse.GetWallLightBrightness(selectedWallLight);
        Rect panel = UIDragManager.GetRect("housing-wall-light", HousingWallLightPanel);
        GUILayout.BeginArea(panel, GUI.skin.box);
        GUILayout.Label($"Wall light {selectedWallLight + 1} brightness: {brightness} / {HousingStructure.MaximumWallLightBrightness}");
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("-") && brightness > 0 && inventory != null)
            inventory.RequestHousingWallLight(selectedLightHouse.StructureId, selectedWallLight, brightness - 1);
        if (GUILayout.Button("+") && brightness < HousingStructure.MaximumWallLightBrightness && inventory != null)
            inventory.RequestHousingWallLight(selectedLightHouse.StructureId, selectedWallLight, brightness + 1);
        GUILayout.EndHorizontal();
        if (GUILayout.Button("Close")) housingLightOpen = false;
        GUILayout.EndArea();
    }

    private void DrawHousingManagement()
    {
        if (selectedHousingStructure == null) return;
        Rect panel = UIDragManager.GetRect("housing-management", HousingManagementPanel);
        GUILayout.BeginArea(panel, GUI.skin.box);
        GUILayout.Label(selectedHousingStructure.HouseName);
        GUILayout.Label($"Owner: {selectedHousingStructure.OwnerName ?? "Unknown"}");
        GUILayout.Label($"Access: {(selectedHousingStructure.IsPublic ? "Public" : "Private")}");
        if (GUILayout.Button(selectedHousingStructure.IsPublic ? "Make house private" : "Make house public")
            && inventory != null)
            inventory.RequestSetHousingPublic(selectedHousingStructure.StructureId,
                !selectedHousingStructure.IsPublic);
        GUILayout.Label($"Maintenance account: {selectedHousingStructure.Credits:N0} credits");
        GUILayout.Label($"Daily upkeep: {HousingTerminal.GetDailyMaintenance(selectedHousingStructure.Size):N0} credits");
        GUILayout.Label($"Condition: {100f - selectedHousingStructure.DamagePercent:0}%");
        GUILayout.Label("Only the owner can manage this house.");
        GUILayout.BeginHorizontal();
        GUILayout.Label("Deposit:");
        housingDepositAmount = GUILayout.TextField(housingDepositAmount, 10);
        if (GUILayout.Button("Add credits", GUILayout.Width(110f)) && inventory != null)
        {
            if (int.TryParse(housingDepositAmount, out int amount) && amount > 0)
            {
                housingPanelMessage = string.Empty;
                inventory.RequestDepositHousingCredits(selectedHousingStructure.StructureId, amount);
            }
            else
            {
                housingPanelMessage = "Enter a positive whole number.";
            }
        }
        if (GUILayout.Button("Withdraw", GUILayout.Width(90f)) && inventory != null)
        {
            if (int.TryParse(housingDepositAmount, out int amount) && amount > 0)
            {
                housingPanelMessage = string.Empty;
                inventory.RequestWithdrawHousingCredits(selectedHousingStructure.StructureId, amount);
            }
            else housingPanelMessage = "Enter a positive whole number.";
        }
        GUILayout.EndHorizontal();
        GUILayout.BeginHorizontal();
        housingName = GUILayout.TextField(housingName, 61);
        if (GUILayout.Button("Rename", GUILayout.Width(90f)) && inventory != null)
            inventory.RequestRenameHousing(selectedHousingStructure.StructureId, housingName);
        GUILayout.EndHorizontal();
        if (GUILayout.Button("Rotate 90 degrees") && inventory != null)
            inventory.RequestRotateHousing(selectedHousingStructure.StructureId);
        if (!confirmHousingRemoval)
        {
            if (GUILayout.Button("Remove house")) confirmHousingRemoval = true;
        }
        else
        {
            GUILayout.Label("Return the deed and maintenance balance? Stored items will be destroyed.");
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Confirm removal") && inventory != null)
            {
                inventory.RequestRemoveHousing(selectedHousingStructure.StructureId);
                confirmHousingRemoval = false;
            }
            if (GUILayout.Button("Cancel")) confirmHousingRemoval = false;
            GUILayout.EndHorizontal();
        }
        if (!string.IsNullOrEmpty(housingPanelMessage)) GUILayout.Label(housingPanelMessage);
        if (GUILayout.Button("Close")) housingManagementOpen = false;
        GUILayout.EndArea();
    }

    private void DrawPadTerminal()
    {
        if (selectedPadTerminal == null || selectedPadTerminal.Garage == null) return;
        GarageTerminal garage = selectedPadTerminal.Garage;
        int pad = selectedPadTerminal.PadIndex;
        string shipTypeName = GarageTerminal.GetAssetName(garage.PadAssetId(pad));
        Rect panel = UIDragManager.GetRect("pad-terminal", PadPanel);
        GUILayout.BeginArea(panel, GUI.skin.box);
        GUILayout.Label($"Starship Storage Terminal - {shipTypeName}");
        GUILayout.Label("Store your landed, unoccupied ship or recall one to this empty pad.");
        if (inventory != null && GUILayout.Button("Store landed starship"))
        {
            storedShips = null;
            storedShipsLoadFailed = false;
            inventory.RequestStorePadShip(garage, pad);
        }
        GUILayout.Label("Stored ships:");
        padScroll = GUILayout.BeginScrollView(padScroll);
        if (storedShipsLoadFailed) GUILayout.Label("Unable to load stored ships. Check the host log.");
        else if (storedShips == null) GUILayout.Label("Loading...");
        else if (storedShips.Length == 0) GUILayout.Label("No matching stored ships.");
        else
        {
            for (int i = 0; i < storedShips.Length; i++)
            {
                FixedString64Bytes id = storedShips[i];
                if (inventory != null && GUILayout.Button($"Recall {shipTypeName} #{i + 1}"))
                {
                    storedShips = null;
                    storedShipsLoadFailed = false;
                    inventory.RequestRecallPadShip(garage, pad, id);
                    break;
                }
            }
        }
        GUILayout.EndScrollView();
        if (GUILayout.Button("Close")) padTerminalOpen = false;
        GUILayout.EndArea();
    }

    private void DrawCharacterSheet()
    {
        PlayerIdentity identity = GetComponent<PlayerIdentity>();
        PlayerHAM ham = playerHAM != null ? playerHAM : GetComponent<PlayerHAM>();
        Rect panel = UIDragManager.GetRect("character-sheet", CharacterSheetPanel);
        GUILayout.BeginArea(panel, GUI.skin.box);
        GUILayout.Label("Character Sheet (P)");
        if (identity != null)
        {
            GUILayout.Label($"Name: {identity.PlayerName.Value}");
            GUILayout.Label($"Race: {identity.PlayerRace.Value}");
            GUILayout.Label($"Credits: {(inventory != null ? inventory.Credits : 0)}");
            GUILayout.Label($"Location: {transform.position.x:0}, {transform.position.y:0}, {transform.position.z:0}");
            GUILayout.Label($"Owned vehicles: {identity.OwnedVehicleCount}");
            if (ham != null)
                GUILayout.Label($"HAM: H {ham.Health:0}/100 | A {ham.Action:0}/100 | M {ham.Mind:0}/100");

            GUILayout.Space(6f);
            GUILayout.Label($"Inventory ({(inventory != null ? inventory.Slots.Count : 0)}/{PlayerInventory.MaximumSlots})");
            if (inventory != null)
            {
                for (int i = 0; i < inventory.Slots.Count; i++)
                {
                    InventorySlot slot = inventory.Slots[i];
                    GUILayout.Label($"  {slot.ItemName} x{slot.Count}");
                }
            }

            GUILayout.Space(6f);
            GUILayout.Label($"Skill points: {identity.SkillPoints.Value}/{PlayerIdentity.MaximumSkillPoints}");
            for (int i = 0; i < PlayerIdentity.AvailableSkillBoxes.Length; i++)
            {
                string skillBox = PlayerIdentity.AvailableSkillBoxes[i];
                if (identity.HasSkillBox(skillBox))
                    GUILayout.Label($"  {skillBox}");
                else if (GUILayout.Button($"Learn {skillBox} ({PlayerIdentity.SkillBoxCost} SP)"))
                    identity.RequestSkillBox(skillBox);
            }
        }
        else
            GUILayout.Label("Character identity unavailable.");
        if (GUILayout.Button("Close")) characterSheetOpen = false;
        GUILayout.EndArea();
    }

    private void DrawMissionTerminal()
    {
        Rect panel = UIDragManager.GetRect("mission-terminal", MissionPanel);
        GUILayout.BeginArea(panel, GUI.skin.box);
        GUILayout.Label("HM-77 Delivery");
        GUILayout.Label("Tow an empty HM-77 to the load tile, then deliver 1,000 units to the unload tile. Transfers take 20 seconds and pause if the HM-77 leaves.",
            new GUIStyle(GUI.skin.label) { wordWrap = true });
        GUILayout.Label("Reward: 1,000 credits. Missions end when you disconnect.");
        if (GUILayout.Button("Accept delivery") && inventory != null)
            inventory.RequestDeliveryMission();
        if (inventory != null && inventory.HasDeliveryMission && GUILayout.Button("Cancel delivery"))
            inventory.RequestCancelDelivery();
        if (GUILayout.Button("Close")) missionTerminalOpen = false;
        GUILayout.EndArea();
    }

    private void DrawShuttleTerminal()
    {
        if (selectedShuttlePort == null) return;
        Rect panel = UIDragManager.GetRect("shuttle-terminal", ShuttlePanel);
        GUILayout.BeginArea(panel, GUI.skin.box);
        GUILayout.Label($"{selectedShuttlePort.PortName} - Shuttle Tickets");
        string balance = inventory != null ? $"CREDITS: {inventory.Credits}" : string.Empty;
        Rect balanceRect = GUILayoutUtility.GetRect(new GUIContent(balance), GUI.skin.label,
            GUILayout.Width(PlayerHAM.CompactBarWidth), GUILayout.Height(24f));
        Color previousColor = GUI.color;
        GUI.color = Color.black;
        GUI.DrawTexture(balanceRect, Texture2D.whiteTexture);
        GUI.color = previousColor;
        GUI.Label(balanceRect, balance, PlayerHAM.BarValueStyle);
        GUILayout.Label(ScheduledShuttle.Instance != null
            ? ScheduledShuttle.Instance.GetPortStatus(selectedShuttlePort.PortIndex)
            : "Shuttle service unavailable.");
        if (inventory != null)
        {
            if (GUILayout.Button($"One-way ticket - {PlayerInventory.ShuttleOneWayFare} credits"))
                inventory.RequestShuttleTicket(selectedShuttlePort.PortIndex, false);
            if (GUILayout.Button($"Return ticket (2 rides) - {PlayerInventory.ShuttleReturnFare} credits"))
                inventory.RequestShuttleTicket(selectedShuttlePort.PortIndex, true);
            if (GUILayout.Button("Board shuttle (use a ticket)"))
                inventory.RequestBoardShuttle(selectedShuttlePort.PortIndex);
        }
        if (GUILayout.Button("Close")) shuttleTerminalOpen = false;
        GUILayout.EndArea();
    }

    private void DrawGarage()
    {
        Rect panel = UIDragManager.GetRect("garage-terminal", GaragePanel);
        GUILayout.BeginArea(panel, GUI.skin.box);
        bool starport = selectedGarage != null && selectedGarage.IsStarport;
        string[] assets = starport ? GarageTerminal.StarshipAssets : GarageTerminal.VehicleAssets;
        GUILayout.Label(starport ? "Spawn a starship" : "Spawn a vehicle");
        garageScroll = GUILayout.BeginScrollView(garageScroll);
        for (int i = 0; i < garageSpawnNames.Length; i++)
        {
            if (garageSpawnNames[i] == null)
                GUILayout.Label($"Unavailable: {assets[i]}");
            else if (GUILayout.Button(garageSpawnNames[i]) && inventory != null)
                inventory.RequestGarageVehicle(i, starport);
        }
        GUILayout.EndScrollView();
        if (GUILayout.Button("Close")) garageOpen = false;
        GUILayout.EndArea();
    }
    private static Rect SurveyPanel => new Rect(12f, Mathf.Max(12f, Screen.height - 132f),
        Mathf.Min(520f, Mathf.Max(0f, Screen.width - 24f)), 44f);

    private void DrawSurveyPanel()
    {
        Rect panel = UIDragManager.GetRect("survey-panel", SurveyPanel,
            new Rect(0f, 0f, 22f, SurveyPanel.height));
        GUI.Box(panel, string.Empty);
        GUI.Label(new Rect(panel.x + 24f, panel.y + 10f, panel.width - 126f, 24f), surveyMessage);
        if (!UIDragManager.IsLocked)
            GUI.Label(new Rect(panel.x + 2f, panel.y + 10f, 20f, 24f), "::");
        if (GUI.Button(new Rect(panel.xMax - 92f, panel.y + 7f, 82f, 30f), "Survey"))
            SurveyResources();
    }

    private void DrawCrafting()
    {
        Rect panel = UIDragManager.GetRect("crafting-terminal", CraftingPanel);
        GUI.Box(panel, "Crafting Terminal");
        GUILayout.BeginArea(new Rect(panel.x + 12, panel.y + 30, panel.width - 24, panel.height - 42));
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("Engine Cube")) SelectSchematic("engine");
        if (GUILayout.Button("Power Cube")) SelectSchematic("power");
        if (GUILayout.Button("Surveying Tool")) SelectSchematic("surveying_tool");
        GUILayout.EndHorizontal();
        if (selectedSchematic == null || inventory == null || !inventory.IsReady)
        {
            GUILayout.Label("Crafting schematic or inventory is unavailable.");
            if (GUILayout.Button("Close")) craftingOpen = false;
            GUILayout.EndArea();
            return;
        }
        GUILayout.Label($"{selectedSchematic.displayName}: {selectedSchematic.firstResourceCount} {selectedSchematic.firstResourceId} and "
            + $"{selectedSchematic.secondResourceCount} {selectedSchematic.secondResourceId}.");
        GUILayout.Label("Assembly: 90% success; failure consumes resources. Resource OQ and CD affect engine stats.");
        GUILayout.Label("Select one stack for each ingredient:");
        craftingScroll = GUILayout.BeginScrollView(craftingScroll, GUILayout.Height(180));
        if (inventory != null && inventory.IsReady)
        {
            for (int i = 0; i < inventory.Slots.Count; i++)
            {
                InventorySlot item = inventory.GetSlot(i);
                string id = item.ItemId.ToString();
                bool isPrototype = selectedSchematic.usesExperimentation && id == selectedSchematic.prototypeId;
                if (id != selectedSchematic.firstResourceId && id != selectedSchematic.secondResourceId
                    && !isPrototype) continue;
                bool selected = i == selectedMetal || i == selectedPetrochemicals || i == selectedPrototype;
                string details = isPrototype
                    ? $"Speed {item.Speed}%, points {item.ExperimentPoints}"
                    : id == "radioactive"
                        ? $"x{item.Count}, OQ {item.Quality}, PE {item.PotentialEnergy}, CR {item.ColdResistance}, "
                            + $"DR {item.DecayResistance}, ER {item.EntangleResistance}"
                        : $"x{item.Count}, OQ {item.Quality}, CD {item.Conductivity}";
                if (GUILayout.Button($"{(selected ? "* " : "")}{item.ItemName}: {details}"))
                {
                    if (id == selectedSchematic.firstResourceId) selectedMetal = i;
                    else if (id == selectedSchematic.secondResourceId) selectedPetrochemicals = i;
                    else selectedPrototype = i;
                }
            }
        }
        GUILayout.EndScrollView();
        if (GUILayout.Button("Assemble"))
        {
            inventory.RequestAssembly(selectedSchematic.schematicId, selectedMetal, selectedPetrochemicals);
            selectedMetal = selectedPetrochemicals = selectedPrototype = -1;
        }
        if (selectedSchematic.usesExperimentation)
        {
            GUILayout.Label("Select a prototype. Each experiment has a 75% chance of +4% speed; failure is -5%.");
            if (GUILayout.Button("Experiment (1 point)"))
                inventory.RequestExperiment(selectedSchematic.schematicId, selectedPrototype);
            if (GUILayout.Button($"Finish {selectedSchematic.displayName}"))
            {
                inventory.RequestFinishCraft(selectedSchematic.schematicId, selectedPrototype);
                selectedPrototype = -1;
            }
        }
        if (GUILayout.Button("Close")) craftingOpen = false;
        GUILayout.EndArea();
    }

    private void DrawInventory()
    {
        Debug.Log($"DrawInventory called. Inventory ready: {(inventory != null ? inventory.IsReady : false)}");
        Rect panel = UIDragManager.GetRect("player-inventory", InventoryPanel, 32f);
        EnsurePlayerInventoryStyles();
        GUI.Box(panel, "Inventory / Transfer (I)", playerInventoryPanelStyle);
        if (inventory == null || !inventory.IsReady)
        {
            GUI.Label(new Rect(panel.x + 12f, panel.y + 32f, 300f, 24f), "Loading inventory...");
            return;
        }

        if (selectedInventorySlot >= inventory.Slots.Count) selectedInventorySlot = -1;
        Rect itemTab = new Rect(panel.x + 12f, panel.y + 28f, 100f, 26f);
        Rect waypointTab = new Rect(panel.x + 118f, panel.y + 28f, 140f, 26f);
        if (GUI.Button(itemTab, "Items", playerInventoryControlStyle)) waypointTabSelected = false;
        if (GUI.Button(waypointTab, "Waypoints", playerInventoryControlStyle)) waypointTabSelected = true;
        DrawPlayerInventorySelection(waypointTabSelected ? waypointTab : itemTab);
        Rect viewport = new Rect(panel.x + 12f, panel.y + 62f,
            panel.width - 24f, panel.height - 74f);
        if (waypointTabSelected)
        {
            DrawWaypointInventory(viewport);
            return;
        }

        Rect content = new Rect(0f, 0f, GridColumns * (SlotSize + SlotSpacing) - SlotSpacing,
            4f * (SlotSize + SlotSpacing) - SlotSpacing);
        Vector2 guiMousePosition = Event.current.mousePosition;
        inventoryScrollPosition = GUI.BeginScrollView(viewport, inventoryScrollPosition, content);
        for (int i = 0; i < PlayerInventory.MaximumSlots; i++)
        {
            int column = i % GridColumns;
            int row = i / GridColumns;
            Rect slotRect = new Rect(
                column * (SlotSize + SlotSpacing),
                row * (SlotSize + SlotSpacing),
                SlotSize,
                SlotSize);

            if (i < inventory.Slots.Count)
            {
                InventorySlot slot = inventory.GetSlot(i);
                string itemId = slot.ItemId.ToString();
                string label = $"{slot.ItemName}\nx{slot.Count}"
                    + (itemId == "radioactive"
                        ? $"\nOQ {slot.Quality}\nPE {slot.PotentialEnergy}\nCR {slot.ColdResistance}"
                            + $"\nDR {slot.DecayResistance}\nER {slot.EntangleResistance}"
                        : IsResourceItem(itemId) ? $"\nOQ {slot.Quality}\nCD {slot.Conductivity}"
                            : slot.Quality > 0 ? $"\nQ{slot.Quality}" : "")
                    + (itemId == "power_cube" || itemId == "rechargeable_power_cube"
                        ? $"\n{Mathf.Max(0f, Vehicle.MaximumEnergy - slot.EnergyUsed):0}% energy" : "")
                    + (itemId == "engine_cube" || itemId == "engine_prototype" ? $"\n{slot.Speed}%" : "");
                
                if (!radialMenuOpen && !isDraggingItem && viewport.Contains(guiMousePosition)
                    && slotRect.Contains(Event.current.mousePosition)
                    && Event.current.type == EventType.MouseDown)
                {
                    if (Event.current.button == 0)
                    {
                        if (selectedInventorySlot == i)
                            OpenUseMenu(i, guiMousePosition);
                        else
                        {
                            selectedInventorySlot = i;
                            isDraggingItem = true;
                            draggedSlotIndex = i;
                        }
                        Event.current.Use();
                    }
                }
                GUI.Box(slotRect, label, playerInventoryControlStyle);
                if (i == selectedInventorySlot) DrawPlayerInventorySelection(slotRect);
            }
            else
            {
                GUI.Box(slotRect, string.Empty, playerInventoryControlStyle);
            }
        }
        GUI.EndScrollView();
        
        // Draw dragged item at mouse position
        if (isDraggingItem && draggedSlotIndex >= 0 && draggedSlotIndex < inventory.Slots.Count)
        {
            InventorySlot draggedSlot = inventory.GetSlot(draggedSlotIndex);
            Vector2 mousePos = Event.current.mousePosition;
            GUI.Box(new Rect(mousePos.x - SlotSize * 0.5f, mousePos.y - SlotSize * 0.5f, SlotSize, SlotSize),
                $"{draggedSlot.ItemName}\nx{draggedSlot.Count}", playerInventoryControlStyle);
        }
    }

    private void DrawWaypointInventory(Rect viewport)
    {
        const float rowHeight = 72f;
        const float rowSpacing = 6f;
        float contentHeight = Mathf.Max(viewport.height,
            inventory.Waypoints.Count * (rowHeight + rowSpacing));
        Rect content = new Rect(0f, 0f, Mathf.Max(0f, viewport.width - 16f), contentHeight);
        waypointScrollPosition = GUI.BeginScrollView(viewport, waypointScrollPosition, content);

        if (inventory.Waypoints.Count == 0)
        {
            GUI.Label(new Rect(8f, 8f, content.width - 16f, 32f),
                "No waypoints. Select a target and type /way.");
        }

        for (int i = 0; i < inventory.Waypoints.Count; i++)
        {
            WaypointData waypoint = inventory.Waypoints[i];
            Rect row = new Rect(0f, i * (rowHeight + rowSpacing), content.width, rowHeight);
            Rect selectButton = new Rect(row.x, row.y, Mathf.Max(0f, row.width - 74f), row.height);
            Rect deleteButton = new Rect(row.xMax - 68f, row.y + 20f, 68f, 30f);
            string activeMarker = i == inventory.SelectedWaypointIndex ? "ACTIVE  " : string.Empty;
            string scene = waypoint.Scene.IsEmpty ? "Unknown" : waypoint.Scene.ToString();
            string label = $"{activeMarker}{waypoint.Name}\nScene: {scene}\n"
                + $"X {waypoint.Position.x:0.0}  Z {waypoint.Position.z:0.0}";
            if (GUI.Button(selectButton, label, playerInventoryControlStyle))
                inventory.RequestSelectWaypoint(i);
            if (i == inventory.SelectedWaypointIndex) DrawPlayerInventorySelection(selectButton);
            if (GUI.Button(deleteButton, "Delete", playerInventoryControlStyle))
            {
                inventory.RequestDeleteWaypoint(i, waypoint);
                break;
            }
        }

        GUI.EndScrollView();
    }

    private static void EnsurePlayerInventoryStyles()
    {
        if (playerInventoryBackground == null)
            playerInventoryBackground = CreatePlayerInventoryBackground();
        if (playerInventoryPanelStyle != null && playerInventorySkin == GUI.skin) return;

        playerInventorySkin = GUI.skin;
        playerInventoryPanelStyle = CreatePlayerInventoryStyle(GUI.skin.box);
        playerInventoryControlStyle = CreatePlayerInventoryStyle(GUI.skin.button);
        playerInventoryControlStyle.fontSize = 11;
        playerInventoryControlStyle.wordWrap = true;
        playerInventoryControlStyle.alignment = TextAnchor.MiddleCenter;
        playerInventoryControlStyle.clipping = TextClipping.Clip;
    }

    private static GUIStyle CreatePlayerInventoryStyle(GUIStyle source)
    {
        GUIStyle style = new GUIStyle(source) { border = new RectOffset(8, 8, 8, 8) };
        GUIStyleState[] states =
        {
            style.normal, style.hover, style.active, style.focused,
            style.onNormal, style.onHover, style.onActive, style.onFocused
        };
        foreach (GUIStyleState state in states)
        {
            state.background = playerInventoryBackground;
#if UNITY_EDITOR
            state.scaledBackgrounds = System.Array.Empty<Texture2D>();
#endif
            state.textColor = Color.white;
        }
        return style;
    }

    private static Texture2D CreatePlayerInventoryBackground()
    {
        const int size = 32;
        Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            name = "Inventory Blue Glow",
            hideFlags = HideFlags.HideAndDontSave,
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear
        };
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                int distance = Mathf.Min(Mathf.Min(x, size - 1 - x), Mathf.Min(y, size - 1 - y));
                float glow = Mathf.Pow(Mathf.Clamp01(1f - distance / 7f), 2f);
                texture.SetPixel(x, y, new Color(0.02f * glow, 0.45f * glow, glow, 1f));
            }
        }
        texture.Apply();
        return texture;
    }

    private static void DrawPlayerInventorySelection(Rect rect)
    {
        if (Event.current.type != EventType.Repaint) return;
        const float thickness = 2f;
        Color previousColor = GUI.color;
        GUI.color = new Color(0.5f, 0.9f, 1f);
        GUI.DrawTexture(new Rect(rect.x, rect.y, rect.width, thickness), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(rect.x, rect.yMax - thickness, rect.width, thickness), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(rect.x, rect.y, thickness, rect.height), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(rect.xMax - thickness, rect.y, thickness, rect.height), Texture2D.whiteTexture);
        GUI.color = previousColor;
    }

    internal static GUIStyle InventorySlotStyle
    {
        get
        {
            if (inventorySlotStyle == null || inventorySkin != GUI.skin)
            {
                inventorySkin = GUI.skin;
                inventorySlotStyle = new GUIStyle(GUI.skin.button)
                {
                    fontSize = 11,
                    wordWrap = true,
                    alignment = TextAnchor.MiddleCenter,
                    clipping = TextClipping.Clip
                };
            }
            return inventorySlotStyle;
        }
    }

    internal static void DrawSelectedSlotBorder(Rect rect)
    {
        if (Event.current.type != EventType.Repaint) return;
        const float thickness = 3f;
        Color previousColor = GUI.color;
        GUI.color = Color.yellow;
        GUI.DrawTexture(new Rect(rect.x, rect.y, rect.width, thickness), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(rect.x, rect.yMax - thickness, rect.width, thickness), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(rect.x, rect.y, thickness, rect.height), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(rect.xMax - thickness, rect.y, thickness, rect.height), Texture2D.whiteTexture);
        GUI.color = previousColor;
    }

    private void DrawRadialMenu()
    {
        const float buttonWidth = 112f;
        const float buttonHeight = 34f;
        const float radius = 72f;
        Rect initialBounds = new Rect(radialCenter.x - 130f, radialCenter.y - 112f, 260f, 224f);
        radialBounds = UIDragManager.GetRect("radial-menu", initialBounds,
            new Rect(106f, 100f, 48f, 24f));
        Vector2 dragDelta = radialBounds.position - initialBounds.position;
        radialCenter += dragDelta;
        radialBounds.position = initialBounds.position + dragDelta;
        GUI.Box(radialBounds, string.Empty);
        if (!UIDragManager.IsLocked)
            GUI.Label(new Rect(radialCenter.x - 24f, radialCenter.y - 12f, 48f, 24f), "Move");

        bool canSplit = CanSplitSelectedStack;
        bool canCombine = CanCombineSelectedStacks;
        int splitActionIndex = canSplit ? 2 : -1;
        int combineActionIndex = canCombine ? 2 + (canSplit ? 1 : 0) : -1;
        int actionCount = menuContext == MenuContext.UseItem
            ? 3 + (canSplit ? 1 : 0) + (canCombine ? 1 : 0)
            : menuContext == MenuContext.PowerCubeVendor ? 3 : 2;
        for (int i = 0; i < actionCount; i++)
        {
            float angle = (-90f + i * 360f / actionCount) * Mathf.Deg2Rad;
            Vector2 buttonCenter = radialCenter + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
            Rect buttonRect = new Rect(
                buttonCenter.x - buttonWidth * 0.5f,
                buttonCenter.y - buttonHeight * 0.5f,
                buttonWidth,
                buttonHeight);
            string label = GetActionLabel(i, splitActionIndex, combineActionIndex);

            if (GUI.Button(buttonRect, label))
            {
                if (i == 0)
                {
                    ExecutePrimaryAction();
                }
                else if (menuContext == MenuContext.PowerCubeVendor && i == 1
                    && IsWorldMenuTargetValid() && inventory != null)
                {
                    inventory.RequestPowerCube(true);
                }
                else if (menuContext == MenuContext.UseItem && i == 1)
                {
                    ExecuteDropAction();
                }
                else if (menuContext == MenuContext.UseItem && i == splitActionIndex)
                {
                    ExecuteSplitAction();
                }
                else if (menuContext == MenuContext.UseItem && i == combineActionIndex)
                {
                    ExecuteCombineAction();
                }
                CloseRadialMenu();
            }
        }
    }

    private void TryOpenInteractionMenu(Transform target, Vector2 guiPosition)
    {
        TerminalCombatTarget terminalTarget = target.GetComponent<TerminalCombatTarget>();
        if (terminalTarget != null && (!terminalTarget.IsAvailable || terminalTarget.IsLightCube)) return;
        PadTerminalMarker pad = target.GetComponent<PadTerminalMarker>();
        if (pad != null && pad.Garage != null && pad.Garage.CanInteractWithPadTerminal(pad.PadIndex, transform.position))
        {
            CloseRadialMenu();
            selectedPadTerminal = pad;
            storedShips = null;
            storedShipsLoadFailed = false;
            padScroll = Vector2.zero;
            padTerminalOpen = true;
            if (inventory != null) inventory.RequestPadShips(pad.Garage, pad.PadIndex);
            return;
        }
        MissionTerminalMarker mission = target.GetComponent<MissionTerminalMarker>();
        if (mission != null && mission.Garage != null
            && mission.Garage.CanInteractWithMissionTerminal(transform.position))
        {
            CloseRadialMenu();
            selectedMissionTerminal = mission;
            missionTerminalOpen = true;
            return;
        }
        ShuttlePort shuttlePort = target.GetComponentInParent<ShuttlePort>();
        if (shuttlePort != null && shuttlePort.CanInteract(transform.position))
        {
            CloseRadialMenu();
            selectedShuttlePort = shuttlePort;
            shuttleTerminalOpen = true;
            return;
        }
        HousingTerminal housingTerminal = target.GetComponentInParent<HousingTerminal>();
        if (housingTerminal != null && housingTerminal.isActiveAndEnabled
            && housingTerminal.IsWithinRange(transform.position))
        {
            CloseRadialMenu();
            selectedHousingTerminal = housingTerminal;
            housingTerminalOpen = true;
            return;
        }
        GarageTerminal garage = target.GetComponentInParent<GarageTerminal>();
        if (garage != null && garage.CanInteract(transform.position))
        {
            CloseRadialMenu();
            selectedGarage = garage;
            garageSpawnNames = GarageTerminal.GetSpawnNames(garage.IsStarport);
            garageScroll = Vector2.zero;
            garageOpen = true;
            return;
        }
        CraftingTerminal terminal = target.GetComponentInParent<CraftingTerminal>();
        if (terminal != null && terminal.isActiveAndEnabled
            && IsWithinItemInteractionRange(transform.position, target.position)
            && terminal.IsWithinRange(transform.position))
        {
            CloseRadialMenu();
            selectedTerminal = terminal;
            SelectSchematic("engine");
            craftingOpen = true;
            return;
        }
        Vehicle vehicle = target.GetComponent<Vehicle>();
        if (vehicle != null && vehicle.isActiveAndEnabled && vehicleInteraction != null
            && (!vehicle.IsOccupied || (vehicleInteraction.TryGetRiddenVehicle(out Vehicle ridden) && ridden == vehicle))
            && vehicle.IsWithinRange(transform.position, ItemInteractionRange))
        {
            CloseRadialMenu();
            vehicleInteraction.OpenMenu(vehicle, guiPosition);
            return;
        }

        WorldPickup pickup = target.GetComponent<WorldPickup>();
        GlowCube glowCube = target.GetComponent<GlowCube>();
        PowerCubeVendor vendor = target.GetComponentInParent<PowerCubeVendor>();
        if (!IsWithinItemInteractionRange(transform.position, target.position)) return;
        if (pickup != null && pickup.CanBePickedUp)
        {
            selectedPickup = pickup;
            selectedGlowCube = null;
            menuContext = MenuContext.Pickup;
        }
        else if (glowCube != null && glowCube.CanToggle)
        {
            selectedPickup = null;
            selectedGlowCube = glowCube;
            menuContext = MenuContext.GlowCube;
        }
        else if (vendor != null && vendor.isActiveAndEnabled)
        {
            selectedPowerCubeVendor = vendor;
            menuContext = MenuContext.PowerCubeVendor;
        }
        else
        {
            return;
        }

        OpenRadialMenu(guiPosition);
    }

    private void SelectSchematic(string schematicId)
    {
        selectedSchematic = CraftingSchematic.LoadById(schematicId);
        if (selectedSchematic == null)
        {
            Debug.LogError($"Could not load the {schematicId} crafting schematic.", this);
            selectedSchematic = null;
        }

        selectedMetal = selectedPetrochemicals = selectedPrototype = -1;
    }

    private void SurveyResources()
    {
        if (inventory == null || !inventory.IsSurveyingToolActive) return;

        if (ResourceConcentrationGrid.Hotspots.Count == 0)
        {
            surveyMessage = "Survey: resource grid is not initialized.";
            return;
        }

        if (!ResourceConcentrationGrid.TryFindNearest(transform.position, 80f,
            out ResourceConcentrationGrid.Hotspot hotspot, out float distance))
        {
            surveyMessage = "Survey: no resource hotspots detected nearby.";
            return;
        }

        surveyMessage = $"Survey: {hotspot.DisplayName} {hotspot.Concentration}% at {distance:0}m"
            + $" | OQ {hotspot.OverallQuality}"
            + (hotspot.ResourceId == "radioactive"
                ? $" | PE {hotspot.PotentialEnergy} | CR {hotspot.ColdResistance}"
                    + $" | DR {hotspot.DecayResistance} | ER {hotspot.EntangleResistance}"
                : $" | CD {hotspot.Conductivity}");
    }

    private static bool IsResourceItem(string itemId)
    {
        return itemId == "metal" || itemId == "petrochemicals"
            || itemId == "radioactive";
    }

    private bool IsWorldMenuTargetValid()
    {
        if (menuContext == MenuContext.Pickup)
            return selectedPickup != null && selectedPickup.CanBePickedUp
                && IsWithinItemInteractionRange(transform.position, selectedPickup.transform.position);
        if (menuContext == MenuContext.GlowCube)
            return selectedGlowCube != null && selectedGlowCube.CanToggle
                && IsWithinItemInteractionRange(transform.position, selectedGlowCube.transform.position);
        if (menuContext == MenuContext.PowerCubeVendor)
            return selectedPowerCubeVendor != null && selectedPowerCubeVendor.CanInteract(transform.position);
        return false;
    }

    private void OpenUseMenu(int slotIndex, Vector2 guiPosition)
    {
        selectedSlot = slotIndex;
        menuContext = MenuContext.UseItem;
        selectedPickup = null;
        selectedGlowCube = null;
        OpenRadialMenu(guiPosition);
    }

    private void OpenRadialMenu(Vector2 guiPosition)
    {
        radialCenter = new Vector2(
            Mathf.Clamp(guiPosition.x, 130f, Screen.width - 130f),
            Mathf.Clamp(guiPosition.y, 112f, Screen.height - 112f));
        radialMenuOpen = true;
    }

    private string GetActionLabel(int index, int splitActionIndex, int combineActionIndex)
    {
        if (menuContext == MenuContext.Pickup)
        {
            return index == 0 ? "Pick up" : "Cancel";
        }

        if (menuContext == MenuContext.GlowCube)
        {
            if (index != 0) return "Cancel";
            return selectedGlowCube != null && selectedGlowCube.IsOn ? "Turn off" : "Turn on";
        }

        if (menuContext == MenuContext.PowerCubeVendor)
            return index == 0 ? "Free Power Cube" : index == 1 ? "Rechargeable" : "Cancel";

        if (index == 0)
        {
            if (menuContext == MenuContext.UseItem && inventory != null
                && selectedSlot >= 0 && selectedSlot < inventory.Slots.Count)
            {
                string itemId = inventory.GetSlot(selectedSlot).ItemId.ToString();
                if (HousingTerminal.TryGetSizeForDeedId(itemId, out _)) return "Place house";
                if (itemId == "surveying_tool")
                    return inventory.IsSurveyingToolActive ? "Deactivate" : "Activate";
            }
            return "Use";
        }
        if (index == 1) return "Drop stack";
        if (index == splitActionIndex) return "Split stack";
        if (index == combineActionIndex) return "Combine matching";
        return "Cancel";
    }

    private bool CanSplitSelectedStack
    {
        get
        {
            return menuContext == MenuContext.UseItem
                && inventory != null
                && inventory.IsReady
                && selectedSlot >= 0
                && selectedSlot < inventory.Slots.Count
                && inventory.GetSlot(selectedSlot).Count > 1;
        }
    }

    private bool CanCombineSelectedStacks
    {
        get
        {
            if (menuContext != MenuContext.UseItem || inventory == null
                || !inventory.IsReady || selectedSlot < 0 || selectedSlot >= inventory.Slots.Count)
            {
                return false;
            }

            InventorySlot selectedItem = inventory.GetSlot(selectedSlot);
            int matchingStackCount = 0;
            int totalCount = 0;
            for (int i = 0; i < inventory.Slots.Count; i++)
            {
                InventorySlot slot = inventory.GetSlot(i);
                if (!PlayerInventory.SameItem(slot, selectedItem)) continue;
                matchingStackCount++;
                totalCount += slot.Count;
            }

            if (matchingStackCount < 2) return false;

            int remainingCount = totalCount;
            for (int i = 0; i < inventory.Slots.Count; i++)
            {
                InventorySlot slot = inventory.GetSlot(i);
                if (!PlayerInventory.SameItem(slot, selectedItem)) continue;

                int expectedCount = Mathf.Min(remainingCount, PlayerInventory.MaximumStackSize);
                if (slot.Count != expectedCount) return true;
                remainingCount -= expectedCount;
            }

            return false;
        }
    }

    private void ExecutePrimaryAction()
    {
        if (menuContext == MenuContext.Pickup && selectedPickup != null)
        {
            if (inventory != null)
            {
                inventory.RequestPickup(selectedPickup.PickupId);
            }
        }
        else if (menuContext == MenuContext.UseItem)
        {
            if (inventory != null)
            {
                if (selectedSlot >= 0 && selectedSlot < inventory.Slots.Count
                    && HousingTerminal.TryGetSizeForDeedId(
                        inventory.GetSlot(selectedSlot).ItemId.ToString(), out _))
                {
                    placingHousingDeedSlot = selectedSlot;
                    inventoryOpen = false;
                    housingTerminalOpen = false;
                    housingManagementOpen = false;
                    craftingOpen = false;
                    garageOpen = false;
                    missionTerminalOpen = false;
                    shuttleTerminalOpen = false;
                    padTerminalOpen = false;
                }
                else
                {
                    inventory.RequestUse(selectedSlot);
                }
            }
        }
        else if (menuContext == MenuContext.GlowCube && selectedGlowCube != null)
        {
            SetGlowServerRpc(selectedGlowCube.CubeId, !selectedGlowCube.IsOn);
        }
        else if (menuContext == MenuContext.PowerCubeVendor && IsWorldMenuTargetValid() && inventory != null)
        {
            inventory.RequestPowerCube();
        }
    }

    private void ExecuteDropAction()
    {
        if (inventory != null)
        {
            inventory.RequestDrop(selectedSlot);
        }
    }

    private void ExecuteSplitAction()
    {
        if (inventory != null)
        {
            inventory.RequestSplit(selectedSlot);
        }
    }

    private void ExecuteCombineAction()
    {
        if (inventory != null)
        {
            inventory.RequestCombine(selectedSlot);
        }
    }

    [ServerRpc]
    private void SetGlowServerRpc(string cubeId, bool isOn, ServerRpcParams rpcParams = default)
    {
        if (rpcParams.Receive.SenderClientId != OwnerClientId) return;

        GlowCube glowCube = FindGlowCube(cubeId);
        if (glowCube == null || !glowCube.CanToggle) return;
        if (!IsWithinItemInteractionRange(transform.position, glowCube.transform.position)) return;

        glowCube.SetGlow(isOn);
        SetGlowClientRpc(cubeId, isOn);
    }

    [ClientRpc]
    private void SetGlowClientRpc(string cubeId, bool isOn)
    {
        GlowCube[] glowCubes = FindObjectsByType<GlowCube>(FindObjectsInactive.Include);
        for (int i = 0; i < glowCubes.Length; i++)
        {
            if (glowCubes[i].CubeId == cubeId)
            {
                glowCubes[i].SetGlow(isOn);
            }
        }
    }

    private static GlowCube FindGlowCube(string cubeId)
    {
        GlowCube[] glowCubes = FindObjectsByType<GlowCube>(FindObjectsInactive.Include);
        for (int i = 0; i < glowCubes.Length; i++)
        {
            if (glowCubes[i].CubeId == cubeId)
            {
                return glowCubes[i];
            }
        }

        return null;
    }

    private void CloseRadialMenu()
    {
        radialMenuOpen = false;
        selectedPickup = null;
        selectedGlowCube = null;
        selectedPowerCubeVendor = null;
    }
}
