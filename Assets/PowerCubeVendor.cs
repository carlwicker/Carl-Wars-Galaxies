using TMPro;
using UnityEngine;

public sealed class PowerCubeVendor : MonoBehaviour
{
    private Material terminalLightMaterial;

    public bool CanInteract(Vector3 playerPosition)
    {
        return isActiveAndEnabled
            && PlayerInteraction.IsWithinItemInteractionRange(playerPosition, transform.position);
    }

    private void Awake()
    {
        GameObject body = GameObject.CreatePrimitive(PrimitiveType.Cube);
        body.name = "Power cube terminal body";
        body.transform.SetParent(transform, false);
        body.transform.localPosition = Vector3.up;
        body.transform.localScale = new Vector3(1.2f, 2f, 0.8f);
        body.GetComponent<Renderer>().material.color = Color.gray;
        terminalLightMaterial = TerminalLightCube.Create(transform, body.transform.position, "Power cube terminal light cube");

        GameObject display = GameObject.CreatePrimitive(PrimitiveType.Cube);
        display.name = "Power cube display";
        display.transform.SetParent(transform, false);
        display.transform.localPosition = new Vector3(0f, 1.25f, 0.42f);
        display.transform.localScale = new Vector3(0.6f, 0.6f, 0.08f);
        display.GetComponent<Renderer>().material.color = new Color(0.2f, 0.8f, 1f);
        Collider displayCollider = display.GetComponent<Collider>();
        displayCollider.enabled = false;
        Destroy(displayCollider);

        GameObject label = new GameObject("Power cube terminal nameplate");
        label.transform.SetParent(transform, false);
        label.transform.localPosition = Vector3.up * 2.5f;
        label.transform.localScale = Vector3.one * 0.08f;
        TextMeshPro text = label.AddComponent<TextMeshPro>();
        text.font = TMP_Settings.defaultFontAsset;
        text.fontSize = 32;
        text.alignment = TextAlignmentOptions.Center;
        text.rectTransform.sizeDelta = new Vector2(20, 3);
        text.text = "Power Cube Terminal";
        label.AddComponent<UnifiedNameplate>();
        label.AddComponent<LookAtCamera>();
    }

    private void OnDestroy()
    {
        if (terminalLightMaterial != null) Destroy(terminalLightMaterial);
    }
}
