using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

public class ShuttleSystemTests
{
    private Type savedItemType;
    private MethodInfo redeemTicket;
    private Type shuttleType;
    private Type networkObjectType;
    private GameObject shuttleObject;
    private GameObject ground;
    private readonly Vector3 dustTestOrigin = new Vector3(12000f, 0f, 12000f);

    [SetUp]
    public void SetUp()
    {
        savedItemType = Type.GetType("HostInventoryStore+SavedItem, Assembly-CSharp");
        Type inventoryType = Type.GetType("PlayerInventory, Assembly-CSharp");
        shuttleType = Type.GetType("ScheduledShuttle, Assembly-CSharp");
        networkObjectType = Type.GetType("Unity.Netcode.NetworkObject, Unity.Netcode.Runtime");
        Assert.That(savedItemType, Is.Not.Null);
        Assert.That(inventoryType, Is.Not.Null);
        Assert.That(shuttleType, Is.Not.Null);
        Assert.That(networkObjectType, Is.Not.Null);
        redeemTicket = inventoryType.GetMethod("TryRedeemShuttleTicket",
            BindingFlags.NonPublic | BindingFlags.Static);
        Assert.That(redeemTicket, Is.Not.Null);
    }

    [UnityTest]
    public IEnumerator ShuttleUsesTheProceduralStarshipEngineAndThrusterEffects()
    {
        shuttleObject = new GameObject("Test Shuttle");
        shuttleObject.AddComponent(networkObjectType);
        Component shuttle = shuttleObject.AddComponent(shuttleType);

        FieldInfo exhaustField = shuttleType.GetField("thrusterExhaust",
            BindingFlags.NonPublic | BindingFlags.Instance);
        if (exhaustField.GetValue(shuttle) == null)
            shuttleType.GetMethod("Awake", BindingFlags.NonPublic | BindingFlags.Instance)
                .Invoke(shuttle, null);

        ParticleSystem[] exhaust = (ParticleSystem[])exhaustField.GetValue(shuttle);
        ParticleSystem[] flames = (ParticleSystem[])shuttleType.GetField("thrusterFlames",
            BindingFlags.NonPublic | BindingFlags.Instance).GetValue(shuttle);
        Light[] lights = (Light[])shuttleType.GetField("thrusterLights",
            BindingFlags.NonPublic | BindingFlags.Instance).GetValue(shuttle);
        AudioSource audio = (AudioSource)shuttleType.GetField("engineAudio",
            BindingFlags.NonPublic | BindingFlags.Instance).GetValue(shuttle);

        Assert.That(exhaust, Has.Length.EqualTo(4));
        Assert.That(flames, Has.Length.EqualTo(4));
        Assert.That(lights, Has.Length.EqualTo(4));
        foreach (ParticleSystem jet in exhaust)
        {
            Assert.That(jet.main.simulationSpace, Is.EqualTo(ParticleSystemSimulationSpace.World));
            Assert.That(jet.shape.shapeType, Is.EqualTo(ParticleSystemShapeType.Cone));
            Assert.That(Vector3.Dot(jet.transform.forward, Vector3.down), Is.GreaterThan(0.99f));
            Assert.That(jet.GetComponent<ParticleSystemRenderer>().sharedMaterial.shader.name,
                Is.EqualTo("Carl Wars Galaxies/Starship Thruster Glow"));
        }
        Assert.That(audio.clip.name, Is.EqualTo("Procedural Starship Engine"));
        Assert.That(audio.spatialBlend, Is.EqualTo(1f));
        Assert.That(audio.rolloffMode, Is.EqualTo(AudioRolloffMode.Linear));
        Assert.That(audio.maxDistance, Is.EqualTo(300f));
        yield return null;
    }

    [UnityTearDown]
    public IEnumerator TearDown()
    {
        if (shuttleObject != null) UnityEngine.Object.Destroy(shuttleObject);
        if (ground != null) UnityEngine.Object.Destroy(ground);
        yield return null;
    }

