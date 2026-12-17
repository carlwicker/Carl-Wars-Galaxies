using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Unity.Collections;
using Unity.Netcode;
using Unity.Netcode.Components;
using Unity.Services.Authentication;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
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

[Serializable]
public struct WaypointData : INetworkSerializable, IEquatable<WaypointData>
{
    public FixedString64Bytes Name;
    public FixedString128Bytes Scene;
    public Vector3 Position;
    public float Radius;

    public WaypointData(string name, string scene, Vector3 position, float radius)
    {
        Name = new FixedString64Bytes(name);
        Scene = new FixedString128Bytes(scene ?? string.Empty);
        Position = position;
        Radius = radius;
    }

    public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
    {
        serializer.SerializeValue(ref Name);
        serializer.SerializeValue(ref Scene);
        serializer.SerializeValue(ref Position);
        serializer.SerializeValue(ref Radius);
    }

    public bool Equals(WaypointData other)
    {
        return Name.Equals(other.Name) && Scene.Equals(other.Scene)
            && Position.Equals(other.Position) && Radius.Equals(other.Radius);
    }

    public override bool Equals(object obj)
    {
        return obj is WaypointData other && Equals(other);
    }

    public override int GetHashCode()
    {
        unchecked
        {
            return (((Name.GetHashCode() * 397) ^ Scene.GetHashCode()) * 397
                ^ Position.GetHashCode()) * 397 ^ Radius.GetHashCode();
        }
    }
}

public sealed class PlayerInventory : NetworkBehaviour
{
    public const int MaximumSlots = 24;
    public const int MaximumStackSize = 99;
    public const string DeliveryCargoId = "delivery_cargo";
    public const string ShuttleTicketId = "shuttle_ticket";
    public const string ShuttleReturnTicketId = "shuttle_return_ticket";
    public const int ShuttleOneWayFare = 100;
    public const int ShuttleReturnFare = 180;
    private const int DeliveryQuantity = 1000;
    private const int DeliveryTransferBatch = 50;
    private const float DeliveryTransferInterval = 1f;
    private const float DeliveryTileHalfSize = 12f;
    private const float DeliveryRechargeOffsetX = DeliveryTileHalfSize + GarageTerminal.RechargePadWidth * 0.5f;
    private const float DeliveryRechargeOffsetZ = DeliveryTileHalfSize + GarageTerminal.RechargePadLength * 0.5f;
    private const float LocationSaveInterval = 15f;
    private const float HousingMaintenanceCheckInterval = 60f;
    private const float TransportRestoreWait = 3f;
    private static readonly string[] DeliveryDirections = { "N", "NE", "E", "SE", "S", "SW", "W", "NW" };
    private static float nextHousingMaintenanceCheck;
    private readonly NetworkList<InventorySlot> slots = new NetworkList<InventorySlot>(
        null,
        NetworkVariableReadPermission.Everyone,
        NetworkVariableWritePermission.Server);
    private readonly NetworkVariable<bool> inventoryReady = new NetworkVariable<bool>(
        false,
        NetworkVariableReadPermission.Everyone,
        NetworkVariableWritePermission.Server);
    private readonly NetworkList<WaypointData> waypoints = new NetworkList<WaypointData>(
        null,
        NetworkVariableReadPermission.Everyone,
        NetworkVariableWritePermission.Server);
    private readonly NetworkVariable<int> selectedWaypointIndex = new NetworkVariable<int>(
        -1,
        NetworkVariableReadPermission.Everyone,
        NetworkVariableWritePermission.Server);
    private readonly NetworkVariable<bool> surveyingToolActive = new NetworkVariable<bool>(
        false,
        NetworkVariableReadPermission.Everyone,
        NetworkVariableWritePermission.Server);
    private readonly HashSet<string> collectedPickupIds = new HashSet<string>();
    private readonly NetworkVariable<int> credits = new NetworkVariable<int>();
    private readonly NetworkVariable<int> deliveryStage = new NetworkVariable<int>();
    private readonly NetworkVariable<int> deliveryTransferred = new NetworkVariable<int>();
    private readonly NetworkVariable<Vector3> deliveryLoadPosition = new NetworkVariable<Vector3>();
    private readonly NetworkVariable<Vector3> deliveryUnloadPosition = new NetworkVariable<Vector3>();
    private readonly NetworkVariable<Vector3> deliveryLoadRechargePosition = new NetworkVariable<Vector3>();
    private readonly NetworkVariable<Vector3> deliveryUnloadRechargePosition = new NetworkVariable<Vector3>();
    private ulong deliveryBargeId = Vehicle.NoRider;
    private ulong deliveryTransferBargeId = Vehicle.NoRider;
    private float deliveryTransferElapsed;
    private float deliveryTransferLastTime;
    private bool deliveryTransferActive;
    private float nextDeliveryCheck;
    private float nextDeliveryWarning;
    private GameObject loadTile;
    private GameObject unloadTile;
    private GameObject loadRechargeTile;
    private GameObject unloadRechargeTile;
    private Vector3 renderedLoadPosition;
    private Vector3 renderedUnloadPosition;
    private Vector3 renderedLoadRechargePosition;
    private Vector3 renderedUnloadRechargePosition;
    private float nextDeliveryVisualRetry;
    private float nextHousingDoorCheck;

    private string playerId;
    private string localPlayerId;
    private float nextLocationSave;
    private HostInventoryStore.SavedPlayerLocation lastSavedLocation;
    private HostInventoryStore.SavedPlayerLocation pendingLocation;
    private bool locationRestorePending;
    private bool restoringShuttle;
    private bool savedBeforeTransportShutdown;
    private string statusMessage = string.Empty;
    private float statusExpiresAt;
    private InventorySlot[] housingStorageItems = Array.Empty<InventorySlot>();
    private string housingStorageStructureId;
    private int housingStorageTile = -1;
    private GameObject waypointBeacon;
    private Material waypointBeaconMaterial;
    private Material waypointRingMaterial;
    private Material waypointParticleMaterial;
    private Mesh waypointRingMesh;
    private ParticleSystem waypointRings;
    private ParticleSystem waypointParticles;
    private readonly Vector3[] waypointParticleOrigins = new Vector3[32];
    private float waypointParticleRemainder;
    private int waypointParticleOriginIndex;

    public NetworkList<InventorySlot> Slots => slots;
    public NetworkList<WaypointData> Waypoints => waypoints;
    public int SelectedWaypointIndex => selectedWaypointIndex.Value;
    public InventorySlot[] HousingStorageItems => housingStorageItems;
    public bool HasHousingStorageSnapshot(string structureId, int tileIndex)
        => housingStorageStructureId == structureId && housingStorageTile == tileIndex;
    public bool IsReady => inventoryReady.Value;
    internal string AuthenticatedPlayerId => playerId;
    internal string LocalPlayerId => localPlayerId;
    internal bool IsLocationRestorePending => locationRestorePending;
    public bool IsSurveyingToolActive => surveyingToolActive.Value;
    public int Credits => credits.Value;
    public string StatusMessage => Time.unscaledTime < statusExpiresAt ? statusMessage : string.Empty;
    public bool HasDeliveryMission => deliveryStage.Value != 0;
    public bool TryGetSelectedWaypoint(out WaypointData waypoint)
    {
        int index = selectedWaypointIndex.Value;
        if (index >= 0 && index < waypoints.Count)
        {
            waypoint = waypoints[index];
            return true;
        }

        waypoint = default;
        return false;
    }

    public bool IsWaypointSceneLoaded(WaypointData waypoint)
    {
        return waypoint.Scene.IsEmpty || SceneManager.GetSceneByName(waypoint.Scene.ToString()).isLoaded;
    }

    internal bool TryGetDeliveryDestination(out Vector3 destination, out bool isLoad)
    {
        isLoad = deliveryStage.Value == 1;
        destination = isLoad ? deliveryLoadPosition.Value : deliveryUnloadPosition.Value;
        return deliveryStage.Value == 1 || deliveryStage.Value == 2;
    }

    public string DeliveryMissionSummary
    {
        get
        {
            if (!TryGetDeliveryDestination(out Vector3 destination, out bool isLoad)) return string.Empty;
            string action = isLoad ? "LOAD" : "UNLOAD";
            Vector2 offset = new Vector2(destination.x - transform.position.x, destination.z - transform.position.z);
            float bearing = Mathf.Repeat(Mathf.Atan2(offset.x, offset.y) * Mathf.Rad2Deg, 360f);
            string direction = DeliveryDirections[Mathf.RoundToInt(bearing / 45f) % DeliveryDirections.Length];
            return $"{action}: {deliveryTransferred.Value}/{DeliveryQuantity} | X {destination.x:0}, Z {destination.z:0} ({offset.magnitude:0}m {direction})";
        }
    }

    public override void OnNetworkSpawn()
    {
        waypoints.OnListChanged -= OnWaypointsChanged;
        waypoints.OnListChanged += OnWaypointsChanged;
        selectedWaypointIndex.OnValueChanged -= OnSelectedWaypointChanged;
        selectedWaypointIndex.OnValueChanged += OnSelectedWaypointChanged;
        SceneManager.activeSceneChanged -= OnWaypointSceneChanged;
        SceneManager.activeSceneChanged += OnWaypointSceneChanged;
        SceneManager.sceneLoaded -= OnWaypointSceneLoaded;
        SceneManager.sceneLoaded += OnWaypointSceneLoaded;
        SceneManager.sceneUnloaded -= OnWaypointSceneUnloaded;
        SceneManager.sceneUnloaded += OnWaypointSceneUnloaded;

        if (!IsOwner) return;
        UpdateWaypointBeacon();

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

        localPlayerId = authenticatedPlayerId;
        RegisterPlayerServerRpc(new FixedString64Bytes(authenticatedPlayerId));
    }

    public override void OnDestroy()
    {
        waypoints.OnListChanged -= OnWaypointsChanged;
        selectedWaypointIndex.OnValueChanged -= OnSelectedWaypointChanged;
        SceneManager.activeSceneChanged -= OnWaypointSceneChanged;
        SceneManager.sceneLoaded -= OnWaypointSceneLoaded;
        SceneManager.sceneUnloaded -= OnWaypointSceneUnloaded;
        DestroyDeliveryTiles();
        if (waypointBeacon != null) Destroy(waypointBeacon);
        if (waypointBeaconMaterial != null) Destroy(waypointBeaconMaterial);
        if (waypointRingMaterial != null) Destroy(waypointRingMaterial);
        if (waypointParticleMaterial != null) Destroy(waypointParticleMaterial);
        if (waypointRingMesh != null) Destroy(waypointRingMesh);
        waypoints.Dispose();
        slots.Dispose();
        base.OnDestroy();
    }

