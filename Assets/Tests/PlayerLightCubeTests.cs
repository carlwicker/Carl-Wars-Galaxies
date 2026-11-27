using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

public class PlayerLightCubeTests
{
    private GameObject player;
    private Component manager;

    [UnityTearDown]
    public IEnumerator TearDown()
    {
        if (manager != null)
            manager.GetType().GetMethod("Shutdown", new[] { typeof(bool) }).Invoke(manager, new object[] { false });
        if (player != null) Object.Destroy(player);
        Scene scene = SceneManager.GetSceneByName("SampleScene");
        if (scene.isLoaded) yield return SceneManager.UnloadSceneAsync(scene);
        yield return null;
    }

    [UnityTest]
    public IEnumerator LightTogglesAndBrightnessIsBoundedAndRetained()
    {
        yield return SceneManager.LoadSceneAsync("SampleScene", LoadSceneMode.Additive);
        yield return null;
        Assert.That(SceneManager.SetActiveScene(SceneManager.GetSceneByName("SampleScene")), Is.True);

        Type managerType = Type.GetType("Unity.Netcode.NetworkManager, Unity.Netcode.Runtime");
        Type networkObjectType = Type.GetType("Unity.Netcode.NetworkObject, Unity.Netcode.Runtime");
        Type lightType = Type.GetType("PlayerLightCube, Assembly-CSharp");
        Assert.That(lightType, Is.Not.Null);
        manager = Object.FindAnyObjectByType(managerType) as Component;
        Assert.That(manager, Is.Not.Null);
        object config = managerType.GetField("NetworkConfig").GetValue(manager);
        GameObject prefab = (GameObject)config.GetType().GetField("PlayerPrefab").GetValue(config);
        Assert.That(prefab.GetComponent(lightType), Is.Not.Null);
        config.GetType().GetField("PlayerPrefab").SetValue(config, null);
        Type transportType = Type.GetType(
            "Unity.Netcode.Transports.SinglePlayer.SinglePlayerTransport, Unity.Netcode.Runtime");
        config.GetType().GetField("NetworkTransport").SetValue(config, manager.gameObject.AddComponent(transportType));
        Assert.That((bool)managerType.GetMethod("StartHost").Invoke(manager, null), Is.True);
        yield return null;

        player = Object.Instantiate(prefab);
        Object.DestroyImmediate(player.GetComponent(Type.GetType("VehicleInteraction, Assembly-CSharp")));
        Object.DestroyImmediate(player.GetComponent(Type.GetType("PlayerInventory, Assembly-CSharp")));
        ((Behaviour)player.GetComponent(Type.GetType("PlayerMovement, Assembly-CSharp"))).enabled = false;
        Component light = player.GetComponent(lightType);
        networkObjectType.GetMethod("SpawnAsPlayerObject")
            .Invoke(player.GetComponent(networkObjectType), new object[] { 0UL, true });
        yield return null;

        Transform cube = player.transform.Find("Player Light Cube");
        Assert.That(cube, Is.Not.Null);
        Assert.That(cube.gameObject.activeSelf, Is.False);
        Assert.That(cube.GetComponent<Collider>(), Is.Null);
        MethodInfo toggle = lightType.GetMethod("ToggleLightServerRpc", BindingFlags.Instance | BindingFlags.NonPublic);
        MethodInfo adjust = lightType.GetMethod("AdjustBrightnessServerRpc", BindingFlags.Instance | BindingFlags.NonPublic);
        toggle.Invoke(light, null);
        yield return null;
        Assert.That(cube.gameObject.activeSelf, Is.True);
        Light pointLight = cube.GetComponent<Light>();
        float initial = pointLight.intensity;
        adjust.Invoke(light, new object[] { 1 });
        yield return null;
        Assert.That(pointLight.intensity, Is.GreaterThan(initial));
        for (int i = 0; i < 20; i++) adjust.Invoke(light, new object[] { -1 });
        yield return null;
        float minimum = pointLight.intensity;
        Assert.That(minimum, Is.GreaterThan(0f));
        adjust.Invoke(light, new object[] { -1 });
        adjust.Invoke(light, new object[] { 100 });
        yield return null;
        Assert.That(pointLight.intensity, Is.EqualTo(minimum));
        for (int i = 0; i < 20; i++) adjust.Invoke(light, new object[] { 1 });
        yield return null;
        float maximum = pointLight.intensity;
        adjust.Invoke(light, new object[] { 1 });
        yield return null;
        Assert.That(pointLight.intensity, Is.EqualTo(maximum));
        toggle.Invoke(light, null);
        adjust.Invoke(light, new object[] { -1 });
        yield return null;
        Assert.That(cube.gameObject.activeSelf, Is.False);
        toggle.Invoke(light, null);
        yield return null;
        Assert.That(cube.gameObject.activeSelf, Is.True);
        Assert.That(pointLight.intensity, Is.EqualTo(maximum));
    }
}