    [UnityTest]
    public IEnumerator ShuttleThrustersRaiseDustOnlyNearGroundWhenPowered()
    {
        Component shuttle = CreateDustTestShuttle(new Vector3(20f, 1f, 20f));
        yield return null;
        ParticleSystem dust = GetShuttleDust(shuttle);
        float[] remainders = (float[])shuttleType.GetField("thrusterDustRemainders",
            BindingFlags.NonPublic | BindingFlags.Instance).GetValue(shuttle);

        shuttleObject.transform.position = dustTestOrigin + Vector3.up * 20f;
        Physics.SyncTransforms();
        UpdateShuttleDust(shuttle, true, false);
        Assert.That(dust.particleCount, Is.Zero);

        shuttleObject.transform.position = dustTestOrigin + Vector3.up * 3f;
        Physics.SyncTransforms();
        for (int i = 0; i < remainders.Length; i++) remainders[i] = 1f;
        UpdateShuttleDust(shuttle, true, false);
        Assert.That(dust.particleCount, Is.GreaterThanOrEqualTo(4));
        ParticleSystem.Particle[] particles = new ParticleSystem.Particle[dust.particleCount];
        dust.GetParticles(particles);
        foreach (ParticleSystem.Particle particle in particles)
            Assert.That(particle.position.y, Is.EqualTo(0.12f).Within(0.01f));

        dust.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        UpdateShuttleDust(shuttle, false, false);
        Assert.That(dust.particleCount, Is.Zero);
    }

    [UnityTest]
    public IEnumerator ShuttleTouchdownWaitsForGroundContactAndPlaysOncePerLanding()
    {
        Component shuttle = CreateDustTestShuttle(new Vector3(1f, 1f, 1f));
        yield return null;
        ParticleSystem dust = GetShuttleDust(shuttle);
        FieldInfo audioField = shuttleType.GetField("touchdownAudio",
            BindingFlags.NonPublic | BindingFlags.Instance);

        Physics.SyncTransforms();
        UpdateShuttleDust(shuttle, false, false);
        Assert.That(audioField.GetValue(shuttle), Is.Null, "Spawning on the ground is not a landing.");
        shuttleObject.transform.position = dustTestOrigin + Vector3.up * 4f;
        Physics.SyncTransforms();
        UpdateShuttleDust(shuttle, false, false);
        Assert.That(dust.particleCount, Is.Zero, "A docked state above ground must not trigger touchdown.");
        Assert.That(audioField.GetValue(shuttle), Is.Null);

        shuttleObject.transform.position = dustTestOrigin;
        Physics.SyncTransforms();
        UpdateShuttleDust(shuttle, false, false);
        Assert.That(dust.particleCount, Is.EqualTo(4 * 96));
        AudioSource audio = (AudioSource)audioField.GetValue(shuttle);
        Assert.That(audio, Is.Not.Null);
        Assert.That(audio.clip.name, Is.EqualTo("Procedural Starship Touchdown"));
        Assert.That(audio.spatialBlend, Is.EqualTo(1f));
        Assert.That(audio.maxDistance, Is.EqualTo(300f));
        Assert.That(audio.isPlaying, Is.True);
        audio.Stop();
        dust.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        UpdateShuttleDust(shuttle, false, false);
        Assert.That(dust.particleCount, Is.Zero);
        Assert.That(audio.isPlaying, Is.False);

        shuttleObject.transform.position = dustTestOrigin + Vector3.up * 4f;
        Physics.SyncTransforms();
        UpdateShuttleDust(shuttle, false, false);
        shuttleObject.transform.position = dustTestOrigin;
        Physics.SyncTransforms();
        UpdateShuttleDust(shuttle, false, false);
        Assert.That(dust.particleCount, Is.EqualTo(4 * 96));
        Assert.That(audio.isPlaying, Is.True);
    }

