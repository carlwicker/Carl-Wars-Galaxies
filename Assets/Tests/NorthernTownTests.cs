using System;
using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

public class NorthernTownTests
{
    [UnityTest]
    public IEnumerator SampleSceneHasExpandedGroundAndNamedTown()
    {
        yield return SceneManager.LoadSceneAsync("SampleScene", LoadSceneMode.Additive);
        Scene scene = SceneManager.GetSceneAt(SceneManager.sceneCount - 1);
        yield return null;

        try
        {
            GameObject ground = null;
            GameObject town = null;
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                if (root.name == "Plane") ground = root;
                if (root.name == "Northern Town") town = root;
            }

            Assert.That(ground, Is.Not.Null);
            Assert.That(town, Is.Not.Null);
            Assert.That(town.transform.position, Is.EqualTo(new Vector3(0f, 0f, 200f)));
            Mesh mesh = ground.GetComponent<MeshCollider>().sharedMesh;
            Assert.That(mesh.bounds.size.x * ground.transform.localScale.x, Is.EqualTo(1000f).Within(0.01f));
            Assert.That(mesh.bounds.size.z * ground.transform.localScale.z, Is.EqualTo(1000f).Within(0.01f));

            // This vertex existed in the original 256-cell mesh before expansion.
            Vector3 vertex = mesh.vertices[(150 + 128) * 513 + 100 + 128];
            float x = -5f + 10f * 100f / 256f;
            float z = -5f + 10f * 150f / 256f;
            float transition = Mathf.SmoothStep(0f, 1f,
                Mathf.InverseLerp(0.36f, 0.64f, new Vector2(x, z).magnitude));
            float noise = Mathf.PerlinNoise((x + 3.94f) * 1.75f, (z + 3.94f) * 1.75f) * 0.75f
                + Mathf.PerlinNoise((x - 3.94f) * 3.5f, (z + 3.94f) * 3.5f) * 0.25f;
            Assert.That(vertex.x, Is.EqualTo(x).Within(0.00001f));
            Assert.That(vertex.z, Is.EqualTo(z).Within(0.00001f));
            Assert.That(vertex.y, Is.EqualTo((noise - 0.5f) * 1.3f * transition).Within(0.00001f));

            Assert.That(town.transform.childCount, Is.EqualTo(6));
            Type textType = Type.GetType("TMPro.TextMeshPro, Unity.TextMeshPro");
            Assert.That(textType, Is.Not.Null);
            foreach (Transform building in town.transform)
            {
                Transform body = building.Find("Building");
                Transform label = building.Find("Building nameplate");
                Assert.That(body, Is.Not.Null);
                Assert.That(body.GetComponent<BoxCollider>(), Is.Not.Null);
                Assert.That(label, Is.Not.Null);
                Component text = label.GetComponent(textType);
                Assert.That(text, Is.Not.Null);
                Assert.That(textType.GetProperty("text").GetValue(text), Is.EqualTo(building.name));
                Assert.That(label.GetComponent("UnifiedNameplate"), Is.Not.Null);
            }
        }
        finally
        {
            SceneManager.UnloadSceneAsync(scene);
        }
    }
}
