using System;
using System.Collections.Generic;
using System.IO;
using TMPro;
using Unity.Netcode;
using UnityEngine;

[RequireComponent(typeof(NetworkObject))]
public sealed class GarageTerminal : NetworkBehaviour
{
    private const double LandingClearanceTimeout = 120.0;
    internal const float RechargePadWidth = 15f;
    internal const float RechargePadLength = 25f;
    public static readonly string[] VehicleAssets =
        { "m68", "hover_airspeeder", "big_droid", "hm77", "m86", "scout_speeder", "cargo_hauler", "hover_bike" };
    public static readonly string[] StarshipAssets = { "starship_scout", "starship_freighter", "starship_interceptor", "starship_destroyer" };

    public static string[] GetSpawnNames(bool starport)
    {
        string[] assets = starport ? StarshipAssets : VehicleAssets;
        string[] names = new string[assets.Length];
        for (int i = 0; i < assets.Length; i++)
        {
            if (VehicleAssetLoader.TryGetVehicleAsset(assets[i], out VehicleAssetData.VehicleDefinition asset)
                && !string.IsNullOrWhiteSpace(asset.name))
                names[i] = asset.name;
            else
                Debug.LogError($"Garage cannot display vehicle asset '{assets[i]}': definition or name missing.");
        }
        return names;
    }

    public static string GetAssetName(string assetId)
    {
        if (VehicleAssetLoader.TryGetVehicleAsset(assetId, out VehicleAssetData.VehicleDefinition asset)
            && !string.IsNullOrWhiteSpace(asset.name))
            return asset.name;
        return "Unknown ship";
    }
    public float Width => repairGarage ? 50f : RechargePadWidth;
    private float Length => repairGarage ? 20f : RechargePadLength;
    [SerializeField] private GameObject vehiclePrefab;
    [SerializeField] private bool repairGarage;
    [SerializeField] private bool starport;
    [SerializeField] private bool restoreSavedVehicles = true;
    [SerializeField] private bool offersDeliveryMissions = true;
    private Collider ground;
    private Mesh tileMesh;
    private Material tileMaterial;
    private Material terminalLightMaterial;
    private Material missionLightMaterial;
    private Material terminalScreenMaterial;
    private Material missionScreenMaterial;
    private TerminalCombatTarget terminalCombatTarget;
    private TerminalCombatTarget missionCombatTarget;
    private StarportEnvironment starportEnvironment;
    private readonly NetworkList<ulong> landingClearances = new NetworkList<ulong>();
    private readonly NetworkList<ulong> clearancePlayers = new NetworkList<ulong>();
    private Vehicle[] clearanceShips;
    private double[] clearanceDeadlines;
    private bool[] clearanceLanded;
    private readonly LandingPenaltyTracker landingPenalties = new LandingPenaltyTracker();
    private Func<Vehicle, int> findUnauthorizedPad;

    public Vector3 TerminalPosition => transform.TransformPoint(0f, 0f, starport ? -52f : -Length * 0.5f - 2f);
    public Vector3 MissionTerminalPosition => transform.TransformPoint(4f, 0f, -Length * 0.5f - 2f);
    public bool IsRepairGarage => repairGarage;
    public bool IsStarport => starport;
    internal bool OverlapsPad(Vector3 center, Quaternion rotation, Vector2 halfSize)
    {
        if (starport) return StarportEnvironment.OverlapsLandingPads(transform, center, rotation, halfSize);
        Rect pad = new Rect(-Width * 0.5f, -Length * 0.5f, Width, Length);
        return HousingStructure.OverlapsFootprint(transform, pad, center, rotation, halfSize);
    }
    public bool CanInteract(Vector3 position) =>
        !repairGarage && isActiveAndEnabled && terminalCombatTarget != null && terminalCombatTarget.IsAvailable
        && PlayerInteraction.IsWithinItemInteractionRange(position, TerminalPosition);
    public bool CanInteractWithMissionTerminal(Vector3 position) =>
        !repairGarage && !starport && offersDeliveryMissions && isActiveAndEnabled
        && missionCombatTarget != null && missionCombatTarget.IsAvailable
        && PlayerInteraction.IsWithinItemInteractionRange(position, MissionTerminalPosition);
    internal bool CanInteractWithPadTerminal(int index, Vector3 position) =>
        starport && isActiveAndEnabled && starportEnvironment != null
        && starportEnvironment.CanInteractWithPadTerminal(index, position);

    internal string PadAssetId(int index) => starportEnvironment != null
        ? starportEnvironment.GetPadAssetId(index) : null;