    [UnityTest]
    public IEnumerator ShuttleSchedulesEachThrusterSteamReleaseOncePerLanding()
    {
        Component shuttle = CreateDustTestShuttle(new Vector3(20f, 1f, 20f));
        yield return null;
        FieldInfo audioField = shuttleType.GetField("steamAudio", BindingFlags.NonPublic | BindingFlags.Instance);
        FieldInfo timesField = shuttleType.GetField("steamReleaseTimes", BindingFlags.NonPublic | BindingFlags.Instance);
        MethodInfo updateSteam = shuttleType.GetMethod("UpdateSteamAudio", BindingFlags.NonPublic | BindingFlags.Instance);
        Vector3[] positions = (Vector3[])shuttleType.GetField("thrusterDustPositions",
            BindingFlags.NonPublic | BindingFlags.Instance).GetValue(shuttle);

        shuttleObject.transform.position = dustTestOrigin + Vector3.up * 4f;
        Physics.SyncTransforms();
        UpdateShuttleDust(shuttle, true, false);
        Assert.That(audioField.GetValue(shuttle), Is.Null);
        shuttleObject.transform.position = dustTestOrigin;
        Physics.SyncTransforms();
        UpdateShuttleDust(shuttle, false, false);

        AudioSource[] vents = (AudioSource[])audioField.GetValue(shuttle);
        float[] times = (float[])timesField.GetValue(shuttle);
        Assert.That(vents, Has.Length.EqualTo(4));
        for (int i = 0; i < vents.Length; i++)
        {
            Assert.That(vents[i].transform.localPosition, Is.EqualTo(positions[i]));
            Assert.That(vents[i].clip.name, Is.EqualTo("Procedural Engine Steam Release"));
            Assert.That(vents[i].spatialBlend, Is.EqualTo(1f));
            Assert.That(vents[i].maxDistance, Is.EqualTo(300f));
            Assert.That(times[i] - Time.time, Is.InRange(2f, 5f));
            times[i] = 12f + i;
        }
        UpdateShuttleDust(shuttle, false, false);
        Assert.That(times[0], Is.EqualTo(12f));
        updateSteam.Invoke(shuttle, new object[] { 11.99f });
        Assert.That(vents[0].isPlaying, Is.False);
        updateSteam.Invoke(shuttle, new object[] { 12f });
        Assert.That(vents[0].isPlaying, Is.True);
        Assert.That(vents[1].isPlaying, Is.False);
        vents[0].Stop();
        updateSteam.Invoke(shuttle, new object[] { 20f });
        Assert.That(vents[0].isPlaying, Is.False);
        for (int i = 1; i < vents.Length; i++) Assert.That(vents[i].isPlaying, Is.True);

        shuttleObject.transform.position = dustTestOrigin + Vector3.up * 4f;
        Physics.SyncTransforms();
        UpdateShuttleDust(shuttle, true, false);
        shuttleObject.transform.position = dustTestOrigin;
        Physics.SyncTransforms();
        UpdateShuttleDust(shuttle, false, false);
        foreach (float time in times) Assert.That(time - Time.time, Is.InRange(2f, 5f));
        shuttleType.GetMethod("OnNetworkDespawn").Invoke(shuttle, null);
        Assert.That(audioField.GetValue(shuttle), Is.Null);
        Assert.That(timesField.GetValue(shuttle), Is.Null);
    }

    [Test]
    public void ReturnTicketGrantsTwoRidesAndCannotBeRedeemedAgain()
    {
        IList items = Items(Item("shuttle_return_ticket", "Return Shuttle Ticket", 2));

        Assert.That(Redeem(items), Is.True);
        Assert.That(GetCount(items[0]), Is.EqualTo(1));
        Assert.That(Redeem(items), Is.True);
        Assert.That(items, Is.Empty);
        Assert.That(Redeem(items), Is.False);
    }

    [Test]
    public void BoardingWithoutTicketLeavesInventoryUnchanged()
    {
        IList items = Items(Item("metal", "Metal", 3));

        Assert.That(Redeem(items), Is.False);
        Assert.That(items.Count, Is.EqualTo(1));
        Assert.That(GetCount(items[0]), Is.EqualTo(3));
    }

    [UnityTest]
    public IEnumerator SampleSceneContainsTwoNetworkedPortsAndOneScheduledShuttle()
    {
        yield return SceneManager.LoadSceneAsync("SampleScene", LoadSceneMode.Additive);
        yield return null;

        Type portType = Type.GetType("ShuttlePort, Assembly-CSharp");
        Type shuttleType = Type.GetType("ScheduledShuttle, Assembly-CSharp");
        Type networkObjectType = Type.GetType("Unity.Netcode.NetworkObject, Unity.Netcode.Runtime");
        Assert.That(portType, Is.Not.Null);
        Assert.That(shuttleType, Is.Not.Null);
        Assert.That(networkObjectType, Is.Not.Null);

        UnityEngine.Object[] ports = UnityEngine.Object.FindObjectsByType(
            portType, FindObjectsInactive.Exclude);
        UnityEngine.Object[] shuttles = UnityEngine.Object.FindObjectsByType(
            shuttleType, FindObjectsInactive.Exclude);
        Assert.That(ports.Length, Is.EqualTo(2));
        Assert.That(shuttles.Length, Is.EqualTo(1));

        var indices = new HashSet<int>();
        foreach (UnityEngine.Object port in ports)
        {
            Component component = (Component)port;
            indices.Add((int)portType.GetProperty("PortIndex").GetValue(port));
            Assert.That(component.GetComponent(networkObjectType), Is.Not.Null);
        }
        Assert.That(indices, Is.EquivalentTo(new[] { 0, 1 }));
        Assert.That(((Component)shuttles[0]).GetComponent(networkObjectType), Is.Not.Null);

        yield return SceneManager.UnloadSceneAsync("SampleScene");
    }

