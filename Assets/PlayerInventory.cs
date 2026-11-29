using System;
using System.Collections.Generic;
using System.IO;
using Unity.Collections;
using Unity.Netcode;
using Unity.Services.Authentication;
using UnityEngine;
using TMPro;

[Serializable]
public struct InventorySlot : INetworkSerializable, IEquatable<InventorySlot>
{
    public FixedString32Bytes ItemId;
    public FixedString32Bytes ItemName;
    public int Count;
    public int Quality;
    public int Conductivity;
    public int Speed;
    public int ExperimentPoints;
    public float EnergyUsed;
    public int PotentialEnergy;
    public int ColdResistance;
    public int DecayResistance;
    public int EntangleResistance;

    public InventorySlot(string itemId, string itemName, int count, int quality = 0, int speed = 0,
        int experimentPoints = 0, int conductivity = 0, float energyUsed = 0f, int potentialEnergy = 0,
        int coldResistance = 0, int decayResistance = 0, int entangleResistance = 0)
    {
        ItemId = new FixedString32Bytes(itemId);
        ItemName = new FixedString32Bytes(itemName);
        Count = count;
        Quality = quality;
        Conductivity = conductivity;
        Speed = speed;
        ExperimentPoints = experimentPoints;
        EnergyUsed = energyUsed;
        PotentialEnergy = potentialEnergy;
        ColdResistance = coldResistance;
        DecayResistance = decayResistance;
        EntangleResistance = entangleResistance;
    }

    public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
    {
        serializer.SerializeValue(ref ItemId);
        serializer.SerializeValue(ref ItemName);
        serializer.SerializeValue(ref Count);
        serializer.SerializeValue(ref Quality);
        serializer.SerializeValue(ref Conductivity);
        serializer.SerializeValue(ref Speed);
        serializer.SerializeValue(ref ExperimentPoints);
        serializer.SerializeValue(ref EnergyUsed);
        serializer.SerializeValue(ref PotentialEnergy);
        serializer.SerializeValue(ref ColdResistance);
        serializer.SerializeValue(ref DecayResistance);
        serializer.SerializeValue(ref EntangleResistance);
    }

    public bool Equals(InventorySlot other)
    {
        return ItemId.Equals(other.ItemId)
            && ItemName.Equals(other.ItemName)
            && Count == other.Count
            && Quality == other.Quality && Conductivity == other.Conductivity
            && Speed == other.Speed && ExperimentPoints == other.ExperimentPoints && EnergyUsed == other.EnergyUsed
            && PotentialEnergy == other.PotentialEnergy && ColdResistance == other.ColdResistance
            && DecayResistance == other.DecayResistance && EntangleResistance == other.EntangleResistance;
    }

    public override bool Equals(object obj)
    {
        return obj is InventorySlot other && Equals(other);
    }

    public override int GetHashCode()
    {
        unchecked
        {
            int hash = ((ItemId.GetHashCode() * 397) ^ ItemName.GetHashCode()) * 397 ^ Count;
            return (((((((((hash * 397) ^ Quality) * 397 ^ Conductivity) * 397 ^ Speed)
                * 397 ^ ExperimentPoints) * 397 ^ EnergyUsed.GetHashCode()) * 397 ^ PotentialEnergy)
                * 397 ^ ColdResistance) * 397 ^ DecayResistance) * 397 ^ EntangleResistance;
        }
    }
}

public sealed class PlayerInventory : NetworkBehaviour
{
    public const int MaximumSlots = 24;
    public const int MaximumStackSize = 99;
    public const string DeliveryCargoId = "delivery_cargo";
    private const int DeliveryQuantity = 1000;
    private const float DeliveryTileHalfSize = 12f;
    private const float DeliveryArrivalRadius = 8f;
    private static readonly string[] DeliveryDirections = { "N", "NE", "E", "SE", "S", "SW", "W", "NW" };
    private readonly NetworkList<InventorySlot> slots = new NetworkList<InventorySlot>(
        null,
        NetworkVariableReadPermission.Everyone,
        NetworkVariableWritePermission.Server);
    private readonly NetworkVariable<bool> inventoryReady = new NetworkVariable<bool>(
        false,
        NetworkVariableReadPermission.Everyone,
        NetworkVariableWritePermission.Server);
    private readonly NetworkVariable<bool> surveyingToolActive = new NetworkVariable<bool>(
        false,
        NetworkVariableReadPermission.Everyone,
        NetworkVariableWritePermission.Server);
    private readonly HashSet<string> collectedPickupIds = new HashSet<string>();
    private readonly NetworkVariable<int> credits = new NetworkVariable<int>();
    private readonly NetworkVariable<int> deliveryStage = new NetworkVariable<int>();
    private readonly NetworkVariable<Vector3> deliveryLoadPosition = new NetworkVariable<Vector3>();
    private readonly NetworkVariable<Vector3> deliveryUnloadPosition = new NetworkVariable<Vector3>();
    private ulong deliveryBargeId = Vehicle.NoRider;
    private float nextDeliveryCheck;
    private float nextDeliveryWarning;
    private GameObject loadTile;
    private GameObject unloadTile;
    private Vector3 renderedLoadPosition;
    private Vector3 renderedUnloadPosition;
    private float nextDeliveryVisualRetry;

    private string playerId;
    private string statusMessage = string.Empty;
    private float statusExpiresAt;

    public NetworkList<InventorySlot> Slots => slots;
    public bool IsReady => inventoryReady.Value;
    public bool IsSurveyingToolActive => surveyingToolActive.Value;
    public string StatusMessage => Time.unscaledTime < statusExpiresAt ? statusMessage : string.Empty;
    public bool HasDeliveryMission => deliveryStage.Value != 0;
    public string DeliverySummary
    {
        get
        {
            string balance = $"Credits: {credits.Value}";
            if (deliveryStage.Value == 0) return balance;
            Vector3 destination = deliveryStage.Value == 1 ? deliveryLoadPosition.Value : deliveryUnloadPosition.Value;
            string action = deliveryStage.Value == 1 ? "LOAD" : "UNLOAD";
            Vector2 offset = new Vector2(destination.x - transform.position.x, destination.z - transform.position.z);
            float bearing = Mathf.Repeat(Mathf.Atan2(offset.x, offset.y) * Mathf.Rad2Deg, 360f);
            string direction = DeliveryDirections[Mathf.RoundToInt(bearing / 45f) % DeliveryDirections.Length];
            return $"{balance} | {action}: X {destination.x:0}, Z {destination.z:0} ({offset.magnitude:0}m {direction})";
        }
    }

    public override void OnNetworkSpawn()
    {
        if (!IsOwner) return;

        if (!AuthenticationService.Instance.IsSignedIn)
        {
            SetLocalStatus("Sign in before loading your inventory.");
            Debug.LogError("Cannot load inventory because the player is not signed in.", this);
            return;
        }

        string authenticatedPlayerId = AuthenticationService.Instance.PlayerId;
        if (string.IsNullOrWhiteSpace(authenticatedPlayerId)
            || System.Text.Encoding.UTF8.GetByteCount(authenticatedPlayerId) > 61)
        {
            SetLocalStatus("Could not identify this player for saving.");
            Debug.LogError("Authentication returned an invalid player ID for inventory saving.", this);
            return;
        }

        RegisterPlayerServerRpc(new FixedString64Bytes(authenticatedPlayerId));
    }

    public override void OnDestroy()
    {
        DestroyDeliveryTiles();
        slots.Dispose();
        base.OnDestroy();
    }

