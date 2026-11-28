using UnityEngine;

public sealed class StreetLights : MonoBehaviour
{
    [SerializeField] private Collider ground;
    [SerializeField] private BoxCollider largeBuilding;
    [SerializeField] private Transform northernTown;
    [SerializeField] private Transform garageBuildings;
    [SerializeField] private GarageTerminal garage;

    private static readonly Vector2[] Positions =
    {
        new Vector2(-14f, -12f),
        new Vector2(14f, -12f),
        new Vector2(-14f, 14f),
        new Vector2(14f, 14f)
    };

    private Material lampMaterial;
    private bool buildingLightsPlaced;

    private void Start()
    {
        if (ground == null || largeBuilding == null || northernTown == null)
        {
            Debug.LogError("Street lights require the ground, large building, and Northern Town.", this);
            return;
        }

        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null)
        {
            Debug.LogError("Cannot create street lights without the URP Lit shader.", this);
            return;
        }

        Color lightColor = new Color(1f, 0.8f, 0.55f);
        lampMaterial = new Material(shader) { color = lightColor };
        lampMaterial.EnableKeyword("_EMISSION");
        lampMaterial.SetColor("_EmissionColor", lightColor * 8f);

        foreach (Vector2 offset in Positions)
            CreateStreetLight(transform.TransformPoint(new Vector3(offset.x, 0f, offset.y)), transform);
    }

    private void LateUpdate()
    {
        if (buildingLightsPlaced || lampMaterial == null) return;
        buildingLightsPlaced = true;
        Physics.SyncTransforms();
        CreateBuildingLights(largeBuilding, largeBuilding.name);
        if (northernTown.childCount == 0)
        {
            Debug.LogError("Cannot place street lights: Northern Town has no buildings.", this);
            return;
        }

        CreateBuildingGroupLights(northernTown);

        if (garageBuildings == null || garage == null)
        {
            Debug.LogError("Cannot place garage street lights: garage or buildings are not assigned.", this);
            return;
        }
        if (garageBuildings.childCount == 0)
            Debug.LogError("Cannot place garage street lights: garage has no buildings.", this);
        CreateBuildingGroupLights(garageBuildings);
        GameObject terminalLights = new GameObject("Garage Terminal Street Lights");
        terminalLights.transform.SetParent(transform, false);
        CreateStreetLight(garage.TerminalPosition - garage.transform.right * 3f, terminalLights.transform);
        CreateStreetLight(garage.TerminalPosition + garage.transform.right * 3f, terminalLights.transform);
    }

    private void CreateBuildingGroupLights(Transform buildings)
    {
        foreach (Transform building in buildings)
        {
            Transform body = building.Find("Building");
            BoxCollider collider = body != null ? body.GetComponent<BoxCollider>() : null;
            if (collider == null)
                Debug.LogError($"Cannot place street lights around {building.name}: building collider not found.", this);
            else
                CreateBuildingLights(collider, building.name);
        }
    }

    private void CreateBuildingLights(BoxCollider building, string buildingName)
    {
        Bounds bounds = building.bounds;
        GameObject group = new GameObject(buildingName + " Street Lights");
        group.transform.SetParent(transform, false);
        Vector3 center = bounds.center;
        const float clearance = 2f;
        CreateStreetLight(center + Vector3.left * (bounds.extents.x + clearance), group.transform);
        CreateStreetLight(center + Vector3.right * (bounds.extents.x + clearance), group.transform);
        CreateStreetLight(center + Vector3.forward * (bounds.extents.z + clearance), group.transform);
        CreateStreetLight(center + Vector3.back * (bounds.extents.z + clearance), group.transform);
    }

    private void CreateStreetLight(Vector3 position, Transform parent)
    {
        if (!ground.Raycast(new Ray(position + Vector3.up * 100f, Vector3.down), out RaycastHit hit, 200f))
        {
            Debug.LogError($"Could not place street light at {position}: ground not found.", this);
            return;
        }

        GameObject lamp = GameObject.CreatePrimitive(PrimitiveType.Cube);
        lamp.name = "Street Light";
        lamp.transform.SetParent(parent, true);
        lamp.transform.position = hit.point + Vector3.up * 10f;
        lamp.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
        lamp.transform.localScale = Vector3.one;
        Collider lampCollider = lamp.GetComponent<Collider>();
        lampCollider.enabled = false;
        Destroy(lampCollider);

        Renderer lampRenderer = lamp.GetComponent<Renderer>();
        lampRenderer.sharedMaterial = lampMaterial;
        lampRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

        Light light = lamp.AddComponent<Light>();
        light.type = LightType.Spot;
        light.color = new Color(1f, 0.8f, 0.55f);
        light.range = 18f;
        light.spotAngle = 90f;
        light.intensity = 1000f;
        light.shadows = LightShadows.None;
    }

    private void OnDestroy()
    {
        if (lampMaterial != null) Destroy(lampMaterial);
    }
}
