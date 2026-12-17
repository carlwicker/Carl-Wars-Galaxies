using System;
using System.Collections.Generic;
using TMPro;
using Unity.Netcode;
using UnityEngine;

[RequireComponent(typeof(StarportNpcManager))]
public sealed class StarportEnvironment : MonoBehaviour
{
    internal const int PadsPerShip = 3;
    private const float PadGap = 5f;
    private const float PadSizeIncrease = 5f;
    private const float FirstRowStart = -49f;
    private const float PadSurfaceHeight = 0.25f;

    private sealed class LandingPad
    {
        public string AssetId;
        public int Number;
        public Vector3 Center;
        public float Width;
        public float Length;
        public float SurfaceHeight;
        public GameObject Tile;
        public PadTerminalMarker Terminal;
        public GameObject TerminalLight;
        public Material TerminalLightMaterial;
        public Material TerminalScreenMaterial;
        public Mesh Mesh;
        public Material StrobeMaterial;
        public readonly Light[] Strobes = new Light[4];
        public bool Lit;
        public bool Cleared;
        public bool Landed;
        public bool Unauthorized;
        public Color StrobeColor = Color.white;
    }

    private Collider ground;
    private Material padMaterial;
    private Material npcMaterial;
    private readonly List<LandingPad> pads = new List<LandingPad>();
    private readonly Transform[] npcs = new Transform[StarportNpcManager.NpcCount];
    private readonly bool[] missingNpcGround = new bool[StarportNpcManager.NpcCount];
    private GarageTerminal terminal;

    public bool IsReady { get; private set; }

    public void Initialize(Collider terrain)
    {
        ground = terrain;
        if (ground == null)
        {
            Debug.LogError("Starport environment requires terrain.", this);
            enabled = false;
            return;
        }

        padMaterial = RuntimeGlowMaterial.Create(new Color(0.35f, 0.2f, 0.025f), Color.black);
        npcMaterial = RuntimeGlowMaterial.Create(new Color(0.25f, 0.4f, 0.55f), Color.black);
        if (padMaterial == null || npcMaterial == null)
        {
            Debug.LogError("Cannot create starport environment materials.", this);
            enabled = false;
            return;
        }

        terminal = GetComponent<GarageTerminal>();
        if (terminal == null || !CreateLandingPads())
        {
            Debug.LogError("Cannot initialize the starport landing pads.", this);
            ClearLandingPads();
            enabled = false;
            return;
        }
        if (!CreateNpcs())
        {
            ClearLandingPads();
            enabled = false;
            return;
        }
        IsReady = true;
    }

    private bool CreateLandingPads()
    {
        float previousEnd = 0f;
        for (int row = 0; row < GarageTerminal.StarshipAssets.Length; row++)
        {
            string assetId = GarageTerminal.StarshipAssets[row];
            if (!TryGetRowDimensions(assetId, out float width, out float length))
            {
                Debug.LogError($"Cannot create landing pads for invalid starship '{assetId}'.", this);
                return false;
            }

            float centerZ = row == 0 ? FirstRowStart + length * 0.5f : previousEnd + PadGap + length * 0.5f;
            previousEnd = centerZ + length * 0.5f;
            for (int column = 0; column < PadsPerShip; column++)
            {
                LandingPad pad = new LandingPad
                {
                    AssetId = assetId,
                    Number = column + 1,
                    Center = new Vector3((column - 1) * (width + PadGap), 0f, centerZ),
                    Width = width,
                    Length = length
                };
                pads.Add(pad);
                if (!CreateLandingPad(pad, column + 1) || !CreatePadTerminal(pad, pads.Count - 1)) return false;
            }
        }
        return true;
    }