    public override void OnNetworkDespawn()
    {
        if (IsServer && deliveryStage.Value == 2 && TryGetDeliveryBarge(out Vehicle barge))
        {
            HostInventoryStore.SavedVehicle state = barge.CreateSave();
            state.cargo.RemoveAll(item => item.itemId == DeliveryCargoId);
            try
            {
                HostInventoryStore.SaveVehicle(state);
                barge.ApplySave(state);
            }
            catch (IOException exception) { Debug.LogError($"Could not clear delivery cargo: {exception.Message}", this); }
            catch (UnauthorizedAccessException exception) { Debug.LogError($"Could not clear delivery cargo: {exception.Message}", this); }
            catch (InvalidDataException exception) { Debug.LogError($"Could not clear delivery cargo: {exception.Message}", this); }
            catch (ArgumentException exception) { Debug.LogError($"Could not clear delivery cargo: {exception.Message}", this); }
        }
        DestroyDeliveryTiles();
    }

    public InventorySlot GetSlot(int index)
    {
        return slots[index];
    }

    public void RequestPickup(string pickupId)
    {
        if (IsOwner && IsSpawned && IsReady)
        {
            RequestPickupServerRpc(new FixedString32Bytes(pickupId));
        }
    }

    public void RequestPowerCube(bool rechargeable = false)
    {
        if (!IsOwner || !IsSpawned) return;
        if (!IsReady)
        {
            SetLocalStatus("Inventory is not ready.");
            return;
        }
        RequestPowerCubeServerRpc(rechargeable);
    }

    public void RequestGarageVehicle(int index)
    {
        if (IsOwner && IsSpawned && IsReady) RequestGarageVehicleServerRpc(index);
    }

    public void RequestDeliveryMission()
    {
        if (IsOwner && IsSpawned && IsReady) RequestDeliveryMissionServerRpc();
    }

    public void RequestCancelDelivery()
    {
        if (IsOwner && IsSpawned && IsReady) RequestCancelDeliveryServerRpc();
    }

    [ServerRpc]
    private void RequestCancelDeliveryServerRpc(ServerRpcParams rpcParams = default)
    {
        if (rpcParams.Receive.SenderClientId != OwnerClientId || !IsReady || deliveryStage.Value == 0) return;
        if (deliveryStage.Value == 2 && TryGetDeliveryBarge(out Vehicle barge))
        {
            HostInventoryStore.SavedVehicle state = barge.CreateSave();
            state.cargo.RemoveAll(item => item.itemId == DeliveryCargoId);
            try { HostInventoryStore.SaveVehicle(state); }
            catch (IOException exception) { ReportDeliveryError(exception); return; }
            catch (UnauthorizedAccessException exception) { ReportDeliveryError(exception); return; }
            catch (InvalidDataException exception) { ReportDeliveryError(exception); return; }
            catch (ArgumentException exception) { ReportDeliveryError(exception); return; }
            barge.ApplySave(state);
        }
        deliveryBargeId = Vehicle.NoRider;
        deliveryStage.Value = 0;
        ShowOwnerStatus("Delivery cancelled. No credits awarded.");
    }

    [ServerRpc]
    private void RequestDeliveryMissionServerRpc(ServerRpcParams rpcParams = default)
    {
        if (rpcParams.Receive.SenderClientId != OwnerClientId || !IsReady) return;
        bool nearTerminal = false;
        foreach (GarageTerminal garage in FindObjectsByType<GarageTerminal>())
            if (garage.IsSpawned && garage.CanInteractWithMissionTerminal(transform.position))
                nearTerminal = true;
        if (!nearTerminal)
        {
            ShowOwnerStatus("Move closer to the delivery mission terminal.");
            return;
        }
        if (deliveryStage.Value != 0)
        {
            ShowOwnerStatus("You already have an active delivery.");
            return;
        }
        UnevenGround terrain = FindAnyObjectByType<UnevenGround>();
        Collider ground = terrain != null ? terrain.GetComponent<Collider>() : null;
        if (ground == null)
        {
            Debug.LogError("Cannot create delivery: terrain collider is missing.", this);
            ShowOwnerStatus("Cannot place delivery tiles. Check the host log.");
            return;
        }
        if (!TryFindDeliveryLocation(ground, transform.position, 70f, out Vector3 load)
            || !TryFindDeliveryLocation(ground, load, 120f, out Vector3 unload))
        {
            Debug.LogWarning("Could not find clear terrain for delivery tiles.", this);
            ShowOwnerStatus("No clear delivery route found. Try again.");
            return;
        }
        deliveryLoadPosition.Value = load;
        deliveryUnloadPosition.Value = unload;
        deliveryStage.Value = 1;
        ShowOwnerStatus("Delivery accepted. Tow an empty HM-77 to the load tile.");
    }