    private void Start()
    {
        findUnauthorizedPad = FindUnauthorizedPad;
        UnevenGround terrain = FindAnyObjectByType<UnevenGround>();
        ground = terrain != null ? terrain.GetComponent<Collider>() : null;
        if (ground == null)
        {
            Debug.LogError("Garage cannot find terrain.", this);
            return;
        }

        if (starport)
        {
            starportEnvironment = gameObject.AddComponent<StarportEnvironment>();
            starportEnvironment.Initialize(ground);
        }
        else if (!CreateTile()) return;

        if (repairGarage) return;

        CreateTerminal();
    }

    private bool CreateTile()
    {
        GameObject tile = new GameObject(repairGarage ? "Green repair garage tile" : "Blue garage tile");
        tile.layer = 2;
        tile.transform.SetParent(transform, false);
        MeshFilter filter = tile.AddComponent<MeshFilter>();
        MeshRenderer renderer = tile.AddComponent<MeshRenderer>();
        int columns = 100;
        int rows = 40;
        Vector3[] vertices = new Vector3[(columns + 1) * (rows + 1)];
        int[] triangles = new int[columns * rows * 6];
        for (int z = 0; z <= rows; z++)
        for (int x = 0; x <= columns; x++)
        {
            Vector3 point = transform.TransformPoint(-Width / 2f + Width * x / columns, 0f,
                -Length / 2f + Length * z / rows);
            if (!TryGroundHeight(point, out float height))
            {
                Debug.LogError("Garage tile extends beyond the terrain.", this);
                Destroy(tile);
                return false;
            }
            point.y = height + 0.08f;
            vertices[z * (columns + 1) + x] = transform.InverseTransformPoint(point);
        }
        int index = 0;
        for (int z = 0; z < rows; z++)
        for (int x = 0; x < columns; x++)
        {
            int a = z * (columns + 1) + x;
            int b = a + columns + 1;
            triangles[index++] = a; triangles[index++] = b; triangles[index++] = a + 1;
            triangles[index++] = a + 1; triangles[index++] = b; triangles[index++] = b + 1;
        }
        tileMesh = new Mesh { name = "Garage tile" };
        tileMesh.vertices = vertices;
        tileMesh.triangles = triangles;
        tileMesh.RecalculateNormals();
        filter.sharedMesh = tileMesh;
        Color tileColor = repairGarage ? new Color(0.04f, 0.45f, 0.06f) : new Color(0.03f, 0.12f, 0.45f);
        tileMaterial = RuntimeGlowMaterial.Create(tileColor, Color.black);
        if (tileMaterial == null)
        {
            Destroy(tile);
            return false;
        }
        renderer.sharedMaterial = tileMaterial;

        return true;
    }