    private static bool TryGetRowDimensions(string assetId, out float width, out float length)
    {
        width = length = 0f;
        if (!VehicleAssetLoader.TryGetVehicleAsset(assetId, out VehicleAssetData.VehicleDefinition asset)
            || !asset.isStarship || asset.dimensions == null
            || asset.dimensions.width <= 0 || asset.dimensions.height <= 0 || asset.dimensions.length <= 0)
            return false;
        width = asset.dimensions.width + PadSizeIncrease;
        length = asset.dimensions.length + PadSizeIncrease;
        return true;
    }

    internal static bool OverlapsLandingPads(Transform starport, Vector3 center, Quaternion rotation, Vector2 halfSize)
    {
        float previousEnd = 0f;
        for (int row = 0; row < GarageTerminal.StarshipAssets.Length; row++)
        {
            string assetId = GarageTerminal.StarshipAssets[row];
            if (!TryGetRowDimensions(assetId, out float width, out float length))
            {
                Debug.LogError($"Cannot check landing pads for invalid starship '{assetId}'.");
                return true;
            }
            float centerZ = row == 0 ? FirstRowStart + length * 0.5f : previousEnd + PadGap + length * 0.5f;
            previousEnd = centerZ + length * 0.5f;
            for (int column = 0; column < PadsPerShip; column++)
            {
                Rect pad = new Rect((column - 1) * (width + PadGap) - width * 0.5f,
                    centerZ - length * 0.5f, width, length);
                if (HousingStructure.OverlapsFootprint(starport, pad, center, rotation, halfSize))
                    return true;
            }
        }
        return false;
    }

    private bool CreatePadTerminal(LandingPad pad, int index)
    {
        Vector3 local = pad.Center + new Vector3(pad.Width * 0.5f + 1.5f, 0f, 0f);
        if (!TryGroundPosition(transform.TransformPoint(local), out Vector3 grounded))
        {
            Debug.LogError($"Cannot place terminal for {pad.AssetId} pad {pad.Number}.", this);
            return false;
        }
        GameObject body = GameObject.CreatePrimitive(PrimitiveType.Cube);
        body.name = $"{pad.AssetId} Pad {pad.Number} Ship Terminal";
        body.transform.SetParent(transform, false);
        body.transform.position = grounded + Vector3.up;
        body.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
        body.transform.localScale = new Vector3(1.2f, 2f, 0.8f);
        TerminalScreen.ApplyBodyMaterial(body.GetComponent<Renderer>());
        pad.Terminal = body.AddComponent<PadTerminalMarker>();
        pad.Terminal.Garage = terminal;
        pad.Terminal.PadIndex = index;
        pad.TerminalScreenMaterial = TerminalScreen.Create(body.transform);
        if (pad.TerminalScreenMaterial == null) return false;
        pad.TerminalLightMaterial = TerminalLightCube.Create(transform, body.transform.position,
            $"{pad.AssetId} Pad {pad.Number} terminal light cube", out pad.TerminalLight, true);
        if (pad.TerminalLightMaterial == null) return false;
        GameObject label = new GameObject("Pad terminal nameplate");
        label.transform.SetParent(body.transform, false);
        TerminalLightCube.PositionNameplate(label.transform, body.transform.position);
        label.transform.localScale = new Vector3(0.07f, 0.04f, 0.1f);
        TextMeshPro text = label.AddComponent<TextMeshPro>();
        text.font = TMP_Settings.defaultFontAsset;
        text.fontSize = 32;
        text.alignment = TextAlignmentOptions.Center;
        text.rectTransform.sizeDelta = new Vector2(20, 3);
        text.text = "Starship Storage Terminal";
        label.AddComponent<UnifiedNameplate>();
        label.AddComponent<LookAtCamera>();
        TerminalCombatTarget.Create(body, "Starship Storage Terminal", pad.TerminalLight);
        return true;
    }

