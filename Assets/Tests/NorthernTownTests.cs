using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

public class NorthernTownTests
{
    [UnityTest]
    public IEnumerator CoronetContainsPublicCityBuildingsWithEnterableHousingInteriors()
    {
        yield return SceneManager.LoadSceneAsync("Coronet", LoadSceneMode.Additive);
        Scene scene = SceneManager.GetSceneAt(SceneManager.sceneCount - 1);
        yield return null;
        try
        {
            GameObject row = null;
            foreach (GameObject root in scene.GetRootGameObjects())
                if (root.name == "Northern Town City Buildings") row = root;
            Assert.That(row, Is.Not.Null);

            Type structureType = Type.GetType("HousingStructure, Assembly-CSharp");
            Component[] buildings = row.GetComponentsInChildren(structureType, true);
            Assert.That(buildings, Has.Length.EqualTo(5));
            PropertyInfo houseName = structureType.GetProperty("HouseName");
            PropertyInfo isPublic = structureType.GetProperty("IsPublic");
            PropertyInfo size = structureType.GetProperty("Size");
            MethodInfo isNearDoor = structureType.GetMethod("IsNearDoor");
            MethodInfo setOwnerInside = structureType.GetMethod("SetOwnerInside");
            MethodInfo updateWindowGlow = structureType.GetMethod("UpdateWindowGlow", BindingFlags.Instance | BindingFlags.NonPublic);
            MethodInfo updateCityBeacon = structureType.GetMethod("UpdateCityBeacon", BindingFlags.Instance | BindingFlags.NonPublic);
            MethodInfo overlapsPads = structureType.GetMethod("OverlapsProtectedPad", BindingFlags.Static | BindingFlags.NonPublic);
            FieldInfo customWidth = structureType.GetField("customWidth", BindingFlags.Instance | BindingFlags.NonPublic);
            FieldInfo customDepth = structureType.GetField("customDepth", BindingFlags.Instance | BindingFlags.NonPublic);
            FieldInfo customHeight = structureType.GetField("customHeight", BindingFlags.Instance | BindingFlags.NonPublic);
            string[] expectedNames = { "Cantina", "Medical Center", "Bank", "Bazaar", "City Hall" };
            int[] expectedTileCounts = { 48, 52, 52, 46, 40 };
            for (int i = 0; i < buildings.Length; i++)
            {
                Component building = buildings[i];
                Assert.That(overlapsPads.Invoke(null, new object[] { building.transform.position, building.transform.rotation,
                    new Vector2((float)customWidth.GetValue(building), (float)customDepth.GetValue(building)) * 0.5f }),
                    Is.False, "Public buildings must not occupy garage or landing pads.");
                Assert.That(houseName.GetValue(building), Is.EqualTo(expectedNames[i]));
                Assert.That(isPublic.GetValue(building), Is.True);
                Assert.That(size.GetValue(building), Is.EqualTo(0), "City buildings use the small tiled interior.");
                Assert.That((float)customHeight.GetValue(building), Is.GreaterThanOrEqualTo(18f));
                int tileCount = 0;
                foreach (Transform child in building.transform)
                    if (child.name.StartsWith("Floor tile", StringComparison.Ordinal)) tileCount++;
                Assert.That(tileCount, Is.EqualTo(expectedTileCounts[i]), "Each building should have its own floorplan.");
                Assert.That(tileCount, Is.GreaterThan(0));
                Assert.That(building.transform.Find("Sliding door"), Is.Not.Null);
                Assert.That(building.transform.Find("Wall light cube 1"), Is.Not.Null);
                Transform pole = building.transform.Find("Tower beacon pole");
                Transform beacon = building.transform.Find("Tower flashing beacon");
                Assert.That(pole, Is.Not.Null);
                Assert.That(beacon, Is.Not.Null);
                Assert.That(pole.localPosition.y - pole.localScale.y * 0.5f,
                    Is.EqualTo((float)customHeight.GetValue(building) + 0.6f).Within(0.001f));
                Assert.That(beacon.localPosition.y - beacon.localScale.y * 0.5f,
                    Is.EqualTo(pole.localPosition.y + pole.localScale.y * 0.5f).Within(0.001f));
                Light beaconLight = beacon.GetComponent<Light>();
                Material beaconMaterial = beacon.GetComponent<Renderer>().sharedMaterial;
                Assert.That(beaconLight.color.r, Is.GreaterThan(beaconLight.color.g));
                Assert.That(beaconLight.color.g, Is.GreaterThan(beaconLight.color.b));
                updateCityBeacon.Invoke(building, new object[] { 0f });
                Assert.That(beaconLight.enabled, Is.True);
                Assert.That(beaconMaterial.GetColor("_EmissionColor").r, Is.GreaterThan(1f));
                updateCityBeacon.Invoke(building, new object[] { 0.5f });
                Assert.That(beaconLight.enabled, Is.False);
                Assert.That(beaconMaterial.GetColor("_EmissionColor"), Is.EqualTo(Color.black));
                foreach (string side in new[] { "front", "rear", "left", "right" })
                {
                    int litWindows = 0;
                    int darkWindows = 0;
                    foreach (Transform child in building.transform)
                    {
                        if (!child.name.StartsWith($"Tower {side} window ", StringComparison.Ordinal)) continue;
                        Material material = child.GetComponent<Renderer>().sharedMaterial;
                        if (material.GetColor("_EmissionColor").maxColorComponent > 1f)
                            litWindows++;
                        else if (material.GetColor("_EmissionColor").maxColorComponent == 0f)
                            darkWindows++;
                    }
                    Assert.That(litWindows, Is.GreaterThan(0), $"{side} should have glowing windows.");
                    Assert.That(darkWindows, Is.GreaterThan(0), $"{side} should also have unlit windows.");
                }
                Material litWindow = building.transform.Find("Tower front window 1-1").GetComponent<Renderer>().sharedMaterial;
                Material darkWindow = building.transform.Find("Tower front window 1-2").GetComponent<Renderer>().sharedMaterial;
                setOwnerInside.Invoke(building, new object[] { true });
                updateWindowGlow.Invoke(building, null);
                Assert.That(litWindow.GetColor("_EmissionColor").maxColorComponent, Is.GreaterThan(1f));
                Assert.That(darkWindow.GetColor("_EmissionColor").maxColorComponent, Is.Zero,
                    "Ground-floor occupancy must not change the tower window pattern.");
                setOwnerInside.Invoke(building, new object[] { false });
                Assert.That(isNearDoor.Invoke(building,
                    new object[] { building.transform.TransformPoint(
                        new Vector3(0f, 1f, (float)customDepth.GetValue(building) * 0.5f + 1f)) }),
                    Is.EqualTo(true), "Players should be able to trigger the public entrance.");
                if (i > 0)
                    Assert.That(building.transform.position.x - buildings[i - 1].transform.position.x,
                        Is.GreaterThan(12f), "The differently sized tower footprints should not overlap.");
            }

            Assert.That(buildings[1].transform.Find("MT-01 Medical Terminal 27"), Is.Not.Null,
                "The medical center should restore player wounds through its housing medical terminal.");
            Assert.That(HasTile(buildings[0], 1, 1), Is.False);
            Assert.That(HasTile(buildings[0], 3, 1), Is.True, "The cantina uses a cross-shaped floorplan.");
            Assert.That(HasTile(buildings[1], 1, 1), Is.False);
            Assert.That(HasTile(buildings[1], 1, 7), Is.True, "The medical center uses a T-shaped floorplan.");
            Assert.That(HasTile(buildings[2], 1, 1), Is.False);
            Assert.That(HasTile(buildings[2], 1, 3), Is.True, "The bank has clipped octagonal corners.");
            Assert.That(HasTile(buildings[3], 1, 1), Is.True);
            Assert.That(HasTile(buildings[3], 8, 8), Is.False, "The bazaar uses an L-shaped floorplan.");
            Assert.That(HasTile(buildings[4], 1, 1), Is.True);
            Assert.That(HasTile(buildings[4], 3, 1), Is.False, "City Hall uses an H-shaped floorplan.");
        }
        finally
        {
            SceneManager.UnloadSceneAsync(scene);
        }
    }

