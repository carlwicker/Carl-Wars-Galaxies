using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(PlayerInteraction), typeof(PlayerInventory))]
public sealed class VehicleInteraction : NetworkBehaviour
{
    private const float InteractionRange = 5f;
    private readonly NetworkVariable<ulong> mountedVehicleId = new NetworkVariable<ulong>(Vehicle.NoRider);
    private PlayerInventory inventory;
    private PlayerInteraction playerInteraction;
    private PlayerChat playerChat;
    private PlayerMovement playerMovement;
    private Vehicle selectedVehicle;
    private bool menuOpen;
    private bool inventoryOpen;
    private bool communicationsOpen;
    public bool DidHandleEscapeThisFrame { get; private set; }
    private string communicationsStatus = "Contact the starport to request a landing pad.";
    private InventorySlot[] cargoToDestroy;
    private int selectedPlayerSlot = -1;
    private string status = string.Empty;
    private float statusUntil;
    private Vector2 menuPosition;
    private Vector2 playerScrollPosition;
    private Vector2 cargoScrollPosition;
    private bool visualRaised;
    private ulong lastDrivingVehicleId = Vehicle.NoRider;
    private bool lastBraking;
    private bool lastReversing;

    public bool IsRidingVehicle => mountedVehicleId.Value != Vehicle.NoRider;
    public bool IsVehicleMenuOpen => menuOpen || inventoryOpen || communicationsOpen;
    private static Rect RiderControlsPanel => UIDragManager.GetRect("vehicle-controls",
        new Rect(Mathf.Max(12f, Screen.width - 210f), 100f, 198f, 116f),
        new Rect(0f, 0f, 24f, 116f));
    private static Rect RiderInventoryButton => new Rect(RiderControlsPanel.x + 28f, RiderControlsPanel.y,
        170f, 26f);
    private static Rect RiderTransferButton => new Rect(RiderControlsPanel.x + 28f, RiderControlsPanel.y + 30f,
        170f, 26f);
    private static Rect RiderWarningButton => new Rect(RiderControlsPanel.x + 28f, RiderControlsPanel.y + 60f,
        170f, 26f);
    private static Rect RiderCommunicationsButton => new Rect(RiderControlsPanel.x + 28f,
        RiderControlsPanel.y + 90f, 170f, 26f);
    private static Rect CommunicationsPanel => new Rect(Mathf.Max(0f, Screen.width - 332f),
        Mathf.Min(220f, Mathf.Max(0f, Screen.height - 190f)), 320f, 180f);

    internal bool IsPointerOverRiderControls(Vector2 position)
    {
        return IsRidingVehicle && !playerInteraction.IsCombatInputBlocked
            && (RiderInventoryButton.Contains(position) || RiderTransferButton.Contains(position)
                || (TryGetRiddenVehicle(out Vehicle vehicle) && vehicle.CanToggleWarningLights
                    && RiderWarningButton.Contains(position))
                || (TryGetRiddenVehicle(out Vehicle ship) && ship.IsStarship
                    && RiderCommunicationsButton.Contains(position)));
    }

    public bool TryGetRiddenVehicle(out Vehicle vehicle)
    {
        return TryGetVehicle(mountedVehicleId.Value, out vehicle);
    }

    private void Awake()
    {
        inventory = GetComponent<PlayerInventory>();
        playerInteraction = GetComponent<PlayerInteraction>();
        playerChat = GetComponent<PlayerChat>();
        playerMovement = GetComponent<PlayerMovement>();
    }

    public override void OnNetworkSpawn()
    {
        mountedVehicleId.OnValueChanged += OnMountedVehicleChanged;
    }

    public override void OnNetworkDespawn()
    {
        mountedVehicleId.OnValueChanged -= OnMountedVehicleChanged;
        lastDrivingVehicleId = Vehicle.NoRider;
        if (IsServer)
        {
            foreach (GarageTerminal garage in FindObjectsByType<GarageTerminal>())
                if (garage.IsSpawned && garage.IsStarport)
                    garage.ForgetLandingClearancePlayer(NetworkObjectId);
            if (TryGetVehicle(mountedVehicleId.Value, out Vehicle vehicle))
                vehicle.Dismount(playerInteraction);
        }
        if (visualRaised) playerInteraction.SetVehicleRiderHeight(0f);
    }

    private void OnMountedVehicleChanged(ulong previous, ulong current)
    {
        lastDrivingVehicleId = Vehicle.NoRider;
        communicationsStatus = "Contact the starport to request a landing pad.";
    }

    internal void ShowLocalStatus(string message)
    {
        status = message;
        statusUntil = Time.unscaledTime + 4f;
    }

    internal void ReportDrivingState(Vehicle vehicle, bool braking, bool reversing)
    {
        if (!IsSpawned || !IsOwner || vehicle == null || !IsRiding(vehicle)) return;
        ulong id = vehicle.NetworkObjectId;
        if (id == lastDrivingVehicleId && braking == lastBraking && reversing == lastReversing) return;
        lastDrivingVehicleId = id;
        lastBraking = braking;
        lastReversing = reversing;
        SetDrivingStateServerRpc(id, braking, reversing);
    }

