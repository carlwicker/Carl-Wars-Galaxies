using System;
using System.Collections;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

public class PlayerMovementSpawnTests
{
    private GameObject player;
    private Component manager;
    private Scene testScene;

    [TestCase("", "")]
    [TestCase("vehicle", "stable-vehicle-id")]
    [TestCase("shuttle", "")]
    public void LocationSavePreservesLegacyInventoryAndCredits(string transport, string vehicleId)
    {
        Type store = Type.GetType("HostInventoryStore, Assembly-CSharp");
        Type dataType = Type.GetType("HostInventoryStore+SaveData, Assembly-CSharp");
        Type locationType = Type.GetType("HostInventoryStore+SavedPlayerLocation, Assembly-CSharp");
        object data = JsonUtility.FromJson(
            "{\"players\":[{\"playerId\":\"test\",\"credits\":42,\"items\":[{\"itemId\":\"metal\",\"count\":3}]}]}",
            dataType);
        MethodInfo getLocation = store.GetMethod("GetPlayerLocation", BindingFlags.Static | BindingFlags.NonPublic);
        MethodInfo setLocation = store.GetMethod("SetPlayerLocation", BindingFlags.Static | BindingFlags.NonPublic);
        Assert.That(getLocation.Invoke(null, new[] { data, "test" }), Is.Null);

        object location = Activator.CreateInstance(locationType);
        locationType.GetField("x").SetValue(location, 12f);
        locationType.GetField("y").SetValue(location, 34f);
        locationType.GetField("z").SetValue(location, -56f);
        locationType.GetField("yaw").SetValue(location, 90f);
        locationType.GetField("transport").SetValue(location, transport);
        locationType.GetField("vehicleId").SetValue(location, vehicleId);
        setLocation.Invoke(null, new[] { data, "test", location });

        object roundTrip = JsonUtility.FromJson(JsonUtility.ToJson(data), dataType);
        object loaded = getLocation.Invoke(null, new[] { roundTrip, "test" });
        Assert.That(locationType.GetField("x").GetValue(loaded), Is.EqualTo(12f));
        Assert.That(locationType.GetField("y").GetValue(loaded), Is.EqualTo(34f));
        Assert.That(locationType.GetField("z").GetValue(loaded), Is.EqualTo(-56f));
        Assert.That(locationType.GetField("yaw").GetValue(loaded), Is.EqualTo(90f));
        Assert.That(locationType.GetField("transport").GetValue(loaded), Is.EqualTo(transport));
        Assert.That(locationType.GetField("vehicleId").GetValue(loaded), Is.EqualTo(vehicleId));
        IList players = (IList)dataType.GetField("players").GetValue(roundTrip);
        object playerSave = players[0];
        Assert.That(playerSave.GetType().GetField("credits").GetValue(playerSave), Is.EqualTo(42));
        IList items = (IList)playerSave.GetType().GetField("items").GetValue(playerSave);
        Assert.That(items.Count, Is.EqualTo(1));
        Assert.That(items[0].GetType().GetField("count").GetValue(items[0]), Is.EqualTo(3));
    }

    [TestCase(float.NaN, "", "")]
    [TestCase(float.PositiveInfinity, "", "")]
    [TestCase(0f, "vehicle", "")]
    [TestCase(0f, "unknown", "")]
    public void InvalidSavedLocationsAreRejected(float x, string transport, string vehicleId)
    {
        Type store = Type.GetType("HostInventoryStore, Assembly-CSharp");
        Type locationType = Type.GetType("HostInventoryStore+SavedPlayerLocation, Assembly-CSharp");
        object location = Activator.CreateInstance(locationType);
        locationType.GetField("x").SetValue(location, x);
        locationType.GetField("transport").SetValue(location, transport);
        locationType.GetField("vehicleId").SetValue(location, vehicleId);
        MethodInfo validate = store.GetMethod("ValidatePlayerLocation", BindingFlags.Static | BindingFlags.NonPublic);
        TargetInvocationException error = Assert.Throws<TargetInvocationException>(
            () => validate.Invoke(null, new[] { location }));
        Assert.That(error.InnerException, Is.TypeOf<InvalidDataException>());
    }