    private bool TryFindDeliveryLocation(Collider ground, Vector3 other, float minimumDistance, out Vector3 result)
    {
        result = default;
        Bounds bounds = ground.bounds;
        float margin = DeliveryTileHalfSize + 20f;
        if (bounds.size.x <= 2f * margin || bounds.size.z <= 2f * margin) return false;
        GarageTerminal[] garages = FindObjectsByType<GarageTerminal>();
        PlayerInventory[] players = FindObjectsByType<PlayerInventory>();
        for (int attempt = 0; attempt < 400; attempt++)
        {
            float x = UnityEngine.Random.Range(bounds.min.x + margin, bounds.max.x - margin);
            float z = UnityEngine.Random.Range(bounds.min.z + margin, bounds.max.z - margin);
            Vector3 point = new Vector3(x, bounds.max.y + 2f, z);
            if (!ground.Raycast(new Ray(point, Vector3.down), out RaycastHit center, bounds.size.y + 4f)) continue;
            Vector2 difference = new Vector2(x - other.x, z - other.z);
            if (difference.sqrMagnitude < minimumDistance * minimumDistance) continue;
            bool clear = true;
            foreach (GarageTerminal garage in garages)
                if (Vector2.Distance(new Vector2(x, z),
                    new Vector2(garage.transform.position.x, garage.transform.position.z)) < 60f)
                    clear = false;
            foreach (PlayerInventory player in players)
                if (player.deliveryStage.Value != 0
                    && (Vector2.Distance(new Vector2(x, z), new Vector2(player.deliveryLoadPosition.Value.x, player.deliveryLoadPosition.Value.z)) < 40f
                    || Vector2.Distance(new Vector2(x, z), new Vector2(player.deliveryUnloadPosition.Value.x, player.deliveryUnloadPosition.Value.z)) < 40f))
                    clear = false;
            if (!clear) continue;
            for (int dx = -1; dx <= 1 && clear; dx++)
            for (int dz = -1; dz <= 1; dz++)
            {
                Vector3 sample = point + new Vector3(dx * DeliveryTileHalfSize, 0f, dz * DeliveryTileHalfSize);
                if (!ground.Raycast(new Ray(sample, Vector3.down), out RaycastHit hit, bounds.size.y + 4f)
                    || hit.normal.y < 0.9f || Mathf.Abs(hit.point.y - center.point.y) > 4f)
                {
                    clear = false;
                    break;
                }
            }
            if (!clear) continue;
            Collider[] obstacles = Physics.OverlapBox(center.point + Vector3.up * 8f,
                new Vector3(DeliveryTileHalfSize + 5f, 10f, DeliveryTileHalfSize + 5f),
                Quaternion.identity, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            foreach (Collider obstacle in obstacles)
                if (obstacle != ground) { clear = false; break; }
            if (!clear) continue;
            result = center.point;
            return true;
        }
        return false;
    }

    private void Update()
    {
        if (!IsSpawned) return;
        if (IsOwner) UpdateDeliveryTiles();
        if (!IsServer || deliveryStage.Value == 0 || Time.time < nextDeliveryCheck) return;
        nextDeliveryCheck = Time.time + 0.5f;

        if (deliveryStage.Value == 2 && !TryGetDeliveryBarge(out _))
        {
            deliveryStage.Value = 0;
            deliveryBargeId = Vehicle.NoRider;
            ShowOwnerStatus("Delivery failed: the loaded HM-77 is no longer available.");
            return;
        }
        VehicleInteraction interaction = GetComponent<VehicleInteraction>();
        if (interaction == null || !interaction.TryGetRiddenVehicle(out Vehicle tractor)
            || !tractor.TryGetTowedBarge(out Vehicle barge) || !barge.IsReady || !barge.IsFreightBarge)
            return;
        Vector3 target = deliveryStage.Value == 1 ? deliveryLoadPosition.Value : deliveryUnloadPosition.Value;
        Vector2 offset = new Vector2(barge.transform.position.x - target.x, barge.transform.position.z - target.z);
        if (offset.sqrMagnitude > DeliveryArrivalRadius * DeliveryArrivalRadius) return;
        if (deliveryStage.Value == 1)
            TryLoadDelivery(barge);
        else if (barge.NetworkObjectId == deliveryBargeId)
            TryUnloadDelivery(barge);
    }

    private bool TryGetDeliveryBarge(out Vehicle barge)
    {
        barge = null;
        return deliveryBargeId != Vehicle.NoRider && NetworkManager != null
            && NetworkManager.SpawnManager.SpawnedObjects.TryGetValue(deliveryBargeId, out NetworkObject obj)
            && obj != null && obj.TryGetComponent(out barge) && barge.IsReady;
    }

    internal void OnDeliveryCargoDestroyed(Vehicle barge)
    {
        if (!IsServer || !IsSpawned || deliveryStage.Value != 2 || barge == null
            || deliveryBargeId != barge.NetworkObjectId) return;
        deliveryBargeId = Vehicle.NoRider;
        deliveryStage.Value = 0;
        ShowOwnerStatus("Delivery failed: the mission cargo was destroyed. No credits awarded.");
    }

    private void TryLoadDelivery(Vehicle barge)
    {
        HostInventoryStore.SavedVehicle state = barge.CreateSave();
        if (!TryPrepareDeliveryLoad(state, barge.CargoSlotCount))
        {
            if (Time.time >= nextDeliveryWarning)
            {
                nextDeliveryWarning = Time.time + 5f;
                ShowOwnerStatus("Empty the HM-77 cargo before loading this delivery.");
            }
            return;
        }
        try { HostInventoryStore.SaveVehicle(state); }
        catch (IOException exception) { ReportDeliveryError(exception); return; }
        catch (UnauthorizedAccessException exception) { ReportDeliveryError(exception); return; }
        catch (InvalidDataException exception) { ReportDeliveryError(exception); return; }
        catch (ArgumentException exception) { ReportDeliveryError(exception); return; }
        barge.ApplySave(state);
        deliveryBargeId = barge.NetworkObjectId;
        deliveryStage.Value = 2;
        ShowOwnerStatus("1,000 units loaded. Tow this HM-77 to the unload tile.");
    }

    private void TryUnloadDelivery(Vehicle barge)
    {
        HostInventoryStore.SavedVehicle state = barge.CreateSave();
        if (!TryPrepareDeliveryUnload(state))
        {
            if (Time.time >= nextDeliveryWarning)
            {
                nextDeliveryWarning = Time.time + 5f;
                ShowOwnerStatus("The delivery cargo is missing; the mission cannot be completed.");
            }
            return;
        }
        int balance;
        try { balance = HostInventoryStore.CompleteDelivery(playerId, DeliveryQuantity, state); }
        catch (IOException exception) { ReportDeliveryError(exception); return; }
        catch (UnauthorizedAccessException exception) { ReportDeliveryError(exception); return; }
        catch (InvalidDataException exception) { ReportDeliveryError(exception); return; }
        catch (ArgumentException exception) { ReportDeliveryError(exception); return; }
        barge.ApplySave(state);
        credits.Value = balance;
        deliveryBargeId = Vehicle.NoRider;
        deliveryStage.Value = 0;
        ShowOwnerStatus("Delivery complete: earned 1,000 credits.");
    }

    internal static bool TryPrepareDeliveryLoad(HostInventoryStore.SavedVehicle state, int cargoSlotCount)
    {
        int slotsNeeded = DeliveryQuantity / Vehicle.FreightBargeMaximumStackSize;
        if (state.cargo.Count != 0 || cargoSlotCount < slotsNeeded) return false;
        for (int i = 0; i < slotsNeeded; i++)
            state.cargo.Add(new HostInventoryStore.SavedItem
            {
                itemId = DeliveryCargoId, itemName = "Mission Cargo",
                count = Vehicle.FreightBargeMaximumStackSize
            });
        return true;
    }

    internal static bool TryPrepareDeliveryUnload(HostInventoryStore.SavedVehicle state)
    {
        int quantity = 0;
        foreach (HostInventoryStore.SavedItem item in state.cargo)
            if (item.itemId == DeliveryCargoId) quantity += item.count;
        if (quantity != DeliveryQuantity) return false;
        state.cargo.RemoveAll(item => item.itemId == DeliveryCargoId);
        return true;
    }

    private void ReportDeliveryError(Exception exception)
    {
        Debug.LogError($"Could not save delivery: {exception.Message}", this);
        nextDeliveryCheck = Time.time + 5f;
        if (Time.time >= nextDeliveryWarning)
        {
            nextDeliveryWarning = Time.time + 5f;
            ShowOwnerStatus("Delivery save failed. Check the host log.");
        }
    }

    private void UpdateDeliveryTiles()
    {
        if (deliveryStage.Value == 0)
        {
            DestroyDeliveryTiles();
            return;
        }
        if (deliveryStage.Value == 2 && loadTile != null)
        {
            Destroy(loadTile);
            loadTile = null;
        }
        bool needsLoad = deliveryStage.Value == 1
            && (loadTile == null || renderedLoadPosition != deliveryLoadPosition.Value);
        bool needsUnload = unloadTile == null || renderedUnloadPosition != deliveryUnloadPosition.Value;
        if (!needsLoad && !needsUnload) return;
        if (Time.time < nextDeliveryVisualRetry) return;
        UnevenGround terrain = FindAnyObjectByType<UnevenGround>();
        Collider ground = terrain != null ? terrain.GetComponent<Collider>() : null;
        if (ground == null)
        {
            Debug.LogError("Cannot display delivery tiles: terrain collider is missing.", this);
            nextDeliveryVisualRetry = Time.time + 5f;
            return;
        }
        if (needsLoad)
        {
            if (loadTile != null) Destroy(loadTile);
            renderedLoadPosition = deliveryLoadPosition.Value;
            loadTile = DeliveryTileVisual.Create(ground, renderedLoadPosition, DeliveryTileHalfSize,
                "LOAD", new Color(0.1f, 0.8f, 1f));
        }
        if (needsUnload)
        {
            if (unloadTile != null) Destroy(unloadTile);
            renderedUnloadPosition = deliveryUnloadPosition.Value;
            unloadTile = DeliveryTileVisual.Create(ground, renderedUnloadPosition, DeliveryTileHalfSize,
                "UNLOAD", new Color(1f, 0.55f, 0.08f));
        }
        if ((deliveryStage.Value == 1 && loadTile == null) || unloadTile == null)
            nextDeliveryVisualRetry = Time.time + 5f;
    }

    private void DestroyDeliveryTiles()
    {
        if (loadTile != null) Destroy(loadTile);
        if (unloadTile != null) Destroy(unloadTile);
        loadTile = null;
        unloadTile = null;
    }

    [ServerRpc]
    private void RequestGarageVehicleServerRpc(int index, ServerRpcParams rpcParams = default)
    {
        if (rpcParams.Receive.SenderClientId != OwnerClientId || !IsReady) return;
        foreach (GarageTerminal garage in FindObjectsByType<GarageTerminal>())
        {
            if (!garage.IsSpawned || !garage.CanInteract(transform.position)) continue;
            garage.TrySpawn(index, out string message);
            ShowOwnerStatus(message);
            return;
        }
        ShowOwnerStatus("Move closer to the garage terminal.");
    }

    public void RequestUse(int slotIndex)
    {
        if (IsOwner && IsSpawned && IsReady)
        {
            RequestUseServerRpc(slotIndex);
        }
    }

    public void RequestDrop(int slotIndex)
    {
        if (IsOwner && IsSpawned && IsReady)
        {
            RequestDropServerRpc(slotIndex);
        }
    }

    public void RequestSplit(int slotIndex)
    {
        if (IsOwner && IsSpawned && IsReady)
        {
            RequestSplitServerRpc(slotIndex);
        }
    }

    public void RequestCombine(int slotIndex)
    {
        if (IsOwner && IsSpawned && IsReady)
        {
            RequestCombineServerRpc(slotIndex);
        }
    }

    public void RequestAssembly(int metalSlot, int petrochemicalSlot)
    {
        RequestAssembly("engine", metalSlot, petrochemicalSlot);
    }

    public void RequestAssembly(string schematicId, int firstResourceSlot, int secondResourceSlot)
    {
        if (IsOwner && IsSpawned && IsReady && IsValidSchematicId(schematicId))
            AssembleServerRpc(new FixedString32Bytes(schematicId), firstResourceSlot, secondResourceSlot);
    }

    public void RequestExperiment(int slotIndex)
    {
        RequestExperiment("engine", slotIndex);
    }

    public void RequestExperiment(string schematicId, int slotIndex)
    {
        if (IsOwner && IsSpawned && IsReady && IsValidSchematicId(schematicId))
            ExperimentCraftServerRpc(new FixedString32Bytes(schematicId), slotIndex);
    }

    public void RequestFinishCraft(int slotIndex)
    {
        RequestFinishCraft("engine", slotIndex);
    }

    public void RequestFinishCraft(string schematicId, int slotIndex)
    {
        if (IsOwner && IsSpawned && IsReady && IsValidSchematicId(schematicId))
            FinishCraftServerRpc(new FixedString32Bytes(schematicId), slotIndex);
    }

    private static bool IsValidSchematicId(string schematicId)
    {
        return schematicId == "engine" || schematicId == "power" || schematicId == "surveying_tool";
    }

    private bool CanCraft()
    {
        CraftingTerminal[] terminals = FindObjectsByType<CraftingTerminal>();
        foreach (CraftingTerminal terminal in terminals)
            if (terminal.isActiveAndEnabled && terminal.IsWithinRange(transform.position)) return true;
        ShowOwnerStatus("Move closer to a crafting terminal.");
        return false;
    }

    [ServerRpc]
    private void AssembleServerRpc(FixedString32Bytes schematicId, int firstSlot, int secondSlot,
        ServerRpcParams rpcParams = default)
    {
        if (rpcParams.Receive.SenderClientId != OwnerClientId || !IsReady || !CanCraft()) return;
        CraftingSchematic recipe = CraftingSchematic.LoadById(schematicId.ToString());
        if (recipe == null)
        {
            Debug.LogError("Crafting schematic is missing or invalid.", this);
            ShowOwnerStatus("Crafting schematic is unavailable. Check the host log.");
            return;
        }
        List<HostInventoryStore.SavedItem> items = CreateSavedItems();
        bool success = UnityEngine.Random.Range(0, 100) >= 10;
        if (!EngineCrafting.TryAssemble(items, recipe, firstSlot, secondSlot, success, out string message))
        {
            if (message == "Crafting schematic is missing or invalid.") Debug.LogError(message, this);
            ShowOwnerStatus(message);
            return;
        }
        if (!TrySave(items)) return;
        ApplySavedItems(items);
        ShowOwnerStatus(message);
    }

    [ServerRpc]
    private void ExperimentCraftServerRpc(FixedString32Bytes schematicId, int slotIndex,
        ServerRpcParams rpcParams = default)
    {
        if (rpcParams.Receive.SenderClientId != OwnerClientId || !IsReady || !CanCraft()) return;
        CraftingSchematic recipe = CraftingSchematic.LoadById(schematicId.ToString());
        if (recipe == null)
        {
            Debug.LogError("Crafting schematic is missing or invalid.", this);
            ShowOwnerStatus("Crafting schematic is unavailable. Check the host log.");
            return;
        }
        if (!recipe.usesExperimentation || slotIndex < 0 || slotIndex >= slots.Count
            || slots[slotIndex].ItemId.ToString() != recipe.prototypeId
            || slots[slotIndex].ExperimentPoints <= 0)
        {
            ShowOwnerStatus("Select a prototype with experiment points remaining.");
            return;
        }
        List<HostInventoryStore.SavedItem> items = CreateSavedItems();
        HostInventoryStore.SavedItem prototype = items[slotIndex];
        bool success = UnityEngine.Random.Range(0, 100) < 75;
        if (!EngineCrafting.TryExperiment(prototype, recipe.prototypeId, success))
        {
            ShowOwnerStatus("Invalid engine prototype.");
            return;
        }
        if (!TrySave(items)) return;
        ApplySavedItems(items);
        ShowOwnerStatus(success ? "Experiment succeeded: speed increased."
            : "Experiment failed: speed decreased.");
    }

    [ServerRpc]
    private void FinishCraftServerRpc(FixedString32Bytes schematicId, int slotIndex,
        ServerRpcParams rpcParams = default)
    {
        if (rpcParams.Receive.SenderClientId != OwnerClientId || !IsReady || !CanCraft()) return;
        CraftingSchematic recipe = CraftingSchematic.LoadById(schematicId.ToString());
        if (recipe == null)
        {
            Debug.LogError("Crafting schematic is missing or invalid.", this);
            ShowOwnerStatus("Crafting schematic is unavailable. Check the host log.");
            return;
        }
        if (!recipe.usesExperimentation || slotIndex < 0 || slotIndex >= slots.Count
            || slots[slotIndex].ItemId.ToString() != recipe.prototypeId)
        {
            ShowOwnerStatus("Select a valid crafting prototype.");
            return;
        }
        List<HostInventoryStore.SavedItem> items = CreateSavedItems();
        items[slotIndex].itemId = recipe.outputId;
        items[slotIndex].itemName = recipe.displayName;
        items[slotIndex].experimentPoints = 0;
        if (!TrySave(items)) return;
        ApplySavedItems(items);
        ShowOwnerStatus($"{recipe.displayName} completed.");
    }

    private void ShowOwnerStatus(string message)
    {
        ShowStatusClientRpc(new FixedString128Bytes(message), new ClientRpcParams
        {
            Send = new ClientRpcSendParams { TargetClientIds = new[] { OwnerClientId } }
        });
    }

    [ServerRpc]
    private void RequestPowerCubeServerRpc(bool rechargeable, ServerRpcParams rpcParams = default)
    {
        if (rpcParams.Receive.SenderClientId != OwnerClientId || !IsReady) return;

        bool vendorNearby = false;
        foreach (PowerCubeVendor vendor in FindObjectsByType<PowerCubeVendor>())
        {
            if (vendor.CanInteract(transform.position))
            {
                vendorNearby = true;
                break;
            }
        }

        if (!vendorNearby)
        {
            ShowOwnerStatus("Move closer to a power cube vending machine.");
            return;
        }

        List<HostInventoryStore.SavedItem> items = CreateSavedItems();
        string itemId = rechargeable ? "rechargeable_power_cube" : "power_cube";
        string itemName = rechargeable ? "Rechargeable Power Cube" : "Power Cube";
        if (!TryAddItem(items, itemId, itemName, 1))
        {
            ShowOwnerStatus("Your inventory is full.");
            return;
        }

        if (!TrySave(items)) return;
        ApplySavedItems(items);
        ShowOwnerStatus($"Received a free {itemName}.");
    }

    public bool TransferVehicleItem(Vehicle vehicle, int playerSlot, int vehicleSlot, bool toVehicle, string expectedItemId)
    {
        if (!IsServer || !IsReady || vehicle == null || !vehicle.IsReady
            || !vehicle.CanTransferItems(NetworkObjectId)
            || (vehicle.IsFreightBarge && vehicleSlot <= vehicle.PowerSlotCount)
            || vehicleSlot < 0 || vehicleSlot >= vehicle.CargoSlotCount + 1 + vehicle.PowerSlotCount)
            return false;
        if (expectedItemId == DeliveryCargoId)
        {
            ShowOwnerStatus("Mission cargo cannot be transferred.");
            return false;
        }

        List<HostInventoryStore.SavedItem> items = CreateSavedItems();
        HostInventoryStore.SavedVehicle state = vehicle.CreateSave();
        if (toVehicle)
        {
            if (playerSlot < 0 || playerSlot >= items.Count || items[playerSlot].itemId != expectedItemId)
                return false;
            HostInventoryStore.SavedItem source = items[playerSlot];
            if (vehicleSlot == 0)
            {
                if (state.engineInstalled || source.itemId != "engine_cube") return false;
                state.engineInstalled = true;
                state.engineQuality = source.quality;
                state.engineSpeed = source.speed;
                state.engineExperimentPoints = source.experimentPoints;
            }
            else if (vehicleSlot <= vehicle.PowerSlotCount)
            {
                if (source.itemId != "power_cube" && source.itemId != "rechargeable_power_cube") return false;
                if (vehicleSlot == 1)
                {
                    if (state.powerInstalled) return false;
                    state.powerInstalled = true;
                    state.powerRechargeable = source.itemId == "rechargeable_power_cube";
                    state.powerQuality = source.quality;
                    state.powerEnergyUsed = source.energyUsed;
                }
                else
                {
                    int index = vehicleSlot - 2;
                    if (state.extraPowerSlots[index].installed) return false;
                    state.extraPowerSlots[index] = new HostInventoryStore.SavedPowerSlot
                    {
                        installed = true, rechargeable = source.itemId == "rechargeable_power_cube",
                        quality = source.quality, energyUsed = source.energyUsed
                    };
                }
            }
            else
            {
                if (!vehicle.CanAcceptCargoItem) return false;
                int index = vehicleSlot - 1 - vehicle.PowerSlotCount;
                if (index < state.cargo.Count)
                {
                    HostInventoryStore.SavedItem target = state.cargo[index];
                    if (source.itemId == "engine_prototype" || !SameItem(target, source)
                        || target.count >= vehicle.MaximumCargoStackSize) return false;
                    target.count++;
                }
                else if (index == state.cargo.Count)
                {
                    state.cargo.Add(new HostInventoryStore.SavedItem
                    {
                        itemId = source.itemId,
                        itemName = source.itemName,
                        count = 1,
                        quality = source.quality,
                        conductivity = source.conductivity,
                        speed = source.speed,
                        experimentPoints = source.experimentPoints,
                        energyUsed = source.energyUsed,
                        potentialEnergy = source.potentialEnergy,
                        coldResistance = source.coldResistance,
                        decayResistance = source.decayResistance,
                        entangleResistance = source.entangleResistance
                    });
                }
                else return false;
            }
            if (--source.count == 0) items.RemoveAt(playerSlot);
        }
        else
        {
            string itemId;
            string itemName;
            int quality = 0;
            int conductivity = 0;
            int speed = 0;
            int experimentPoints = 0;
            float energyUsed = 0f;
            int potentialEnergy = 0;
            int coldResistance = 0;
            int decayResistance = 0;
            int entangleResistance = 0;
            if (vehicleSlot == 0)
            {
                if (!state.engineInstalled) return false;
                itemId = "engine_cube";
                itemName = "Engine Cube";
                quality = state.engineQuality;
                speed = state.engineSpeed;
                experimentPoints = state.engineExperimentPoints;
            }
            else if (vehicleSlot <= vehicle.PowerSlotCount)
            {
                HostInventoryStore.SavedPowerSlot slot = vehicleSlot == 1
                    ? new HostInventoryStore.SavedPowerSlot
                    {
                        installed = state.powerInstalled, rechargeable = state.powerRechargeable,
                        quality = state.powerQuality, energyUsed = state.powerEnergyUsed
                    }
                    : state.extraPowerSlots[vehicleSlot - 2];
                if (!slot.installed) return false;
                itemId = slot.rechargeable ? "rechargeable_power_cube" : "power_cube";
                itemName = slot.rechargeable ? "Rechargeable Power Cube" : "Power Cube";
                quality = slot.quality;
                energyUsed = slot.energyUsed;
            }
            else
            {
                int index = vehicleSlot - 1 - vehicle.PowerSlotCount;
                if (index >= state.cargo.Count) return false;
                itemId = state.cargo[index].itemId;
                itemName = state.cargo[index].itemName;
                quality = state.cargo[index].quality;
                conductivity = state.cargo[index].conductivity;
                speed = state.cargo[index].speed;
                experimentPoints = state.cargo[index].experimentPoints;
                energyUsed = state.cargo[index].energyUsed;
                potentialEnergy = state.cargo[index].potentialEnergy;
                coldResistance = state.cargo[index].coldResistance;
                decayResistance = state.cargo[index].decayResistance;
                entangleResistance = state.cargo[index].entangleResistance;
            }
            if (itemId != expectedItemId
                || !TryAddItem(items, itemId, itemName, 1, quality, speed, experimentPoints, conductivity, energyUsed,
                    potentialEnergy, coldResistance, decayResistance, entangleResistance)) return false;
            if (vehicleSlot == 0)
            {
                state.engineInstalled = false;
                state.isOn = false;
            }
            else if (vehicleSlot <= vehicle.PowerSlotCount)
                Vehicle.RemovePowerCube(state, vehicleSlot - 1);
            else
            {
                int index = vehicleSlot - 1 - vehicle.PowerSlotCount;
                if (--state.cargo[index].count == 0) state.cargo.RemoveAt(index);
            }
        }

        try
        {
            HostInventoryStore.SaveInventory(playerId, items, vehicle: state);
        }
        catch (IOException exception) { ReportSaveError(exception.Message); return false; }
        catch (UnauthorizedAccessException exception) { ReportSaveError(exception.Message); return false; }
        catch (InvalidDataException exception) { ReportSaveError(exception.Message); return false; }
        catch (ArgumentException exception) { ReportSaveError(exception.Message); return false; }
        ApplySavedItems(items);
        vehicle.ApplySave(state);
        return true;
    }

    [ServerRpc]
    private void RegisterPlayerServerRpc(FixedString64Bytes authenticatedPlayerId, ServerRpcParams rpcParams = default)
    {
        if (rpcParams.Receive.SenderClientId != OwnerClientId) return;

        playerId = authenticatedPlayerId.ToString();
        if (string.IsNullOrWhiteSpace(playerId))
        {
            ReportLoadError("The player ID was empty.");
            return;
        }

        try
        {
            ApplySavedItems(HostInventoryStore.LoadInventory(playerId));
            credits.Value = HostInventoryStore.LoadCredits(playerId);
            collectedPickupIds.Clear();

            List<string> savedPickupIds = HostInventoryStore.LoadCollectedPickups();
            for (int i = 0; i < savedPickupIds.Count; i++)
            {
                string pickupId = savedPickupIds[i];
                if (!string.IsNullOrWhiteSpace(pickupId)
                    && System.Text.Encoding.UTF8.GetByteCount(pickupId) <= 29)
                {
                    collectedPickupIds.Add(pickupId);
                }
            }

            List<HostInventoryStore.SavedPickup> savedDroppedPickups = HostInventoryStore.LoadDroppedPickups();
            inventoryReady.Value = true;
            foreach (string pickupId in collectedPickupIds)
            {
                SetPickupCollectedClientRpc(new FixedString32Bytes(pickupId));
            }

            for (int i = 0; i < savedDroppedPickups.Count; i++)
            {
                HostInventoryStore.SavedPickup pickup = savedDroppedPickups[i];
                if (pickup.itemId == "scrap" || pickup.itemId == "radioactive"
                    || pickup.itemId == "power_cube" || pickup.itemId == "rechargeable_power_cube") continue;
                SpawnDroppedPickupClientRpc(
                    pickup.pickupId,
                    pickup.itemId,
                    pickup.itemName,
                    pickup.count,
                    new Vector3(pickup.x, pickup.y, pickup.z), pickup.quality, pickup.speed,
                    pickup.experimentPoints, pickup.conductivity, pickup.energyUsed, pickup.potentialEnergy,
                    pickup.coldResistance, pickup.decayResistance, pickup.entangleResistance);
            }
        }
        catch (IOException exception)
        {
            ReportLoadError(exception.Message);
        }
        catch (UnauthorizedAccessException exception)
        {
            ReportLoadError(exception.Message);
        }
        catch (ArgumentException exception)
        {
            ReportLoadError(exception.Message);
        }
        catch (InvalidDataException exception)
        {
            ReportLoadError(exception.Message);
        }
    }

    [ServerRpc]
    private void RequestPickupServerRpc(FixedString32Bytes requestedPickupId, ServerRpcParams rpcParams = default)
    {
        if (rpcParams.Receive.SenderClientId != OwnerClientId || !inventoryReady.Value) return;

        string pickupId = requestedPickupId.ToString();
        if (collectedPickupIds.Contains(pickupId))
        {
            ShowStatusClientRpc(new FixedString128Bytes("That item has already been collected."));
            return;
        }

        WorldPickup pickup = FindPickup(pickupId);
        if (pickup == null || !pickup.CanBePickedUp)
        {
            ShowStatusClientRpc(new FixedString128Bytes("That item is no longer available."));
            return;
        }

        if (!PlayerInteraction.IsWithinItemInteractionRange(transform.position, pickup.transform.position))
        {
            ShowStatusClientRpc(new FixedString128Bytes("Move closer to collect that item."));
            return;
        }

        List<HostInventoryStore.SavedItem> updatedItems = CreateSavedItems();
        if (!TryAddItem(updatedItems, pickup.ItemId, pickup.ItemName, pickup.ItemCount, pickup.Quality,
            pickup.Speed, pickup.ExperimentPoints, pickup.Conductivity, pickup.EnergyUsed, pickup.PotentialEnergy,
            pickup.ColdResistance, pickup.DecayResistance, pickup.EntangleResistance))
        {
            ShowStatusClientRpc(new FixedString128Bytes("Your inventory is full."));
            return;
        }

        if (!TrySave(updatedItems, pickupId, null, pickupId)) return;

        collectedPickupIds.Add(pickupId);
        ApplySavedItems(updatedItems);
        SetPickupCollectedClientRpc(requestedPickupId);
        ShowStatusClientRpc(new FixedString128Bytes($"Picked up {pickup.ItemCount} {pickup.ItemName}."));
    }

    [ServerRpc]
    private void RequestUseServerRpc(int slotIndex, ServerRpcParams rpcParams = default)
    {
        if (rpcParams.Receive.SenderClientId != OwnerClientId || !inventoryReady.Value) return;
        if (slotIndex < 0 || slotIndex >= slots.Count) return;

        InventorySlot selectedItem = slots[slotIndex];
        if (selectedItem.ItemId.ToString() == "surveying_tool")
        {
            surveyingToolActive.Value = !surveyingToolActive.Value;
            ShowStatusClientRpc(new FixedString128Bytes(
                surveyingToolActive.Value ? "Surveying tool activated." : "Surveying tool deactivated."));
            return;
        }

        List<HostInventoryStore.SavedItem> updatedItems = CreateSavedItems();
        if (selectedItem.Count <= 1)
        {
            updatedItems.RemoveAt(slotIndex);
        }
        else
        {
            updatedItems[slotIndex].count--;
        }

        if (!TrySave(updatedItems)) return;

        ApplySavedItems(updatedItems);
        ShowStatusClientRpc(new FixedString128Bytes($"Used {selectedItem.ItemName.ToString()}."));
    }

    [ServerRpc]
    private void RequestDropServerRpc(int slotIndex, ServerRpcParams rpcParams = default)
    {
        if (rpcParams.Receive.SenderClientId != OwnerClientId || !inventoryReady.Value) return;
        if (slotIndex < 0 || slotIndex >= slots.Count) return;

        InventorySlot selectedItem = slots[slotIndex];
        if (selectedItem.Count <= 0) return;

        string pickupId = $"drop-{Guid.NewGuid():N}".Substring(0, 29);
        Vector3 position = GetDropPosition();
        List<HostInventoryStore.SavedItem> updatedItems = CreateSavedItems();
        updatedItems.RemoveAt(slotIndex);

        HostInventoryStore.SavedPickup droppedPickup = new HostInventoryStore.SavedPickup
        {
            pickupId = pickupId,
            itemId = selectedItem.ItemId.ToString(),
            itemName = selectedItem.ItemName.ToString(),
            count = selectedItem.Count,
            quality = selectedItem.Quality,
            conductivity = selectedItem.Conductivity,
            speed = selectedItem.Speed,
            experimentPoints = selectedItem.ExperimentPoints,
            energyUsed = selectedItem.EnergyUsed,
            potentialEnergy = selectedItem.PotentialEnergy,
            coldResistance = selectedItem.ColdResistance,
            decayResistance = selectedItem.DecayResistance,
            entangleResistance = selectedItem.EntangleResistance,
            x = position.x,
            y = position.y,
            z = position.z
        };

        if (!TrySave(updatedItems, null, droppedPickup)) return;

        if (selectedItem.ItemId.ToString() == "surveying_tool"
            && !updatedItems.Exists(item => item.itemId == "surveying_tool"))
        {
            surveyingToolActive.Value = false;
        }
        ApplySavedItems(updatedItems);
        SpawnDroppedPickupClientRpc(
            pickupId,
            droppedPickup.itemId,
            droppedPickup.itemName,
            droppedPickup.count,
            position, droppedPickup.quality, droppedPickup.speed, droppedPickup.experimentPoints,
            droppedPickup.conductivity, droppedPickup.energyUsed, droppedPickup.potentialEnergy,
            droppedPickup.coldResistance, droppedPickup.decayResistance, droppedPickup.entangleResistance);
        ShowStatusClientRpc(new FixedString128Bytes($"Dropped {droppedPickup.count} {droppedPickup.itemName}."));
    }

    [ServerRpc]
    private void RequestSplitServerRpc(int slotIndex, ServerRpcParams rpcParams = default)
    {
        if (rpcParams.Receive.SenderClientId != OwnerClientId || !inventoryReady.Value) return;
        if (slotIndex < 0 || slotIndex >= slots.Count) return;

        InventorySlot selectedItem = slots[slotIndex];
        if (selectedItem.Count < 2)
        {
            ShowStatusClientRpc(new FixedString128Bytes("A stack needs at least two items to split."));
            return;
        }

        if (slots.Count >= MaximumSlots)
        {
            ShowStatusClientRpc(new FixedString128Bytes("Your inventory has no free slot for the split."));
            return;
        }

        int newStackCount = selectedItem.Count / 2;
        int remainingCount = selectedItem.Count - newStackCount;
        List<HostInventoryStore.SavedItem> updatedItems = CreateSavedItems();
        updatedItems[slotIndex].count = remainingCount;
        updatedItems.Insert(slotIndex + 1, new HostInventoryStore.SavedItem
        {
            itemId = selectedItem.ItemId.ToString(),
            itemName = selectedItem.ItemName.ToString(),
            count = newStackCount,
            quality = selectedItem.Quality,
            conductivity = selectedItem.Conductivity,
            speed = selectedItem.Speed,
            experimentPoints = selectedItem.ExperimentPoints,
            energyUsed = selectedItem.EnergyUsed,
            potentialEnergy = selectedItem.PotentialEnergy,
            coldResistance = selectedItem.ColdResistance,
            decayResistance = selectedItem.DecayResistance,
            entangleResistance = selectedItem.EntangleResistance
        });

        if (!TrySave(updatedItems)) return;

        ApplySavedItems(updatedItems);
        ShowStatusClientRpc(new FixedString128Bytes(
            $"Split into stacks of {remainingCount} and {newStackCount}."));
    }

    [ServerRpc]
    private void RequestCombineServerRpc(int slotIndex, ServerRpcParams rpcParams = default)
    {
        if (rpcParams.Receive.SenderClientId != OwnerClientId || !inventoryReady.Value) return;
        if (slotIndex < 0 || slotIndex >= slots.Count) return;

        InventorySlot selectedItem = slots[slotIndex];
        string itemId = selectedItem.ItemId.ToString();
        string itemName = selectedItem.ItemName.ToString();
        List<HostInventoryStore.SavedItem> currentItems = CreateSavedItems();
        int firstMatchingIndex = -1;
        int matchingStackCount = 0;
        int remainingCount = 0;

        for (int i = 0; i < slots.Count; i++)
        {
            if (SameItem(slots[i], selectedItem))
            {
                if (firstMatchingIndex < 0) firstMatchingIndex = i;
                matchingStackCount++;
                remainingCount += slots[i].Count;
            }
        }

        if (matchingStackCount < 2)
        {
            ShowStatusClientRpc(new FixedString128Bytes("There are no matching stacks to combine."));
            return;
        }

        List<HostInventoryStore.SavedItem> combinedItems = new List<HostInventoryStore.SavedItem>(currentItems.Count);
        for (int i = 0; i < currentItems.Count; i++)
        {
            if (SameItem(slots[i], selectedItem))
            {
                if (i == firstMatchingIndex)
                {
                    while (remainingCount > 0)
                    {
                        int stackCount = Mathf.Min(remainingCount, MaximumStackSize);
                        combinedItems.Add(new HostInventoryStore.SavedItem
                        {
                            itemId = itemId,
                            itemName = itemName,
                            count = stackCount,
                            quality = selectedItem.Quality,
                            conductivity = selectedItem.Conductivity,
                            speed = selectedItem.Speed,
                            experimentPoints = selectedItem.ExperimentPoints,
                            energyUsed = selectedItem.EnergyUsed,
                            potentialEnergy = selectedItem.PotentialEnergy,
                            coldResistance = selectedItem.ColdResistance,
                            decayResistance = selectedItem.DecayResistance,
                            entangleResistance = selectedItem.EntangleResistance
                        });
                        remainingCount -= stackCount;
                    }
                }

                continue;
            }

            combinedItems.Add(currentItems[i]);
        }

        if (!TrySave(combinedItems)) return;

        ApplySavedItems(combinedItems);
        ShowStatusClientRpc(new FixedString128Bytes($"Combined {matchingStackCount} matching stacks."));
    }

    [ClientRpc]
    private void SpawnDroppedPickupClientRpc(
        string pickupId,
        string itemId,
        string itemName,
        int itemCount,
        Vector3 position, int quality, int speed, int experimentPoints, int conductivity, float energyUsed,
        int potentialEnergy, int coldResistance, int decayResistance, int entangleResistance)
    {
        WorldPickup.SpawnDroppedReplica(pickupId, itemId, itemName, itemCount, position,
            quality, speed, experimentPoints, conductivity, energyUsed,
            potentialEnergy, coldResistance, decayResistance, entangleResistance);
    }

    [ClientRpc]
    private void SetPickupCollectedClientRpc(FixedString32Bytes pickupId)
    {
        WorldPickup[] pickups = FindObjectsByType<WorldPickup>(FindObjectsInactive.Include);

        for (int i = 0; i < pickups.Length; i++)
        {
            if (pickups[i].PickupId == pickupId.ToString())
            {
                pickups[i].SetCollected();
                return;
            }
        }
    }

    [ClientRpc]
    private void ShowStatusClientRpc(FixedString128Bytes message, ClientRpcParams clientRpcParams = default)
    {
        SetLocalStatus(message.ToString());
    }

    private bool TryAddItem(List<HostInventoryStore.SavedItem> items, string itemId, string itemName, int count,
        int quality = 0, int speed = 0, int experimentPoints = 0, int conductivity = 0, float energyUsed = 0f,
        int potentialEnergy = 0, int coldResistance = 0, int decayResistance = 0, int entangleResistance = 0)
    {
        if (count <= 0) return false;

        int remaining = count;
        for (int i = 0; i < items.Count; i++)
        {
            if (itemId != "engine_prototype" && items[i].itemId == itemId && items[i].quality == quality
                && items[i].conductivity == conductivity && items[i].speed == speed
                && items[i].experimentPoints == experimentPoints && items[i].energyUsed == energyUsed
                && items[i].potentialEnergy == potentialEnergy && items[i].coldResistance == coldResistance
                && items[i].decayResistance == decayResistance && items[i].entangleResistance == entangleResistance
                && items[i].count < MaximumStackSize)
            {
                int amountToAdd = Mathf.Min(remaining, MaximumStackSize - items[i].count);
                items[i].count += amountToAdd;
                remaining -= amountToAdd;
                if (remaining == 0) return true;
            }
        }

        while (remaining > 0 && items.Count < MaximumSlots)
        {
            int amountToAdd = Mathf.Min(remaining, MaximumStackSize);
            items.Add(new HostInventoryStore.SavedItem
            {
                itemId = itemId,
                itemName = itemName,
                count = amountToAdd,
                quality = quality,
                conductivity = conductivity,
                speed = speed,
                experimentPoints = experimentPoints,
                energyUsed = energyUsed,
                potentialEnergy = potentialEnergy,
                coldResistance = coldResistance,
                decayResistance = decayResistance,
                entangleResistance = entangleResistance
            });
            remaining -= amountToAdd;
        }

        return remaining == 0;
    }

    private List<HostInventoryStore.SavedItem> CreateSavedItems()
    {
        List<HostInventoryStore.SavedItem> savedItems = new List<HostInventoryStore.SavedItem>(slots.Count);
        for (int i = 0; i < slots.Count; i++)
        {
            InventorySlot slot = slots[i];
            savedItems.Add(new HostInventoryStore.SavedItem
            {
                itemId = slot.ItemId.ToString(),
                itemName = slot.ItemName.ToString(),
                count = slot.Count,
                quality = slot.Quality,
                conductivity = slot.Conductivity,
                speed = slot.Speed,
                experimentPoints = slot.ExperimentPoints,
                energyUsed = slot.EnergyUsed,
                potentialEnergy = slot.PotentialEnergy,
                coldResistance = slot.ColdResistance,
                decayResistance = slot.DecayResistance,
                entangleResistance = slot.EntangleResistance
            });
        }

        return savedItems;
    }

    private void ApplySavedItems(List<HostInventoryStore.SavedItem> savedItems)
    {
        slots.Clear();
        for (int i = 0; i < savedItems.Count && i < MaximumSlots; i++)
        {
            HostInventoryStore.SavedItem item = savedItems[i];
            if (item == null || string.IsNullOrWhiteSpace(item.itemId)
                || string.IsNullOrWhiteSpace(item.itemName) || item.count <= 0)
            {
                continue;
            }

            slots.Add(new InventorySlot(item.itemId, item.itemName, Mathf.Min(item.count, MaximumStackSize),
                item.quality, item.speed, item.experimentPoints, item.conductivity, item.energyUsed,
                item.potentialEnergy, item.coldResistance, item.decayResistance, item.entangleResistance));
        }
    }

    private static bool SameItem(HostInventoryStore.SavedItem a, HostInventoryStore.SavedItem b)
    {
        return a.itemId == b.itemId && a.quality == b.quality && a.conductivity == b.conductivity && a.speed == b.speed
            && a.experimentPoints == b.experimentPoints && a.energyUsed == b.energyUsed
            && a.potentialEnergy == b.potentialEnergy && a.coldResistance == b.coldResistance
            && a.decayResistance == b.decayResistance && a.entangleResistance == b.entangleResistance;
    }

    public static bool SameItem(InventorySlot a, InventorySlot b)
    {
        return a.ItemId.ToString() != "engine_prototype"
            && a.ItemId.Equals(b.ItemId) && a.Quality == b.Quality
            && a.Conductivity == b.Conductivity && a.Speed == b.Speed
            && a.ExperimentPoints == b.ExperimentPoints && a.EnergyUsed == b.EnergyUsed
            && a.PotentialEnergy == b.PotentialEnergy && a.ColdResistance == b.ColdResistance
            && a.DecayResistance == b.DecayResistance && a.EntangleResistance == b.EntangleResistance;
    }

    private bool TrySave(
        List<HostInventoryStore.SavedItem> items,
        string collectedPickupId = null,
        HostInventoryStore.SavedPickup droppedPickup = null,
        string removedDroppedPickupId = null)
    {
        try
        {
            HostInventoryStore.SaveInventory(
                playerId,
                items,
                collectedPickupId,
                droppedPickup,
                removedDroppedPickupId);
            return true;
        }
        catch (IOException exception)
        {
            ReportSaveError(exception.Message);
        }
        catch (UnauthorizedAccessException exception)
        {
            ReportSaveError(exception.Message);
        }
        catch (InvalidDataException exception)
        {
            ReportSaveError(exception.Message);
        }

        return false;
    }

    private Vector3 GetDropPosition()
    {
        Vector3 position = transform.position + transform.forward * 1.5f;
        Vector3 rayOrigin = position + Vector3.up * 2f;
        if (Physics.Raycast(
                rayOrigin,
                Vector3.down,
                out RaycastHit hit,
                10f,
                Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore))
        {
            return hit.point + Vector3.up * 0.5f;
        }

        position.y -= 0.5f;
        return position;
    }

    private WorldPickup FindPickup(string pickupId)
    {
        WorldPickup[] pickups = FindObjectsByType<WorldPickup>(FindObjectsInactive.Include);

        for (int i = 0; i < pickups.Length; i++)
        {
            if (pickups[i].PickupId == pickupId)
            {
                return pickups[i];
            }
        }

        return null;
    }

    private void ReportLoadError(string details)
    {
        Debug.LogError($"Could not load host inventory for player {playerId}: {details}", this);
        ShowStatusClientRpc(new FixedString128Bytes("Inventory could not be loaded. Check the host log."));
    }

    private void ReportSaveError(string details)
    {
        Debug.LogError($"Could not save host inventory for player {playerId}: {details}", this);
        ShowStatusClientRpc(new FixedString128Bytes("Inventory could not be saved. Check the host log."));
    }

    private void SetLocalStatus(string message)
    {
        statusMessage = message;
        statusExpiresAt = Time.unscaledTime + 4f;
    }
}

public sealed class DeliveryTileVisual : MonoBehaviour
{
    private Mesh tileMesh;
    private Material tileMaterial;

