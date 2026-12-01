using TMPro;
using UnityEngine;

public sealed class HousingTerminal : MonoBehaviour
{
    public const float InteractionRange = 5f;

    private static readonly int[] DeedPrices = { 0, 0, 0 };
    private static readonly int[] DailyMaintenanceCosts = { 100, 250, 500 };

    private Material terminalLightMaterial;
    private Material screenMaterial;
    private TerminalCombatTarget combatTarget;

    public static int GetDeedPrice(int size) => DeedPrices[ValidateSize(size)];
    public static int GetDailyMaintenance(int size) => DailyMaintenanceCosts[ValidateSize(size)];
    public static string GetDeedId(int size) => $"housing_deed_{GetSizeName(size).ToLowerInvariant()}";

    public static bool TryGetSizeForDeedId(string deedId, out int size)
    {
        for (int i = 0; i < DeedPrices.Length; i++)
        {
            if (deedId == GetDeedId(i))
            {
                size = i;
                return true;
            }
        }

        size = -1;
        return false;
    }

    public static string GetSizeName(int size)
    {
        switch (ValidateSize(size))
        {
            case 0: return "Small";
            case 1: return "Medium";
            default: return "Large";
        }
    }

    public static void GetDimensions(int size, out float width, out float depth, out float height)
    {
        switch (ValidateSize(size))
        {
            case 0:
                width = depth = 9f;
                height = 4.4f;
                return;
            case 1:
                width = depth = 12f;
                height = 5f;
                return;
            default:
                width = 18f;
                depth = 16f;
                height = 7f;
                return;
        }
    }

    private static int ValidateSize(int size)
    {
        if (size < 0 || size >= DeedPrices.Length)
            throw new System.ArgumentOutOfRangeException(nameof(size), "Housing size must be small, medium, or large.");
        return size;
    }

    private void Awake()
    {
        GameObject body = GameObject.CreatePrimitive(PrimitiveType.Cube);
        body.name = "Housing terminal body";
        body.transform.SetParent(transform, false);
        body.transform.localPosition = Vector3.up;
        body.transform.localScale = new Vector3(1.2f, 2f, 0.8f);
        TerminalScreen.ApplyBodyMaterial(body.GetComponent<Renderer>());
        screenMaterial = TerminalScreen.Create(body.transform);
        terminalLightMaterial = TerminalLightCube.Create(transform, body.transform.position,
            "Housing terminal light cube", out GameObject light, true);

        GameObject label = new GameObject("Housing terminal nameplate");
        label.transform.SetParent(transform, false);
        TerminalLightCube.PositionNameplate(label.transform, body.transform.position);
        label.transform.localScale = Vector3.one * 0.08f;
        TextMeshPro text = label.AddComponent<TextMeshPro>();
        text.font = TMP_Settings.defaultFontAsset;
        text.fontSize = 32;
        text.alignment = TextAlignmentOptions.Center;
        text.rectTransform.sizeDelta = new Vector2(20, 3);
        text.text = "Housing Terminal";
        label.AddComponent<UnifiedNameplate>();
        label.AddComponent<LookAtCamera>();
        combatTarget = TerminalCombatTarget.Create(body, "Housing Terminal", light, label);
    }

    public bool IsWithinRange(Vector3 position)
    {
        return combatTarget != null && combatTarget.IsAvailable
            && (position - transform.position).sqrMagnitude <= InteractionRange * InteractionRange;
    }

    private void OnDestroy()
    {
        if (terminalLightMaterial != null) Destroy(terminalLightMaterial);
        if (screenMaterial != null) Destroy(screenMaterial);
    }
}
