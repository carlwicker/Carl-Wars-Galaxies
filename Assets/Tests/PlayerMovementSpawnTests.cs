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

    [UnityTest]
    public IEnumerator MovementTurnsSmoothlyAndFasterForLargerAngles()
    {
        Type movementType = Type.GetType("PlayerMovement, Assembly-CSharp");
        Type inputSystem = Type.GetType("UnityEngine.InputSystem.InputSystem, Unity.InputSystem");
        Type inputDevice = Type.GetType("UnityEngine.InputSystem.InputDevice, Unity.InputSystem");
        Type keyType = Type.GetType("UnityEngine.InputSystem.Key, Unity.InputSystem");
        Type keyboardState = Type.GetType("UnityEngine.InputSystem.LowLevel.KeyboardState, Unity.InputSystem");
        object keyboard = inputSystem.GetMethod("AddDevice", new[] { typeof(string), typeof(string), typeof(string) })
            .Invoke(null, new object[] { "Keyboard", null, null });
        GameObject testPlayer = new GameObject("Movement rotation test player");
        Component movement = testPlayer.AddComponent(movementType);
        ((Behaviour)movement).enabled = false;
        MethodInfo handleMovement = movementType.GetMethod("HandleMovement", BindingFlags.Instance | BindingFlags.NonPublic);
        movementType.GetField("rotationSpeed", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(movement, 3f);

        try
        {
            MethodInfo queueState = null;
            foreach (MethodInfo method in inputSystem.GetMethods(BindingFlags.Public | BindingFlags.Static))
                if (method.Name == "QueueStateEvent" && method.IsGenericMethodDefinition)
                    queueState = method.MakeGenericMethod(keyboardState);
            Array keys = Array.CreateInstance(keyType, 1);
            keys.SetValue(Enum.Parse(keyType, "W"), 0);
            object state = Activator.CreateInstance(keyboardState, new object[] { keys });
            queueState.Invoke(null, new[] { keyboard, state, (object)(-1d) });
            inputSystem.GetMethod("Update", Type.EmptyTypes).Invoke(null, null);
            yield return null;

            Quaternion target = Quaternion.Euler(0f, 45f, 0f);
            Quaternion smallStart = Quaternion.Euler(0f, 15f, 0f);
            testPlayer.transform.rotation = smallStart;
            handleMovement.Invoke(movement, new object[] { null });
            float smallTurn = Quaternion.Angle(smallStart, testPlayer.transform.rotation);
            Assert.That(smallTurn, Is.GreaterThan(0f).And.LessThan(30f));

            Quaternion largeStart = Quaternion.Euler(0f, -75f, 0f);
            testPlayer.transform.rotation = largeStart;
            handleMovement.Invoke(movement, new object[] { null });
            float largeTurn = Quaternion.Angle(largeStart, testPlayer.transform.rotation);
            Assert.That(largeTurn, Is.GreaterThan(smallTurn * 3.9f));
            Assert.That(Quaternion.Angle(testPlayer.transform.rotation, target), Is.GreaterThan(0f));
        }
        finally
        {
            inputSystem.GetMethod("RemoveDevice", new[] { inputDevice }).Invoke(null, new[] { keyboard });
            Object.DestroyImmediate(testPlayer);
        }
    }

    [Test]
    public void NewPlayerStartsWithOneHundredThousandCredits()
    {
        Type store = Type.GetType("HostInventoryStore, Assembly-CSharp");
        Type dataType = Type.GetType("HostInventoryStore+SaveData, Assembly-CSharp");
        object data = JsonUtility.FromJson("{\"players\":[]}", dataType);
        MethodInfo getOrCreate = store.GetMethod(
            "GetOrCreatePlayer", BindingFlags.Static | BindingFlags.NonPublic);

        object player = getOrCreate.Invoke(null, new[] { data, "new-player" });
        FieldInfo credits = player.GetType().GetField("credits");
        Assert.That(credits.GetValue(player), Is.EqualTo(100000));

        credits.SetValue(player, 250);
        object existingPlayer = getOrCreate.Invoke(null, new[] { data, "new-player" });
        Assert.That(credits.GetValue(existingPlayer), Is.EqualTo(250));
    }

    [Test]
    public void HousingManagementIsOwnerOnlyAndPersistsChangesAndRefunds()
    {
        Type store = Type.GetType("HostInventoryStore, Assembly-CSharp");
        Type dataType = Type.GetType("HostInventoryStore+SaveData, Assembly-CSharp");
        BindingFlags flags = BindingFlags.Static | BindingFlags.NonPublic;
        MethodInfo update = store.GetMethod("UpdateHousing", flags);
        MethodInfo withdraw = store.GetMethod("WithdrawHousingCredits", flags);
        MethodInfo remove = store.GetMethod("RemoveHousing", flags);
        object data = JsonUtility.FromJson(
            "{\"players\":[{\"playerId\":\"owner\",\"credits\":50,\"items\":[{\"itemId\":\"house_deed\",\"count\":1}]}],"
            + "\"housingStructures\":[{\"structureId\":\"house\",\"ownerPlayerId\":\"owner\","
            + "\"ownerName\":\"Karl Amo\",\"size\":0,\"credits\":300}]}", dataType);

        object[] unauthorizedUpdate = { data, "visitor", "house", "Renamed", 1, null };
        Assert.That(update.Invoke(null, unauthorizedUpdate), Is.False);
        object[] updateArgs = { data, "owner", "house", "Renamed", 1, null };
        Assert.That(update.Invoke(null, updateArgs), Is.True);

        object[] unauthorizedWithdrawal = { data, "visitor", "house", 100, 0, null };
        Assert.That(withdraw.Invoke(null, unauthorizedWithdrawal), Is.False);
        object[] excessiveWithdrawal = { data, "owner", "house", 301, 0, null };
        Assert.That(withdraw.Invoke(null, excessiveWithdrawal), Is.False);
        object[] withdrawal = { data, "owner", "house", 100, 0, null };
        Assert.That(withdraw.Invoke(null, withdrawal), Is.True);
        Assert.That(withdrawal[4], Is.EqualTo(150));

        object loaded = JsonUtility.FromJson(JsonUtility.ToJson(data), dataType);
        IList houses = (IList)dataType.GetField("housingStructures").GetValue(loaded);
        object house = houses[0];
        Assert.That(house.GetType().GetField("houseName").GetValue(house), Is.EqualTo("Renamed"));
        Assert.That(house.GetType().GetField("ownerName").GetValue(house), Is.EqualTo("Karl Amo"));
        Assert.That(house.GetType().GetField("rotationQuarterTurns").GetValue(house), Is.EqualTo(1));
        Assert.That(house.GetType().GetField("credits").GetValue(house), Is.EqualTo(200));

        IList players = (IList)dataType.GetField("players").GetValue(loaded);
        object items = players[0].GetType().GetField("items").GetValue(players[0]);
        object[] unauthorizedRemoval = { loaded, "visitor", "house", items, 0 };
        Assert.That(remove.Invoke(null, unauthorizedRemoval), Is.False);
        Assert.That(houses.Count, Is.EqualTo(1));
        object[] removal = { loaded, "owner", "house", items, 0 };
        Assert.That(remove.Invoke(null, removal), Is.True);
        Assert.That(removal[4], Is.EqualTo(350));
        Assert.That(houses.Count, Is.Zero);
        object finalData = JsonUtility.FromJson(JsonUtility.ToJson(loaded), dataType);
        IList finalPlayers = (IList)dataType.GetField("players").GetValue(finalData);
        object finalPlayer = finalPlayers[0];
        Assert.That(finalPlayer.GetType().GetField("credits").GetValue(finalPlayer), Is.EqualTo(350));
        Assert.That(((IList)finalPlayer.GetType().GetField("items").GetValue(finalPlayer)).Count, Is.EqualTo(1));
        Assert.That(((IList)dataType.GetField("housingStructures").GetValue(finalData)).Count, Is.Zero);
    }

    [Test]
    public void HousingAccessDefaultsToPrivateAndCanOnlyBeChangedByOwner()
    {
        Type store = Type.GetType("HostInventoryStore, Assembly-CSharp");
        Type dataType = Type.GetType("HostInventoryStore+SaveData, Assembly-CSharp");
        MethodInfo setPublic = store.GetMethod("SetHousingPublic",
            BindingFlags.Static | BindingFlags.NonPublic);
        object data = JsonUtility.FromJson(
            "{\"players\":[],\"housingStructures\":[{\"structureId\":\"house\",\"ownerPlayerId\":\"owner\"}]}",
            dataType);

        IList houses = (IList)dataType.GetField("housingStructures").GetValue(data);
        FieldInfo isPublic = houses[0].GetType().GetField("isPublic");
        Assert.That(isPublic.GetValue(houses[0]), Is.EqualTo(false));

        object[] visitorArgs = { data, "visitor", "house", true, null };
        Assert.That(setPublic.Invoke(null, visitorArgs), Is.False);
        object[] ownerArgs = { data, "owner", "house", true, null };
        Assert.That(setPublic.Invoke(null, ownerArgs), Is.True);
        Assert.That(isPublic.GetValue(ownerArgs[4]), Is.EqualTo(true));

        object loadedData = JsonUtility.FromJson(JsonUtility.ToJson(data), dataType);
        IList loadedHouses = (IList)dataType.GetField("housingStructures").GetValue(loadedData);
        Assert.That(isPublic.GetValue(loadedHouses[0]), Is.EqualTo(true));
    }

    [Test]
    public void MedicalTerminalPurchaseIsOwnerOnlyAtomicAndPersistsAllTileBits()
    {
        Type store = Type.GetType("HostInventoryStore, Assembly-CSharp");
        Type dataType = Type.GetType("HostInventoryStore+SaveData, Assembly-CSharp");
        MethodInfo build = store.GetMethod("BuildHousingMedicalTerminal",
            BindingFlags.Static | BindingFlags.NonPublic);
        object data = JsonUtility.FromJson(
            "{\"players\":[{\"playerId\":\"owner\",\"credits\":2000}],"
            + "\"housingStructures\":[{\"structureId\":\"house\",\"ownerPlayerId\":\"owner\",\"size\":0}]}",
            dataType);

        object[] visitor = { data, "visitor", "house", 0, 0, null };
        Assert.That(build.Invoke(null, visitor), Is.False);
        object[] first = { data, "owner", "house", 0, 0, null };
        Assert.That(build.Invoke(null, first), Is.True);
        Assert.That(first[4], Is.EqualTo(1000));
        object[] duplicate = { data, "owner", "house", 0, 0, null };
        Assert.That(build.Invoke(null, duplicate), Is.False);
        object[] last = { data, "owner", "house", 63, 0, null };
        Assert.That(build.Invoke(null, last), Is.True);
        Assert.That(last[4], Is.EqualTo(0));
        object[] insufficient = { data, "owner", "house", 1, 0, null };
        Assert.That(build.Invoke(null, insufficient), Is.False);
        object loaded = JsonUtility.FromJson(JsonUtility.ToJson(data), dataType);
        IList houses = (IList)dataType.GetField("housingStructures").GetValue(loaded);
        Assert.That(houses[0].GetType().GetField("medicalTerminalTiles").GetValue(houses[0]),
            Is.EqualTo((1UL << 63) | 1UL));
        IList players = (IList)dataType.GetField("players").GetValue(loaded);
        Assert.That(players[0].GetType().GetField("credits").GetValue(players[0]), Is.EqualTo(0));
    }

    [Test]
    public void StorageTerminalBuildEnforcesOwnershipCostAndTileOccupancy()
    {
        Type store = Type.GetType("HostInventoryStore, Assembly-CSharp");
        Type dataType = Type.GetType("HostInventoryStore+SaveData, Assembly-CSharp");
        BindingFlags flags = BindingFlags.Static | BindingFlags.NonPublic;
        MethodInfo storageBuild = store.GetMethod("BuildHousingStorageTerminal", flags);
        MethodInfo medicalBuild = store.GetMethod("BuildHousingMedicalTerminal", flags);
        object data = JsonUtility.FromJson(
            "{\"players\":[{\"playerId\":\"owner\",\"credits\":2000}],"
            + "\"housingStructures\":[{\"structureId\":\"house\",\"ownerPlayerId\":\"owner\",\"size\":0,"
            + "\"medicalTerminalTiles\":1}]}", dataType);

        Assert.That(storageBuild.Invoke(null, new object[] { data, "visitor", "house", 1, 0, null }), Is.False);
        Assert.That(storageBuild.Invoke(null, new object[] { data, "owner", "house", 0, 0, null }), Is.False);
        object[] build = { data, "owner", "house", 63, 0, null };
        Assert.That(storageBuild.Invoke(null, build), Is.True);
        Assert.That(build[4], Is.EqualTo(1000));
        Assert.That(medicalBuild.Invoke(null, new object[] { data, "owner", "house", 63, 0, null }), Is.False);
        object loaded = JsonUtility.FromJson(JsonUtility.ToJson(data), dataType);
        IList houses = (IList)dataType.GetField("housingStructures").GetValue(loaded);
        object house = houses[0];
        Assert.That(house.GetType().GetField("storageTerminalTiles").GetValue(house), Is.EqualTo(1UL << 63));
        IList terminals = (IList)house.GetType().GetField("storageTerminals").GetValue(house);
        Assert.That(terminals.Count, Is.EqualTo(1));
        Assert.That(terminals[0].GetType().GetField("tileIndex").GetValue(terminals[0]), Is.EqualTo(63));
    }

    [Test]
    public void StorageTransfersRespectCapacityAndPreserveItemAttributes()
    {
        Type store = Type.GetType("HostInventoryStore, Assembly-CSharp");
        Type dataType = Type.GetType("HostInventoryStore+SaveData, Assembly-CSharp");
        Type itemType = Type.GetType("HostInventoryStore+SavedItem, Assembly-CSharp");
        Type inventory = Type.GetType("PlayerInventory, Assembly-CSharp");
        BindingFlags flags = BindingFlags.Static | BindingFlags.NonPublic;
        MethodInfo transfer = inventory.GetMethod("TryTransferHousingStorageItems", flags);
        MethodInfo toSlot = inventory.GetMethod("ToInventorySlot", flags);
        object data = JsonUtility.FromJson(
            "{\"players\":[{\"playerId\":\"owner\",\"items\":[{\"itemId\":\"resource\",\"itemName\":\"Resource\","
            + "\"count\":2,\"quality\":750,\"conductivity\":800}]}],"
            + "\"housingStructures\":[{\"structureId\":\"house\",\"ownerPlayerId\":\"owner\","
            + "\"storageTerminalTiles\":1,\"storageTerminals\":[{\"tileIndex\":0,\"items\":[]}]}]}", dataType);
        IList players = (IList)dataType.GetField("players").GetValue(data);
        IList items = (IList)players[0].GetType().GetField("items").GetValue(players[0]);
        IList houses = (IList)dataType.GetField("housingStructures").GetValue(data);
        IList terminals = (IList)houses[0].GetType().GetField("storageTerminals").GetValue(houses[0]);
        IList storage = (IList)terminals[0].GetType().GetField("items").GetValue(terminals[0]);
        for (int i = 0; i < 50; i++)
        {
            object filler = Activator.CreateInstance(itemType);
            itemType.GetField("itemId").SetValue(filler, "filler" + i);
            itemType.GetField("itemName").SetValue(filler, "Filler");
            itemType.GetField("count").SetValue(filler, 1);
            storage.Add(filler);
        }
        object expected = toSlot.Invoke(null, new[] { items[0] });
        object[] full = { items, storage, 0, true, expected, null };
        Assert.That(transfer.Invoke(null, full), Is.False);
        Assert.That(items.Count, Is.EqualTo(1));
        Assert.That(storage.Count, Is.EqualTo(50));

        storage.RemoveAt(49);
        object[] deposit = { items, storage, 0, true, expected, null };
        Assert.That(transfer.Invoke(null, deposit), Is.True);
        Assert.That(items.Count, Is.Zero);
        Assert.That(storage.Count, Is.EqualTo(50));
        object restored = JsonUtility.FromJson(JsonUtility.ToJson(data), dataType);
        IList restoredHouses = (IList)dataType.GetField("housingStructures").GetValue(restored);
        IList restoredTerminals = (IList)restoredHouses[0].GetType().GetField("storageTerminals").GetValue(restoredHouses[0]);
        IList restoredStorage = (IList)restoredTerminals[0].GetType().GetField("items").GetValue(restoredTerminals[0]);
        Assert.That(itemType.GetField("quality").GetValue(restoredStorage[49]), Is.EqualTo(750));
        Assert.That(itemType.GetField("conductivity").GetValue(restoredStorage[49]), Is.EqualTo(800));
        object[] withdraw = { items, storage, 49, false, toSlot.Invoke(null, new[] { storage[49] }), null };
        Assert.That(transfer.Invoke(null, withdraw), Is.True);
        Assert.That(itemType.GetField("count").GetValue(items[0]), Is.EqualTo(2));
        object[] stale = { items, storage, 49, false, expected, null };
        Assert.That(transfer.Invoke(null, stale), Is.False);
        Assert.That(items.Count, Is.EqualTo(1));
        Assert.That(storage.Count, Is.EqualTo(49));
    }

    [Test]
    public void HousingInteriorSettingsPreserveLegacyDefaultsAndPersistIndependently()
    {
        Type store = Type.GetType("HostInventoryStore, Assembly-CSharp");
        Type dataType = Type.GetType("HostInventoryStore+SaveData, Assembly-CSharp");
        BindingFlags flags = BindingFlags.Static | BindingFlags.NonPublic;
        MethodInfo setLock = store.GetMethod("SetHousingFloorLocked", flags);
        MethodInfo setLight = store.GetMethod("SetHousingWallLight", flags);
        MethodInfo build = store.GetMethod("BuildHousingMedicalTerminal", flags);
        MethodInfo clone = store.GetMethod("CloneHousingStructure", flags);
        object data = JsonUtility.FromJson(
            "{\"players\":[{\"playerId\":\"owner\",\"credits\":2000}],"
            + "\"housingStructures\":[{\"structureId\":\"house\",\"ownerPlayerId\":\"owner\",\"size\":0}]}",
            dataType);
        IList houses = (IList)dataType.GetField("housingStructures").GetValue(data);
        object legacyClone = clone.Invoke(null, new[] { houses[0] });
        Assert.That(legacyClone.GetType().GetField("wallLightBrightness").GetValue(legacyClone),
            Is.EqualTo(new[] { 1, 1, 1, 1 }));

        object[] visitorLock = { data, "visitor", "house", true, null };
        Assert.That(setLock.Invoke(null, visitorLock), Is.False);
        object[] ownerLock = { data, "owner", "house", true, null };
        Assert.That(setLock.Invoke(null, ownerLock), Is.True);
        object[] lockedBuild = { data, "owner", "house", 0, 0, null };
        Assert.That(build.Invoke(null, lockedBuild), Is.False);
        object[] light = { data, "house", 2, 8, null };
        Assert.That(setLight.Invoke(null, light), Is.True);
        object[] off = { data, "house", 0, 0, null };
        Assert.That(setLight.Invoke(null, off), Is.True);

        object loaded = JsonUtility.FromJson(JsonUtility.ToJson(data), dataType);
        IList loadedHouses = (IList)dataType.GetField("housingStructures").GetValue(loaded);
        object saved = clone.Invoke(null, new[] { loadedHouses[0] });
        Assert.That(saved.GetType().GetField("floorTilesLocked").GetValue(saved), Is.True);
        Assert.That(saved.GetType().GetField("wallLightBrightness").GetValue(saved), Is.EqualTo(new[] { 0, 1, 8, 1 }));
        object[] unlock = { loaded, "owner", "house", false, null };
        Assert.That(setLock.Invoke(null, unlock), Is.True);
        object[] unlockedBuild = { loaded, "owner", "house", 0, 0, null };
        Assert.That(build.Invoke(null, unlockedBuild), Is.True);
    }

    [UnityTest]
    public IEnumerator HouseLockBlocksFloorSelectionAndWallLightsRemainClickableThroughCutaway()
    {
        Type housingType = Type.GetType("HousingStructure, Assembly-CSharp");
        Type interactionType = Type.GetType("PlayerInteraction, Assembly-CSharp");
        Vector3 position = new Vector3(10000f, 1000f, 10000f);
        Component house = (Component)housingType.GetMethod("CreateOrUpdate").Invoke(null, new object[]
        {
            "interior-settings-test", "owner", "Owner", "Home", 0, position, 0, 0, 0f, false
        });
        GameObject playerObject = new GameObject("Interior visitor");
        Component interaction = playerObject.AddComponent(interactionType);
        GameObject cameraObject = new GameObject("Interior camera", typeof(Camera));
        Camera camera = cameraObject.GetComponent<Camera>();
        try
        {
            playerObject.transform.position = position + Vector3.up * 1.4f;
            MethodInfo ownedInterior = housingType.GetMethod("FindOwnedInterior");
            Assert.That(ownedInterior.Invoke(null, new object[] { "owner", playerObject.transform.position }), Is.EqualTo(house));
            Assert.That(ownedInterior.Invoke(null, new object[] { "visitor", playerObject.transform.position }), Is.Null);
            Assert.That(ownedInterior.Invoke(null, new object[] { "owner", position + Vector3.right * 20f }), Is.Null);
            camera.transform.position = position + Vector3.up * 15f;
            camera.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            camera.orthographic = true;
            camera.orthographicSize = 5f;
            interactionType.GetField("mainCamera", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(interaction, camera);
            house.transform.Find("Roof").GetComponent<Renderer>().enabled = false;
            MethodInfo settings = housingType.GetMethod("SetInteriorSettings");
            settings.Invoke(house, new object[] { true, new[] { 0, 1, 5, 10 } });
            Physics.SyncTransforms();
            MethodInfo select = interactionType.GetMethod("SelectWorldTarget", BindingFlags.Instance | BindingFlags.NonPublic);
            Transform tile = house.transform.Find("Floor tile 2,2");
            select.Invoke(interaction, new object[] { (Vector2)camera.WorldToScreenPoint(tile.position), Vector2.zero });
            Assert.That(interactionType.GetField("housingTileOpen", BindingFlags.Instance | BindingFlags.NonPublic)
                .GetValue(interaction), Is.False);
            Assert.That(housingType.GetMethod("CanBuildMedicalTerminal").Invoke(house, new object[] { 9 }), Is.False);

            for (int i = 0; i < 4; i++)
            {
                Transform cube = house.transform.Find($"Wall light cube {i + 1}");
                Assert.That(cube, Is.Not.Null);
                Assert.That(cube.GetComponent<Light>().intensity, Is.EqualTo(new[] { 0, 1, 5, 10 }[i]));
                select.Invoke(interaction, new object[] { (Vector2)camera.WorldToScreenPoint(cube.position), Vector2.zero });
                Assert.That(interactionType.GetField("selectedWallLight", BindingFlags.Instance | BindingFlags.NonPublic)
                    .GetValue(interaction), Is.EqualTo(i));
                Assert.That(interactionType.GetField("housingLightOpen", BindingFlags.Instance | BindingFlags.NonPublic)
                    .GetValue(interaction), Is.True);
            }
            settings.Invoke(house, new object[] { false, new[] { 0, 1, 5, 10 } });
            select.Invoke(interaction, new object[] { (Vector2)camera.WorldToScreenPoint(tile.position), Vector2.zero });
            Assert.That(interactionType.GetField("housingTileOpen", BindingFlags.Instance | BindingFlags.NonPublic)
                .GetValue(interaction), Is.True);
            house.transform.rotation = Quaternion.Euler(0f, 90f, 0f);
            Assert.That(house.transform.Find("Wall light cube 3").GetComponent<Light>().intensity, Is.EqualTo(5f));
            yield return null;
        }
        finally
        {
            Object.Destroy(house.gameObject);
            Object.Destroy(playerObject);
            Object.Destroy(cameraObject);
        }
    }

    [UnityTest]
    public IEnumerator DroppedItemCanBeSelectedThroughHouseCutaway()
    {
        Type housingType = Type.GetType("HousingStructure, Assembly-CSharp");
        Type interactionType = Type.GetType("PlayerInteraction, Assembly-CSharp");
        Type pickupType = Type.GetType("WorldPickup, Assembly-CSharp");
        Type outlineType = Type.GetType("SelectionOutline, Assembly-CSharp");
        Vector3 position = new Vector3(11000f, 1000f, 11000f);
        Component house = (Component)housingType.GetMethod("CreateOrUpdate").Invoke(null, new object[]
        {
            "pickup-cutaway-test", "owner", "Owner", "Home", 0, position, 0, 0, 0f, false
        });
        GameObject player = new GameObject("Interior pickup player");
        GameObject cameraObject = new GameObject("Interior pickup camera", typeof(Camera));
        GameObject blocker = null;
        Component pickup = null;
        try
        {
            Component interaction = player.AddComponent(interactionType);
            player.transform.position = position + Vector3.up * 1.4f;
            Camera camera = cameraObject.GetComponent<Camera>();
            camera.transform.position = position + Vector3.up * 15f;
            camera.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            camera.orthographic = true;
            camera.orthographicSize = 5f;
            interactionType.GetField("mainCamera", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(interaction, camera);
            house.transform.Find("Roof").GetComponent<Renderer>().enabled = false;

            const string pickupId = "drop-house-test";
            pickupType.GetMethod("SpawnDroppedReplica").Invoke(null, new object[]
            {
                pickupId, "metal", "Metal", 1, position + new Vector3(1.5f, 0.91f, 0f),
                0, 0, 0, 0, 0f, 0, 0, 0, 0
            });
            foreach (Object candidate in Object.FindObjectsByType(pickupType, FindObjectsInactive.Exclude))
            {
                if ((string)pickupType.GetProperty("PickupId").GetValue(candidate) == pickupId)
                    pickup = (Component)candidate;
            }
            Assert.That(pickup, Is.Not.Null);
            Physics.SyncTransforms();
            MethodInfo select = interactionType.GetMethod("SelectWorldTarget",
                BindingFlags.Instance | BindingFlags.NonPublic);
            object[] click = { (Vector2)camera.WorldToScreenPoint(pickup.transform.position), Vector2.zero };
            select.Invoke(interaction, click);
            Component outline = player.GetComponent(outlineType);
            Assert.That(outlineType.GetProperty("Target").GetValue(outline), Is.EqualTo(pickup.transform));
            select.Invoke(interaction, click);
            Assert.That(interactionType.GetField("radialMenuOpen", BindingFlags.Instance | BindingFlags.NonPublic)
                .GetValue(interaction), Is.True);
            Assert.That(interactionType.GetField("selectedPickup", BindingFlags.Instance | BindingFlags.NonPublic)
                .GetValue(interaction), Is.EqualTo(pickup));

            blocker = GameObject.CreatePrimitive(PrimitiveType.Cube);
            blocker.transform.position = pickup.transform.position + Vector3.up * 2f;
            Physics.SyncTransforms();
            select.Invoke(interaction, click);
            Assert.That(outlineType.GetProperty("Target").GetValue(outline), Is.Null,
                "Visible objects should still block selection.");

            blocker.SetActive(false);
            player.transform.position = position + new Vector3(10f, 1.4f, 0f);
            select.Invoke(interaction, click);
            Assert.That(outlineType.GetProperty("Target").GetValue(outline), Is.EqualTo(house.transform),
                "A player outside the house must not select through its roof.");
            yield return null;
        }
        finally
        {
            Object.Destroy(house.gameObject);
            Object.Destroy(player);
            Object.Destroy(cameraObject);
            if (pickup != null) Object.Destroy(pickup.gameObject);
            if (blocker != null) Object.Destroy(blocker);
        }
    }

    [UnityTest]
    public IEnumerator EveryHouseSizeHasFourDimWallLights()
    {
        Type housingType = Type.GetType("HousingStructure, Assembly-CSharp");
        for (int size = 0; size < 3; size++)
        {
            Component house = (Component)housingType.GetMethod("CreateOrUpdate").Invoke(null, new object[]
            {
                $"light-size-test-{size}", "owner", "Owner", "Home", size,
                new Vector3(10000f + size * 100f, 1000f, 10000f), 0, 0, 0f, false
            });
            try
            {
                for (int i = 0; i < 4; i++)
                {
                    Transform cube = house.transform.Find($"Wall light cube {i + 1}");
                    Assert.That(cube, Is.Not.Null, $"Size {size} wall {i}");
                    Assert.That(cube.GetComponent<Collider>().enabled, Is.True);
                    Assert.That(cube.GetComponent<Light>().intensity, Is.EqualTo(1f));
                }
            }
            finally
            {
                Object.Destroy(house.gameObject);
            }
        }
        yield return null;
    }

    [UnityTest]
    public IEnumerator HouseEntranceLightFlickersAndRestoresItsGlow()
    {
        Type housingType = Type.GetType("HousingStructure, Assembly-CSharp");
        Component house = (Component)housingType.GetMethod("CreateOrUpdate").Invoke(null, new object[]
        {
            "house-exterior-light-flicker-test", "owner", "Owner", "Home", 0,
            new Vector3(10000f, 1000f, 10000f), 0, 0, 0f, false
        });
        try
        {
            Transform cube = house.transform.Find("House door light cube");
            Transform door = house.transform.Find("Sliding door");
            Assert.That(cube.localPosition.y,
                Is.GreaterThan(door.localPosition.y + door.localScale.y * 0.5f));
            Light light = cube.GetComponent<Light>();
            Type flickerType = Type.GetType("TerminalLightFlicker, Assembly-CSharp");
            Assert.That(flickerType, Is.Not.Null);
            Component flicker = cube.GetComponent(flickerType);
            Assert.That(flicker, Is.Not.Null);
            Material material = cube.GetComponent<Renderer>().sharedMaterial;
            float baseIntensity = light.intensity;
            Color baseEmission = material.GetColor("_EmissionColor");
            MethodInfo updateFlicker = flickerType.GetMethod("Update", BindingFlags.Instance | BindingFlags.NonPublic);
            flickerType.GetField("nextFlickerTime", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(flicker, Time.time - 1f);

            updateFlicker.Invoke(flicker, null);
            Assert.That(light.intensity, Is.LessThan(baseIntensity));
            Assert.That(material.GetColor("_EmissionColor").maxColorComponent,
                Is.LessThan(baseEmission.maxColorComponent));

            flickerType.GetField("flickerEndTime", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(flicker, Time.time - 1f);
            updateFlicker.Invoke(flicker, null);
            Assert.That(light.intensity, Is.EqualTo(baseIntensity));
            Assert.That(material.GetColor("_EmissionColor"), Is.EqualTo(baseEmission));
            Assert.That((float)flickerType.GetField("nextFlickerTime",
                BindingFlags.Instance | BindingFlags.NonPublic).GetValue(flicker), Is.GreaterThan(Time.time));
        }
        finally
        {
            Object.Destroy(house.gameObject);
        }

        yield return null;
    }

    [UnityTest]
    public IEnumerator HousingInteriorSettingsSynchronizeThroughHostRpc()
    {
        Type services = Type.GetType("Unity.Services.Core.UnityServices, Unity.Services.Core");
        var initialize = (System.Threading.Tasks.Task)services.GetMethod("InitializeAsync", Type.EmptyTypes)
            .Invoke(null, null);
        yield return new WaitUntil(() => initialize.IsCompleted);
        Assert.That(initialize.IsFaulted, Is.False);
        Type authType = Type.GetType("Unity.Services.Authentication.AuthenticationService, Unity.Services.Authentication");
        object auth = authType.GetProperty("Instance").GetValue(null);
        if ((bool)auth.GetType().GetProperty("IsSignedIn").GetValue(auth))
            Assert.Ignore("The test requires an unsigned session.");

        Type managerType = Type.GetType("Unity.Netcode.NetworkManager, Unity.Netcode.Runtime");
        Type networkObjectType = Type.GetType("Unity.Netcode.NetworkObject, Unity.Netcode.Runtime");
        Type transportType = Type.GetType("Unity.Netcode.Transports.SinglePlayer.SinglePlayerTransport, Unity.Netcode.Runtime");
        Type inventoryType = Type.GetType("PlayerInventory, Assembly-CSharp");
        Type housingType = Type.GetType("HousingStructure, Assembly-CSharp");
        Type savedType = Type.GetType("HostInventoryStore+SavedHousingStructure, Assembly-CSharp");
        Type rpcParamsType = Type.GetType("Unity.Netcode.ClientRpcParams, Unity.Netcode.Runtime");
        GameObject managerObject = new GameObject("Interior synchronization host");
        Component networkManager = managerObject.AddComponent(managerType);
        object config = managerType.GetField("NetworkConfig").GetValue(networkManager);
        if (config == null)
        {
            config = Activator.CreateInstance(managerType.GetField("NetworkConfig").FieldType);
            managerType.GetField("NetworkConfig").SetValue(networkManager, config);
        }
        config.GetType().GetField("NetworkTransport").SetValue(config, managerObject.AddComponent(transportType));
        config.GetType().GetField("EnableSceneManagement").SetValue(config, false);
        GameObject playerObject = new GameObject("Interior synchronization player");
        Component house = null;
        try
        {
            Assert.That((bool)managerType.GetMethod("StartHost").Invoke(networkManager, null), Is.True);
            Component networkObject = playerObject.AddComponent(networkObjectType);
            networkObjectType.GetField("GlobalObjectIdHash", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(networkObject, 63421u);
            Component inventory = playerObject.AddComponent(inventoryType);
            LogAssert.Expect(LogType.Error, "Cannot load inventory because the player is not signed in.");
            networkObjectType.GetMethod("SpawnAsPlayerObject").Invoke(networkObject, new object[] { 0UL, true });

            object saved = Activator.CreateInstance(savedType);
            savedType.GetField("structureId").SetValue(saved, "interior-rpc-test");
            savedType.GetField("ownerPlayerId").SetValue(saved, "owner");
            savedType.GetField("floorTilesLocked").SetValue(saved, true);
            savedType.GetField("storageTerminalTiles").SetValue(saved, 1UL << 63);
            savedType.GetField("wallLightBrightness").SetValue(saved, new[] { 0, 3, 5, 10 });
            inventoryType.GetMethod("SyncHousingStructure", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(inventory, new[] { saved, Activator.CreateInstance(rpcParamsType) });
            yield return null;
            house = (Component)housingType.GetMethod("GetById").Invoke(null, new object[] { "interior-rpc-test" });
            Assert.That(house, Is.Not.Null);
            Assert.That(housingType.GetProperty("FloorTilesLocked").GetValue(house), Is.True);
            Assert.That(housingType.GetMethod("IsStorageTerminal").Invoke(house, new object[] { 63 }), Is.True);
            for (int i = 0; i < 4; i++)
                Assert.That(house.transform.Find($"Wall light cube {i + 1}").GetComponent<Light>().intensity,
                    Is.EqualTo(new[] { 0f, 3f, 5f, 10f }[i]));
        }
        finally
        {
            managerType.GetMethod("Shutdown", new[] { typeof(bool) }).Invoke(networkManager, new object[] { false });
            if (house != null) Object.Destroy(house.gameObject);
            Object.Destroy(playerObject);
            Object.Destroy(managerObject);
        }
    }

    [UnityTest]
    public IEnumerator SmallHouseTilesAreClickableThroughCutawayAndTerminalsFollowRotation()
    {
        Type housingType = Type.GetType("HousingStructure, Assembly-CSharp");
        Type interactionType = Type.GetType("PlayerInteraction, Assembly-CSharp");
        Vector3 position = new Vector3(10000f, 1000f, 10000f);
        Component house = (Component)housingType.GetMethod("CreateOrUpdate").Invoke(null, new object[]
        {
            "floor-test", "owner", "Owner", "Home", 0, position, 0, 0, 0f, false
        });
        GameObject playerObject = new GameObject("Floor selection player");
        Component interaction = playerObject.AddComponent(interactionType);
        GameObject cameraObject = new GameObject("Floor selection camera", typeof(Camera));
        GameObject obstacle = null;
        Camera camera = cameraObject.GetComponent<Camera>();
        try
        {
            playerObject.transform.position = position + Vector3.up * 1.4f;
            cameraObject.transform.position = position + Vector3.up * 15f;
            cameraObject.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            camera.orthographic = true;
            camera.orthographicSize = 5f;
            interactionType.GetField("mainCamera", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(interaction, camera);
            house.transform.Find("Roof").GetComponent<Renderer>().enabled = false;
            Physics.SyncTransforms();
            MethodInfo select = interactionType.GetMethod("SelectWorldTarget", BindingFlags.Instance | BindingFlags.NonPublic);
            FieldInfo selectedTile = interactionType.GetField("selectedHouseTile", BindingFlags.Instance | BindingFlags.NonPublic);
            for (int i = 0; i < 64; i++)
            {
                Transform tile = house.transform.Find($"Floor tile {i % 8 + 1},{i / 8 + 1}");
                Assert.That(tile, Is.Not.Null);
                Vector3 screenPoint = camera.WorldToScreenPoint(tile.position);
                select.Invoke(interaction, new object[] { (Vector2)screenPoint, Vector2.zero });
                Assert.That(selectedTile.GetValue(interaction), Is.EqualTo(i), $"Tile {i} was not selectable.");
            }
            Assert.That((bool)interactionType.GetField("housingTileOpen", BindingFlags.Instance | BindingFlags.NonPublic)
                .GetValue(interaction), Is.True);

            MethodInfo canBuild = housingType.GetMethod("CanBuildMedicalTerminal");
            Assert.That(canBuild.Invoke(house, new object[] { 63 }), Is.True);
            obstacle = GameObject.CreatePrimitive(PrimitiveType.Cube);
            obstacle.transform.position = house.transform.Find("Floor tile 8,8").position + Vector3.up * 0.5f;
            Physics.SyncTransforms();
            Assert.That(canBuild.Invoke(house, new object[] { 63 }), Is.False);
            Object.DestroyImmediate(obstacle);
            obstacle = null;
            housingType.GetMethod("SetMedicalTerminalTiles").Invoke(house, new object[] { 1UL << 63 });
            Assert.That(canBuild.Invoke(house, new object[] { 63 }), Is.False);
            Transform terminal = house.transform.Find("MT-01 Medical Terminal 63");
            Assert.That(terminal, Is.Not.Null);
            Material bodyMaterial = Resources.Load<Material>("TerminalBody");
            Assert.That(bodyMaterial, Is.Not.Null);
            Assert.That(terminal.Find("Terminal body").GetComponent<Renderer>().sharedMaterial, Is.EqualTo(bodyMaterial));
            Material medicalScreen = terminal.Find("Glowing red screen").GetComponent<Renderer>().sharedMaterial;
            Assert.That(medicalScreen.IsKeywordEnabled("_EMISSION"), Is.True);
            Assert.That(medicalScreen.GetColor("_EmissionColor").r, Is.GreaterThan(1f));
            housingType.GetMethod("SetStorageTerminalTiles").Invoke(house, new object[] { 1UL << 62 });
            Transform storage = house.transform.Find("Storage Terminal 62");
            Assert.That(storage, Is.Not.Null);
            Assert.That(storage.Find("Storage terminal body").GetComponent<Renderer>().sharedMaterial, Is.EqualTo(bodyMaterial));
            Material storageScreen = storage.Find("Storage terminal screen").GetComponent<Renderer>().sharedMaterial;
            Assert.That(storageScreen.IsKeywordEnabled("_EMISSION"), Is.True);
            Assert.That(storageScreen.GetColor("_EmissionColor").b, Is.GreaterThan(1f));
            Assert.That(terminal.Find("Medical terminal nameplate").GetComponent("TextMeshPro")
                .GetType().GetProperty("text").GetValue(terminal.Find("Medical terminal nameplate").GetComponent("TextMeshPro")),
                Is.EqualTo("MT-01 Medical Terminal"));
            MethodInfo inRange = housingType.GetMethod("IsMedicalTerminalInRange");
            Vector3 nearby = terminal.position + Vector3.up;
            Assert.That(inRange.Invoke(null, new object[] { nearby }), Is.True);
            Assert.That(inRange.Invoke(null, new object[] { position + Vector3.up }), Is.False);
            house.transform.rotation = Quaternion.Euler(0f, 90f, 0f);
            Assert.That(inRange.Invoke(null, new object[] { terminal.position + Vector3.up }), Is.True);
            yield return null;
        }
        finally
        {
            Object.Destroy(house.gameObject);
            Object.Destroy(playerObject);
            Object.Destroy(cameraObject);
            if (obstacle != null) Object.Destroy(obstacle);
        }
    }

    [UnityTest]
    public IEnumerator MedicalTerminalRestoresNearbyPlayersHealthAndActionWithoutReviving()
    {
        Type housingType = Type.GetType("HousingStructure, Assembly-CSharp");
        Type managerType = Type.GetType("Unity.Netcode.NetworkManager, Unity.Netcode.Runtime");
        Type networkObjectType = Type.GetType("Unity.Netcode.NetworkObject, Unity.Netcode.Runtime");
        Type transportType = Type.GetType("Unity.Netcode.Transports.SinglePlayer.SinglePlayerTransport, Unity.Netcode.Runtime");
        Type hamType = Type.GetType("PlayerHAM, Assembly-CSharp");
        GameObject managerObject = new GameObject("Medical terminal test host");
        Component networkManager = managerObject.AddComponent(managerType);
        object config = managerType.GetField("NetworkConfig").GetValue(networkManager);
        if (config == null)
        {
            config = Activator.CreateInstance(managerType.GetField("NetworkConfig").FieldType);
            managerType.GetField("NetworkConfig").SetValue(networkManager, config);
        }
        config.GetType().GetField("NetworkTransport").SetValue(config, managerObject.AddComponent(transportType));
        config.GetType().GetField("EnableSceneManagement").SetValue(config, false);
        Vector3 position = new Vector3(10000f, 1000f, 10000f);
        Component house = (Component)housingType.GetMethod("CreateOrUpdate").Invoke(null, new object[]
        {
            "healing-test", "someone-else", "Owner", "Home", 0, position, 0, 0, 0f, false
        });
        GameObject playerObject = new GameObject("Medical terminal visitor");
        try
        {
            Assert.That((bool)managerType.GetMethod("StartHost").Invoke(networkManager, null), Is.True);
            Component networkObject = playerObject.AddComponent(networkObjectType);
            networkObjectType.GetField("GlobalObjectIdHash", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(networkObject, 54321u);
            Component ham = playerObject.AddComponent(hamType);
            networkObjectType.GetMethod("SpawnAsPlayerObject").Invoke(networkObject, new object[] { 0UL, true });
            hamType.GetField("profileHamLoaded", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(ham, true);
            MethodInfo damage = hamType.GetMethod("ApplyDamage");
            damage.Invoke(ham, new object[] { 30f, 30f, 0f });
            housingType.GetMethod("SetMedicalTerminalTiles").Invoke(house, new object[] { 1UL });
            playerObject.transform.position = position + new Vector3(-3.5f, 1.4f, -2.5f);
            yield return new WaitForSeconds(0.3f);
            float health = (float)hamType.GetProperty("Health").GetValue(ham);
            float action = (float)hamType.GetProperty("Action").GetValue(ham);
            Assert.That(health, Is.GreaterThan(70.5f));
            Assert.That(action, Is.GreaterThan(health));
            Assert.That(hamType.GetProperty("Mind").GetValue(ham), Is.EqualTo(100f));
            playerObject.transform.position = position + new Vector3(0f, 1.4f, 0f);
            yield return new WaitForSeconds(0.2f);
            Assert.That(hamType.GetProperty("Health").GetValue(ham), Is.EqualTo(health));
            playerObject.transform.position = position + new Vector3(-3.5f, 1.4f, -2.5f);
            damage.Invoke(ham, new object[] { 0f, 100f, 0f });
            yield return new WaitForSeconds(0.2f);
            Assert.That(hamType.GetProperty("Action").GetValue(ham), Is.EqualTo(0f));
        }
        finally
        {
            managerType.GetMethod("Shutdown", new[] { typeof(bool) }).Invoke(networkManager, new object[] { false });
            Object.Destroy(playerObject);
            Object.Destroy(house.gameObject);
            Object.Destroy(managerObject);
        }
    }

    [Test]
    public void HousingDoorProximityFollowsHouseRotation()
    {
        GameObject house = new GameObject("Housing door proximity test");
        try
        {
            Type housingType = Type.GetType("HousingStructure, Assembly-CSharp");
            Component structure = house.AddComponent(housingType);
            MethodInfo nearDoor = housingType.GetMethod("IsNearDoor");
            Assert.That(nearDoor.Invoke(structure, new object[] { new Vector3(0f, 0f, 5f) }), Is.True);
            Assert.That(nearDoor.Invoke(structure, new object[] { new Vector3(5f, 0f, 0f) }), Is.False);
            house.transform.rotation = Quaternion.Euler(0f, 90f, 0f);
            Assert.That(nearDoor.Invoke(structure, new object[] { new Vector3(5f, 0f, 0f) }), Is.True);
            Assert.That(nearDoor.Invoke(structure, new object[] { new Vector3(0f, 0f, 5f) }), Is.False);
        }
        finally
        {
            Object.DestroyImmediate(house);
        }
    }

    [UnityTest]
    public IEnumerator HouseDoorSlidesAndRotationRejectsObstacles()
    {
        Type housingType = Type.GetType("HousingStructure, Assembly-CSharp");
        MethodInfo create = housingType.GetMethod("CreateOrUpdate");
        Vector3 position = new Vector3(10000f, 1000f, 10000f);
        Component structure = (Component)create.Invoke(null, new object[]
        {
            "housing-door-test", "owner", "Karl Amo", "Home", 2, position, 0, 0, 0f, false
        });
        GameObject playerObject = new GameObject("Housing rotation player");
        GameObject obstacle = null;
        try
        {
            Transform door = structure.transform.Find("Sliding door");
            Assert.That(door, Is.Not.Null);
            Assert.That(door.GetComponent<Collider>(), Is.Not.Null);
            Assert.That(structure.GetComponent<Collider>(), Is.Null);
            Assert.That(structure.transform.Find("House door light cube"), Is.Not.Null);
            Assert.That(structure.transform.Find("Engine Steam Audio 1").GetComponent<AudioSource>().clip, Is.Not.Null);
            Component label = structure.transform.Find("House nameplate").GetComponent("TextMeshPro");
            Assert.That(label.GetType().GetProperty("text").GetValue(label), Does.Contain("Owner: Karl Amo"));

            housingType.GetMethod("SetDoorOpen").Invoke(structure, new object[] { true, true });
            yield return new WaitForSeconds(1f);
            Assert.That(door.localPosition.x, Is.GreaterThan(1.9f));

            MethodInfo canRotate = housingType.GetMethod("CanRotate");
            Physics.SyncTransforms();
            Assert.That(canRotate.Invoke(structure, new object[] { 1, playerObject.transform }), Is.True);
            obstacle = GameObject.CreatePrimitive(PrimitiveType.Cube);
            obstacle.transform.position = position + new Vector3(0f, 1f, 9f);
            Physics.SyncTransforms();
            Assert.That(canRotate.Invoke(structure, new object[] { 1, playerObject.transform }), Is.False);
        }
        finally
        {
            if (obstacle != null) Object.Destroy(obstacle);
            Object.Destroy(playerObject);
            Object.Destroy(structure.gameObject);
        }
    }

    [UnityTest]
    public IEnumerator SmallHouseHasEightByEightByFourClearInterior()
    {
        Type housingType = Type.GetType("HousingStructure, Assembly-CSharp");
        MethodInfo create = housingType.GetMethod("CreateOrUpdate");
        Vector3 position = new Vector3(10000f, 1000f, 10000f);
        Component structure = (Component)create.Invoke(null, new object[]
        {
            "small-house-dimensions-test", "owner", "Karl Amo", "Home", 0, position, 0, 0, 0f, false
        });
        GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
        GameObject obstacle = GameObject.CreatePrimitive(PrimitiveType.Cube);
        GameObject placementPlayer = new GameObject("House placement player");
        try
        {
            Physics.SyncTransforms();
            Bounds left = structure.transform.Find("Left wall").GetComponent<Collider>().bounds;
            Bounds right = structure.transform.Find("Right wall").GetComponent<Collider>().bounds;
            Bounds rear = structure.transform.Find("Rear wall").GetComponent<Collider>().bounds;
            Bounds front = structure.transform.Find("Front left wall").GetComponent<Collider>().bounds;
            Bounds floor = structure.transform.Find("Foundation").GetComponent<Collider>().bounds;
            Bounds roof = structure.transform.Find("Roof").GetComponent<Collider>().bounds;
            Assert.That(right.min.x - left.max.x, Is.EqualTo(8f).Within(0.001f));
            Assert.That(front.min.z - rear.max.z, Is.EqualTo(8f).Within(0.001f));
            Assert.That(roof.min.y - floor.max.y, Is.EqualTo(4f).Within(0.001f));

            Vector3 placement = position + Vector3.right * 30f;
            ground.transform.position = placement + Vector3.down * 0.5f;
            ground.transform.localScale = new Vector3(20f, 1f, 20f);
            obstacle.transform.position = placement + new Vector3(4.65f, 1f, 0f);
            obstacle.transform.localScale = Vector3.one * 0.1f;
            placementPlayer.transform.position = placement + Vector3.back * 6f;
            Physics.SyncTransforms();
            MethodInfo validate = housingType.GetMethod("TryGetPlacementPosition");
            object[] args = { placement, 0, placementPlayer.transform, Vector3.zero };
            Assert.That(validate.Invoke(null, args), Is.False);
            obstacle.SetActive(false);
            Physics.SyncTransforms();
            Assert.That(validate.Invoke(null, args), Is.True);
            yield return null;
        }
        finally
        {
            Object.Destroy(structure.gameObject);
            Object.Destroy(ground);
            Object.Destroy(obstacle);
            Object.Destroy(placementPlayer);
        }
    }

    [Test]
    public void HousingStructureContainmentRecognizesInteriorAndExteriorPositions()
    {
        Type housingType = Type.GetType("HousingStructure, Assembly-CSharp");
        GameObject structureObject = new GameObject("Housing containment test");
        Component structure = structureObject.AddComponent(housingType);
        Vector3 position = new Vector3(10000f, 1000f, 10000f);
        try
        {
            structure.transform.position = position;
            housingType.GetProperty("Size").GetSetMethod(true).Invoke(structure, new object[] { 0 });
            MethodInfo containsPlayer = housingType.GetMethod("ContainsPlayerInAnyStructure");

            Assert.That(containsPlayer.Invoke(null, new object[] { position + Vector3.up }), Is.EqualTo(true));
            Assert.That(containsPlayer.Invoke(null, new object[] { position + Vector3.up + Vector3.right * 10f }),
                Is.EqualTo(false));
        }
        finally
        {
            Object.DestroyImmediate(structureObject);
        }
    }

    [UnityTest]
    public IEnumerator HouseCutawayFollowsLocalPlayerAndCameraWithoutChangingCollisions()
    {
        Type housingType = Type.GetType("HousingStructure, Assembly-CSharp");
        Type managerType = Type.GetType("Unity.Netcode.NetworkManager, Unity.Netcode.Runtime");
        Type networkObjectType = Type.GetType("Unity.Netcode.NetworkObject, Unity.Netcode.Runtime");
        Type transportType = Type.GetType(
            "Unity.Netcode.Transports.SinglePlayer.SinglePlayerTransport, Unity.Netcode.Runtime");
        GameObject managerObject = new GameObject("House cutaway network manager");
        Component networkManager = managerObject.AddComponent(managerType);
        FieldInfo configField = managerType.GetField("NetworkConfig");
        object config = configField.GetValue(networkManager);
        if (config == null)
        {
            config = Activator.CreateInstance(configField.FieldType);
            configField.SetValue(networkManager, config);
        }
        config.GetType().GetField("NetworkTransport").SetValue(config, managerObject.AddComponent(transportType));
        config.GetType().GetField("EnableSceneManagement").SetValue(config, false);
        GameObject localPlayer = new GameObject("House cutaway local player");
        GameObject cameraObject = new GameObject("House cutaway camera", typeof(Camera));
        cameraObject.tag = "MainCamera";
        GameObject outlineObject = new GameObject("House cutaway selection");
        Type outlineType = Type.GetType("SelectionOutline, Assembly-CSharp");
        Component outline = outlineObject.AddComponent(outlineType);
        Vector3 position = new Vector3(10000f, 1000f, 10000f);
        Component structure = (Component)housingType.GetMethod("CreateOrUpdate").Invoke(null, new object[]
        {
            "housing-cutaway-test", "someone-else", "Owner", "Home", 0, position, 0, 0, 0f, false
        });
        try
        {
            Assert.That((bool)managerType.GetMethod("StartHost").Invoke(networkManager, null), Is.True);
            Component playerNetworkObject = localPlayer.AddComponent(networkObjectType);
            networkObjectType.GetField("GlobalObjectIdHash", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(playerNetworkObject, 12345u);
            networkObjectType.GetMethod("SpawnAsPlayerObject")
                .Invoke(playerNetworkObject, new object[] { 0UL, true });
            localPlayer.transform.position = position + new Vector3(0f, 1.4f, 10f);
            cameraObject.transform.position = position + new Vector3(12f, 12f, 12f);
            yield return null;

            Transform roof = structure.transform.Find("Roof");
            Transform left = structure.transform.Find("Left wall");
            Transform right = structure.transform.Find("Right wall");
            Transform rear = structure.transform.Find("Rear wall");
            Transform front = structure.transform.Find("Front left wall");
            Transform door = structure.transform.Find("Sliding door");
            Assert.That(roof.GetComponent<Renderer>().enabled, Is.True);

            localPlayer.transform.position = position + Vector3.up * 1.4f;
            yield return null;
            Assert.That(roof.GetComponent<Renderer>().enabled, Is.False);
            Assert.That(right.GetComponent<Renderer>().enabled, Is.False);
            Assert.That(front.GetComponent<Renderer>().enabled, Is.False);
            Assert.That(door.GetComponent<Renderer>().enabled, Is.False);
            Assert.That(left.GetComponent<Renderer>().enabled, Is.True);
            Assert.That(rear.GetComponent<Renderer>().enabled, Is.True);
            Assert.That(roof.GetComponent<Collider>().enabled, Is.True);
            Assert.That(right.GetComponent<Collider>().enabled, Is.True);
            Assert.That(front.GetComponent<Collider>().enabled, Is.True);
            Assert.That(door.GetComponent<Collider>().enabled, Is.True);

            outlineType.GetMethod("SetTarget").Invoke(outline, new object[] { structure.transform });
            yield return null;
            GameObject selectionOrb = (GameObject)outlineType
                .GetField("selectionOrb", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(outline);
            Assert.That(selectionOrb.activeSelf, Is.True);
            Assert.That(roof.Find("Selection Outline"), Is.Null);
            Assert.That(front.Find("Selection Outline"), Is.Null);
            cameraObject.transform.position = position + new Vector3(-12f, 12f, -12f);
            yield return null;
            yield return null;
            Assert.That(left.GetComponent<Renderer>().enabled, Is.False);
            Assert.That(rear.GetComponent<Renderer>().enabled, Is.False);
            Assert.That(right.GetComponent<Renderer>().enabled, Is.True);
            Assert.That(front.GetComponent<Renderer>().enabled, Is.True);
            Assert.That(selectionOrb.activeSelf, Is.True);

            structure.transform.rotation = Quaternion.Euler(0f, 90f, 0f);
            cameraObject.transform.position = structure.transform.TransformPoint(new Vector3(12f, 12f, 12f));
            yield return null;
            Assert.That(right.GetComponent<Renderer>().enabled, Is.False);
            Assert.That(front.GetComponent<Renderer>().enabled, Is.False);
            localPlayer.transform.position = structure.transform.TransformPoint(new Vector3(10f, 1.4f, 0f));
            yield return null;
            yield return null;
            Assert.That(roof.GetComponent<Renderer>().enabled, Is.True);
            Assert.That(left.GetComponent<Renderer>().enabled, Is.True);
            Assert.That(right.GetComponent<Renderer>().enabled, Is.True);
            Assert.That(rear.GetComponent<Renderer>().enabled, Is.True);
            Assert.That(front.GetComponent<Renderer>().enabled, Is.True);
            Assert.That(selectionOrb.activeSelf, Is.True);

            localPlayer.transform.position = position + Vector3.up * 1.4f;
            yield return null;
            Assert.That(roof.GetComponent<Renderer>().enabled, Is.False);
            ((Behaviour)structure).enabled = false;
            Assert.That(roof.GetComponent<Renderer>().enabled, Is.True);
            ((Behaviour)structure).enabled = true;
            yield return null;
            Assert.That(roof.GetComponent<Renderer>().enabled, Is.False);
            networkObjectType.GetMethod("Despawn", new[] { typeof(bool) })
                .Invoke(playerNetworkObject, new object[] { true });
            yield return null;
            yield return null;
            Assert.That(roof.GetComponent<Renderer>().enabled, Is.True);
        }
        finally
        {
            managerType.GetMethod("Shutdown", new[] { typeof(bool) }).Invoke(networkManager, new object[] { false });
            Object.Destroy(structure.gameObject);
            Object.Destroy(localPlayer);
            Object.Destroy(cameraObject);
            Object.Destroy(outlineObject);
            Object.Destroy(managerObject);
        }
    }

    [UnityTest]
    public IEnumerator HouseNameplateKeepsItsBlackBackgroundWhenRenamed()
    {
        Type housingType = Type.GetType("HousingStructure, Assembly-CSharp");
        MethodInfo create = housingType.GetMethod("CreateOrUpdate");
        object[] state = { "housing-nameplate-test", "owner", "Karl Amo", "Home", 0,
            new Vector3(10000f, 1000f, 10000f), 0, 0, 0f, false };
        Component structure = (Component)create.Invoke(null, state);
        try
        {
            Transform label = structure.transform.Find("House nameplate");
            Component text = label.GetComponent("TextMeshPro");
            Transform background = label.Find("Nameplate Background");
            Renderer backgroundRenderer = background.GetComponent<Renderer>();
            Assert.That(text.GetType().GetProperty("color").GetValue(text), Is.EqualTo(Color.white));
            Assert.That(backgroundRenderer.enabled, Is.True);
            Assert.That(backgroundRenderer.sharedMaterial.color, Is.EqualTo(Color.black));

            state[3] = "A renamed house";
            create.Invoke(null, state);
            Bounds bounds = (Bounds)text.GetType().GetProperty("textBounds").GetValue(text);
            Assert.That(text.GetType().GetProperty("text").GetValue(text), Does.Contain("A renamed house"));
            Assert.That(backgroundRenderer.enabled, Is.True);
            Assert.That(bounds.size.x, Is.GreaterThan(0f));
            Assert.That(background.localScale.x, Is.EqualTo(bounds.size.x + 0.5f).Within(0.001f));
            Assert.That(background.localScale.y, Is.EqualTo(bounds.size.y + 0.3f).Within(0.001f));
            yield return null;
        }
        finally
        {
            Object.Destroy(structure.gameObject);
        }
    }

    [UnityTest]
    public IEnumerator HouseDoorPlaysSteamOnEveryOpening()
    {
        Type housingType = Type.GetType("HousingStructure, Assembly-CSharp");
        MethodInfo create = housingType.GetMethod("CreateOrUpdate");
        object[] state = { "housing-audio-test", "owner", "Karl Amo", "Home", 0,
            new Vector3(10000f, 1000f, 10000f), 0, 0, 0f, false };
        Component structure = (Component)create.Invoke(null, state);
        GameObject localPlayer = new GameObject("Local housing audio player");
        Type inventoryType = Type.GetType("PlayerInventory, Assembly-CSharp");
        Component localInventory = localPlayer.AddComponent(inventoryType);
        PropertyInfo isOwner = inventoryType.GetProperty("IsOwner");
        PropertyInfo isSpawned = inventoryType.GetProperty("IsSpawned");
        try
        {
            isOwner.SetValue(localInventory, true);
            isSpawned.SetValue(localInventory, true);
            localPlayer.transform.position = (Vector3)state[5] + new Vector3(0f, 0f, 4f);
            AudioSource audio = structure.transform.Find("Engine Steam Audio 1").GetComponent<AudioSource>();
            MethodInfo setOpen = housingType.GetMethod("SetDoorOpen");
            Assert.That(audio.isPlaying, Is.False);
            setOpen.Invoke(structure, new object[] { true, true });
            yield return null;
            Assert.That(audio.isPlaying, Is.True);
            Assert.That(audio.spatialBlend, Is.Zero);

            audio.Stop();
            setOpen.Invoke(structure, new object[] { true, true });
            Assert.That(audio.isPlaying, Is.False);
            setOpen.Invoke(structure, new object[] { false, true });
            localPlayer.transform.position += Vector3.forward * 100f;
            setOpen.Invoke(structure, new object[] { true, true });
            yield return null;
            Assert.That(audio.isPlaying, Is.True);
            Assert.That(audio.spatialBlend, Is.EqualTo(1f));

            audio.Stop();
            setOpen.Invoke(structure, new object[] { false, true });
            state[9] = true;
            create.Invoke(null, state);
            yield return null;
            Assert.That(audio.isPlaying, Is.True);

            state[0] = "housing-open-snapshot-test";
            Component snapshot = (Component)create.Invoke(null, state);
            Assert.That(snapshot.transform.Find("Sliding door").localPosition.x, Is.GreaterThan(1.9f));
            Assert.That(snapshot.transform.Find("Engine Steam Audio 1").GetComponent<AudioSource>().isPlaying,
                Is.False);
            Object.Destroy(snapshot.gameObject);
        }
        finally
        {
            isSpawned.SetValue(localInventory, false);
            isOwner.SetValue(localInventory, false);
            Object.Destroy(localPlayer);
            Object.Destroy(structure.gameObject);
        }
    }

    [UnityTest]
    public IEnumerator HouseDoorSlidesWhileMovingAndLocksOnlyAfterClosing()
    {
        Type housingType = Type.GetType("HousingStructure, Assembly-CSharp");
        MethodInfo create = housingType.GetMethod("CreateOrUpdate");
        Component structure = (Component)create.Invoke(null, new object[]
        {
            "housing-motion-audio-test", "owner", "Karl Amo", "Home", 0,
            new Vector3(10000f, 1000f, 10000f), 0, 0, 0f, false
        });
        try
        {
            Transform door = structure.transform.Find("Sliding door");
            AudioSource sliding = (AudioSource)housingType.GetField("slideSource",
                BindingFlags.Instance | BindingFlags.NonPublic).GetValue(structure);
            AudioSource locking = (AudioSource)housingType.GetField("lockSource",
                BindingFlags.Instance | BindingFlags.NonPublic).GetValue(structure);
            MethodInfo setOpen = housingType.GetMethod("SetDoorOpen");
            Assert.That(sliding.isPlaying, Is.False);
            Assert.That(locking.isPlaying, Is.False);

            setOpen.Invoke(structure, new object[] { true, true });
            yield return new WaitForSeconds(0.1f);
            Assert.That(sliding.isPlaying, Is.True);
            Assert.That(locking.isPlaying, Is.False);

            setOpen.Invoke(structure, new object[] { false, true });
            yield return null;
            Assert.That(sliding.isPlaying, Is.True);
            Assert.That(locking.isPlaying, Is.False);
            setOpen.Invoke(structure, new object[] { true, true });
            yield return new WaitForSeconds(1f);
            Assert.That(door.localPosition.x, Is.GreaterThan(1.9f));
            Assert.That(sliding.isPlaying, Is.False);
            Assert.That(locking.isPlaying, Is.False);

            setOpen.Invoke(structure, new object[] { false, true });
            yield return new WaitForSeconds(0.1f);
            Assert.That(sliding.isPlaying, Is.True);
            Assert.That(locking.isPlaying, Is.False);
            float deadline = Time.time + 2f;
            while (door.localPosition.x > 0f && Time.time < deadline) yield return null;
            Assert.That(door.localPosition.x, Is.EqualTo(0f));
            Assert.That(sliding.isPlaying, Is.False);
            Assert.That(locking.isPlaying, Is.True);
            locking.Stop();
            yield return null;
            Assert.That(locking.isPlaying, Is.False);

            setOpen.Invoke(structure, new object[] { true, true });
            yield return new WaitForSeconds(1f);
            setOpen.Invoke(structure, new object[] { false, true });
            deadline = Time.time + 2f;
            while (door.localPosition.x > 0f && Time.time < deadline) yield return null;
            Assert.That(door.localPosition.x, Is.EqualTo(0f));
            Assert.That(locking.isPlaying, Is.True);
        }
        finally
        {
            Object.Destroy(structure.gameObject);
        }
    }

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
        yield return SceneManager.LoadSceneAsync("Coronet", LoadSceneMode.Additive);
        yield return null;
        testScene = SceneManager.GetSceneByName("Coronet");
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