    private void CreateTerminal()
    {
        GameObject body = GameObject.CreatePrimitive(PrimitiveType.Cube);
        body.name = starport ? "Starport Terminal" : "Vehicle spawn terminal";
        body.transform.SetParent(transform, false);
        if (starport) body.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
        Vector3 terminalPosition = TerminalPosition;
        if (TryGroundHeight(terminalPosition, out float terminalHeight))
            terminalPosition.y = terminalHeight;
        body.transform.position = terminalPosition + Vector3.up;
        body.transform.localScale = new Vector3(1.2f, 2f, 0.8f);
        TerminalScreen.ApplyBodyMaterial(body.GetComponent<Renderer>());
        terminalScreenMaterial = TerminalScreen.Create(body.transform);
        terminalLightMaterial = TerminalLightCube.Create(transform, body.transform.position,
            starport ? "Starport terminal light cube" : "Vehicle terminal light cube", out GameObject light, true);
        GameObject label = new GameObject("Garage terminal nameplate");
        label.transform.SetParent(body.transform, false);
        TerminalLightCube.PositionNameplate(label.transform, body.transform.position);
        label.transform.localScale = new Vector3(0.07f, 0.04f, 0.1f);
        TextMeshPro text = label.AddComponent<TextMeshPro>();
        text.font = TMP_Settings.defaultFontAsset;
        text.fontSize = 32;
        text.alignment = TextAlignmentOptions.Center;
        text.rectTransform.sizeDelta = new Vector2(20, 3);
        text.text = starport ? "Starport Terminal" : "Vehicle Garage Terminal";
        label.AddComponent<UnifiedNameplate>();
        label.AddComponent<LookAtCamera>();
        terminalCombatTarget = TerminalCombatTarget.Create(body,
            starport ? "Starport Terminal" : "Vehicle Garage Terminal", light);

        if (starport || !offersDeliveryMissions) return;

        GameObject mission = GameObject.CreatePrimitive(PrimitiveType.Cube);
        mission.name = "Delivery Mission Terminal";
        mission.transform.SetParent(transform, false);
        Vector3 missionPosition = MissionTerminalPosition;
        if (TryGroundHeight(missionPosition, out float missionHeight))
            missionPosition.y = missionHeight;
        mission.transform.position = missionPosition + Vector3.up;
        mission.transform.localScale = new Vector3(1.2f, 2f, 0.8f);
        TerminalScreen.ApplyBodyMaterial(mission.GetComponent<Renderer>());
        missionScreenMaterial = TerminalScreen.Create(mission.transform);
        missionLightMaterial = TerminalLightCube.Create(transform, mission.transform.position,
            "Mission terminal light cube", out GameObject missionLight, true);
        mission.AddComponent<MissionTerminalMarker>().Garage = this;
        GameObject missionLabel = new GameObject("Mission terminal nameplate");
        missionLabel.transform.SetParent(mission.transform, false);
        TerminalLightCube.PositionNameplate(missionLabel.transform, mission.transform.position);
        missionLabel.transform.localScale = new Vector3(0.07f, 0.04f, 0.1f);
        TextMeshPro missionText = missionLabel.AddComponent<TextMeshPro>();
        missionText.font = TMP_Settings.defaultFontAsset;
        missionText.fontSize = 32;
        missionText.alignment = TextAlignmentOptions.Center;
        missionText.rectTransform.sizeDelta = new Vector2(20, 3);
        missionText.text = "Delivery Missions";
        missionLabel.AddComponent<UnifiedNameplate>();
        missionLabel.AddComponent<LookAtCamera>();
        missionCombatTarget = TerminalCombatTarget.Create(mission, "Delivery Missions", missionLight);
    }

    public override void OnNetworkSpawn()
    {
        if (!IsServer || repairGarage) return;
        if (starport)
        {
            int count = StarshipAssets.Length * StarportEnvironment.PadsPerShip;
            clearanceShips = new Vehicle[count];
            clearanceDeadlines = new double[count];
            clearanceLanded = new bool[count];
            landingClearances.Clear();
            clearancePlayers.Clear();
            for (int i = 0; i < count; i++)
            {
                landingClearances.Add(Vehicle.NoRider);
                clearancePlayers.Add(Vehicle.NoRider);
            }
            return;
        }
        if (!restoreSavedVehicles) return;
        try
        {
            foreach (HostInventoryStore.SavedVehicle state in HostInventoryStore.LoadSpawnedVehicles())
                Spawn(state.vehicleId, state.assetId, new Vector3(state.x, state.y, state.z));
        }
        catch (IOException e) { Debug.LogError($"Could not load garage vehicles: {e.Message}", this); }
        catch (UnauthorizedAccessException e) { Debug.LogError($"Could not load garage vehicles: {e.Message}", this); }
        catch (InvalidDataException e) { Debug.LogError($"Could not load garage vehicles: {e.Message}", this); }
        catch (ArgumentException e) { Debug.LogError($"Could not load garage vehicles: {e.Message}", this); }
    }

    public override void OnNetworkDespawn()
    {
        landingPenalties.Clear();
    }

    internal bool IsPadReserved(int index)
    {
        return index >= 0 && index < landingClearances.Count && landingClearances[index] != Vehicle.NoRider;
    }

    internal bool HasLandingClearance(int index, ulong shipId)
    {
        return IsPadReserved(index) && landingClearances[index] == shipId;
    }

    internal bool HasShipLandingClearance(ulong shipId, ulong playerId)
    {
        if (shipId == Vehicle.NoRider || playerId == Vehicle.NoRider) return false;
        for (int i = 0; i < landingClearances.Count; i++)
            if (landingClearances[i] == shipId && i < clearancePlayers.Count
                && clearancePlayers[i] == playerId) return true;
        return false;
    }

    internal void ForgetLandingClearancePlayer(ulong playerId)
    {
        if (playerId == Vehicle.NoRider) return;
        for (int i = 0; i < clearancePlayers.Count; i++)
            if (clearancePlayers[i] == playerId) clearancePlayers[i] = Vehicle.NoRider;
    }

