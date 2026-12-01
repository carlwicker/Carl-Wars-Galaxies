using System;
using TMPro;
using Unity.Netcode;
using UnityEngine;

[RequireComponent(typeof(NetworkObject))]
public sealed class ShuttlePort : NetworkBehaviour
{
    internal const float LandingStrobeSize = 0.6f;
    private const float TileSize = ScheduledShuttle.HullLength + 5f;
    private const int TileSegments = 40;
    private const float StrobeOffset = (TileSize - LandingStrobeSize) * 0.5f;
    [SerializeField, Range(0, 1)] private int portIndex;
    [SerializeField] private string portName = "Shuttleport";

    private Collider ground;
    private Mesh tileMesh;
    private Material tileMaterial;
    private Material terminalLightMaterial;
    private Material terminalScreenMaterial;
    private TerminalCombatTarget terminalCombatTarget;
    private Material strobeMaterial;
    private readonly Light[] landingStrobes = new Light[4];
    private bool strobesLit;
    private Color strobeColor = Color.white;
    private readonly LandingPenaltyTracker landingPenalties = new LandingPenaltyTracker();
    private Func<Vehicle, int> findUnauthorizedPad;

    public int PortIndex => portIndex;
    public string PortName => portName;
    public Vector3 TerminalPosition => transform.TransformPoint(0f, 0f, -18f);
    internal static Rect GroundFootprint => Rect.MinMaxRect(-TileSize * 0.5f, -20f,
        TileSize * 0.5f, TileSize * 0.5f);

    public bool CanInteract(Vector3 position)
    {
        return isActiveAndEnabled && terminalCombatTarget != null && terminalCombatTarget.IsAvailable
            && PlayerInteraction.IsWithinItemInteractionRange(position, TerminalPosition);
    }

    private void Start()
    {
        findUnauthorizedPad = FindUnauthorizedPad;
        UnevenGround terrain = FindAnyObjectByType<UnevenGround>();
        ground = terrain != null ? terrain.GetComponent<Collider>() : null;
        if (ground == null)
        {
            Debug.LogError("Shuttleport cannot find terrain.", this);
            return;
        }

        CreateTile();
        CreateTerminal();
        CreateLandingStrobes();
    }

    private void Update()
    {
        double clock = IsSpawned && NetworkManager != null ? NetworkManager.ServerTime.Time : Time.time;
        UpdateLandingStrobes(HasPlayerVehicleOverPad(), clock);
        if (IsServer && IsSpawned && ground != null)
            landingPenalties.Update(NetworkManager, clock, findUnauthorizedPad);
    }

    public override void OnNetworkDespawn()
    {
        landingPenalties.Clear();
    }

    private int FindUnauthorizedPad(Vehicle ship)
    {
        return IsShipOverPad(ship.transform.position) ? 0 : -1;
    }

    internal bool IsShipOverPad(Vector3 position)
    {
        return IsOverPad(transform.InverseTransformPoint(position), TileSize * 0.5f);
    }

    private bool HasPlayerVehicleOverPad()
    {
        NetworkManager manager = NetworkManager.Singleton;
        if (manager == null || !manager.IsListening || manager.SpawnManager == null) return false;
        foreach (NetworkObject networkObject in manager.SpawnManager.SpawnedObjectsList)
        {
            Vehicle vehicle = networkObject.GetComponent<Vehicle>();
            if (IsPlayerVehicleOverPad(vehicle)) return true;
        }
        return false;
    }

    private bool IsPlayerVehicleOverPad(Vehicle vehicle)
    {
        return vehicle != null && vehicle.IsReady && IsShipOverPad(vehicle.transform.position);
    }

    public bool TryGetLandingPosition(out Vector3 position)
    {
        position = transform.position;
        if (ground == null)
        {
            UnevenGround terrain = FindAnyObjectByType<UnevenGround>();
            ground = terrain != null ? terrain.GetComponent<Collider>() : null;
        }

        if (ground == null || !TryGroundHeight(position, out float height)) return false;
        position.y = height;
        return true;
    }

