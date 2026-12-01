using TMPro;
using UnityEngine;

public sealed class PowerCubeVendor : MonoBehaviour
{
    private Material terminalLightMaterial;
    private Material screenMaterial;
    private TerminalCombatTarget combatTarget;

    public bool CanInteract(Vector3 playerPosition)
    {
        return isActiveAndEnabled && combatTarget != null && combatTarget.IsAvailable
            && PlayerInteraction.IsWithinItemInteractionRange(playerPosition, transform.position);
    }

    private void Awake()
    {
        GameObject body = GameObject.CreatePrimitive(PrimitiveType.Cube);
        body.name = "Power cube terminal body";
        body.transform.SetParent(transform, false);
        body.transform.localPosition = Vector3.up;
        body.transform.localScale = new Vector3(1.2f, 2f, 0.8f);
        TerminalScreen.ApplyBodyMaterial(body.GetComponent<Renderer>());
        terminalLightMaterial = TerminalLightCube.Create(transform, body.transform.position,
            "Power cube terminal light cube", out GameObject light, true);

        screenMaterial = TerminalScreen.Create(body.transform, "Power cube display");

        GameObject label = new GameObject("Power cube terminal nameplate");
        label.transform.SetParent(transform, false);
        TerminalLightCube.PositionNameplate(label.transform, body.transform.position);
        label.transform.localScale = Vector3.one * 0.08f;
        TextMeshPro text = label.AddComponent<TextMeshPro>();
        text.font = TMP_Settings.defaultFontAsset;
        text.fontSize = 32;
        text.alignment = TextAlignmentOptions.Center;
        text.rectTransform.sizeDelta = new Vector2(20, 3);
        text.text = "Power Cube Terminal";
        label.AddComponent<UnifiedNameplate>();
        label.AddComponent<LookAtCamera>();
        combatTarget = TerminalCombatTarget.Create(body, "Power Cube Terminal", light, label);
    }

    private void OnDestroy()
    {
        if (terminalLightMaterial != null) Destroy(terminalLightMaterial);
        if (screenMaterial != null) Destroy(screenMaterial);
    }
}

internal static class TerminalScreen
{
    private static Material bodyMaterial;

    internal static void ApplyBodyMaterial(Renderer renderer)
    {
        if (bodyMaterial == null)
            bodyMaterial = Resources.Load<Material>("TerminalBody");
        if (bodyMaterial == null)
        {
            Debug.LogError("Terminal body material Resources/TerminalBody.mat is missing.", renderer);
            return;
        }
        renderer.sharedMaterial = bodyMaterial;
    }

    internal static Material Create(Transform body, string name = "Terminal screen")
    {
        Material material = RuntimeGlowMaterial.Create(new Color(0.1f, 1f, 0.2f), new Color(0.1f, 5f, 0.2f));
        if (material == null) return null;
        GameObject display = GameObject.CreatePrimitive(PrimitiveType.Cube);
        display.name = name;
        display.transform.SetParent(body, false);
        display.transform.localPosition = new Vector3(0f, 0.125f, 0.525f);
        Vector3 bodyScale = body.localScale;
        display.transform.localScale = new Vector3(0.6f / bodyScale.x, 0.6f / bodyScale.y, 0.08f / bodyScale.z);
        display.GetComponent<Renderer>().sharedMaterial = material;
        Collider collider = display.GetComponent<Collider>();
        collider.enabled = false;
        Object.Destroy(collider);
        return material;
    }
}