    internal bool TryRequestLandingClearance(Vehicle ship, NetworkObject player, bool different, out string message)
    {
        message = "Starport landing clearance is unavailable.";
        if (!IsServer || !IsSpawned || !starport || ship == null || !ship.IsSpawned || !ship.IsReady
            || !ship.IsStarship || player == null || !player.IsSpawned || clearanceShips == null)
            return false;
        if (starportEnvironment == null || !starportEnvironment.IsReady)
        {
            Debug.LogError("Cannot grant landing clearance: starport landing pads are not ready.", this);
            message = "Starport landing pads are unavailable. Check the host log.";
            return false;
        }
        return TryAssignLandingClearance(ship, player, different, NetworkManager.ServerTime.Time, out message);
    }

    private bool TryAssignLandingClearance(Vehicle ship, NetworkObject player, bool different, double now, out string message)
    {
        int previous = -1;
        for (int i = 0; i < clearanceShips.Length; i++)
        {
            if (clearanceShips[i] != ship) continue;
            previous = i;
            break;
        }
        if (previous >= 0 && !different)
        {
            clearancePlayers[previous] = player.NetworkObjectId;
            message = $"Already cleared for {ship.AssetId} {starportEnvironment.GetPadName(previous)}.";
            return true;
        }
        if (different && (previous < 0 || clearancePlayers[previous] != player.NetworkObjectId))
        {
            message = "Request a landing pad before requesting a different one.";
            return false;
        }
        if (!starportEnvironment.TryFindClearancePad(ship, player.transform, out int index, out message))
        {
            if (previous >= 0) message += " Current clearance remains.";
            return false;
        }

        clearanceShips[index] = ship;
        clearancePlayers[index] = player.NetworkObjectId;
        clearanceDeadlines[index] = now + LandingClearanceTimeout;
        clearanceLanded[index] = false;
        landingClearances[index] = ship.NetworkObjectId;
        if (previous >= 0) ClearLandingClearance(previous);
        message = $"Cleared: {ship.AssetId} {starportEnvironment.GetPadName(index)}. Land within 2 minutes.";
        return true;
    }

    private void ClearLandingClearance(int index)
    {
        clearanceShips[index] = null;
        clearancePlayers[index] = Vehicle.NoRider;
        clearanceDeadlines[index] = 0;
        clearanceLanded[index] = false;
        landingClearances[index] = Vehicle.NoRider;
    }

    internal bool TryStoreShip(int index, string playerId, out string message)
    {
        message = "No landed starship is on this pad.";
        if (!IsServer || !IsSpawned || !starport || clearanceShips == null
            || starportEnvironment == null || !starportEnvironment.IsReady
            || string.IsNullOrWhiteSpace(playerId) || PadAssetId(index) == null)
        {
            message = "Ship storage is unavailable. Check the host log.";
            Debug.LogError("Invalid ship storage request or unavailable starport.", this);
            return false;
        }
        Vehicle selected = null;
        foreach (NetworkObject obj in NetworkManager.SpawnManager.SpawnedObjectsList)
        {
            Vehicle ship = obj.GetComponent<Vehicle>();
            if (ship == null || !ship.IsSpawned || !ship.IsReady || !ship.IsStarship
                || !starportEnvironment.IsShipOverPad(index, ship.transform.position) || !ship.IsLanded()) continue;
            if (selected != null)
            {
                message = "Only one landed starship may be on the pad when storing.";
                return false;
            }
            selected = ship;
        }
        if (selected == null) return false;
        if (selected.IsOccupied)
        {
            message = "Exit the starship before storing it.";
            return false;
        }
        if (!string.IsNullOrEmpty(selected.OwnerPlayerId) && selected.OwnerPlayerId != playerId)
        {
            message = "You do not own that starship.";
            return false;
        }
        if (!selected.AreStoragePowerAndLightsOff)
        {
            message = "Turn off the starship and all its lights before storing it.";
            return false;
        }
        if (!VehicleAssetLoader.TryGetVehicleAsset(selected.AssetId, out VehicleAssetData.VehicleDefinition asset)
            || asset.dimensions == null)
        {
            Debug.LogError($"Cannot store starship '{selected.AssetId}': invalid asset.", this);
            message = "Starship definition unavailable. Check the host log.";
            return false;
        }
        if (!starportEnvironment.ContainsVehicleOnPad(index, selected.transform, asset.dimensions.ToVector3Int()))
        {
            message = "Land the entire starship on this pad before storing it.";
            return false;
        }
        ulong shipId = selected.NetworkObjectId;
        if (!selected.TryStoreStarship(playerId))
        {
            message = "Starship could not be stored. Check the host log.";
            return false;
        }
        for (int i = 0; i < landingClearances.Count; i++)
            if (landingClearances[i] == shipId) ClearLandingClearance(i);
        message = "Starship stored.";
        return true;
    }