    [Test]
    public void LandingFinesPersistNegativeCreditsAndDeliveryRewardsPayDownDebt()
    {
        Type store = Type.GetType("HostInventoryStore, Assembly-CSharp");
        Type dataType = Type.GetType("HostInventoryStore+SaveData, Assembly-CSharp");
        BindingFlags flags = BindingFlags.Static | BindingFlags.NonPublic;
        MethodInfo fine = store.GetMethod("ApplyFine", flags);
        MethodInfo reward = store.GetMethod("AddDeliveryReward", flags);
        object data = JsonUtility.FromJson("{\"players\":[]}", dataType);
        Assert.That(fine.Invoke(null, new object[] { data, "pilot", 100 }), Is.EqualTo(-100));
        Assert.That(fine.Invoke(null, new object[] { data, "pilot", 100 }), Is.EqualTo(-200));
        object loaded = JsonUtility.FromJson(JsonUtility.ToJson(data), dataType);
        IList players = (IList)dataType.GetField("players").GetValue(loaded);
        object player = players[0];
        FieldInfo credits = player.GetType().GetField("credits");
        Assert.That(credits.GetValue(player), Is.EqualTo(-200));
        reward.Invoke(null, new object[] { player, 1000 });
        Assert.That(credits.GetValue(player), Is.EqualTo(800));
        credits.SetValue(player, int.MinValue);
        TargetInvocationException error = Assert.Throws<TargetInvocationException>(
            () => fine.Invoke(null, new object[] { loaded, "pilot", 100 }));
        Assert.That(error.InnerException, Is.TypeOf<InvalidDataException>());
        Assert.That(credits.GetValue(player), Is.EqualTo(int.MinValue));
    }

    [Test]
    public void StoredShipsSurviveSaveAndOnlyTheirOwnerCanListThem()
    {
        Type store = Type.GetType("HostInventoryStore, Assembly-CSharp");
        Type dataType = Type.GetType("HostInventoryStore+SaveData, Assembly-CSharp");
        object data = JsonUtility.FromJson(
            "{\"vehicles\":["
            + "{\"vehicleId\":\"legacy\",\"assetId\":\"starship_scout\",\"cargo\":[]},"
            + "{\"vehicleId\":\"stored\",\"assetId\":\"starship_scout\",\"ownerPlayerId\":\"alice\","
            + "\"stored\":true,\"powerEnergyUsed\":12,\"cargo\":[{\"itemId\":\"metal\",\"count\":3}]},"
            + "{\"vehicleId\":\"other\",\"assetId\":\"starship_scout\",\"ownerPlayerId\":\"bob\",\"stored\":true},"
            + "{\"vehicleId\":\"freighter\",\"assetId\":\"starship_freighter\",\"ownerPlayerId\":\"alice\",\"stored\":true},"
            + "{\"vehicleId\":\"destroyed\",\"assetId\":\"starship_scout\",\"ownerPlayerId\":\"alice\",\"stored\":true,\"destroyed\":true}]}",
            dataType);
        object loaded = JsonUtility.FromJson(JsonUtility.ToJson(data), dataType);
        BindingFlags flags = BindingFlags.Static | BindingFlags.NonPublic;
        MethodInfo spawned = store.GetMethod("GetSpawnedVehicles", flags);
        MethodInfo stored = store.GetMethod("GetStoredShips", flags);
        IList activeShips = (IList)spawned.Invoke(null, new[] { loaded });
        Assert.That(activeShips.Count, Is.EqualTo(1));
        Assert.That(activeShips[0].GetType().GetField("vehicleId").GetValue(activeShips[0]), Is.EqualTo("legacy"));
        Assert.That(activeShips[0].GetType().GetField("ownerPlayerId").GetValue(activeShips[0]), Is.Null.Or.Empty);
        IList ships = (IList)stored.Invoke(null, new[] { loaded, "alice", "starship_scout" });
        Assert.That(ships.Count, Is.EqualTo(1));
        object ship = ships[0];
        Assert.That(ship.GetType().GetField("vehicleId").GetValue(ship), Is.EqualTo("stored"));
        Assert.That(ship.GetType().GetField("powerEnergyUsed").GetValue(ship), Is.EqualTo(12f));
        IList cargo = (IList)ship.GetType().GetField("cargo").GetValue(ship);
        Assert.That(cargo[0].GetType().GetField("count").GetValue(cargo[0]), Is.EqualTo(3));
        Assert.That(((IList)stored.Invoke(null, new[] { loaded, "nobody", "starship_scout" })).Count, Is.Zero);
        Assert.That(((IList)stored.Invoke(null, new[] { loaded, "alice", "starship_freighter" })).Count, Is.EqualTo(1));
    }

    [UnityTearDown]
    public IEnumerator TearDown()
    {
        if (manager != null)
            manager.GetType().GetMethod("Shutdown", new[] { typeof(bool) }).Invoke(manager, new object[] { false });
        if (player != null) Object.Destroy(player);
        if (testScene.IsValid() && testScene.isLoaded)
            yield return SceneManager.UnloadSceneAsync(testScene);
        yield return null;
    }

