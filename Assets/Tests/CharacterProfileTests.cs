using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

public class CharacterProfileTests
{
    [Test]
    public void CharacterProfilePersistsIdentitySkillsAndHam()
    {
        Type store = Type.GetType("HostInventoryStore, Assembly-CSharp");
        Type dataType = Type.GetType("HostInventoryStore+SaveData, Assembly-CSharp");
        Assert.That(store, Is.Not.Null);
        Assert.That(dataType, Is.Not.Null);
        object data = JsonUtility.FromJson("{\"players\":[]}", dataType);
        MethodInfo getPlayer = store.GetMethod("GetOrCreatePlayer", BindingFlags.Static | BindingFlags.NonPublic);
        object player = getPlayer.Invoke(null, new[] { data, "profile-test" });
        Type playerType = player.GetType();
        playerType.GetField("characterName").SetValue(player, "Leia");
        playerType.GetField("characterRace").SetValue(player, "Human");
        playerType.GetField("skillPoints").SetValue(player, 240);
        playerType.GetField("skillBoxes").SetValue(player, new List<string> { "Novice Scout" });
        playerType.GetField("health").SetValue(player, 82f);
        playerType.GetField("action").SetValue(player, 64f);
        playerType.GetField("mind").SetValue(player, 91f);
        playerType.GetField("healthWounds").SetValue(player, 4f);
        playerType.GetField("actionWounds").SetValue(player, 2f);
        playerType.GetField("mindWounds").SetValue(player, 1f);
        playerType.GetField("battleFatigue").SetValue(player, 15f);

        object roundTrip = JsonUtility.FromJson(JsonUtility.ToJson(data), dataType);
        object saved = getPlayer.Invoke(null, new[] { roundTrip, "profile-test" });
        Assert.That(playerType.GetField("characterName").GetValue(saved), Is.EqualTo("Leia"));
        Assert.That(playerType.GetField("characterRace").GetValue(saved), Is.EqualTo("Human"));
        Assert.That(playerType.GetField("skillPoints").GetValue(saved), Is.EqualTo(240));
        Assert.That(playerType.GetField("skillBoxes").GetValue(saved), Is.EqualTo(new[] { "Novice Scout" }));
        Assert.That(playerType.GetField("health").GetValue(saved), Is.EqualTo(82f));
        Assert.That(playerType.GetField("action").GetValue(saved), Is.EqualTo(64f));
        Assert.That(playerType.GetField("mind").GetValue(saved), Is.EqualTo(91f));
        Assert.That(playerType.GetField("healthWounds").GetValue(saved), Is.EqualTo(4f));
        Assert.That(playerType.GetField("actionWounds").GetValue(saved), Is.EqualTo(2f));
        Assert.That(playerType.GetField("mindWounds").GetValue(saved), Is.EqualTo(1f));
        Assert.That(playerType.GetField("battleFatigue").GetValue(saved), Is.EqualTo(15f));
    }

    [Test]
    public void WaypointCubesPersistWithPlayerSaveData()
    {
        Type store = Type.GetType("HostInventoryStore, Assembly-CSharp");
        Type dataType = Type.GetType("HostInventoryStore+SaveData, Assembly-CSharp");
        Type waypointType = Type.GetType("HostInventoryStore+SavedWaypoint, Assembly-CSharp");
        Assert.That(store, Is.Not.Null);
        Assert.That(dataType, Is.Not.Null);
        Assert.That(waypointType, Is.Not.Null);

        object data = JsonUtility.FromJson("{\"players\":[]}", dataType);
        MethodInfo getPlayer = store.GetMethod("GetOrCreatePlayer", BindingFlags.Static | BindingFlags.NonPublic);
        object player = getPlayer.Invoke(null, new[] { data, "waypoint-test" });
        Type waypointListType = typeof(List<>).MakeGenericType(waypointType);
        IList waypoints = (IList)Activator.CreateInstance(waypointListType);
        object waypoint = Activator.CreateInstance(waypointType);
        waypointType.GetField("name").SetValue(waypoint, "Crafting Terminal");
        waypointType.GetField("scene").SetValue(waypoint, "Coronet");
        waypointType.GetField("x").SetValue(waypoint, 12.5f);
        waypointType.GetField("y").SetValue(waypoint, 3f);
        waypointType.GetField("z").SetValue(waypoint, -8.25f);
        waypointType.GetField("radius").SetValue(waypoint, 4.5f);
        waypoints.Add(waypoint);
        player.GetType().GetField("waypoints").SetValue(player, waypoints);

        object roundTrip = JsonUtility.FromJson(JsonUtility.ToJson(data), dataType);
        object savedPlayer = getPlayer.Invoke(null, new[] { roundTrip, "waypoint-test" });
        IList savedWaypoints = (IList)savedPlayer.GetType().GetField("waypoints").GetValue(savedPlayer);
        Assert.That(savedWaypoints.Count, Is.EqualTo(1));
        object savedWaypoint = savedWaypoints[0];
        Assert.That(waypointType.GetField("name").GetValue(savedWaypoint), Is.EqualTo("Crafting Terminal"));
        Assert.That(waypointType.GetField("scene").GetValue(savedWaypoint), Is.EqualTo("Coronet"));
        Assert.That(waypointType.GetField("x").GetValue(savedWaypoint), Is.EqualTo(12.5f));
        Assert.That(waypointType.GetField("y").GetValue(savedWaypoint), Is.EqualTo(3f));
        Assert.That(waypointType.GetField("z").GetValue(savedWaypoint), Is.EqualTo(-8.25f));
        Assert.That(waypointType.GetField("radius").GetValue(savedWaypoint), Is.EqualTo(4.5f));

        MethodInfo clone = store.GetMethod("CloneWaypoints", BindingFlags.Static | BindingFlags.NonPublic);
        IList cloned = (IList)clone.Invoke(null, new object[] { savedWaypoints });
        Assert.That(waypointType.GetField("radius").GetValue(cloned[0]), Is.EqualTo(4.5f));
        Assert.That(waypointType.GetField("scene").GetValue(cloned[0]), Is.EqualTo("Coronet"));
    }