    private void CreateTile()
    {
        GameObject tile = new GameObject($"{portName} Tile");
        tile.layer = 2;
        tile.transform.SetParent(transform, false);
        MeshFilter filter = tile.AddComponent<MeshFilter>();
        MeshRenderer renderer = tile.AddComponent<MeshRenderer>();
        int verticesPerSide = TileSegments + 1;
        Vector3[] vertices = new Vector3[verticesPerSide * verticesPerSide];
        int[] triangles = new int[TileSegments * TileSegments * 6];

        for (int z = 0; z <= TileSegments; z++)
        for (int x = 0; x <= TileSegments; x++)
        {
            Vector3 point = transform.TransformPoint(
                -TileSize * 0.5f + TileSize * x / TileSegments,
                0f,
                -TileSize * 0.5f + TileSize * z / TileSegments);
            if (!TryGroundHeight(point, out float height))
            {
                Debug.LogError($"{portName} tile extends beyond the terrain.", this);
                Destroy(tile);
                return;
            }
            point.y = height + 0.08f;
            vertices[z * verticesPerSide + x] = transform.InverseTransformPoint(point);
        }

        int index = 0;
        for (int z = 0; z < TileSegments; z++)
        for (int x = 0; x < TileSegments; x++)
        {
            int a = z * verticesPerSide + x;
            int b = a + verticesPerSide;
            triangles[index++] = a;
            triangles[index++] = b;
            triangles[index++] = a + 1;
            triangles[index++] = a + 1;
            triangles[index++] = b;
            triangles[index++] = b + 1;
        }

        tileMesh = new Mesh { name = $"{portName} Tile Mesh" };
        tileMesh.vertices = vertices;
        tileMesh.triangles = triangles;
        tileMesh.RecalculateNormals();
        filter.sharedMesh = tileMesh;
        Color color = portIndex == 0 ? new Color(0.08f, 0.28f, 0.5f) : new Color(0.45f, 0.2f, 0.05f);
        tileMaterial = RuntimeGlowMaterial.Create(color, Color.black);
        if (tileMaterial == null)
        {
            Destroy(tile);
            return;
        }
        renderer.sharedMaterial = tileMaterial;
    }

    private void CreateTerminal()
    {
        GameObject terminal = GameObject.CreatePrimitive(PrimitiveType.Cube);
        terminal.name = $"{portName} Ticket Terminal";
        terminal.transform.SetParent(transform, false);
        Vector3 position = TerminalPosition;
        if (TryGroundHeight(position, out float height)) position.y = height;
        terminal.transform.position = position + Vector3.up;
        terminal.transform.localScale = new Vector3(1.2f, 2f, 0.8f);
        TerminalScreen.ApplyBodyMaterial(terminal.GetComponent<Renderer>());
        terminalScreenMaterial = TerminalScreen.Create(terminal.transform);
        terminalLightMaterial = TerminalLightCube.Create(transform, terminal.transform.position,
            "Shuttle terminal light cube", out GameObject light, true);

        GameObject label = new GameObject("Shuttle Ticket Terminal Nameplate");
        label.transform.SetParent(terminal.transform, false);
        TerminalLightCube.PositionNameplate(label.transform, terminal.transform.position);
        label.transform.localScale = new Vector3(0.07f, 0.04f, 0.1f);
        TextMeshPro text = label.AddComponent<TextMeshPro>();
        text.font = TMP_Settings.defaultFontAsset;
        text.fontSize = 32;
        text.alignment = TextAlignmentOptions.Center;
        text.rectTransform.sizeDelta = new Vector2(20, 3);
        text.text = $"{portName} Tickets";
        label.AddComponent<UnifiedNameplate>();
        label.AddComponent<LookAtCamera>();
        terminalCombatTarget = TerminalCombatTarget.Create(terminal, $"{portName} Tickets", light);
    }