    [UnityTest]
    public IEnumerator OwnerSpawnStartsAboveTerrainWhenNetworkSpawnIsAtOrigin()
    {
        yield return SceneManager.LoadSceneAsync("SampleScene", LoadSceneMode.Additive);
        yield return null;
        testScene = SceneManager.GetSceneByName("SampleScene");
        Assert.That(SceneManager.SetActiveScene(testScene), Is.True);

        Type managerType = Type.GetType("Unity.Netcode.NetworkManager, Unity.Netcode.Runtime");
        Type networkObjectType = Type.GetType("Unity.Netcode.NetworkObject, Unity.Netcode.Runtime");
        manager = Object.FindAnyObjectByType(managerType) as Component;
        Assert.That(manager, Is.Not.Null);
        object config = managerType.GetField("NetworkConfig").GetValue(manager);
        GameObject prefab = (GameObject)config.GetType().GetField("PlayerPrefab").GetValue(config);
        config.GetType().GetField("PlayerPrefab").SetValue(config, null);
        Type transportType = Type.GetType(
            "Unity.Netcode.Transports.SinglePlayer.SinglePlayerTransport, Unity.Netcode.Runtime");
        config.GetType().GetField("NetworkTransport").SetValue(config, manager.gameObject.AddComponent(transportType));
        Assert.That((bool)managerType.GetMethod("StartHost").Invoke(manager, null), Is.True);
        yield return null;

        player = Object.Instantiate(prefab);
        player.transform.position = Vector3.zero;
        networkObjectType.GetMethod("SpawnAsPlayerObject")
            .Invoke(player.GetComponent(networkObjectType), new object[] { 0UL, true });
        Transform ownerMarker = player.transform.Find("Owner-only player marker");
        Assert.That(ownerMarker, Is.Not.Null);
        Assert.That(ownerMarker.GetComponent<Collider>(), Is.Null);
        Assert.That(ownerMarker.GetComponent<Renderer>().sharedMaterial.GetColor("_EmissionColor").maxColorComponent,
            Is.GreaterThan(1f));

        CharacterController controller = player.GetComponent<CharacterController>();
        Type terrainType = Type.GetType("UnevenGround, Assembly-CSharp");
        Component terrain = Object.FindAnyObjectByType(terrainType) as Component;
        Assert.That(terrain, Is.Not.Null);
        Collider terrainCollider = terrain.GetComponent<Collider>();
        Bounds terrainBounds = terrainCollider.bounds;
        Vector3 rayOrigin = new Vector3(
            player.transform.position.x,
            terrainBounds.max.y + controller.height + controller.skinWidth,
            player.transform.position.z);
        float rayDistance = rayOrigin.y - terrainBounds.min.y + controller.height;
        Assert.That(terrainCollider.Raycast(new Ray(rayOrigin, Vector3.down), out RaycastHit terrainHit, rayDistance),
            Is.True);

        float feetHeight = player.transform.position.y + controller.center.y - controller.height * 0.5f;
        Assert.That(feetHeight, Is.EqualTo(terrainHit.point.y + controller.skinWidth).Within(0.01f));

        Type inventoryType = Type.GetType("PlayerInventory, Assembly-CSharp");
        MethodInfo groundLocation = inventoryType.GetMethod("TryGroundLocation",
            BindingFlags.Instance | BindingFlags.NonPublic);
        object[] arguments = { new Vector3(player.transform.position.x, 1000f, player.transform.position.z), Vector3.zero };
        Assert.That((bool)groundLocation.Invoke(player.GetComponent(inventoryType), arguments), Is.True);
        Vector3 grounded = (Vector3)arguments[1];
        rayOrigin.x = grounded.x;
        rayOrigin.z = grounded.z;
        Assert.That(terrainCollider.Raycast(new Ray(rayOrigin, Vector3.down), out terrainHit, rayDistance), Is.True);
        Assert.That(grounded.y + controller.center.y - controller.height * 0.5f,
            Is.EqualTo(terrainHit.point.y + controller.skinWidth).Within(0.01f));
        GameObject obstruction = GameObject.CreatePrimitive(PrimitiveType.Cube);
        try
        {
            obstruction.transform.position = grounded;
            obstruction.transform.localScale = new Vector3(4f, 4f, 4f);
            arguments[0] = grounded + Vector3.up * 100f;
            Assert.That((bool)groundLocation.Invoke(player.GetComponent(inventoryType), arguments), Is.True);
            Vector3 clear = (Vector3)arguments[1];
            Assert.That(Vector2.Distance(new Vector2(clear.x, clear.z), new Vector2(grounded.x, grounded.z)),
                Is.GreaterThan(2f));
        }
        finally
        {
            Object.DestroyImmediate(obstruction);
        }
        arguments[0] = new Vector3(terrainBounds.max.x + 100f, 1000f, terrainBounds.max.z + 100f);
        Assert.That((bool)groundLocation.Invoke(player.GetComponent(inventoryType), arguments), Is.False);
    }
}