    public override void OnNetworkDespawn()
    {
        waypoints.OnListChanged -= OnWaypointsChanged;
        selectedWaypointIndex.OnValueChanged -= OnSelectedWaypointChanged;
        SceneManager.activeSceneChanged -= OnWaypointSceneChanged;
        SceneManager.sceneLoaded -= OnWaypointSceneLoaded;
        SceneManager.sceneUnloaded -= OnWaypointSceneUnloaded;
        if (waypointBeacon != null) waypointBeacon.SetActive(false);
        localPlayerId = null;
        if (IsServer && IsReady) UpdateHousingDoors(true);
        if (IsServer && inventoryReady.Value && !savedBeforeTransportShutdown)
            SaveCurrentLocation(true);
        if (IsServer && ScheduledShuttle.Instance != null)
            ScheduledShuttle.Instance.ForgetPassenger(NetworkObjectId);
        if (IsServer && deliveryStage.Value != 0 && TryGetDeliveryBarge(out Vehicle barge))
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

    internal void ShowWaypointStatus(string message)
    {
        SetLocalStatus(message);
    }

    internal void RequestAddWaypoint(string name, string scene, Vector3 position, float radius)
    {
        if (!IsOwner || !IsSpawned) return;
        if (!IsReady)
        {
            SetLocalStatus("Inventory is not ready.");
            return;
        }
        if (string.IsNullOrWhiteSpace(scene) || System.Text.Encoding.UTF8.GetByteCount(scene) > 125
            || !IsFinite(position) || float.IsNaN(radius) || float.IsInfinity(radius) || radius < 1f)
        {
            SetLocalStatus("That waypoint's scene, position, or radius is invalid.");
            return;
        }

        string waypointName = TruncateWaypointName(name);
        AddWaypointServerRpc(new FixedString64Bytes(waypointName), new FixedString128Bytes(scene), position, radius);
    }

    internal void RequestSelectWaypoint(int index)
    {
        if (IsOwner && IsSpawned && IsReady)
            SelectWaypointServerRpc(index);
    }

    internal void RequestDeleteWaypoint(int index, WaypointData waypoint)
    {
        if (IsOwner && IsSpawned && IsReady)
            DeleteWaypointServerRpc(index, waypoint);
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

    public void RequestGarageVehicle(int index, bool starport = false)
    {
        if (IsOwner && IsSpawned && IsReady) RequestGarageVehicleServerRpc(index, starport);
    }

    public void RequestPadShips(GarageTerminal garage, int padIndex)
    {
        if (IsOwner && IsSpawned && IsReady && garage != null && garage.IsSpawned)
            RequestPadShipsServerRpc(garage.NetworkObjectId, padIndex, 0, default);
    }

    public void RequestStorePadShip(GarageTerminal garage, int padIndex)
    {
        if (IsOwner && IsSpawned && IsReady && garage != null && garage.IsSpawned)
            RequestPadShipsServerRpc(garage.NetworkObjectId, padIndex, 1, default);
    }

    public void RequestRecallPadShip(GarageTerminal garage, int padIndex, FixedString64Bytes shipId)
    {
        if (IsOwner && IsSpawned && IsReady && garage != null && garage.IsSpawned)
            RequestPadShipsServerRpc(garage.NetworkObjectId, padIndex, 2, shipId);
    }

    public void RequestHousingDeed(int size)
    {
        if (IsOwner && IsSpawned && IsReady) RequestHousingDeedServerRpc(size);
    }

    public void RequestPlaceHousingDeed(int slotIndex, Vector3 position)
    {
        if (IsOwner && IsSpawned && IsReady) RequestPlaceHousingDeedServerRpc(slotIndex, position);
    }

    public void RequestDepositHousingCredits(string structureId, int amount)
    {
        if (IsOwner && IsSpawned && IsReady && !string.IsNullOrWhiteSpace(structureId)
            && System.Text.Encoding.UTF8.GetByteCount(structureId) <= 61)
            RequestDepositHousingCreditsServerRpc(new FixedString64Bytes(structureId), amount);
    }

    public void RequestWithdrawHousingCredits(string structureId, int amount)
    {
        if (IsOwner && IsSpawned && IsReady && IsValidHousingId(structureId))
            RequestWithdrawHousingCreditsServerRpc(new FixedString64Bytes(structureId), amount);
    }

    public void RequestRotateHousing(string structureId)
    {
        if (IsOwner && IsSpawned && IsReady && IsValidHousingId(structureId))
            RequestUpdateHousingServerRpc(new FixedString64Bytes(structureId), default, true);
    }

    public void RequestRenameHousing(string structureId, string name)
    {
        if (!IsOwner || !IsSpawned || !IsReady || !IsValidHousingId(structureId)) return;
        if (string.IsNullOrWhiteSpace(name) || System.Text.Encoding.UTF8.GetByteCount(name.Trim()) > 61)
        {
            SetLocalStatus("Enter a house name of up to 61 UTF-8 bytes.");
            return;
        }
        RequestUpdateHousingServerRpc(new FixedString64Bytes(structureId), new FixedString64Bytes(name.Trim()), false);
    }

    public void RequestSetHousingPublic(string structureId, bool isPublic)
    {
        if (IsOwner && IsSpawned && IsReady && IsValidHousingId(structureId))
            RequestSetHousingPublicServerRpc(new FixedString64Bytes(structureId), isPublic);
    }

    public void RequestRemoveHousing(string structureId)
    {
        if (IsOwner && IsSpawned && IsReady && IsValidHousingId(structureId))
            RequestRemoveHousingServerRpc(new FixedString64Bytes(structureId));
    }

    public void RequestBuildHousingMedicalTerminal(string structureId, int tileIndex)
    {
        if (IsOwner && IsSpawned && IsReady && IsValidHousingId(structureId)
            && tileIndex >= 0 && tileIndex < HousingStructure.FloorGridSize * HousingStructure.FloorGridSize)
            RequestBuildHousingMedicalTerminalServerRpc(new FixedString64Bytes(structureId), tileIndex);
    }

    public void RequestBuildHousingStorageTerminal(string structureId, int tileIndex)
    {
        if (IsOwner && IsSpawned && IsReady && IsValidHousingId(structureId)
            && tileIndex >= 0 && tileIndex < HousingStructure.FloorGridSize * HousingStructure.FloorGridSize)
            RequestBuildHousingStorageTerminalServerRpc(new FixedString64Bytes(structureId), tileIndex);
    }

    public void RequestHousingStorage(string structureId, int tileIndex)
    {
        housingStorageStructureId = null;
        housingStorageTile = -1;
        housingStorageItems = Array.Empty<InventorySlot>();
        if (IsOwner && IsSpawned && IsReady && IsValidHousingId(structureId))
            RequestHousingStorageServerRpc(new FixedString64Bytes(structureId), tileIndex);
    }

    public void RequestHousingStorageTransfer(string structureId, int tileIndex, int slotIndex,
        bool toStorage, InventorySlot expected)
    {
        if (IsOwner && IsSpawned && IsReady && IsValidHousingId(structureId))
            RequestHousingStorageTransferServerRpc(new FixedString64Bytes(structureId), tileIndex,
                slotIndex, toStorage, expected);
    }

    public void RequestHousingFloorLock(string structureId, bool locked)
    {
        if (IsOwner && IsSpawned && IsReady && IsValidHousingId(structureId))
            RequestHousingFloorLockServerRpc(new FixedString64Bytes(structureId), locked);
    }

    public void RequestHousingWallLight(string structureId, int index, int brightness)
    {
        if (IsOwner && IsSpawned && IsReady && IsValidHousingId(structureId)
            && index >= 0 && index < HousingStructure.WallLightCount
            && brightness >= 0 && brightness <= HousingStructure.MaximumWallLightBrightness)
            RequestHousingWallLightServerRpc(new FixedString64Bytes(structureId), index, brightness);
    }

    private static bool IsValidHousingId(string structureId)
    {
        return !string.IsNullOrWhiteSpace(structureId)
            && System.Text.Encoding.UTF8.GetByteCount(structureId) <= 61;
    }

    public void RequestDeliveryMission()
    {
        if (IsOwner && IsSpawned && IsReady) RequestDeliveryMissionServerRpc();
    }

    public void RequestCancelDelivery()
    {
        if (IsOwner && IsSpawned && IsReady) RequestCancelDeliveryServerRpc();
    }

    public void RequestShuttleTicket(int portIndex, bool returnTicket)
    {
        if (IsOwner && IsSpawned && IsReady)
            RequestShuttleTicketServerRpc(portIndex, returnTicket);
    }

    public void RequestBoardShuttle(int portIndex)
    {
        if (IsOwner && IsSpawned && IsReady) RequestBoardShuttleServerRpc(portIndex);
    }

    [ServerRpc]
    private void RequestCancelDeliveryServerRpc(ServerRpcParams rpcParams = default)
    {
        if (rpcParams.Receive.SenderClientId != OwnerClientId || !IsReady || deliveryStage.Value == 0) return;
        if (TryGetDeliveryBarge(out Vehicle barge))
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
        ResetDeliveryTransfer();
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
        if (!TryFindDeliveryLocationWithRecharge(ground, transform.position, 70f,
                out Vector3 load, out Vector3 loadRecharge)
            || !TryFindDeliveryLocationWithRecharge(ground, load, 120f,
                out Vector3 unload, out Vector3 unloadRecharge))
        {
            Debug.LogWarning("Could not find clear terrain for delivery tiles.", this);
            ShowOwnerStatus("No clear delivery route found. Try again.");
            return;
        }
        deliveryLoadPosition.Value = load;
        deliveryUnloadPosition.Value = unload;
        deliveryLoadRechargePosition.Value = loadRecharge;
        deliveryUnloadRechargePosition.Value = unloadRecharge;
        deliveryTransferred.Value = 0;
        ResetDeliveryTransfer();
        deliveryStage.Value = 1;
        ShowOwnerStatus("Delivery accepted. Tow an empty HM-77 to the load tile.");
    }

    private bool TryFindDeliveryLocation(Collider ground, Vector3 other, float minimumDistance, out Vector3 result)
    {
        return TryFindDeliveryLocationCore(ground, other, minimumDistance, false, out result, out _);
    }

    private bool TryFindDeliveryLocationWithRecharge(Collider ground, Vector3 other, float minimumDistance,
        out Vector3 result, out Vector3 recharge)
    {
        return TryFindDeliveryLocationCore(ground, other, minimumDistance, true, out result, out recharge);
    }

    private bool TryFindDeliveryLocationCore(Collider ground, Vector3 other, float minimumDistance,
        bool requireRecharge, out Vector3 result, out Vector3 recharge)
    {
        result = default;
        recharge = default;
        Bounds bounds = ground.bounds;
        float margin = DeliveryTileHalfSize + (requireRecharge ? DeliveryRechargeOffsetZ : 0f) + 20f;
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
            Vector3 candidate = center.point;
            if (IsDeliveryLocationNearGarage(candidate, garages) || IsDeliveryLocationNearActiveRoute(candidate, players)
                || !IsDeliveryTileAreaClear(ground, candidate, new Vector2(DeliveryTileHalfSize, DeliveryTileHalfSize)))
                continue;
            if (requireRecharge && !TryFindAdjacentRechargeLocation(ground, candidate, garages, players, out recharge))
                continue;
            result = candidate;
            return true;
        }
        return false;
    }

    private static bool IsDeliveryLocationNearGarage(Vector3 point, GarageTerminal[] garages)
    {
        foreach (GarageTerminal garage in garages)
        {
            if (garage.IsStarport)
            {
                if (garage.IsNearLandingPad(point, DeliveryTileHalfSize * Mathf.Sqrt(2f))) return true;
                continue;
            }
            if (Vector2.Distance(new Vector2(point.x, point.z),
                new Vector2(garage.transform.position.x, garage.transform.position.z)) < 60f)
                return true;
        }
        return false;
    }

    private static bool IsDeliveryLocationNearActiveRoute(Vector3 point, PlayerInventory[] players)
    {
        foreach (PlayerInventory player in players)
        {
            if (player.deliveryStage.Value == 0) continue;
            if (IsWithinDeliveryTileDistance(point, player.deliveryLoadPosition.Value)
                || IsWithinDeliveryTileDistance(point, player.deliveryUnloadPosition.Value)
                || IsWithinDeliveryTileDistance(point, player.deliveryLoadRechargePosition.Value)
                || IsWithinDeliveryTileDistance(point, player.deliveryUnloadRechargePosition.Value))
                return true;
        }
        return false;
    }

    private static bool IsWithinDeliveryTileDistance(Vector3 point, Vector3 tileCenter)
    {
        return Vector2.Distance(new Vector2(point.x, point.z), new Vector2(tileCenter.x, tileCenter.z)) < 40f;
    }

    private bool TryFindAdjacentRechargeLocation(Collider ground, Vector3 deliveryCenter,
        GarageTerminal[] garages, PlayerInventory[] players, out Vector3 rechargeCenter)
    {
        Vector3[] offsets =
        {
            Vector3.right * DeliveryRechargeOffsetX,
            Vector3.left * DeliveryRechargeOffsetX,
            Vector3.forward * DeliveryRechargeOffsetZ,
            Vector3.back * DeliveryRechargeOffsetZ
        };
        Bounds bounds = ground.bounds;
        foreach (Vector3 offset in offsets)
        {
            Vector3 point = deliveryCenter + offset + Vector3.up * (bounds.size.y + 4f);
            if (!ground.Raycast(new Ray(point, Vector3.down), out RaycastHit hit, bounds.size.y + 8f))
                continue;
            Vector3 candidate = hit.point;
            if (IsDeliveryLocationNearGarage(candidate, garages)
                || IsDeliveryLocationNearActiveRoute(candidate, players)
                || !IsDeliveryTileAreaClear(ground, candidate,
                    new Vector2(GarageTerminal.RechargePadWidth * 0.5f, GarageTerminal.RechargePadLength * 0.5f)))
                continue;
            rechargeCenter = candidate;
            return true;
        }
        rechargeCenter = default;
        return false;
    }

    private static bool IsDeliveryTileAreaClear(Collider ground, Vector3 center, Vector2 halfSize)
    {
        Bounds bounds = ground.bounds;
        for (int dx = -1; dx <= 1; dx++)
        for (int dz = -1; dz <= 1; dz++)
        {
            Vector3 sample = center + new Vector3(dx * halfSize.x, bounds.size.y + 4f, dz * halfSize.y);
            if (!ground.Raycast(new Ray(sample, Vector3.down), out RaycastHit hit, bounds.size.y + 8f)
                || hit.normal.y < 0.9f || Mathf.Abs(hit.point.y - center.y) > 4f)
                return false;
        }
        Collider[] obstacles = Physics.OverlapBox(center + Vector3.up * 8f,
            new Vector3(halfSize.x + 5f, 10f, halfSize.y + 5f),
            Quaternion.identity, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        foreach (Collider obstacle in obstacles)
            if (obstacle != ground) return false;
        return true;
    }

    internal bool ContainsDeliveryRechargeTile(Transform vehicle, Vector3Int dimensions)
    {
        if (deliveryStage.Value == 0) return false;
        if (deliveryStage.Value == 1
            && IsVehicleOnDeliveryRechargeTile(vehicle, dimensions, deliveryLoadRechargePosition.Value))
            return true;
        return IsVehicleOnDeliveryRechargeTile(vehicle, dimensions, deliveryUnloadRechargePosition.Value);
    }

    internal bool OverlapsDeliveryPads(Vector3 center, Quaternion rotation, Vector2 halfSize)
    {
        if (!IsSpawned || deliveryStage.Value == 0) return false;
        if (deliveryStage.Value == 1
            && (OverlapsDeliveryPad(deliveryLoadPosition.Value, Vector2.one * DeliveryTileHalfSize, center, rotation, halfSize)
                || OverlapsDeliveryPad(deliveryLoadRechargePosition.Value,
                    new Vector2(GarageTerminal.RechargePadWidth, GarageTerminal.RechargePadLength) * 0.5f,
                    center, rotation, halfSize)))
            return true;
        return OverlapsDeliveryPad(deliveryUnloadPosition.Value, Vector2.one * DeliveryTileHalfSize, center, rotation, halfSize)
            || OverlapsDeliveryPad(deliveryUnloadRechargePosition.Value,
                new Vector2(GarageTerminal.RechargePadWidth, GarageTerminal.RechargePadLength) * 0.5f,
                center, rotation, halfSize);
    }

    private static bool OverlapsDeliveryPad(Vector3 padCenter, Vector2 padHalfSize,
        Vector3 center, Quaternion rotation, Vector2 halfSize)
    {
        Rect pad = new Rect(padCenter.x - padHalfSize.x, padCenter.z - padHalfSize.y,
            padHalfSize.x * 2f, padHalfSize.y * 2f);
        return HousingStructure.OverlapsFootprint(null, pad, center, rotation, halfSize);
    }

    internal static bool IsVehicleOnDeliveryRechargeTile(Transform vehicle, Vector3Int dimensions, Vector3 tileCenter)
    {
        for (int x = -1; x <= 1; x += 2)
        for (int z = -1; z <= 1; z += 2)
        {
            Vector3 corner = vehicle.TransformPoint(x * dimensions.x * 0.5f, 0f, z * dimensions.z * 0.5f);
            if (Mathf.Abs(corner.x - tileCenter.x) > GarageTerminal.RechargePadWidth * 0.5f
                || Mathf.Abs(corner.z - tileCenter.z) > GarageTerminal.RechargePadLength * 0.5f)
                return false;
        }
        return Mathf.Abs(vehicle.position.y - tileCenter.y) <= 2f;
    }

    private void Update()
    {
        if (!IsSpawned) return;
        if (IsServer) RunHousingMaintenance();
        if (IsServer && IsReady && Time.unscaledTime >= nextHousingDoorCheck)
        {
            nextHousingDoorCheck = Time.unscaledTime + 0.2f;
            UpdateHousingDoors(false);
        }
        if (IsOwner)
        {
            UpdateDeliveryTiles();
            UpdateWaypointParticles();
        }
        if (IsServer && inventoryReady.Value && Time.unscaledTime >= nextLocationSave)
        {
            nextLocationSave = Time.unscaledTime + LocationSaveInterval;
            SaveCurrentLocation(false);
        }
        if (!IsServer || deliveryStage.Value == 0) return;
        if (Time.time < nextDeliveryCheck)
        {
            deliveryTransferActive = false;
            return;
        }

        Vehicle barge;
        if (deliveryBargeId != Vehicle.NoRider)
        {
            if (!TryGetDeliveryBarge(out barge))
            {
                deliveryStage.Value = 0;
                deliveryBargeId = Vehicle.NoRider;
                ResetDeliveryTransfer();
                ShowOwnerStatus("Delivery failed: the mission HM-77 is no longer available.");
                return;
            }
        }
        else
        {
            VehicleInteraction interaction = GetComponent<VehicleInteraction>();
            if (interaction == null || !interaction.TryGetRiddenVehicle(out Vehicle tractor)
                || !tractor.TryGetTowedBarge(out barge) || !barge.IsReady || !barge.IsFreightBarge)
            {
                deliveryTransferActive = false;
                return;
            }
        }
        Vector3 target = deliveryStage.Value == 1 ? deliveryLoadPosition.Value : deliveryUnloadPosition.Value;
        if (!IsOnDeliveryTile(barge.transform.position, target))
        {
            deliveryTransferActive = false;
            return;
        }
        if (deliveryBargeId == Vehicle.NoRider)
        {
            foreach (PlayerInventory player in FindObjectsByType<PlayerInventory>())
            {
                if (player != this && player.deliveryStage.Value != 0
                    && player.deliveryBargeId == barge.NetworkObjectId)
                {
                    if (Time.time >= nextDeliveryWarning)
                    {
                        nextDeliveryWarning = Time.time + 5f;
                        ShowOwnerStatus("This HM-77 is already assigned to another delivery.");
                    }
                    return;
                }
            }
            if (!TryPrepareDeliveryLoad(barge.CreateSave(), barge.CargoSlotCount, 0))
            {
                if (Time.time >= nextDeliveryWarning)
                {
                    nextDeliveryWarning = Time.time + 5f;
                    ShowOwnerStatus("Empty the HM-77 cargo before loading this delivery.");
                }
                return;
            }
            deliveryBargeId = barge.NetworkObjectId;
        }
        if (!AdvanceDeliveryTransferTimer(barge.NetworkObjectId, Time.time)) return;
        if (deliveryStage.Value == 1)
            TryLoadDelivery(barge);
        else
            TryUnloadDelivery(barge);
    }

    private void RunHousingMaintenance()
    {
        if (Time.unscaledTime < nextHousingMaintenanceCheck) return;
        nextHousingMaintenanceCheck = Time.unscaledTime + HousingMaintenanceCheckInterval;

        try
        {
            HostInventoryStore.ProcessHousingMaintenance(
                DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
                out List<HostInventoryStore.SavedHousingStructure> changedStructures,
                out List<string> destroyedIds);
            foreach (HostInventoryStore.SavedHousingStructure structure in changedStructures)
                SyncHousingStructure(structure);
            foreach (string structureId in destroyedIds)
                DestroyHousingStructureClientRpc(ToNetworkHousingStructureId(structureId));
        }
        catch (IOException exception) { ReportHousingSaveError(exception.Message); }
        catch (UnauthorizedAccessException exception) { ReportHousingSaveError(exception.Message); }
        catch (InvalidDataException exception) { ReportHousingSaveError(exception.Message); }
        catch (ArgumentException exception) { ReportHousingSaveError(exception.Message); }
    }

    [ServerRpc]
    private void RequestSetHousingPublicServerRpc(FixedString64Bytes requestedStructureId, bool isPublic,
        ServerRpcParams rpcParams = default)
    {
        if (rpcParams.Receive.SenderClientId != OwnerClientId || !IsReady) return;
        string structureId = requestedStructureId.ToString();
        if (GetManageableHousing(structureId) == null) return;
        try
        {
            if (!HostInventoryStore.TrySetHousingPublic(playerId, structureId, isPublic,
                out HostInventoryStore.SavedHousingStructure updatedStructure))
            {
                ShowOwnerStatus("Only the owner can change house access.");
                return;
            }
            SyncHousingStructure(updatedStructure);
            ShowOwnerStatus(isPublic ? "House is now public." : "House is now private.");
        }
        catch (IOException exception) { ReportHousingSaveError(exception.Message); }
        catch (UnauthorizedAccessException exception) { ReportHousingSaveError(exception.Message); }
        catch (InvalidDataException exception) { ReportHousingSaveError(exception.Message); }
        catch (ArgumentException exception) { ReportHousingSaveError(exception.Message); }
    }

    private static FixedString64Bytes ToNetworkHousingStructureId(string structureId)
    {
        if (string.IsNullOrWhiteSpace(structureId)
            || System.Text.Encoding.UTF8.GetByteCount(structureId) > 61)
            throw new InvalidDataException("A housing structure ID cannot be synchronized.");
        return new FixedString64Bytes(structureId);
    }

    private void SynchronizeHousingSnapshotToOwner()
    {
        try
        {
            HostInventoryStore.ProcessHousingMaintenance(
                DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
                out List<HostInventoryStore.SavedHousingStructure> changedHousing,
                out List<string> destroyedHousing);
            foreach (HostInventoryStore.SavedHousingStructure structure in changedHousing)
                SyncHousingStructure(structure);
            foreach (string structureId in destroyedHousing)
                DestroyHousingStructureClientRpc(ToNetworkHousingStructureId(structureId));

            ClientRpcParams housingSnapshotTarget = new ClientRpcParams
            {
                Send = new ClientRpcSendParams { TargetClientIds = new[] { OwnerClientId } }
            };
            foreach (HostInventoryStore.SavedHousingStructure structure in HostInventoryStore.LoadHousingStructures())
                SyncHousingStructure(structure, housingSnapshotTarget);
            nextHousingMaintenanceCheck = Time.unscaledTime + HousingMaintenanceCheckInterval;
        }
        catch (IOException exception) { ReportHousingSaveError(exception.Message); }
        catch (UnauthorizedAccessException exception) { ReportHousingSaveError(exception.Message); }
        catch (InvalidDataException exception) { ReportHousingSaveError(exception.Message); }
        catch (ArgumentException exception) { ReportHousingSaveError(exception.Message); }
    }

    private static bool IsOnDeliveryTile(Vector3 position, Vector3 center)
    {
        return Mathf.Abs(position.x - center.x) <= DeliveryTileHalfSize
            && Mathf.Abs(position.z - center.z) <= DeliveryTileHalfSize;
    }

    private bool AdvanceDeliveryTransferTimer(ulong bargeId, float now)
    {
        if (deliveryTransferBargeId != bargeId)
        {
            deliveryTransferBargeId = bargeId;
            deliveryTransferElapsed = 0f;
            deliveryTransferActive = false;
        }
        if (deliveryTransferActive)
            deliveryTransferElapsed += now - deliveryTransferLastTime;
        deliveryTransferLastTime = now;
        deliveryTransferActive = true;
        if (deliveryTransferElapsed < DeliveryTransferInterval) return false;
        deliveryTransferElapsed -= DeliveryTransferInterval;
        return true;
    }

    private void ResetDeliveryTransfer()
    {
        deliveryTransferBargeId = Vehicle.NoRider;
        deliveryTransferElapsed = 0f;
        deliveryTransferActive = false;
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
        if (!IsServer || !IsSpawned || deliveryStage.Value == 0 || barge == null
            || deliveryBargeId != barge.NetworkObjectId) return;
        deliveryBargeId = Vehicle.NoRider;
        deliveryStage.Value = 0;
        ResetDeliveryTransfer();
        ShowOwnerStatus("Delivery failed: the mission cargo was destroyed. No credits awarded.");
    }

    private void TryLoadDelivery(Vehicle barge)
    {
        HostInventoryStore.SavedVehicle state = barge.CreateSave();
        if (!TryPrepareDeliveryLoad(state, barge.CargoSlotCount, deliveryTransferred.Value))
        {
            if (Time.time >= nextDeliveryWarning)
            {
                nextDeliveryWarning = Time.time + 5f;
                ShowOwnerStatus("Delivery cargo changed or HM-77 is not empty.");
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
        deliveryTransferred.Value += DeliveryTransferBatch;
        if (deliveryTransferred.Value == DeliveryQuantity)
        {
            deliveryTransferred.Value = 0;
            deliveryStage.Value = 2;
            ResetDeliveryTransfer();
            ShowOwnerStatus("1,000 units loaded. Tow this HM-77 to the unload tile.");
        }
    }

    private void TryUnloadDelivery(Vehicle barge)
    {
        HostInventoryStore.SavedVehicle state = barge.CreateSave();
        if (!TryPrepareDeliveryUnload(state, deliveryTransferred.Value))
        {
            if (Time.time >= nextDeliveryWarning)
            {
                nextDeliveryWarning = Time.time + 5f;
                ShowOwnerStatus("The delivery cargo is missing; the mission cannot be completed.");
            }
            return;
        }
        bool complete = deliveryTransferred.Value + DeliveryTransferBatch == DeliveryQuantity;
        int balance = credits.Value;
        try
        {
            if (complete) balance = HostInventoryStore.CompleteDelivery(playerId, DeliveryQuantity, state);
            else HostInventoryStore.SaveVehicle(state);
        }
        catch (IOException exception) { ReportDeliveryError(exception); return; }
        catch (UnauthorizedAccessException exception) { ReportDeliveryError(exception); return; }
        catch (InvalidDataException exception) { ReportDeliveryError(exception); return; }
        catch (ArgumentException exception) { ReportDeliveryError(exception); return; }
        barge.ApplySave(state);
        deliveryTransferred.Value += DeliveryTransferBatch;
        if (!complete) return;
        credits.Value = balance;
        deliveryBargeId = Vehicle.NoRider;
        deliveryStage.Value = 0;
        ResetDeliveryTransfer();
        ShowOwnerStatus("Delivery complete: earned 1,000 credits.");
    }

    internal static bool TryPrepareDeliveryLoad(HostInventoryStore.SavedVehicle state, int cargoSlotCount, int loaded)
    {
        int slotsNeeded = DeliveryQuantity / Vehicle.FreightBargeMaximumStackSize;
        if (cargoSlotCount < slotsNeeded || loaded < 0 || loaded >= DeliveryQuantity
            || loaded % DeliveryTransferBatch != 0 || !HasExpectedDeliveryCargo(state, loaded, false))
            return false;
        if (state.cargo.Count == 0
            || state.cargo[state.cargo.Count - 1].count == Vehicle.FreightBargeMaximumStackSize)
            state.cargo.Add(new HostInventoryStore.SavedItem
            {
                itemId = DeliveryCargoId, itemName = "Mission Cargo",
                count = DeliveryTransferBatch
            });
        else state.cargo[state.cargo.Count - 1].count += DeliveryTransferBatch;
        return true;
    }

    internal static bool TryPrepareDeliveryUnload(HostInventoryStore.SavedVehicle state, int unloaded)
    {
        if (unloaded < 0 || unloaded >= DeliveryQuantity || unloaded % DeliveryTransferBatch != 0
            || !HasExpectedDeliveryCargo(state, DeliveryQuantity - unloaded, true))
            return false;
        int last = state.cargo.FindLastIndex(item => item.itemId == DeliveryCargoId);
        state.cargo[last].count -= DeliveryTransferBatch;
        if (state.cargo[last].count == 0) state.cargo.RemoveAt(last);
        return true;
    }

    private static bool HasExpectedDeliveryCargo(HostInventoryStore.SavedVehicle state, int expected, bool allowOtherCargo)
    {
        int total = 0;
        bool hasPartialStack = false;
        foreach (HostInventoryStore.SavedItem item in state.cargo)
        {
            if (item.itemId != DeliveryCargoId)
            {
                if (!allowOtherCargo) return false;
                continue;
            }
            if (hasPartialStack || item.count <= 0
                || item.count > Vehicle.FreightBargeMaximumStackSize
                || item.count % DeliveryTransferBatch != 0)
                return false;
            hasPartialStack = item.count < Vehicle.FreightBargeMaximumStackSize;
            total += item.count;
        }
        return total == expected;
    }

    private void ReportDeliveryError(Exception exception)
    {
        Debug.LogError($"Could not save delivery: {exception.Message}", this);
        nextDeliveryCheck = Time.time + 5f;
        deliveryTransferActive = false;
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
        if (deliveryStage.Value == 2 && loadRechargeTile != null)
        {
            Destroy(loadRechargeTile);
            loadRechargeTile = null;
        }
        bool needsLoad = deliveryStage.Value == 1
            && (loadTile == null || renderedLoadPosition != deliveryLoadPosition.Value);
        bool needsUnload = unloadTile == null || renderedUnloadPosition != deliveryUnloadPosition.Value;
        bool needsLoadRecharge = deliveryStage.Value == 1
            && (loadRechargeTile == null || renderedLoadRechargePosition != deliveryLoadRechargePosition.Value);
        bool needsUnloadRecharge = unloadRechargeTile == null
            || renderedUnloadRechargePosition != deliveryUnloadRechargePosition.Value;
        if (!needsLoad && !needsUnload && !needsLoadRecharge && !needsUnloadRecharge) return;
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
            loadTile = DeliveryTileVisual.Create(ground, renderedLoadPosition, Vector2.one * DeliveryTileHalfSize,
                "LOAD", new Color(0.1f, 0.8f, 1f));
        }
        if (needsUnload)
        {
            if (unloadTile != null) Destroy(unloadTile);
            renderedUnloadPosition = deliveryUnloadPosition.Value;
            unloadTile = DeliveryTileVisual.Create(ground, renderedUnloadPosition, Vector2.one * DeliveryTileHalfSize,
                "UNLOAD", new Color(1f, 0.55f, 0.08f));
        }
        if (needsLoadRecharge)
        {
            if (loadRechargeTile != null) Destroy(loadRechargeTile);
            renderedLoadRechargePosition = deliveryLoadRechargePosition.Value;
            loadRechargeTile = DeliveryTileVisual.Create(ground, renderedLoadRechargePosition,
                new Vector2(GarageTerminal.RechargePadWidth, GarageTerminal.RechargePadLength) * 0.5f,
                "RECHARGE", new Color(0.25f, 1f, 0.2f));
        }
        if (needsUnloadRecharge)
        {
            if (unloadRechargeTile != null) Destroy(unloadRechargeTile);
            renderedUnloadRechargePosition = deliveryUnloadRechargePosition.Value;
            unloadRechargeTile = DeliveryTileVisual.Create(ground, renderedUnloadRechargePosition,
                new Vector2(GarageTerminal.RechargePadWidth, GarageTerminal.RechargePadLength) * 0.5f,
                "RECHARGE", new Color(0.25f, 1f, 0.2f));
        }
        if ((deliveryStage.Value == 1 && (loadTile == null || loadRechargeTile == null))
            || unloadTile == null || unloadRechargeTile == null)
            nextDeliveryVisualRetry = Time.time + 5f;
    }

    private void DestroyDeliveryTiles()
    {
        if (loadTile != null) Destroy(loadTile);
        if (unloadTile != null) Destroy(unloadTile);
        if (loadRechargeTile != null) Destroy(loadRechargeTile);
        if (unloadRechargeTile != null) Destroy(unloadRechargeTile);
        loadTile = null;
        unloadTile = null;
        loadRechargeTile = null;
        unloadRechargeTile = null;
    }

    [ServerRpc]
    private void RequestGarageVehicleServerRpc(int index, bool starport, ServerRpcParams rpcParams = default)
    {
        if (rpcParams.Receive.SenderClientId != OwnerClientId || !IsReady) return;
        foreach (GarageTerminal garage in FindObjectsByType<GarageTerminal>())
        {
            if (!garage.IsSpawned || garage.IsStarport != starport || !garage.CanInteract(transform.position)) continue;
            garage.TrySpawn(index, playerId, NetworkObjectId, out string message);
            ShowOwnerStatus(message);
            return;
        }
        ShowOwnerStatus(starport ? "Move closer to the starport terminal." : "Move closer to the garage terminal.");
    }

    [ServerRpc]
    private void RequestPadShipsServerRpc(ulong garageId, int padIndex, int action, FixedString64Bytes shipId,
        ServerRpcParams rpcParams = default)
    {
        if (rpcParams.Receive.SenderClientId != OwnerClientId || !IsReady) return;
        if (string.IsNullOrWhiteSpace(playerId)
            || !NetworkManager.SpawnManager.SpawnedObjects.TryGetValue(garageId, out NetworkObject obj)
            || !obj.TryGetComponent(out GarageTerminal garage) || !garage.IsSpawned
            || !garage.CanInteractWithPadTerminal(padIndex, transform.position))
        {
            ShowOwnerStatus("Move closer to a valid landing pad terminal.");
            return;
        }
        if (action == 1)
        {
            garage.TryStoreShip(padIndex, playerId, out string message);
            ShowOwnerStatus(message);
        }
        else if (action == 2)
        {
            garage.TryRecallShip(padIndex, playerId, shipId.ToString(), NetworkObject, out string message);
            ShowOwnerStatus(message);
        }
        else if (action != 0)
        {
            Debug.LogError($"Invalid pad terminal action {action}.", this);
            ShowOwnerStatus("Invalid pad terminal request.");
            return;
        }
        try
        {
            List<HostInventoryStore.SavedVehicle> ships = HostInventoryStore.LoadStoredShips(playerId, garage.PadAssetId(padIndex));
            FixedString64Bytes[] ids = new FixedString64Bytes[ships.Count];
            for (int i = 0; i < ships.Count; i++) ids[i] = new FixedString64Bytes(ships[i].vehicleId);
            ReceivePadShipsClientRpc(garageId, padIndex, ids, true, new ClientRpcParams
            {
                Send = new ClientRpcSendParams { TargetClientIds = new[] { OwnerClientId } }
            });
        }
        catch (IOException e) { ReportPadListError(garageId, padIndex, e); }
        catch (UnauthorizedAccessException e) { ReportPadListError(garageId, padIndex, e); }
        catch (InvalidDataException e) { ReportPadListError(garageId, padIndex, e); }
        catch (ArgumentException e) { ReportPadListError(garageId, padIndex, e); }
    }

    private void ReportPadListError(ulong garageId, int padIndex, Exception error)
    {
        Debug.LogError($"Could not load stored starships: {error.Message}", this);
        ShowOwnerStatus("Stored starships could not be loaded. Check the host log.");
        ReceivePadShipsClientRpc(garageId, padIndex, new FixedString64Bytes[0], false, new ClientRpcParams
        {
            Send = new ClientRpcSendParams { TargetClientIds = new[] { OwnerClientId } }
        });
    }

    [ClientRpc]
    private void ReceivePadShipsClientRpc(ulong garageId, int padIndex, FixedString64Bytes[] ids, bool success,
        ClientRpcParams clientRpcParams = default)
    {
        PlayerInteraction interaction = GetComponent<PlayerInteraction>();
        if (interaction != null) interaction.ReceivePadShips(garageId, padIndex, ids, success);
        else Debug.LogError("Cannot display stored starships: player interaction is missing.", this);
    }

    [ServerRpc]
    private void RequestHousingDeedServerRpc(int size, ServerRpcParams rpcParams = default)
    {
        if (rpcParams.Receive.SenderClientId != OwnerClientId || !IsReady) return;
        if (size < 0 || size > 2)
        {
            Debug.LogError($"Invalid housing size request: {size}.", this);
            ShowOwnerStatus("That housing deed is unavailable.");
            return;
        }

        HousingTerminal terminal = null;
        foreach (HousingTerminal candidate in FindObjectsByType<HousingTerminal>())
        {
            if (candidate.isActiveAndEnabled && candidate.IsWithinRange(transform.position))
            {
                terminal = candidate;
                break;
            }
        }
        if (terminal == null)
        {
            ShowOwnerStatus("Move closer to a Housing Terminal.");
            return;
        }

        List<HostInventoryStore.SavedItem> updatedItems = CreateSavedItems();
        string deedId = HousingTerminal.GetDeedId(size);
        string deedName = $"{HousingTerminal.GetSizeName(size)} House Deed";
        if (!TryAddItem(updatedItems, deedId, deedName, 1))
        {
            ShowOwnerStatus("Your inventory is full.");
            return;
        }

        try
        {
            if (!HostInventoryStore.TryPurchaseHousingDeed(playerId, HousingTerminal.GetDeedPrice(size),
                updatedItems, out int balance))
            {
                ShowOwnerStatus($"Not enough credits. This deed costs {HousingTerminal.GetDeedPrice(size)}.");
                return;
            }
            credits.Value = balance;
        }
        catch (IOException exception) { ReportHousingSaveError(exception.Message); return; }
        catch (UnauthorizedAccessException exception) { ReportHousingSaveError(exception.Message); return; }
        catch (InvalidDataException exception) { ReportHousingSaveError(exception.Message); return; }
        catch (ArgumentException exception) { ReportHousingSaveError(exception.Message); return; }

        ApplySavedItems(updatedItems);
        ShowOwnerStatus($"{deedName} purchased. Use it from your inventory to place your house.");
    }

    [ServerRpc]
    private void RequestPlaceHousingDeedServerRpc(int slotIndex, Vector3 requestedPosition,
        ServerRpcParams rpcParams = default)
    {
        if (rpcParams.Receive.SenderClientId != OwnerClientId || !IsReady) return;
        if (slotIndex < 0 || slotIndex >= slots.Count)
        {
            ShowOwnerStatus("That housing deed is no longer in your inventory.");
            return;
        }

        InventorySlot selectedItem = slots[slotIndex];
        if (!HousingTerminal.TryGetSizeForDeedId(selectedItem.ItemId.ToString(), out int size))
        {
            ShowOwnerStatus("That inventory item is not a housing deed.");
            return;
        }
        if (!HousingStructure.TryGetPlacementPosition(requestedPosition, size, transform,
            out Vector3 placementPosition))
        {
            ShowOwnerStatus("Choose clear, level ground within 25 meters.");
            return;
        }

        HostInventoryStore.SavedHousingStructure structure = new HostInventoryStore.SavedHousingStructure
        {
            structureId = Guid.NewGuid().ToString("N"),
            ownerPlayerId = playerId,
            ownerName = GetComponent<PlayerIdentity>() != null
                ? GetComponent<PlayerIdentity>().PlayerName.Value.ToString() : "Player",
            houseName = $"{HousingTerminal.GetSizeName(size)} House",
            size = size,
            x = placementPosition.x,
            y = placementPosition.y,
            z = placementPosition.z,
            credits = 0,
            damagePercent = 0f,
            lastMaintenanceUnixSeconds = DateTimeOffset.UtcNow.ToUnixTimeSeconds()
        };
        List<HostInventoryStore.SavedItem> updatedItems = CreateSavedItems();
        try
        {
            HostInventoryStore.TryPlaceHousingStructure(playerId, updatedItems, slotIndex, structure);
        }
        catch (IOException exception) { ReportHousingSaveError(exception.Message); return; }
        catch (UnauthorizedAccessException exception) { ReportHousingSaveError(exception.Message); return; }
        catch (InvalidDataException exception) { ReportHousingSaveError(exception.Message); return; }
        catch (ArgumentException exception) { ReportHousingSaveError(exception.Message); return; }

        ApplySavedItems(updatedItems);
        SyncHousingStructure(structure);
        ShowOwnerStatus($"{HousingTerminal.GetSizeName(size)} house placed. Add credits to its account for maintenance.");
    }

    [ServerRpc]
    private void RequestDepositHousingCreditsServerRpc(
        FixedString64Bytes requestedStructureId, int amount, ServerRpcParams rpcParams = default)
    {
        if (rpcParams.Receive.SenderClientId != OwnerClientId || !IsReady) return;
        if (amount <= 0)
        {
            ShowOwnerStatus("Enter a positive amount of credits to deposit.");
            return;
        }

        string structureId = requestedStructureId.ToString();
        HousingStructure structure = HousingStructure.GetById(structureId);
        if (structure == null || !structure.IsWithinRange(transform.position))
        {
            ShowOwnerStatus("Move closer to your house to manage its account.");
            return;
        }

        try
        {
            if (!HostInventoryStore.TryDepositHousingCredits(playerId, structureId, amount,
                out int balance, out HostInventoryStore.SavedHousingStructure updatedStructure))
            {
                ShowOwnerStatus("Only the owner can fund this house, and your wallet must cover the deposit.");
                return;
            }

            credits.Value = balance;
            SyncHousingStructure(updatedStructure);
            ShowOwnerStatus($"Deposited {amount} credits. Wallet balance: {balance}.");
        }
        catch (IOException exception) { ReportHousingSaveError(exception.Message); }
        catch (UnauthorizedAccessException exception) { ReportHousingSaveError(exception.Message); }
        catch (InvalidDataException exception) { ReportHousingSaveError(exception.Message); }
        catch (ArgumentException exception) { ReportHousingSaveError(exception.Message); }
    }

    private HousingStructure GetManageableHousing(string structureId)
    {
        HousingStructure structure = HousingStructure.GetById(structureId);
        if (structure == null || !structure.IsWithinRange(transform.position))
        {
            ShowOwnerStatus("Move closer to the house.");
            return null;
        }
        if (structure.OwnerPlayerId != playerId)
        {
            ShowOwnerStatus("Only the owner can manage this house.");
            return null;
        }
        return structure;
    }

    [ServerRpc]
    private void RequestHousingFloorLockServerRpc(FixedString64Bytes requestedStructureId, bool locked,
        ServerRpcParams rpcParams = default)
    {
        if (rpcParams.Receive.SenderClientId != OwnerClientId || !IsReady) return;
        string structureId = requestedStructureId.ToString();
        HousingStructure structure = GetManageableHousing(structureId);
        if (structure == null) return;
        if (structure.Size != 0 || !structure.ContainsPlayer(transform.position))
        {
            ShowOwnerStatus("Enter your small house to lock or unlock its floor tiles.");
            return;
        }
        try
        {
            if (!HostInventoryStore.TrySetHousingFloorLocked(playerId, structureId, locked, out var updated))
            {
                ShowOwnerStatus("That house is no longer available.");
                return;
            }
            SyncHousingStructure(updated);
            ShowOwnerStatus(locked ? "Floor tiles locked." : "Floor tiles unlocked.");
        }
        catch (IOException exception) { ReportHousingSaveError(exception.Message); }
        catch (UnauthorizedAccessException exception) { ReportHousingSaveError(exception.Message); }
        catch (InvalidDataException exception) { ReportHousingSaveError(exception.Message); }
        catch (ArgumentException exception) { ReportHousingSaveError(exception.Message); }
    }

    [ServerRpc]
    private void RequestHousingWallLightServerRpc(FixedString64Bytes requestedStructureId, int index,
        int brightness, ServerRpcParams rpcParams = default)
    {
        if (rpcParams.Receive.SenderClientId != OwnerClientId || !IsReady) return;
        if (index < 0 || index >= HousingStructure.WallLightCount
            || brightness < 0 || brightness > HousingStructure.MaximumWallLightBrightness)
        {
            ShowOwnerStatus("Invalid wall light brightness.");
            return;
        }
        string structureId = requestedStructureId.ToString();
        HousingStructure structure = HousingStructure.GetById(structureId);
        if (structure == null || !structure.ContainsPlayer(transform.position))
        {
            ShowOwnerStatus("Enter the house to adjust its wall lights.");
            return;
        }
        try
        {
            if (!HostInventoryStore.TrySetHousingWallLight(structureId, index, brightness, out var updated))
            {
                ShowOwnerStatus("That house is no longer available.");
                return;
            }
            SyncHousingStructure(updated);
            ShowOwnerStatus($"Wall light brightness: {brightness} / {HousingStructure.MaximumWallLightBrightness}.");
        }
        catch (IOException exception) { ReportHousingSaveError(exception.Message); }
        catch (UnauthorizedAccessException exception) { ReportHousingSaveError(exception.Message); }
        catch (InvalidDataException exception) { ReportHousingSaveError(exception.Message); }
        catch (ArgumentException exception) { ReportHousingSaveError(exception.Message); }
    }

    [ServerRpc]
    private void RequestBuildHousingMedicalTerminalServerRpc(FixedString64Bytes requestedStructureId,
        int tileIndex, ServerRpcParams rpcParams = default)
    {
        if (rpcParams.Receive.SenderClientId != OwnerClientId || !IsReady) return;
        string structureId = requestedStructureId.ToString();
        HousingStructure structure = GetManageableHousing(structureId);
        if (structure == null) return;
        if (!structure.ContainsPlayer(transform.position))
        {
            ShowOwnerStatus("Enter the house to build on its floor.");
            return;
        }
        if (structure.FloorTilesLocked)
        {
            ShowOwnerStatus("Unlock the floor tiles before building.");
            return;
        }
        if (!structure.CanBuildMedicalTerminal(tileIndex))
        {
            ShowOwnerStatus("That floor tile is occupied or obstructed.");
            return;
        }
        try
        {
            if (!HostInventoryStore.TryBuildHousingMedicalTerminal(playerId, structureId, tileIndex,
                out int balance, out HostInventoryStore.SavedHousingStructure updatedStructure))
            {
                ShowOwnerStatus("Unable to build: the tile may be occupied or you need 1,000 credits.");
                return;
            }
            credits.Value = balance;
            SyncHousingStructure(updatedStructure);
            ShowOwnerStatus($"MT-01 Medical Terminal built. Wallet balance: {balance}.");
        }
        catch (IOException exception) { ReportHousingSaveError(exception.Message); }
        catch (UnauthorizedAccessException exception) { ReportHousingSaveError(exception.Message); }
        catch (InvalidDataException exception) { ReportHousingSaveError(exception.Message); }
        catch (ArgumentException exception) { ReportHousingSaveError(exception.Message); }
    }

    [ServerRpc]
    private void RequestBuildHousingStorageTerminalServerRpc(FixedString64Bytes requestedStructureId,
        int tileIndex, ServerRpcParams rpcParams = default)
    {
        if (rpcParams.Receive.SenderClientId != OwnerClientId || !IsReady) return;
        string structureId = requestedStructureId.ToString();
        HousingStructure structure = GetManageableHousing(structureId);
        if (structure == null) return;
        if (!structure.ContainsPlayer(transform.position) || !structure.CanBuildMedicalTerminal(tileIndex))
        {
            ShowOwnerStatus("Enter the house and choose an unlocked, unobstructed floor tile.");
            return;
        }
        try
        {
            if (!HostInventoryStore.TryBuildHousingStorageTerminal(playerId, structureId, tileIndex,
                out int balance, out HostInventoryStore.SavedHousingStructure updated))
            {
                ShowOwnerStatus("Unable to build: the tile may be occupied or you need 1,000 credits.");
                return;
            }
            credits.Value = balance;
            SyncHousingStructure(updated);
            ShowOwnerStatus($"Storage terminal built. Wallet balance: {balance}.");
        }
        catch (IOException exception) { ReportHousingSaveError(exception.Message); }
        catch (UnauthorizedAccessException exception) { ReportHousingSaveError(exception.Message); }
        catch (InvalidDataException exception) { ReportHousingSaveError(exception.Message); }
        catch (ArgumentException exception) { ReportHousingSaveError(exception.Message); }
    }

    private bool CanAccessHousingStorage(string structureId, int tileIndex)
    {
        HousingStructure structure = GetManageableHousing(structureId);
        if (structure != null && structure.CanAccessStorageTerminal(tileIndex, transform.position)) return true;
        ShowOwnerStatus("Move within 2 meters of your storage terminal inside the house.");
        return false;
    }

    [ServerRpc]
    private void RequestHousingStorageServerRpc(FixedString64Bytes requestedStructureId, int tileIndex,
        ServerRpcParams rpcParams = default)
    {
        if (rpcParams.Receive.SenderClientId != OwnerClientId || !IsReady) return;
        string structureId = requestedStructureId.ToString();
        if (!CanAccessHousingStorage(structureId, tileIndex)) return;
        try
        {
            List<HostInventoryStore.SavedItem> storage = HostInventoryStore.LoadHousingStorage(playerId, structureId, tileIndex);
            if (storage == null) { ShowOwnerStatus("That storage terminal is no longer available."); return; }
            SendHousingStorageSnapshot(requestedStructureId, tileIndex, storage);
        }
        catch (IOException exception) { ReportHousingSaveError(exception.Message); }
        catch (UnauthorizedAccessException exception) { ReportHousingSaveError(exception.Message); }
        catch (InvalidDataException exception) { ReportHousingSaveError(exception.Message); }
        catch (ArgumentException exception) { ReportHousingSaveError(exception.Message); }
    }

    [ServerRpc]
    private void RequestHousingStorageTransferServerRpc(FixedString64Bytes requestedStructureId, int tileIndex,
        int slotIndex, bool toStorage, InventorySlot expected, ServerRpcParams rpcParams = default)
    {
        if (rpcParams.Receive.SenderClientId != OwnerClientId || !IsReady) return;
        string structureId = requestedStructureId.ToString();
        if (!CanAccessHousingStorage(structureId, tileIndex)) return;
        try
        {
            List<HostInventoryStore.SavedItem> storage = HostInventoryStore.LoadHousingStorage(playerId, structureId, tileIndex);
            if (storage == null) { ShowOwnerStatus("That storage terminal is no longer available."); return; }
            List<HostInventoryStore.SavedItem> items = CreateSavedItems();
            if (!TryTransferHousingStorageItems(items, storage, slotIndex, toStorage, expected, out string error))
            {
                ShowOwnerStatus(error);
                SendHousingStorageSnapshot(requestedStructureId, tileIndex, storage);
                return;
            }
            if (!HostInventoryStore.SaveHousingStorageTransfer(playerId, structureId, tileIndex, items, storage))
            {
                ShowOwnerStatus("That storage terminal is no longer available.");
                return;
            }
            ApplySavedItems(items);
            SendHousingStorageSnapshot(requestedStructureId, tileIndex, storage);
        }
        catch (IOException exception) { ReportHousingSaveError(exception.Message); }
        catch (UnauthorizedAccessException exception) { ReportHousingSaveError(exception.Message); }
        catch (InvalidDataException exception) { ReportHousingSaveError(exception.Message); }
        catch (ArgumentException exception) { ReportHousingSaveError(exception.Message); }
    }

    private static bool TryTransferHousingStorageItems(List<HostInventoryStore.SavedItem> items,
        List<HostInventoryStore.SavedItem> storage, int slotIndex, bool toStorage, InventorySlot expected,
        out string error)
    {
        List<HostInventoryStore.SavedItem> source = toStorage ? items : storage;
        List<HostInventoryStore.SavedItem> destination = toStorage ? storage : items;
        int limit = toStorage ? HousingStructure.StorageTerminalSlots : MaximumSlots;
        if (slotIndex < 0 || slotIndex >= source.Count || !ToInventorySlot(source[slotIndex]).Equals(expected))
        {
            error = "Items changed. Please try again.";
            return false;
        }
        HostInventoryStore.SavedItem item = source[slotIndex];
        if (item.itemId == DeliveryCargoId)
        {
            error = "Mission cargo cannot be transferred.";
            return false;
        }
        int available = Mathf.Max(0, limit - destination.Count) * MaximumStackSize;
        if (item.itemId != "engine_prototype")
            foreach (HostInventoryStore.SavedItem existing in destination)
                if (SameItem(existing, item)) available += Mathf.Max(0, MaximumStackSize - existing.count);
        if (available < item.count)
        {
            error = toStorage ? "Storage is full." : "Your inventory is full.";
            return false;
        }
        if (!TryAddItem(destination, item.itemId, item.itemName, item.count, item.quality, item.speed,
            item.experimentPoints, item.conductivity, item.energyUsed, item.potentialEnergy,
            item.coldResistance, item.decayResistance, item.entangleResistance, limit))
            throw new InvalidDataException("Housing storage transfer failed after capacity validation.");
        source.RemoveAt(slotIndex);
        error = string.Empty;
        return true;
    }

    private static InventorySlot ToInventorySlot(HostInventoryStore.SavedItem item)
    {
        return new InventorySlot(item.itemId, item.itemName, item.count, item.quality, item.speed,
            item.experimentPoints, item.conductivity, item.energyUsed, item.potentialEnergy,
            item.coldResistance, item.decayResistance, item.entangleResistance);
    }

    private void SendHousingStorageSnapshot(FixedString64Bytes structureId, int tileIndex,
        List<HostInventoryStore.SavedItem> storage)
    {
        InventorySlot[] snapshot = new InventorySlot[storage.Count];
        for (int i = 0; i < storage.Count; i++) snapshot[i] = ToInventorySlot(storage[i]);
        ReceiveHousingStorageClientRpc(structureId, tileIndex, snapshot,
            new ClientRpcParams { Send = new ClientRpcSendParams { TargetClientIds = new[] { OwnerClientId } } });
    }

    [ClientRpc]
    private void ReceiveHousingStorageClientRpc(FixedString64Bytes structureId, int tileIndex,
        InventorySlot[] items, ClientRpcParams clientRpcParams = default)
    {
        housingStorageStructureId = structureId.ToString();
        housingStorageTile = tileIndex;
        housingStorageItems = items;
    }

    [ServerRpc]
    private void RequestWithdrawHousingCreditsServerRpc(
        FixedString64Bytes requestedStructureId, int amount, ServerRpcParams rpcParams = default)
    {
        if (rpcParams.Receive.SenderClientId != OwnerClientId || !IsReady) return;
        if (amount <= 0) { ShowOwnerStatus("Enter a positive amount to withdraw."); return; }
        string structureId = requestedStructureId.ToString();
        if (GetManageableHousing(structureId) == null) return;
        try
        {
            if (!HostInventoryStore.TryWithdrawHousingCredits(playerId, structureId, amount,
                out int balance, out HostInventoryStore.SavedHousingStructure updatedStructure))
            {
                ShowOwnerStatus("The house does not have enough maintenance credits.");
                return;
            }
            credits.Value = balance;
            SyncHousingStructure(updatedStructure);
            ShowOwnerStatus($"Withdrew {amount} credits. Wallet balance: {balance}.");
        }
        catch (IOException exception) { ReportHousingSaveError(exception.Message); }
        catch (UnauthorizedAccessException exception) { ReportHousingSaveError(exception.Message); }
        catch (InvalidDataException exception) { ReportHousingSaveError(exception.Message); }
        catch (ArgumentException exception) { ReportHousingSaveError(exception.Message); }
    }

    [ServerRpc]
    private void RequestUpdateHousingServerRpc(FixedString64Bytes requestedStructureId,
        FixedString64Bytes requestedName, bool rotate, ServerRpcParams rpcParams = default)
    {
        if (rpcParams.Receive.SenderClientId != OwnerClientId || !IsReady) return;
        string structureId = requestedStructureId.ToString();
        HousingStructure structure = GetManageableHousing(structureId);
        if (structure == null) return;
        int rotation = rotate ? (structure.RotationQuarterTurns + 1) % 4 : structure.RotationQuarterTurns;
        string name = rotate ? structure.HouseName : requestedName.ToString().Trim();
        if (string.IsNullOrWhiteSpace(name))
        {
            ShowOwnerStatus("Enter a house name.");
            return;
        }
        if (rotate && !structure.CanRotate(rotation, transform))
        {
            ShowOwnerStatus("The house cannot rotate: the new space is obstructed.");
            return;
        }
        try
        {
            if (!HostInventoryStore.TryUpdateHousing(playerId, structureId, name, rotation,
                out HostInventoryStore.SavedHousingStructure updatedStructure))
            {
                ShowOwnerStatus("That house is no longer available.");
                return;
            }
            SyncHousingStructure(updatedStructure);
            ShowOwnerStatus(rotate ? "House rotated 90 degrees." : "House renamed.");
        }
        catch (IOException exception) { ReportHousingSaveError(exception.Message); }
        catch (UnauthorizedAccessException exception) { ReportHousingSaveError(exception.Message); }
        catch (InvalidDataException exception) { ReportHousingSaveError(exception.Message); }
        catch (ArgumentException exception) { ReportHousingSaveError(exception.Message); }
    }

    [ServerRpc]
    private void RequestRemoveHousingServerRpc(FixedString64Bytes requestedStructureId,
        ServerRpcParams rpcParams = default)
    {
        if (rpcParams.Receive.SenderClientId != OwnerClientId || !IsReady) return;
        string structureId = requestedStructureId.ToString();
        HousingStructure structure = GetManageableHousing(structureId);
        if (structure == null) return;
        List<HostInventoryStore.SavedItem> items = CreateSavedItems();
        string deedId = HousingTerminal.GetDeedId(structure.Size);
        if (!TryAddItem(items, deedId, $"{HousingTerminal.GetSizeName(structure.Size)} House Deed", 1))
        {
            ShowOwnerStatus("Free an inventory slot before removing the house.");
            return;
        }
        try
        {
            if (!HostInventoryStore.TryRemoveHousing(playerId, structureId, items, out int balance))
            {
                ShowOwnerStatus("That house is no longer available.");
                return;
            }
            credits.Value = balance;
            ApplySavedItems(items);
            DestroyHousingStructureClientRpc(requestedStructureId);
            ShowOwnerStatus("House removed. Its deed and maintenance balance were returned.");
        }
        catch (IOException exception) { ReportHousingSaveError(exception.Message); }
        catch (UnauthorizedAccessException exception) { ReportHousingSaveError(exception.Message); }
        catch (InvalidDataException exception) { ReportHousingSaveError(exception.Message); }
        catch (ArgumentException exception) { ReportHousingSaveError(exception.Message); }
    }

    private void SyncHousingStructure(HostInventoryStore.SavedHousingStructure structure,
        ClientRpcParams clientRpcParams = default)
    {
        HousingStructure existing = HousingStructure.GetById(structure.structureId);
        string ownerName = structure.ownerName ?? string.Empty;
        string houseName = structure.houseName ?? string.Empty;
        if (System.Text.Encoding.UTF8.GetByteCount(ownerName) > 61
            || System.Text.Encoding.UTF8.GetByteCount(houseName) > 61
            || structure.rotationQuarterTurns < 0 || structure.rotationQuarterTurns > 3)
            throw new InvalidDataException("A housing name or rotation cannot be synchronized.");
        SyncHousingStructureClientRpc(ToNetworkHousingStructureId(structure.structureId),
            new FixedString64Bytes(structure.ownerPlayerId), new FixedString64Bytes(ownerName),
            new FixedString64Bytes(houseName), structure.isPublic, structure.size,
            new Vector3(structure.x, structure.y, structure.z),
            structure.rotationQuarterTurns, structure.credits, structure.damagePercent,
            existing != null && existing.IsDoorOpen, structure.medicalTerminalTiles, structure.storageTerminalTiles, structure.floorTilesLocked,
            HostInventoryStore.GetHousingLightBrightness(structure), clientRpcParams);
        if (existing != null && existing.OwnerInside)
            SetHousingOccupiedClientRpc(ToNetworkHousingStructureId(structure.structureId), true, clientRpcParams);
    }

    [ClientRpc]
    private void SyncHousingStructureClientRpc(FixedString64Bytes structureId, FixedString64Bytes ownerPlayerId,
        FixedString64Bytes ownerName, FixedString64Bytes houseName, bool isPublic, int size, Vector3 position,
        int rotationQuarterTurns, int houseCredits, float damagePercent, bool doorOpen, ulong medicalTerminalTiles, ulong storageTerminalTiles,
        bool floorTilesLocked, int[] wallLightBrightness,
        ClientRpcParams clientRpcParams = default)
    {
        HousingStructure structure = HousingStructure.CreateOrUpdate(structureId.ToString(), ownerPlayerId.ToString(),
            ownerName.ToString(), houseName.ToString(), isPublic, size, position, rotationQuarterTurns,
            houseCredits, damagePercent, doorOpen);
        structure.SetMedicalTerminalTiles(medicalTerminalTiles);
        structure.SetStorageTerminalTiles(storageTerminalTiles);
        structure.SetInteriorSettings(floorTilesLocked, wallLightBrightness);
    }

    [ClientRpc]
    private void SetHousingOccupiedClientRpc(FixedString64Bytes structureId, bool occupied,
        ClientRpcParams clientRpcParams = default)
    {
        HousingStructure structure = HousingStructure.GetById(structureId.ToString());
        if (structure != null) structure.SetOwnerInside(occupied);
    }

    private void UpdateHousingDoors(bool close)
    {
        PlayerInventory[] players = FindObjectsByType<PlayerInventory>();
        foreach (HousingStructure structure in FindObjectsByType<HousingStructure>())
        {
            bool occupied = false;
            bool open = false;
            foreach (PlayerInventory candidate in players)
            {
                if (!candidate.IsSpawned || !candidate.IsReady || (close && candidate == this)) continue;
                bool isOwner = candidate.playerId == structure.OwnerPlayerId;
                if (isOwner && structure.ContainsPlayer(candidate.transform.position))
                    occupied = true;
                if (structure.ContainsPlayer(candidate.transform.position)
                    || ((isOwner || structure.IsPublic) && structure.IsNearDoor(candidate.transform.position)))
                    open = true;
            }
            if (occupied != structure.OwnerInside)
            {
                structure.SetOwnerInside(occupied);
                SetHousingOccupiedClientRpc(ToNetworkHousingStructureId(structure.StructureId), occupied);
            }
            if (open == structure.IsDoorOpen) continue;
            structure.SetDoorOpen(open, true);
            SetHousingDoorClientRpc(ToNetworkHousingStructureId(structure.StructureId), open);
        }
    }

    [ClientRpc]
    private void SetHousingDoorClientRpc(FixedString64Bytes structureId, bool open)
    {
        HousingStructure structure = HousingStructure.GetById(structureId.ToString());
        if (structure != null) structure.SetDoorOpen(open, true);
    }

    [ClientRpc]
    private void DestroyHousingStructureClientRpc(
        FixedString64Bytes structureId, ClientRpcParams clientRpcParams = default)
    {
        HousingStructure structure = HousingStructure.GetById(structureId.ToString());
        if (structure != null) Destroy(structure.gameObject);
    }

    [ServerRpc]
    private void RequestShuttleTicketServerRpc(int portIndex, bool returnTicket,
        ServerRpcParams rpcParams = default)
    {
        if (rpcParams.Receive.SenderClientId != OwnerClientId || !IsReady) return;
        ShuttlePort selectedPort = null;
        foreach (ShuttlePort port in FindObjectsByType<ShuttlePort>())
        {
            if (port.IsSpawned && port.PortIndex == portIndex && port.CanInteract(transform.position))
            {
                selectedPort = port;
                break;
            }
        }
        if (selectedPort == null)
        {
            ShowOwnerStatus("Move closer to a shuttleport ticket terminal.");
            return;
        }

        List<HostInventoryStore.SavedItem> items = CreateSavedItems();
        int fare = returnTicket ? ShuttleReturnFare : ShuttleOneWayFare;
        string ticketId = returnTicket ? ShuttleReturnTicketId : ShuttleTicketId;
        string ticketName = returnTicket ? "Return Shuttle Ticket" : "One-way Shuttle Ticket";
        int rides = returnTicket ? 2 : 1;
        if (!TryAddItem(items, ticketId, ticketName, rides))
        {
            ShowOwnerStatus("Your inventory is full.");
            return;
        }

        try
        {
            if (!HostInventoryStore.TryPurchaseShuttleTicket(playerId, fare, items, out int balance))
            {
                ShowOwnerStatus($"Not enough credits. This ticket costs {fare}.");
                return;
            }
            credits.Value = balance;
        }
        catch (IOException exception) { ReportSaveError(exception.Message); return; }
        catch (UnauthorizedAccessException exception) { ReportSaveError(exception.Message); return; }
        catch (InvalidDataException exception) { ReportSaveError(exception.Message); return; }
        catch (ArgumentException exception) { ReportSaveError(exception.Message); return; }

        ApplySavedItems(items);
        ShowOwnerStatus(returnTicket
            ? "Return ticket purchased: 2 shuttle rides added to your inventory."
            : "One-way shuttle ticket purchased.");
    }

    [ServerRpc]
    private void RequestBoardShuttleServerRpc(int portIndex, ServerRpcParams rpcParams = default)
    {
        if (rpcParams.Receive.SenderClientId != OwnerClientId || !IsReady) return;
        ShuttlePort port = null;
        foreach (ShuttlePort candidate in FindObjectsByType<ShuttlePort>())
        {
            if (candidate.IsSpawned && candidate.PortIndex == portIndex
                && candidate.CanInteract(transform.position))
            {
                port = candidate;
                break;
            }
        }
        if (port == null)
        {
            ShowOwnerStatus("Move closer to a shuttleport ticket terminal.");
            return;
        }

        ScheduledShuttle shuttle = ScheduledShuttle.Instance;
        if (shuttle == null || !shuttle.CanBoardAt(portIndex))
        {
            ShowOwnerStatus("The shuttle is not boarding at this port.");
            return;
        }

        List<HostInventoryStore.SavedItem> items = CreateSavedItems();
        if (!TryRedeemShuttleTicket(items, out string ticketMessage))
        {
            ShowOwnerStatus(ticketMessage);
            return;
        }
        if (!shuttle.TryBoardPlayer(NetworkObject, portIndex, out string boardMessage))
        {
            ShowOwnerStatus(boardMessage);
            return;
        }
        if (!TrySave(items))
        {
            shuttle.RemovePassenger(NetworkObject);
            return;
        }

        ApplySavedItems(items);
        ShowOwnerStatus("Ticket redeemed. You are aboard; the shuttle will depart shortly.");
    }

    internal static bool TryRedeemShuttleTicket(
        List<HostInventoryStore.SavedItem> items, out string message)
    {
        for (int i = 0; i < items.Count; i++)
        {
            HostInventoryStore.SavedItem item = items[i];
            if (item.itemId != ShuttleTicketId && item.itemId != ShuttleReturnTicketId) continue;
            item.count--;
            if (item.count <= 0) items.RemoveAt(i);
            else items[i] = item;
            message = "Ticket redeemed.";
            return true;
        }
        message = "You need a shuttle ticket to board.";
        return false;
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

    internal bool TryChargeLandingFine(int fine)
    {
        return TryChargeFine(fine, "Unauthorized landing area");
    }

    internal bool TryChargeNavigationLightFine(int fine)
    {
        return TryChargeFine(fine, "Navigation lights off");
    }

    private bool TryChargeFine(int fine, string reason)
    {
        if (!IsServer || !IsSpawned || !IsReady)
        {
            Debug.LogError($"Cannot charge {reason} fine: player inventory is unavailable.", this);
            return false;
        }
        try
        {
            credits.Value = HostInventoryStore.ChargeFine(playerId, fine);
            ShowOwnerStatus($"{reason}: fined {fine} credits. Balance: {credits.Value}.");
            return true;
        }
        catch (IOException exception) { ReportFineError(reason, exception.Message); }
        catch (UnauthorizedAccessException exception) { ReportFineError(reason, exception.Message); }
        catch (InvalidDataException exception) { ReportFineError(reason, exception.Message); }
        catch (ArgumentException exception) { ReportFineError(reason, exception.Message); }
        return false;
    }

    private void ReportFineError(string reason, string details)
    {
        Debug.LogError($"Could not charge {reason} fine for player {playerId}: {details}", this);
        ShowOwnerStatus($"{reason} fine could not be saved. Check the host log.");
    }

    internal void WarnUnauthorizedLanding()
    {
        ShowOwnerStatus("Unauthorized landing area: 100-credit fines begin after 5 seconds.");
    }

    internal void WarnNavigationLightsOff()
    {
        ShowOwnerStatus("Navigation lights off: 500-credit fines begin after 5 seconds in flight.");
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
            ShowOwnerStatus("Move closer to the power cube terminal.");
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
            || (vehicle.IsFreightBarge && vehicleSlot < vehicle.EngineSlotCount + vehicle.PowerSlotCount)
            || vehicleSlot < 0 || vehicleSlot >= vehicle.CargoSlotCount + vehicle.EngineSlotCount + vehicle.PowerSlotCount)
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
            if (vehicleSlot < vehicle.EngineSlotCount)
            {
                if (source.itemId != "engine_cube") return false;
                if (vehicleSlot == 0)
                {
                    if (state.engineInstalled) return false;
                    state.engineInstalled = true;
                    state.engineQuality = source.quality;
                    state.engineSpeed = source.speed;
                    state.engineExperimentPoints = source.experimentPoints;
                }
                else
                {
                    int index = vehicleSlot - 1;
                    if (state.extraEngineSlots[index].installed) return false;
                    state.extraEngineSlots[index] = new HostInventoryStore.SavedEngineSlot
                    {
                        installed = true, quality = source.quality, speed = source.speed,
                        experimentPoints = source.experimentPoints
                    };
                }
            }
            else if (vehicleSlot < vehicle.EngineSlotCount + vehicle.PowerSlotCount)
            {
                if (source.itemId != "power_cube" && source.itemId != "rechargeable_power_cube") return false;
                int powerIndex = vehicleSlot - vehicle.EngineSlotCount;
                if (powerIndex == 0)
                {
                    if (state.powerInstalled) return false;
                    state.powerInstalled = true;
                    state.powerRechargeable = source.itemId == "rechargeable_power_cube";
                    state.powerQuality = source.quality;
                    state.powerEnergyUsed = source.energyUsed;
                }
                else
                {
                    int index = powerIndex - 1;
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
                int index = vehicleSlot - vehicle.EngineSlotCount - vehicle.PowerSlotCount;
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
            if (vehicleSlot < vehicle.EngineSlotCount)
            {
                HostInventoryStore.SavedEngineSlot slot = vehicleSlot == 0
                    ? new HostInventoryStore.SavedEngineSlot
                    {
                        installed = state.engineInstalled, quality = state.engineQuality,
                        speed = state.engineSpeed, experimentPoints = state.engineExperimentPoints
                    }
                    : state.extraEngineSlots[vehicleSlot - 1];
                if (!slot.installed) return false;
                itemId = "engine_cube";
                itemName = "Engine Cube";
                quality = slot.quality;
                speed = slot.speed;
                experimentPoints = slot.experimentPoints;
            }
            else if (vehicleSlot < vehicle.EngineSlotCount + vehicle.PowerSlotCount)
            {
                int powerIndex = vehicleSlot - vehicle.EngineSlotCount;
                HostInventoryStore.SavedPowerSlot slot = powerIndex == 0
                    ? new HostInventoryStore.SavedPowerSlot
                    {
                        installed = state.powerInstalled, rechargeable = state.powerRechargeable,
                        quality = state.powerQuality, energyUsed = state.powerEnergyUsed
                    }
                    : state.extraPowerSlots[powerIndex - 1];
                if (!slot.installed) return false;
                itemId = slot.rechargeable ? "rechargeable_power_cube" : "power_cube";
                itemName = slot.rechargeable ? "Rechargeable Power Cube" : "Power Cube";
                quality = slot.quality;
                energyUsed = slot.energyUsed;
            }
            else
            {
                int index = vehicleSlot - vehicle.EngineSlotCount - vehicle.PowerSlotCount;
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
            if (vehicleSlot < vehicle.EngineSlotCount)
            {
                if (vehicleSlot == 0)
                {
                    state.engineInstalled = false;
                    state.engineQuality = 0;
                    state.engineSpeed = 0;
                    state.engineExperimentPoints = 0;
                }
                else state.extraEngineSlots[vehicleSlot - 1] = default;
                state.isOn = false;
            }
            else if (vehicleSlot < vehicle.EngineSlotCount + vehicle.PowerSlotCount)
                Vehicle.RemovePowerCube(state, vehicleSlot - vehicle.EngineSlotCount);
            else
            {
                int index = vehicleSlot - vehicle.EngineSlotCount - vehicle.PowerSlotCount;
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
            ApplySavedWaypoints(HostInventoryStore.LoadWaypoints(playerId));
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
            HostInventoryStore.SavedPlayerLocation location = HostInventoryStore.LoadPlayerLocation(playerId);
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

            SynchronizeHousingSnapshotToOwner();

            if (location == null)
            {
                nextLocationSave = Time.unscaledTime + LocationSaveInterval;
                inventoryReady.Value = true;
            }
            else
            {
                pendingLocation = location;
                locationRestorePending = true;
                StartCoroutine(RestorePlayerLocation());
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
    private void AddWaypointServerRpc(
        FixedString64Bytes waypointName, FixedString128Bytes sceneName, Vector3 position, float radius,
        ServerRpcParams rpcParams = default)
    {
        if (rpcParams.Receive.SenderClientId != OwnerClientId || !IsReady) return;

        string name = waypointName.ToString().Trim();
        string scene = sceneName.ToString();
        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(scene) || !IsFinite(position)
            || float.IsNaN(radius) || float.IsInfinity(radius) || radius < 1f)
        {
            ShowOwnerStatus("That waypoint is invalid.");
            return;
        }

        List<HostInventoryStore.SavedWaypoint> savedWaypoints = CreateSavedWaypoints();
        savedWaypoints.Add(new HostInventoryStore.SavedWaypoint
        {
            name = name,
            scene = scene,
            x = position.x,
            y = position.y,
            z = position.z,
            radius = radius
        });
        if (!TrySaveWaypoints(savedWaypoints)) return;

        waypoints.Add(new WaypointData(name, scene, position, radius));
        selectedWaypointIndex.Value = waypoints.Count - 1;
        ShowOwnerStatus($"Waypoint added: {name}");
    }

    [ServerRpc]
    private void SelectWaypointServerRpc(int index, ServerRpcParams rpcParams = default)
    {
        if (rpcParams.Receive.SenderClientId != OwnerClientId || !IsReady) return;
        if (index < 0 || index >= waypoints.Count)
        {
            ShowOwnerStatus("That waypoint is no longer available.");
            return;
        }

        selectedWaypointIndex.Value = index;
    }

    [ServerRpc]
    private void DeleteWaypointServerRpc(int index, WaypointData expected, ServerRpcParams rpcParams = default)
    {
        if (rpcParams.Receive.SenderClientId != OwnerClientId || !IsReady) return;
        if (index < 0 || index >= waypoints.Count || !waypoints[index].Equals(expected))
        {
            ShowOwnerStatus("That waypoint is no longer available.");
            return;
        }

        List<HostInventoryStore.SavedWaypoint> savedWaypoints = CreateSavedWaypoints();
        savedWaypoints.RemoveAt(index);
        if (!TrySaveWaypoints(savedWaypoints)) return;

        int nextSelection = WaypointSelectionAfterRemoval(selectedWaypointIndex.Value, index);
        waypoints.RemoveAt(index);
        selectedWaypointIndex.Value = nextSelection;
        ShowOwnerStatus($"Waypoint deleted: {expected.Name}");
    }

    private static int WaypointSelectionAfterRemoval(int selectedIndex, int removedIndex)
    {
        if (selectedIndex == removedIndex) return -1;
        return selectedIndex > removedIndex ? selectedIndex - 1 : selectedIndex;
    }

    private IEnumerator RestorePlayerLocation()
    {
        HostInventoryStore.SavedPlayerLocation location = pendingLocation;
        float deadline = Time.realtimeSinceStartup + TransportRestoreWait;
        if (location.transport == "vehicle")
        {
            do
            {
                foreach (Vehicle vehicle in FindObjectsByType<Vehicle>())
                {
                    if (vehicle.VehicleId != location.vehicleId || !vehicle.IsSpawned || !vehicle.IsReady)
                        continue;
                    VehicleInteraction interaction = GetComponent<VehicleInteraction>();
                    if (interaction != null && interaction.TryRestoreRide(vehicle, out Vector3 mount, out float yaw))
                    {
                        SendLocationRestore(mount, yaw, false);
                        yield break;
                    }
                    break;
                }
                yield return null;
            } while (IsSpawned && Time.realtimeSinceStartup < deadline);
        }
        else if (location.transport == "shuttle")
        {
            do
            {
                ScheduledShuttle shuttle = ScheduledShuttle.Instance;
                if (shuttle != null && shuttle.TryRestorePassenger(NetworkObject, out _))
                {
                    SendLocationRestore(transform.localPosition, transform.localEulerAngles.y, true);
                    yield break;
                }
                yield return null;
            } while (IsSpawned && Time.realtimeSinceStartup < deadline);
        }

        if (!IsSpawned) yield break;
        Vector3 position = new Vector3(location.x, location.y, location.z);
        bool transportUnavailable = !string.IsNullOrEmpty(location.transport);
        Physics.SyncTransforms();
        if (transportUnavailable || !IsLocationClear(position, null))
        {
            if (!TryGroundLocation(position, out position))
            {
                Debug.LogError("Cannot restore player location: no clear terrain is near the saved position.", this);
                ShowOwnerStatus("Could not restore your location. Check the host log.");
                yield break;
            }
            ShowOwnerStatus(transportUnavailable
                ? "Your saved transport is unavailable; you returned to the ground."
                : "Your saved location was obstructed; you returned to nearby ground.");
        }
        GetComponent<VehicleInteraction>().Teleport(position, Quaternion.Euler(0f, location.yaw, 0f));
        SendLocationRestore(position, location.yaw, false);
    }

    private bool TryGroundLocation(Vector3 savedPosition, out Vector3 groundedPosition)
    {
        groundedPosition = savedPosition;
        UnevenGround terrain = FindAnyObjectByType<UnevenGround>();
        Collider ground = terrain != null ? terrain.GetComponent<Collider>() : null;
        CharacterController controller = GetComponent<CharacterController>();
        if (ground == null || !ground.enabled || controller == null) return false;
        Physics.SyncTransforms();
        Bounds bounds = ground.bounds;
        float height = bounds.max.y + controller.height + controller.skinWidth;
        for (int ring = 0; ring <= 32; ring++)
        {
            int samples = ring == 0 ? 1 : 8;
            for (int sample = 0; sample < samples; sample++)
            {
                float angle = sample * Mathf.PI * 0.25f;
                float radius = ring * 2f;
                Vector3 origin = new Vector3(savedPosition.x + Mathf.Cos(angle) * radius,
                    height, savedPosition.z + Mathf.Sin(angle) * radius);
                if (!ground.Raycast(new Ray(origin, Vector3.down), out RaycastHit hit,
                    height - bounds.min.y + controller.height)) continue;
                Vector3 candidate = new Vector3(origin.x,
                    hit.point.y + controller.height * 0.5f - controller.center.y + controller.skinWidth, origin.z);
                if (!IsLocationClear(candidate, ground)) continue;
                groundedPosition = candidate;
                return true;
            }
        }
        return false;
    }

    private bool IsLocationClear(Vector3 position, Collider ground)
    {
        CharacterController controller = GetComponent<CharacterController>();
        Vector3 center = position + transform.rotation * controller.center;
        float halfSegment = Mathf.Max(0f, controller.height * 0.5f - controller.radius);
        foreach (Collider obstacle in Physics.OverlapCapsule(center + Vector3.up * halfSegment,
            center - Vector3.up * halfSegment, controller.radius,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
        {
            if (obstacle != ground && !obstacle.transform.IsChildOf(transform)) return false;
        }
        return true;
    }

    private void SendLocationRestore(Vector3 position, float yaw, bool shuttle)
    {
        restoringShuttle = shuttle;
        RestoreLocationClientRpc(position, yaw, shuttle, new ClientRpcParams
        {
            Send = new ClientRpcSendParams { TargetClientIds = new[] { OwnerClientId } }
        });
    }

    [ClientRpc]
    private void RestoreLocationClientRpc(Vector3 position, float yaw, bool shuttle,
        ClientRpcParams clientRpcParams = default)
    {
        if (!IsOwner) return;
        if (shuttle)
        {
            StartCoroutine(RestoreShuttleSeat(position, yaw));
            return;
        }
        GetComponent<VehicleInteraction>().Teleport(position, Quaternion.Euler(0f, yaw, 0f));
        TeleportOwnerNetworkTransform();
        StartCoroutine(ConfirmAfterTransformUpdate());
    }

    private IEnumerator RestoreShuttleSeat(Vector3 localPosition, float localYaw)
    {
        float deadline = Time.realtimeSinceStartup + TransportRestoreWait;
        while (IsSpawned && (transform.parent == null
            || transform.parent.GetComponent<ScheduledShuttle>() == null)
            && Time.realtimeSinceStartup < deadline)
            yield return null;
        if (!IsSpawned) yield break;
        bool aboard = transform.parent != null && transform.parent.GetComponent<ScheduledShuttle>() != null;
        if (aboard)
        {
            CharacterController controller = GetComponent<CharacterController>();
            bool wasEnabled = controller.enabled;
            controller.enabled = false;
            transform.localPosition = localPosition;
            transform.localRotation = Quaternion.Euler(0f, localYaw, 0f);
            controller.enabled = wasEnabled;
            TeleportOwnerNetworkTransform();
        }
        if (aboard) StartCoroutine(ConfirmAfterTransformUpdate());
        else ConfirmLocationRestoreServerRpc(false);
    }

    private IEnumerator ConfirmAfterTransformUpdate()
    {
        int tick = NetworkManager.LocalTime.Tick;
        while (IsSpawned && NetworkManager.LocalTime.Tick <= tick) yield return null;
        if (!IsSpawned) yield break;
        yield return null;
        if (IsSpawned) ConfirmLocationRestoreServerRpc(true);
    }

    private void TeleportOwnerNetworkTransform()
    {
        NetworkTransform networkTransform = GetComponent<NetworkTransform>();
        if (networkTransform != null)
            networkTransform.Teleport(transform.position, transform.rotation, transform.localScale);
    }

    [ServerRpc]
    private void ConfirmLocationRestoreServerRpc(bool success, ServerRpcParams rpcParams = default)
    {
        if (rpcParams.Receive.SenderClientId != OwnerClientId || !locationRestorePending) return;
        if (restoringShuttle && (!success || transform.parent == null
            || transform.parent.GetComponent<ScheduledShuttle>() == null))
        {
            ScheduledShuttle shuttle = ScheduledShuttle.Instance;
            if (shuttle != null) shuttle.RemovePassenger(NetworkObject);
            Vector3 saved = new Vector3(pendingLocation.x, pendingLocation.y, pendingLocation.z);
            if (!TryGroundLocation(saved, out Vector3 grounded))
            {
                Debug.LogError("Cannot restore player location: no clear terrain is near the saved position.", this);
                ShowOwnerStatus("Could not restore your location. Check the host log.");
                return;
            }
            ShowOwnerStatus("Your saved shuttle is unavailable; you returned to the ground.");
            GetComponent<VehicleInteraction>().Teleport(grounded, Quaternion.Euler(0f, pendingLocation.yaw, 0f));
            SendLocationRestore(grounded, pendingLocation.yaw, false);
            return;
        }
        locationRestorePending = false;
        pendingLocation = null;
        nextLocationSave = Time.unscaledTime + LocationSaveInterval;
        inventoryReady.Value = true;
    }

    private void SaveCurrentLocation(bool force)
    {
        if (string.IsNullOrWhiteSpace(playerId)) return;
        Vector3 position = transform.position;
        HostInventoryStore.SavedPlayerLocation location = new HostInventoryStore.SavedPlayerLocation
        {
            x = position.x, y = position.y, z = position.z, yaw = transform.eulerAngles.y
        };
        VehicleInteraction interaction = GetComponent<VehicleInteraction>();
        if (interaction != null && interaction.IsRidingVehicle)
        {
            if (!interaction.TryGetRiddenVehicle(out Vehicle vehicle))
            {
                ReportLocationSaveError("The player's mounted vehicle is missing.");
                return;
            }
            location.transport = "vehicle";
            location.vehicleId = vehicle.VehicleId;
        }
        else if ((transform.parent != null && transform.parent.GetComponent<ScheduledShuttle>() != null)
            || (ScheduledShuttle.Instance != null && ScheduledShuttle.Instance.HasPassenger(NetworkObjectId)))
            location.transport = "shuttle";

        if (!force && lastSavedLocation != null
            && lastSavedLocation.transport == location.transport && lastSavedLocation.vehicleId == location.vehicleId
            && (new Vector3(lastSavedLocation.x, lastSavedLocation.y, lastSavedLocation.z) - position).sqrMagnitude < 0.01f
            && Mathf.Abs(Mathf.DeltaAngle(lastSavedLocation.yaw, location.yaw)) < 0.5f) return;
        try
        {
            HostInventoryStore.SavePlayerLocation(playerId, location);
            lastSavedLocation = location;
        }
        catch (IOException exception) { ReportLocationSaveError(exception.Message); }
        catch (UnauthorizedAccessException exception) { ReportLocationSaveError(exception.Message); }
        catch (InvalidDataException exception) { ReportLocationSaveError(exception.Message); }
        catch (ArgumentException exception) { ReportLocationSaveError(exception.Message); }
    }

    internal void SaveBeforeTransportShutdown()
    {
        if (!IsServer || !inventoryReady.Value) return;
        SaveCurrentLocation(true);
        savedBeforeTransportShutdown = true;
    }

    private void ReportLocationSaveError(string details)
    {
        Debug.LogError($"Could not save player location for {playerId}: {details}", this);
        if (IsSpawned && NetworkManager != null && !NetworkManager.ShutdownInProgress)
            ShowOwnerStatus("Your location could not be saved. Check the host log.");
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
        if (HousingTerminal.TryGetSizeForDeedId(selectedItem.ItemId.ToString(), out _))
        {
            ShowStatusClientRpc(new FixedString128Bytes("Select Place on a housing deed to choose a site."));
            return;
        }
        if (selectedItem.ItemId.ToString() == "surveying_tool")
        {
            surveyingToolActive.Value = !surveyingToolActive.Value;
            ShowStatusClientRpc(new FixedString128Bytes(
                surveyingToolActive.Value ? "Surveying tool activated." : "Surveying tool deactivated."));
            return;
        }
        if (IsShuttleTicket(selectedItem.ItemId.ToString()))
        {
            ShowStatusClientRpc(new FixedString128Bytes("Shuttle tickets are redeemed at a shuttleport terminal."));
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
        if (HousingTerminal.TryGetSizeForDeedId(selectedItem.ItemId.ToString(), out _))
        {
            ShowStatusClientRpc(new FixedString128Bytes("Housing deeds must be placed, not dropped."));
            return;
        }
        if (IsShuttleTicket(selectedItem.ItemId.ToString()))
        {
            ShowStatusClientRpc(new FixedString128Bytes("Shuttle tickets cannot be dropped."));
            return;
        }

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

    private static bool TryAddItem(List<HostInventoryStore.SavedItem> items, string itemId, string itemName, int count,
        int quality = 0, int speed = 0, int experimentPoints = 0, int conductivity = 0, float energyUsed = 0f,
        int potentialEnergy = 0, int coldResistance = 0, int decayResistance = 0, int entangleResistance = 0,
        int maximumSlots = MaximumSlots)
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

        while (remaining > 0 && items.Count < maximumSlots)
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

    private List<HostInventoryStore.SavedWaypoint> CreateSavedWaypoints()
    {
        List<HostInventoryStore.SavedWaypoint> savedWaypoints =
            new List<HostInventoryStore.SavedWaypoint>(waypoints.Count);
        foreach (WaypointData waypoint in waypoints)
        {
            savedWaypoints.Add(new HostInventoryStore.SavedWaypoint
            {
                name = waypoint.Name.ToString(),
                scene = waypoint.Scene.ToString(),
                x = waypoint.Position.x,
                y = waypoint.Position.y,
                z = waypoint.Position.z,
                radius = waypoint.Radius
            });
        }

        return savedWaypoints;
    }

    private void ApplySavedWaypoints(List<HostInventoryStore.SavedWaypoint> savedWaypoints)
    {
        waypoints.Clear();
        if (savedWaypoints != null)
        {
            foreach (HostInventoryStore.SavedWaypoint waypoint in savedWaypoints)
                waypoints.Add(new WaypointData(waypoint.name, waypoint.scene,
                    new Vector3(waypoint.x, waypoint.y, waypoint.z), waypoint.radius));
        }

        selectedWaypointIndex.Value = waypoints.Count - 1;
    }

    private void OnWaypointsChanged(NetworkListEvent<WaypointData> change)
    {
        UpdateWaypointBeacon();
    }

    private void OnSelectedWaypointChanged(int previousIndex, int newIndex)
    {
        UpdateWaypointBeacon();
    }

    private void OnWaypointSceneChanged(Scene previousScene, Scene newScene)
    {
        UpdateWaypointBeacon();
    }

    private void OnWaypointSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        UpdateWaypointBeacon();
    }

    private void OnWaypointSceneUnloaded(Scene scene)
    {
        UpdateWaypointBeacon();
    }

    private void UpdateWaypointBeacon()
    {
        if (!IsOwner || !IsSpawned || !TryGetSelectedWaypoint(out WaypointData waypoint)
            || !IsWaypointSceneLoaded(waypoint))
        {
            if (waypointBeacon != null) waypointBeacon.SetActive(false);
            return;
        }

        if (waypointBeacon == null)
        {
            Shader shader = Resources.Load<Shader>("WaypointEffect");
            if (shader == null)
            {
                Debug.LogError("Could not load the waypoint effect shader.", this);
                return;
            }

            waypointBeacon = new GameObject("Waypoint Beacon");
            GameObject beam = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            beam.transform.SetParent(waypointBeacon.transform, false);
            const float beaconHeight = 32f;
            beam.transform.localPosition = Vector3.up * (beaconHeight * 0.5f);
            beam.transform.localScale = new Vector3(2f, beaconHeight * 0.5f, 2f);
            beam.name = "Waypoint Light Beam";
            Collider beaconCollider = beam.GetComponent<Collider>();
            beaconCollider.enabled = false;
            Destroy(beaconCollider);

            waypointBeaconMaterial = new Material(shader);
            waypointBeaconMaterial.SetColor("_Color", new Color(0.1f, 0.8f, 1f, 0.035f));
            waypointBeaconMaterial.SetFloat("_BeamFade", 1f);
            Renderer beaconRenderer = beam.GetComponent<Renderer>();
            beaconRenderer.sharedMaterial = waypointBeaconMaterial;
            beaconRenderer.shadowCastingMode = ShadowCastingMode.Off;
            beaconRenderer.receiveShadows = false;

            waypointRingMaterial = new Material(shader);
            waypointRingMaterial.SetColor("_Color", new Color(0.1f, 0.8f, 1f, 0.8f));
            waypointRingMesh = CreateWaypointRingMesh();
            GameObject rings = new GameObject("Waypoint Particle Rings");
            rings.transform.SetParent(waypointBeacon.transform, false);
            waypointRings = rings.AddComponent<ParticleSystem>();
            ParticleSystem.MainModule main = waypointRings.main;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.startLifetime = 4f;
            main.startSpeed = 0f;
            main.maxParticles = 8;
            ParticleSystem.EmissionModule emission = waypointRings.emission;
            emission.rateOverTime = 0.75f;
            ParticleSystem.ShapeModule shape = waypointRings.shape;
            shape.enabled = false;
            ParticleSystem.VelocityOverLifetimeModule velocity = waypointRings.velocityOverLifetime;
            velocity.enabled = true;
            velocity.y = 2f;
            Gradient fade = new Gradient();
            fade.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.1f),
                    new GradientAlphaKey(0f, 1f) });
            ParticleSystem.ColorOverLifetimeModule color = waypointRings.colorOverLifetime;
            color.enabled = true;
            color.color = new ParticleSystem.MinMaxGradient(fade);
            ParticleSystemRenderer ringRenderer = rings.GetComponent<ParticleSystemRenderer>();
            ringRenderer.renderMode = ParticleSystemRenderMode.Mesh;
            ringRenderer.alignment = ParticleSystemRenderSpace.Local;
            ringRenderer.mesh = waypointRingMesh;
            ringRenderer.sharedMaterial = waypointRingMaterial;
            ringRenderer.SetActiveVertexStreams(new List<ParticleSystemVertexStream>
            {
                ParticleSystemVertexStream.Position,
                ParticleSystemVertexStream.Color
            });
            ringRenderer.shadowCastingMode = ShadowCastingMode.Off;
            ringRenderer.receiveShadows = false;

            waypointParticleMaterial = new Material(shader);
            waypointParticleMaterial.SetColor("_Color", new Color(0.3f, 2.5f, 3f, 1f));
            waypointParticleMaterial.SetFloat("_SoftParticle", 1f);
            waypointParticles = CreateWaypointParticles(waypointBeacon.transform, waypointParticleMaterial);
        }

        float radius = Mathf.Max(1f, waypoint.Radius);
        waypointBeacon.transform.position = waypoint.Position;
        Transform beamTransform = waypointBeacon.transform.GetChild(0);
        beamTransform.localScale = new Vector3(radius * 2f, 16f, radius * 2f);
        waypointRings.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        waypointParticles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        ParticleSystem.MainModule ringMain = waypointRings.main;
        ringMain.startSize = radius;
        if (!waypointBeacon.activeSelf) waypointBeacon.SetActive(true);
        SetWaypointParticleOrigins(waypoint.Position, radius, waypointParticleOrigins);
        waypointParticleOriginIndex = 0;
        waypointParticleRemainder = 0f;
        waypointRings.Play();
        waypointParticles.Play();
        EmitWaypointParticles(waypointParticleOrigins.Length);
    }

    private static ParticleSystem CreateWaypointParticles(Transform parent, Material material)
    {
        GameObject particlesObject = new GameObject("Waypoint Ground Glow");
        particlesObject.transform.SetParent(parent, false);
        ParticleSystem particles = particlesObject.AddComponent<ParticleSystem>();
        ParticleSystem.MainModule main = particles.main;
        main.playOnAwake = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startLifetime = new ParticleSystem.MinMaxCurve(1.5f, 2.5f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.3f, 0.55f);
        main.startSpeed = 0f;
        main.maxParticles = 256;
        ParticleSystem.EmissionModule emission = particles.emission;
        emission.enabled = false;
        ParticleSystem.ShapeModule shape = particles.shape;
        shape.enabled = false;
        Gradient fade = new Gradient();
        fade.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
        ParticleSystem.ColorOverLifetimeModule color = particles.colorOverLifetime;
        color.enabled = true;
        color.color = new ParticleSystem.MinMaxGradient(fade);
        ParticleSystemRenderer renderer = particles.GetComponent<ParticleSystemRenderer>();
        renderer.renderMode = ParticleSystemRenderMode.Billboard;
        renderer.sharedMaterial = material;
        renderer.SetActiveVertexStreams(new List<ParticleSystemVertexStream>
        {
            ParticleSystemVertexStream.Position,
            ParticleSystemVertexStream.Color,
            ParticleSystemVertexStream.UV
        });
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        return particles;
    }

    private static void SetWaypointParticleOrigins(Vector3 center, float radius, Vector3[] origins)
    {
        for (int i = 0; i < origins.Length; i++)
        {
            float angle = i * Mathf.PI * 2f / origins.Length;
            Vector3 sample = center + new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius);
            if (Physics.Raycast(sample + Vector3.up * 10f, Vector3.down, out RaycastHit hit,
                1010f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                sample.y = hit.point.y;
            origins[i] = sample + Vector3.up * 0.08f;
        }
    }

    private void UpdateWaypointParticles()
    {
        if (waypointBeacon == null || !waypointBeacon.activeInHierarchy || waypointParticles == null) return;
        waypointParticleRemainder += Time.deltaTime * 48f;
        int count = Mathf.FloorToInt(waypointParticleRemainder);
        waypointParticleRemainder -= count;
        EmitWaypointParticles(count);
    }

    private void EmitWaypointParticles(int count)
    {
        for (int i = 0; i < count; i++)
        {
            Vector3 origin = waypointParticleOrigins[waypointParticleOriginIndex];
            waypointParticleOriginIndex = (waypointParticleOriginIndex + 1) % waypointParticleOrigins.Length;
            ParticleSystem.EmitParams particle = new ParticleSystem.EmitParams
            {
                position = origin,
                velocity = Vector3.up * UnityEngine.Random.Range(0.8f, 1.8f)
            };
            waypointParticles.Emit(particle, 1);
        }
    }

    private static Mesh CreateWaypointRingMesh()
    {
        const int segments = 96;
        Vector3[] vertices = new Vector3[(segments + 1) * 2];
        int[] triangles = new int[segments * 6];
        for (int i = 0; i <= segments; i++)
        {
            float angle = i * Mathf.PI * 2f / segments;
            Vector3 direction = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
            vertices[i * 2] = direction * 1.02f;
            vertices[i * 2 + 1] = direction;
            if (i == segments) continue;
            int vertex = i * 2;
            int triangle = i * 6;
            triangles[triangle] = vertex;
            triangles[triangle + 1] = vertex + 2;
            triangles[triangle + 2] = vertex + 1;
            triangles[triangle + 3] = vertex + 1;
            triangles[triangle + 4] = vertex + 2;
            triangles[triangle + 5] = vertex + 3;
        }

        Mesh mesh = new Mesh { name = "Waypoint Ring" };
        mesh.vertices = vertices;
        mesh.triangles = triangles;
        mesh.RecalculateBounds();
        return mesh;
    }

    private static bool SameItem(HostInventoryStore.SavedItem a, HostInventoryStore.SavedItem b)
    {
        return a.itemId == b.itemId && a.quality == b.quality && a.conductivity == b.conductivity && a.speed == b.speed
            && a.experimentPoints == b.experimentPoints && a.energyUsed == b.energyUsed
            && a.potentialEnergy == b.potentialEnergy && a.coldResistance == b.coldResistance
            && a.decayResistance == b.decayResistance && a.entangleResistance == b.entangleResistance;
    }

    private static bool IsShuttleTicket(string itemId)
    {
        return itemId == ShuttleTicketId || itemId == ShuttleReturnTicketId;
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

    private bool TrySaveWaypoints(List<HostInventoryStore.SavedWaypoint> savedWaypoints)
    {
        try
        {
            HostInventoryStore.SaveWaypoints(playerId, savedWaypoints);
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
        catch (ArgumentException exception)
        {
            ReportSaveError(exception.Message);
        }

        return false;
    }

    private static string TruncateWaypointName(string value)
    {
        string name = string.IsNullOrWhiteSpace(value) ? "Waypoint" : value.Trim();
        int length = name.Length;
        while (length > 0 && System.Text.Encoding.UTF8.GetByteCount(name.Substring(0, length)) > 61)
        {
            length--;
            if (length > 0 && char.IsHighSurrogate(name[length - 1]) && char.IsLowSurrogate(name[length]))
                length--;
        }

        string result = name.Substring(0, length).Trim();
        return string.IsNullOrWhiteSpace(result) ? "Waypoint" : result;
    }

    private static bool IsFinite(Vector3 position)
    {
        return !float.IsNaN(position.x) && !float.IsInfinity(position.x)
            && !float.IsNaN(position.y) && !float.IsInfinity(position.y)
            && !float.IsNaN(position.z) && !float.IsInfinity(position.z);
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

    private void ReportHousingSaveError(string details)
    {
        Debug.LogError($"Could not update housing for player {playerId}: {details}", this);
        ShowOwnerStatus("Housing data could not be saved. Check the host log.");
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

    public static GameObject Create(Collider ground, Vector3 center, Vector2 halfSize, string label, Color color)
    {
        const int subdivisions = 24;
        Vector3[] vertices = new Vector3[(subdivisions + 1) * (subdivisions + 1)];
        int[] triangles = new int[subdivisions * subdivisions * 6];
        Bounds bounds = ground.bounds;
        for (int z = 0; z <= subdivisions; z++)
        for (int x = 0; x <= subdivisions; x++)
        {
            Vector3 point = new Vector3(center.x - halfSize.x + 2f * halfSize.x * x / subdivisions,
                bounds.max.y + 2f, center.z - halfSize.y + 2f * halfSize.y * z / subdivisions);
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
        Material material = RuntimeGlowMaterial.Create(color, Color.black);
        if (material == null) return null;
        GameObject tile = new GameObject(label + " delivery tile");
        tile.layer = 2;
        tile.transform.position = center;
        DeliveryTileVisual visual = tile.AddComponent<DeliveryTileVisual>();
        visual.tileMesh = new Mesh { name = label + " delivery tile mesh" };
        visual.tileMesh.vertices = vertices;
        visual.tileMesh.triangles = triangles;
        visual.tileMesh.RecalculateNormals();
        tile.AddComponent<MeshFilter>().sharedMesh = visual.tileMesh;
        visual.tileMaterial = material;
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
