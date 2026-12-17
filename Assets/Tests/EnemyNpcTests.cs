using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

public class EnemyNpcTests
{
    private GameObject player;
    private GameObject otherPlayer;
    private GameObject testCamera;
    private Component manager;

    [Test]
    public void NpcHamTracksPoolWoundsAndBattleFatigueFromDamage()
    {
        Type hamType = Type.GetType("NpcHam, Assembly-CSharp");
        object ham = Activator.CreateInstance(hamType);
        hamType.GetField("Health").SetValue(ham, 100f);
        hamType.GetField("Action").SetValue(ham, 100f);
        hamType.GetField("Mind").SetValue(ham, 100f);

        object damaged = hamType.GetMethod("Damaged").Invoke(ham, new object[] { 20f, 10f, 5f });

        Assert.That(hamType.GetField("Health").GetValue(damaged), Is.EqualTo(80f));
        Assert.That(hamType.GetField("Action").GetValue(damaged), Is.EqualTo(90f));
        Assert.That(hamType.GetField("Mind").GetValue(damaged), Is.EqualTo(95f));
        Assert.That(hamType.GetField("HealthWounds").GetValue(damaged), Is.EqualTo(2f));
        Assert.That(hamType.GetField("ActionWounds").GetValue(damaged), Is.EqualTo(1f));
        Assert.That(hamType.GetField("MindWounds").GetValue(damaged), Is.EqualTo(0.5f));
        Assert.That(hamType.GetField("BattleFatigue").GetValue(damaged), Is.EqualTo(17.5f));
        Assert.That(hamType.GetProperty("MaximumHealth").GetValue(damaged), Is.EqualTo(98f));
    }

    [UnityTearDown]
    public IEnumerator TearDown()
    {
        if (manager != null)
        {
            manager.GetType().GetMethod("Shutdown", new[] { typeof(bool) }).Invoke(manager, new object[] { false });
            UnityEngine.Object.Destroy(manager.gameObject);
        }
        if (player != null) UnityEngine.Object.Destroy(player);
        if (otherPlayer != null) UnityEngine.Object.Destroy(otherPlayer);
        if (testCamera != null) UnityEngine.Object.Destroy(testCamera);
        Scene scene = SceneManager.GetSceneByName("Coronet");
        if (scene.isLoaded) yield return SceneManager.UnloadSceneAsync(scene);
        yield return null;
    }