    internal bool TryRecallShip(int index, string playerId, string shipId, NetworkObject player, out string message)
    {
        message = "Starship recall is unavailable. Check the host log.";
        if (!IsServer || !IsSpawned || !starport || clearanceShips == null || player == null
            || !player.IsSpawned || starportEnvironment == null || !starportEnvironment.IsReady
            || string.IsNullOrWhiteSpace(playerId) || PadAssetId(index) == null)
        {
            Debug.LogError("Invalid starship recall request or unavailable starport.", this);
            return false;
        }
        try
        {
            HostInventoryStore.SavedVehicle state = HostInventoryStore.LoadVehicle(shipId);
            if (state == null || !state.stored || state.destroyed || state.ownerPlayerId != playerId)
            {
                message = "That stored starship is unavailable.";
                return false;
            }
            if (state.assetId != PadAssetId(index))
            {
                message = "This pad does not match that starship.";
                return false;
            }
            if (vehiclePrefab == null
                || !VehicleAssetLoader.TryGetVehicleAsset(state.assetId, out VehicleAssetData.VehicleDefinition asset)
                || !asset.isStarship || asset.dimensions == null)
            {
                Debug.LogError($"Cannot recall starship '{state.assetId}': prefab or asset missing.", this);
                return false;
            }
            if (!starportEnvironment.TryFindRecallPosition(index, state.assetId, asset.dimensions.ToVector3Int(),
                out Vector3 position, out message)) return false;
            float oldX = state.x, oldY = state.y, oldZ = state.z, oldYaw = state.yaw;
            state.stored = false;
            state.x = position.x;
            state.y = position.y;
            state.z = position.z;
            state.yaw = transform.eulerAngles.y;
            HostInventoryStore.SaveVehicle(state);
            Vehicle ship = Spawn(state.vehicleId, state.assetId, position);
            if (ship == null)
            {
                state.stored = true;
                state.x = oldX; state.y = oldY; state.z = oldZ; state.yaw = oldYaw;
                if (!TryRestoreStoredShip(state))
                {
                    message = "Recall failed and stored state could not be restored. Check the host log.";
                    return false;
                }
                message = "Starship could not be recalled. Check the host log.";
                return false;
            }
            AssignLandedClearance(index, ship, player.NetworkObjectId);
            message = $"Starship recalled and cleared for {starportEnvironment.GetPadName(index)}.";
            return true;
        }
        catch (IOException e) { Debug.LogError($"Could not recall starship: {e.Message}", this); }
        catch (UnauthorizedAccessException e) { Debug.LogError($"Could not recall starship: {e.Message}", this); }
        catch (InvalidDataException e) { Debug.LogError($"Could not recall starship: {e.Message}", this); }
        catch (ArgumentException e) { Debug.LogError($"Could not recall starship: {e.Message}", this); }
        return false;
    }

    private bool TryRestoreStoredShip(HostInventoryStore.SavedVehicle state)
    {
        try
        {
            HostInventoryStore.SaveVehicle(state);
            return true;
        }
        catch (IOException e) { Debug.LogError($"Could not restore stored starship after failed recall: {e.Message}", this); }
        catch (UnauthorizedAccessException e) { Debug.LogError($"Could not restore stored starship after failed recall: {e.Message}", this); }
        catch (InvalidDataException e) { Debug.LogError($"Could not restore stored starship after failed recall: {e.Message}", this); }
        catch (ArgumentException e) { Debug.LogError($"Could not restore stored starship after failed recall: {e.Message}", this); }
        return false;
    }

    private void AssignLandedClearance(int index, Vehicle ship, ulong playerId)
    {
        clearanceShips[index] = ship;
        clearancePlayers[index] = playerId;
        clearanceDeadlines[index] = 0;
        clearanceLanded[index] = true;
        landingClearances[index] = ship.NetworkObjectId;
    }