    private bool CreateLandingPad(LandingPad pad, int number)
    {
        if (!TryGroundPosition(transform.TransformPoint(pad.Center), out Vector3 padGrounded))
        {
            Debug.LogError($"Landing pad {pad.AssetId} {number} cannot find terrain at its center.", this);
            return false;
        }

        GameObject tile = GameObject.CreatePrimitive(PrimitiveType.Cube);
        tile.name = $"{pad.AssetId} Landing Pad {number}";
        pad.Tile = tile;
        tile.layer = 2;
        tile.transform.SetParent(transform, false);
        pad.SurfaceHeight = padGrounded.y + PadSurfaceHeight;
        tile.transform.position = padGrounded + Vector3.up * PadSurfaceHeight * 0.5f;
        tile.transform.localScale = new Vector3(pad.Width, PadSurfaceHeight, pad.Length);
        tile.transform.localRotation = Quaternion.identity;
        tile.GetComponent<Renderer>().sharedMaterial = padMaterial;
        pad.Mesh = null;

        pad.StrobeMaterial = ShuttlePort.CreateStrobeMaterial();
        if (pad.StrobeMaterial == null) return false;
        int index = 0;
        float inset = 0.125f;
        for (int x = -1; x <= 1; x += 2)
        for (int z = -1; z <= 1; z += 2)
        {
            Vector3 local = new Vector3(x * (0.5f - inset / pad.Width), 0.5f,
                z * (0.5f - inset / pad.Length));
            Vector3 strobePosition = tile.transform.TransformPoint(local) + tile.transform.up * 0.125f;
            pad.Strobes[index] = ShuttlePort.CreateLandingStrobe(tile.transform,
                strobePosition, pad.StrobeMaterial, index + 1);
            index++;
        }
        return true;
    }

    public bool TryFindSpawnPosition(string assetId, Vector3Int dimensions, out int padIndex,
        out Vector3 position, out string message)
    {
        return TryFindAvailablePad(assetId, dimensions, null, null, -1, out padIndex, out position, out message);
    }

    internal bool TryFindClearancePad(Vehicle ship, Transform rider, out int padIndex, out string message)
    {
        padIndex = -1;
        if (!VehicleAssetLoader.TryGetVehicleAsset(ship.AssetId, out VehicleAssetData.VehicleDefinition asset)
            || asset.dimensions == null)
        {
            Debug.LogError($"Cannot find a landing pad for starship '{ship.AssetId}'.", this);
            message = "Starship definition unavailable. Check the host log.";
            return false;
        }
        return TryFindAvailablePad(ship.AssetId, asset.dimensions.ToVector3Int(),
            ship, rider, -1, out padIndex, out _, out message);
    }

    internal bool TryFindRecallPosition(int index, string assetId, Vector3Int dimensions,
        out Vector3 position, out string message)
    {
        if (index < 0 || index >= pads.Count || pads[index].AssetId != assetId)
        {
            position = Vector3.zero;
            message = "This pad does not match that starship.";
            return false;
        }
        return TryFindAvailablePad(assetId, dimensions, null, null, index, out _, out position, out message);
    }

