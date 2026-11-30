using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

[RequireComponent(typeof(MeshFilter), typeof(MeshCollider))]
public sealed class UnevenGround : MonoBehaviour
{
    [SerializeField, Range(16, 256)] private int gridResolution = 256;
    [SerializeField, Range(1, 2)] private int sizeMultiplier = 1;
    [SerializeField] private float flatAreaRadius = 0.36f;
    [SerializeField] private float transitionWidth = 0.28f;
    [SerializeField] private float heightAmplitude = 0.65f;
    [SerializeField] private float noiseScale = 1.75f;
    [SerializeField] private float noiseOffset = 3.94f;

    private Mesh generatedMesh;

    private struct FlatRegion
    {
        public Matrix4x4 WorldToLocal;
        public Rect Footprint;
    }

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
        List<FlatRegion> flatRegions = FindPortRegions();
        float cellSize = 10f * multiplier / resolution
            * Mathf.Max(transform.lossyScale.x, transform.lossyScale.z);
        float flatMargin = cellSize * 2f;
        Matrix4x4 groundToWorld = transform.localToWorldMatrix;

        for (int z = 0; z < verticesPerSide; z++)
        {
            for (int x = 0; x < verticesPerSide; x++)
            {
                int index = z * verticesPerSide + x;
                float localX = -5f * multiplier + 10f * multiplier * x / resolution;
                float localZ = -5f * multiplier + 10f * multiplier * z / resolution;
                float radius = new Vector2(localX, localZ).magnitude;
                float transition = Mathf.SmoothStep(
                    0f,
                    1f,
                    Mathf.InverseLerp(flatAreaRadius, flatAreaRadius + transitionWidth, radius));
                float broadNoise = Mathf.PerlinNoise(
                    (localX + noiseOffset) * noiseScale,
                    (localZ + noiseOffset) * noiseScale);
                float detailNoise = Mathf.PerlinNoise(
                    (localX - noiseOffset) * noiseScale * 2f,
                    (localZ + noiseOffset) * noiseScale * 2f);
                float noise = broadNoise * 0.75f + detailNoise * 0.25f;
                float height = (noise - 0.5f) * 2f * heightAmplitude * transition;
                if (flatRegions.Count > 0)
                {
                    Vector3 world = groundToWorld.MultiplyPoint3x4(new Vector3(localX, 0f, localZ));
                    foreach (FlatRegion region in flatRegions)
                    {
                        Vector3 portLocal = region.WorldToLocal.MultiplyPoint3x4(world);
                        float dx = Mathf.Max(0f, Mathf.Max(region.Footprint.xMin - portLocal.x,
                            portLocal.x - region.Footprint.xMax));
                        float dz = Mathf.Max(0f, Mathf.Max(region.Footprint.yMin - portLocal.z,
                            portLocal.z - region.Footprint.yMax));
                        float distance = Mathf.Sqrt(dx * dx + dz * dz);
                        height *= Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(flatMargin, flatMargin + 10f, distance));
                    }
                }

                vertices[index] = new Vector3(
                    localX,
                    height,
                    localZ);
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

        generatedMesh = new Mesh { name = "Generated Uneven Ground" };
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

    private List<FlatRegion> FindPortRegions()
    {
        var regions = new List<FlatRegion>();
        foreach (GarageTerminal garage in FindObjectsByType<GarageTerminal>())
        {
            if (garage.gameObject.scene != gameObject.scene || !garage.isActiveAndEnabled || !garage.IsStarport)
                continue;
            if (StarportEnvironment.TryGetGroundFootprint(out Rect footprint))
                regions.Add(new FlatRegion { WorldToLocal = garage.transform.worldToLocalMatrix, Footprint = footprint });
        }
        foreach (ShuttlePort port in FindObjectsByType<ShuttlePort>())
        {
            if (port.gameObject.scene == gameObject.scene && port.isActiveAndEnabled)
                regions.Add(new FlatRegion { WorldToLocal = port.transform.worldToLocalMatrix,
                    Footprint = ShuttlePort.GroundFootprint });
        }
        return regions;
    }
}