    [ServerRpc]
    private void SetDrivingStateServerRpc(ulong id, bool braking, bool reversing,
        ServerRpcParams rpcParams = default)
    {
        if (rpcParams.Receive.SenderClientId != OwnerClientId || mountedVehicleId.Value != id
            || !TryGetVehicle(id, out Vehicle vehicle)) return;
        vehicle.SetDrivingState(NetworkObjectId, braking, reversing);
    }

    private void Update()
    {
        DidHandleEscapeThisFrame = false;
        if (!IsOwner) return;
        if (playerChat != null && playerChat.IsExitMenuOpen) return;
        if (playerChat != null && playerChat.IsChatActive)
        {
            menuOpen = false;
            inventoryOpen = false;
            communicationsOpen = false;
            return;
        }

        if (communicationsOpen && (!TryGetRiddenVehicle(out Vehicle communicatingShip) || !communicatingShip.IsStarship))
            communicationsOpen = false;
        if ((menuOpen || inventoryOpen) && (selectedVehicle == null || !selectedVehicle.isActiveAndEnabled
            || (!IsRiding(selectedVehicle)
                && !selectedVehicle.IsWithinRange(transform.position, PlayerInteraction.ItemInteractionRange))))
        {
            menuOpen = false;
            inventoryOpen = false;
            selectedPlayerSlot = -1;
        }

        Keyboard keyboard = Keyboard.current;
        if (keyboard == null) return;
        if (keyboard.fKey.wasPressedThisFrame && IsRidingVehicle)
            DismountServerRpc();
        else if (keyboard.fKey.wasPressedThisFrame && !IsRidingVehicle && !playerInteraction.IsCombatInputBlocked
            && TryGetNearbyVehicle(out Vehicle nearbyVehicle))
            MountServerRpc(nearbyVehicle.NetworkObjectId);
        else if (keyboard.tKey.wasPressedThisFrame && TryGetRiddenVehicle(out Vehicle riddenVehicle))
            SetPowerServerRpc(riddenVehicle.NetworkObjectId, !riddenVehicle.IsOn);
        else if (keyboard.iKey.wasPressedThisFrame && TryGetRiddenVehicle(out Vehicle inventoryVehicle))
            HandleRiddenInventoryKey(inventoryVehicle);
        else if (keyboard.lKey.wasPressedThisFrame && IsRidingVehicle)
            ToggleHeadlightsServerRpc(mountedVehicleId.Value);
        else if (keyboard.cKey.wasPressedThisFrame
            && (communicationsOpen || !playerInteraction.IsCombatInputBlocked)
            && TryGetRiddenVehicle(out Vehicle communicationsShip) && communicationsShip.IsStarship)
            communicationsOpen = !communicationsOpen;
        if (keyboard.pKey.wasPressedThisFrame) communicationsOpen = false;
        if (keyboard.escapeKey.wasPressedThisFrame)
        {
            DidHandleEscapeThisFrame = menuOpen || inventoryOpen || communicationsOpen;
            menuOpen = false;
            inventoryOpen = false;
            communicationsOpen = false;
            selectedPlayerSlot = -1;
        }
    }

    private void LateUpdate()
    {
        if (!IsSpawned) return;
        if (!IsRidingVehicle && visualRaised)
        {
            playerInteraction.SetVehicleRiderHeight(0f);
            visualRaised = false;
        }
        else if (TryGetVehicle(mountedVehicleId.Value, out Vehicle vehicle))
        {
            playerInteraction.SetVehicleRiderHeight(vehicle.RiderHeight);
            visualRaised = true;
        }
    }

    public void OpenMenu(Vehicle vehicle, Vector2 position)
    {
        if (!IsOwner || vehicle == null || !vehicle.isActiveAndEnabled
            || (!IsRiding(vehicle) && !vehicle.IsWithinRange(transform.position, PlayerInteraction.ItemInteractionRange))) return;
        playerInteraction.SetPlayerInventoryOpen(false);
        selectedVehicle = vehicle;
        menuPosition = position;
        inventoryOpen = false;
        communicationsOpen = false;
        menuOpen = true;
        cargoToDestroy = null;
        selectedPlayerSlot = -1;
    }

