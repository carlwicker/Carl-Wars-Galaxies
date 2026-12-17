using System.Collections.Generic;
using TMPro;
using Unity.Netcode;
using UnityEngine;

public sealed class HousingStructure : MonoBehaviour
{
    public const int FloorGridSize = 8;
    public const int MedicalTerminalCost = 1000;
    public const int StorageTerminalCost = 1000;
    public const int StorageTerminalSlots = 50;
    public const int WallLightCount = 4;
    public const int DefaultWallLightBrightness = 1;
    public const int MaximumWallLightBrightness = 10;
    private static readonly Color WallLightColor = new Color(0.85f, 0.9f, 1f);
    private static readonly Color WindowColor = new Color(0.18f, 0.52f, 0.66f);
    private static readonly Color CityBeaconColor = new Color(1f, 0.35f, 0.02f);
    private static readonly Color DefaultHouseColor = new Color(0.68f, 0.68f, 0.62f);
    private static readonly HashSet<HousingStructure> activeStructures = new HashSet<HousingStructure>();
    private Material houseMaterial;
    private Color exteriorColor = DefaultHouseColor;
    private float customWidth;
    private float customDepth;
    private float customHeight;
    private ulong floorTileMask = ulong.MaxValue;
    private Material tileHighlightMaterial;
    private Material windowMaterial;
    private Material cityDarkWindowMaterial;
    private Material cityLitWindowMaterial;
    private Material cityBeaconMaterial;
    private Material cityTrimMaterial;
    private Light cityBeaconLight;
    private Material lightMaterial;
    private Transform door;
    private Vector3 closedDoorPosition;
    private Vector3 openDoorPosition;
    private AudioSource steamSource;
    private AudioClip steamClip;
    private AudioSource slideSource;
    private AudioSource lockSource;
    private AudioClip slideClip;
    private AudioClip lockClip;
    private TextMeshPro nameplate;
    private UnifiedNameplate nameplateStyle;
    private Renderer roofRenderer;
    private Renderer leftWallRenderer;
    private Renderer rightWallRenderer;
    private Renderer rearWallRenderer;
    private Renderer[] frontWallRenderers;
    private readonly List<Renderer> cityFrontWindows = new List<Renderer>();
    private readonly List<Renderer> cityBackWindows = new List<Renderer>();
    private readonly List<Renderer> cityLeftWindows = new List<Renderer>();
    private readonly List<Renderer> cityRightWindows = new List<Renderer>();
    private Material medicalScreenMaterial;
    private Material storageScreenMaterial;
    private readonly Transform[] floorTiles = new Transform[FloorGridSize * FloorGridSize];
    private readonly GameObject[] medicalTerminals = new GameObject[FloorGridSize * FloorGridSize];
    private readonly GameObject[] storageTerminals = new GameObject[FloorGridSize * FloorGridSize];
    private readonly Transform[] wallLightCubes = new Transform[WallLightCount];
    private readonly Light[] wallLights = new Light[WallLightCount];
    private readonly Material[] wallLightMaterials = new Material[WallLightCount];
    private readonly int[] wallLightBrightness = new int[WallLightCount];
    private ulong medicalTerminalTiles;
    private ulong storageTerminalTiles;

    public string StructureId { get; private set; }
    public string OwnerPlayerId { get; private set; }
    public string OwnerName { get; private set; }
    public string HouseName { get; private set; }
    public bool IsPublic { get; private set; }
    public int Size { get; private set; }
    public int RotationQuarterTurns { get; private set; }
    public int Credits { get; private set; }
    public float DamagePercent { get; private set; }
    public bool IsDoorOpen { get; private set; }
    public bool OwnerInside { get; private set; }
    private float windowGlow;

    public void SetOwnerInside(bool inside)
    {
        OwnerInside = inside;
    }

    private void UpdateWindowGlow()
    {
        float target = OwnerInside ? 1f : 0f;
        if (windowMaterial == null || Mathf.Approximately(windowGlow, target)) return;
        // Lights up quickly, fades out over about four seconds.
        windowGlow = Mathf.MoveTowards(windowGlow, target, Time.deltaTime * (OwnerInside ? 2f : 0.25f));
        windowMaterial.SetColor("_EmissionColor", new Color(0.1f, 0.45f, 1f) * (3f * windowGlow));
        windowMaterial.color = Color.Lerp(WindowColor, new Color(0.2f, 0.5f, 1f), windowGlow);
    }
    public bool FloorTilesLocked { get; private set; }

    private void OnEnable()
    {
        activeStructures.Add(this);
    }

    public static HousingStructure FindOwnedHouse(string ownerPlayerId, Vector3 position)
    {
        if (string.IsNullOrEmpty(ownerPlayerId)) return null;
        foreach (HousingStructure structure in activeStructures)
            if (structure.OwnerPlayerId == ownerPlayerId && structure.ContainsPlayer(position))
                return structure;
        return null;
    }

    public static bool ContainsPlayerInAnyStructure(Vector3 position)
    {
        foreach (HousingStructure structure in activeStructures)
            if (structure != null && structure.ContainsPlayer(position))
                return true;
        return false;
    }

    public static HousingStructure FindOwnedInterior(string ownerPlayerId, Vector3 position)
    {
        if (string.IsNullOrEmpty(ownerPlayerId)) return null;
        foreach (HousingStructure structure in activeStructures)
            if (structure.Size == 0 && structure.OwnerPlayerId == ownerPlayerId && structure.ContainsPlayer(position))
                return structure;
        return null;
    }

    public bool TryGetFloorTile(Transform target, out int index)
    {
        for (int i = 0; i < floorTiles.Length; i++)
        {
            if (floorTiles[i] != null && floorTiles[i] == target)
            {
                index = i;
                return true;
            }
        }
        index = -1;
        return false;
    }

    public bool IsFloorTileOccupied(int index)
    {
        return index >= 0 && index < floorTiles.Length
            && ((medicalTerminalTiles | storageTerminalTiles) & (1UL << index)) != 0;
    }

    public bool IsStorageTerminal(int index)
    {
        return index >= 0 && index < floorTiles.Length && (storageTerminalTiles & (1UL << index)) != 0;
    }