    [UnityTest]
    public IEnumerator StreetBlocksCoverTheMapWithRoadFacingBuildingsAndClearPads()
    {
        yield return SceneManager.LoadSceneAsync("Coronet", LoadSceneMode.Additive);
        Scene scene = SceneManager.GetSceneAt(SceneManager.sceneCount - 1);
        yield return null;
        try
        {
            GameObject district = Array.Find(scene.GetRootGameObjects(), root => root.name == "Northern Town Street Blocks");
            Assert.That(district, Is.Not.Null);
            Assert.That(district.transform.childCount, Is.GreaterThan(500));
            Type structureType = Type.GetType("HousingStructure, Assembly-CSharp");
            MethodInfo overlapsPads = structureType.GetMethod("OverlapsProtectedPad", BindingFlags.Static | BindingFlags.NonPublic);
            for (int i = 0; i < district.transform.childCount; i++)
            {
                Transform building = district.transform.GetChild(i);
                Assert.That(building.Find("Roadside door"), Is.Not.Null);
                Assert.That(building.GetComponent<Collider>(), Is.Not.Null);
                Assert.That(overlapsPads.Invoke(null, new object[] { building.position, building.rotation, new Vector2(6f, 7f) }),
                    Is.False);
                Assert.That(Mathf.Abs(Vector3.Dot(building.forward, Vector3.forward)), Is.GreaterThan(0.99f),
                    "Doors must face a road running east-west.");
            }
            Assert.That(Array.Exists(scene.GetRootGameObjects(), root => root.name == "Northern Town Terminals"), Is.True);
        }
        finally
        {
            SceneManager.UnloadSceneAsync(scene);
        }
    }

    [UnityTest]
    public IEnumerator HousingPlacementRejectsFullAndPartialPadOverlaps()
    {
        yield return SceneManager.LoadSceneAsync("Coronet", LoadSceneMode.Additive);
        Scene scene = SceneManager.GetSceneAt(SceneManager.sceneCount - 1);
        yield return null;
        GameObject player = new GameObject("Placement test player");
        try
        {
            MethodInfo place = Type.GetType("HousingStructure, Assembly-CSharp").GetMethod("TryGetPlacementPosition");
            Physics.SyncTransforms();
            foreach (Vector3 position in new[]
            {
                new Vector3(40f, 0f, -25f), new Vector3(51f, 0f, -25f), new Vector3(-40f, 0f, -25f),
                new Vector3(0f, 0f, 67f), new Vector3(0f, 0f, 320f)
            })
            {
                player.transform.position = position + Vector3.back * 10f;
                object[] args = { position, 0, player.transform, Vector3.zero };
                Assert.That(place.Invoke(null, args), Is.False, $"Placement must reject the pad at {position}.");
            }
            Vector3 clear = new Vector3(120f, 0f, -100f);
            player.transform.position = clear + Vector3.back * 10f;
            Assert.That(place.Invoke(null, new object[] { clear, 0, player.transform, Vector3.zero }), Is.True,
                "Unobstructed ground must remain buildable.");
        }
        finally
        {
            UnityEngine.Object.Destroy(player);
            SceneManager.UnloadSceneAsync(scene);
        }
    }

    private static bool HasTile(Component building, int x, int z)
    {
        return building.transform.Find($"Floor tile {x},{z}") != null;
    }
}