    [UnityTest]
    public IEnumerator EnemyAggroesOnlyWithinFiftyMetersAndClearsWhenPlayerDespawns()
    {
        yield return SceneManager.LoadSceneAsync("Coronet", LoadSceneMode.Additive);
        yield return null;
        Assert.That(SceneManager.SetActiveScene(SceneManager.GetSceneByName("Coronet")), Is.True);

        Type managerType = Type.GetType("Unity.Netcode.NetworkManager, Unity.Netcode.Runtime");
        Type networkObjectType = Type.GetType("Unity.Netcode.NetworkObject, Unity.Netcode.Runtime");
        Type enemyType = Type.GetType("EnemyNpc, Assembly-CSharp");
        manager = UnityEngine.Object.FindAnyObjectByType(managerType) as Component;
        object config = managerType.GetField("NetworkConfig").GetValue(manager);
        GameObject playerPrefab = (GameObject)config.GetType().GetField("PlayerPrefab").GetValue(config);
        Assert.That(playerPrefab, Is.Not.Null);
        config.GetType().GetField("PlayerPrefab").SetValue(config, null);
        Type transportType = Type.GetType(
            "Unity.Netcode.Transports.SinglePlayer.SinglePlayerTransport, Unity.Netcode.Runtime");
        config.GetType().GetField("NetworkTransport").SetValue(config, manager.gameObject.AddComponent(transportType));
        Assert.That((bool)managerType.GetMethod("StartHost").Invoke(manager, null), Is.True);
        yield return null;

        Component enemy = UnityEngine.Object.FindAnyObjectByType(enemyType) as Component;
        Assert.That(enemy, Is.Not.Null);
        Assert.That((bool)enemyType.GetProperty("IsSpawned").GetValue(enemy), Is.True);
        Assert.That(new Vector2(enemy.transform.position.x, enemy.transform.position.z).magnitude,
            Is.GreaterThan(200f), "The enemy should spawn far from the central starting area.");
        Type groundType = Type.GetType("UnevenGround, Assembly-CSharp");
        Component ground = UnityEngine.Object.FindAnyObjectByType(groundType) as Component;
        Assert.That(ground.GetComponent<Collider>().Raycast(
            new Ray(enemy.transform.position + Vector3.up * 100f, Vector3.down), out RaycastHit groundHit, 200f), Is.True);
        Assert.That(enemy.transform.position.y, Is.EqualTo(groundHit.point.y).Within(0.2f));
        Light light = enemy.transform.Find("Enemy Body").GetComponent<Light>();
        Material material = light.GetComponent<Renderer>().sharedMaterial;
        Assert.That(material.color.r, Is.GreaterThan(material.color.g));
        Assert.That(light.enabled, Is.False);
        Assert.That(material.IsKeywordEnabled("_EMISSION"), Is.False);
        player = UnityEngine.Object.Instantiate(playerPrefab);
        UnityEngine.Object.DestroyImmediate(player.GetComponent(Type.GetType("VehicleInteraction, Assembly-CSharp")));
        UnityEngine.Object.DestroyImmediate(player.GetComponent(Type.GetType("PlayerInventory, Assembly-CSharp")));
        ((Behaviour)player.GetComponent(Type.GetType("PlayerMovement, Assembly-CSharp"))).enabled = false;
        player.transform.position = enemy.transform.position + Vector3.right * 51f;
        Component playerNetwork = player.GetComponent(networkObjectType);
        networkObjectType.GetMethod("SpawnAsPlayerObject").Invoke(playerNetwork, new object[] { 0UL, true });
        yield return null;
        MethodInfo update = enemyType.GetMethod("Update", BindingFlags.Instance | BindingFlags.NonPublic);
        enemy.transform.position = new Vector3(0f, 100f, -80f);
        Physics.SyncTransforms();
        player.transform.position = enemy.transform.position + Vector3.right * 51f;
        update.Invoke(enemy, null);
        Assert.That(light.enabled, Is.False, "A player outside 50 meters should not trigger aggro.");

        enemy.transform.position = new Vector3(0f, 100f, -80f);
        Physics.SyncTransforms();
        player.transform.position = enemy.transform.position + Vector3.right * 50f;
        Assert.That((bool)networkObjectType.GetProperty("IsPlayerObject").GetValue(playerNetwork), Is.True);
        Assert.That(enemyType.GetMethod("FindNearestPlayer", BindingFlags.Instance | BindingFlags.NonPublic)
            .Invoke(enemy, null), Is.SameAs(playerNetwork),
            $"Enemy: {enemy.transform.position}, player: {player.transform.position}");
        update.Invoke(enemy, null);
        Assert.That(light.enabled, Is.True, "A player exactly 50 meters away should trigger aggro.");
        Assert.That(material.IsKeywordEnabled("_EMISSION"), Is.True);
        Assert.That(material.GetColor("_EmissionColor").r, Is.GreaterThan(1f));
        Vector3 start = enemy.transform.position;
        player.transform.position = start + Vector3.right * 40f;
        yield return new WaitForSeconds(0.5f);
        float distanceMoved = enemy.transform.position.x - start.x;
        Assert.That(distanceMoved, Is.GreaterThan(0.1f),
            "The enemy should follow a player within its aggro range.");
        Assert.That(distanceMoved, Is.LessThan(1.5f), "The enemy should follow slowly.");

        Vector3 positionBeforeLosingAggro = enemy.transform.position;
        player.transform.position = positionBeforeLosingAggro + Vector3.right * 50.1f;
        update.Invoke(enemy, null);
        Assert.That(light.enabled, Is.False, "Aggro should clear when the player leaves 50 meters.");
        Assert.That(material.IsKeywordEnabled("_EMISSION"), Is.False);
        Assert.That(enemy.transform.position.x, Is.EqualTo(positionBeforeLosingAggro.x).Within(0.001f),
            "The enemy should stop following outside its aggro range.");

        player.transform.position = enemy.transform.position + Vector3.right * 49f;
        update.Invoke(enemy, null);
        Assert.That(light.enabled, Is.True, "The enemy should reacquire a player who returns within range.");
        networkObjectType.GetMethod("Despawn").Invoke(playerNetwork, new object[] { false });
        yield return null;
        Assert.That(light.enabled, Is.False, "Aggro should clear when the target despawns.");
        Assert.That(material.IsKeywordEnabled("_EMISSION"), Is.False);
    }