    public bool TryGetStorageTerminal(Transform target, out int index)
    {
        for (int i = 0; i < storageTerminals.Length; i++)
            if (storageTerminals[i] != null && target.IsChildOf(storageTerminals[i].transform))
            {
                index = i;
                return true;
            }
        index = -1;
        return false;
    }

    public bool CanAccessStorageTerminal(int index, Vector3 position)
    {
        return IsStorageTerminal(index) && storageTerminals[index] != null && ContainsPlayer(position)
            && PlayerInteraction.IsWithinItemInteractionRange(position, storageTerminals[index].transform.position);
    }

    public bool TryGetWallLight(Transform target, out int index)
    {
        for (int i = 0; i < wallLightCubes.Length; i++)
        {
            if (wallLightCubes[i] != null && wallLightCubes[i] == target)
            {
                index = i;
                return true;
            }
        }
        index = -1;
        return false;
    }

    public int GetWallLightBrightness(int index)
    {
        if (index < 0 || index >= WallLightCount) throw new System.ArgumentOutOfRangeException(nameof(index));
        return wallLightBrightness[index];
    }

    public void SetInteriorSettings(bool floorTilesLocked, int[] brightness)
    {
        if (brightness == null || brightness.Length != WallLightCount)
            throw new System.IO.InvalidDataException("A house must have four wall light brightness values.");
        for (int i = 0; i < brightness.Length; i++)
            if (brightness[i] < 0 || brightness[i] > MaximumWallLightBrightness)
                throw new System.IO.InvalidDataException("Invalid housing wall light brightness.");
        FloorTilesLocked = floorTilesLocked;
        for (int i = 0; i < brightness.Length; i++)
        {
            wallLightBrightness[i] = brightness[i];
            if (wallLights[i] != null) wallLights[i].intensity = brightness[i];
            if (wallLightMaterials[i] != null)
                wallLightMaterials[i].SetColor("_EmissionColor", WallLightColor * (brightness[i] * 0.8f));
        }
    }

    internal void SetExteriorColor(Color color)
    {
        exteriorColor = color;
        if (houseMaterial != null)
            houseMaterial.color = Color.Lerp(exteriorColor, new Color(0.18f, 0.14f, 0.12f), DamagePercent / 100f);
        if (cityTrimMaterial != null)
            cityTrimMaterial.color = Color.Lerp(exteriorColor, Color.white, 0.4f);
    }

    public int HighlightedTile { get; private set; } = -1;

