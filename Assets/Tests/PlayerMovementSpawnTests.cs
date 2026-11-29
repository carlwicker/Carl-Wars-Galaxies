using System;
using System.Collections;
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
    }
}
