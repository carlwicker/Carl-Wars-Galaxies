using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

public sealed class NorthernTown : MonoBehaviour
{
    private const string TargetScene = "Coronet";
    private const string RowName = "Northern Town City Buildings";
    private const string DistrictName = "Northern Town Street Blocks";
    private const float RowCenterZ = 40f;
    private const float BuildingGap = 2.5f;
    private const int MedicalTerminalTile = 27;
    private const int BlocksX = 10;
    private const int BlocksZ = 7;
    private const float FirstColumnX = -461f;
    private const float FirstRowZ = -425f;
    private const float BlockPitchX = 96.5f;
    private const float BlockPitchZ = 128f;
    private const float SpawnClearRadius = 25f;
    // Empty blocks that hold the extra garages and terminals; they match the garages placed in Coronet.unity.
    private static readonly Vector2Int[] PlazaBlocks =
    {
        new Vector2Int(1, 1), new Vector2Int(2, 3), new Vector2Int(7, 3), new Vector2Int(8, 5),
        new Vector2Int(6, 6), new Vector2Int(8, 1), new Vector2Int(1, 5)
    };
    private readonly Collider[] overlapBuffer = new Collider[64];
    private Material[] districtMaterials;
    private Material doorMaterial;
    private Material lampMaterial;
    private Material litWindowMaterial;
    private Material darkWindowMaterial;
    private float appliedNight = -1f;
    private readonly List<CombineInstance> litWindows = new List<CombineInstance>();
    private readonly List<CombineInstance> darkWindows = new List<CombineInstance>();
    private readonly List<Mesh> windowMeshes = new List<Mesh>();

    private enum FloorPlan
    {
        CantinaCross,
        MedicalT,
        BankOctagon,
        BazaarL,
        CityHallH
    }

    private readonly struct BuildingDefinition
    {
        public readonly string Id;
        public readonly string Name;
        public readonly Color ExteriorColor;
        public readonly float Width;
        public readonly float Depth;
        public readonly float Height;
        public readonly ulong FloorTileMask;
        public readonly bool HasMedicalTerminal;

        public BuildingDefinition(string id, string name, Color exteriorColor,
            float width, float depth, float height, FloorPlan floorPlan, bool hasMedicalTerminal = false)
        {
            Id = id;
            Name = name;
            ExteriorColor = exteriorColor;
            Width = width;
            Depth = depth;
            Height = height;
            FloorTileMask = CreateFloorTileMask(floorPlan);
            HasMedicalTerminal = hasMedicalTerminal;
        }
    }

    private static readonly BuildingDefinition[] Buildings =
    {
        new BuildingDefinition("coronet-city-cantina", "Cantina", new Color(0.3f, 0.3f, 0.3f),
            18f, 14f, 18f, FloorPlan.CantinaCross),
        new BuildingDefinition("coronet-city-medical", "Medical Center", new Color(0.72f, 0.72f, 0.72f),
            16f, 16f, 30f, FloorPlan.MedicalT, true),
        new BuildingDefinition("coronet-city-bank", "Bank", new Color(0.48f, 0.48f, 0.48f),
            14f, 14f, 26f, FloorPlan.BankOctagon),
        new BuildingDefinition("coronet-city-bazaar", "Bazaar", new Color(0.6f, 0.6f, 0.6f),
            22f, 14f, 20f, FloorPlan.BazaarL),
        new BuildingDefinition("coronet-city-hall", "City Hall", new Color(0.4f, 0.4f, 0.4f),
            20f, 18f, 38f, FloorPlan.CityHallH)
    };

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void RegisterSceneLoadHandler()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (scene.name != TargetScene) return;
        foreach (GameObject root in scene.GetRootGameObjects())
            if (root.name == RowName) return;