    private void Update()
    {
        if (!IsServer || !IsSpawned || !starport || clearanceShips == null
            || starportEnvironment == null || !starportEnvironment.IsReady) return;
        double now = NetworkManager.ServerTime.Time;
        for (int i = 0; i < clearanceShips.Length; i++)
        {
            if (!IsPadReserved(i)) continue;
            Vehicle ship = clearanceShips[i];
            bool available = ship != null && ship.IsSpawned && ship.IsReady;
            bool overPad = available && starportEnvironment.IsShipOverPad(i, ship.transform.position);
            bool landed = overPad && !clearanceLanded[i] && ship.IsLanded();
            bool previouslyLanded = clearanceLanded[i];
            if (!ShouldReleaseClearance(available, overPad, landed, now, clearanceDeadlines[i],
                ref clearanceLanded[i])) continue;
            if (NetworkManager.SpawnManager.SpawnedObjects.TryGetValue(
                clearancePlayers[i], out NetworkObject player)
                && player.TryGetComponent(out VehicleInteraction interaction))
                interaction.SendLandingClearanceResponse(!available
                    ? "Starport clearance cancelled: the ship is unavailable."
                    : previouslyLanded ? "Starport landing clearance completed."
                    : "Starport clearance expired before landing.");
            ClearLandingClearance(i);
        }
        landingPenalties.Update(NetworkManager, now, findUnauthorizedPad);
    }

    private int FindUnauthorizedPad(Vehicle ship)
    {
        int pad = starportEnvironment.FindPadUnderShip(ship.transform.position);
        return pad >= 0 && !HasLandingClearance(pad, ship.NetworkObjectId) ? pad : -1;
    }

    internal static bool ShouldReleaseClearance(bool available, bool overPad, bool landed,
        double now, double deadline, ref bool hasLanded)
    {
        if (!available) return true;
        if (hasLanded) return !overPad;
        if (overPad && landed)
        {
            hasLanded = true;
            return false;
        }
        return now >= deadline;
    }