    private void OnGUI()
    {
        if (!IsOwner || (playerChat != null && playerChat.IsChatActive)) return;
        if (menuOpen && selectedVehicle != null) DrawMenu();
        if (inventoryOpen && selectedVehicle != null) DrawInventory();
        if (IsRidingVehicle && TryGetRiddenVehicle(out Vehicle riddenVehicle))
        {
            if (!UIDragManager.IsLocked)
                GUI.Box(new Rect(RiderControlsPanel.x, RiderControlsPanel.y, 24f, RiderControlsPanel.height), "::");
            if (!playerInteraction.IsCombatInputBlocked)
            {
                if (GUI.Button(RiderInventoryButton, "Player inventory")) OpenPlayerInventory();
                if (GUI.Button(RiderTransferButton, "Transfer items")) OpenVehicleInventory(riddenVehicle);
                string lightLabel = riddenVehicle.IsStarship ? "Navigation lights" : "Warning lights";
                if (riddenVehicle.CanToggleWarningLights
                    && GUI.Button(RiderWarningButton,
                        $"{lightLabel} {(riddenVehicle.WarningLightsOn ? "off" : "on")}"))
                    ToggleWarningLightsServerRpc(riddenVehicle.NetworkObjectId);
                if (riddenVehicle.IsStarship && GUI.Button(RiderCommunicationsButton, "Communications (C)"))
                    communicationsOpen = true;
            }
            Rect drivingHelp = UIDragManager.GetRect("vehicle-driving-help",
                new Rect(12f, Screen.height - 72f, 650f, 28f), 28f);
            GUI.Label(drivingHelp,
                riddenVehicle.IsOn && riddenVehicle.IsStarship
                    ? "W/S drive, A/D steer, Q/E turn, Shift up, Ctrl down, F exit on ground, I cargo, T power"
                    : riddenVehicle.IsOn ? "Driving: W forward, S reverse, A/D steer, Q/E turn, I inventory, T power, L lights, F dismount"
                    : "Vehicle off: I inventory, T power, L lights, F dismount");
        }
        if (communicationsOpen) DrawCommunications();
        if (Time.unscaledTime < statusUntil)
            GUI.Label(UIDragManager.GetRect("vehicle-status",
                new Rect(12f, Screen.height - 105f, 600f, 28f), 28f), status);
    }

    private void DrawCommunications()
    {
        Rect panel = UIDragManager.GetRect("communications-panel", CommunicationsPanel);
        GUILayout.BeginArea(panel, GUI.skin.box);
        GUILayout.Label("Communications");
        GUILayout.Label(communicationsStatus, new GUIStyle(GUI.skin.label) { wordWrap = true });
        if (GUILayout.Button("Request starport landing pad"))
        {
            communicationsStatus = "Contacting starport...";
            communicationsOpen = false;
            RequestLandingClearanceServerRpc(false);
        }
        if (TryGetRiddenVehicle(out Vehicle ship)
            && FindNearestStarport(ship) is GarageTerminal starport
            && starport.HasShipLandingClearance(ship.NetworkObjectId, NetworkObjectId)
            && GUILayout.Button("Request a different landing pad"))
        {
            communicationsStatus = "Contacting starport...";
            communicationsOpen = false;
            RequestLandingClearanceServerRpc(true);
        }
        if (GUILayout.Button("Close")) communicationsOpen = false;
        GUILayout.EndArea();
    }

    [ServerRpc]
    private void RequestLandingClearanceServerRpc(bool different, ServerRpcParams rpcParams = default)
    {
        if (rpcParams.Receive.SenderClientId != OwnerClientId) return;
        if (inventory == null || !inventory.IsReady || !TryGetRiddenVehicle(out Vehicle ship)
            || !ship.IsSpawned || !ship.IsReady || !ship.IsStarship || !ship.IsOccupied
            || !ship.CanTransferItems(NetworkObjectId))
        {
            SendLandingClearanceResponse("You must be piloting a ready starship to request clearance.");
            return;
        }
        GarageTerminal closest = FindNearestStarport(ship);
        if (closest == null)
        {
            SendLandingClearanceResponse("No starport is available.");
            return;
        }
        closest.TryRequestLandingClearance(ship, NetworkObject, different, out string message);
        SendLandingClearanceResponse(message);
    }

    private static GarageTerminal FindNearestStarport(Vehicle ship)
    {
        GarageTerminal closest = null;
        float distance = float.PositiveInfinity;
        foreach (GarageTerminal candidate in FindObjectsByType<GarageTerminal>())
        {
            if (!candidate.IsSpawned || !candidate.isActiveAndEnabled || !candidate.IsStarport) continue;
            float candidateDistance = (candidate.transform.position - ship.transform.position).sqrMagnitude;
            if (candidateDistance >= distance) continue;
            distance = candidateDistance;
            closest = candidate;
        }
        return closest;
    }

    internal void SendLandingClearanceResponse(string message)
    {
        if (!IsServer) return;
        LandingClearanceResponseClientRpc(new FixedString128Bytes(message), OwnerRpcParams());
    }

    [ClientRpc]
    private void LandingClearanceResponseClientRpc(FixedString128Bytes message, ClientRpcParams clientRpcParams = default)
    {
        communicationsStatus = message.ToString();
        ShowLocalStatus(communicationsStatus);
    }

