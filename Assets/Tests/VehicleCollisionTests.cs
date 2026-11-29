using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

public class VehicleCollisionTests
{
    private GameObject vehicleObject;
    private GameObject riderObject;
    private GameObject obstacle;
    private Component vehicle;
    private Component manager;
    private GameObject mountedPlayer;
    private GameObject bargeObject;
    private Scene testScene;
    private Scene emptyScene;
    private CharacterController rider;
    private Type vehicleType;
    private readonly Vector3 origin = new Vector3(10000f, 0f, 10000f);

    [UnitySetUp]
    public IEnumerator SetUp()
    {
        vehicleType = Type.GetType("Vehicle, Assembly-CSharp");
        Assert.That(vehicleType, Is.Not.Null);
        vehicleObject = new GameObject("Test Vehicle");
        vehicleObject.transform.position = origin;
        vehicle = vehicleObject.AddComponent(vehicleType);
        riderObject = new GameObject("Test Rider");
        riderObject.transform.position = origin + Vector3.up;
        rider = riderObject.AddComponent<CharacterController>();
        rider.height = 2f;
        rider.center = Vector3.zero;
        yield return null;
    }

    [UnityTearDown]
    public IEnumerator TearDown()
    {
        if (manager != null)
            manager.GetType().GetMethod("Shutdown", new[] { typeof(bool) }).Invoke(manager, new object[] { false });
        UnityEngine.Object.Destroy(mountedPlayer);
        UnityEngine.Object.Destroy(bargeObject);
        UnityEngine.Object.Destroy(obstacle);
        UnityEngine.Object.Destroy(riderObject);
        UnityEngine.Object.Destroy(vehicleObject);
        if (testScene.IsValid() && testScene.isLoaded) yield return SceneManager.UnloadSceneAsync(testScene);
        if (emptyScene.IsValid() && emptyScene.isLoaded) yield return SceneManager.UnloadSceneAsync(emptyScene);
        yield return null;
    }

    [Test]
    public void VehicleBarsAreVisibleOnlyForLocalSelectionOrRider()
    {
        Type networkObjectType = Type.GetType("Unity.Netcode.NetworkObject, Unity.Netcode.Runtime");
        Type interactionType = Type.GetType("PlayerInteraction, Assembly-CSharp");
        Type outlineType = Type.GetType("SelectionOutline, Assembly-CSharp");
        Component playerNetwork = riderObject.AddComponent(networkObjectType);
        Component interaction = riderObject.AddComponent(interactionType);
        Component outline = riderObject.AddComponent(outlineType);
        interactionType.GetField("selectionOutline", BindingFlags.Instance | BindingFlags.NonPublic)
            .SetValue(interaction, outline);
        MethodInfo setTarget = outlineType.GetMethod("SetTarget");
        MethodInfo visible = vehicleType.GetMethod("ShouldShowBars", BindingFlags.Instance | BindingFlags.NonPublic);
        ulong playerId = (ulong)networkObjectType.GetProperty("NetworkObjectId").GetValue(playerNetwork);

        Assert.That((bool)visible.Invoke(vehicle, new object[] { null }), Is.False);
        Assert.That((bool)visible.Invoke(vehicle, new object[] { playerNetwork }), Is.False);

        setTarget.Invoke(outline, new object[] { vehicleObject.transform });
        Assert.That((bool)visible.Invoke(vehicle, new object[] { playerNetwork }), Is.True);
        setTarget.Invoke(outline, new object[] { null });
        Assert.That((bool)visible.Invoke(vehicle, new object[] { playerNetwork }), Is.False);

        SetNetworkValue(vehicle, "riderId", playerId + 1);
        Assert.That((bool)visible.Invoke(vehicle, new object[] { playerNetwork }), Is.False);
        SetNetworkValue(vehicle, "riderId", playerId);
        Assert.That((bool)visible.Invoke(vehicle, new object[] { playerNetwork }), Is.True);
        SetNetworkValue(vehicle, "riderId", ulong.MaxValue);
        Assert.That((bool)visible.Invoke(vehicle, new object[] { playerNetwork }), Is.False);
    }

    [UnityTest]
    public IEnumerator EnteringDoesNotRequirePowerOrEngine()
    {
        UnityEngine.Object.Destroy(vehicleObject);
        vehicleObject = null;
        Type managerType = Type.GetType("Unity.Netcode.NetworkManager, Unity.Netcode.Runtime");
        foreach (UnityEngine.Object existing in UnityEngine.Object.FindObjectsByType(managerType))
        {
            Component existingManager = (Component)existing;
            managerType.GetMethod("Shutdown", new[] { typeof(bool) }).Invoke(existingManager, new object[] { false });
            UnityEngine.Object.Destroy(existingManager.gameObject);
        }
        yield return null;
        if (SceneManager.GetSceneByName("SampleScene").isLoaded)
        {
            emptyScene = SceneManager.CreateScene("VehicleEntryTestSetup");
            Assert.That(SceneManager.SetActiveScene(emptyScene), Is.True);
            while (SceneManager.GetSceneByName("SampleScene").isLoaded)
                yield return SceneManager.UnloadSceneAsync(SceneManager.GetSceneByName("SampleScene"));
        }
        yield return SceneManager.LoadSceneAsync("SampleScene", LoadSceneMode.Additive);
        yield return null;
        testScene = SceneManager.GetSceneAt(SceneManager.sceneCount - 1);
        Assert.That(SceneManager.SetActiveScene(testScene), Is.True);

        manager = UnityEngine.Object.FindAnyObjectByType(managerType) as Component;
        Assert.That(manager, Is.Not.Null);
        object config = managerType.GetField("NetworkConfig").GetValue(manager);
        config.GetType().GetField("PlayerPrefab").SetValue(config, null);
        Type transportType = Type.GetType(
            "Unity.Netcode.Transports.SinglePlayer.SinglePlayerTransport, Unity.Netcode.Runtime");
        config.GetType().GetField("NetworkTransport").SetValue(config, manager.gameObject.AddComponent(transportType));
        Assert.That((bool)managerType.GetMethod("StartHost").Invoke(manager, null), Is.True);
        yield return null;

        Component sceneVehicle = null;
        foreach (UnityEngine.Object candidate in UnityEngine.Object.FindObjectsByType(vehicleType))
        {
            Component component = (Component)candidate;
            if ((bool)vehicleType.GetProperty("IsReady").GetValue(component)
                && !(bool)vehicleType.GetProperty("IsFreightBarge").GetValue(component))
            {
                sceneVehicle = component;
                break;
            }
        }
        Assert.That(sceneVehicle, Is.Not.Null);
        ((Behaviour)sceneVehicle).enabled = false;
        mountedPlayer = new GameObject("Test Player");
        mountedPlayer.AddComponent(Type.GetType("Unity.Netcode.NetworkObject, Unity.Netcode.Runtime"));
        Component player = mountedPlayer.AddComponent(Type.GetType("PlayerInteraction, Assembly-CSharp"));
        MethodInfo mount = vehicleType.GetMethod("TryMount");
        MethodInfo setPower = vehicleType.GetMethod("TrySetPower");

        foreach (bool engine in new[] { false, true })
        foreach (bool power in new[] { false, true })
        {
            SetNetworkValue(sceneVehicle, "engineInstalled", engine);
            SetNetworkValue(sceneVehicle, "powerInstalled", power);
            SetNetworkValue(sceneVehicle, "poweredOn", false);
            if (!engine || !power)
                Assert.That((bool)setPower.Invoke(sceneVehicle, new object[] { true, 0UL }), Is.False);
            Assert.That((bool)mount.Invoke(sceneVehicle, new object[] { player }), Is.True,
                $"Entry failed with engine={engine}, power={power}.");
            MethodInfo canTransferItems = vehicleType.GetMethod("CanTransferItems");
            Assert.That((bool)canTransferItems.Invoke(sceneVehicle, new object[] { 0UL }), Is.True,
                "The rider should be able to replace vehicle components from its inventory.");
            Assert.That((bool)canTransferItems.Invoke(sceneVehicle, new object[] { 1UL }), Is.False,
                "Another player must not transfer items into an occupied vehicle.");
            Assert.That((bool)mount.Invoke(sceneVehicle, new object[] { player }), Is.False,
                "An occupied vehicle cannot be entered again.");
            if (!engine || !power)
                Assert.That((bool)setPower.Invoke(sceneVehicle, new object[] { true, 0UL }), Is.False,
                    "The rider cannot turn on a vehicle without both cubes.");
            Assert.That((bool)setPower.Invoke(sceneVehicle, new object[] { true, 1UL }), Is.False,
                "Another player cannot turn on an occupied vehicle.");
            SetNetworkValue(sceneVehicle, "riderId", ulong.MaxValue);
        }

        SetNetworkValue(sceneVehicle, "poweredOn", true);
        Assert.That((bool)mount.Invoke(sceneVehicle, new object[] { player }), Is.True,
            "A powered vehicle should remain enterable.");
        Assert.That((bool)setPower.Invoke(sceneVehicle, new object[] { false, 1UL }), Is.False,
            "Another player cannot turn off an occupied vehicle.");
        SetNetworkValue(sceneVehicle, "poweredOn", false);
        MethodInfo toggleHeadlights = vehicleType.GetMethod("TryToggleHeadlights");
        Light[] beams = sceneVehicle.transform.Find("Vehicle Geometry/Vehicle Visuals/Headlights")
            .GetComponentsInChildren<Light>();
        Assert.That(beams.Length, Is.EqualTo(2));
        foreach (Light beam in beams) Assert.That(beam.enabled, Is.False);
        Assert.That((bool)toggleHeadlights.Invoke(sceneVehicle, new object[] { 1UL }), Is.False);
        foreach (Light beam in beams) Assert.That(beam.enabled, Is.False);
        Assert.That((bool)toggleHeadlights.Invoke(sceneVehicle, new object[] { 0UL }), Is.True);
        foreach (Light beam in beams) Assert.That(beam.enabled, Is.True);
        Assert.That((bool)toggleHeadlights.Invoke(sceneVehicle, new object[] { 0UL }), Is.True);
        foreach (Light beam in beams) Assert.That(beam.enabled, Is.False);
        SetNetworkValue(sceneVehicle, "riderId", ulong.MaxValue);
        Assert.That((bool)toggleHeadlights.Invoke(sceneVehicle, new object[] { 0UL }), Is.True);
        foreach (Light beam in beams) Assert.That(beam.enabled, Is.True);
        Assert.That((bool)toggleHeadlights.Invoke(sceneVehicle, new object[] { 0UL }), Is.True);
        foreach (Light beam in beams) Assert.That(beam.enabled, Is.False);
    }

