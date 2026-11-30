using UnityEngine;
using UnityEngine.Rendering;

[RequireComponent(typeof(MeshFilter), typeof(MeshCollider))]
public sealed class UnevenGround : MonoBehaviour
{
    [SerializeField, Range(16, 256)] private int gridResolution = 256;
    [SerializeField, Range(1, 2)] private int sizeMultiplier = 1;

    private Mesh generatedMesh;

    private void Awake()
    {
        GenerateGroundMesh();
    }

    private void OnDestroy()
    {
        if (generatedMesh == null) return;

        if (Application.isPlaying)
        {
            Destroy(generatedMesh);
        }
        else
        {
            DestroyImmediate(generatedMesh);
        }
    }

    private void GenerateGroundMesh()
    {
        int multiplier = Mathf.Clamp(sizeMultiplier, 1, 2);
        int resolution = Mathf.Clamp(gridResolution, 16, 256) * multiplier;
        int verticesPerSide = resolution + 1;
        int vertexCount = verticesPerSide * verticesPerSide;
        Vector3[] vertices = new Vector3[vertexCount];
        Vector2[] uvs = new Vector2[vertexCount];
        int[] triangles = new int[resolution * resolution * 6];

        for (int z = 0; z < verticesPerSide; z++)
        {
            for (int x = 0; x < verticesPerSide; x++)
            {
                int index = z * verticesPerSide + x;
                float localX = -5f * multiplier + 10f * multiplier * x / resolution;
                float localZ = -5f * multiplier + 10f * multiplier * z / resolution;
                vertices[index] = new Vector3(localX, 0f, localZ);
                uvs[index] = new Vector2((localX + 5f) / 10f, (localZ + 5f) / 10f);
            }
        }

        int triangleIndex = 0;
        for (int z = 0; z < resolution; z++)
        {
            for (int x = 0; x < resolution; x++)
            {
                int bottomLeft = z * verticesPerSide + x;
                int topLeft = bottomLeft + verticesPerSide;
                int bottomRight = bottomLeft + 1;
                int topRight = topLeft + 1;

                triangles[triangleIndex++] = bottomLeft;
                triangles[triangleIndex++] = topLeft;
                triangles[triangleIndex++] = bottomRight;
                triangles[triangleIndex++] = bottomRight;
                triangles[triangleIndex++] = topLeft;
                triangles[triangleIndex++] = topRight;
            }
        }

        generatedMesh = new Mesh { name = "Generated Flat Ground" };
        if (vertexCount > 65535)
        {
            generatedMesh.indexFormat = IndexFormat.UInt32;
        }

        generatedMesh.vertices = vertices;
        generatedMesh.uv = uvs;
        generatedMesh.triangles = triangles;
        generatedMesh.RecalculateNormals();
        generatedMesh.RecalculateBounds();

        GetComponent<MeshFilter>().sharedMesh = generatedMesh;
        MeshCollider groundCollider = GetComponent<MeshCollider>();
        groundCollider.sharedMesh = null;
        groundCollider.sharedMesh = generatedMesh;
    }
}