        UnevenGround ground = null;
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            ground = root.GetComponentInChildren<UnevenGround>();
            if (ground != null) break;
        }
        Collider groundCollider = ground != null ? ground.GetComponent<Collider>() : null;
        if (groundCollider == null)
        {
            Debug.LogError($"Cannot create the city building row: {TargetScene} has no terrain collider.");
            return;
        }

        GameObject row = new GameObject(RowName);
        SceneManager.MoveGameObjectToScene(row, scene);
        float totalWidth = BuildingGap * (Buildings.Length - 1);
        foreach (BuildingDefinition definition in Buildings) totalWidth += definition.Width;
        float nextX = -totalWidth * 0.5f;
        for (int i = 0; i < Buildings.Length; i++)
        {
            BuildingDefinition definition = Buildings[i];
            float centerX = nextX + definition.Width * 0.5f;
            nextX += definition.Width + BuildingGap;
            if (i >= 3) centerX += 40f;
            Vector3 requestedPosition = new Vector3(centerX, 0f, RowCenterZ);
            if (HousingStructure.OverlapsProtectedPad(requestedPosition, Quaternion.Euler(0f, 180f, 0f),
                new Vector2(definition.Width + 0.6f, definition.Depth + 0.6f) * 0.5f))
            {
                Debug.LogError($"Cannot place city building '{definition.Name}': its footprint overlaps a pad.");
                continue;
            }
            if (!groundCollider.Raycast(
                new Ray(requestedPosition + Vector3.up * 100f, Vector3.down), out RaycastHit hit, 200f))
            {
                Debug.LogError($"Cannot place city building '{definition.Name}': terrain was not found at {requestedPosition}.");
                continue;
            }

            HousingStructure structure = HousingStructure.CreateCityBuilding(
                definition.Id, "coronet-city", "Coronet City", definition.Name,
                hit.point, 2, definition.Width, definition.Depth, definition.Height, definition.FloorTileMask);
            SceneManager.MoveGameObjectToScene(structure.gameObject, scene);
            structure.transform.SetParent(row.transform, true);
            structure.SetExteriorColor(definition.ExteriorColor);
            structure.SetInteriorSettings(false, new[] { 4, 4, 4, 4 });
            if (definition.HasMedicalTerminal)
                structure.SetMedicalTerminalTiles(1UL << MedicalTerminalTile);
        }

        GameObject district = new GameObject(DistrictName);
        SceneManager.MoveGameObjectToScene(district, scene);
        district.AddComponent<NorthernTown>().CreateDistrict(groundCollider);
    }

    private void CreateDistrict(Collider ground)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null) shader = Shader.Find("Standard");
        if (shader == null)
        {
            Debug.LogError("Cannot create city street blocks: no compatible shader was found.", this);
            return;
        }

        districtMaterials = new Material[Buildings.Length];
        for (int i = 0; i < districtMaterials.Length; i++)
            districtMaterials[i] = new Material(shader) { color = Buildings[i].ExteriorColor };
        doorMaterial = new Material(shader) { color = new Color(0.08f, 0.1f, 0.12f) };

        int count = 0;
        Physics.SyncTransforms();
        for (int blockZ = 0; blockZ < BlocksZ; blockZ++)
        for (int blockX = 0; blockX < BlocksX; blockX++)
        {
            if (IsClearBlock(blockX, blockZ)) continue;
        for (int row = 0; row < 4; row++)
        for (int column = 0; column < 5; column++)
        {
            float x = FirstColumnX + blockX * BlockPitchX + column * 13.5f;
            float z = FirstRowZ + blockZ * BlockPitchZ + (row / 2) * 66f + (row % 2) * 16f;
            if (Hash01(blockX, blockZ, row * 5 + column, 1) < SkipChance(x, z)) continue;
            Vector3 position = new Vector3(x, 0f, z);
            Quaternion rotation = Quaternion.Euler(0f, row % 2 == 0 ? 180f : 0f, 0f);
            float height = 12f + ((blockX + blockZ + row + column) % 4) * 4f;
            if (new Vector2(x + 3.8f, z + 1.6f).magnitude < SpawnClearRadius
                || HousingStructure.OverlapsProtectedPad(position, rotation, new Vector2(10f, 11f))
                || !ground.Raycast(new Ray(position + Vector3.up * 100f, Vector3.down), out RaycastHit hit, 200f)
                || OverlapsStructure(hit.point + Vector3.up * (height * 0.5f + 1.5f),
                    new Vector3(9f, height * 0.5f, 10f), rotation, ground))
                continue;

            GameObject building = GameObject.CreatePrimitive(PrimitiveType.Cube);
            building.name = $"Street building {++count}";
            building.transform.SetParent(transform, false);
            building.transform.position = hit.point + Vector3.up * height * 0.5f;
            building.transform.rotation = rotation;
            building.transform.localScale = new Vector3(12f, height, 14f);
            building.GetComponent<Renderer>().sharedMaterial = districtMaterials[(blockX + blockZ + column) % districtMaterials.Length];

            GameObject door = GameObject.CreatePrimitive(PrimitiveType.Cube);
            door.name = "Roadside door";
            door.transform.SetParent(building.transform, false);
            door.transform.localPosition = new Vector3(0f, -0.5f + 1.5f / height, 0.501f);
            door.transform.localScale = new Vector3(2f / 12f, 3f / height, 0.02f / 14f);
            door.GetComponent<Renderer>().sharedMaterial = doorMaterial;
            Collider doorCollider = door.GetComponent<Collider>();
            doorCollider.enabled = false;
            Destroy(doorCollider);

            AddWindows(building.transform.position, rotation, height, (blockX * 7 + blockZ * 13 + row * 5 + column * 3));
        }
        }
        CreateWindowMeshes();
        CreateStreetLights(ground);
        CreateCityTerminals(ground);
    }

    private static float Hash01(int a, int b, int c, int d)
    {
        unchecked
        {
            uint h = 2166136261;
            h = (h ^ (uint)a) * 16777619;
            h = (h ^ (uint)b) * 16777619;
            h = (h ^ (uint)c) * 16777619;
            h = (h ^ (uint)d) * 16777619;
            h ^= h >> 13;
            h *= 1274126177;
            h ^= h >> 16;
            return (h & 0xFFFFFF) / 16777216f;
        }
    }

    // Buildings thin out toward the map edge: nothing is skipped in the middle 55%, up to 75% at the border.
    private static float SkipChance(float x, float z)
    {
        float edge = Mathf.Max(Mathf.Abs(x) / 470f, Mathf.Abs(z) / 435f);
        return Mathf.Clamp01((edge - 0.55f) / 0.45f) * 0.75f;
    }

    private static bool IsClearBlock(int blockX, int blockZ)
    {
        foreach (Vector2Int plaza in PlazaBlocks)
            if (plaza.x == blockX && plaza.y == blockZ) return true;
        return Hash01(blockX, blockZ, 0, 77) < 0.1f;
    }

    private bool OverlapsStructure(Vector3 center, Vector3 halfExtents, Quaternion rotation, Collider ground)
    {
        int hits = Physics.OverlapBoxNonAlloc(center, halfExtents, overlapBuffer, rotation, ~0,
            QueryTriggerInteraction.Ignore);
        for (int i = 0; i < hits; i++)
        {
            Collider other = overlapBuffer[i];
            if (other == ground || other.transform.IsChildOf(transform)) continue;
            return true;
        }
        return false;
    }

    private void CreateCityTerminals(Collider ground)
    {
        GameObject root = new GameObject("Northern Town Terminals");
        SceneManager.MoveGameObjectToScene(root, gameObject.scene);
        for (int plazaIndex = 0; plazaIndex < PlazaBlocks.Length; plazaIndex++)
        {
            Vector2Int plaza = PlazaBlocks[plazaIndex];
            float x = FirstColumnX + plaza.x * BlockPitchX + 8f;
            float z = FirstRowZ + plaza.y * BlockPitchZ + 58f;
            for (int i = 0; i < 3; i++)
            {
                Vector3 position = new Vector3(x + i * 3f, 0f, z);
                if (!ground.Raycast(new Ray(position + Vector3.up * 100f, Vector3.down), out RaycastHit hit, 200f))
                    continue;
                // Terminal combat target IDs come from the hierarchy path, so every name must be unique.
                string plazaName = " (Plaza " + (plazaIndex + 1) + ")";
                GameObject terminal = new GameObject((i == 0 ? "City Crafting Terminal"
                    : i == 1 ? "City Power Cube Terminal" : "City Housing Terminal") + plazaName);
                terminal.transform.SetParent(root.transform, false);
                terminal.transform.position = hit.point;
                if (i == 0) terminal.AddComponent<CraftingTerminal>();
                else if (i == 1) terminal.AddComponent<PowerCubeVendor>();
                else terminal.AddComponent<HousingTerminal>();
            }
        }
    }

    private void AddWindows(Vector3 center, Quaternion rotation, float height, int seed)
    {
        for (int side = 0; side < 2; side++)
        for (int floor = 0; 4.5f + floor * 4f + 1f < height - 1f; floor++)
        for (int slot = 0; slot < 3; slot++)
        {
            Vector3 offset = new Vector3((slot - 1) * 3.6f, 4.5f + floor * 4f - height * 0.5f, side == 0 ? 7.03f : -7.03f);
            Quaternion windowRotation = side == 0 ? rotation : rotation * Quaternion.Euler(0f, 180f, 0f);
            Matrix4x4 matrix = Matrix4x4.TRS(center + rotation * offset, windowRotation, new Vector3(1.8f, 1.4f, 0.08f));
            bool lit = (seed + floor * 11 + slot * 17 + side * 19) % 100 < 35;
            (lit ? litWindows : darkWindows).Add(new CombineInstance { transform = matrix });
        }
    }

    private void CreateWindowMeshes()
    {
        GameObject template = GameObject.CreatePrimitive(PrimitiveType.Cube);
        Mesh cube = template.GetComponent<MeshFilter>().sharedMesh;
        Destroy(template);
        litWindowMaterial = RuntimeGlowMaterial.Create(new Color(1f, 0.75f, 0.38f), Color.black);
        darkWindowMaterial = RuntimeGlowMaterial.Create(new Color(0.08f, 0.16f, 0.2f), Color.black);
        if (litWindowMaterial == null || darkWindowMaterial == null) return;

        GameObject root = new GameObject("Northern Town Street Building Windows");
        SceneManager.MoveGameObjectToScene(root, gameObject.scene);
        CreateWindowObject(root.transform, "Lit windows", cube, litWindows, litWindowMaterial);
        CreateWindowObject(root.transform, "Dark windows", cube, darkWindows, darkWindowMaterial);
        litWindows.Clear();
        darkWindows.Clear();
    }

    private void CreateWindowObject(Transform parent, string objectName, Mesh cube,
        List<CombineInstance> instances, Material material)
    {
        for (int i = 0; i < instances.Count; i++)
        {
            CombineInstance instance = instances[i];
            instance.mesh = cube;
            instances[i] = instance;
        }
        Mesh mesh = new Mesh { name = objectName, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
        mesh.CombineMeshes(instances.ToArray(), true, true);
        windowMeshes.Add(mesh);
        GameObject windows = new GameObject(objectName);
        windows.transform.SetParent(parent, false);
        windows.AddComponent<MeshFilter>().sharedMesh = mesh;
        MeshRenderer renderer = windows.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
    }

    private void Update()
    {
        if (litWindowMaterial == null) return;
        float night = 1f - SceneLighting.CurrentDaylight;
        if (Mathf.Approximately(night, appliedNight)) return;
        appliedNight = night;
        litWindowMaterial.SetColor("_EmissionColor", new Color(1f, 0.75f, 0.38f) * (night * 3f));
        if (night > 0f) litWindowMaterial.EnableKeyword("_EMISSION");
        else litWindowMaterial.DisableKeyword("_EMISSION");
    }

    private void CreateStreetLights(Collider ground)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null) shader = Shader.Find("Standard");
        if (shader == null) return;
        Color lightColor = new Color(1f, 0.8f, 0.55f);
        lampMaterial = new Material(shader) { color = lightColor };
        lampMaterial.EnableKeyword("_EMISSION");
        lampMaterial.SetColor("_EmissionColor", lightColor * 8f);

        GameObject root = new GameObject("Northern Town Street Lights");
        SceneManager.MoveGameObjectToScene(root, gameObject.scene);
        // Floating glow cubes run down the centre line of every street.
        const float spacing = 56f;
        const float height = 16f;
        int index = 0;
        for (int blockZ = 0; blockZ < BlocksZ; blockZ++)
        for (int road = 0; road < 2; road++)
        {
            float z = FirstRowZ + blockZ * BlockPitchZ + (road == 0 ? 41f : 105f);
            for (float x = FirstColumnX; x <= FirstColumnX + (BlocksX - 1) * BlockPitchX + 60f; x += spacing)
                CreateGlowCube(root.transform, ground, new Vector3(x, 0f, z), height, ++index);
        }
        for (int blockX = 0; blockX < BlocksX - 1; blockX++)
        {
            float x = FirstColumnX + blockX * BlockPitchX + 75.25f;
            for (float z = FirstRowZ - 7f; z <= FirstRowZ + (BlocksZ - 1) * BlockPitchZ + 89f; z += spacing)
                CreateGlowCube(root.transform, ground, new Vector3(x, 0f, z), height, ++index);
        }
    }

    private void CreateGlowCube(Transform parent, Collider ground, Vector3 position, float height, int index)
    {
        if (HousingStructure.OverlapsProtectedPad(position, Quaternion.identity, Vector2.one * 2f)
            || !ground.Raycast(new Ray(position + Vector3.up * 100f, Vector3.down), out RaycastHit hit, 200f)
            || OverlapsStructure(hit.point + Vector3.up * 8f, new Vector3(2f, 7f, 2f), Quaternion.identity, ground))
            return;

        GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
        cube.name = "Street Glow Cube " + index;
        cube.transform.SetParent(parent, true);
        cube.transform.position = hit.point + Vector3.up * height;
        cube.transform.rotation = Quaternion.Euler(0f, 45f, 0f);
        cube.transform.localScale = Vector3.one * 2f;
        Collider cubeCollider = cube.GetComponent<Collider>();
        cubeCollider.enabled = false;
        Destroy(cubeCollider);
        Renderer cubeRenderer = cube.GetComponent<Renderer>();
        cubeRenderer.sharedMaterial = lampMaterial;
        cubeRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

        if (index % 2 != 0) return;
        Light light = cube.AddComponent<Light>();
        light.type = LightType.Point;
        light.color = new Color(1f, 0.8f, 0.55f);
        light.range = 45f;
        light.intensity = 500f;
        light.shadows = LightShadows.None;
    }

    private void OnDestroy()
    {
        if (districtMaterials != null)
            foreach (Material material in districtMaterials)
                if (material != null) Destroy(material);
        if (doorMaterial != null) Destroy(doorMaterial);
        if (lampMaterial != null) Destroy(lampMaterial);
        if (litWindowMaterial != null) Destroy(litWindowMaterial);
        if (darkWindowMaterial != null) Destroy(darkWindowMaterial);
        foreach (Mesh mesh in windowMeshes)
            if (mesh != null) Destroy(mesh);
    }

    private static ulong CreateFloorTileMask(FloorPlan floorPlan)
    {
        string[] rows;
        switch (floorPlan)
        {
            case FloorPlan.CantinaCross:
                rows = new[] { "..####..", "..####..", "########", "########",
                    "########", "########", "..####..", "..####.." };
                break;
            case FloorPlan.MedicalT:
                rows = new[] { "..####..", "..####..", "..####..", "########",
                    "########", "########", "########", "########" };
                break;
            case FloorPlan.BankOctagon:
                rows = new[] { "..####..", ".######.", "########", "########",
                    "########", "########", ".######.", "..####.." };
                break;
            case FloorPlan.BazaarL:
                rows = new[] { "########", "########", "#####...", "#####...",
                    "#####...", "#####...", "#####...", "#####..." };
                break;
            default:
                rows = new[] { "##....##", "##....##", "########", "########",
                    "##....##", "..####..", "..####..", "..####.." };
                break;
        }

        ulong mask = 0;
        for (int z = 0; z < rows.Length; z++)
            for (int x = 0; x < rows[z].Length; x++)
                if (rows[z][x] == '#') mask |= 1UL << (z * HousingStructure.FloorGridSize + x);
        return mask;
    }
}