    private void DrawMenu()
    {
        Rect panel = UIDragManager.GetRect("vehicle-menu", new Rect(
            Mathf.Clamp(menuPosition.x, 0f, Mathf.Max(0f, Screen.width - 200f)),
            Mathf.Clamp(menuPosition.y, 0f, Mathf.Max(0f, Screen.height - 260f)),
            200f, 260f));
        GUILayout.BeginArea(panel, GUI.skin.box);
        GUILayout.Label(selectedVehicle.VehicleName);
        if (cargoToDestroy != null)
        {
            GUILayout.Label("Permanently destroy all cargo? Any active delivery will fail.",
                new GUIStyle(GUI.skin.label) { wordWrap = true });
            if (GUILayout.Button("Confirm destroy load"))
            {
                DestroyCargoServerRpc(selectedVehicle.NetworkObjectId, cargoToDestroy);
                cargoToDestroy = null;
                menuOpen = false;
            }
            if (GUILayout.Button("Cancel")) cargoToDestroy = null;
            GUILayout.EndArea();
            return;
        }
        if (selectedVehicle.IsFreightBarge)
        {
            bool wasEnabled = GUI.enabled;
            GUI.enabled = wasEnabled && selectedVehicle.Cargo.Count > 0;
            if (GUILayout.Button("Destroy load"))
            {
                cargoToDestroy = new InventorySlot[selectedVehicle.Cargo.Count];
                for (int i = 0; i < cargoToDestroy.Length; i++)
                    cargoToDestroy[i] = selectedVehicle.Cargo[i];
            }
            GUI.enabled = wasEnabled;
        }
        if (!selectedVehicle.IsFreightBarge && (!IsRidingVehicle || selectedVehicle.NetworkObjectId == mountedVehicleId.Value)
            && GUILayout.Button(selectedVehicle.IsOn ? "Turn off" : "Turn on"))
        {
            SetPowerServerRpc(selectedVehicle.NetworkObjectId, !selectedVehicle.IsOn);
            menuOpen = false;
        }
        if (!selectedVehicle.IsFreightBarge && (!IsRidingVehicle || selectedVehicle.NetworkObjectId == mountedVehicleId.Value)
            && GUILayout.Button(selectedVehicle.HeadlightsOn ? "Turn lights off" : "Turn lights on"))
        {
            ToggleSelectedHeadlights();
        }
        string lightLabel = selectedVehicle.IsStarship ? "navigation lights" : "warning lights";
        if (selectedVehicle.CanToggleWarningLights
            && (!IsRidingVehicle || selectedVehicle.NetworkObjectId == mountedVehicleId.Value)
            && GUILayout.Button($"Turn {lightLabel} {(selectedVehicle.WarningLightsOn ? "off" : "on")}"))
        {
            ToggleSelectedWarningLights();
        }
        if (selectedVehicle.HasTowedBarge
            && (!IsRidingVehicle || selectedVehicle.NetworkObjectId == mountedVehicleId.Value)
            && GUILayout.Button("Disconnect barge"))
        {
            DetachBargeServerRpc(selectedVehicle.NetworkObjectId);
            menuOpen = false;
        }
        if (IsRidingVehicle)
        {
            if (GUILayout.Button("Exit Transport")) { DismountServerRpc(); menuOpen = false; }
            if (GUILayout.Button("Player inventory")) OpenPlayerInventory();
        }
        else
        {
            if (!selectedVehicle.IsFreightBarge && GUILayout.Button("Enter Transport (F)"))
            {
                MountServerRpc(selectedVehicle.NetworkObjectId);
                menuOpen = false;
            }
        }
        if (GUILayout.Button(IsRidingVehicle ? "Transfer items" : "Inventory"))
            OpenVehicleInventory(selectedVehicle);
        if (GUILayout.Button("Close")) menuOpen = false;
        GUILayout.EndArea();
    }

    private void ToggleSelectedHeadlights()
    {
        ToggleHeadlightsServerRpc(selectedVehicle.NetworkObjectId);
        menuOpen = false;
    }

    private void ToggleSelectedWarningLights()
    {
        ToggleWarningLightsServerRpc(selectedVehicle.NetworkObjectId);
        menuOpen = false;
    }

    private void ToggleRiddenInventory(Vehicle vehicle)
    {
        bool closeInventory = inventoryOpen && selectedVehicle == vehicle;
        if (closeInventory)
        {
            inventoryOpen = false;
            selectedPlayerSlot = -1;
            return;
        }
        OpenVehicleInventory(vehicle);
    }

    private void HandleRiddenInventoryKey(Vehicle vehicle)
    {
        if (playerInteraction.IsPlayerInventoryOpen) playerInteraction.SetPlayerInventoryOpen(false);
        else ToggleRiddenInventory(vehicle);
    }

    private void OpenPlayerInventory()
    {
        menuOpen = false;
        inventoryOpen = false;
        communicationsOpen = false;
        selectedPlayerSlot = -1;
        playerInteraction.SetPlayerInventoryOpen(true);
    }

