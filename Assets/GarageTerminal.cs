using System;
using System.IO;
using TMPro;
using Unity.Netcode;
using UnityEngine;

[RequireComponent(typeof(NetworkObject))]
public sealed class GarageTerminal : NetworkBehaviour
{
    public static readonly string[] VehicleAssets =
        { "m68", "hover_airspeeder", "big_droid", "hm77", "m86", "scout_speeder", "cargo_hauler" };
    public static readonly string[] VehicleNames =
        { "M-68", "Airspeeder", "HT-77 Heavy Transport", "HM-77", "M86 Landspeeder", "Scout Speeder", "Cargo Hauler" };
    public static readonly string[] StarshipAssets = { "starship_scout", "starship_freighter", "starship_interceptor", "starship_destroyer" };
    public static readonly string[] StarshipNames = { "Starship Scout", "Starship Freighter", "Starship Interceptor", "Destroyer" };
    public float Width => starport ? 100f : 50f;
    private float Length => starport ? 100f : 20f;
    [SerializeField] private GameObject vehiclePrefab;
    [SerializeField] private bool repairGarage;
    [SerializeField] private bool starport;
    private Collider ground;
    private Mesh tileMesh;
    private Material tileMaterial;
    private Material terminalLightMaterial;

    public Vector3 TerminalPosition => transform.TransformPoint(0f, 0f, starport ? -52f : -12f);
    public Vector3 MissionTerminalPosition => transform.TransformPoint(4f, 0f, -12f);
    public bool IsRepairGarage => repairGarage;
    public bool IsStarport => starport;
    public bool CanInteract(Vector3 position) =>
        !repairGarage && isActiveAndEnabled
        && PlayerInteraction.IsWithinItemInteractionRange(position, TerminalPosition);
    public bool CanInteractWithMissionTerminal(Vector3 position) =>
        !repairGarage && !starport && isActiveAndEnabled
        && PlayerInteraction.IsWithinItemInteractionRange(position, MissionTerminalPosition);

    private void Start()
    {
        UnevenGround terrain = FindAnyObjectByType<UnevenGround>();
        ground = terrain != null ? terrain.GetComponent<Collider>() : null;
        if (ground == null)
        {
            Debug.LogError("Garage cannot find terrain.", this);
            return;
        }

        GameObject tile = new GameObject(starport ? "Starport tile" : repairGarage ? "Green repair garage tile" : "Blue garage tile");
        tile.layer = 2;
        tile.transform.SetParent(transform, false);
        MeshFilter filter = tile.AddComponent<MeshFilter>();
        MeshRenderer renderer = tile.AddComponent<MeshRenderer>();
        int columns = starport ? 200 : 100;
        int rows = starport ? 200 : 40;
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
                return;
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
        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null) shader = Shader.Find("Standard");
        if (shader == null)
        {
            Debug.LogError("Garage tile shader is unavailable.", this);
            return;
        }
        Color tileColor = starport ? new Color(0.12f, 0.08f, 0.01f)
            : repairGarage ? new Color(0.01f, 0.12f, 0.02f) : new Color(0.01f, 0.04f, 0.12f);
        Color glowColor = starport ? new Color(12f, 5f, 0.08f)
            : repairGarage ? new Color(0.08f, 12f, 0.12f) : new Color(0.08f, 0.35f, 12f);
        tileMaterial = new Material(shader) { color = tileColor };
        tileMaterial.EnableKeyword("_EMISSION");
        tileMaterial.SetColor("_EmissionColor", glowColor);
        renderer.sharedMaterial = tileMaterial;