    private void CreateLandingStrobes()
    {
        strobeMaterial = CreateStrobeMaterial();
        if (strobeMaterial == null) return;

        int index = 0;
        for (int x = -1; x <= 1; x += 2)
        for (int z = -1; z <= 1; z += 2)
        {
            Vector3 position = transform.TransformPoint(x * StrobeOffset, 0f, z * StrobeOffset);
            if (!TryGroundHeight(position, out float height))
            {
                Debug.LogError($"{portName} cannot find ground for a landing strobe.", this);
                index++;
                continue;
            }
            landingStrobes[index] = CreateLandingStrobe(transform,
                new Vector3(position.x, height + 0.125f, position.z), strobeMaterial, index + 1);
            index++;
        }
    }

    internal static Material CreateStrobeMaterial()
    {
        Material material = RuntimeGlowMaterial.Create(new Color(0.35f, 0.35f, 0.35f), Color.white * 8f);
        if (material != null) material.SetColor("_EmissionColor", Color.black);
        return material;
    }

    internal static Light CreateLandingStrobe(Transform parent, Vector3 groundPosition, Material material, int index)
    {
        GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
        cube.name = $"Landing Strobe {index}";
        cube.transform.SetParent(parent, false);
        cube.transform.position = groundPosition;
        Vector3 worldParentScale = parent.lossyScale;
        cube.transform.localScale = new Vector3(
            worldParentScale.x > 0f ? 0.25f / worldParentScale.x : 0.25f,
            worldParentScale.y > 0f ? 0.25f / worldParentScale.y : 0.25f,
            worldParentScale.z > 0f ? 0.25f / worldParentScale.z : 0.25f);
        Collider cubeCollider = cube.GetComponent<Collider>();
        cubeCollider.enabled = false;
        Destroy(cubeCollider);
        cube.GetComponent<Renderer>().sharedMaterial = material;
        Light light = cube.AddComponent<Light>();
        light.type = LightType.Point;
        light.color = Color.white;
        light.intensity = 8f;
        light.range = 12f;
        light.shadows = LightShadows.None;
        light.enabled = false;
        return light;
    }

    internal static bool IsOverPad(Vector3 localPosition, float halfSize)
    {
        return Mathf.Abs(localPosition.x) <= halfSize && Mathf.Abs(localPosition.z) <= halfSize;
    }

    internal static bool StrobesShouldBeLit(double clock)
    {
        float phase = Mathf.Repeat((float)clock, 1.4f);
        return phase < 0.22f || (phase >= 0.38f && phase < 0.6f);
    }

    internal static void SetStrobes(Material material, Light[] lights, bool lit, Color color)
    {
        material.SetColor("_EmissionColor", lit ? color * 8f : Color.black);
        foreach (Light light in lights)
            if (light != null)
            {
                light.color = color;
                light.enabled = lit;
            }
    }

    private void UpdateLandingStrobes(bool playerVehicleOverPad, double clock)
    {
        if (strobeMaterial == null) return;
        bool lit = StrobesShouldBeLit(clock);
        Color color = playerVehicleOverPad ? Color.red : Color.white;
        if (lit == strobesLit && color == strobeColor) return;
        strobesLit = lit;
        strobeColor = color;
        SetStrobes(strobeMaterial, landingStrobes, lit, color);
    }

    private bool TryGroundHeight(Vector3 position, out float height)
    {
        if (ground != null && ground.Raycast(
            new Ray(position + Vector3.up * 100f, Vector3.down), out RaycastHit hit, 200f))
        {
            height = hit.point.y;
            return true;
        }

        height = 0f;
        return false;
    }

    public override void OnDestroy()
    {
        if (tileMesh != null) Destroy(tileMesh);
        if (tileMaterial != null) Destroy(tileMaterial);
        if (terminalLightMaterial != null) Destroy(terminalLightMaterial);
        if (terminalScreenMaterial != null) Destroy(terminalScreenMaterial);
        if (strobeMaterial != null) Destroy(strobeMaterial);
        base.OnDestroy();
    }
}