    private void OpenVehicleInventory(Vehicle vehicle)
    {
        playerInteraction.SetPlayerInventoryOpen(false);
        selectedVehicle = vehicle;
        menuOpen = false;
        communicationsOpen = false;
        inventoryOpen = true;
        selectedPlayerSlot = -1;
    }

    private void DrawInventory()
    {
        if (!inventory.IsReady || !selectedVehicle.IsReady)
        {
            GUI.Label(new Rect(20f, 120f, 500f, 25f), "Inventory or vehicle is not ready.");
            return;
        }

        const float width = 800f;
        float height = Mathf.Max(400f, Mathf.Min(620f, Screen.height - 40f));
        Rect panel = UIDragManager.GetRect("vehicle-inventory",
            new Rect((Screen.width - width) * 0.5f, (Screen.height - height) * 0.5f, width, height));
        GUI.Box(panel, $"{selectedVehicle.VehicleName} inventory");
        GUI.Label(new Rect(panel.x + 15f, panel.y + 25f, 400f, 25f),
            "Select a player item, then a vehicle slot. Click a vehicle item to take one.");

        const float playerSlotStep = PlayerInteraction.SlotSize + 6f;
        Rect playerViewport = new Rect(panel.x + 15f, panel.y + 60f, 390f, height - 110f);
        Rect playerContent = new Rect(0f, 0f, 4f * playerSlotStep - 6f, 6f * playerSlotStep - 6f);
        playerScrollPosition = GUI.BeginScrollView(playerViewport, playerScrollPosition, playerContent);
        if (selectedPlayerSlot >= inventory.Slots.Count) selectedPlayerSlot = -1;
        for (int i = 0; i < PlayerInventory.MaximumSlots; i++)
        {
            Rect rect = new Rect((i % 4) * playerSlotStep, (i / 4) * playerSlotStep,
                PlayerInteraction.SlotSize, PlayerInteraction.SlotSize);
            if (i >= inventory.Slots.Count) { GUI.Box(rect, "", PlayerInteraction.InventorySlotStyle); continue; }
            InventorySlot item = inventory.GetSlot(i);
            string label = $"{item.ItemName}\nx{item.Count}"
                + ((item.ItemId.ToString() == "power_cube" || item.ItemId.ToString() == "rechargeable_power_cube")
                    ? $"\n{Mathf.Max(0f, Vehicle.MaximumEnergy - item.EnergyUsed):0}% energy" : "");
            if (GUI.Button(rect, label, PlayerInteraction.InventorySlotStyle)) selectedPlayerSlot = i == selectedPlayerSlot ? -1 : i;
            if (i == selectedPlayerSlot) PlayerInteraction.DrawSelectedSlotBorder(rect);
        }
        GUI.EndScrollView();

        Rect cargoViewport = new Rect(panel.x + 420f, panel.y + 58f, 350f, height - 108f);
        int dedicatedRows = selectedVehicle.IsFreightBarge ? 0
            : (selectedVehicle.EngineSlotCount + selectedVehicle.PowerSlotCount + 1) / 2;
        float cargoHeaderY = 26f + dedicatedRows * 92f;
        int cargoRows = (selectedVehicle.CargoSlotCount + 2) / 3;
        Rect cargoContent = new Rect(0f, 0f, 318f, cargoHeaderY + 25f + cargoRows * 92f);
        cargoScrollPosition = GUI.BeginScrollView(cargoViewport, cargoScrollPosition, cargoContent);
        if (!selectedVehicle.IsFreightBarge)
        {
            GUI.Label(new Rect(0f, 0f, 318f, 24f), "Dedicated slots");
            for (int i = 0; i < selectedVehicle.EngineSlotCount; i++)
            {
                InventorySlot engine = selectedVehicle.GetEngineSlot(i);
                string label = engine.Count > 0
                    ? $"Engine {i + 1}\nQ{engine.Quality}\n{(engine.Speed > 0 ? engine.Speed : 100)}% speed"
                    : $"Engine {i + 1} (empty)";
                DrawVehicleSlot(new Rect((i % 2) * 160f, 26f + (i / 2) * 92f, 150f, 86f),
                    i, label, engine.Count > 0 ? engine.ItemId.ToString() : null);
            }
            for (int i = 0; i < selectedVehicle.PowerSlotCount; i++)
            {
                InventorySlot power = selectedVehicle.GetPowerSlot(i);
                int position = i + selectedVehicle.EngineSlotCount;
                string label = power.Count > 0
                    ? $"{power.ItemName} {i + 1}\nQ{power.Quality}\n{Mathf.Max(0f, Vehicle.MaximumEnergy - power.EnergyUsed):0}% energy"
                    : $"Power {i + 1} (empty)";
                DrawVehicleSlot(new Rect((position % 2) * 160f, 26f + (position / 2) * 92f, 150f, 86f),
                    position, label, power.Count > 0 ? power.ItemId.ToString() : null);
            }
        }
        GUI.Label(new Rect(0f, cargoHeaderY, 318f, 24f), "Cargo");
        for (int i = 0; i < selectedVehicle.CargoSlotCount; i++)
        {
            InventorySlot item = i < selectedVehicle.Cargo.Count ? selectedVehicle.Cargo[i] : default;
            bool canInteract = i <= selectedVehicle.Cargo.Count;
            string cargoLabel = i < selectedVehicle.Cargo.Count ? $"{item.ItemName} x{item.Count}" : "Empty";
            if (i < selectedVehicle.Cargo.Count && (item.ItemId.ToString() == "power_cube"
                || item.ItemId.ToString() == "rechargeable_power_cube"))
                cargoLabel += $"\n{Mathf.Max(0f, Vehicle.MaximumEnergy - item.EnergyUsed):0}% energy";
            DrawVehicleSlot(new Rect((i % 3) * 106f, cargoHeaderY + 25f + (i / 3) * 92f, 100f, 86f),
                i + selectedVehicle.EngineSlotCount + selectedVehicle.PowerSlotCount, cargoLabel,
                i < selectedVehicle.Cargo.Count ? item.ItemId.ToString() : null, canInteract);
        }
        GUI.EndScrollView();
        string consumption = selectedVehicle.IsFreightBarge ? "Unpowered trailer"
            : $"Without charging: {selectedVehicle.IdleEnergyConsumptionPerSecond:0.######}%/s idle"
                + $" + {selectedVehicle.TravelEnergyConsumptionPerMeter:0.######}%/m travel (total cube charge)";
        GUI.Label(new Rect(panel.x + 15f, panel.y + height - 35f, 675f, 25f), consumption);
        if (GUI.Button(new Rect(panel.x + width - 100f, panel.y + height - 35f, 85f, 25f), "Close"))
        {
            inventoryOpen = false;
            selectedPlayerSlot = -1;
        }
    }

