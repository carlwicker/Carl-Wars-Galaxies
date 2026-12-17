using UnityEngine;
using UnityEngine.SceneManagement;

public sealed class NorthernTown : MonoBehaviour
{
    private const string TargetScene = "Coronet";
    private const string RowName = "Northern Town City Buildings";
    private const float RowCenterZ = 40f;
    private const float BuildingGap = 2.5f;
    private const int MedicalTerminalTile = 27;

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
        new BuildingDefinition("coronet-city-cantina", "Cantina", new Color(0.42f, 0.16f, 0.2f),
            18f, 14f, 18f, FloorPlan.CantinaCross),
        new BuildingDefinition("coronet-city-medical", "Medical Center", new Color(0.68f, 0.72f, 0.67f),
            16f, 16f, 30f, FloorPlan.MedicalT, true),
        new BuildingDefinition("coronet-city-bank", "Bank", new Color(0.58f, 0.43f, 0.23f),
            14f, 14f, 26f, FloorPlan.BankOctagon),
        new BuildingDefinition("coronet-city-bazaar", "Bazaar", new Color(0.19f, 0.4f, 0.46f),
            22f, 14f, 20f, FloorPlan.BazaarL),
        new BuildingDefinition("coronet-city-hall", "City Hall", new Color(0.35f, 0.39f, 0.45f),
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
            Vector3 requestedPosition = new Vector3(centerX, 0f, RowCenterZ);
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