        ParticleSystem particles = WorldItemSpawner.CreateGlowParticles(tile.transform, "Garage radioactive particles", glowColor);
        ParticleSystem.MainModule particleMain = particles.main;
        particleMain.startLifetime = 2.5f;
        particleMain.startSpeed = 0f;
        particleMain.maxParticles = 300;
        ParticleSystem.EmissionModule particleEmission = particles.emission;
        particleEmission.rateOverTime = 120f;
        ParticleSystem.ShapeModule particleShape = particles.shape;
        particleShape.shapeType = ParticleSystemShapeType.MeshRenderer;
        particleShape.meshRenderer = renderer;
        ParticleSystem.VelocityOverLifetimeModule particleVelocity = particles.velocityOverLifetime;
        particleVelocity.space = ParticleSystemSimulationSpace.World;
        particleVelocity.x = new ParticleSystem.MinMaxCurve(0f, 0f);
        particleVelocity.y = new ParticleSystem.MinMaxCurve(1.4f, 1.95f);
        particleVelocity.z = new ParticleSystem.MinMaxCurve(0f, 0f);
        particleVelocity.enabled = true;
        ParticleSystem.ColorOverLifetimeModule particleFade = particles.colorOverLifetime;
        particleFade.enabled = true;
        Gradient fade = new Gradient();
        fade.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
        particleFade.color = new ParticleSystem.MinMaxGradient(fade);

        for (int i = -1; i <= 1; i++)
        {
            GameObject glowObject = new GameObject(repairGarage ? "Garage green glow" : "Garage blue glow");
            glowObject.transform.SetParent(transform, false);
            int lightColumn = Mathf.RoundToInt((0.5f + i * 16f / Width) * columns);
            glowObject.transform.position = transform.TransformPoint(vertices[rows / 2 * (columns + 1) + lightColumn])
                + Vector3.up;
            Light glow = glowObject.AddComponent<Light>();
            glow.type = LightType.Point;
            glow.color = starport ? new Color(1f, 0.6f, 0.1f)
                : repairGarage ? new Color(0.1f, 1f, 0.15f) : new Color(0.05f, 0.35f, 1f);
            glow.intensity = 14f;
            glow.range = 10f;
            glow.shadows = LightShadows.None;
        }

        if (repairGarage) return;

        GameObject body = GameObject.CreatePrimitive(PrimitiveType.Cube);
        body.name = starport ? "Starship spawn terminal" : "Vehicle spawn terminal";
        body.transform.SetParent(transform, false);
        Vector3 terminalPosition = TerminalPosition;
        if (TryGroundHeight(terminalPosition, out float terminalHeight))
            terminalPosition.y = terminalHeight;
        body.transform.position = terminalPosition + Vector3.up;
        body.transform.localScale = new Vector3(1.2f, 2f, 0.8f);
        body.GetComponent<Renderer>().material.color = new Color(0.1f, 0.3f, 0.5f);
        GameObject label = new GameObject("Garage terminal nameplate");
        label.transform.SetParent(body.transform, false);
        label.transform.localPosition = new Vector3(0f, 0.8f, 0f);
        label.transform.localScale = new Vector3(0.07f, 0.04f, 0.1f);
        TextMeshPro text = label.AddComponent<TextMeshPro>();
        text.font = TMP_Settings.defaultFontAsset;
        text.fontSize = 32;
        text.alignment = TextAlignmentOptions.Center;
        text.rectTransform.sizeDelta = new Vector2(20, 3);
        text.text = starport ? "Starport" : "Vehicle Garage";
        label.AddComponent<UnifiedNameplate>();
        label.AddComponent<LookAtCamera>();

        if (starport)
        {
            GameObject lightCube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            lightCube.name = "Starport terminal light cube";
            lightCube.transform.SetParent(transform, false);
            lightCube.transform.position = terminalPosition + Vector3.up * 3f;
            lightCube.transform.localScale = Vector3.one * 0.6f;
            Destroy(lightCube.GetComponent<Collider>());
            terminalLightMaterial = lightCube.GetComponent<Renderer>().material;
            terminalLightMaterial.color = new Color(1f, 0.65f, 0.1f);
            terminalLightMaterial.EnableKeyword("_EMISSION");
            terminalLightMaterial.SetColor("_EmissionColor", new Color(5f, 2.5f, 0.2f));
            Light light = lightCube.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = new Color(1f, 0.65f, 0.1f);
            light.intensity = 5f;
            light.range = 10f;
            return;
        }