    [UnityTest]
    public IEnumerator HeadlightMenuWorksOutsideAndForRiderButRejectsOtherVehicles()
    {
        UnityEngine.Object.Destroy(vehicleObject);
        vehicleObject = null;
        Type managerType = Type.GetType("Unity.Netcode.NetworkManager, Unity.Netcode.Runtime");
        foreach (UnityEngine.Object existing in UnityEngine.Object.FindObjectsByType(managerType))
        {
            Component existingManager = (Component)existing;
            managerType.GetMethod("Shutdown", new[] { typeof(bool) }).Invoke(existingManager, new object[] { false });
            UnityEngine.Object.Destroy(existingManager.gameObject);
        }
        yield return null;
        if (SceneManager.GetSceneByName("SampleScene").isLoaded)
        {
            emptyScene = SceneManager.CreateScene("HeadlightMenuTestSetup");
            Assert.That(SceneManager.SetActiveScene(emptyScene), Is.True);
            while (SceneManager.GetSceneByName("SampleScene").isLoaded)
                yield return SceneManager.UnloadSceneAsync(SceneManager.GetSceneByName("SampleScene"));
        }
        Type services = Type.GetType("Unity.Services.Core.UnityServices, Unity.Services.Core");
        var initialize = (System.Threading.Tasks.Task)services.GetMethod("InitializeAsync", Type.EmptyTypes).Invoke(null, null);
        yield return new WaitUntil(() => initialize.IsCompleted);
        Assert.That(initialize.IsFaulted, Is.False);
        Type authType = Type.GetType("Unity.Services.Authentication.AuthenticationService, Unity.Services.Authentication");
        object auth = authType.GetProperty("Instance").GetValue(null);
        if ((bool)auth.GetType().GetProperty("IsSignedIn").GetValue(auth))
            Assert.Ignore("The test requires an unsigned session to avoid loading a real player inventory.");
        yield return SceneManager.LoadSceneAsync("SampleScene", LoadSceneMode.Additive);
        yield return null;
        testScene = SceneManager.GetSceneByName("SampleScene");
        Assert.That(SceneManager.SetActiveScene(testScene), Is.True);

        Type networkObjectType = Type.GetType("Unity.Netcode.NetworkObject, Unity.Netcode.Runtime");
        Type interactionType = Type.GetType("VehicleInteraction, Assembly-CSharp");
        manager = UnityEngine.Object.FindAnyObjectByType(managerType) as Component;
        object config = managerType.GetField("NetworkConfig").GetValue(manager);
        GameObject prefab = (GameObject)config.GetType().GetField("PlayerPrefab").GetValue(config);
        config.GetType().GetField("PlayerPrefab").SetValue(config, null);
        Type transportType = Type.GetType(
            "Unity.Netcode.Transports.SinglePlayer.SinglePlayerTransport, Unity.Netcode.Runtime");
        config.GetType().GetField("NetworkTransport").SetValue(config, manager.gameObject.AddComponent(transportType));
        Assert.That((bool)managerType.GetMethod("StartHost").Invoke(manager, null), Is.True);
        yield return null;

        Component sceneVehicle = null;
        Component otherVehicle = null;
        foreach (UnityEngine.Object candidate in UnityEngine.Object.FindObjectsByType(vehicleType))
        {
            Component component = (Component)candidate;
            if (!(bool)vehicleType.GetProperty("IsReady").GetValue(component)
                || (bool)vehicleType.GetProperty("IsFreightBarge").GetValue(component)) continue;
            if (sceneVehicle == null) sceneVehicle = component;
            else { otherVehicle = component; break; }
        }
        Assert.That(sceneVehicle, Is.Not.Null);
        Assert.That(otherVehicle, Is.Not.Null);

        mountedPlayer = UnityEngine.Object.Instantiate(prefab);
        ((Behaviour)mountedPlayer.GetComponent(Type.GetType("PlayerMovement, Assembly-CSharp"))).enabled = false;
        mountedPlayer.transform.position = sceneVehicle.transform.position + Vector3.up;
        Component playerObject = mountedPlayer.GetComponent(networkObjectType);
        Component vehicleInteraction = mountedPlayer.GetComponent(interactionType);
        LogAssert.Expect(LogType.Error, "Cannot load inventory because the player is not signed in.");
        networkObjectType.GetMethod("SpawnAsPlayerObject").Invoke(playerObject, new object[] { 0UL, true });
        yield return null;

        ulong vehicleId = (ulong)networkObjectType.GetProperty("NetworkObjectId").GetValue(sceneVehicle.GetComponent(networkObjectType));
        ulong otherId = (ulong)networkObjectType.GetProperty("NetworkObjectId").GetValue(otherVehicle.GetComponent(networkObjectType));
        MethodInfo open = interactionType.GetMethod("OpenMenu");
        MethodInfo toggle = interactionType.GetMethod("ToggleSelectedHeadlights", BindingFlags.Instance | BindingFlags.NonPublic);
        MethodInfo rpc = interactionType.GetMethod("ToggleHeadlightsServerRpc", BindingFlags.Instance | BindingFlags.NonPublic);
        FieldInfo menuOpen = interactionType.GetField("menuOpen", BindingFlags.Instance | BindingFlags.NonPublic);
        object mountedId = interactionType.GetField("mountedVehicleId", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(vehicleInteraction);
        PropertyInfo mountedValue = mountedId.GetType().GetProperty("Value");
        PropertyInfo on = vehicleType.GetProperty("HeadlightsOn");

        try
        {
            open.Invoke(vehicleInteraction, new object[] { sceneVehicle, Vector2.zero });
            Assert.That(menuOpen.GetValue(vehicleInteraction), Is.True);
            toggle.Invoke(vehicleInteraction, null);
            yield return null;
            Assert.That(on.GetValue(sceneVehicle), Is.True, "An on-foot player can turn on parked headlights.");
            Assert.That(menuOpen.GetValue(vehicleInteraction), Is.False);

            mountedPlayer.transform.position = sceneVehicle.transform.position + Vector3.right * 100f;
            rpc.Invoke(vehicleInteraction, new object[] { vehicleId, Activator.CreateInstance(rpc.GetParameters()[1].ParameterType) });
            yield return null;
            Assert.That(on.GetValue(sceneVehicle), Is.True, "A distant player cannot change the headlights.");

            mountedPlayer.transform.position = sceneVehicle.transform.position + Vector3.up;
            SetNetworkValue(sceneVehicle, "riderId", 999UL);
            rpc.Invoke(vehicleInteraction, new object[] { vehicleId, Activator.CreateInstance(rpc.GetParameters()[1].ParameterType) });
            yield return null;
            Assert.That(on.GetValue(sceneVehicle), Is.True, "A non-rider cannot control an occupied vehicle.");

            SetNetworkValue(sceneVehicle, "riderId", (ulong)networkObjectType.GetProperty("NetworkObjectId").GetValue(playerObject));
            mountedValue.SetValue(mountedId, vehicleId);
            open.Invoke(vehicleInteraction, new object[] { sceneVehicle, Vector2.zero });
            Assert.That(menuOpen.GetValue(vehicleInteraction), Is.True);
            toggle.Invoke(vehicleInteraction, null);
            yield return null;
            Assert.That(on.GetValue(sceneVehicle), Is.False, "The rider can turn off the same headlights.");

            rpc.Invoke(vehicleInteraction, new object[] { otherId, Activator.CreateInstance(rpc.GetParameters()[1].ParameterType) });
            yield return null;
            Assert.That(on.GetValue(otherVehicle), Is.False, "A rider cannot toggle a different vehicle.");
        }
        finally
        {
            SetNetworkValue(sceneVehicle, "riderId", ulong.MaxValue);
            mountedValue.SetValue(mountedId, ulong.MaxValue);
        }
    }

    [UnityTest]
    public IEnumerator HeadlightsAreMountedAtTheFrontForEveryVehicleSize()
    {
        foreach (Vector3Int size in new[] { new Vector3Int(1, 1, 4), new Vector3Int(1, 3, 5), new Vector3Int(5, 5, 5), new Vector3Int(5, 15, 5) })
        {
            GameObject testVehicle = new GameObject("Headlight Test Vehicle");
            Component component = testVehicle.AddComponent(vehicleType);
            Assert.That((bool)vehicleType.GetMethod("ConfigureFromAsset").Invoke(component,
                new object[] { "test", "Test", size, 0, Color.white, 3f, 2f }), Is.True);
            vehicleType.GetMethod("CreateHeadlights", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(component, null);
            vehicleType.GetMethod("ApplyHeadlightState", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(component, null);
            Transform headlights = testVehicle.transform.Find("Vehicle Geometry/Vehicle Visuals/Headlights");
            Assert.That(headlights, Is.Not.Null);
            Assert.That(headlights.localPosition.z, Is.GreaterThan(size.z * 0.5f));
            Assert.That(headlights.childCount, Is.EqualTo(2));
            testVehicle.transform.rotation = Quaternion.Euler(0f, 90f, 0f);
            Assert.That(headlights.GetComponent<Light>(), Is.Null);
            foreach (Transform cube in headlights)
            {
                Light beam = cube.GetComponent<Light>();
                Assert.That(beam, Is.Not.Null);
                Assert.That(beam.type, Is.EqualTo(LightType.Spot));
                Assert.That(beam.range, Is.EqualTo(100f));
                Assert.That(beam.enabled, Is.False);
                Assert.That(Vector3.Dot(cube.forward, testVehicle.transform.forward), Is.GreaterThan(0.999f));
            }
            yield return null;
            foreach (Transform cube in headlights)
                Assert.That(cube.GetComponent<Collider>(), Is.Null);
            Material headlightMaterial = (Material)vehicleType
                .GetField("headlightMaterial", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(component);
            UnityEngine.Object.Destroy(headlightMaterial);
            UnityEngine.Object.Destroy(testVehicle);
        }
        yield return null;
    }

    [UnityTest]
    public IEnumerator RearLampsAreMountedBehindEveryVehicleAsset()
    {
        Type loader = Type.GetType("VehicleAssetLoader, Assembly-CSharp");
        MethodInfo apply = loader.GetMethod("ApplyAssetToVehicle", new[] { vehicleType, typeof(string) });
        MethodInfo create = vehicleType.GetMethod("CreateRearLights", BindingFlags.Instance | BindingFlags.NonPublic);
        Color? heavyColor = null;
        foreach (string id in new[] { "m68", "hover_airspeeder", "big_droid", "hm77", "m86",
            "scout_speeder", "cargo_hauler" })
        {
            GameObject testObject = new GameObject(id);
            Component component = testObject.AddComponent(vehicleType);
            apply.Invoke(null, new object[] { component, id });
            Vector3Int size = (Vector3Int)vehicleType.GetField("dimensions",
                BindingFlags.Instance | BindingFlags.NonPublic).GetValue(component);
            Color bodyColor = (Color)vehicleType.GetField("color",
                BindingFlags.Instance | BindingFlags.NonPublic).GetValue(component);
            if (id == "big_droid") heavyColor = bodyColor;
            if (id == "hm77") Assert.That(bodyColor, Is.EqualTo(heavyColor.Value));
            create.Invoke(component, null);
            Transform lights = testObject.transform.Find("Vehicle Geometry/Vehicle Visuals/Rear Lights");
            Assert.That(lights, Is.Not.Null, id);
            Assert.That(lights.localPosition.z, Is.LessThan(-size.z * 0.5f), id);
            Assert.That(lights.childCount, Is.EqualTo(3), id);
            foreach (Transform lamp in lights)
            {
                Assert.That(lamp.GetComponent<Collider>().enabled, Is.False);
                Assert.That(lamp.GetComponent<Light>().enabled, Is.False);
            }
            UnityEngine.Object.Destroy(testObject);
        }
        yield return null;
    }

    [UnityTest]
    public IEnumerator RearLightsFollowDrivingAndTowedTractor()
    {
        UnityEngine.Object.Destroy(vehicleObject);
        vehicleObject = null;
        Type managerType = Type.GetType("Unity.Netcode.NetworkManager, Unity.Netcode.Runtime");
        foreach (UnityEngine.Object existing in UnityEngine.Object.FindObjectsByType(managerType))
        {
            Component existingManager = (Component)existing;
            managerType.GetMethod("Shutdown", new[] { typeof(bool) }).Invoke(existingManager, new object[] { false });
            UnityEngine.Object.Destroy(existingManager.gameObject);
        }
        yield return null;
        if (SceneManager.GetSceneByName("SampleScene").isLoaded)
        {
            emptyScene = SceneManager.CreateScene("RearLightTestSetup");
            Assert.That(SceneManager.SetActiveScene(emptyScene), Is.True);
            while (SceneManager.GetSceneByName("SampleScene").isLoaded)
                yield return SceneManager.UnloadSceneAsync(SceneManager.GetSceneByName("SampleScene"));
        }
        yield return SceneManager.LoadSceneAsync("SampleScene", LoadSceneMode.Additive);
        yield return null;
        testScene = SceneManager.GetSceneByName("SampleScene");
        Assert.That(SceneManager.SetActiveScene(testScene), Is.True);
        manager = UnityEngine.Object.FindAnyObjectByType(managerType) as Component;
        object config = managerType.GetField("NetworkConfig").GetValue(manager);
        GameObject playerPrefab = (GameObject)config.GetType().GetField("PlayerPrefab").GetValue(config);
        config.GetType().GetField("PlayerPrefab").SetValue(config, null);
        Type transportType = Type.GetType(
            "Unity.Netcode.Transports.SinglePlayer.SinglePlayerTransport, Unity.Netcode.Runtime");
        config.GetType().GetField("NetworkTransport").SetValue(config, manager.gameObject.AddComponent(transportType));
        Assert.That((bool)managerType.GetMethod("StartHost").Invoke(manager, null), Is.True);
        yield return null;

        Component tractor = null;
        Component barge = null;
        foreach (UnityEngine.Object candidate in UnityEngine.Object.FindObjectsByType(vehicleType))
        {
            Component component = (Component)candidate;
            if ((bool)vehicleType.GetProperty("CanTowBarge").GetValue(component)) tractor = component;
            if ((bool)vehicleType.GetProperty("IsFreightBarge").GetValue(component)) barge = component;
        }
        Assert.That(tractor, Is.Not.Null);
        Assert.That(barge, Is.Not.Null);
        Assert.That(vehicleType.GetField("color", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(tractor),
            Is.EqualTo(vehicleType.GetField("color", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(barge)));
        Type networkObjectType = Type.GetType("Unity.Netcode.NetworkObject, Unity.Netcode.Runtime");
        ulong tractorId = (ulong)networkObjectType.GetProperty("NetworkObjectId")
            .GetValue(tractor.GetComponent(networkObjectType));
        mountedPlayer = UnityEngine.Object.Instantiate(playerPrefab);
        ((Behaviour)mountedPlayer.GetComponent(Type.GetType("PlayerMovement, Assembly-CSharp"))).enabled = false;
        mountedPlayer.transform.position = tractor.transform.position + Vector3.up;
        Component playerNetwork = mountedPlayer.GetComponent(networkObjectType);
        LogAssert.Expect(LogType.Exception, new System.Text.RegularExpressions.Regex("ServicesInitializationException"));
        networkObjectType.GetMethod("SpawnAsPlayerObject").Invoke(playerNetwork, new object[] { 0UL, true });
        yield return null;
        ulong riderId = (ulong)networkObjectType.GetProperty("NetworkObjectId").GetValue(playerNetwork);
        Type interactionType = Type.GetType("VehicleInteraction, Assembly-CSharp");
        Component interaction = mountedPlayer.GetComponent(interactionType);
        object mountedId = interactionType.GetField("mountedVehicleId", BindingFlags.Instance | BindingFlags.NonPublic)
            .GetValue(interaction);
        mountedId.GetType().GetProperty("Value").SetValue(mountedId, tractorId);
        SetNetworkValue(tractor, "riderId", riderId);
        SetNetworkValue(tractor, "engineInstalled", true);
        SetNetworkValue(tractor, "powerInstalled", true);
        SetNetworkValue(tractor, "poweredOn", true);
        MethodInfo toggle = vehicleType.GetMethod("TryToggleHeadlights");
        MethodInfo setDriving = vehicleType.GetMethod("SetDrivingState", BindingFlags.Instance | BindingFlags.NonPublic);
        MethodInfo update = vehicleType.GetMethod("UpdateRearLights", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.That((bool)toggle.Invoke(tractor, new object[] { riderId }), Is.True);
        SetNetworkValue(barge, "towingVehicleId", tractorId);
        update.Invoke(tractor, null);
        update.Invoke(barge, null);
        Light tractorBrake = tractor.transform.Find("Vehicle Geometry/Vehicle Visuals/Rear Lights/Left Brake Light")
            .GetComponent<Light>();
        Light bargeBrake = barge.transform.Find("Vehicle Geometry/Vehicle Visuals/Rear Lights/Left Brake Light")
            .GetComponent<Light>();
        Light tractorReverse = tractor.transform.Find("Vehicle Geometry/Vehicle Visuals/Rear Lights/Reverse Light")
            .GetComponent<Light>();
        Light bargeReverse = barge.transform.Find("Vehicle Geometry/Vehicle Visuals/Rear Lights/Reverse Light")
            .GetComponent<Light>();
        Assert.That(tractorBrake.enabled && bargeBrake.enabled, Is.True);
        float baseBrightness = tractorBrake.intensity;
        Assert.That(bargeBrake.intensity, Is.EqualTo(baseBrightness));
        Assert.That((bool)setDriving.Invoke(tractor, new object[] { 123UL, true, true }), Is.False);
        MethodInfo report = interactionType.GetMethod("ReportDrivingState", BindingFlags.Instance | BindingFlags.NonPublic);
        report.Invoke(interaction, new object[] { tractor, true, true });
        yield return null;
        update.Invoke(tractor, null);
        update.Invoke(barge, null);
        Assert.That(tractorBrake.intensity, Is.EqualTo(baseBrightness * 2f));
        Assert.That(bargeBrake.intensity, Is.EqualTo(baseBrightness * 2f));

        bool seenOn = false;
        bool seenOff = false;
        float deadline = Time.realtimeSinceStartup + 2f;
        while (Time.realtimeSinceStartup < deadline && !(seenOn && seenOff))
        {
            update.Invoke(tractor, null);
            update.Invoke(barge, null);
            Assert.That(bargeReverse.enabled, Is.EqualTo(tractorReverse.enabled));
            seenOn |= tractorReverse.enabled;
            seenOff |= !tractorReverse.enabled;
            yield return null;
        }
        Assert.That(seenOn && seenOff, Is.True, "Reverse lamps should flash on and off.");
        report.Invoke(interaction, new object[] { tractor, false, false });
        yield return null;
        update.Invoke(tractor, null);
        update.Invoke(barge, null);
        Assert.That(tractorBrake.intensity, Is.EqualTo(baseBrightness));
        Assert.That(bargeBrake.intensity, Is.EqualTo(baseBrightness));
        Assert.That(tractorReverse.enabled || bargeReverse.enabled, Is.False);
        report.Invoke(interaction, new object[] { tractor, false, true });
        yield return null;
        Assert.That((bool)toggle.Invoke(tractor, new object[] { riderId }), Is.True);
        update.Invoke(tractor, null);
        update.Invoke(barge, null);
        Assert.That(tractorBrake.enabled || bargeBrake.enabled, Is.False);
        report.Invoke(interaction, new object[] { tractor, true, true });
        yield return null;
        update.Invoke(tractor, null);
        update.Invoke(barge, null);
        Assert.That(tractorBrake.enabled && bargeBrake.enabled, Is.True,
            "Braking must illuminate both vehicles even when the main lights are off.");
        Assert.That(tractorBrake.intensity, Is.EqualTo(baseBrightness * 2f));
        Assert.That(bargeBrake.intensity, Is.EqualTo(baseBrightness * 2f));
        foreach (Component component in new[] { tractor, barge })
        {
            Material brakeMaterial = (Material)vehicleType.GetField("brakeLightMaterial",
                BindingFlags.Instance | BindingFlags.NonPublic).GetValue(component);
            Assert.That(brakeMaterial.GetColor("_EmissionColor").r, Is.GreaterThan(0f));
        }
        report.Invoke(interaction, new object[] { tractor, false, true });
        yield return null;
        update.Invoke(tractor, null);
        update.Invoke(barge, null);
        Assert.That(tractorBrake.enabled || bargeBrake.enabled, Is.False,
            "The brake lights should turn off after braking when the main lights are off.");
        deadline = Time.realtimeSinceStartup + 2f;
        while (Time.realtimeSinceStartup < deadline && !tractorReverse.enabled)
        {
            update.Invoke(tractor, null);
            yield return null;
        }
        Assert.That(tractorReverse.enabled, Is.True, "Reverse flashing does not require the main lights.");
        report.Invoke(interaction, new object[] { tractor, false, false });
        yield return null;
        update.Invoke(tractor, null);
        update.Invoke(barge, null);
        Assert.That(tractorReverse.enabled || bargeReverse.enabled, Is.False);
        Assert.That((bool)toggle.Invoke(tractor, new object[] { riderId }), Is.True);
        SetNetworkValue(barge, "towingVehicleId", ulong.MaxValue);
        update.Invoke(barge, null);
        Assert.That(bargeBrake.enabled || bargeReverse.enabled, Is.False,
            "A detached barge must not retain its tractor's light state.");
        report.Invoke(interaction, new object[] { tractor, true, true });
        yield return null;
        SetNetworkValue(tractor, "poweredOn", false);
        object reverseState = vehicleType.GetField("reversing", BindingFlags.Instance | BindingFlags.NonPublic)
            .GetValue(tractor);
        Assert.That((bool)reverseState.GetType().GetProperty("Value").GetValue(reverseState), Is.False);
        Assert.That((bool)setDriving.Invoke(tractor, new object[] { riderId, true, true }), Is.False);
        SetNetworkValue(tractor, "riderId", ulong.MaxValue);
        mountedId.GetType().GetProperty("Value").SetValue(mountedId, ulong.MaxValue);
    }

    [UnityTest]
    public IEnumerator WarningLightsFlashOnTheHT77AndStayOffOnAnUnconnectedHM77()
    {
        GameObject ht77 = new GameObject("HT-77 Warning Light Test");
        GameObject hm77 = new GameObject("HM-77 Warning Light Test");
        Material tractorMaterial = null;
        Material bargeMaterial = null;
        try
        {
            Component tractor = ht77.AddComponent(vehicleType);
            Component barge = hm77.AddComponent(vehicleType);
            MethodInfo configure = vehicleType.GetMethod("ConfigureFromAsset");
            Assert.That((bool)configure.Invoke(tractor, new object[]
            {
                "big_droid", "HT-77", new Vector3Int(5, 5, 5), 32, Color.gray, 1.5f, 1.5f
            }), Is.True);
            Assert.That((bool)configure.Invoke(barge, new object[]
            {
                "hm77", "HM-77", new Vector3Int(5, 5, 15), 32, Color.black, 1.5f, 1.5f
            }), Is.True);

            MethodInfo create = vehicleType.GetMethod("CreateWarningLights", BindingFlags.Instance | BindingFlags.NonPublic);
            MethodInfo update = vehicleType.GetMethod("UpdateWarningLights", BindingFlags.Instance | BindingFlags.NonPublic);
            create.Invoke(tractor, null);
            create.Invoke(barge, null);

            foreach (Component testVehicle in new[] { tractor, barge })
            {
                Vector3Int size = testVehicle == tractor
                    ? new Vector3Int(5, 5, 5) : new Vector3Int(5, 5, 15);
                Transform lamps = testVehicle.transform.Find(
                    "Vehicle Geometry/Vehicle Visuals/Warning Lights");
                int lampCount = 0;
                bool hasRearLamp = false;
                bool hasTopLamp = false;
                bool hasSideLamp = false;
                foreach (Transform child in lamps)
                {
                    if (!child.name.StartsWith("Warning Light", StringComparison.Ordinal)) continue;
                    lampCount++;
                    hasRearLamp |= child.localPosition.z < -size.z * 0.5f;
                    hasTopLamp |= child.localPosition.y > size.y;
                    hasSideLamp |= Mathf.Abs(child.localPosition.x) > size.x * 0.5f;
                    Assert.That(child.GetComponent<Collider>().enabled, Is.False);
                    Light glow = child.GetComponent<Light>();
                    Assert.That(glow, Is.Not.Null);
                    Assert.That(glow.range, Is.EqualTo(2f));
                    Assert.That(glow.color.r, Is.GreaterThan(glow.color.g));
                    Assert.That(glow.enabled, Is.False);
                }
                Assert.That(lampCount, Is.EqualTo(10));
                Assert.That(hasRearLamp && hasTopLamp && hasSideLamp, Is.True);
            }

            SetNetworkValue(barge, "warningLightsOn", true);
            update.Invoke(barge, null);
            bargeMaterial = (Material)vehicleType.GetField("warningLightMaterial",
                BindingFlags.Instance | BindingFlags.NonPublic).GetValue(barge);
            Assert.That(bargeMaterial.GetColor("_EmissionColor"), Is.EqualTo(Color.black),
                "The HM-77 must not illuminate warning lamps without a connected HT-77.");

            SetNetworkValue(tractor, "warningLightsOn", true);
            tractorMaterial = (Material)vehicleType.GetField("warningLightMaterial",
                BindingFlags.Instance | BindingFlags.NonPublic).GetValue(tractor);
            bool flashingPhaseSeen = false;
            Color flashColor = Color.black;
            float deadline = Time.realtimeSinceStartup + 2f;
            while (Time.realtimeSinceStartup < deadline)
            {
                update.Invoke(tractor, null);
                flashColor = tractorMaterial.GetColor("_EmissionColor");
                if (flashColor != Color.black)
                {
                    flashingPhaseSeen = true;
                    break;
                }
                yield return null;
            }
            Assert.That(flashingPhaseSeen, Is.True, "Enabled HT-77 warning lamps should flash on.");
            Assert.That(flashColor.r, Is.GreaterThan(1f));
            Assert.That(flashColor.r, Is.GreaterThan(flashColor.g));
            Assert.That(flashColor.g, Is.GreaterThan(flashColor.b));
            Transform tractorLamps = tractor.transform.Find(
                "Vehicle Geometry/Vehicle Visuals/Warning Lights");
            foreach (Light glow in tractorLamps.GetComponentsInChildren<Light>())
                Assert.That(glow.enabled, Is.True);
            bool flashingOffPhaseSeen = false;
            deadline = Time.realtimeSinceStartup + 2f;
            while (Time.realtimeSinceStartup < deadline)
            {
                update.Invoke(tractor, null);
                if (tractorMaterial.GetColor("_EmissionColor") == Color.black)
                {
                    flashingOffPhaseSeen = true;
                    break;
                }
                yield return null;
            }
            Assert.That(flashingOffPhaseSeen, Is.True, "Enabled HT-77 warning lamps should flash off between pulses.");
            foreach (Light glow in tractorLamps.GetComponentsInChildren<Light>())
                Assert.That(glow.enabled, Is.False);
            SetNetworkValue(tractor, "warningLightsOn", false);
            update.Invoke(tractor, null);
            Assert.That(tractorMaterial.GetColor("_EmissionColor"), Is.EqualTo(Color.black));
        }
        finally
        {
            if (tractorMaterial != null) UnityEngine.Object.Destroy(tractorMaterial);
            if (bargeMaterial != null) UnityEngine.Object.Destroy(bargeMaterial);
            UnityEngine.Object.Destroy(ht77);
            UnityEngine.Object.Destroy(hm77);
        }
        yield return null;
    }

    [Test]
    public void WarningLightsDoubleFlashThenPauseForOneSecond()
    {
        MethodInfo isPulseActive = vehicleType.GetMethod("IsWarningLightPulseActive",
            BindingFlags.Static | BindingFlags.NonPublic);
        Assert.That((bool)isPulseActive.Invoke(null, new object[] { 0.05f }), Is.True);
        Assert.That((bool)isPulseActive.Invoke(null, new object[] { 0.2f }), Is.False);
        Assert.That((bool)isPulseActive.Invoke(null, new object[] { 0.35f }), Is.True);
        Assert.That((bool)isPulseActive.Invoke(null, new object[] { 0.6f }), Is.False);
        Assert.That((bool)isPulseActive.Invoke(null, new object[] { 1.44f }), Is.False);
        Assert.That((bool)isPulseActive.Invoke(null, new object[] { 1.46f }), Is.True);
    }

    [Test]
    public void RiderHeightTracksActualHoverHeight()
    {
        PropertyInfo height = vehicleType.GetProperty("RiderHeight");
        Assert.That((float)height.GetValue(vehicle), Is.EqualTo(1f));
        vehicleType.GetField("currentHoverHeight", BindingFlags.Instance | BindingFlags.NonPublic)
            .SetValue(vehicle, 0.75f);
        Assert.That((float)height.GetValue(vehicle), Is.EqualTo(1.75f));
    }

    [Test]
    public void PowerCubeDrainsOnlyWhenOnAndMoreWhenDriving()
    {
        MethodInfo consume = vehicleType.GetMethod("ConsumeEnergy", BindingFlags.Instance | BindingFlags.NonPublic);
        SetNetworkValue(vehicle, "powerInstalled", true);
        consume.Invoke(vehicle, new object[] { 10f, 100f, false });
        Assert.That((float)vehicleType.GetProperty("EnergyRemaining").GetValue(vehicle), Is.EqualTo(100f));

        SetNetworkValue(vehicle, "poweredOn", true);
        consume.Invoke(vehicle, new object[] { 10f, 0f, false });
        Assert.That((float)vehicleType.GetProperty("EnergyRemaining").GetValue(vehicle), Is.EqualTo(99.5f).Within(0.001f));
        consume.Invoke(vehicle, new object[] { 10f, 100f, false });
        Assert.That((float)vehicleType.GetProperty("EnergyRemaining").GetValue(vehicle), Is.EqualTo(98.5f).Within(0.001f));
    }

    [Test]
    public void LargerVehicleHasMoreMassAndConsumesEnergyFaster()
    {
        bool configured = (bool)vehicleType.GetMethod("ConfigureFromAsset").Invoke(vehicle,
            new object[] { "test", "Test", new Vector3Int(1, 3, 5), 0, Color.white, 3f, 2f });
        Assert.That(configured, Is.True);
        Assert.That((float)vehicleType.GetProperty("Mass").GetValue(vehicle), Is.EqualTo(15f));
        Assert.That(vehicleObject.GetComponentInChildren<Rigidbody>().mass, Is.EqualTo(15f));

        SetNetworkValue(vehicle, "powerInstalled", true);
        SetNetworkValue(vehicle, "poweredOn", true);
        vehicleType.GetMethod("ConsumeEnergy", BindingFlags.Instance | BindingFlags.NonPublic)
            .Invoke(vehicle, new object[] { 10f, 100f, false });
        Assert.That((float)vehicleType.GetProperty("EnergyRemaining").GetValue(vehicle),
            Is.EqualTo(96.25f).Within(0.001f));
    }

    [Test]
    public void EmptyCubeShutsDownAndSurvivesVehicleSaveRoundTrip()
    {
        SetNetworkValue(vehicle, "powerInstalled", true);
        SetNetworkValue(vehicle, "powerEnergyUsed", 99.9f);
        SetNetworkValue(vehicle, "poweredOn", true);
        vehicleType.GetMethod("ConsumeEnergy", BindingFlags.Instance | BindingFlags.NonPublic)
            .Invoke(vehicle, new object[] { 10f, 0f, false });
        Assert.That((bool)vehicleType.GetProperty("IsOn").GetValue(vehicle), Is.False);
        Assert.That((bool)vehicleType.GetProperty("HasPower").GetValue(vehicle), Is.True);
        Assert.That((float)vehicleType.GetProperty("EnergyRemaining").GetValue(vehicle), Is.Zero);

        object save = vehicleType.GetMethod("CreateSave").Invoke(vehicle, null);
        string json = JsonUtility.ToJson(save);
        object restored = JsonUtility.FromJson(json, save.GetType());
        SetNetworkValue(vehicle, "powerEnergyUsed", 0f);
        vehicleType.GetMethod("ApplySave").Invoke(vehicle, new[] { restored });
        Assert.That((float)vehicleType.GetProperty("EnergyRemaining").GetValue(vehicle), Is.Zero);
        Assert.That((bool)vehicleType.GetProperty("HasPower").GetValue(vehicle), Is.True);

        object legacy = JsonUtility.FromJson("{\"powerInstalled\":true}", save.GetType());
        vehicleType.GetMethod("ApplySave").Invoke(vehicle, new[] { legacy });
        Assert.That((float)vehicleType.GetProperty("EnergyRemaining").GetValue(vehicle), Is.EqualTo(100f));
    }

    [Test]
    public void MultiplePowerCubesDrainInSlotOrderAndSurviveSaveRoundTrip()
    {
        Assert.That((bool)vehicleType.GetMethod("ConfigurePowerSlots").Invoke(vehicle, new object[] { 8 }), Is.True);
        Type saveType = Type.GetType("HostInventoryStore+SavedVehicle, Assembly-CSharp");
        object state = JsonUtility.FromJson(
            "{\"powerInstalled\":true,\"powerQuality\":200,\"powerEnergyUsed\":99.8,\"isOn\":true,"
            + "\"extraPowerSlots\":[{\"installed\":true,\"quality\":700,\"energyUsed\":99},"
            + "{},{},{},{},{},{\"installed\":true,\"quality\":800,\"energyUsed\":100}]}",
            saveType);
        vehicleType.GetMethod("ApplySave").Invoke(vehicle, new[] { state });
        MethodInfo consume = vehicleType.GetMethod("ConsumeEnergy", BindingFlags.Instance | BindingFlags.NonPublic);
        MethodInfo getSlot = vehicleType.GetMethod("GetPowerSlot");
        consume.Invoke(vehicle, new object[] { 10f, 0f, false });

        object first = getSlot.Invoke(vehicle, new object[] { 0 });
        object second = getSlot.Invoke(vehicle, new object[] { 1 });
        Assert.That((float)first.GetType().GetField("EnergyUsed").GetValue(first), Is.EqualTo(100f).Within(0.001f));
        Assert.That((float)second.GetType().GetField("EnergyUsed").GetValue(second), Is.EqualTo(99.3f).Within(0.001f));
        Assert.That((bool)vehicleType.GetProperty("IsOn").GetValue(vehicle), Is.True);

        object saved = vehicleType.GetMethod("CreateSave").Invoke(vehicle, null);
        object restored = JsonUtility.FromJson(JsonUtility.ToJson(saved), saveType);
        vehicleType.GetMethod("ApplySave").Invoke(vehicle, new[] { restored });
        object last = getSlot.Invoke(vehicle, new object[] { 7 });
        Assert.That((int)last.GetType().GetField("Quality").GetValue(last), Is.EqualTo(800));
        Assert.That((float)last.GetType().GetField("EnergyUsed").GetValue(last), Is.EqualTo(100f));
        consume.Invoke(vehicle, new object[] { 20f, 0f, false });
        Assert.That((bool)vehicleType.GetProperty("IsOn").GetValue(vehicle), Is.False);
        Assert.That((float)vehicleType.GetProperty("EnergyRemaining").GetValue(vehicle), Is.Zero);

        object legacy = JsonUtility.FromJson("{\"powerInstalled\":true,\"powerQuality\":300,\"powerEnergyUsed\":20}", saveType);
        vehicleType.GetMethod("ApplySave").Invoke(vehicle, new[] { legacy });
        first = getSlot.Invoke(vehicle, new object[] { 0 });
        last = getSlot.Invoke(vehicle, new object[] { 7 });
        Assert.That((int)first.GetType().GetField("Quality").GetValue(first), Is.EqualTo(300));
        Assert.That((float)first.GetType().GetField("EnergyUsed").GetValue(first), Is.EqualTo(20f));
        Assert.That((int)last.GetType().GetField("Count").GetValue(last), Is.Zero);
    }

    [Test]
    public void GarageChargesOnlyRechargeableCubesAndPreservesTheirTypes()
    {
        Assert.That((bool)vehicleType.GetMethod("ConfigurePowerSlots").Invoke(vehicle, new object[] { 3 }), Is.True);
        Type saveType = Type.GetType("HostInventoryStore+SavedVehicle, Assembly-CSharp");
        object state = JsonUtility.FromJson(
            "{\"powerInstalled\":true,\"powerRechargeable\":true,\"powerEnergyUsed\":100,\"isOn\":true,"
            + "\"extraPowerSlots\":[{\"installed\":true,\"energyUsed\":40},"
            + "{\"installed\":true,\"rechargeable\":true,\"energyUsed\":80}]}", saveType);
        vehicleType.GetMethod("ApplySave").Invoke(vehicle, new[] { state });
        vehicleType.GetMethod("ConsumeEnergy", BindingFlags.Instance | BindingFlags.NonPublic)
            .Invoke(vehicle, new object[] { 10f, 0f, true });
        vehicleType.GetMethod("RechargePower", BindingFlags.Instance | BindingFlags.NonPublic)
            .Invoke(vehicle, new object[] { 60f });

        MethodInfo getSlot = vehicleType.GetMethod("GetPowerSlot");
        object first = getSlot.Invoke(vehicle, new object[] { 0 });
        object regular = getSlot.Invoke(vehicle, new object[] { 1 });
        object last = getSlot.Invoke(vehicle, new object[] { 2 });
        Assert.That((float)first.GetType().GetField("EnergyUsed").GetValue(first), Is.EqualTo(50f).Within(0.001f));
        Assert.That((float)regular.GetType().GetField("EnergyUsed").GetValue(regular), Is.EqualTo(40.5f).Within(0.001f));
        Assert.That((float)last.GetType().GetField("EnergyUsed").GetValue(last), Is.EqualTo(30f).Within(0.001f));
        object saved = vehicleType.GetMethod("CreateSave").Invoke(vehicle, null);
        object restored = JsonUtility.FromJson(JsonUtility.ToJson(saved), saveType);
        vehicleType.GetMethod("ApplySave").Invoke(vehicle, new[] { restored });
        first = getSlot.Invoke(vehicle, new object[] { 0 });
        last = getSlot.Invoke(vehicle, new object[] { 2 });
        Assert.That(first.GetType().GetField("ItemId").GetValue(first).ToString(), Is.EqualTo("rechargeable_power_cube"));
        Assert.That(last.GetType().GetField("ItemId").GetValue(last).ToString(), Is.EqualTo("rechargeable_power_cube"));
    }

    [Test]
    public void RepairGarageRestoresChassisIntegrityAtRechargeRateAndPersistsIt()
    {
        Assert.That((bool)vehicleType.GetMethod("ConfigureChassisIntegrity").Invoke(vehicle, new object[] { 100f }), Is.True);
        Type saveType = Type.GetType("HostInventoryStore+SavedVehicle, Assembly-CSharp");
        object state = JsonUtility.FromJson("{\"chassisDamage\":100}", saveType);
        vehicleType.GetMethod("ApplySave").Invoke(vehicle, new[] { state });

        vehicleType.GetMethod("RepairChassis", BindingFlags.Instance | BindingFlags.NonPublic)
            .Invoke(vehicle, new object[] { 60f });
        Assert.That((float)vehicleType.GetProperty("ChassisIntegrity").GetValue(vehicle), Is.EqualTo(50f).Within(0.001f));

        object saved = vehicleType.GetMethod("CreateSave").Invoke(vehicle, null);
        object restored = JsonUtility.FromJson(JsonUtility.ToJson(saved), saveType);
        vehicleType.GetMethod("ApplySave").Invoke(vehicle, new[] { restored });
        Assert.That((float)vehicleType.GetProperty("ChassisIntegrity").GetValue(vehicle), Is.EqualTo(50f).Within(0.001f));

        vehicleType.GetMethod("RepairChassis", BindingFlags.Instance | BindingFlags.NonPublic)
            .Invoke(vehicle, new object[] { 120f });
        Assert.That((float)vehicleType.GetProperty("ChassisIntegrity").GetValue(vehicle), Is.EqualTo(100f).Within(0.001f));
    }

    [Test]
    public void GarageRequiresTheEntireRotatedFootprintAndGroundLevel()
    {
        Type garageType = Type.GetType("GarageTerminal, Assembly-CSharp");
        GameObject garage = new GameObject("Test garage");
        GameObject ground = new GameObject("Test ground");
        try
        {
            garage.transform.position = origin;
            ground.transform.position = origin + Vector3.down;
            BoxCollider groundCollider = ground.AddComponent<BoxCollider>();
            groundCollider.size = new Vector3(100f, 2f, 100f);
            Component terminal = garage.AddComponent(garageType);
            garageType.GetField("ground", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(terminal, groundCollider);
            Physics.SyncTransforms();
            MethodInfo contains = garageType.GetMethod("ContainsVehicle");
            vehicleObject.transform.position = origin + new Vector3(23f, 0f, 0f);
            Assert.That((bool)contains.Invoke(terminal, new object[] { vehicleObject.transform, new Vector3Int(1, 1, 4) }), Is.True);
            vehicleObject.transform.rotation = Quaternion.Euler(0f, 90f, 0f);
            vehicleObject.transform.position += Vector3.right * 0.1f;
            Assert.That((bool)contains.Invoke(terminal, new object[] { vehicleObject.transform, new Vector3Int(1, 1, 4) }), Is.False);
            vehicleObject.transform.position = origin + Vector3.up * 3f;
            Assert.That((bool)contains.Invoke(terminal, new object[] { vehicleObject.transform, new Vector3Int(1, 1, 4) }), Is.False);
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(garage);
            UnityEngine.Object.DestroyImmediate(ground);
        }
    }

    [UnityTest]
    public IEnumerator SampleSceneContainsVisibleGarageAndVehiclePrefab()
    {
        yield return SceneManager.LoadSceneAsync("SampleScene", LoadSceneMode.Additive);
        yield return null;
        testScene = SceneManager.GetSceneAt(SceneManager.sceneCount - 1);
        GameObject cameraObject = null;
        GameObject volumeObject = null;
        foreach (GameObject root in testScene.GetRootGameObjects())
        {
            if (root.name == "Global Volume") volumeObject = root;
            Camera foundCamera = root.GetComponentInChildren<Camera>(true);
            if (foundCamera != null && foundCamera.CompareTag("MainCamera")) cameraObject = foundCamera.gameObject;
        }
        Assert.That(cameraObject, Is.Not.Null);
        Assert.That(cameraObject.GetComponent<Camera>().allowHDR, Is.True);
        Type cameraDataType = Type.GetType("UnityEngine.Rendering.Universal.UniversalAdditionalCameraData, Unity.RenderPipelines.Universal.Runtime");
        Assert.That(cameraDataType, Is.Not.Null);
        Component cameraData = cameraObject.GetComponent(cameraDataType);
        Assert.That(cameraData, Is.Not.Null);
        Assert.That((bool)cameraDataType.GetProperty("renderPostProcessing").GetValue(cameraData), Is.True);

        Assert.That(volumeObject, Is.Not.Null);
        Assert.That(volumeObject.activeInHierarchy, Is.True);
        Type volumeType = Type.GetType("UnityEngine.Rendering.Volume, Unity.RenderPipelines.Core.Runtime");
        Assert.That(volumeType, Is.Not.Null);
        Component volume = volumeObject.GetComponent(volumeType);
        Assert.That(volume, Is.Not.Null);
        Assert.That((bool)volumeType.GetProperty("isGlobal").GetValue(volume), Is.True);
        object profile = volumeType.GetField("sharedProfile").GetValue(volume);
        Assert.That(profile, Is.Not.Null);
        IList components = (IList)profile.GetType().GetField("components").GetValue(profile);
        Assert.That(components.Count, Is.EqualTo(1));
        object bloom = components[0];
        Assert.That(bloom.GetType().Name, Is.EqualTo("Bloom"));
        Assert.That((bool)bloom.GetType().GetField("active").GetValue(bloom), Is.True);
        object intensity = bloom.GetType().GetField("intensity").GetValue(bloom);
        Assert.That((bool)intensity.GetType().GetProperty("overrideState").GetValue(intensity), Is.True);
        Assert.That((float)intensity.GetType().GetProperty("value").GetValue(intensity), Is.GreaterThan(0f));

        Type garageType = Type.GetType("GarageTerminal, Assembly-CSharp");
        Component terminal = null;
        Component repairGarage = null;
        PropertyInfo isRepairGarage = garageType.GetProperty("IsRepairGarage");
        foreach (UnityEngine.Object item in UnityEngine.Object.FindObjectsByType(garageType))
        {
            Component candidate = item as Component;
            if ((bool)isRepairGarage.GetValue(candidate)) repairGarage = candidate;
            else terminal = candidate;
        }
        Assert.That(terminal, Is.Not.Null);
        Assert.That(garageType.GetField("vehiclePrefab", BindingFlags.Instance | BindingFlags.NonPublic)
            .GetValue(terminal), Is.Not.Null);
        Transform missionTerminal = terminal.transform.Find("Delivery Mission Terminal");
        Assert.That(missionTerminal, Is.Not.Null);
        Assert.That(missionTerminal.GetComponent<Collider>(), Is.Not.Null);
        Assert.That(missionTerminal.GetComponent(Type.GetType("MissionTerminalMarker, Assembly-CSharp")), Is.Not.Null);
        Type inventoryType = Type.GetType("PlayerInventory, Assembly-CSharp");
        Type terrainType = Type.GetType("UnevenGround, Assembly-CSharp");
        Component terrain = (Component)UnityEngine.Object.FindAnyObjectByType(terrainType);
        GameObject deliveryPlayer = new GameObject("Delivery placement test");
        try
        {
            Component inventory = deliveryPlayer.AddComponent(inventoryType);
            MethodInfo findLocation = inventoryType.GetMethod("TryFindDeliveryLocationWithRecharge",
                BindingFlags.Instance | BindingFlags.NonPublic);
            object[] loadArgs =
                { terrain.GetComponent<Collider>(), terminal.transform.position, 70f, Vector3.zero, Vector3.zero };
            Assert.That((bool)findLocation.Invoke(inventory, loadArgs), Is.True);
            Vector3 load = (Vector3)loadArgs[3];
            Vector3 loadRecharge = (Vector3)loadArgs[4];
            object[] unloadArgs =
                { terrain.GetComponent<Collider>(), load, 120f, Vector3.zero, Vector3.zero };
            Assert.That((bool)findLocation.Invoke(inventory, unloadArgs), Is.True);
            Vector3 unload = (Vector3)unloadArgs[3];
            Vector3 unloadRecharge = (Vector3)unloadArgs[4];
            Assert.That(Vector2.Distance(new Vector2(load.x, load.z), new Vector2(unload.x, unload.z)),
                Is.GreaterThanOrEqualTo(120f));
            Assert.That(Vector2.Distance(new Vector2(load.x, load.z),
                new Vector2(loadRecharge.x, loadRecharge.z)), Is.EqualTo(24f).Within(0.01f));
            Assert.That(Vector2.Distance(new Vector2(unload.x, unload.z),
                new Vector2(unloadRecharge.x, unloadRecharge.z)), Is.EqualTo(24f).Within(0.01f));

            MethodInfo isOnRechargeTile = inventoryType.GetMethod("IsVehicleOnDeliveryRechargeTile",
                BindingFlags.Static | BindingFlags.NonPublic);
            vehicleObject.transform.position = loadRecharge;
            Assert.That((bool)isOnRechargeTile.Invoke(null,
                new object[] { vehicleObject.transform, new Vector3Int(1, 1, 4), loadRecharge }), Is.True);
            vehicleObject.transform.position += Vector3.right * 20f;
            Assert.That((bool)isOnRechargeTile.Invoke(null,
                new object[] { vehicleObject.transform, new Vector3Int(1, 1, 4), loadRecharge }), Is.False);
        }
        finally
        {
            UnityEngine.Object.Destroy(deliveryPlayer);
        }
        Transform tile = terminal.transform.Find("Blue garage tile");
        Assert.That(tile, Is.Not.Null);
        Mesh mesh = tile.GetComponent<MeshFilter>().sharedMesh;
        Assert.That(mesh.bounds.size.x, Is.EqualTo(50f).Within(0.01f));
        Assert.That(mesh.bounds.size.z, Is.EqualTo(20f).Within(0.01f));
        MeshRenderer tileRenderer = tile.GetComponent<MeshRenderer>();
        Assert.That(tileRenderer.sharedMaterial.IsKeywordEnabled("_EMISSION"), Is.True);
        Color glowColor = tileRenderer.sharedMaterial.GetColor("_EmissionColor");
        Assert.That(glowColor.b, Is.GreaterThan(1f));
        Assert.That(glowColor.b, Is.GreaterThan(glowColor.r).And.GreaterThan(glowColor.g));
        Assert.That(tileRenderer.sharedMaterial.color.b, Is.LessThan(0.2f));
        AssertGarageGlow(tile, tileRenderer, false);

        Assert.That(repairGarage, Is.Not.Null);
        Transform repairTile = repairGarage.transform.Find("Green repair garage tile");
        Assert.That(repairTile, Is.Not.Null);
        MeshRenderer repairRenderer = repairTile.GetComponent<MeshRenderer>();
        Color repairGlow = repairRenderer.sharedMaterial.GetColor("_EmissionColor");
        Assert.That(repairGlow.g, Is.GreaterThan(1f));
        Assert.That(repairGlow.g, Is.GreaterThan(repairGlow.r).And.GreaterThan(repairGlow.b));
        Assert.That(repairRenderer.sharedMaterial.color.g, Is.LessThan(0.2f));
        AssertGarageGlow(repairTile, repairRenderer, true);
    }

    [Test]
    public void DeliveryDestinationTracksMissionStage()
    {
        Type inventoryType = Type.GetType("PlayerInventory, Assembly-CSharp");
        GameObject player = new GameObject("Compass mission test");
        try
        {
            Component inventory = player.AddComponent(inventoryType);
            MethodInfo destination = inventoryType.GetMethod("TryGetDeliveryDestination",
                BindingFlags.Instance | BindingFlags.NonPublic);
            object[] arguments = { Vector3.zero, false };
            Assert.That((bool)destination.Invoke(inventory, arguments), Is.False);
            object stage = inventoryType.GetField("deliveryStage", BindingFlags.Instance | BindingFlags.NonPublic)
                .GetValue(inventory);
            object load = inventoryType.GetField("deliveryLoadPosition", BindingFlags.Instance | BindingFlags.NonPublic)
                .GetValue(inventory);
            object unload = inventoryType.GetField("deliveryUnloadPosition", BindingFlags.Instance | BindingFlags.NonPublic)
                .GetValue(inventory);
            load.GetType().GetProperty("Value").SetValue(load, Vector3.forward * 100f);
            unload.GetType().GetProperty("Value").SetValue(unload, Vector3.right * 200f);
            stage.GetType().GetProperty("Value").SetValue(stage, 1);
            Assert.That((bool)destination.Invoke(inventory, arguments), Is.True);
            Assert.That((Vector3)arguments[0], Is.EqualTo(Vector3.forward * 100f));
            Assert.That((bool)arguments[1], Is.True);
            stage.GetType().GetProperty("Value").SetValue(stage, 2);
            Assert.That((bool)destination.Invoke(inventory, arguments), Is.True);
            Assert.That((Vector3)arguments[0], Is.EqualTo(Vector3.right * 200f));
            Assert.That((bool)arguments[1], Is.False);
            stage.GetType().GetProperty("Value").SetValue(stage, 0);
            Assert.That((bool)destination.Invoke(inventory, arguments), Is.False);
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(player);
        }
    }

    [Test]
    public void MissionCompassUsesCameraHeadingAndClampsOffscreenDirections()
    {
        Type cameraType = Type.GetType("CameraFollow, Assembly-CSharp");
        MethodInfo marker = cameraType.GetMethod("TryGetCompassMarker",
            BindingFlags.Static | BindingFlags.NonPublic);
        object[] args = { Vector3.zero, Vector3.forward, 350f, 0f };
        Assert.That((bool)marker.Invoke(null, args), Is.True);
        Assert.That((float)args[3], Is.EqualTo(10f).Within(0.01f));
        args = new object[] { Vector3.zero, Vector3.right, 45f, 0f };
        Assert.That((bool)marker.Invoke(null, args), Is.True);
        Assert.That((float)args[3], Is.EqualTo(45f).Within(0.01f));
        args = new object[] { Vector3.zero, new Vector3(-1f, 0f, -1f), 0f, 0f };
        Assert.That((bool)marker.Invoke(null, args), Is.True);
        Assert.That((float)args[3], Is.EqualTo(-90f).Within(0.01f));
        args = new object[] { Vector3.zero, new Vector3(1f, 0f, -1f), 0f, 0f };
        Assert.That((bool)marker.Invoke(null, args), Is.True);
        Assert.That((float)args[3], Is.EqualTo(90f).Within(0.01f));
        args = new object[] { Vector3.zero, Vector3.up, 0f, 0f };
        Assert.That((bool)marker.Invoke(null, args), Is.False);
    }

    [Test]
    public void DeliveryCargoTransfersInBatchesAndRejectsChangedCargo()
    {
        Type inventoryType = Type.GetType("PlayerInventory, Assembly-CSharp");
        Type stateType = Type.GetType("HostInventoryStore+SavedVehicle, Assembly-CSharp");
        Type itemType = Type.GetType("HostInventoryStore+SavedItem, Assembly-CSharp");
        object state = Activator.CreateInstance(stateType);
        IList cargo = (IList)stateType.GetField("cargo").GetValue(state);
        MethodInfo load = inventoryType.GetMethod("TryPrepareDeliveryLoad", BindingFlags.Static | BindingFlags.NonPublic);
        MethodInfo unload = inventoryType.GetMethod("TryPrepareDeliveryUnload", BindingFlags.Static | BindingFlags.NonPublic);
        Assert.That((bool)load.Invoke(null, new object[] { state, 3, 0 }), Is.False);
        Assert.That(cargo.Count, Is.Zero);
        for (int loaded = 0; loaded < 1000; loaded += 50)
        {
            Assert.That((bool)load.Invoke(null, new object[] { state, 4, loaded }), Is.True);
            int current = 0;
            foreach (object item in cargo) current += (int)itemType.GetField("count").GetValue(item);
            Assert.That(current, Is.EqualTo(loaded + 50));
        }
        Assert.That(cargo.Count, Is.EqualTo(4));
        Assert.That((bool)load.Invoke(null, new object[] { state, 32, 0 }), Is.False);
        itemType.GetField("count").SetValue(cargo[0], 249);
        Assert.That((bool)unload.Invoke(null, new object[] { state, 0 }), Is.False);
        Assert.That(cargo.Count, Is.EqualTo(4));
        itemType.GetField("count").SetValue(cargo[0], 250);
        object other = JsonUtility.FromJson(
            "{\"itemId\":\"other\",\"itemName\":\"Other\",\"count\":1}", itemType);
        cargo.Add(other);
        for (int unloaded = 0; unloaded < 1000; unloaded += 50)
        {
            Assert.That((bool)unload.Invoke(null, new object[] { state, unloaded }), Is.True);
            int current = 0;
            foreach (object item in cargo)
                if (item != other) current += (int)itemType.GetField("count").GetValue(item);
            Assert.That(current, Is.EqualTo(950 - unloaded));
        }
        Assert.That(cargo.Count, Is.EqualTo(1));
        Assert.That(cargo[0], Is.SameAs(other));
        Assert.That((bool)unload.Invoke(null, new object[] { state, 1000 }), Is.False);
    }

    [Test]
    public void DeliveryTransferTimerPausesAndResumesAtFiftyUnitsPerSecond()
    {
        Type inventoryType = Type.GetType("PlayerInventory, Assembly-CSharp");
        GameObject player = new GameObject("Delivery timer test");
        try
        {
            Component inventory = player.AddComponent(inventoryType);
            MethodInfo advance = inventoryType.GetMethod("AdvanceDeliveryTransferTimer",
                BindingFlags.Instance | BindingFlags.NonPublic);
            MethodInfo onTile = inventoryType.GetMethod("IsOnDeliveryTile",
                BindingFlags.Static | BindingFlags.NonPublic);
            FieldInfo active = inventoryType.GetField("deliveryTransferActive",
                BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That((bool)onTile.Invoke(null,
                new object[] { new Vector3(12f, 0f, 12f), Vector3.zero }), Is.True);
            Assert.That((bool)onTile.Invoke(null,
                new object[] { new Vector3(12.1f, 0f, 0f), Vector3.zero }), Is.False);
            Assert.That((bool)advance.Invoke(inventory, new object[] { 10UL, 0f }), Is.False);
            Assert.That((bool)advance.Invoke(inventory, new object[] { 10UL, 0.6f }), Is.False);
            active.SetValue(inventory, false);
            Assert.That((bool)advance.Invoke(inventory, new object[] { 10UL, 10f }), Is.False);
            Assert.That((bool)advance.Invoke(inventory, new object[] { 10UL, 10.41f }), Is.True);
            Assert.That((bool)advance.Invoke(inventory, new object[] { 10UL, 10.9f }), Is.False);
            Assert.That((bool)advance.Invoke(inventory, new object[] { 11UL, 11f }), Is.False);
            Assert.That((bool)advance.Invoke(inventory, new object[] { 11UL, 11.9f }), Is.False);
            Assert.That((bool)advance.Invoke(inventory, new object[] { 11UL, 12.01f }), Is.True);
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(player);
        }
    }

    [Test]
    public void DeliveryTileFollowsGround()
    {
        Type tileType = Type.GetType("DeliveryTileVisual, Assembly-CSharp");
        GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
        ground.transform.position = origin;
        ground.transform.localScale = new Vector3(100f, 2f, 100f);
        Physics.SyncTransforms();
        GameObject tile = null;
        try
        {
            MethodInfo create = tileType.GetMethod("Create");
            tile = (GameObject)create.Invoke(null, new object[]
                { ground.GetComponent<Collider>(), origin + Vector3.up, 12f, "LOAD", Color.cyan });
            Assert.That(tile, Is.Not.Null);
            Mesh mesh = tile.GetComponent<MeshFilter>().sharedMesh;
            Assert.That(mesh.bounds.size.x, Is.EqualTo(24f).Within(0.01f));
            Assert.That(mesh.bounds.size.z, Is.EqualTo(24f).Within(0.01f));
            foreach (Vector3 vertex in mesh.vertices)
                Assert.That(vertex.y, Is.EqualTo(0.1f).Within(0.01f));
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(tile);
            UnityEngine.Object.DestroyImmediate(ground);
        }
    }

    private static void AssertGarageGlow(Transform tile, MeshRenderer renderer, bool green)
    {
        ParticleSystem particles = tile.GetComponentInChildren<ParticleSystem>();
        Assert.That(particles, Is.Not.Null);
        Assert.That(particles.shape.shapeType, Is.EqualTo(ParticleSystemShapeType.MeshRenderer));
        Assert.That(particles.shape.meshRenderer, Is.EqualTo(renderer));
        Assert.That(particles.main.simulationSpace, Is.EqualTo(ParticleSystemSimulationSpace.World));
        Assert.That(particles.main.startSpeed.constantMax, Is.Zero);
        Assert.That(particles.velocityOverLifetime.enabled, Is.True);
        Assert.That(particles.velocityOverLifetime.space, Is.EqualTo(ParticleSystemSimulationSpace.World));
        Assert.That(particles.velocityOverLifetime.x.mode, Is.EqualTo(particles.velocityOverLifetime.y.mode));
        Assert.That(particles.velocityOverLifetime.z.mode, Is.EqualTo(particles.velocityOverLifetime.y.mode));
        Assert.That(particles.velocityOverLifetime.y.constantMin, Is.GreaterThan(0f));
        Assert.That(particles.velocityOverLifetime.x.constantMin, Is.Zero);
        Assert.That(particles.velocityOverLifetime.x.constantMax, Is.Zero);
        Assert.That(particles.velocityOverLifetime.z.constantMin, Is.Zero);
        Assert.That(particles.velocityOverLifetime.z.constantMax, Is.Zero);
        float particleTop = particles.main.startLifetime.constantMax * particles.velocityOverLifetime.y.constantMax
            + particles.main.startSize.constantMax / 2f;
        Assert.That(particleTop, Is.LessThanOrEqualTo(5f));
        Color particleColor = particles.main.startColor.color;
        float particlePrimary = green ? particleColor.g : particleColor.b;
        Assert.That(particlePrimary, Is.GreaterThan(1f).And.GreaterThan(particleColor.r));
        Assert.That(particlePrimary, Is.GreaterThan(green ? particleColor.b : particleColor.g));
        Mesh mesh = tile.GetComponent<MeshFilter>().sharedMesh;
        Assert.That(mesh.subMeshCount, Is.EqualTo(1));
        Material[] materials = renderer.sharedMaterials;
        Assert.That(materials.Length, Is.EqualTo(1));
        Assert.That(materials[0].IsKeywordEnabled("_EMISSION"), Is.True);
        Color glow = materials[0].GetColor("_EmissionColor");
        float primary = green ? glow.g : glow.b;
        Assert.That(primary, Is.GreaterThan(1f).And.GreaterThan(glow.r));
        Assert.That(primary, Is.GreaterThan(green ? glow.b : glow.g));
    }

    [Test]
    public void NewGarageVehiclesStartWithEngineAndRechargeablePower()
    {
        Type loader = Type.GetType("VehicleAssetLoader, Assembly-CSharp");
        MethodInfo applyAsset = loader.GetMethod("ApplyAssetToVehicle", new[] { vehicleType, typeof(string) });
        Type garageType = Type.GetType("GarageTerminal, Assembly-CSharp");
        MethodInfo install = garageType.GetMethod("InstallStartingCubes",
            BindingFlags.Static | BindingFlags.NonPublic);
        Type saveType = Type.GetType("HostInventoryStore+SavedVehicle, Assembly-CSharp");
        MethodInfo createSave = vehicleType.GetMethod("CreateSave");
        MethodInfo applySave = vehicleType.GetMethod("ApplySave");
        MethodInfo getSlot = vehicleType.GetMethod("GetPowerSlot");

        foreach (string assetId in new[] { "m68", "scout_speeder", "big_droid", "hm77" })
        {
            applyAsset.Invoke(null, new object[] { vehicle, assetId });
            object empty = JsonUtility.FromJson("{}", saveType);
            applySave.Invoke(vehicle, new[] { empty });
            object state = createSave.Invoke(vehicle, null);
            install.Invoke(null, new[] { vehicle, state });
            object restored = JsonUtility.FromJson(JsonUtility.ToJson(state), saveType);
            applySave.Invoke(vehicle, new[] { restored });

            int slotCount = (int)vehicleType.GetProperty("PowerSlotCount").GetValue(vehicle);
            Assert.That((bool)vehicleType.GetProperty("HasEngine").GetValue(vehicle), Is.EqualTo(assetId != "hm77"));
            Assert.That((bool)vehicleType.GetProperty("IsOn").GetValue(vehicle), Is.False);
            Assert.That((bool)vehicleType.GetProperty("HasPower").GetValue(vehicle), Is.EqualTo(assetId != "hm77"));
            for (int i = 0; i < slotCount; i++)
            {
                object slot = getSlot.Invoke(vehicle, new object[] { i });
                Assert.That((int)slot.GetType().GetField("Count").GetValue(slot),
                    Is.EqualTo(assetId == "hm77" ? 0 : 1), assetId);
                if (assetId == "hm77") continue;
                Assert.That(slot.GetType().GetField("ItemId").GetValue(slot).ToString(),
                    Is.EqualTo("rechargeable_power_cube"), assetId);
                Assert.That((float)slot.GetType().GetField("EnergyUsed").GetValue(slot), Is.Zero, assetId);
            }
        }
    }

    [Test]
    public void Ht77AssetConfiguresEightPowerSlotsWithoutChangingOtherVehicles()
    {
        Type loader = Type.GetType("VehicleAssetLoader, Assembly-CSharp");
        MethodInfo apply = loader.GetMethod("ApplyAssetToVehicle", new[] { vehicleType, typeof(string) });
        apply.Invoke(null, new object[] { vehicle, "big_droid" });
        Assert.That((int)vehicleType.GetProperty("PowerSlotCount").GetValue(vehicle), Is.EqualTo(8));
        apply.Invoke(null, new object[] { vehicle, "m86" });
        Assert.That((int)vehicleType.GetProperty("PowerSlotCount").GetValue(vehicle), Is.EqualTo(1));
    }

    [Test]
    public void FreightBargeAssetIsUnpoweredCargoWithFrontHitch()
    {
        Type loader = Type.GetType("VehicleAssetLoader, Assembly-CSharp");
        loader.GetMethod("ApplyAssetToVehicle", new[] { vehicleType, typeof(string) })
            .Invoke(null, new object[] { vehicle, "hm77" });
        Assert.That((bool)vehicleType.GetProperty("IsFreightBarge").GetValue(vehicle), Is.True);
        Assert.That((int)vehicleType.GetProperty("CargoSlotCount").GetValue(vehicle), Is.EqualTo(32));
        Assert.That((int)vehicleType.GetProperty("UsedCargoCapacity").GetValue(vehicle), Is.EqualTo(0));
        BoxCollider body = vehicleObject.GetComponentInChildren<BoxCollider>();
        Assert.That(body.size, Is.EqualTo(new Vector3(5f, 5f, 15f)));
        Transform hitch = vehicleObject.transform.Find("Vehicle Geometry/Vehicle Visuals/Hitch Point");
        Assert.That(hitch, Is.Not.Null);
        Assert.That(hitch.localPosition.z, Is.GreaterThan(body.size.z * 0.5f));
        Assert.That((bool)vehicleType.GetMethod("TryMount").Invoke(vehicle, new object[] { null }), Is.False);
        Assert.That((bool)vehicleType.GetMethod("TrySetPower").Invoke(vehicle, new object[] { true, 0UL }), Is.False);
    }

    [Test]
    public void FreightBargeCapacityTotalsItemsAcrossCargoStacks()
    {
        Type loader = Type.GetType("VehicleAssetLoader, Assembly-CSharp");
        loader.GetMethod("ApplyAssetToVehicle", new[] { vehicleType, typeof(string) })
            .Invoke(null, new object[] { vehicle, "hm77" });
        Type slotType = Type.GetType("InventorySlot, Assembly-CSharp");
        object cargo = vehicleType.GetProperty("Cargo").GetValue(vehicle);
        MethodInfo add = cargo.GetType().GetMethod("Add", new[] { slotType });
        PropertyInfo usedCapacity = vehicleType.GetProperty("UsedCargoCapacity");
        object stack = Activator.CreateInstance(slotType);
        FieldInfo count = slotType.GetField("Count");
        PropertyInfo canAccept = vehicleType.GetProperty("CanAcceptCargoItem");

        Assert.That((int)usedCapacity.GetValue(vehicle), Is.EqualTo(0));
        Assert.That((bool)canAccept.GetValue(vehicle), Is.True);
        count.SetValue(stack, 99);
        add.Invoke(cargo, new[] { stack });
        count.SetValue(stack, 23);
        add.Invoke(cargo, new[] { stack });
        Assert.That((int)usedCapacity.GetValue(vehicle), Is.EqualTo(122));
        Assert.That((float)vehicleType.GetProperty("Mass").GetValue(vehicle), Is.EqualTo(497f));
        Assert.That(vehicleObject.GetComponentInChildren<Rigidbody>().mass, Is.EqualTo(497f));

        cargo.GetType().GetMethod("RemoveAt").Invoke(cargo, new object[] { 0 });
        Assert.That((int)usedCapacity.GetValue(vehicle), Is.EqualTo(23));
        Assert.That(vehicleObject.GetComponentInChildren<Rigidbody>().mass, Is.EqualTo(398f));
        cargo.GetType().GetMethod("Clear").Invoke(cargo, null);
        count.SetValue(stack, 99);
        for (int i = 0; i < 10; i++)
            add.Invoke(cargo, new[] { stack });
        count.SetValue(stack, 9);
        add.Invoke(cargo, new[] { stack });
        Assert.That((int)usedCapacity.GetValue(vehicle), Is.EqualTo(999));
        Assert.That((bool)canAccept.GetValue(vehicle), Is.True);
        count.SetValue(stack, 1);
        add.Invoke(cargo, new[] { stack });
        Assert.That((int)usedCapacity.GetValue(vehicle), Is.EqualTo(1000));
        Assert.That((bool)canAccept.GetValue(vehicle), Is.False);
        add.Invoke(cargo, new[] { stack });
        Assert.That((int)usedCapacity.GetValue(vehicle), Is.EqualTo(1001));
        Assert.That((bool)canAccept.GetValue(vehicle), Is.False);
        cargo.GetType().GetMethod("RemoveAt").Invoke(cargo, new object[] { 0 });
        Assert.That((bool)canAccept.GetValue(vehicle), Is.True);

        loader.GetMethod("ApplyAssetToVehicle", new[] { vehicleType, typeof(string) })
            .Invoke(null, new object[] { vehicle, "m86" });
        count.SetValue(stack, 99);
        add.Invoke(cargo, new[] { stack });
        Assert.That((int)usedCapacity.GetValue(vehicle), Is.EqualTo(1001));
        Assert.That((bool)canAccept.GetValue(vehicle), Is.True);
    }

    [Test]
    public void DestroyLoadRequiresAnUnchangedNonemptyCargoSnapshot()
    {
        Type slotType = Type.GetType("InventorySlot, Assembly-CSharp");
        object cargo = vehicleType.GetProperty("Cargo").GetValue(vehicle);
        MethodInfo add = cargo.GetType().GetMethod("Add", new[] { slotType });
        MethodInfo matches = vehicleType.GetMethod("MatchesCargoSnapshot", BindingFlags.Instance | BindingFlags.NonPublic);
        Array snapshot = Array.CreateInstance(slotType, 1);
        object stack = Activator.CreateInstance(slotType);
        slotType.GetField("Count").SetValue(stack, 12);
        slotType.GetField("Quality").SetValue(stack, 100);
        add.Invoke(cargo, new[] { stack });
        snapshot.SetValue(stack, 0);

        Assert.That((bool)matches.Invoke(vehicle, new object[] { snapshot }), Is.True);
        slotType.GetField("Quality").SetValue(stack, 101);
        snapshot.SetValue(stack, 0);
        Assert.That((bool)matches.Invoke(vehicle, new object[] { snapshot }), Is.False);
        Assert.That((bool)matches.Invoke(vehicle, new object[] { Array.CreateInstance(slotType, 0) }), Is.False);
        Assert.That((bool)matches.Invoke(vehicle, new object[] { null }), Is.False);

        MethodInfo destroy = vehicleType.GetMethod("TryDestroyCargo", BindingFlags.Instance | BindingFlags.NonPublic);
        object[] arguments = { snapshot, null };
        Assert.That((bool)destroy.Invoke(vehicle, arguments), Is.False);
        Assert.That((int)vehicleType.GetProperty("UsedCargoCapacity").GetValue(vehicle), Is.EqualTo(12));
    }

    [Test]
    public void FreightBargeCargoAcceptsAndRestoresStacksUpTo250()
    {
        Type loader = Type.GetType("VehicleAssetLoader, Assembly-CSharp");
        MethodInfo apply = loader.GetMethod("ApplyAssetToVehicle", new[] { vehicleType, typeof(string) });
        apply.Invoke(null, new object[] { vehicle, "hm77" });
        Type itemType = Type.GetType("HostInventoryStore+SavedItem, Assembly-CSharp");
        Type saveType = Type.GetType("HostInventoryStore+SavedVehicle, Assembly-CSharp");
        MethodInfo valid = vehicleType.GetMethod("IsValidCargoItem", BindingFlags.Instance | BindingFlags.NonPublic);
        object item = JsonUtility.FromJson(
            "{\"itemId\":\"generic_cargo\",\"itemName\":\"Generic Cargo\",\"count\":250}", itemType);
        Assert.That((bool)valid.Invoke(vehicle, new[] { item }), Is.True);
        itemType.GetField("count").SetValue(item, 251);
        Assert.That((bool)valid.Invoke(vehicle, new[] { item }), Is.False);
        itemType.GetField("count").SetValue(item, 250);
        object save = Activator.CreateInstance(saveType);
        IList savedCargo = (IList)saveType.GetField("cargo").GetValue(save);
        for (int i = 0; i < 4; i++) savedCargo.Add(item);
        vehicleType.GetMethod("ApplySave").Invoke(vehicle, new[] { save });
        object roundTrip = vehicleType.GetMethod("CreateSave").Invoke(vehicle, null);
        IList restoredCargo = (IList)saveType.GetField("cargo").GetValue(roundTrip);
        Assert.That(restoredCargo.Count, Is.EqualTo(4));
        foreach (object stack in restoredCargo)
            Assert.That((int)itemType.GetField("count").GetValue(stack), Is.EqualTo(250));
        Assert.That((int)vehicleType.GetProperty("UsedCargoCapacity").GetValue(vehicle), Is.EqualTo(1000));

        apply.Invoke(null, new object[] { vehicle, "m86" });
        Assert.That((bool)valid.Invoke(vehicle, new[] { item }), Is.False);
        itemType.GetField("count").SetValue(item, 99);
        Assert.That((bool)valid.Invoke(vehicle, new[] { item }), Is.True);
    }

    [UnityTest]
    public IEnumerator TowedBargeMassChangesTractorSpeedAndEnergyUse()
    {
        UnityEngine.Object.Destroy(vehicleObject);
        vehicleObject = null;
        Type managerType = Type.GetType("Unity.Netcode.NetworkManager, Unity.Netcode.Runtime");
        foreach (UnityEngine.Object existing in UnityEngine.Object.FindObjectsByType(managerType))
        {
            Component existingManager = (Component)existing;
            managerType.GetMethod("Shutdown", new[] { typeof(bool) }).Invoke(existingManager, new object[] { false });
            UnityEngine.Object.Destroy(existingManager.gameObject);
        }
        yield return null;
        if (SceneManager.GetSceneByName("SampleScene").isLoaded)
        {
            emptyScene = SceneManager.CreateScene("TowingLoadTestSetup");
            Assert.That(SceneManager.SetActiveScene(emptyScene), Is.True);
            while (SceneManager.GetSceneByName("SampleScene").isLoaded)
                yield return SceneManager.UnloadSceneAsync(SceneManager.GetSceneByName("SampleScene"));
        }
        yield return SceneManager.LoadSceneAsync("SampleScene", LoadSceneMode.Additive);
        yield return null;
        testScene = SceneManager.GetSceneByName("SampleScene");
        Assert.That(SceneManager.SetActiveScene(testScene), Is.True);
        manager = UnityEngine.Object.FindAnyObjectByType(managerType) as Component;
        object config = managerType.GetField("NetworkConfig").GetValue(manager);
        config.GetType().GetField("PlayerPrefab").SetValue(config, null);
        Type transportType = Type.GetType(
            "Unity.Netcode.Transports.SinglePlayer.SinglePlayerTransport, Unity.Netcode.Runtime");
        config.GetType().GetField("NetworkTransport").SetValue(config, manager.gameObject.AddComponent(transportType));
        Assert.That((bool)managerType.GetMethod("StartHost").Invoke(manager, null), Is.True);
        yield return null;

        Component tractor = null;
        Component barge = null;
        foreach (UnityEngine.Object candidate in UnityEngine.Object.FindObjectsByType(vehicleType))
        {
            Component component = (Component)candidate;
            if ((bool)vehicleType.GetProperty("CanTowBarge").GetValue(component)) tractor = component;
            if ((bool)vehicleType.GetProperty("IsFreightBarge").GetValue(component)) barge = component;
        }
        Assert.That(tractor, Is.Not.Null);
        Assert.That(barge, Is.Not.Null);
        Assert.That((bool)vehicleType.GetProperty("IsReady").GetValue(barge), Is.True);
        ((Behaviour)tractor).enabled = false;
        ((Behaviour)barge).enabled = false;
        Type networkObjectType = Type.GetType("Unity.Netcode.NetworkObject, Unity.Netcode.Runtime");
        ulong bargeId = (ulong)networkObjectType.GetProperty("NetworkObjectId")
            .GetValue(barge.GetComponent(networkObjectType));
        object cargo = vehicleType.GetProperty("Cargo").GetValue(barge);
        Type slotType = Type.GetType("InventorySlot, Assembly-CSharp");
        MethodInfo add = cargo.GetType().GetMethod("Add", new[] { slotType });
        MethodInfo clear = cargo.GetType().GetMethod("Clear");
        ArrayList originalCargo = new ArrayList();
        int cargoCount = (int)cargo.GetType().GetProperty("Count").GetValue(cargo);
        PropertyInfo cargoItem = cargo.GetType().GetProperty("Item");
        for (int i = 0; i < cargoCount; i++) originalCargo.Add(cargoItem.GetValue(cargo, new object[] { i }));
        PropertyInfo speed = vehicleType.GetProperty("TowingSpeedMultiplier");
        PropertyInfo load = vehicleType.GetProperty("TowingLoadMultiplier");
        MethodInfo consume = vehicleType.GetMethod("ConsumeEnergy", BindingFlags.Instance | BindingFlags.NonPublic);
        try
        {
            clear.Invoke(cargo, null);
            SetNetworkValue(tractor, "towedBargeId", ulong.MaxValue);
            Assert.That((float)speed.GetValue(tractor), Is.EqualTo(1f));
            Assert.That((float)load.GetValue(tractor), Is.EqualTo(1f));

            SetNetworkValue(tractor, "towedBargeId", bargeId);
            Assert.That((float)load.GetValue(tractor), Is.EqualTo(1.375f).Within(0.001f));
            Assert.That((float)speed.GetValue(tractor), Is.EqualTo(1f / 1.375f).Within(0.001f));
            object stack = Activator.CreateInstance(slotType);
            slotType.GetField("Count").SetValue(stack, 99);
            for (int i = 0; i < 10; i++) add.Invoke(cargo, new[] { stack });
            slotType.GetField("Count").SetValue(stack, 10);
            add.Invoke(cargo, new[] { stack });
            Assert.That((float)vehicleType.GetProperty("Mass").GetValue(barge), Is.EqualTo(1375f));
            Assert.That((float)load.GetValue(tractor), Is.EqualTo(2.375f).Within(0.001f));
            Assert.That((float)speed.GetValue(tractor), Is.EqualTo(1f / 2.375f).Within(0.001f));

            SetNetworkValue(tractor, "powerInstalled", true);
            SetNetworkValue(tractor, "powerEnergyUsed", 0f);
            SetNetworkValue(tractor, "poweredOn", true);
            consume.Invoke(tractor, new object[] { 1f, 10f, false });
            object powerSlot = vehicleType.GetMethod("GetPowerSlot").Invoke(tractor, new object[] { 0 });
            float energyUsed = (float)powerSlot.GetType().GetField("EnergyUsed").GetValue(powerSlot);
            Assert.That(energyUsed, Is.EqualTo(3.125f * 2.375f).Within(0.001f));
            clear.Invoke(cargo, null);
            Assert.That((float)speed.GetValue(tractor), Is.EqualTo(1f / 1.375f).Within(0.001f));
            SetNetworkValue(tractor, "towedBargeId", ulong.MaxValue);
            Assert.That((float)speed.GetValue(tractor), Is.EqualTo(1f));
        }
        finally
        {
            clear.Invoke(cargo, null);
            foreach (object slot in originalCargo) add.Invoke(cargo, new[] { slot });
            SetNetworkValue(tractor, "towedBargeId", ulong.MaxValue);
            vehicleType.GetField("vehicleStateSavePending", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(tractor, false);
        }
    }

    [Test]
    public void AutomaticHitchRequiresCloseAlignedConnectionPoints()
    {
        Type loader = Type.GetType("VehicleAssetLoader, Assembly-CSharp");
        MethodInfo apply = loader.GetMethod("ApplyAssetToVehicle", new[] { vehicleType, typeof(string) });
        apply.Invoke(null, new object[] { vehicle, "big_droid" });
        bargeObject = new GameObject("Test Barge");
        Component barge = bargeObject.AddComponent(vehicleType);
        apply.Invoke(null, new object[] { barge, "hm77" });
        MethodInfo inRange = vehicleType.GetMethod("IsBargeInHitchRange", BindingFlags.Instance | BindingFlags.NonPublic);
        bargeObject.transform.position = origin + Vector3.back * 15f;
        Assert.That((bool)inRange.Invoke(vehicle, new object[] { barge }), Is.True);
        Assert.That(Vector3.Distance(vehicleObject.transform.position, bargeObject.transform.position) - 10f,
            Is.EqualTo(5f).Within(0.001f), "The connected vehicles should have a five-unit body gap.");
        bargeObject.transform.position += Vector3.back;
        Assert.That((bool)inRange.Invoke(vehicle, new object[] { barge }), Is.False);
        bargeObject.transform.position = origin + Vector3.forward * 5f;
        bargeObject.transform.rotation = Quaternion.Euler(0f, 180f, 0f);
        Assert.That((bool)inRange.Invoke(vehicle, new object[] { barge }), Is.False);
    }

    [Test]
    public void BargeFollowsHitchAndArticulatesOnTurns()
    {
        Type loader = Type.GetType("VehicleAssetLoader, Assembly-CSharp");
        MethodInfo apply = loader.GetMethod("ApplyAssetToVehicle", new[] { vehicleType, typeof(string) });
        apply.Invoke(null, new object[] { vehicle, "big_droid" });
        bargeObject = new GameObject("Test Barge");
        bargeObject.transform.position = origin;
        Component barge = bargeObject.AddComponent(vehicleType);
        apply.Invoke(null, new object[] { barge, "hm77" });
        obstacle = GameObject.CreatePrimitive(PrimitiveType.Cube);
        obstacle.transform.position = origin + Vector3.down * 0.5f;
        obstacle.transform.localScale = new Vector3(50f, 1f, 50f);
        Physics.SyncTransforms();

        MethodInfo pose = vehicleType.GetMethod("TryCalculateBargePose", BindingFlags.Instance | BindingFlags.NonPublic);
        Vector3 tractorPosition = origin + new Vector3(2f, 0f, 12.4f);
        object[] args = { tractorPosition, Quaternion.identity, Vector3.zero, Quaternion.identity, vehicle };
        Assert.That((bool)pose.Invoke(barge, args), Is.True);
        Vector3 position = (Vector3)args[2];
        Quaternion rotation = (Quaternion)args[3];
        Vector3 rearHitch = tractorPosition + Vector3.back * 5f;
        Vector3 frontHitch = position + rotation * Vector3.forward * 10f;
        Assert.That(Vector3.Distance(frontHitch, rearHitch), Is.LessThan(0.001f));
        Assert.That(Quaternion.Angle(rotation, Quaternion.identity), Is.GreaterThan(1f));
        Assert.That(position.y, Is.EqualTo(origin.y).Within(0.001f));

        GameObject wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
        try
        {
            wall.transform.position = origin + new Vector3(0f, 1f, 9f);
            wall.transform.localScale = new Vector3(8f, 2f, 0.25f);
            Physics.SyncTransforms();
            MethodInfo clear = vehicleType.GetMethod("IsBargePoseClear", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That((bool)clear.Invoke(barge, new object[] { origin + Vector3.forward * 2f, Quaternion.identity, vehicle }),
                Is.False, "The trailer must not move through a wall.");
        }
        finally
        {
            UnityEngine.Object.Destroy(wall);
        }
    }

    [Test]
    public void RemovingPowerCubeShutsDownOnlyWhenNoChargedCubeRemains()
    {
        Type saveType = Type.GetType("HostInventoryStore+SavedVehicle, Assembly-CSharp");
        object state = JsonUtility.FromJson(
            "{\"powerInstalled\":true,\"powerEnergyUsed\":10,\"isOn\":true,"
            + "\"extraPowerSlots\":[{\"installed\":true,\"energyUsed\":50},"
            + "{\"installed\":true,\"energyUsed\":100}]}",
            saveType);
        MethodInfo remove = vehicleType.GetMethod("RemovePowerCube", BindingFlags.Static | BindingFlags.NonPublic);
        FieldInfo isOn = saveType.GetField("isOn");
        remove.Invoke(null, new object[] { state, 0 });
        Assert.That((bool)isOn.GetValue(state), Is.True);
        remove.Invoke(null, new object[] { state, 1 });
        Assert.That((bool)isOn.GetValue(state), Is.False);
    }

    [Test]
    public void CubeChargeIsPreservedByItemCloningAndDistinguishesStacks()
    {
        Type itemType = Type.GetType("HostInventoryStore+SavedItem, Assembly-CSharp");
        Type storeType = Type.GetType("HostInventoryStore, Assembly-CSharp");
        IList items = (IList)Activator.CreateInstance(typeof(System.Collections.Generic.List<>).MakeGenericType(itemType));
        object item = Activator.CreateInstance(itemType);
        itemType.GetField("itemId").SetValue(item, "power_cube");
        itemType.GetField("energyUsed").SetValue(item, 75f);
        items.Add(item);
        IList clones = (IList)storeType.GetMethod("CloneItems", BindingFlags.Static | BindingFlags.NonPublic)
            .Invoke(null, new object[] { items });
        Assert.That((float)itemType.GetField("energyUsed").GetValue(clones[0]), Is.EqualTo(75f));

        object full = Activator.CreateInstance(itemType);
        itemType.GetField("itemId").SetValue(full, "power_cube");
        Type inventoryType = Type.GetType("PlayerInventory, Assembly-CSharp");
        MethodInfo sameItem = inventoryType.GetMethod("SameItem", BindingFlags.Static | BindingFlags.NonPublic,
            null, new[] { itemType, itemType }, null);
        Assert.That((bool)sameItem.Invoke(null, new[] { item, full }), Is.False);
    }

    [Test]
    public void CubeChargeSurvivesPlayerInventoryAndDroppedPickupData()
    {
        Type itemType = Type.GetType("HostInventoryStore+SavedItem, Assembly-CSharp");
        Type inventoryType = Type.GetType("PlayerInventory, Assembly-CSharp");
        Type pickupType = Type.GetType("WorldPickup, Assembly-CSharp");
        IList items = (IList)Activator.CreateInstance(typeof(System.Collections.Generic.List<>).MakeGenericType(itemType));
        object item = Activator.CreateInstance(itemType);
        itemType.GetField("itemId").SetValue(item, "power_cube");
        itemType.GetField("itemName").SetValue(item, "Power Cube");
        itemType.GetField("count").SetValue(item, 1);
        itemType.GetField("energyUsed").SetValue(item, 42f);
        items.Add(item);

        GameObject player = new GameObject("Inventory Test");
        GameObject pickup = new GameObject("Pickup Test");
        try
        {
            Component inventory = player.AddComponent(inventoryType);
            inventoryType.GetMethod("ApplySavedItems", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(inventory, new object[] { items });
            IList saved = (IList)inventoryType.GetMethod("CreateSavedItems", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(inventory, null);
            Assert.That((float)itemType.GetField("energyUsed").GetValue(saved[0]), Is.EqualTo(42f));

            Component worldPickup = pickup.AddComponent(pickupType);
            pickupType.GetMethod("Initialize").Invoke(worldPickup,
                new object[] { "drop-test", "power_cube", "Power Cube", 1, 0, 0, 0, 0, 42f, 0, 0, 0, 0 });
            Assert.That((float)pickupType.GetProperty("EnergyUsed").GetValue(worldPickup), Is.EqualTo(42f));
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(player);
            UnityEngine.Object.DestroyImmediate(pickup);
        }
    }

    [Test]
    public void RadioactiveStatsSurviveInventoryAndPickupRoundTrip()
    {
        Type itemType = Type.GetType("HostInventoryStore+SavedItem, Assembly-CSharp");
        Type inventoryType = Type.GetType("PlayerInventory, Assembly-CSharp");
        Type pickupType = Type.GetType("WorldPickup, Assembly-CSharp");
        Assert.That(itemType, Is.Not.Null);
        Assert.That(inventoryType, Is.Not.Null);
        Assert.That(pickupType, Is.Not.Null);

        object item = Activator.CreateInstance(itemType);
        itemType.GetField("itemId").SetValue(item, "radioactive");
        itemType.GetField("itemName").SetValue(item, "Radioactive");
        itemType.GetField("count").SetValue(item, 5);
        itemType.GetField("quality").SetValue(item, 800);
        itemType.GetField("potentialEnergy").SetValue(item, 901);
        itemType.GetField("coldResistance").SetValue(item, 902);
        itemType.GetField("decayResistance").SetValue(item, 903);
        itemType.GetField("entangleResistance").SetValue(item, 904);
        IList items = (IList)Activator.CreateInstance(
            typeof(System.Collections.Generic.List<>).MakeGenericType(itemType));
        items.Add(item);

        GameObject player = new GameObject("Radioactive Inventory Test");
        GameObject pickup = new GameObject("Radioactive Pickup Test");
        try
        {
            Component inventory = player.AddComponent(inventoryType);
            inventoryType.GetMethod("ApplySavedItems", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(inventory, new object[] { items });
            IList saved = (IList)inventoryType.GetMethod("CreateSavedItems", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(inventory, null);
            Assert.That((int)itemType.GetField("potentialEnergy").GetValue(saved[0]), Is.EqualTo(901));
            Assert.That((int)itemType.GetField("coldResistance").GetValue(saved[0]), Is.EqualTo(902));
            Assert.That((int)itemType.GetField("decayResistance").GetValue(saved[0]), Is.EqualTo(903));
            Assert.That((int)itemType.GetField("entangleResistance").GetValue(saved[0]), Is.EqualTo(904));

            Component worldPickup = pickup.AddComponent(pickupType);
            pickupType.GetMethod("Initialize").Invoke(worldPickup,
                new object[] { "radioactive-test", "radioactive", "Radioactive", 5, 800, 0, 0, 0, 0f, 901, 902, 903, 904 });
            Assert.That((int)pickupType.GetProperty("PotentialEnergy").GetValue(worldPickup), Is.EqualTo(901));
            Assert.That((int)pickupType.GetProperty("ColdResistance").GetValue(worldPickup), Is.EqualTo(902));
            Assert.That((int)pickupType.GetProperty("DecayResistance").GetValue(worldPickup), Is.EqualTo(903));
            Assert.That((int)pickupType.GetProperty("EntangleResistance").GetValue(worldPickup), Is.EqualTo(904));
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(player);
            UnityEngine.Object.DestroyImmediate(pickup);
        }
    }

    [UnityTest]
    public IEnumerator PlayerCannotWalkThroughParkedVehicle()
    {
        riderObject.transform.position = origin + new Vector3(0f, 1f, -4f);
        Physics.SyncTransforms();
        yield return null;

        rider.Move(Vector3.forward * 3f);
        Assert.That(riderObject.transform.position.z - origin.z, Is.LessThan(-2.3f));
    }

    [UnityTest]
    public IEnumerator FullVehicleBodyStopsAtObstacleButIgnoresTriggers()
    {
        obstacle = GameObject.CreatePrimitive(PrimitiveType.Cube);
        obstacle.transform.position = origin + new Vector3(0f, 0.5f, 3f);
        obstacle.transform.localScale = new Vector3(3f, 3f, 0.1f);
        Collider obstacleCollider = obstacle.GetComponent<Collider>();
        obstacleCollider.isTrigger = true;
        yield return null;

        Vector3 requested = Vector3.forward * 3f;
        Vector3 withoutSolidObstacle = ConstrainMovement(requested);
        Assert.That(withoutSolidObstacle.z, Is.EqualTo(3f).Within(0.01f));

        obstacleCollider.isTrigger = false;
        Physics.SyncTransforms();
        Vector3 stopped = ConstrainMovement(requested);
        Assert.That(stopped.z, Is.InRange(0.8f, 0.96f));
    }

    [UnityTest]
    public IEnumerator RotationDoesNotSwingVehicleThroughObstacle()
    {
        obstacle = GameObject.CreatePrimitive(PrimitiveType.Cube);
        obstacle.transform.position = origin + new Vector3(1.5f, 0.5f, 0f);
        obstacle.transform.localScale = new Vector3(0.1f, 3f, 2f);
        yield return null;

        Quaternion result = (Quaternion)vehicleType.GetMethod("ConstrainRiderRotation")
            .Invoke(vehicle, new object[] { rider, Quaternion.Euler(0f, 90f, 0f) });
        Assert.That(Quaternion.Angle(Quaternion.identity, result), Is.LessThan(89f));
    }

    [UnityTest]
    public IEnumerator VehicleKeysAccelerateBrakeSteerAndToggleGears()
    {
        Type inputSystem = Type.GetType("UnityEngine.InputSystem.InputSystem, Unity.InputSystem");
        Type inputDevice = Type.GetType("UnityEngine.InputSystem.InputDevice, Unity.InputSystem");
        Type keyType = Type.GetType("UnityEngine.InputSystem.Key, Unity.InputSystem");
        Type keyboardState = Type.GetType("UnityEngine.InputSystem.LowLevel.KeyboardState, Unity.InputSystem");
        object keyboard = inputSystem.GetMethod("AddDevice", new[] { typeof(string), typeof(string), typeof(string) })
            .Invoke(null, new object[] { "Keyboard", null, null });
        MethodInfo queueState = null;
        foreach (MethodInfo method in inputSystem.GetMethods(BindingFlags.Public | BindingFlags.Static))
            if (method.Name == "QueueStateEvent" && method.IsGenericMethodDefinition)
                queueState = method.MakeGenericMethod(keyboardState);

        Component movement = riderObject.AddComponent(Type.GetType("PlayerMovement, Assembly-CSharp"));
        MethodInfo handleMovement = movement.GetType().GetMethod("HandleMovement", BindingFlags.Instance | BindingFlags.NonPublic);
        FieldInfo vehicleSpeedField = movement.GetType().GetField("vehicleSpeed", BindingFlags.Instance | BindingFlags.NonPublic);
        MethodInfo configureVehicle = vehicleType.GetMethod("ConfigureFromAsset");
        Assert.That((bool)configureVehicle.Invoke(vehicle, new object[]
        {
            "big_droid", "HT-77", new Vector3Int(5, 5, 5), 32, Color.gray, 1.5f, 1.5f
        }), Is.True);
        Physics.IgnoreCollision(rider, vehicleObject.GetComponentInChildren<BoxCollider>(), true);
        SetNetworkValue(vehicle, "poweredOn", true);
        yield return null;

        try
        {
            void Press(params string[] names)
            {
                Array keys = Array.CreateInstance(keyType, names.Length);
                for (int i = 0; i < names.Length; i++) keys.SetValue(Enum.Parse(keyType, names[i]), i);
                object state = Activator.CreateInstance(keyboardState, new object[] { keys });
                queueState.Invoke(null, new[] { keyboard, state, (object)(-1d) });
                inputSystem.GetMethod("Update", Type.EmptyTypes).Invoke(null, null);
            }

            void Drive(params string[] names)
            {
                for (int i = 0; i < 10; i++)
                {
                    if (i == 0) Press(names);
                    else inputSystem.GetMethod("Update", Type.EmptyTypes).Invoke(null, null);
                    handleMovement.Invoke(movement, new[] { vehicle });
                }
            }

            Vector3 stationaryStart = riderObject.transform.position;
            Press("A");
            float initialYaw = riderObject.transform.eulerAngles.y;
            for (int i = 0; i < 10; i++)
            {
                if (i > 0) inputSystem.GetMethod("Update", Type.EmptyTypes).Invoke(null, null);
                handleMovement.Invoke(movement, new[] { vehicle });
            }
            float stationaryTurn = Mathf.DeltaAngle(initialYaw, riderObject.transform.eulerAngles.y);
            Assert.That(stationaryTurn, Is.LessThan(0f), "HT-77 should steer left while stationary.");
            Assert.That(stationaryTurn, Is.GreaterThan(-10f), "HT-77 should turn slowly while stationary.");
            Assert.That(riderObject.transform.position, Is.EqualTo(stationaryStart),
                "Stationary steering must not translate HT-77.");

            Drive("W");
            float forwardSpeed = (float)vehicleSpeedField.GetValue(movement);
            Assert.That(forwardSpeed, Is.GreaterThan(0f), "W should accelerate in forward gear.");
            Assert.That((bool)movement.GetType().GetProperty("IsReverseGear").GetValue(movement), Is.False);
            Assert.That((bool)movement.GetType().GetProperty("IsBraking").GetValue(movement), Is.False);
            Assert.That((bool)movement.GetType().GetProperty("IsReversing").GetValue(movement), Is.False);

            vehicleSpeedField.SetValue(movement, 5f);
            Press("S");
            handleMovement.Invoke(movement, new[] { vehicle });
            Assert.That((bool)movement.GetType().GetProperty("IsBraking").GetValue(movement), Is.True);
            Assert.That((bool)movement.GetType().GetProperty("IsReversing").GetValue(movement), Is.False,
                "Selecting reverse while still moving forward must not flash the reverse light.");
            Drive("S");
            Assert.That((bool)movement.GetType().GetProperty("IsReverseGear").GetValue(movement), Is.True,
                "S should select reverse without a separate gear toggle.");

            Drive("W", "A");
            float leftTurn = Mathf.DeltaAngle(0f, riderObject.transform.eulerAngles.y);
            Assert.That(leftTurn, Is.LessThan(0f));

            Drive("W", "D");
            Assert.That(Mathf.DeltaAngle(leftTurn, riderObject.transform.eulerAngles.y), Is.GreaterThan(0f),
                "D should steer right.");

            Drive("S");
            Vector3 reverseStart = riderObject.transform.position;
            for (int i = 0; i < 150; i++)
            {
                inputSystem.GetMethod("Update", Type.EmptyTypes).Invoke(null, null);
                handleMovement.Invoke(movement, new[] { vehicle });
            }
            Assert.That((float)vehicleSpeedField.GetValue(movement), Is.LessThan(0f),
                "Holding S should drive backward.");
            Assert.That((bool)movement.GetType().GetProperty("IsReversing").GetValue(movement), Is.True);
            Assert.That(Vector3.Dot(riderObject.transform.position - reverseStart, riderObject.transform.forward),
                Is.LessThan(0f), "Holding S should move the vehicle backward.");
            float maximumReverseSpeed = (float)movement.GetType()
                .GetField("moveSpeed", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(movement)
                * (float)movement.GetType()
                    .GetField("vehicleSpeedMultiplier", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(movement)
                * ((float)vehicleType.GetProperty("EngineSpeedMultiplier").GetValue(vehicle)) * 0.5f;
            Assert.That(Mathf.Abs((float)vehicleSpeedField.GetValue(movement)),
                Is.EqualTo(maximumReverseSpeed).Within(0.5f), "Reverse speed should cap at half forward speed.");

            float reverseYaw = riderObject.transform.eulerAngles.y;
            Drive("S", "A");
            Assert.That(Mathf.DeltaAngle(reverseYaw, riderObject.transform.eulerAngles.y), Is.GreaterThan(0f),
                "A should steer while reversing.");
            reverseYaw = riderObject.transform.eulerAngles.y;
            Drive("S", "D");
            Assert.That(Mathf.DeltaAngle(reverseYaw, riderObject.transform.eulerAngles.y), Is.LessThan(0f),
                "D should steer while reversing.");

            SetNetworkValue(vehicle, "poweredOn", false);
            Press("W", "A");
            handleMovement.Invoke(movement, new[] { vehicle });
            Assert.That((float)vehicleSpeedField.GetValue(movement), Is.EqualTo(0f),
                "A powered-off vehicle must not move.");
            Assert.That((bool)movement.GetType().GetProperty("IsBraking").GetValue(movement), Is.False);
            Assert.That((bool)movement.GetType().GetProperty("IsReversing").GetValue(movement), Is.False);

            riderObject.transform.rotation = Quaternion.identity;
            Vector3 onFootStart = riderObject.transform.position;
            Press("Q");
            handleMovement.Invoke(movement, new object[] { null });
            float onFootLeft = Mathf.DeltaAngle(0f, riderObject.transform.eulerAngles.y);
            Assert.That(onFootLeft, Is.LessThan(0f), "Q should rotate the player left on foot.");
            Assert.That(riderObject.transform.position, Is.EqualTo(onFootStart), "The player should rotate in place.");

            Press("E");
            handleMovement.Invoke(movement, new object[] { null });
            Assert.That(Mathf.DeltaAngle(onFootLeft, riderObject.transform.eulerAngles.y), Is.GreaterThan(0f),
                "E should rotate the player right on foot.");
            Assert.That(riderObject.transform.position, Is.EqualTo(onFootStart));
        }
        finally
        {
            inputSystem.GetMethod("RemoveDevice", new[] { inputDevice }).Invoke(null, new[] { keyboard });
        }
    }

    [UnityTest]
    public IEnumerator WideVehicleUsesItsConfiguredDimensions()
    {
        bool configured = (bool)vehicleType.GetMethod("ConfigureFromAsset").Invoke(vehicle,
            new object[] { "test", "Test", new Vector3Int(5, 1, 4), 0, Color.white, 3f, 2f });
        Assert.That(configured, Is.True);
        obstacle = GameObject.CreatePrimitive(PrimitiveType.Cube);
        obstacle.transform.position = origin + new Vector3(2f, 0.5f, 3f);
        obstacle.transform.localScale = new Vector3(0.5f, 3f, 0.1f);
        yield return null;

        Assert.That(ConstrainMovement(Vector3.forward * 3f).z, Is.InRange(0.8f, 0.96f));
    }

    [UnityTest]
    public IEnumerator VehicleUsesOneRectangularBodyAtConfiguredDimensions()
    {
        Vector3Int dimensions = new Vector3Int(5, 15, 5);
        bool configured = (bool)vehicleType.GetMethod("ConfigureFromAsset").Invoke(vehicle,
            new object[] { "test", "Test", dimensions, 0, Color.white, 3f, 2f });
        Assert.That(configured, Is.True);
        yield return null;

        Transform visuals = vehicleObject.transform.Find("Vehicle Geometry/Vehicle Visuals");
        Assert.That(visuals.childCount, Is.EqualTo(2));
        Transform body = visuals.Find("Vehicle Body");
        Assert.That(body, Is.Not.Null);
        Assert.That(body.localScale, Is.EqualTo((Vector3)dimensions));
        Assert.That(body.localPosition, Is.EqualTo(new Vector3(0f, dimensions.y * 0.5f, 0f)));
    }

    private Vector3 ConstrainMovement(Vector3 movement)
    {
        return (Vector3)vehicleType.GetMethod("ConstrainRiderMovement")
            .Invoke(vehicle, new object[] { rider, movement });
    }

    private void SetNetworkValue(Component target, string field, object value)
    {
        object variable = vehicleType.GetField(field, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(target);
        variable.GetType().GetProperty("Value").SetValue(variable, value);
    }
}