    private void DrawVehicleSlot(Rect rect, int slot, string label, string itemId, bool canInteract = true)
    {
        bool wasEnabled = GUI.enabled;
        GUI.enabled = wasEnabled && canInteract;
        bool clicked = GUI.Button(rect, label, PlayerInteraction.InventorySlotStyle);
        GUI.enabled = wasEnabled;
        if (!clicked) return;
        if (selectedPlayerSlot >= 0 && selectedPlayerSlot < inventory.Slots.Count)
        {
            string selectedId = inventory.GetSlot(selectedPlayerSlot).ItemId.ToString();
            TransferServerRpc(selectedVehicle.NetworkObjectId, selectedPlayerSlot, slot, true, new FixedString32Bytes(selectedId));
        }
        else if (itemId != null)
        {
            TransferServerRpc(selectedVehicle.NetworkObjectId, -1, slot, false, new FixedString32Bytes(itemId));
        }
        selectedPlayerSlot = -1;
    }

    [ServerRpc]
    private void DestroyCargoServerRpc(ulong id, InventorySlot[] expectedCargo, ServerRpcParams rpcParams = default)
    {
        if (rpcParams.Receive.SenderClientId != OwnerClientId) return;
        if (inventory == null || !inventory.IsReady || !TryGetVehicle(id, out Vehicle vehicle)
            || !vehicle.isActiveAndEnabled || !vehicle.IsWithinRange(transform.position, InteractionRange)
            || !vehicle.CanTransferItems(NetworkObjectId))
        {
            ShowStatusClientRpc("Cannot destroy load: the HM-77 is unavailable or out of range.", OwnerRpcParams());
            return;
        }
        if (!vehicle.TryDestroyCargo(expectedCargo, out string message))
        {
            ShowStatusClientRpc(message, OwnerRpcParams());
            return;
        }
        foreach (PlayerInventory player in FindObjectsByType<PlayerInventory>())
            player.OnDeliveryCargoDestroyed(vehicle);
        ShowStatusClientRpc(message, OwnerRpcParams());
    }

    [ServerRpc]
    private void DetachBargeServerRpc(ulong id, ServerRpcParams rpcParams = default)
    {
        if (rpcParams.Receive.SenderClientId != OwnerClientId) return;
        if (!TryGetVehicle(id, out Vehicle vehicle)
            || (mountedVehicleId.Value != id && !vehicle.IsWithinRange(transform.position, InteractionRange))
            || !vehicle.TryDetachBarge(NetworkObjectId))
            ShowStatusClientRpc("Cannot disconnect the barge. Check the distance, occupancy, and host log.", OwnerRpcParams());
    }

