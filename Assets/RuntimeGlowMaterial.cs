using UnityEngine;

public static class RuntimeGlowMaterial
{
    private static Material template;

    public static Material Create(Color color, Color emissionColor)
    {
        if (template == null)
        {
            template = Resources.Load<Material>("RuntimeGlow");
            if (template == null)
            {
                Debug.LogError("Runtime glow material Resources/RuntimeGlow.mat is missing.");
                return null;
            }
        }

        Material material = new Material(template) { color = color };
        if (emissionColor.maxColorComponent > 0f)
            material.EnableKeyword("_EMISSION");
        else
            material.DisableKeyword("_EMISSION");
        material.SetColor("_EmissionColor", emissionColor);
        return material;
    }
}