    public static GameObject Create(Collider ground, Vector3 center, float halfSize, string label, Color color)
    {
        const int subdivisions = 24;
        Vector3[] vertices = new Vector3[(subdivisions + 1) * (subdivisions + 1)];
        int[] triangles = new int[subdivisions * subdivisions * 6];
        Bounds bounds = ground.bounds;
        for (int z = 0; z <= subdivisions; z++)
        for (int x = 0; x <= subdivisions; x++)
        {
            Vector3 point = new Vector3(center.x - halfSize + 2f * halfSize * x / subdivisions,
                bounds.max.y + 2f, center.z - halfSize + 2f * halfSize * z / subdivisions);
            if (!ground.Raycast(new Ray(point, Vector3.down), out RaycastHit hit, bounds.size.y + 4f))
            {
                Debug.LogError($"Cannot draw {label} tile: a terrain sample was not found.");
                return null;
            }
            vertices[z * (subdivisions + 1) + x] = hit.point - center + Vector3.up * 0.1f;
        }
        int index = 0;
        for (int z = 0; z < subdivisions; z++)
        for (int x = 0; x < subdivisions; x++)
        {
            int a = z * (subdivisions + 1) + x;
            int b = a + subdivisions + 1;
            triangles[index++] = a; triangles[index++] = b; triangles[index++] = a + 1;
            triangles[index++] = a + 1; triangles[index++] = b; triangles[index++] = b + 1;
        }
        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null) shader = Shader.Find("Standard");
        if (shader == null)
        {
            Debug.LogError("Cannot display delivery tile: no suitable shader.");
            return null;
        }
        GameObject tile = new GameObject(label + " delivery tile");
        tile.layer = 2;
        tile.transform.position = center;
        DeliveryTileVisual visual = tile.AddComponent<DeliveryTileVisual>();
        visual.tileMesh = new Mesh { name = label + " delivery tile mesh" };
        visual.tileMesh.vertices = vertices;
        visual.tileMesh.triangles = triangles;
        visual.tileMesh.RecalculateNormals();
        tile.AddComponent<MeshFilter>().sharedMesh = visual.tileMesh;
        visual.tileMaterial = new Material(shader) { color = color * 0.3f };
        visual.tileMaterial.EnableKeyword("_EMISSION");
        visual.tileMaterial.SetColor("_EmissionColor", color * 2f);
        tile.AddComponent<MeshRenderer>().sharedMaterial = visual.tileMaterial;

        GameObject labelObject = new GameObject(label + " marker");
        labelObject.transform.SetParent(tile.transform, false);
        labelObject.transform.localPosition = Vector3.up * 5f;
        labelObject.transform.localScale = Vector3.one * 0.15f;
        TextMeshPro text = labelObject.AddComponent<TextMeshPro>();
        text.font = TMP_Settings.defaultFontAsset;
        text.text = label;
        text.fontSize = 48f;
        text.color = color;
        text.alignment = TextAlignmentOptions.Center;
        text.rectTransform.sizeDelta = new Vector2(30f, 4f);
        labelObject.AddComponent<LookAtCamera>();
        labelObject.AddComponent<NameplateBackground>();
        return tile;
    }

    private void OnDestroy()
    {
        if (tileMesh != null) Destroy(tileMesh);
        if (tileMaterial != null) Destroy(tileMaterial);
    }
}