    public bool TrySpawn(int index, string playerId, ulong playerNetworkId, out string message)
    {
        message = "Could not spawn vehicle. Check the host log.";
        string[] assets = starport ? StarshipAssets : VehicleAssets;
        if (!IsServer || repairGarage || index < 0 || index >= assets.Length)
        {
            Debug.LogError("Invalid garage spawn request.", this);
            return false;
        }
        if (starport && (string.IsNullOrWhiteSpace(playerId) || clearanceShips == null))
        {
            Debug.LogError("Cannot spawn a starship without a player ID and initialized landing clearances.", this);
            return false;
        }
        if (vehiclePrefab == null)
        {
            Debug.LogError("Garage vehicle prefab is not assigned.", this);
            return false;
        }
        string assetId = assets[index];
        if (!VehicleAssetLoader.TryGetVehicleAsset(assetId, out VehicleAssetData.VehicleDefinition asset)
            || asset.dimensions == null)
        {
            Debug.LogError($"Garage vehicle asset '{assetId}' is unavailable or invalid.", this);
            return false;
        }
        Vector3 size = asset.dimensions.ToVector3Int();
        Vector3 position;
        int padIndex = -1;
        if (starport)
        {
            if (starportEnvironment == null || !starportEnvironment.IsReady)
            {
                Debug.LogError("Starport landing pads are not ready.", this);
                message = "Starport landing pads are unavailable. Check the host log.";
                return false;
            }
            if (!starportEnvironment.TryFindSpawnPosition(assetId, asset.dimensions.ToVector3Int(),
                out padIndex, out position, out message))
                return false;
        }
        else
        {
            position = transform.position;
            if (!TryGroundHeight(position, out float height))
            {
                Debug.LogError("Garage cannot find ground at its spawn position.", this);
                return false;
            }
            position.y = height;
            Collider[] obstacles = Physics.OverlapBox(position + Vector3.up * (size.y * 0.5f),
                size * 0.5f, transform.rotation, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            foreach (Collider obstacle in obstacles)
                if (obstacle != ground)
                {
                    message = "Garage spawn area is occupied.";
                    return false;
                }
        }
        Vehicle vehicle = Spawn("garage-" + Guid.NewGuid().ToString("N"), assetId, position);
        if (vehicle == null) return false;
        HostInventoryStore.SavedVehicle state = vehicle.CreateSave();
        if (starport) state.ownerPlayerId = playerId;
        try
        {
            HostInventoryStore.SaveVehicle(state);
        }
        catch (IOException e) { Debug.LogError($"Could not save spawned vehicle: {e.Message}", this); vehicle.NetworkObject.Despawn(); return false; }
        catch (UnauthorizedAccessException e) { Debug.LogError($"Could not save spawned vehicle: {e.Message}", this); vehicle.NetworkObject.Despawn(); return false; }
        catch (InvalidDataException e) { Debug.LogError($"Could not save spawned vehicle: {e.Message}", this); vehicle.NetworkObject.Despawn(); return false; }
        catch (ArgumentException e) { Debug.LogError($"Could not save spawned vehicle: {e.Message}", this); vehicle.NetworkObject.Despawn(); return false; }
        if (starport)
        {
            vehicle.SetStoredShipOwner(playerId);
            AssignLandedClearance(padIndex, vehicle, playerNetworkId);
        }
        message = starport ? $"{asset.name} spawned on {message}." : $"{asset.name} spawned.";
        return true;
    }

    private Vehicle Spawn(string id, string assetId, Vector3 position)
    {
        if (vehiclePrefab == null || !VehicleAssetLoader.TryGetVehicleAsset(assetId, out _))
        {
            Debug.LogError($"Garage cannot spawn vehicle '{assetId}': prefab or asset missing.", this);
            return null;
        }
        GameObject instance = Instantiate(vehiclePrefab, position, starport ? transform.rotation : Quaternion.identity);
        Vehicle vehicle = instance.GetComponent<Vehicle>();
        if (vehicle == null)
        {
            Debug.LogError("Garage vehicle prefab has no Vehicle component.", this);
            Destroy(instance);
            return null;
        }
        vehicle.ConfigureSpawn(id, assetId);
        vehicle.NetworkObject.Spawn();
        if (vehicle.IsReady) return vehicle;
        Debug.LogError($"Garage vehicle '{id}' failed to initialize.", this);
        vehicle.NetworkObject.Despawn();
        return null;
    }

    public bool ContainsVehicle(Transform vehicle, Vector3Int dimensions)
    {
        if (ground == null) return false;
        if (starport)
        {
            if (starportEnvironment == null || !starportEnvironment.IsReady)
            {
                Debug.LogError("Cannot check starport charging: landing pads are not ready.", this);
                return false;
            }
            return starportEnvironment.ContainsVehicle(vehicle, dimensions);
        }
        for (int x = -1; x <= 1; x += 2)
        for (int z = -1; z <= 1; z += 2)
        {
            Vector3 corner = vehicle.TransformPoint(x * dimensions.x * 0.5f, 0f, z * dimensions.z * 0.5f);
            Vector3 local = transform.InverseTransformPoint(corner);
            if (Mathf.Abs(local.x) > Width * 0.5f || Mathf.Abs(local.z) > Length * 0.5f)
                return false;
        }

        return TryGroundHeight(vehicle.position, out float height)
            && Mathf.Abs(vehicle.position.y - height) <= 2f;
    }

    internal bool ContainsAuthorizedStarship(Vehicle ship, Vector3Int dimensions)
    {
        return starport && ContainsVehicle(ship.transform, dimensions)
            && HasLandingClearance(starportEnvironment.FindPadUnderShip(ship.transform.position), ship.NetworkObjectId);
    }

    public bool IsNearLandingPad(Vector3 position, float margin)
    {
        if (starportEnvironment == null || !starportEnvironment.IsReady)
        {
            Debug.LogError("Cannot check starport proximity: landing pads are not ready.", this);
            return false;
        }
        return starportEnvironment.IsNearPad(position, margin);
    }

    private bool TryGroundHeight(Vector3 position, out float height)
    {
        if (ground != null && ground.Raycast(new Ray(position + Vector3.up * 100f, Vector3.down), out RaycastHit hit, 200f))
        {
            height = hit.point.y;
            return true;
        }
        height = 0f;
        return false;
    }

    public override void OnDestroy()
    {
        landingClearances.Dispose();
        clearancePlayers.Dispose();
        if (tileMesh != null) Destroy(tileMesh);
        if (tileMaterial != null) Destroy(tileMaterial);
        if (terminalLightMaterial != null) Destroy(terminalLightMaterial);
        if (missionLightMaterial != null) Destroy(missionLightMaterial);
        if (terminalScreenMaterial != null) Destroy(terminalScreenMaterial);
        if (missionScreenMaterial != null) Destroy(missionScreenMaterial);
        base.OnDestroy();
    }
}

public sealed class MissionTerminalMarker : MonoBehaviour
{
    public GarageTerminal Garage { get; set; }
}

public sealed class PadTerminalMarker : MonoBehaviour
{
    public GarageTerminal Garage { get; set; }
    public int PadIndex { get; set; }
}

internal sealed class LandingPenaltyTracker
{
    private const double LandingPenaltyInterval = 5.0;
    private const int LandingFine = 100;
    private const float OfflineLandingDamageFraction = 0.05f;

    private enum LandingPenalty { None, Fine, Damage }

    private sealed class UnauthorizedStay
    {
        public Vehicle Ship;
        public string PlayerId;
        public int PadIndex;
        public double NextPenalty;
        public double NextAttempt;
    }

