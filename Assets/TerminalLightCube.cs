using UnityEngine;

internal static class TerminalLightCube
{
    internal static Material Create(Transform parent, Vector3 position, string name)
    {
        Color color = new Color(1f, 0.65f, 0.1f);
        Material material = RuntimeGlowMaterial.Create(color, new Color(5f, 2.5f, 0.2f));
        if (material == null) return null;

        GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
        cube.name = name;
        cube.transform.SetParent(parent, false);
        cube.transform.position = position + Vector3.up * 2f;
        cube.transform.localScale = Vector3.one * 0.6f;
        Collider collider = cube.GetComponent<Collider>();
        collider.enabled = false;
        Object.Destroy(collider);
        cube.GetComponent<Renderer>().sharedMaterial = material;

        Light light = cube.AddComponent<Light>();
        light.type = LightType.Point;
        light.color = color;
        light.intensity = 5f;
        light.range = 10f;
        return material;
    }
}