    [Test]
    public void WaypointFootprintEnclosesTargetWithOneMeterClearance()
    {
        Type chat = Type.GetType("PlayerChat, Assembly-CSharp");
        MethodInfo footprint = chat.GetMethod("TryGetWaypointFootprint",
            BindingFlags.Static | BindingFlags.NonPublic);
        GameObject target = new GameObject("Target");
        GameObject part = GameObject.CreatePrimitive(PrimitiveType.Cube);
        try
        {
            part.transform.SetParent(target.transform);
            part.transform.position = new Vector3(12f, 4f, -8f);
            part.transform.localScale = new Vector3(6f, 2f, 8f);
            object[] args = { target.transform, null, null };
            Assert.That(footprint.Invoke(null, args), Is.EqualTo(true));
            Assert.That((Vector3)args[1], Is.EqualTo(new Vector3(12f, 3f, -8f)));
            Assert.That((float)args[2], Is.EqualTo(6f).Within(0.001f));

            part.GetComponent<MeshRenderer>().enabled = false;
            Physics.SyncTransforms();
            args = new object[] { target.transform, null, null };
            Assert.That(footprint.Invoke(null, args), Is.EqualTo(true));
            Assert.That((float)args[2], Is.EqualTo(6f).Within(0.001f));
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(target);
        }
    }

    [Test]
    public void LegacyWaypointWithoutRadiusRemainsValid()
    {
        Type store = Type.GetType("HostInventoryStore, Assembly-CSharp");
        Type waypointType = Type.GetType("HostInventoryStore+SavedWaypoint, Assembly-CSharp");
        object waypoint = JsonUtility.FromJson("{\"name\":\"Old\",\"x\":1}", waypointType);
        MethodInfo validate = store.GetMethod("ValidateWaypoint", BindingFlags.Static | BindingFlags.NonPublic);
        Assert.DoesNotThrow(() => validate.Invoke(null, new[] { waypoint }));
        Assert.That(waypointType.GetField("scene").GetValue(waypoint), Is.Null.Or.Empty);
        waypointType.GetField("radius").SetValue(waypoint, float.NaN);
        Assert.That(() => validate.Invoke(null, new[] { waypoint }),
            Throws.TypeOf<TargetInvocationException>().With.InnerException.TypeOf<System.IO.InvalidDataException>());
    }

    [TestCase(1, 1, -1)]
    [TestCase(2, 0, 1)]
    [TestCase(0, 2, 0)]
    [TestCase(-1, 0, -1)]
    public void DeletingWaypointKeepsOtherSelection(int selected, int removed, int expected)
    {
        Type inventory = Type.GetType("PlayerInventory, Assembly-CSharp");
        MethodInfo selection = inventory.GetMethod("WaypointSelectionAfterRemoval",
            BindingFlags.Static | BindingFlags.NonPublic);
        Assert.That(selection.Invoke(null, new object[] { selected, removed }), Is.EqualTo(expected));
    }