    private readonly Dictionary<ulong, UnauthorizedStay> unauthorizedStays = new Dictionary<ulong, UnauthorizedStay>();
    private readonly Dictionary<string, PlayerInventory> onlinePlayers = new Dictionary<string, PlayerInventory>();
    private readonly List<Vehicle> penaltyShips = new List<Vehicle>();
    private readonly HashSet<ulong> activeUnauthorizedShips = new HashSet<ulong>();
    private readonly List<ulong> expiredUnauthorizedShips = new List<ulong>();

    internal void Clear()
    {
        unauthorizedStays.Clear();
        onlinePlayers.Clear();
        penaltyShips.Clear();
        activeUnauthorizedShips.Clear();
        expiredUnauthorizedShips.Clear();
    }

    internal void Update(NetworkManager manager, double now, Func<Vehicle, int> findUnauthorizedPad)
    {
        onlinePlayers.Clear();
        penaltyShips.Clear();
        activeUnauthorizedShips.Clear();
        foreach (NetworkObject networkObject in manager.SpawnManager.SpawnedObjectsList)
        {
            if (networkObject.TryGetComponent(out PlayerInventory player)
                && !string.IsNullOrWhiteSpace(player.AuthenticatedPlayerId))
                onlinePlayers[player.AuthenticatedPlayerId] = player;
            if (networkObject.TryGetComponent(out Vehicle ship) && ShouldTrackVehicleForPadFine(ship))
                penaltyShips.Add(ship);
        }

        foreach (Vehicle ship in penaltyShips)
        {
            if (!ship.IsSpawned) continue;
            int pad = findUnauthorizedPad(ship);
            string playerId = ship.LastPilotPlayerId;
            if (pad < 0 || string.IsNullOrWhiteSpace(playerId)) continue;

            ulong shipId = ship.NetworkObjectId;
            activeUnauthorizedShips.Add(shipId);
            onlinePlayers.TryGetValue(playerId, out PlayerInventory player);
            unauthorizedStays.TryGetValue(shipId, out UnauthorizedStay previous);
            UnauthorizedStay stay = GetUnauthorizedStay(previous, ship, pad, playerId, now);
            if (stay != previous)
            {
                unauthorizedStays[shipId] = stay;
                if (player != null && player.IsReady) player.WarnUnauthorizedLanding();
            }
            if (player == null && !ship.IsStarship) continue;
            LandingPenalty penalty = GetLandingPenalty(now, stay.NextPenalty, stay.NextAttempt,
                player != null, player != null && player.IsReady);
            if (penalty == LandingPenalty.None) continue;

            bool applied = penalty == LandingPenalty.Fine
                ? player.TryChargeLandingFine(LandingFine)
                : ship.ApplyDamage(ship.MaximumChassisIntegrity * OfflineLandingDamageFraction);
            RecordLandingPenalty(stay, now, applied);
        }

        expiredUnauthorizedShips.Clear();
        foreach (ulong shipId in unauthorizedStays.Keys)
            if (!activeUnauthorizedShips.Contains(shipId)) expiredUnauthorizedShips.Add(shipId);
        foreach (ulong shipId in expiredUnauthorizedShips) unauthorizedStays.Remove(shipId);
    }

    internal static bool ShouldTrackVehicleForPadFine(Vehicle vehicle)
    {
        return vehicle != null && vehicle.IsReady && (vehicle.IsStarship || vehicle.IsOccupied);
    }

    private static UnauthorizedStay GetUnauthorizedStay(
        UnauthorizedStay previous, Vehicle ship, int pad, string playerId, double now)
    {
        if (previous != null && previous.Ship == ship
            && previous.PadIndex == pad && previous.PlayerId == playerId) return previous;
        return new UnauthorizedStay
        {
            Ship = ship, PlayerId = playerId, PadIndex = pad, NextPenalty = now + LandingPenaltyInterval
        };
    }

    private static LandingPenalty GetLandingPenalty(
        double now, double nextPenalty, double nextAttempt, bool online, bool ready)
    {
        if (now < nextPenalty || now < nextAttempt || (online && !ready)) return LandingPenalty.None;
        return online ? LandingPenalty.Fine : LandingPenalty.Damage;
    }

    private static void RecordLandingPenalty(UnauthorizedStay stay, double now, bool applied)
    {
        if (applied) stay.NextPenalty += LandingPenaltyInterval;
        else stay.NextAttempt = now + 1.0;
    }
}
