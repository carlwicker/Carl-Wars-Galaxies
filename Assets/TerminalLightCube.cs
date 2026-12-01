using UnityEngine;

internal static class TerminalLightCube
{
    private const float HeightOffset = 2f;
    private const float CubeSize = 0.6f;

    internal static void PositionNameplate(Transform nameplate, Vector3 terminalPosition)
    {
        nameplate.position = terminalPosition + Vector3.up * (HeightOffset + CubeSize * 0.5f + 0.5f);
    }

    internal static Material Create(Transform parent, Vector3 position, string name)
    {
        return Create(parent, position, name, out _);
    }

    internal static Material Create(Transform parent, Vector3 position, string name, out GameObject cube)
    {
        return Create(parent, position, name, out cube, false);
    }

    internal static Material Create(Transform parent, Vector3 position, string name, bool combatTarget)
    {
        return Create(parent, position, name, out _, combatTarget);
    }

    internal static Material Create(Transform parent, Vector3 position, string name, out GameObject cube,
        bool combatTarget)
    {
        cube = null;
        Color color = new Color(1f, 0.65f, 0.1f);
        Material material = RuntimeGlowMaterial.Create(color, new Color(5f, 2.5f, 0.2f));
        if (material == null) return null;

        cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
        cube.name = name;
        cube.transform.SetParent(parent, false);
        cube.transform.position = position + Vector3.up * HeightOffset;
        cube.transform.localScale = Vector3.one * CubeSize;
        Collider collider = cube.GetComponent<Collider>();
        if (combatTarget) collider.isTrigger = true;
        else
        {
            collider.enabled = false;
            Object.Destroy(collider);
        }
        cube.GetComponent<Renderer>().sharedMaterial = material;

        Light light = cube.AddComponent<Light>();
        light.type = LightType.Point;
        light.color = color;
        light.intensity = 5f;
        light.range = 10f;
        cube.AddComponent<TerminalLightFlicker>();
        if (combatTarget) TerminalCombatTarget.Create(cube, name, null, true);
        return material;
    }
}