    [Test]
    public void InventoryBackgroundIsOpaqueBlackWithFadingBlueEdges()
    {
        Type interaction = Type.GetType("PlayerInteraction, Assembly-CSharp");
        MethodInfo create = interaction.GetMethod("CreatePlayerInventoryBackground",
            BindingFlags.Static | BindingFlags.NonPublic);
        Texture2D texture = (Texture2D)create.Invoke(null, null);
        try
        {
            Color center = texture.GetPixel(16, 16);
            Color edge = texture.GetPixel(0, 16);
            Color glow = texture.GetPixel(3, 16);
            Assert.That(center.r, Is.Zero);
            Assert.That(center.g, Is.Zero);
            Assert.That(center.b, Is.Zero);
            Assert.That(center.a, Is.EqualTo(1f));
            Assert.That(edge.a, Is.EqualTo(1f));
            Assert.That(edge.b, Is.GreaterThan(edge.g));
            Assert.That(glow.b, Is.GreaterThan(0f).And.LessThan(edge.b));
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(texture);
        }
    }

    [Test]
    public void WaypointsOnlyAppearInLoadedScenesOrWithUnknownLegacyScene()
    {
        Type inventoryType = Type.GetType("PlayerInventory, Assembly-CSharp");
        Type waypointType = Type.GetType("WaypointData, Assembly-CSharp");
        GameObject owner = new GameObject("Waypoint Scene Test");
        try
        {
            Component inventory = owner.AddComponent(inventoryType);
            MethodInfo isLoaded = inventoryType.GetMethod("IsWaypointSceneLoaded");
            string currentScene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
            object current = Activator.CreateInstance(waypointType, "Here", currentScene, Vector3.zero, 1f);
            object elsewhere = Activator.CreateInstance(waypointType, "There", "Unloaded Waypoint Test Scene",
                Vector3.zero, 1f);
            object legacy = Activator.CreateInstance(waypointType, "Old", null, Vector3.zero, 1f);
            Assert.That(isLoaded.Invoke(inventory, new[] { current }), Is.EqualTo(true));
            Assert.That(isLoaded.Invoke(inventory, new[] { elsewhere }), Is.EqualTo(false));
            Assert.That(isLoaded.Invoke(inventory, new[] { legacy }), Is.EqualTo(true));
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(owner);
        }
    }

    [Test]
    public void WaypointParticlesRiseFromGroundAroundTheFootprint()
    {
        Type inventoryType = Type.GetType("PlayerInventory, Assembly-CSharp");
        GameObject owner = new GameObject("Waypoint Test");
        GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
        Material material = null;
        try
        {
            Vector3 center = new Vector3(12000f, 4f, 12000f);
            ground.transform.position = new Vector3(center.x, 1.5f, center.z);
            ground.transform.localScale = new Vector3(20f, 1f, 20f);
            Physics.SyncTransforms();
            Vector3[] origins = new Vector3[32];
            MethodInfo setOrigins = inventoryType.GetMethod("SetWaypointParticleOrigins",
                BindingFlags.Static | BindingFlags.NonPublic);
            setOrigins.Invoke(null, new object[] { center, 3f, origins });
            foreach (Vector3 origin in origins)
            {
                Assert.That(origin.y, Is.EqualTo(2.08f).Within(0.01f));
                Assert.That(Vector2.Distance(new Vector2(origin.x, origin.z),
                    new Vector2(center.x, center.z)), Is.EqualTo(3f).Within(0.01f));
            }

            Shader shader = Resources.Load<Shader>("WaypointEffect");
            Assert.That(shader, Is.Not.Null);
            material = new Material(shader);
            Component inventory = owner.AddComponent(inventoryType);
            MethodInfo create = inventoryType.GetMethod("CreateWaypointParticles",
                BindingFlags.Static | BindingFlags.NonPublic);
            ParticleSystem particles = (ParticleSystem)create.Invoke(null, new object[] { owner.transform, material });
            inventoryType.GetField("waypointParticles", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(inventory, particles);
            Vector3[] actualOrigins = (Vector3[])inventoryType.GetField("waypointParticleOrigins",
                BindingFlags.Instance | BindingFlags.NonPublic).GetValue(inventory);
            Array.Copy(origins, actualOrigins, origins.Length);
            particles.Play();
            inventoryType.GetMethod("EmitWaypointParticles", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(inventory, new object[] { origins.Length });
            ParticleSystem.Particle[] emitted = new ParticleSystem.Particle[32];
            Assert.That(particles.GetParticles(emitted), Is.EqualTo(32));
            Assert.That(emitted[0].position.y, Is.EqualTo(2.08f).Within(0.01f));
            Assert.That(emitted[0].velocity.y, Is.GreaterThan(0f));
            particles.Simulate(0.5f, true, false, false);
            Assert.That(particles.GetParticles(emitted), Is.EqualTo(32));
            Assert.That(emitted[0].position.y, Is.GreaterThan(2.08f));
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(owner);
            UnityEngine.Object.DestroyImmediate(ground);
            if (material != null) UnityEngine.Object.DestroyImmediate(material);
        }
    }
}