    [ServerRpc]
    private void TransferServerRpc(ulong id, int playerSlot, int vehicleSlot, bool toVehicle,
        FixedString32Bytes itemId, ServerRpcParams rpcParams = default)
    {
        if (rpcParams.Receive.SenderClientId != OwnerClientId) return;
        if (!TryGetVehicle(id, out Vehicle vehicle)
            || (mountedVehicleId.Value != id && !vehicle.IsWithinRange(transform.position, InteractionRange)))
        {
            ShowStatusClientRpc("Transfer failed. Check the slot, distance and inventory space.", OwnerRpcParams());
            return;
        }
        if (!inventory.TransferVehicleItem(vehicle, playerSlot, vehicleSlot, toVehicle, itemId.ToString()))
            ShowStatusClientRpc(toVehicle && !vehicle.CanAcceptCargoItem
                ? "The HM-77 cargo capacity is full."
                : "Transfer failed. Check the slot, distance and inventory space.", OwnerRpcParams());
    }

    [ServerRpc]
    private void SetPowerServerRpc(ulong id, bool value, ServerRpcParams rpcParams = default)
    {
        if (rpcParams.Receive.SenderClientId != OwnerClientId) return;
        if (!TryGetVehicle(id, out Vehicle vehicle)
            || (mountedVehicleId.Value != id && !vehicle.IsWithinRange(transform.position, InteractionRange))
            || !vehicle.TrySetPower(value, NetworkObjectId))
            ShowStatusClientRpc("Cannot change power. Check the cubes, remaining energy, distance, occupancy, and host log.", OwnerRpcParams());
    }

    [ServerRpc]
    private void ToggleHeadlightsServerRpc(ulong id, ServerRpcParams rpcParams = default)
    {
        if (rpcParams.Receive.SenderClientId != OwnerClientId) return;
        if (!TryGetVehicle(id, out Vehicle vehicle) || !vehicle.isActiveAndEnabled
            || (IsRidingVehicle ? mountedVehicleId.Value != id
                : !vehicle.IsWithinRange(transform.position, PlayerInteraction.ItemInteractionRange))
            || !vehicle.TryToggleHeadlights(NetworkObjectId))
            ShowStatusClientRpc("Cannot toggle headlights: the vehicle is unavailable, occupied, or out of range.", OwnerRpcParams());
    }

    [ServerRpc]
    private void ToggleWarningLightsServerRpc(ulong id, ServerRpcParams rpcParams = default)
    {
        if (rpcParams.Receive.SenderClientId != OwnerClientId) return;
        if (!TryGetVehicle(id, out Vehicle vehicle) || !vehicle.isActiveAndEnabled
            || (mountedVehicleId.Value != id && !vehicle.IsWithinRange(transform.position, PlayerInteraction.ItemInteractionRange))
            || !vehicle.TryToggleWarningLights(NetworkObjectId))
            ShowStatusClientRpc("Cannot toggle vehicle lights: the vehicle must support them and be available and nearby.", OwnerRpcParams());
    }

    [ServerRpc]
    private void MountServerRpc(ulong id, ServerRpcParams rpcParams = default)
    {
        if (rpcParams.Receive.SenderClientId != OwnerClientId || inventory == null || !inventory.IsReady
            || IsRidingVehicle) return;
        if (!TryGetVehicle(id, out Vehicle vehicle) || !vehicle.IsWithinRange(transform.position, InteractionRange)
            || !vehicle.TryMount(playerInteraction))
        {
            ShowStatusClientRpc("Cannot enter: vehicle is unavailable, occupied, out of range, or airborne.", OwnerRpcParams());
            return;
        }
        Vector3 position = vehicle.GetMountPosition();
        Quaternion rotation = vehicle.GetMountRotation();
        Teleport(position, rotation);
        vehicle.RefreshRiderCollision();
        mountedVehicleId.Value = id;
        TeleportClientRpc(position, rotation.eulerAngles.y, OwnerRpcParams());
    }

    [ServerRpc]
    private void DismountServerRpc(ServerRpcParams rpcParams = default)
    {
        if (rpcParams.Receive.SenderClientId != OwnerClientId || inventory == null || !inventory.IsReady
            || !IsRidingVehicle) return;
        if (!TryGetVehicle(mountedVehicleId.Value, out Vehicle vehicle))
        {
            Debug.LogError("Cannot dismount: the mounted vehicle is missing.", this);
            return;
        }
        if (vehicle.IsStarship && !vehicle.IsLanded())
        {
            ShowStatusClientRpc("Land the starship before exiting.", OwnerRpcParams());
            return;
        }
        bool saved = vehicle.Dismount(playerInteraction);
        Vector3 position = vehicle.GetExitPosition();
        Teleport(position);
        mountedVehicleId.Value = Vehicle.NoRider;
        TeleportClientRpc(position, vehicle.GetMountRotation().eulerAngles.y, OwnerRpcParams());
        if (!saved) ShowStatusClientRpc("Vehicle position could not be saved; check the host log.", OwnerRpcParams());
    }

    internal bool IsRiding(Vehicle vehicle)
    {
        return vehicle != null && mountedVehicleId.Value == vehicle.NetworkObjectId;
    }