    // Glows the tile yellow; pass -1 (or lock the floor) to restore the normal look.
    public void SetHighlightedTile(int index)
    {
        if (index < 0 || index >= floorTiles.Length || FloorTilesLocked || floorTiles[index] == null) index = -1;
        if (index == HighlightedTile) return;
        if (HighlightedTile >= 0 && floorTiles[HighlightedTile] != null && houseMaterial != null)
            floorTiles[HighlightedTile].GetComponent<Renderer>().sharedMaterial = houseMaterial;
        HighlightedTile = index;
        if (index < 0) return;
        if (tileHighlightMaterial == null)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Standard");
            if (shader == null) return;
            tileHighlightMaterial = new Material(shader) { color = new Color(1f, 0.85f, 0.1f) };
            tileHighlightMaterial.EnableKeyword("_EMISSION");
            tileHighlightMaterial.SetColor("_EmissionColor", new Color(1f, 0.8f, 0f) * 2.5f);
        }
        floorTiles[index].GetComponent<Renderer>().sharedMaterial = tileHighlightMaterial;
    }

    public bool CanBuildMedicalTerminal(int index)
    {
        if (Size != 0 || FloorTilesLocked || index < 0 || index >= floorTiles.Length || IsFloorTileOccupied(index)) return false;
        Vector3 tileSize = GetTileSize();
        Vector3 center = transform.TransformPoint(GetTilePosition(index) + Vector3.up * 0.7f);
        foreach (Collider overlap in Physics.OverlapBox(center,
            new Vector3(tileSize.x * 0.35f, 0.7f, tileSize.z * 0.35f),
            transform.rotation, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
        {
            if (overlap.transform == transform || overlap.transform.IsChildOf(transform)) continue;
            return false;
        }
        return true;
    }

    public bool IsHiddenCutawayCollider(Collider collider)
    {
        if (collider == null) return false;
        Renderer renderer = collider.GetComponent<Renderer>();
        if (renderer == null || renderer.enabled) return false;
        if (renderer == roofRenderer || renderer == leftWallRenderer || renderer == rightWallRenderer
            || renderer == rearWallRenderer) return true;
        if (frontWallRenderers != null)
            foreach (Renderer front in frontWallRenderers)
                if (renderer == front) return true;
        return false;
    }

    public static bool IsMedicalTerminalInRange(Vector3 position)
    {
        foreach (HousingStructure structure in activeStructures)
        {
            if (!structure.ContainsPlayer(position)) continue;
            for (int i = 0; i < structure.medicalTerminals.Length; i++)
            {
                GameObject terminal = structure.medicalTerminals[i];
                if (terminal != null && PlayerInteraction.IsWithinItemInteractionRange(position, terminal.transform.position))
                    return true;
            }
        }
        return false;
    }

    public void SetMedicalTerminalTiles(ulong tiles)
    {
        if (Size != 0 && tiles != 0)
            throw new System.IO.InvalidDataException("Medical terminals require a small house floor grid.");
        medicalTerminalTiles = tiles;
        for (int i = 0; i < medicalTerminals.Length; i++)
        {
            bool occupied = (tiles & (1UL << i)) != 0;
            if (occupied && medicalTerminals[i] == null) medicalTerminals[i] = CreateMedicalTerminal(i);
            else if (!occupied && medicalTerminals[i] != null)
            {
                Destroy(medicalTerminals[i]);
                medicalTerminals[i] = null;
            }
        }
    }

    public void SetStorageTerminalTiles(ulong tiles)
    {
        if ((Size != 0 && tiles != 0) || (tiles & medicalTerminalTiles) != 0)
            throw new System.IO.InvalidDataException("Invalid housing storage terminal tiles.");
        storageTerminalTiles = tiles;
        for (int i = 0; i < storageTerminals.Length; i++)
        {
            bool occupied = (tiles & (1UL << i)) != 0;
            if (occupied && storageTerminals[i] == null) storageTerminals[i] = CreateStorageTerminal(i);
            else if (!occupied && storageTerminals[i] != null)
            {
                Destroy(storageTerminals[i]);
                storageTerminals[i] = null;
            }
        }
    }

    private Vector3 GetTilePosition(int index)
    {
        if (customWidth <= 0f)
            return new Vector3(index % FloorGridSize - 3.5f, 0.4f, index / FloorGridSize - 3.5f);

        Vector3 tileSize = GetTileSize();
        return new Vector3(
            -customWidth * 0.5f + 0.5f + (index % FloorGridSize + 0.5f) * tileSize.x,
            0.4f,
            -customDepth * 0.5f + 0.5f + (index / FloorGridSize + 0.5f) * tileSize.z);
    }

    private Vector3 GetTileSize()
    {
        return customWidth > 0f
            ? new Vector3((customWidth - 1f) / FloorGridSize, 0.01f, (customDepth - 1f) / FloorGridSize)
            : new Vector3(1f, 0.01f, 1f);
    }

    private GameObject CreateMedicalTerminal(int index)
    {
        GameObject terminal = new GameObject($"MT-01 Medical Terminal {index}");
        terminal.transform.SetParent(transform, false);
        terminal.transform.localPosition = GetTilePosition(index);
        GameObject body = GameObject.CreatePrimitive(PrimitiveType.Cube);
        body.name = "Terminal body";
        body.transform.SetParent(terminal.transform, false);
        body.transform.localPosition = Vector3.up * 0.7f;
        body.transform.localScale = new Vector3(0.6f, 1.4f, 0.6f);
        TerminalScreen.ApplyBodyMaterial(body.GetComponent<Renderer>());

        if (medicalScreenMaterial == null)
            medicalScreenMaterial = RuntimeGlowMaterial.Create(Color.red, new Color(4f, 0f, 0f));
        GameObject screen = GameObject.CreatePrimitive(PrimitiveType.Cube);
        screen.name = "Glowing red screen";
        screen.transform.SetParent(terminal.transform, false);
        screen.transform.localPosition = new Vector3(0f, 1.03f, 0.305f);
        screen.transform.localScale = new Vector3(0.48f, 0.4f, 0.02f);
        screen.GetComponent<Collider>().enabled = false;
        if (medicalScreenMaterial != null) screen.GetComponent<Renderer>().sharedMaterial = medicalScreenMaterial;

        GameObject label = new GameObject("Medical terminal nameplate");
        label.transform.SetParent(terminal.transform, false);
        label.transform.localPosition = Vector3.up * 1.8f;
        label.transform.localScale = Vector3.one * 0.04f;
        TextMeshPro text = label.AddComponent<TextMeshPro>();
        text.font = TMP_Settings.defaultFontAsset;
        text.fontSize = 32;
        text.alignment = TextAlignmentOptions.Center;
        text.rectTransform.sizeDelta = new Vector2(70f, 8f);
        text.text = "MT-01 Medical Terminal";
        label.AddComponent<UnifiedNameplate>();
        label.AddComponent<LookAtCamera>();
        return terminal;
    }

    private GameObject CreateStorageTerminal(int index)
    {
        GameObject terminal = new GameObject($"Storage Terminal {index}");
        terminal.transform.SetParent(transform, false);
        terminal.transform.localPosition = GetTilePosition(index);
        GameObject body = GameObject.CreatePrimitive(PrimitiveType.Cube);
        body.name = "Storage terminal body";
        body.transform.SetParent(terminal.transform, false);
        body.transform.localPosition = Vector3.up * 0.7f;
        body.transform.localScale = new Vector3(0.6f, 1.4f, 0.6f);
        TerminalScreen.ApplyBodyMaterial(body.GetComponent<Renderer>());
        if (storageScreenMaterial == null)
            storageScreenMaterial = RuntimeGlowMaterial.Create(Color.cyan, new Color(0f, 3f, 4f));
        GameObject screen = GameObject.CreatePrimitive(PrimitiveType.Cube);
        screen.name = "Storage terminal screen";
        screen.transform.SetParent(terminal.transform, false);
        screen.transform.localPosition = new Vector3(0f, 1.03f, 0.305f);
        screen.transform.localScale = new Vector3(0.48f, 0.4f, 0.02f);
        screen.GetComponent<Collider>().enabled = false;
        if (storageScreenMaterial != null) screen.GetComponent<Renderer>().sharedMaterial = storageScreenMaterial;
        GameObject label = new GameObject("Storage terminal nameplate");
        label.transform.SetParent(terminal.transform, false);
        label.transform.localPosition = Vector3.up * 1.8f;
        label.transform.localScale = Vector3.one * 0.04f;
        TextMeshPro text = label.AddComponent<TextMeshPro>();
        text.font = TMP_Settings.defaultFontAsset;
        text.fontSize = 32;
        text.alignment = TextAlignmentOptions.Center;
        text.rectTransform.sizeDelta = new Vector2(70f, 8f);
        text.text = "Storage Terminal";
        label.AddComponent<UnifiedNameplate>();
        label.AddComponent<LookAtCamera>();
        return terminal;
    }
    public static HousingStructure GetById(string structureId)
    {
        HousingStructure[] structures = FindObjectsByType<HousingStructure>();
        foreach (HousingStructure structure in structures)
        {
            if (structure.StructureId == structureId) return structure;
        }
        return null;
    }

    public static HousingStructure CreateOrUpdate(
        string structureId, string ownerPlayerId, string ownerName, string houseName, bool isPublic, int size,
        Vector3 position, int rotationQuarterTurns, int credits, float damagePercent, bool doorOpen)
    {
        return CreateOrUpdateInternal(structureId, ownerPlayerId, ownerName, houseName, isPublic, size,
            position, rotationQuarterTurns, credits, damagePercent, doorOpen, 0f, 0f, 0f, ulong.MaxValue);
    }

    internal static HousingStructure CreateCityBuilding(
        string structureId, string ownerPlayerId, string ownerName, string houseName,
        Vector3 position, int rotationQuarterTurns, float width, float depth, float height, ulong tileMask)
    {
        if (width <= 9f || depth <= 9f || height <= 8f || tileMask == 0)
            throw new System.ArgumentOutOfRangeException(nameof(width), "City building dimensions and floor plan must be valid.");

        return CreateOrUpdateInternal(structureId, ownerPlayerId, ownerName, houseName, true, 0,
            position, rotationQuarterTurns, 0, 0f, false, width, depth, height, tileMask);
    }

    private static HousingStructure CreateOrUpdateInternal(
        string structureId, string ownerPlayerId, string ownerName, string houseName, bool isPublic, int size,
        Vector3 position, int rotationQuarterTurns, int credits, float damagePercent, bool doorOpen,
        float width, float depth, float height, ulong tileMask)
    {
        HousingStructure structure = GetById(structureId);
        bool created = structure == null;
        if (created)
        {
            GameObject root = new GameObject($"Player House {structureId}");
            root.transform.position = position;
            structure = root.AddComponent<HousingStructure>();
            structure.StructureId = structureId;
            structure.Size = size;
            structure.customWidth = width;
            structure.customDepth = depth;
            structure.customHeight = height;
            structure.floorTileMask = tileMask;
            structure.Build();
        }

        structure.ApplyState(ownerPlayerId, ownerName, houseName, isPublic, size, position, rotationQuarterTurns,
            credits, damagePercent);
        structure.SetDoorOpen(doorOpen, !created);
        if (created && doorOpen && structure.door != null)
            structure.door.localPosition = structure.openDoorPosition;
        return structure;
    }

    private void GetDimensions(out float width, out float depth, out float height)
    {
        if (customWidth > 0f)
        {
            width = customWidth;
            depth = customDepth;
            height = customHeight;
            return;
        }

        HousingTerminal.GetDimensions(Size, out width, out depth, out height);
    }

    public void ApplyState(string ownerPlayerId, string ownerName, string houseName, bool isPublic, int size,
        Vector3 position, int rotationQuarterTurns, int credits, float damagePercent)
    {
        OwnerPlayerId = ownerPlayerId;
        if (!string.IsNullOrWhiteSpace(ownerName)) OwnerName = ownerName;
        HouseName = string.IsNullOrWhiteSpace(houseName) ? $"{HousingTerminal.GetSizeName(size)} House" : houseName;
        IsPublic = isPublic;
        Size = size;
        RotationQuarterTurns = rotationQuarterTurns;
        Credits = credits;
        DamagePercent = Mathf.Clamp(damagePercent, 0f, 100f);
        transform.position = position;
        transform.rotation = Quaternion.Euler(0f, rotationQuarterTurns * 90f, 0f);
        if (nameplate != null)
        {
            nameplate.color = Color.white;
            nameplate.text = $"{HouseName}\nOwner: {(string.IsNullOrWhiteSpace(OwnerName) ? "Unknown" : OwnerName)}";
            nameplateStyle.Refresh();
        }

        if (houseMaterial != null)
        {
            Color ruinedColor = new Color(0.18f, 0.14f, 0.12f);
            houseMaterial.color = Color.Lerp(exteriorColor, ruinedColor, DamagePercent / 100f);
        }
    }

    public bool IsWithinRange(Vector3 position)
    {
        return HorizontalDistance(position, transform.position) <= 5f + GetHalfDepth();
    }

    private float GetHalfDepth()
    {
        GetDimensions(out float width, out float depth, out _);
        return Mathf.Max(width, depth) * 0.5f;
    }

    public bool IsNearDoor(Vector3 position)
    {
        GetDimensions(out _, out float depth, out _);
        Vector3 local = transform.InverseTransformPoint(position);
        return Mathf.Abs(local.x) <= 2.5f && Mathf.Abs(local.z - depth * 0.5f) <= 3f
            && Mathf.Abs(local.y) <= 3f;
    }

    public void SetDoorOpen(bool open, bool playSound)
    {
        if (open && !IsDoorOpen && playSound)
        {
            if (steamSource == null || steamClip == null)
            {
                Debug.LogError("Cannot play the house door steam sound: audio is unavailable.", this);
            }
            else
            {
                SetDoorAudioSpatialBlend(steamSource);
                steamSource.Play();
            }
        }
        IsDoorOpen = open;
    }

    private void Update()
    {
        UpdateWindowGlow();
        if (cityBeaconLight != null) UpdateCityBeacon(Time.time);
        if (door == null) return;
        Vector3 target = IsDoorOpen ? openDoorPosition : closedDoorPosition;
        Vector3 previousPosition = door.localPosition;
        Vector3 nextPosition = Vector3.MoveTowards(previousPosition, target, 3f * Time.deltaTime);
        if (nextPosition.Equals(previousPosition)) return;

        if (slideSource != null && !slideSource.isPlaying)
        {
            SetDoorAudioSpatialBlend(slideSource);
            slideSource.Play();
        }

        door.localPosition = nextPosition;
        if (nextPosition.Equals(target))
        {
            if (slideSource != null) slideSource.Stop();
            if (!IsDoorOpen && lockSource != null)
            {
                SetDoorAudioSpatialBlend(lockSource);
                lockSource.Play();
            }
        }
    }

    private void LateUpdate()
    {
        NetworkManager manager = NetworkManager.Singleton;
        Transform localPlayer = null;
        if (manager != null && manager.IsClient && manager.LocalClient != null
            && manager.LocalClient.PlayerObject != null && manager.LocalClient.PlayerObject.IsSpawned)
            localPlayer = manager.LocalClient.PlayerObject.transform;
        UpdateCutaway(localPlayer, Camera.main);
    }

    private void UpdateCutaway(Transform localPlayer, Camera camera)
    {
        bool inside = localPlayer != null && camera != null && ContainsPlayer(localPlayer.position);
        Vector3 cameraLocal = inside ? transform.InverseTransformPoint(camera.transform.position) : Vector3.zero;
        SetVisible(roofRenderer, !inside);
        bool showLeft = !inside || cameraLocal.x >= 0f;
        bool showRight = !inside || cameraLocal.x < 0f;
        bool showRear = !inside || cameraLocal.z >= 0f;
        bool showFront = !inside || cameraLocal.z < 0f;
        SetVisible(leftWallRenderer, showLeft);
        SetVisible(rightWallRenderer, showRight);
        SetVisible(rearWallRenderer, showRear);
        if (frontWallRenderers != null)
            foreach (Renderer renderer in frontWallRenderers)
                SetVisible(renderer, showFront);
        SetVisible(cityFrontWindows, showFront);
        SetVisible(cityBackWindows, showRear);
        SetVisible(cityLeftWindows, showLeft);
        SetVisible(cityRightWindows, showRight);
    }

    private static void SetVisible(List<Renderer> renderers, bool visible)
    {
        foreach (Renderer renderer in renderers)
            SetVisible(renderer, visible);
    }

    public bool ContainsPlayer(Vector3 position)
    {
        GetDimensions(out float width, out float depth, out float height);
        Vector3 local = transform.InverseTransformPoint(position);
        return Mathf.Abs(local.x) < width * 0.5f - 0.5f
            && Mathf.Abs(local.z) < depth * 0.5f - 0.5f
            && local.y >= 0.4f && local.y < height;
    }

    private static void SetVisible(Renderer renderer, bool visible)
    {
        if (renderer != null && renderer.enabled != visible) renderer.enabled = visible;
    }

    private void OnDisable()
    {
        activeStructures.Remove(this);
        UpdateCutaway(null, null);
    }

    private void SetDoorAudioSpatialBlend(AudioSource source)
    {
        bool localPlayerNearDoor = false;
        foreach (PlayerInventory player in FindObjectsByType<PlayerInventory>())
        {
            if (player.IsSpawned && player.IsOwner
                && (player.transform.position - source.transform.position).sqrMagnitude <= 225f)
            {
                localPlayerNearDoor = true;
                break;
            }
        }
        source.spatialBlend = localPlayerNearDoor ? 0f : 1f;
    }

    private static AudioClip CreateDoorSound(bool sliding)
    {
        const int sampleRate = 44100;
        int sampleCount = sliding ? sampleRate : sampleRate / 3;
        float[] samples = new float[sampleCount];
        System.Random random = new System.Random(sliding ? 296 : 851);
        float filteredNoise = 0f;
        for (int i = 0; i < sampleCount; i++)
        {
            float time = (float)i / sampleRate;
            float noise = (float)(random.NextDouble() * 2d - 1d);
            filteredNoise = filteredNoise * 0.9f + noise * 0.1f;
            if (sliding)
            {
                float fade = Mathf.Min(1f, Mathf.Min(time / 0.01f, (1f - time) / 0.01f));
                float motor = Mathf.Sin(2f * Mathf.PI * 110f * time) * 0.18f
                    + Mathf.Sin(2f * Mathf.PI * 330f * time) * 0.08f;
                samples[i] = fade * (motor + filteredNoise * 0.35f);
            }
            else
            {
                float click = Mathf.Exp(-time * 35f);
                float latchTime = Mathf.Max(0f, time - 0.09f);
                float latch = time >= 0.09f ? Mathf.Exp(-latchTime * 28f) : 0f;
                float impact = Mathf.Sin(2f * Mathf.PI * 850f * time) * 0.35f + noise * 0.3f;
                samples[i] = (click + latch * 0.8f) * impact * Mathf.Clamp01(time / 0.002f);
            }
        }
        AudioClip clip = AudioClip.Create(sliding ? "House Door Slide" : "House Door Lock",
            sampleCount, 1, sampleRate, false);
        clip.SetData(samples, 0);
        return clip;
    }

    private AudioSource CreateDoorAudioSource(AudioClip clip, bool loop)
    {
        AudioSource source = steamSource.gameObject.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.loop = loop;
        source.spatialBlend = 1f;
        source.rolloffMode = steamSource.rolloffMode;
        source.minDistance = steamSource.minDistance;
        source.maxDistance = steamSource.maxDistance;
        source.dopplerLevel = 0f;
        source.volume = steamSource.volume;
        source.clip = clip;
        return source;
    }

    public bool CanRotate(int rotationQuarterTurns, Transform player)
    {
        GetDimensions(out float width, out float depth, out float height);
        Quaternion rotation = Quaternion.Euler(0f, rotationQuarterTurns * 90f, 0f);
        if (OverlapsProtectedPad(transform.position, rotation, new Vector2(width + 0.6f, depth + 0.6f) * 0.5f))
            return false;
        Vector3 center = transform.position + Vector3.up * ((height + 0.6f) * 0.5f + 0.02f);
        Vector3 halfExtents = new Vector3((width + 0.6f) * 0.5f, (height + 0.6f) * 0.5f, (depth + 0.6f) * 0.5f);
        foreach (Collider overlap in Physics.OverlapBox(center, halfExtents,
            rotation, Physics.DefaultRaycastLayers,
            QueryTriggerInteraction.Ignore))
        {
            if (overlap.transform.IsChildOf(transform)
                || overlap.transform == transform || overlap.transform == player
                || overlap.transform.IsChildOf(player)) continue;
            return false;
        }
        return true;
    }

    public static bool TryGetPlacementPosition(
        Vector3 requestedPosition, int size, Transform player, out Vector3 placementPosition)
    {
        placementPosition = Vector3.zero;
        if (player == null || float.IsNaN(requestedPosition.x) || float.IsInfinity(requestedPosition.x)
            || float.IsNaN(requestedPosition.y) || float.IsInfinity(requestedPosition.y)
            || float.IsNaN(requestedPosition.z) || float.IsInfinity(requestedPosition.z)
            || HorizontalDistance(player.position, requestedPosition) > 25f)
            return false;

        HousingTerminal.GetDimensions(size, out float width, out float depth, out float height);
        if (OverlapsProtectedPad(requestedPosition, Quaternion.identity,
            new Vector2(width + 0.6f, depth + 0.6f) * 0.5f))
            return false;
        Vector3 rayOrigin = requestedPosition + Vector3.up * 30f;
        if (!Physics.Raycast(rayOrigin, Vector3.down, out RaycastHit groundHit, 60f,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
            || groundHit.collider == null || Vector3.Distance(groundHit.point, requestedPosition) > 2f
            || Vector3.Angle(groundHit.normal, Vector3.up) > 20f
            || groundHit.collider.GetComponentInParent<HousingStructure>() != null
            || groundHit.collider.GetComponentInParent<Vehicle>() != null
            || groundHit.collider.GetComponentInParent<PlayerMovement>() != null)
            return false;

        Vector3 center = groundHit.point + Vector3.up * ((height + 0.6f) * 0.5f + 0.02f);
        Vector3 halfExtents = new Vector3((width + 0.6f) * 0.5f, (height + 0.6f) * 0.5f, (depth + 0.6f) * 0.5f);
        Collider[] overlaps = Physics.OverlapBox(center, halfExtents, Quaternion.identity,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        foreach (Collider overlap in overlaps)
        {
            if (overlap == groundHit.collider || overlap.transform == player
                || overlap.transform.IsChildOf(player)) continue;
            return false;
        }

        placementPosition = groundHit.point;
        return true;
    }

    internal static bool OverlapsProtectedPad(Vector3 center, Quaternion rotation, Vector2 halfSize)
    {
        foreach (GarageTerminal garage in FindObjectsByType<GarageTerminal>())
            if (garage.OverlapsPad(center, rotation, halfSize)) return true;
        foreach (ShuttlePort port in FindObjectsByType<ShuttlePort>())
            if (OverlapsFootprint(port.transform, ShuttlePort.GroundFootprint, center, rotation, halfSize))
                return true;
        foreach (PlayerInventory inventory in FindObjectsByType<PlayerInventory>())
            if (inventory.OverlapsDeliveryPads(center, rotation, halfSize)) return true;
        return false;
    }

    internal static bool OverlapsFootprint(Transform padTransform, Rect pad, Vector3 center,
        Quaternion rotation, Vector2 halfSize)
    {
        float minX = float.PositiveInfinity, minZ = float.PositiveInfinity;
        float maxX = float.NegativeInfinity, maxZ = float.NegativeInfinity;
        for (int x = -1; x <= 1; x += 2)
        for (int z = -1; z <= 1; z += 2)
        {
            Vector3 point = center + rotation * new Vector3(x * halfSize.x, 0f, z * halfSize.y);
            if (padTransform != null) point = padTransform.InverseTransformPoint(point);
            minX = Mathf.Min(minX, point.x);
            maxX = Mathf.Max(maxX, point.x);
            minZ = Mathf.Min(minZ, point.z);
            maxZ = Mathf.Max(maxZ, point.z);
        }
        return minX < pad.xMax && maxX > pad.xMin && minZ < pad.yMax && maxZ > pad.yMin;
    }

    private static float HorizontalDistance(Vector3 first, Vector3 second)
    {
        first.y = 0f;
        second.y = 0f;
        return Vector3.Distance(first, second);
    }

    private void Build()
    {
        GetDimensions(out float width, out float depth, out float height);
        Vector3 floorTileSize = GetTileSize();
        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null) shader = Shader.Find("Standard");
        if (shader != null)
        {
            houseMaterial = new Material(shader);
            windowMaterial = new Material(houseMaterial);
            windowMaterial.color = WindowColor;
            windowMaterial.EnableKeyword("_EMISSION");
            windowMaterial.SetColor("_EmissionColor", Color.black);
        }

        if (customWidth > 0f)
        {
            for (int i = 0; i < floorTiles.Length; i++)
            {
                if (!HasFloorTile(i)) continue;
                AddBlock($"Foundation tile {i + 1}", GetTilePosition(i) - Vector3.up * 0.17f,
                    new Vector3(floorTileSize.x + 0.02f, 0.4f, floorTileSize.z + 0.02f));
            }
            BuildFloorPlanPartitions(floorTileSize);
        }
        else
            AddBlock("Foundation", new Vector3(0f, 0.2f, 0f), new Vector3(width, 0.4f, depth));

        if (Size == 0)
            for (int i = 0; i < floorTiles.Length; i++)
            {
                if (!HasFloorTile(i)) continue;
                floorTiles[i] = AddBlock($"Floor tile {i % FloorGridSize + 1},{i / FloorGridSize + 1}",
                    GetTilePosition(i) + Vector3.up * 0.005f, floorTileSize);
            }

        rearWallRenderer = AddBlock("Rear wall", new Vector3(0f, height * 0.5f, -depth * 0.5f + 0.25f),
            new Vector3(width, height, 0.5f)).GetComponent<Renderer>();
        leftWallRenderer = AddBlock("Left wall", new Vector3(-width * 0.5f + 0.25f, height * 0.5f, 0f),
            new Vector3(0.5f, height, depth)).GetComponent<Renderer>();
        rightWallRenderer = AddBlock("Right wall", new Vector3(width * 0.5f - 0.25f, height * 0.5f, 0f),
            new Vector3(0.5f, height, depth)).GetComponent<Renderer>();

        float doorWidth = Mathf.Min(2f, width * 0.25f);
        float doorHeight = customWidth > 0f ? Mathf.Min(3.4f, height - 1f) : height - 1f;
        float sideWidth = (width - doorWidth) * 0.5f;
        Renderer frontLeft = AddBlock("Front left wall", new Vector3(-width * 0.5f + sideWidth * 0.5f,
            height * 0.5f, depth * 0.5f - 0.25f), new Vector3(sideWidth, height, 0.5f)).GetComponent<Renderer>();
        Renderer frontRight = AddBlock("Front right wall", new Vector3(width * 0.5f - sideWidth * 0.5f,
            height * 0.5f, depth * 0.5f - 0.25f), new Vector3(sideWidth, height, 0.5f)).GetComponent<Renderer>();
        Renderer lintel = AddBlock("Door lintel", new Vector3(0f, doorHeight + 0.5f, depth * 0.5f - 0.25f),
            new Vector3(doorWidth, 1f, 0.5f)).GetComponent<Renderer>();
        closedDoorPosition = new Vector3(0f, doorHeight * 0.5f, depth * 0.5f + 0.05f);
        openDoorPosition = closedDoorPosition + Vector3.right * (doorWidth + 0.1f);
        door = AddBlock("Sliding door", closedDoorPosition, new Vector3(doorWidth, doorHeight, 0.2f));
        // Half-height step so the player can climb onto the 0.4 m foundation.
        AddBlock("Door step", new Vector3(0f, 0.1f, depth * 0.5f + 0.5f), new Vector3(doorWidth + 0.6f, 0.2f, 1f));
        roofRenderer = AddBlock("Roof", new Vector3(0f, height + 0.3f, 0f),
            new Vector3(width + 0.6f, 0.6f, depth + 0.6f)).GetComponent<Renderer>();

        float groundWindowHeight = customWidth > 0f ? 2.35f : height * 0.58f;
        Renderer windowLeft = AddBlock("Front window left", new Vector3(-width * 0.28f, groundWindowHeight, depth * 0.5f + 0.02f),
            new Vector3(1.4f, 1f, 0.12f), windowMaterial).GetComponent<Renderer>();
        Renderer windowRight = AddBlock("Front window right", new Vector3(width * 0.28f, groundWindowHeight, depth * 0.5f + 0.02f),
            new Vector3(1.4f, 1f, 0.12f), windowMaterial).GetComponent<Renderer>();
        frontWallRenderers = new[] { frontLeft, frontRight, lintel, door.GetComponent<Renderer>(), windowLeft, windowRight };
        if (customWidth > 0f) BuildCityFacade(width, depth, height);

        float lightHeight = customWidth > 0f ? 3.6f : height - 0.8f;
        Vector3[] wallLightPositions =
        {
            new Vector3(-width * 0.5f + 0.75f, lightHeight, 0f),
            new Vector3(width * 0.5f - 0.75f, lightHeight, 0f),
            new Vector3(0f, lightHeight, -depth * 0.5f + 0.75f),
            new Vector3(0f, lightHeight, depth * 0.5f - 0.75f)
        };
        for (int i = 0; i < WallLightCount; i++)
        {
            wallLightMaterials[i] = RuntimeGlowMaterial.Create(WallLightColor,
                WallLightColor * (DefaultWallLightBrightness * 0.8f));
            wallLightCubes[i] = AddBlock($"Wall light cube {i + 1}", wallLightPositions[i],
                Vector3.one * 0.35f, wallLightMaterials[i]);
            wallLights[i] = wallLightCubes[i].gameObject.AddComponent<Light>();
            wallLights[i].type = LightType.Point;
            wallLights[i].color = WallLightColor;
            wallLights[i].range = 9f;
            wallLights[i].shadows = LightShadows.None;
            wallLights[i].intensity = DefaultWallLightBrightness;
            wallLightBrightness[i] = DefaultWallLightBrightness;
        }

        lightMaterial = TerminalLightCube.Create(transform,
            transform.TransformPoint(new Vector3(0f, customWidth > 0f ? 3.2f : height - 1.2f, depth * 0.5f)),
            "House door light cube", out GameObject exteriorLightCube);
        if (exteriorLightCube != null)
        {
            exteriorLightCube.transform.localPosition =
                new Vector3(0f, customWidth > 0f ? 4.1f : height + 0.3f, depth * 0.5f + 0.6f);
        }

        GameObject label = new GameObject("House nameplate");
        label.transform.SetParent(transform, false);
        label.transform.localPosition = new Vector3(0f,
            customWidth > 0f ? doorHeight + 1.2f : height + 1.8f, depth * 0.5f);
        label.transform.localScale = Vector3.one * 0.08f;
        nameplate = label.AddComponent<TextMeshPro>();
        nameplate.font = TMP_Settings.defaultFontAsset;
        nameplate.fontSize = 32;
        nameplate.richText = false;
        nameplate.alignment = TextAlignmentOptions.Center;
        nameplate.rectTransform.sizeDelta = new Vector2(70f, 8f);
        nameplateStyle = label.AddComponent<UnifiedNameplate>();
        label.AddComponent<LookAtCamera>();

        ThrusterEffects.CreateSteamAudio(transform, new[] { closedDoorPosition }, 2f, 20f,
            out AudioSource[] sources, out steamClip, out _);
        steamSource = sources[0];
        slideClip = CreateDoorSound(true);
        lockClip = CreateDoorSound(false);
        slideSource = CreateDoorAudioSource(slideClip, true);
        lockSource = CreateDoorAudioSource(lockClip, false);
    }

    private bool HasFloorTile(int index) => (floorTileMask & (1UL << index)) != 0;

    private void BuildFloorPlanPartitions(Vector3 tileSize)
    {
        for (int i = 0; i < floorTiles.Length; i++)
        {
            if (!HasFloorTile(i)) continue;
            int x = i % FloorGridSize;
            int z = i / FloorGridSize;
            Vector3 position = GetTilePosition(i);
            if (x + 1 < FloorGridSize && !HasFloorTile(i + 1))
                AddBlock($"Floor plan partition {i + 1} east",
                    position + Vector3.right * (tileSize.x * 0.5f) + Vector3.up * 1.4f,
                    new Vector3(0.16f, 2.8f, tileSize.z));
            if (z + 1 < FloorGridSize && !HasFloorTile(i + FloorGridSize))
                AddBlock($"Floor plan partition {i + 1} north",
                    position + Vector3.forward * (tileSize.z * 0.5f) + Vector3.up * 1.4f,
                    new Vector3(tileSize.x, 2.8f, 0.16f));
        }
    }

    private void BuildCityFacade(float width, float depth, float height)
    {
        cityTrimMaterial = new Material(houseMaterial);
        cityTrimMaterial.color = Color.Lerp(exteriorColor, Color.white, 0.4f);
        cityDarkWindowMaterial = RuntimeGlowMaterial.Create(new Color(0.08f, 0.16f, 0.2f), Color.black);
        cityLitWindowMaterial = RuntimeGlowMaterial.Create(new Color(1f, 0.75f, 0.38f),
            new Color(3f, 1.8f, 0.65f));
        AddCityTrim("Tower beacon pole", new Vector3(0f, height + 2.1f, 0f), new Vector3(0.3f, 3f, 0.3f));
        cityBeaconMaterial = RuntimeGlowMaterial.Create(CityBeaconColor, CityBeaconColor * 8f);
        if (cityBeaconMaterial != null)
        {
            Transform beacon = AddBlock("Tower flashing beacon", new Vector3(0f, height + 4f, 0f),
                Vector3.one * 0.8f, cityBeaconMaterial);
            Collider beaconCollider = beacon.GetComponent<Collider>();
            beaconCollider.enabled = false;
            Destroy(beaconCollider);
            cityBeaconLight = beacon.gameObject.AddComponent<Light>();
            cityBeaconLight.type = LightType.Point;
            cityBeaconLight.color = CityBeaconColor;
            cityBeaconLight.intensity = 8f;
            cityBeaconLight.range = 12f;
            cityBeaconLight.shadows = LightShadows.None;
            UpdateCityBeacon(Time.time);
        }
        float bandThickness = 0.18f;
        int level = 1;
        for (float bandY = 4f; bandY + 2.8f < height; bandY += 4f)
        {
            AddCityTrim($"Tower floor band {level} front",
                new Vector3(0f, bandY, depth * 0.5f + 0.03f), new Vector3(width + 0.25f, bandThickness, 0.18f));
            AddCityTrim($"Tower floor band {level} rear",
                new Vector3(0f, bandY, -depth * 0.5f - 0.03f), new Vector3(width + 0.25f, bandThickness, 0.18f));
            AddCityTrim($"Tower floor band {level} left",
                new Vector3(-width * 0.5f - 0.03f, bandY, 0f), new Vector3(0.18f, bandThickness, depth + 0.25f));
            AddCityTrim($"Tower floor band {level} right",
                new Vector3(width * 0.5f + 0.03f, bandY, 0f), new Vector3(0.18f, bandThickness, depth + 0.25f));

            float windowY = bandY + 1.9f;
            for (int column = 1; column <= 3; column++)
            {
                float x = -width * 0.5f + width * column * 0.25f;
                AddCityWindow(cityFrontWindows, $"Tower front window {level}-{column}",
                    new Vector3(x, windowY, depth * 0.5f + 0.04f), new Vector3(1.5f, 1.35f, 0.12f),
                    (level + column) % 3 != 0);
                AddCityWindow(cityBackWindows, $"Tower rear window {level}-{column}",
                    new Vector3(x, windowY, -depth * 0.5f - 0.04f), new Vector3(1.5f, 1.35f, 0.12f),
                    (level + column + 1) % 3 != 0);
            }
            for (int column = 1; column <= 2; column++)
            {
                float z = (column == 1 ? -0.25f : 0.25f) * depth;
                AddCityWindow(cityLeftWindows, $"Tower left window {level}-{column}",
                    new Vector3(-width * 0.5f - 0.04f, windowY, z), new Vector3(0.12f, 1.35f, 1.5f),
                    (level + column + 1) % 3 != 0);
                AddCityWindow(cityRightWindows, $"Tower right window {level}-{column}",
                    new Vector3(width * 0.5f + 0.04f, windowY, z), new Vector3(0.12f, 1.35f, 1.5f),
                    (level + column + 2) % 3 != 0);
            }
            level++;
        }
    }

    private void UpdateCityBeacon(float time)
    {
        bool lit = Mathf.Repeat(time, 1f) < 0.35f;
        cityBeaconLight.enabled = lit;
        cityBeaconMaterial.SetColor("_EmissionColor", lit ? CityBeaconColor * 8f : Color.black);
    }

    private void AddCityTrim(string blockName, Vector3 position, Vector3 scale)
    {
        Transform block = AddBlock(blockName, position, scale, cityTrimMaterial);
        Collider blockCollider = block.GetComponent<Collider>();
        blockCollider.enabled = false;
        Destroy(blockCollider);
    }

    private void AddCityWindow(List<Renderer> windows, string blockName, Vector3 position, Vector3 scale, bool lit)
    {
        Transform block = AddBlock(blockName, position, scale, lit ? cityLitWindowMaterial : cityDarkWindowMaterial);
        Collider blockCollider = block.GetComponent<Collider>();
        blockCollider.enabled = false;
        Destroy(blockCollider);
        windows.Add(block.GetComponent<Renderer>());
    }

    private Transform AddBlock(string blockName, Vector3 localPosition, Vector3 localScale, Material material = null)
    {
        GameObject block = GameObject.CreatePrimitive(PrimitiveType.Cube);
        block.name = blockName;
        block.transform.SetParent(transform, false);
        block.transform.localPosition = localPosition;
        block.transform.localScale = localScale;
        Renderer renderer = block.GetComponent<Renderer>();
        if (material != null) renderer.sharedMaterial = material;
        else if (houseMaterial != null) renderer.sharedMaterial = houseMaterial;
        return block.transform;
    }

    private void OnDestroy()
    {
        foreach (Material material in wallLightMaterials)
            if (material != null) Destroy(material);
        if (medicalScreenMaterial != null) Destroy(medicalScreenMaterial);
        if (storageScreenMaterial != null) Destroy(storageScreenMaterial);
        if (tileHighlightMaterial != null) Destroy(tileHighlightMaterial);
        if (houseMaterial != null) Destroy(houseMaterial);
        if (windowMaterial != null) Destroy(windowMaterial);
        if (cityDarkWindowMaterial != null) Destroy(cityDarkWindowMaterial);
        if (cityLitWindowMaterial != null) Destroy(cityLitWindowMaterial);
        if (cityBeaconMaterial != null) Destroy(cityBeaconMaterial);
        if (cityTrimMaterial != null) Destroy(cityTrimMaterial);
        if (lightMaterial != null) Destroy(lightMaterial);
        if (steamClip != null) Destroy(steamClip);
        if (slideClip != null) Destroy(slideClip);
        if (lockClip != null) Destroy(lockClip);
    }
}