        GameObject mission = GameObject.CreatePrimitive(PrimitiveType.Cube);
        mission.name = "Delivery Mission Terminal";
        mission.transform.SetParent(transform, false);
        Vector3 missionPosition = MissionTerminalPosition;
        if (TryGroundHeight(missionPosition, out float missionHeight))
            missionPosition.y = missionHeight;
        mission.transform.position = missionPosition + Vector3.up;
        mission.transform.localScale = new Vector3(1.2f, 2f, 0.8f);
        mission.GetComponent<Renderer>().material.color = new Color(0.65f, 0.4f, 0.08f);
        mission.AddComponent<MissionTerminalMarker>().Garage = this;
        GameObject missionLabel = new GameObject("Mission terminal nameplate");
        missionLabel.transform.SetParent(mission.transform, false);
        missionLabel.transform.localPosition = new Vector3(0f, 0.8f, 0f);
        missionLabel.transform.localScale = new Vector3(0.07f, 0.04f, 0.1f);
        TextMeshPro missionText = missionLabel.AddComponent<TextMeshPro>();
        missionText.font = TMP_Settings.defaultFontAsset;
        missionText.fontSize = 32;
        missionText.alignment = TextAlignmentOptions.Center;
        missionText.rectTransform.sizeDelta = new Vector2(20, 3);
        missionText.text = "Delivery Missions";
        missionLabel.AddComponent<UnifiedNameplate>();
        missionLabel.AddComponent<LookAtCamera>();
    }

    public override void OnNetworkSpawn()
    {
        if (!IsServer || repairGarage || starport) return;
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

    public bool TrySpawn(int index, out string message)
    {
        message = "Could not spawn vehicle. Check the host log.";
        string[] assets = starport ? StarshipAssets : VehicleAssets;
        if (!IsServer || repairGarage || index < 0 || index >= assets.Length)
        {
            Debug.LogError("Invalid garage spawn request.", this);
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
        Vector3 position = transform.position;
        if (!TryGroundHeight(position, out float height))
        {
            Debug.LogError("Garage cannot find ground at its spawn position.", this);
            return false;
        }
        position.y = height;
        Vector3 size = asset.dimensions.ToVector3Int();
        Collider[] obstacles = Physics.OverlapBox(position + Vector3.up * (size.y * 0.5f),
            size * 0.5f, transform.rotation, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        foreach (Collider obstacle in obstacles)
            if (obstacle != ground)
            {
                message = "Garage spawn area is occupied.";
                return false;
            }
        Vehicle vehicle = Spawn("garage-" + Guid.NewGuid().ToString("N"), assetId, position);
        if (vehicle == null) return false;
        HostInventoryStore.SavedVehicle state = vehicle.CreateSave();
        try
        {
            HostInventoryStore.SaveVehicle(state);
        }
        catch (IOException e) { Debug.LogError($"Could not save spawned vehicle: {e.Message}", this); vehicle.NetworkObject.Despawn(); return false; }
        catch (UnauthorizedAccessException e) { Debug.LogError($"Could not save spawned vehicle: {e.Message}", this); vehicle.NetworkObject.Despawn(); return false; }
        catch (InvalidDataException e) { Debug.LogError($"Could not save spawned vehicle: {e.Message}", this); vehicle.NetworkObject.Despawn(); return false; }
        catch (ArgumentException e) { Debug.LogError($"Could not save spawned vehicle: {e.Message}", this); vehicle.NetworkObject.Despawn(); return false; }
        message = $"{asset.name} spawned.";
        return true;
    }

    private Vehicle Spawn(string id, string assetId, Vector3 position)
    {
        if (vehiclePrefab == null || !VehicleAssetLoader.TryGetVehicleAsset(assetId, out _))
        {
            Debug.LogError($"Garage cannot spawn vehicle '{assetId}': prefab or asset missing.", this);
            return null;
        }
        GameObject instance = Instantiate(vehiclePrefab, position, Quaternion.identity);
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
        if (tileMesh != null) Destroy(tileMesh);
        if (tileMaterial != null) Destroy(tileMaterial);
        if (terminalLightMaterial != null) Destroy(terminalLightMaterial);
        base.OnDestroy();
    }
}

public sealed class MissionTerminalMarker : MonoBehaviour
{
    public GarageTerminal Garage { get; set; }
}
