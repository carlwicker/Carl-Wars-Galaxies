using UnityEngine;

[RequireComponent(typeof(UnevenGround))]
public sealed class GroundGrid : MonoBehaviour
{
    [SerializeField] private Shader checkerShader;
    [SerializeField, Min(0.01f)] private float squareSize = 10f;
    [SerializeField] private Color colorA = new Color(0.32f, 0.36f, 0.38f, 1f);
    [SerializeField] private Color colorB = new Color(0.38f, 0.42f, 0.44f, 1f);

    private void Start()
    {
        Transform existing = transform.Find("Ground Grid");
        if (existing != null)
        {
            Destroy(existing.gameObject);
        }

        if (checkerShader == null)
        {
            Debug.LogError("Ground checkerboard shader is not assigned.", this);
            return;
        }

        MeshRenderer renderer = GetComponent<MeshRenderer>();
        Material material = new Material(checkerShader);
        material.name = "Ground Checkerboard";
        material.SetFloat("_SquareSize", Mathf.Max(0.01f, squareSize));
        material.SetColor("_ColorA", colorA);
        material.SetColor("_ColorB", colorB);
        renderer.sharedMaterial = material;
    }
}
