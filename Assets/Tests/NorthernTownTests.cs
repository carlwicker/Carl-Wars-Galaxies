using System;
using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

public class NorthernTownTests
{
    [UnityTest]
    public IEnumerator SampleSceneStreetLightsAreTenMetersAboveGroundAndPointDown()
    {
        yield return SceneManager.LoadSceneAsync("SampleScene", LoadSceneMode.Additive);
        Scene scene = SceneManager.GetSceneAt(SceneManager.sceneCount - 1);
        yield return null;
        yield return null;
        try
        {
            GameObject streetLights = null;
            GameObject ground = null;
            GameObject largeBuilding = null;
            GameObject town = null;
            GameObject garageBuildings = null;
            GameObject garage = null;
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                if (root.name == "Street Lights") streetLights = root;
                if (root.name == "Ground Plane") ground = root;
                if (root.name == "Large Building Cube") largeBuilding = root;
                if (root.name == "Northern Town") town = root;
                if (root.name == "Garage Buildings") garageBuildings = root;
                if (root.name == "Vehicle Garage") garage = root;
            }

            Assert.That(streetLights, Is.Not.Null);
            Assert.That(ground, Is.Not.Null);
            Assert.That(largeBuilding, Is.Not.Null);
            Assert.That(town, Is.Not.Null);
            Assert.That(garageBuildings, Is.Not.Null);
            Assert.That(garage, Is.Not.Null);
            Collider groundCollider = ground.GetComponent<Collider>();
            AssertBuildingStreetLights(streetLights.transform, largeBuilding.name,
                largeBuilding.GetComponent<BoxCollider>());
            foreach (Transform building in town.transform)
                AssertBuildingStreetLights(streetLights.transform, building.name,
                    building.Find("Building").GetComponent<BoxCollider>());
            foreach (Transform building in garageBuildings.transform)
                AssertBuildingStreetLights(streetLights.transform, building.name,
                    building.Find("Building").GetComponent<BoxCollider>());
            Transform terminalLights = streetLights.transform.Find("Garage Terminal Street Lights");
            Assert.That(terminalLights, Is.Not.Null);
            Assert.That(terminalLights.childCount, Is.EqualTo(2));
            Vector3 terminalPosition = garage.transform.TransformPoint(0f, 0f, -12f);
            foreach (Transform lamp in terminalLights)
            {
                Vector3 offset = lamp.position - terminalPosition;
                offset.y = 0f;
                Assert.That(offset.magnitude, Is.LessThanOrEqualTo(4f));
            }
            Light[] lamps = streetLights.GetComponentsInChildren<Light>();
            Assert.That(lamps.Length, Is.EqualTo(4 + 4 * (town.transform.childCount + garageBuildings.transform.childCount + 1) + 2));
            foreach (Light light in lamps)
            {
                Transform lamp = light.transform;
                Assert.That(groundCollider.Raycast(new Ray(lamp.position, Vector3.down), out RaycastHit hit, 15f), Is.True);
                Assert.That(lamp.position.y - hit.point.y, Is.EqualTo(10f).Within(0.01f));
                Assert.That(light.type, Is.EqualTo(LightType.Spot));
                Assert.That(light.enabled, Is.True);
                Assert.That(light.range, Is.GreaterThan(10f));
                Assert.That(Vector3.Dot(lamp.forward, Vector3.down), Is.GreaterThan(0.999f));
                Assert.That(lamp.GetComponent<Renderer>().sharedMaterial.GetColor("_EmissionColor").maxColorComponent,
                    Is.GreaterThan(1f));
            }

        }
        finally
        {
            SceneManager.UnloadSceneAsync(scene);
        }
    }

    [UnityTest]
    public IEnumerator GarageBuildingsAreLargeSolidAndClearOfTheTileAndTerminal()
    {
        yield return SceneManager.LoadSceneAsync("SampleScene", LoadSceneMode.Additive);
        Scene scene = SceneManager.GetSceneAt(SceneManager.sceneCount - 1);
        yield return null;
        try
        {
            GameObject buildings = null;
            GameObject garage = null;
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                if (root.name == "Garage Buildings") buildings = root;
                if (root.name == "Vehicle Garage") garage = root;
            }
            Assert.That(buildings, Is.Not.Null);
            Assert.That(garage, Is.Not.Null);
            Assert.That(buildings.transform.childCount, Is.EqualTo(3));
            Bounds tile = garage.transform.Find("Blue garage tile").GetComponent<Renderer>().bounds;
            Vector3 terminal = garage.transform.TransformPoint(0f, 0f, -12f);
            foreach (Transform building in buildings.transform)
            {
                BoxCollider body = building.Find("Building").GetComponent<BoxCollider>();
                Assert.That(body.enabled && !body.isTrigger, Is.True);
                Bounds bounds = body.bounds;
                Assert.That(bounds.size.x, Is.GreaterThanOrEqualTo(19.99f));
                Assert.That(bounds.size.y, Is.GreaterThanOrEqualTo(19.99f));
                Assert.That(bounds.size.z, Is.GreaterThanOrEqualTo(19.99f));
                bool overlapsTile = bounds.min.x < tile.max.x && bounds.max.x > tile.min.x
                    && bounds.min.z < tile.max.z && bounds.max.z > tile.min.z;
                Assert.That(overlapsTile, Is.False, $"{building.name} blocks the garage tile.");
                Assert.That(body.ClosestPoint(terminal).x == terminal.x
                    && body.ClosestPoint(terminal).z == terminal.z, Is.False, $"{building.name} blocks the terminal.");
            }
        }
        finally
        {
            SceneManager.UnloadSceneAsync(scene);
        }
    }

    private static void AssertBuildingStreetLights(Transform lights, string name, BoxCollider building)
    {
        Transform group = lights.Find(name + " Street Lights");
        Assert.That(group, Is.Not.Null, $"No street lights for {name}.");
        Assert.That(group.childCount, Is.EqualTo(4));
        Bounds bounds = building.bounds;
        bool left = false, right = false, front = false, back = false;
        foreach (Transform lamp in group)
        {
            left |= lamp.position.x < bounds.min.x;
            right |= lamp.position.x > bounds.max.x;
            front |= lamp.position.z > bounds.max.z;
            back |= lamp.position.z < bounds.min.z;
        }
        Assert.That(left && right && front && back, Is.True, $"{name} needs lights on all four sides.");
    }

    [UnityTest]
    public IEnumerator SampleSceneHasLargeSolidBuildingCube()
    {
        yield return SceneManager.LoadSceneAsync("SampleScene", LoadSceneMode.Additive);
        Scene scene = SceneManager.GetSceneAt(SceneManager.sceneCount - 1);
        try
        {
            GameObject building = null;
            foreach (GameObject root in scene.GetRootGameObjects())
                if (root.name == "Large Building Cube") building = root;

            Assert.That(building, Is.Not.Null);
            Assert.That(building.GetComponent<MeshFilter>().sharedMesh, Is.Not.Null);
            Assert.That(building.GetComponent<MeshRenderer>().enabled, Is.True);
            BoxCollider collider = building.GetComponent<BoxCollider>();
            Assert.That(collider, Is.Not.Null);
            Assert.That(collider.enabled && !collider.isTrigger, Is.True);
            Assert.That(collider.bounds.size.x, Is.GreaterThanOrEqualTo(20f));
            Assert.That(collider.bounds.size.y, Is.GreaterThanOrEqualTo(20f));
            Assert.That(collider.bounds.size.z, Is.GreaterThanOrEqualTo(20f));
        }
        finally
        {
            SceneManager.UnloadSceneAsync(scene);
        }
    }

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
