using TMPro;
using UnityEngine;

public sealed class NorthernTown : MonoBehaviour
{
    private struct Building
    {
        public string Name;
        public Vector3 Position;
        public Vector3 Size;
        public Color Color;

        public Building(string name, Vector3 position, Vector3 size, Color color)
        {
            Name = name;
            Position = position;
            Size = size;
            Color = color;
        }
    }

    private static readonly Building[] Buildings =
    {
        new Building("Mos Vela Cantina", new Vector3(-20f, 0f, -18f), new Vector3(15f, 8f, 12f), new Color(0.65f, 0.48f, 0.32f)),
        new Building("Galactic Bazaar", new Vector3(20f, 0f, -18f), new Vector3(18f, 9f, 13f), new Color(0.62f, 0.57f, 0.46f)),
        new Building("Medical Center", new Vector3(-22f, 0f, 3f), new Vector3(14f, 11f, 14f), new Color(0.65f, 0.68f, 0.65f)),
        new Building("Droid Engineering Workshop", new Vector3(22f, 0f, 3f), new Vector3(16f, 10f, 14f), new Color(0.42f, 0.48f, 0.51f)),
        new Building("Starport Control", new Vector3(-20f, 0f, 24f), new Vector3(12f, 17f, 12f), new Color(0.53f, 0.55f, 0.57f)),
        new Building("Galactic Bank", new Vector3(20f, 0f, 24f), new Vector3(14f, 12f, 12f), new Color(0.57f, 0.49f, 0.39f))
    };

    private void Start()
    {
        UnevenGround ground = FindAnyObjectByType<UnevenGround>();
        Collider groundCollider = ground != null ? ground.GetComponent<Collider>() : null;
        if (groundCollider == null)
        {
            Debug.LogError("Northern Town requires an uneven ground collider.", this);
            return;
        }

        foreach (Building building in Buildings)
        {
            Vector3 position = transform.TransformPoint(building.Position);
            if (!groundCollider.Raycast(new Ray(position + Vector3.up * 100f, Vector3.down), out RaycastHit hit, 200f))
            {
                Debug.LogError($"Could not place {building.Name} on the ground.", this);
                continue;
            }

            GameObject root = new GameObject(building.Name);
            root.transform.SetParent(transform, true);
            root.transform.position = hit.point;

            // Extend the foundation below the terrain's full height variation.
            float foundation = 2f;
            GameObject body = GameObject.CreatePrimitive(PrimitiveType.Cube);
            body.name = "Building";
            body.transform.SetParent(root.transform, false);
            body.transform.localPosition = Vector3.up * ((building.Size.y - foundation) * 0.5f);
            body.transform.localScale = new Vector3(building.Size.x, building.Size.y + foundation, building.Size.z);
            body.GetComponent<Renderer>().material.color = building.Color;

            GameObject roof = GameObject.CreatePrimitive(PrimitiveType.Cube);
            roof.name = "Roof block";
            roof.transform.SetParent(root.transform, false);
            roof.transform.localPosition = Vector3.up * (building.Size.y + 1f);
            roof.transform.localScale = new Vector3(building.Size.x * 0.6f, 2f, building.Size.z * 0.6f);
            roof.GetComponent<Renderer>().material.color = building.Color * 0.8f;

            GameObject label = new GameObject("Building nameplate");
            label.transform.SetParent(root.transform, false);
            label.transform.localPosition = Vector3.up * (building.Size.y + 4f);
            label.transform.localScale = Vector3.one * 0.12f;
            TextMeshPro text = label.AddComponent<TextMeshPro>();
            text.font = TMP_Settings.defaultFontAsset;
            text.fontSize = 32f;
            text.alignment = TextAlignmentOptions.Center;
            text.rectTransform.sizeDelta = new Vector2(100f, 4f);
            text.text = building.Name;
            label.AddComponent<UnifiedNameplate>();
            label.AddComponent<LookAtCamera>();
        }
    }
}