    [UnityTest]
    public IEnumerator ShuttleportStrobesAlwaysBlinkAndWarnForPlayerVehicles()
    {
        yield return SceneManager.LoadSceneAsync("SampleScene", LoadSceneMode.Additive);
        Scene scene = SceneManager.GetSceneAt(SceneManager.sceneCount - 1);
        yield return null;
        GameObject shipObject = null;
        try
        {
            Type portType = Type.GetType("ShuttlePort, Assembly-CSharp");
            MethodInfo update = portType.GetMethod("UpdateLandingStrobes",
                BindingFlags.NonPublic | BindingFlags.Instance);
            Assert.That(update, Is.Not.Null);
            Component[] ports = new Component[2];
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                Component port = root.GetComponent(portType);
                if (port != null)
                    ports[(int)portType.GetProperty("PortIndex").GetValue(port)] = port;
            }
            Assert.That(ports[0], Is.Not.Null);
            Assert.That(ports[1], Is.Not.Null);
            Type vehicleType = Type.GetType("Vehicle, Assembly-CSharp");
            shipObject = new GameObject("Shuttleport penalty test ship");
            Component ship = shipObject.AddComponent(vehicleType);
            ((Behaviour)ship).enabled = false;
            MethodInfo unauthorizedPad = portType.GetMethod("FindUnauthorizedPad",
                BindingFlags.NonPublic | BindingFlags.Instance);
            MethodInfo warningVehicle = portType.GetMethod("IsPlayerVehicleOverPad",
                BindingFlags.NonPublic | BindingFlags.Instance);
            FieldInfo starship = vehicleType.GetField("isStarship", BindingFlags.NonPublic | BindingFlags.Instance);
            object ready = vehicleType.GetField("ready", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(ship);
            shipObject.transform.position = ports[0].transform.TransformPoint(0f, 0f, 0f);
            Assert.That(unauthorizedPad.Invoke(ports[0], new object[] { ship }), Is.EqualTo(0));
            Assert.That(unauthorizedPad.Invoke(ports[1], new object[] { ship }), Is.EqualTo(-1));
            Assert.That(warningVehicle.Invoke(ports[0], new object[] { ship }), Is.False);
            starship.SetValue(ship, true);
            Assert.That(warningVehicle.Invoke(ports[0], new object[] { ship }), Is.False);
            ready.GetType().GetProperty("Value").SetValue(ready, true);
            Assert.That(warningVehicle.Invoke(ports[0], new object[] { ship }), Is.True);
            Assert.That(warningVehicle.Invoke(ports[1], new object[] { ship }), Is.False);
            shipObject.transform.position = ports[0].transform.TransformPoint(8.5f, 300f, 0f);
            Assert.That(unauthorizedPad.Invoke(ports[0], new object[] { ship }), Is.EqualTo(0));
            Assert.That(warningVehicle.Invoke(ports[0], new object[] { ship }), Is.True);
            shipObject.transform.position = ports[0].transform.TransformPoint(8.51f, 300f, 0f);
            Assert.That(unauthorizedPad.Invoke(ports[0], new object[] { ship }), Is.EqualTo(-1));
            Assert.That(warningVehicle.Invoke(ports[0], new object[] { ship }), Is.False);
            shipObject.transform.position = ports[0].transform.TransformPoint(0f, 0f, -8.5f);
            Assert.That(warningVehicle.Invoke(ports[0], new object[] { ship }), Is.True);
            shipObject.transform.position = ports[0].transform.TransformPoint(0f, 0f, -8.51f);
            Assert.That(warningVehicle.Invoke(ports[0], new object[] { ship }), Is.False);
            shipObject.transform.position = ports[0].transform.position;
            starship.SetValue(ship, false);
            Assert.That(warningVehicle.Invoke(ports[0], new object[] { ship }), Is.True);
            foreach (Component port in ports)
            {
                MeshFilter tile = port.GetComponentInChildren<MeshFilter>();
                Assert.That(tile.sharedMesh.bounds.size.x, Is.EqualTo(17f).Within(0.001f));
                Assert.That(tile.sharedMesh.bounds.size.z, Is.EqualTo(17f).Within(0.001f));
                for (int i = 1; i <= 4; i++)
                {
                    Transform cube = port.transform.Find($"Landing Strobe {i}");
                    Assert.That(cube, Is.Not.Null);
                    Assert.That(Mathf.Abs(cube.localPosition.x) + cube.localScale.x * 0.5f,
                        Is.EqualTo(8.5f).Within(0.001f));
                    Assert.That(Mathf.Abs(cube.localPosition.z) + cube.localScale.z * 0.5f,
                        Is.EqualTo(8.5f).Within(0.001f));
                    Assert.That(cube.GetComponent<Collider>(), Is.Null);
                    Assert.That(cube.GetComponent<Light>(), Is.Not.Null);
                }
            }

            update.Invoke(ports[0], new object[] { false, 0d });
            update.Invoke(ports[1], new object[] { false, 0d });
            AssertPadStrobes(ports[0], true);
            AssertPadStrobes(ports[1], true);
            update.Invoke(ports[0], new object[] { false, 0.3d });
            AssertPadStrobes(ports[0], false);
            update.Invoke(ports[0], new object[] { false, 0.4d });
            AssertPadStrobes(ports[0], true);
            update.Invoke(ports[0], new object[] { true, 0.4d });
            AssertPadStrobes(ports[0], true, Color.red);
            update.Invoke(ports[0], new object[] { true, 0.3d });
            AssertPadStrobes(ports[0], false, Color.red);
            update.Invoke(ports[0], new object[] { true, 0.4d });
            AssertPadStrobes(ports[0], true, Color.red);
            update.Invoke(ports[0], new object[] { false, 0.4d });
            AssertPadStrobes(ports[0], true);
        }
        finally
        {
            if (shipObject != null) UnityEngine.Object.Destroy(shipObject);
            SceneManager.UnloadSceneAsync(scene);
        }
    }