    internal bool TryRestoreRide(Vehicle vehicle, out Vector3 position, out float yaw)
    {
        position = default;
        yaw = 0f;
        if (!IsServer || IsRidingVehicle || vehicle == null || !vehicle.isActiveAndEnabled
            || !vehicle.HasGroundAtParkedPosition()
            || !vehicle.TryRestoreMount(playerInteraction)) return false;
        position = vehicle.GetMountPosition();
        yaw = vehicle.GetMountRotation().eulerAngles.y;
        Teleport(position, Quaternion.Euler(0f, yaw, 0f));
        vehicle.RefreshRiderCollision();
        mountedVehicleId.Value = vehicle.NetworkObjectId;
        return true;
    }

    internal void DismountForDestroyedVehicle(Vehicle vehicle, Vector3 position)
    {
        if (!IsServer || !IsRiding(vehicle))
            throw new System.InvalidOperationException("The vehicle's rider cannot be safely dismounted.");
        Quaternion rotation = vehicle.GetMountRotation();
        Teleport(position, rotation);
        mountedVehicleId.Value = Vehicle.NoRider;
        TeleportClientRpc(position, rotation.eulerAngles.y, OwnerRpcParams());
    }

    internal bool PrepareForRespawn()
    {
        if (!IsServer) return false;

        if (IsRidingVehicle)
        {
            if (!TryGetRiddenVehicle(out Vehicle vehicle))
            {
                Debug.LogError("Cannot respawn player: the mounted vehicle is missing.", this);
                return false;
            }

            if (!vehicle.Dismount(playerInteraction))
                Debug.LogError("Could not save the vehicle position while respawning its rider.", vehicle);
            mountedVehicleId.Value = Vehicle.NoRider;
        }

        if (transform.parent != null)
        {
            ScheduledShuttle shuttle = transform.parent.GetComponent<ScheduledShuttle>();
            if (shuttle == null)
            {
                Debug.LogError("Cannot respawn player: the network parent is not a shuttle.", this);
                return false;
            }
            shuttle.RemovePassenger(NetworkObject);
            if (transform.parent != null)
            {
                Debug.LogError("Cannot respawn player: could not leave the shuttle.", this);
                return false;
            }
        }

        return true;
    }

    [ClientRpc]
    private void TeleportClientRpc(Vector3 position, float yaw, ClientRpcParams clientRpcParams = default)
    {
        Teleport(position, Quaternion.Euler(0f, yaw, 0f));
    }

    private void Teleport(Vector3 position)
    {
        Teleport(position, transform.rotation);
    }

    internal void Teleport(Vector3 position, Quaternion rotation)
    {
        CharacterController controller = GetComponent<CharacterController>();
        bool wasEnabled = controller.enabled;
        controller.enabled = false;
        transform.position = position;
        transform.rotation = Quaternion.Euler(0f, rotation.eulerAngles.y, 0f);
        controller.enabled = wasEnabled;
        SnapNetworkTransform();
    }

    // Without this, remote peers interpolate across the jump or keep a stale position.
    internal void SnapNetworkTransform()
    {
        if (!IsSpawned || !IsOwner || transform.parent != null) return;
        Unity.Netcode.Components.NetworkTransform networkTransform =
            GetComponent<Unity.Netcode.Components.NetworkTransform>();
        if (networkTransform != null && networkTransform.CanCommitToTransform)
            networkTransform.Teleport(transform.position, transform.rotation, transform.localScale);
    }

    [ClientRpc]
    private void ShowStatusClientRpc(FixedString128Bytes message, ClientRpcParams clientRpcParams = default)
    {
        ShowLocalStatus(message.ToString());
    }

    private ClientRpcParams OwnerRpcParams()
    {
        return new ClientRpcParams { Send = new ClientRpcSendParams { TargetClientIds = new[] { OwnerClientId } } };
    }

    private bool TryGetVehicle(ulong id, out Vehicle vehicle)
    {
        vehicle = null;
        if (id == Vehicle.NoRider || NetworkManager == null
            || !NetworkManager.SpawnManager.SpawnedObjects.TryGetValue(id, out NetworkObject obj)) return false;
        return obj.TryGetComponent(out vehicle);
    }

    private bool TryGetNearbyVehicle(out Vehicle closestVehicle)
    {
        closestVehicle = null;
        if (NetworkManager == null) return false;

        float closestDistance = float.PositiveInfinity;
        Vector3 playerPosition = transform.position;
        foreach (NetworkObject networkObject in NetworkManager.SpawnManager.SpawnedObjects.Values)
        {
            if (networkObject == null || !networkObject.TryGetComponent(out Vehicle candidate)
                || candidate.IsFreightBarge || !candidate.isActiveAndEnabled
                || !candidate.IsWithinRange(playerPosition, InteractionRange))
                continue;

            float distance = (candidate.transform.position - playerPosition).sqrMagnitude;
            if (distance >= closestDistance) continue;
            closestVehicle = candidate;
            closestDistance = distance;
        }

        return closestVehicle != null;
    }
}