    private bool TryFindAvailablePad(string assetId, Vector3Int dimensions, Vehicle requestingShip, Transform rider,
        int requestedPad, out int padIndex, out Vector3 position, out string message)
    {
        padIndex = -1;
        position = Vector3.zero;
        message = "All matching landing pads are occupied or blocked (including reservations).";
        if (!IsReady)
        {
            Debug.LogError("Cannot spawn a starship: landing pads are not ready.", this);
            message = "Starport landing pads are unavailable. Check the host log.";
            return false;
        }

        Physics.SyncTransforms();
        bool foundMatchingPad = false;
        for (int i = 0; i < pads.Count; i++)
        {
            LandingPad pad = pads[i];
            if (pad.AssetId != assetId || (requestedPad >= 0 && i != requestedPad)) continue;
            foundMatchingPad = true;
            if ((terminal != null && terminal.IsPadReserved(i)) || HasStarshipOverPad(pad, requestingShip)) continue;
            if (!TryGroundPosition(transform.TransformPoint(pad.Center), out Vector3 grounded))
            {
                Debug.LogError($"Cannot find terrain beneath {assetId} landing pad.", this);
                message = "Cannot find terrain beneath a landing pad. Check the host log.";
                return false;
            }
            Vector3 halfExtents = new Vector3(pad.Width * 0.5f, dimensions.y * 0.5f + 0.5f, pad.Length * 0.5f);
            Collider[] obstacles = Physics.OverlapBox(grounded + Vector3.up * (dimensions.y * 0.5f),
                halfExtents, transform.rotation, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            bool occupied = false;
            foreach (Collider obstacle in obstacles)
            {
                if (obstacle == ground
                    || obstacle.transform.IsChildOf(pad.Tile.transform)
                    || (requestingShip != null && obstacle.transform.IsChildOf(requestingShip.transform))
                    || (rider != null && obstacle.transform.IsChildOf(rider))) continue;
                occupied = true;
                break;
            }
            if (occupied) continue;
            padIndex = i;
            position = grounded + Vector3.up * PadSurfaceHeight;
            message = $"landing pad {pad.Number}";
            return true;
        }
        if (!foundMatchingPad)
        {
            Debug.LogError($"No landing pads are configured for starship '{assetId}'.", this);
            message = "No matching starship landing pads are configured. Check the host log.";
        }
        return false;
    }

    private bool HasStarshipOverPad(LandingPad pad, Vehicle requestingShip)
    {
        NetworkManager manager = NetworkManager.Singleton;
        if (manager == null || !manager.IsListening || manager.SpawnManager == null) return false;
        foreach (NetworkObject networkObject in manager.SpawnManager.SpawnedObjectsList)
        {
            Vehicle vehicle = networkObject.GetComponent<Vehicle>();
            if (vehicle != null && vehicle != requestingShip && vehicle.IsReady && vehicle.IsStarship
                && ContainsPoint(pad, transform.InverseTransformPoint(vehicle.transform.position)))
                return true;
        }
        return false;
    }

    internal bool IsShipOverPad(int padIndex, Vector3 position)
    {
        return padIndex >= 0 && padIndex < pads.Count
            && ContainsPoint(pads[padIndex], transform.InverseTransformPoint(position));
    }

    internal bool CanInteractWithPadTerminal(int index, Vector3 position)
    {
        return IsReady && index >= 0 && index < pads.Count && pads[index].Terminal != null
            && pads[index].Terminal.TryGetComponent(out TerminalCombatTarget combatTarget) && combatTarget.IsAvailable
            && PlayerInteraction.IsWithinItemInteractionRange(position, pads[index].Terminal.transform.position);
    }

    internal string GetPadAssetId(int index)
    {
        return index >= 0 && index < pads.Count ? pads[index].AssetId : null;
    }

    internal bool ContainsVehicleOnPad(int index, Transform vehicle, Vector3Int dimensions)
    {
        if (!IsReady || index < 0 || index >= pads.Count
            || Mathf.Abs(vehicle.position.y - pads[index].SurfaceHeight) > 2f) return false;
        LandingPad pad = pads[index];
        for (int x = -1; x <= 1; x += 2)
        for (int z = -1; z <= 1; z += 2)
            if (!ContainsPoint(pad, transform.InverseTransformPoint(
                vehicle.TransformPoint(x * dimensions.x * 0.5f, 0f, z * dimensions.z * 0.5f))))
                return false;
        return true;
    }

    internal int FindPadUnderShip(Vector3 position)
    {
        Vector3 local = transform.InverseTransformPoint(position);
        for (int i = 0; i < pads.Count; i++)
            if (ContainsPoint(pads[i], local)) return i;
        return -1;
    }

    internal bool TryGetPadSurfaceHeight(Vector3 position, out float height)
    {
        int padIndex = FindPadUnderShip(position);
        if (padIndex >= 0)
        {
            height = pads[padIndex].SurfaceHeight;
            return true;
        }
        height = 0f;
        return false;
    }

    internal string GetPadName(int padIndex)
    {
        return $"pad {pads[padIndex].Number}";
    }

    internal void SetPadClearance(int padIndex, bool cleared)
    {
        pads[padIndex].Cleared = cleared;
    }

    public bool ContainsVehicle(Transform vehicle, Vector3Int dimensions)
    {
        if (!IsReady) return false;
        foreach (LandingPad pad in pads)
        {
            if (Mathf.Abs(vehicle.position.y - pad.SurfaceHeight) > 2f)
                continue;
            bool fits = true;
            for (int x = -1; x <= 1; x += 2)
            for (int z = -1; z <= 1; z += 2)
            {
                Vector3 corner = transform.InverseTransformPoint(
                    vehicle.TransformPoint(x * dimensions.x * 0.5f, 0f, z * dimensions.z * 0.5f));
                if (!ContainsPoint(pad, corner)) fits = false;
            }
            if (fits) return true;
        }
        return false;
    }

    public bool IsNearPad(Vector3 position, float margin)
    {
        Vector3 local = transform.InverseTransformPoint(position);
        foreach (LandingPad pad in pads)
        {
            float dx = Mathf.Max(0f, Mathf.Abs(local.x - pad.Center.x) - pad.Width * 0.5f);
            float dz = Mathf.Max(0f, Mathf.Abs(local.z - pad.Center.z) - pad.Length * 0.5f);
            if (dx * dx + dz * dz < margin * margin) return true;
        }
        return false;
    }

    private static bool ContainsPoint(LandingPad pad, Vector3 local)
    {
        return Mathf.Abs(local.x - pad.Center.x) <= pad.Width * 0.5f
            && Mathf.Abs(local.z - pad.Center.z) <= pad.Length * 0.5f;
    }

    private bool CreateNpcs()
    {
        StarportNpcManager npcManager = GetComponent<StarportNpcManager>();
        if (npcManager == null)
        {
            Debug.LogError("Starport NPC manager is missing.", this);
            return false;
        }
        for (int i = 0; i < npcs.Length; i++)
        {
            GameObject npc = new GameObject($"Starport NPC {i + 1}");
            npc.transform.SetParent(transform, false);
            npcs[i] = npc.transform;
            GameObject body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            body.name = "Body";
            body.transform.SetParent(npc.transform, false);
            body.transform.localPosition = Vector3.up;
            body.layer = 2;
            Collider collider = body.GetComponent<Collider>();
            collider.enabled = false;
            Destroy(collider);
            body.GetComponent<Renderer>().sharedMaterial = npcMaterial;
            CapsuleCollider targetCollider = npc.AddComponent<CapsuleCollider>();
            targetCollider.isTrigger = true;
            targetCollider.center = Vector3.up;
            NpcCombatant combatant = npc.AddComponent<NpcCombatant>();
            combatant.Initialize(npcManager, i, body, targetCollider, $"Starport NPC {i + 1}");
            npcManager.Register(i, combatant);
        }
        return true;
    }

    private void Update()
    {
        if (!IsReady) return;
        NetworkManager manager = NetworkManager.Singleton;
        double time = manager != null && manager.IsListening ? manager.ServerTime.Time : Time.timeAsDouble;
        for (int i = 0; i < npcs.Length; i++)
        {
            Vector3 local = NpcPosition(i, time);
            if (TryGroundPosition(transform.TransformPoint(local), out Vector3 position))
            {
                if (missingNpcGround[i])
                {
                    npcs[i].gameObject.SetActive(true);
                    missingNpcGround[i] = false;
                }
                npcs[i].position = position;
                Vector3 next = transform.TransformPoint(NpcPosition(i, time + 0.1));
                Vector3 direction = next - transform.TransformPoint(local);
                if (direction.sqrMagnitude > 0.0001f)
                    npcs[i].rotation = Quaternion.LookRotation(direction);
            }
            else if (!missingNpcGround[i])
            {
                Debug.LogError($"Cannot place starport NPC {i + 1}: terrain not found.", this);
                missingNpcGround[i] = true;
                npcs[i].gameObject.SetActive(false);
            }
        }

        ClearPadOccupancy();
        if (manager != null && manager.IsListening && manager.SpawnManager != null)
        {
            foreach (NetworkObject networkObject in manager.SpawnManager.SpawnedObjectsList)
            {
                Vehicle vehicle = networkObject.GetComponent<Vehicle>();
                if (vehicle != null) MarkVehicle(vehicle);
            }
        }
        if (terminal != null)
            for (int i = 0; i < pads.Count; i++)
                SetPadClearance(i, terminal.IsPadReserved(i));
        RefreshLandingStrobes(time);
    }

    private void ClearPadOccupancy()
    {
        foreach (LandingPad pad in pads)
        {
            pad.Landed = false;
            pad.Unauthorized = false;
        }
    }

    private void MarkVehicle(Vehicle vehicle)
    {
        if (!vehicle.IsReady) return;
        Vector3 local = transform.InverseTransformPoint(vehicle.transform.position);
        for (int i = 0; i < pads.Count; i++)
        {
            LandingPad pad = pads[i];
            if (!ContainsPoint(pad, local)) continue;
            if (!vehicle.IsStarship || terminal == null || !terminal.HasLandingClearance(i, vehicle.NetworkObjectId))
                pad.Unauthorized = true;
            else if (vehicle.IsLanded())
                pad.Landed = true;
        }
    }

    private void RefreshLandingStrobes(double time)
    {
        bool lit = ShuttlePort.StrobesShouldBeLit(time);
        foreach (LandingPad pad in pads)
        {
            Color color = pad.Unauthorized ? Color.red
                : pad.Cleared ? (pad.Landed ? Color.yellow : Color.green) : Color.white;
            if (lit == pad.Lit && color == pad.StrobeColor) continue;
            pad.Lit = lit;
            pad.StrobeColor = color;
            ShuttlePort.SetStrobes(pad.StrobeMaterial, pad.Strobes, lit, color);
        }
    }

    internal static Vector3 NpcPosition(int index, double time)
    {
        float phase = (float)((time * 0.08 + index * Math.PI * 0.5) % (2.0 * Math.PI));
        return new Vector3(index % 2 == 0 ? -56f : 56f, 0f, Mathf.Sin(phase) * 35f);
    }

    private bool TryGroundPosition(Vector3 position, out Vector3 grounded)
    {
        Bounds bounds = ground.bounds;
        Vector3 origin = new Vector3(position.x, bounds.max.y + 1f, position.z);
        if (ground.Raycast(new Ray(origin, Vector3.down), out RaycastHit hit, bounds.size.y + 2f))
        {
            grounded = hit.point;
            return true;
        }
        grounded = position;
        return false;
    }

    private void ClearLandingPads()
    {
        foreach (LandingPad pad in pads)
        {
            if (pad.Tile != null) Destroy(pad.Tile);
            if (pad.Terminal != null) Destroy(pad.Terminal.gameObject);
            if (pad.TerminalLight != null) Destroy(pad.TerminalLight);
            if (pad.TerminalLightMaterial != null) Destroy(pad.TerminalLightMaterial);
            if (pad.TerminalScreenMaterial != null) Destroy(pad.TerminalScreenMaterial);
            if (pad.Mesh != null) Destroy(pad.Mesh);
            if (pad.StrobeMaterial != null) Destroy(pad.StrobeMaterial);
        }
        pads.Clear();
    }

    private void OnDestroy()
    {
        ClearLandingPads();
        if (padMaterial != null) Destroy(padMaterial);
        if (npcMaterial != null) Destroy(npcMaterial);
    }
}