    [UnityTest]
    public IEnumerator PlayersCanTargetAndDamageEnemyAndStarportNpcs()
    {
        yield return SceneManager.LoadSceneAsync("Coronet", LoadSceneMode.Additive);
        yield return null;
        Assert.That(SceneManager.SetActiveScene(SceneManager.GetSceneByName("Coronet")), Is.True);

        Type managerType = Type.GetType("Unity.Netcode.NetworkManager, Unity.Netcode.Runtime");
        Type networkType = Type.GetType("Unity.Netcode.NetworkObject, Unity.Netcode.Runtime");
        Type referenceType = Type.GetType("Unity.Netcode.NetworkObjectReference, Unity.Netcode.Runtime");
        Type enemyType = Type.GetType("EnemyNpc, Assembly-CSharp");
        Type npcType = Type.GetType("NpcCombatant, Assembly-CSharp");
        Type starportType = Type.GetType("StarportNpcManager, Assembly-CSharp");
        Type interactionType = Type.GetType("PlayerInteraction, Assembly-CSharp");
        Type combatType = Type.GetType("PlayerCombat, Assembly-CSharp");
        manager = UnityEngine.Object.FindAnyObjectByType(managerType) as Component;
        object config = managerType.GetField("NetworkConfig").GetValue(manager);
        GameObject prefab = (GameObject)config.GetType().GetField("PlayerPrefab").GetValue(config);
        config.GetType().GetField("PlayerPrefab").SetValue(config, null);
        Type transportType = Type.GetType(
            "Unity.Netcode.Transports.SinglePlayer.SinglePlayerTransport, Unity.Netcode.Runtime");
        config.GetType().GetField("NetworkTransport").SetValue(config, manager.gameObject.AddComponent(transportType));
        Assert.That((bool)managerType.GetMethod("StartHost").Invoke(manager, null), Is.True);
        yield return null;

        Component enemy = UnityEngine.Object.FindAnyObjectByType(enemyType) as Component;
        Component starport = UnityEngine.Object.FindAnyObjectByType(starportType) as Component;
        Component npc = (Component)starportType.GetMethod("GetNpc", BindingFlags.Instance | BindingFlags.NonPublic)
            .Invoke(starport, new object[] { 0 });
        Assert.That(npc, Is.Not.Null);
        ((Behaviour)starport.GetComponent(Type.GetType("StarportEnvironment, Assembly-CSharp"))).enabled = false;
        enemy.transform.position = new Vector3(10000f, 100f, 10005f);
        npc.transform.position = new Vector3(10010f, 100f, 10005f);

        player = UnityEngine.Object.Instantiate(prefab);
        otherPlayer = UnityEngine.Object.Instantiate(prefab);
        foreach (GameObject participant in new[] { player, otherPlayer })
        {
            UnityEngine.Object.DestroyImmediate(participant.GetComponent(Type.GetType("VehicleInteraction, Assembly-CSharp")));
            UnityEngine.Object.DestroyImmediate(participant.GetComponent(Type.GetType("PlayerInventory, Assembly-CSharp")));
            ((Behaviour)participant.GetComponent(Type.GetType("PlayerMovement, Assembly-CSharp"))).enabled = false;
            participant.transform.position = new Vector3(0f, 0f, -200f);
        }
        Component playerNetwork = player.GetComponent(networkType);
        networkType.GetMethod("SpawnAsPlayerObject").Invoke(playerNetwork, new object[] { 0UL, true });
        networkType.GetMethod("Spawn").Invoke(otherPlayer.GetComponent(networkType), new object[] { true });
        player.transform.position = new Vector3(10000f, 100f, 10000f);
        otherPlayer.transform.position = new Vector3(10001f, 100f, 10000f);
        Physics.SyncTransforms();
        yield return null;

        Component interaction = player.GetComponent(interactionType);
        testCamera = new GameObject("NPC Target Test Camera");
        Camera camera = testCamera.AddComponent<Camera>();
        camera.orthographic = true;
        camera.transform.position = new Vector3(10010f, 101f, 9995f);
        camera.transform.rotation = Quaternion.identity;
        interactionType.GetField("mainCamera", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(interaction, camera);
        Physics.SyncTransforms();
        MethodInfo select = interactionType.GetMethod("SelectWorldTarget", BindingFlags.Instance | BindingFlags.NonPublic);
        Vector3 screen = camera.WorldToScreenPoint(npc.transform.position + Vector3.up);
        select.Invoke(interaction, new object[] { new Vector2(screen.x, screen.y), Vector2.zero });
        Assert.That(interactionType.GetProperty("SelectedTarget").GetValue(interaction), Is.EqualTo(npc.transform));
        yield return null;
        Assert.That(npc.transform.Find("NPC nameplate").gameObject.activeSelf, Is.True);
        Type outlineType = Type.GetType("SelectionOutline, Assembly-CSharp");
        Component outline = player.GetComponent(outlineType);
        GameObject selectionOrb = (GameObject)outlineType
            .GetField("selectionOrb", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(outline);
        Assert.That(selectionOrb.activeSelf, Is.True);
        Assert.That(selectionOrb.transform.position.x, Is.EqualTo(npc.transform.position.x).Within(0.1f));
        Component enemyCombatant = enemy.GetComponent(npcType);
        PropertyInfo showHam = npcType.GetProperty("ShouldShowHam", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.That(showHam.GetValue(npc), Is.False, "Other NPCs should not show HAM, even when selected.");
        Assert.That(showHam.GetValue(enemyCombatant), Is.False, "An unselected enemy should not show HAM.");

        MethodInfo useNpc = combatType.GetMethod("UseNpcActionServerRpc", BindingFlags.Instance | BindingFlags.NonPublic);
        object starportRef = Activator.CreateInstance(referenceType, new[] { starport.GetComponent(networkType) });
        object enemyRef = Activator.CreateInstance(referenceType, new[] { enemy.GetComponent(networkType) });
        Component firstCombat = player.GetComponent(combatType);
        Component secondCombat = otherPlayer.GetComponent(combatType);
        player.transform.position = npc.transform.position + Vector3.back * 11f;
        Physics.SyncTransforms();
        useNpc.Invoke(firstCombat, new[] { (object)0, starportRef, 0 });
        useNpc.Invoke(firstCombat, new[] { (object)0, starportRef, 99 });
        object npcHam = npcType.GetProperty("Ham").GetValue(npc);
        Assert.That(npcHam.GetType().GetField("Health").GetValue(npcHam), Is.EqualTo(100f));
        player.transform.position = npc.transform.position + Vector3.back * 5f;
        otherPlayer.transform.position = player.transform.position + Vector3.right;
        Physics.SyncTransforms();
        useNpc.Invoke(firstCombat, new[] { (object)0, starportRef, 0 });
        useNpc.Invoke(secondCombat, new[] { (object)0, starportRef, 0 });
        yield return null;
        npcHam = npcType.GetProperty("Ham").GetValue(npc);
        Assert.That(npcHam.GetType().GetField("Health").GetValue(npcHam), Is.EqualTo(76f));
        object untouchedHam = starportType.GetMethod("GetHam").Invoke(starport, new object[] { 1 });
        Assert.That(untouchedHam.GetType().GetField("Health").GetValue(untouchedHam), Is.EqualTo(100f));

        object cooldown = combatType.GetField("nextActionTime", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(firstCombat);
        cooldown.GetType().GetProperty("Value").SetValue(cooldown, 0d);
        player.transform.position = enemy.transform.position + Vector3.back * 5f;
        camera.transform.position = enemy.transform.position + Vector3.up + Vector3.back * 10f;
        Physics.SyncTransforms();
        screen = camera.WorldToScreenPoint(enemy.transform.position + Vector3.up);
        select.Invoke(interaction, new object[] { new Vector2(screen.x, screen.y), Vector2.zero });
        Assert.That(interactionType.GetProperty("SelectedTarget").GetValue(interaction), Is.EqualTo(enemy.transform));
        yield return null;
        Assert.That(selectionOrb.activeSelf, Is.True);
        Assert.That(selectionOrb.transform.position.x, Is.EqualTo(enemy.transform.position.x).Within(0.1f));
        Assert.That(showHam.GetValue(enemyCombatant), Is.True, "A selected enemy should show HAM.");
        outlineType.GetMethod("SetTarget").Invoke(player.GetComponent(outlineType), new object[] { null });
        Assert.That(showHam.GetValue(enemyCombatant), Is.False, "HAM should hide as soon as the enemy is deselected.");
        yield return null;
        Assert.That(selectionOrb.activeSelf, Is.False);
        screen = camera.WorldToScreenPoint(enemy.transform.position + Vector3.up);
        select.Invoke(interaction, new object[] { new Vector2(screen.x, screen.y), Vector2.zero });
        Assert.That(interactionType.GetProperty("SelectedTarget").GetValue(interaction), Is.EqualTo(enemy.transform));
        useNpc.Invoke(firstCombat, new[] { (object)2, enemyRef, -1 });
        yield return null;
        object enemyHam = enemyType.GetProperty("Ham").GetValue(enemy);
        Assert.That(enemyHam.GetType().GetField("Action").GetValue(enemyHam), Is.EqualTo(76f));

        enemyType.GetMethod("ApplyDamage", BindingFlags.Instance | BindingFlags.NonPublic)
            .Invoke(enemy, new object[] { 0f, 100f, 0f });
        yield return null;
        yield return null;
        Assert.That(enemy.transform.Find("Enemy Body").gameObject.activeSelf, Is.False);
        Assert.That(selectionOrb.activeSelf, Is.False);
        Assert.That(showHam.GetValue(enemyCombatant), Is.False, "A defeated enemy should not show HAM.");
        Assert.That(enemy.GetComponent<CharacterController>().enabled, Is.False);
        enemyType.GetField("respawnAt", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(enemy, 0f);
        yield return null;
        yield return null;
        Assert.That(enemy.transform.Find("Enemy Body").gameObject.activeSelf, Is.True);
        Assert.That(enemy.GetComponent<CharacterController>().enabled, Is.True);
        enemyHam = enemyType.GetProperty("Ham").GetValue(enemy);
        Assert.That(enemyHam.GetType().GetField("Action").GetValue(enemyHam), Is.EqualTo(100f));

        starportType.GetMethod("ApplyDamage", BindingFlags.Instance | BindingFlags.NonPublic)
            .Invoke(starport, new object[] { 0, 0f, 100f, 0f });
        yield return null;
        Assert.That(npc.transform.Find("Body").gameObject.activeSelf, Is.False);
        Assert.That(npc.GetComponent<Collider>().enabled, Is.False);
        ((float[])starportType.GetField("respawnAt", BindingFlags.Instance | BindingFlags.NonPublic)
            .GetValue(starport))[0] = 0f;
        yield return null;
        yield return null;
        Assert.That(npc.transform.Find("Body").gameObject.activeSelf, Is.True);
        Assert.That(npc.GetComponent<Collider>().enabled, Is.True);
        npcHam = npcType.GetProperty("Ham").GetValue(npc);
        Assert.That(npcHam.GetType().GetField("Action").GetValue(npcHam), Is.EqualTo(100f));
    }
}