    private void AssertPadStrobes(Component port, bool lit)
    {
        AssertPadStrobes(port, lit, Color.white);
    }

    private void AssertPadStrobes(Component port, bool lit, Color color)
    {
        for (int i = 1; i <= 4; i++)
        {
            Transform cube = port.transform.Find($"Landing Strobe {i}");
            Assert.That(cube.GetComponent<Light>().enabled, Is.EqualTo(lit));
            Assert.That(cube.GetComponent<Light>().color, Is.EqualTo(color));
            Color emission = cube.GetComponent<Renderer>().sharedMaterial.GetColor("_EmissionColor");
            Assert.That(emission, Is.EqualTo(lit ? color * 8f : Color.black));
        }
    }

    private Component CreateDustTestShuttle(Vector3 groundSize)
    {
        ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
        ground.transform.position = dustTestOrigin + Vector3.down * 0.5f;
        ground.transform.localScale = groundSize;
        shuttleObject = new GameObject("Test Shuttle");
        shuttleObject.transform.position = dustTestOrigin;
        shuttleObject.AddComponent(networkObjectType);
        Component shuttle = shuttleObject.AddComponent(shuttleType);
        if (GetShuttleDust(shuttle) == null)
            shuttleType.GetMethod("Awake", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(shuttle, null);
        return shuttle;
    }

    private ParticleSystem GetShuttleDust(Component shuttle)
    {
        return (ParticleSystem)shuttleType.GetField("thrusterDust",
            BindingFlags.NonPublic | BindingFlags.Instance).GetValue(shuttle);
    }

    private void UpdateShuttleDust(Component shuttle, bool powered, bool descending)
    {
        shuttleType.GetMethod("UpdateThrusterDust", BindingFlags.NonPublic | BindingFlags.Instance)
            .Invoke(shuttle, new object[] { powered, descending });
    }

    private bool Redeem(IList items)
    {
        object[] arguments = { items, null };
        return (bool)redeemTicket.Invoke(null, arguments);
    }

    private object Item(string id, string name, int count)
    {
        object item = Activator.CreateInstance(savedItemType);
        savedItemType.GetField("itemId").SetValue(item, id);
        savedItemType.GetField("itemName").SetValue(item, name);
        savedItemType.GetField("count").SetValue(item, count);
        return item;
    }

    private IList Items(params object[] entries)
    {
        IList items = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(savedItemType));
        foreach (object entry in entries) items.Add(entry);
        return items;
    }

    private int GetCount(object item)
    {
        return (int)savedItemType.GetField("count").GetValue(item);
    }
}
