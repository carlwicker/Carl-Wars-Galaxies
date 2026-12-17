using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

public class CombatTests
{
    private GameObject player;
    private GameObject obstacle;
    private Component manager;

    [Test]
    public void RespawnButtonIsAboveUiLockAndBelowSessionStatus()
    {
        const BindingFlags flags = BindingFlags.Static | BindingFlags.NonPublic;
        Rect lockButton = (Rect)Type.GetType("UIDragManager, Assembly-CSharp")
            .GetProperty("LockButton", flags).GetValue(null);
        Rect respawn = (Rect)Type.GetType("PlayerHAM, Assembly-CSharp")
            .GetProperty("RespawnButton", flags).GetValue(null);
        Rect session = (Rect)Type.GetType("NetworkStartHelper, Assembly-CSharp")
            .GetProperty("SessionStatusDefaultRect", flags).GetValue(null);

        Assert.That(respawn.xMin, Is.EqualTo(lockButton.xMin));
        Assert.That(respawn.xMax, Is.EqualTo(lockButton.xMax));
        Assert.That(respawn.yMax, Is.LessThan(lockButton.yMin));
        Assert.That(session.yMax, Is.LessThan(respawn.yMin));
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
        if (obstacle != null) UnityEngine.Object.Destroy(obstacle);
        Scene scene = SceneManager.GetSceneByName("Coronet");
        if (scene.isLoaded) yield return SceneManager.UnloadSceneAsync(scene);
        yield return null;
    }

    [UnityTest]
    public IEnumerator QuickActionsHideInVehiclesAndShuttlesWithoutBlockingClicks()
    {
        Type networkObjectType = Type.GetType("Unity.Netcode.NetworkObject, Unity.Netcode.Runtime");
        Type vehicleType = Type.GetType("VehicleInteraction, Assembly-CSharp");
        Type combatType = Type.GetType("PlayerCombat, Assembly-CSharp");
        Type shuttleType = Type.GetType("ScheduledShuttle, Assembly-CSharp");
        player = new GameObject("Quick Actions Test Player");
        Component networkObject = player.AddComponent(networkObjectType);
        networkObjectType.GetField("AutoObjectParentSync").SetValue(networkObject, false);
        Component vehicle = player.AddComponent(vehicleType);
        Component combat = player.AddComponent(combatType);
        PropertyInfo visible = combatType.GetProperty("IsQuickActionsVisible", BindingFlags.Instance | BindingFlags.NonPublic);
        MethodInfo hitTest = combatType.GetMethod("IsPointerOverActionBar", BindingFlags.Instance | BindingFlags.NonPublic);
        Rect bar = (Rect)combatType.GetProperty("ActionBar", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
        object mounted = vehicleType.GetField("mountedVehicleId", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(vehicle);
        MethodInfo reset = mounted.GetType().GetMethod("Reset");

        Assert.That((bool)visible.GetValue(combat), Is.True);
        Assert.That((bool)hitTest.Invoke(combat, new object[] { bar.center }), Is.True);
        reset.Invoke(mounted, new object[] { 42UL });
        Assert.That((bool)visible.GetValue(combat), Is.False);
        Assert.That((bool)hitTest.Invoke(combat, new object[] { bar.center }), Is.False);
        reset.Invoke(mounted, new object[] { ulong.MaxValue });
        Assert.That((bool)visible.GetValue(combat), Is.True);
        Assert.That((bool)hitTest.Invoke(combat, new object[] { bar.center }), Is.True);

        obstacle = new GameObject("Quick Actions Test Shuttle");
        obstacle.AddComponent(shuttleType);
        player.transform.SetParent(obstacle.transform);
        Assert.That((bool)visible.GetValue(combat), Is.False);
        Assert.That((bool)hitTest.Invoke(combat, new object[] { bar.center }), Is.False);
        player.transform.SetParent(null);
        Assert.That((bool)visible.GetValue(combat), Is.True);
        Assert.That((bool)hitTest.Invoke(combat, new object[] { bar.center }), Is.True);
        yield return null;
    }

    [UnityTest]
    public IEnumerator ChatBubbleStaysAboveHamBarsAtDifferentZooms()
    {
        Type hamType = Type.GetType("PlayerHAM, Assembly-CSharp");
        Type chatType = Type.GetType("PlayerChat, Assembly-CSharp");
        Assert.That(hamType, Is.Not.Null);
        Assert.That(chatType, Is.Not.Null);

        player = new GameObject("Chat Test Player");
        player.AddComponent(hamType);
        Component chat = player.AddComponent(chatType);
        obstacle = new GameObject("Chat Test Camera");
        Camera camera = obstacle.AddComponent<Camera>();
        camera.orthographic = true;
        camera.transform.rotation = Quaternion.Euler(45f, 20f, 0f);
        camera.transform.position = -camera.transform.forward * 20f;

        Transform bubble = player.transform.Find("Chat Bubble");
        Assert.That(bubble, Is.Not.Null);
        bubble.gameObject.SetActive(true);
        Component text = (Component)chatType.GetField("bubbleText", BindingFlags.Instance | BindingFlags.NonPublic)
            .GetValue(chat);
        text.GetType().GetProperty("text").SetValue(text,
            "A long chat message that wraps onto multiple lines above the player's HAM bars.");
        Component nameplate = (Component)chatType.GetField("bubbleNameplate",
            BindingFlags.Instance | BindingFlags.NonPublic).GetValue(chat);
        nameplate.GetType().GetMethod("Refresh").Invoke(nameplate, null);
        Transform background = bubble.Find("Nameplate Background");
        Assert.That(background, Is.Not.Null);

        MethodInfo positionBubble = chatType.GetMethod("PositionBubble", BindingFlags.Instance | BindingFlags.NonPublic);
        foreach (float zoom in new[] { 4f, 20f, 60f })
        {
            camera.orthographicSize = zoom;
            positionBubble.Invoke(chat, new object[] { camera });
            float bottom = camera.WorldToScreenPoint(background.TransformPoint(new Vector3(0f, -0.5f, 0f))).y;
            float barTop = camera.WorldToScreenPoint(player.transform.position + Vector3.up * 2.7f).y + 46f;
            Assert.That(bottom, Is.GreaterThanOrEqualTo(barTop + 5.9f), $"Zoom: {zoom}");
        }

        yield return null;
    }

    [UnityTest]
    public IEnumerator ExitMenuDoesNotBlockMovementOrActivateHiddenChat()
    {
        Type networkObjectType = Type.GetType("Unity.Netcode.NetworkObject, Unity.Netcode.Runtime");
        Type chatType = Type.GetType("PlayerChat, Assembly-CSharp");
        Type movementType = Type.GetType("PlayerMovement, Assembly-CSharp");
        player = new GameObject("Exit Menu Test Player");
        player.AddComponent(networkObjectType);
        Component chat = player.AddComponent(chatType);
        Component movement = player.AddComponent(movementType);
        ((Behaviour)chat).enabled = false;
        ((Behaviour)movement).enabled = false;
        chatType.GetProperty("IsOwner").GetSetMethod(true).Invoke(chat, new object[] { true });
        movementType.GetProperty("IsOwner").GetSetMethod(true).Invoke(movement, new object[] { true });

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

        MethodInfo handleChatInput = chatType.GetMethod("HandleInput", BindingFlags.Instance | BindingFlags.NonPublic);
        MethodInfo updateMovement = movementType.GetMethod("Update", BindingFlags.Instance | BindingFlags.NonPublic);
        PropertyInfo menuOpen = chatType.GetProperty("IsExitMenuOpen");
        PropertyInfo chatActive = chatType.GetProperty("IsChatActive");
        MethodInfo openMenu = chatType.GetMethod("OpenExitMenu", BindingFlags.Instance | BindingFlags.NonPublic);
        MethodInfo closeMenu = chatType.GetMethod("CloseExitMenu", BindingFlags.Instance | BindingFlags.NonPublic);
        try
        {
            void SetKey(string key)
            {
                Array keys = Array.CreateInstance(keyType, key == null ? 0 : 1);
                if (key != null) keys.SetValue(Enum.Parse(keyType, key), 0);
                object state = Activator.CreateInstance(keyboardState, new object[] { keys });
                queueState.Invoke(null, new[] { keyboard, state, (object)(-1d) });
                inputSystem.GetMethod("Update", Type.EmptyTypes).Invoke(null, null);
            }

            yield return null;
            openMenu.Invoke(chat, null);
            Assert.That((bool)menuOpen.GetValue(chat), Is.True);
            SetKey("W");
            Vector3 start = player.transform.position;
            updateMovement.Invoke(movement, null);
            Vector3 moved = player.transform.position - start;
            Assert.That(new Vector2(moved.x, moved.z).magnitude, Is.GreaterThan(0f),
                "The exit menu must not disable player movement.");

            handleChatInput.Invoke(chat, new object[] { false, true });
            Assert.That((bool)chatActive.GetValue(chat), Is.False,
                "Enter must not open chat behind the exit menu.");
            handleChatInput.Invoke(chat, new object[] { true, false });
            Assert.That((bool)menuOpen.GetValue(chat), Is.False);
            Assert.That((bool)chatActive.GetValue(chat), Is.False);
            yield return null;
            SetKey("W");
            start = player.transform.position;
            updateMovement.Invoke(movement, null);
            moved = player.transform.position - start;
            Assert.That(new Vector2(moved.x, moved.z).magnitude, Is.GreaterThan(0f),
                "Movement must still work after closing the menu.");
        }
        finally
        {
            closeMenu.Invoke(chat, null);
            inputSystem.GetMethod("RemoveDevice", new[] { inputDevice }).Invoke(null, new[] { keyboard });
        }
    }

    [UnityTest]
    public IEnumerator HamHotkeyTogglesOnlyOutsideChat()
    {
        yield return SceneManager.LoadSceneAsync("Coronet", LoadSceneMode.Additive);
        yield return null;
        Assert.That(SceneManager.SetActiveScene(SceneManager.GetSceneByName("Coronet")), Is.True);

        Type managerType = Type.GetType("Unity.Netcode.NetworkManager, Unity.Netcode.Runtime");
        Type networkObjectType = Type.GetType("Unity.Netcode.NetworkObject, Unity.Netcode.Runtime");
        Type hamType = Type.GetType("PlayerHAM, Assembly-CSharp");
        Type chatType = Type.GetType("PlayerChat, Assembly-CSharp");
        manager = UnityEngine.Object.FindAnyObjectByType(managerType) as Component;
        Assert.That(manager, Is.Not.Null);
        object config = managerType.GetField("NetworkConfig").GetValue(manager);
        GameObject prefab = (GameObject)config.GetType().GetField("PlayerPrefab").GetValue(config);
        config.GetType().GetField("PlayerPrefab").SetValue(config, null);
        Type transportType = Type.GetType(
            "Unity.Netcode.Transports.SinglePlayer.SinglePlayerTransport, Unity.Netcode.Runtime");
        config.GetType().GetField("NetworkTransport").SetValue(config, manager.gameObject.AddComponent(transportType));
        Assert.That((bool)managerType.GetMethod("StartHost").Invoke(manager, null), Is.True);
        yield return null;

        player = UnityEngine.Object.Instantiate(prefab);
        networkObjectType.GetMethod("SpawnAsPlayerObject")
            .Invoke(player.GetComponent(networkObjectType), new object[] { 0UL, true });
        Component ham = player.GetComponent(hamType);
        Component chat = player.GetComponent(chatType);
        ((Behaviour)ham).enabled = false;
        yield return null;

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
        MethodInfo updateHam = hamType.GetMethod("Update", BindingFlags.Instance | BindingFlags.NonPublic);
        FieldInfo visible = hamType.GetField("overheadBarsVisible", BindingFlags.Instance | BindingFlags.NonPublic);
        MethodInfo setChatActive = chatType.GetProperty("IsChatActive").GetSetMethod(true);

        try
        {
            void SetKey(bool pressed)
            {
                Array keys = Array.CreateInstance(keyType, pressed ? 1 : 0);
                if (pressed) keys.SetValue(Enum.Parse(keyType, "H"), 0);
                object state = Activator.CreateInstance(keyboardState, new object[] { keys });
                queueState.Invoke(null, new[] { keyboard, state, (object)(-1d) });
                inputSystem.GetMethod("Update", Type.EmptyTypes).Invoke(null, null);
                updateHam.Invoke(ham, null);
            }

            Assert.That((bool)visible.GetValue(ham), Is.False);
            SetKey(true);
            Assert.That((bool)visible.GetValue(ham), Is.True);
            yield return null;
            SetKey(false);
            yield return null;
            SetKey(true);
            Assert.That((bool)visible.GetValue(ham), Is.False);
            yield return null;
            SetKey(false);
            yield return null;
            setChatActive.Invoke(chat, new object[] { true });
            SetKey(true);
            Assert.That((bool)visible.GetValue(ham), Is.False, "Typing H in chat must not toggle the bars.");
        }
        finally
        {
            inputSystem.GetMethod("RemoveDevice", new[] { inputDevice }).Invoke(null, new[] { keyboard });
        }
    }

    [UnityTest]
    public IEnumerator HostValidatesCombatCostsRangeCooldownAndDummyRespawn()
    {
        yield return SceneManager.LoadSceneAsync("Coronet", LoadSceneMode.Additive);
        yield return null;
        Assert.That(SceneManager.SetActiveScene(SceneManager.GetSceneByName("Coronet")), Is.True);

        Type managerType = Type.GetType("Unity.Netcode.NetworkManager, Unity.Netcode.Runtime");
        Type networkObjectType = Type.GetType("Unity.Netcode.NetworkObject, Unity.Netcode.Runtime");
        Type referenceType = Type.GetType("Unity.Netcode.NetworkObjectReference, Unity.Netcode.Runtime");
        Type dummyType = Type.GetType("CombatDummy, Assembly-CSharp");
        Type combatType = Type.GetType("PlayerCombat, Assembly-CSharp");
        Type hamType = Type.GetType("PlayerHAM, Assembly-CSharp");
        Assert.That(managerType, Is.Not.Null);
        manager = UnityEngine.Object.FindAnyObjectByType(managerType) as Component;
        Assert.That(manager, Is.Not.Null);
        object config = managerType.GetField("NetworkConfig").GetValue(manager);
        GameObject playerPrefab = (GameObject)config.GetType().GetField("PlayerPrefab").GetValue(config);
        Assert.That(playerPrefab, Is.Not.Null);
        config.GetType().GetField("PlayerPrefab").SetValue(config, null);
        Type transportType = Type.GetType(
            "Unity.Netcode.Transports.SinglePlayer.SinglePlayerTransport, Unity.Netcode.Runtime");
        config.GetType().GetField("NetworkTransport").SetValue(config, manager.gameObject.AddComponent(transportType));
        Assert.That((bool)managerType.GetMethod("StartHost").Invoke(manager, null), Is.True);
        yield return null;

        Component dummy = UnityEngine.Object.FindAnyObjectByType(dummyType) as Component;
        Assert.That(dummy, Is.Not.Null);
        Assert.That((bool)dummyType.GetProperty("IsSpawned").GetValue(dummy), Is.True);
        dummy.transform.position = new Vector3(10000f, 50f, 10005f);
        player = UnityEngine.Object.Instantiate(playerPrefab);
        UnityEngine.Object.DestroyImmediate(player.GetComponent(Type.GetType("VehicleInteraction, Assembly-CSharp")));
        UnityEngine.Object.DestroyImmediate(player.GetComponent(Type.GetType("PlayerInventory, Assembly-CSharp")));
        ((Behaviour)player.GetComponent(Type.GetType("PlayerMovement, Assembly-CSharp"))).enabled = false;
        player.transform.position = new Vector3(10000f, 50f, 10000f);
        Component netObject = player.GetComponent(networkObjectType);
        Component ham = player.GetComponent(hamType);
        Component combat = player.GetComponent(combatType);
        networkObjectType.GetMethod("SpawnAsPlayerObject").Invoke(netObject, new object[] { 0UL, true });
        Physics.SyncTransforms();
        yield return null;
        MethodInfo applyPlayerDamage = hamType.GetMethod("ApplyDamage");
        applyPlayerDamage.Invoke(ham, new object[] { 20f, 0f, 0f });
        hamType.GetMethod("Restore").Invoke(ham, new object[] { 10f, 0f, 0f });
        Assert.That((float)hamType.GetProperty("Health").GetValue(ham), Is.EqualTo(89.5f).Within(0.01f));
        Assert.That((float)hamType.GetProperty("MaximumHealth").GetValue(ham), Is.EqualTo(98f));
        Assert.That((float)hamType.GetProperty("HealthWounds").GetValue(ham), Is.EqualTo(2f));
        Assert.That((float)hamType.GetProperty("BattleFatigue").GetValue(ham), Is.EqualTo(10f));
        PropertyInfo isInCombat = hamType.GetProperty("IsInCombat", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.That((bool)isInCombat.GetValue(ham), Is.False);

        Component dummyNetwork = dummy.GetComponent(networkObjectType);
        object target = Activator.CreateInstance(referenceType, new object[] { dummyNetwork });
        object[] referenceArgs = { null, manager };
        Assert.That((bool)referenceType.GetMethod("TryGet").Invoke(target, referenceArgs), Is.True);
        Assert.That(referenceArgs[0], Is.SameAs(dummyNetwork));
        MethodInfo useAction = combatType.GetMethod("UseActionServerRpc", BindingFlags.Instance | BindingFlags.NonPublic);
        useAction.Invoke(combat, new[] { (object)1, target });
        yield return null;
        string status = (string)combatType.GetField("status", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(combat);
        Assert.That((float)dummyType.GetProperty("Health").GetValue(dummy), Is.EqualTo(75f), status);
        Assert.That((float)hamType.GetProperty("Action").GetValue(ham), Is.EqualTo(86f).Within(1f));
        Assert.That((bool)isInCombat.GetValue(ham), Is.True);
        object combatUntil = hamType.GetField("combatUntil", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(ham);
        combatUntil.GetType().GetProperty("Value").SetValue(combatUntil, 0d);
        Assert.That((bool)isInCombat.GetValue(ham), Is.False);
        Assert.That(GameObject.Find("Combat Hit Sparks"), Is.Not.Null,
            "A successful hit should display sparks at the target.");
        Assert.That(GameObject.Find("Pistol Muzzle Flash"), Is.Not.Null,
            "A successful pistol shot should display a muzzle flash.");
        useAction.Invoke(combat, new[] { (object)1, target });
        yield return null;
        Assert.That((float)dummyType.GetProperty("Health").GetValue(dummy), Is.EqualTo(75f));

        player.transform.position = dummy.transform.position + Vector3.right * 11f;
        useAction.Invoke(combat, new[] { (object)0, target });
        yield return null;
        Assert.That((float)dummyType.GetProperty("Health").GetValue(dummy), Is.EqualTo(75f));

        player.transform.position = new Vector3(10000f, 50f, 10000f);
        object cooldown = combatType.GetField("nextActionTime", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(combat);
        PropertyInfo cooldownValue = cooldown.GetType().GetProperty("Value");
        cooldownValue.SetValue(cooldown, 0d);
        obstacle = GameObject.CreatePrimitive(PrimitiveType.Cube);
        obstacle.transform.position = new Vector3(10000f, 51f, 10002.5f);
        Physics.SyncTransforms();
        useAction.Invoke(combat, new[] { (object)0, target });
        yield return null;
        Assert.That((float)dummyType.GetProperty("Health").GetValue(dummy), Is.EqualTo(75f));
        UnityEngine.Object.Destroy(obstacle);
        yield return null;
        Physics.SyncTransforms();

        foreach (int actionIndex in new[] { 0, 2, 3, 4 })
        {
            cooldownValue.SetValue(cooldown, 0d);
            useAction.Invoke(combat, new[] { (object)actionIndex, target });
            yield return null;
        }
        Assert.That((float)dummyType.GetProperty("Health").GetValue(dummy), Is.EqualTo(48f));
        Assert.That((float)dummyType.GetProperty("Action").GetValue(dummy), Is.EqualTo(66f));
        Assert.That((float)dummyType.GetProperty("Mind").GetValue(dummy), Is.EqualTo(66f));

        float remainingAction = (float)hamType.GetProperty("Action").GetValue(ham);
        Assert.That((bool)hamType.GetMethod("TrySpendCombatResources")
            .Invoke(ham, new object[] { remainingAction - 1f, 0f }), Is.True);
        cooldownValue.SetValue(cooldown, 0d);
        useAction.Invoke(combat, new[] { (object)1, target });
        yield return null;
        Assert.That((float)dummyType.GetProperty("Health").GetValue(dummy), Is.EqualTo(48f));

        dummyType.GetMethod("ApplyDamage").Invoke(dummy, new object[] { 0f, 100f, 0f });
        Assert.That((bool)dummyType.GetProperty("IsDefeated").GetValue(dummy), Is.True);
        FieldInfo respawnAt = dummyType.GetField("respawnAt", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.That((float)respawnAt.GetValue(dummy) - Time.time, Is.EqualTo(8f).Within(0.1f));
        respawnAt.SetValue(dummy, 0f);
        yield return null;
        Assert.That((bool)dummyType.GetProperty("IsDefeated").GetValue(dummy), Is.False);
        Assert.That((float)dummyType.GetProperty("Health").GetValue(dummy), Is.EqualTo(100f));
        Assert.That((float)dummyType.GetProperty("Action").GetValue(dummy), Is.EqualTo(100f));
    }

    [UnityTest]
    public IEnumerator TerminalAndLightShareDamageAndRespawnAfterSixtySeconds()
    {
        yield return SceneManager.LoadSceneAsync("Coronet", LoadSceneMode.Additive);
        yield return null;
        Scene scene = SceneManager.GetSceneByName("Coronet");
        Assert.That(SceneManager.SetActiveScene(scene), Is.True);

        Type networkManagerType = Type.GetType("Unity.Netcode.NetworkManager, Unity.Netcode.Runtime");
        Type networkObjectType = Type.GetType("Unity.Netcode.NetworkObject, Unity.Netcode.Runtime");
        Type targetType = Type.GetType("TerminalCombatTarget, Assembly-CSharp");
        Type terminalManagerType = Type.GetType("TerminalCombatManager, Assembly-CSharp");
        Type combatType = Type.GetType("PlayerCombat, Assembly-CSharp");
        manager = UnityEngine.Object.FindAnyObjectByType(networkManagerType) as Component;
        object config = networkManagerType.GetField("NetworkConfig").GetValue(manager);
        GameObject prefab = (GameObject)config.GetType().GetField("PlayerPrefab").GetValue(config);
        config.GetType().GetField("PlayerPrefab").SetValue(config, null);
        Type transportType = Type.GetType(
            "Unity.Netcode.Transports.SinglePlayer.SinglePlayerTransport, Unity.Netcode.Runtime");
        config.GetType().GetField("NetworkTransport").SetValue(config, manager.gameObject.AddComponent(transportType));
        Assert.That((bool)networkManagerType.GetMethod("StartHost").Invoke(manager, null), Is.True);
        yield return null;

        GameObject terminalRoot = Array.Find(scene.GetRootGameObjects(), item => item.name == "Crafting Terminal");
        Assert.That(terminalRoot, Is.Not.Null);
        terminalRoot.transform.position = new Vector3(10000f, 50f, 10005f);
        Transform body = terminalRoot.transform.Find("Terminal body");
        Transform light = terminalRoot.transform.Find("Crafting terminal light cube");
        Component bodyTarget = body.GetComponent(targetType);
        Component lightTarget = light.GetComponent(targetType);
        Component terminalManager = UnityEngine.Object.FindAnyObjectByType(terminalManagerType) as Component;
        Assert.That((bool)terminalManagerType.GetProperty("IsSpawned").GetValue(terminalManager), Is.True);

        player = UnityEngine.Object.Instantiate(prefab);
        UnityEngine.Object.DestroyImmediate(player.GetComponent(Type.GetType("VehicleInteraction, Assembly-CSharp")));
        UnityEngine.Object.DestroyImmediate(player.GetComponent(Type.GetType("PlayerInventory, Assembly-CSharp")));
        ((Behaviour)player.GetComponent(Type.GetType("PlayerMovement, Assembly-CSharp"))).enabled = false;
        player.transform.position = new Vector3(10000f, 50f, 10000f);
        networkObjectType.GetMethod("SpawnAsPlayerObject")
            .Invoke(player.GetComponent(networkObjectType), new object[] { 0UL, true });
        Physics.SyncTransforms();
        yield return null;

        Component combat = player.GetComponent(combatType);
        MethodInfo fire = combatType.GetMethod("UseTerminalActionServerRpc",
            BindingFlags.Instance | BindingFlags.NonPublic);
        object cooldown = combatType.GetField("nextActionTime", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(combat);
        PropertyInfo cooldownValue = cooldown.GetType().GetProperty("Value");
        PropertyInfo id = targetType.GetProperty("Id");
        PropertyInfo integrity = targetType.GetProperty("Integrity");
        PropertyInfo available = targetType.GetProperty("IsAvailable");
        object bodyId = id.GetValue(bodyTarget);
        object lightId = id.GetValue(lightTarget);

        obstacle = new GameObject("Terminal selection test camera");
        Camera camera = obstacle.AddComponent<Camera>();
        camera.transform.position = new Vector3(10000f, 53f, 10000f);
        camera.transform.LookAt(light);
        Component interaction = player.GetComponent("PlayerInteraction");
        Type interactionType = interaction.GetType();
        interactionType.GetField("mainCamera", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(interaction, camera);
        interactionType.GetMethod("SelectWorldTarget", BindingFlags.Instance | BindingFlags.NonPublic)
            .Invoke(interaction, new object[] { new Vector2(Screen.width * 0.5f, Screen.height * 0.5f), Vector2.zero });
        Assert.That(interactionType.GetProperty("SelectedTarget").GetValue(interaction), Is.EqualTo(light));
        UnityEngine.Object.Destroy(obstacle);
        obstacle = null;

        fire.Invoke(combat, new[] { (object)0, bodyId });
        yield return null;
        Assert.That((float)integrity.GetValue(bodyTarget), Is.EqualTo(88f));
        ParticleSystem smoke = body.Find("Terminal damage smoke").GetComponent<ParticleSystem>();
        Assert.That(smoke.velocityOverLifetime.x.mode, Is.EqualTo(smoke.velocityOverLifetime.y.mode));
        Assert.That(smoke.velocityOverLifetime.z.mode, Is.EqualTo(smoke.velocityOverLifetime.y.mode));
        float initialSmoke = smoke.emission.rateOverTime.constant;
        Assert.That((float)integrity.GetValue(lightTarget), Is.EqualTo(88f));
        ParticleSystem sparks = body.Find("Terminal damage sparks").GetComponent<ParticleSystem>();
        FieldInfo nextSpark = targetType.GetField("nextSparkTime", BindingFlags.Instance | BindingFlags.NonPublic);
        nextSpark.SetValue(bodyTarget, Mathf.Max(0.0001f, Time.time - 0.01f));
        yield return null;
        Assert.That(sparks.particleCount, Is.GreaterThan(0));
        Assert.That((float)nextSpark.GetValue(bodyTarget), Is.GreaterThan(Time.time));
        cooldownValue.SetValue(cooldown, 0d);
        fire.Invoke(combat, new[] { (object)0, bodyId });
        yield return null;
        Assert.That(smoke.emission.rateOverTime.constant, Is.GreaterThan(initialSmoke));
        Assert.That((float)integrity.GetValue(lightTarget), Is.EqualTo(76f));
        GameObject otherTerminal = Array.Find(scene.GetRootGameObjects(), item => item.name == "Power Cube Terminal");
        Component otherTarget = otherTerminal.transform.Find("Power cube terminal body").GetComponent(targetType);
        Assert.That((float)integrity.GetValue(otherTarget), Is.EqualTo(100f));

        cooldownValue.SetValue(cooldown, 0d);
        player.transform.position = new Vector3(10000f, 50f, 9993f);
        fire.Invoke(combat, new[] { (object)0, bodyId });
        yield return null;
        Assert.That((float)integrity.GetValue(bodyTarget), Is.EqualTo(76f), "Terminal shots must obey pistol range.");
        player.transform.position = new Vector3(10000f, 50f, 10000f);
        obstacle = GameObject.CreatePrimitive(PrimitiveType.Cube);
        obstacle.transform.position = new Vector3(10000f, 51f, 10002.5f);
        Physics.SyncTransforms();
        fire.Invoke(combat, new[] { (object)0, bodyId });
        yield return null;
        Assert.That((float)integrity.GetValue(bodyTarget), Is.EqualTo(76f), "Walls must block terminal shots.");
        UnityEngine.Object.Destroy(obstacle);
        obstacle = null;
        yield return null;

        Physics.SyncTransforms();
        fire.Invoke(combat, new[] { (object)0, lightId });
        yield return null;
        Assert.That((float)integrity.GetValue(lightTarget), Is.EqualTo(64f));
        Assert.That((float)integrity.GetValue(bodyTarget), Is.EqualTo(64f));

        MethodInfo damage = terminalManagerType.GetMethod("ApplyDamage", BindingFlags.Instance | BindingFlags.NonPublic);
        damage.Invoke(terminalManager, new object[] { lightTarget, 100f });
        Assert.That((bool)available.GetValue(lightTarget), Is.False);
        Assert.That((bool)available.GetValue(bodyTarget), Is.False);
        Component crafting = terminalRoot.GetComponent("CraftingTerminal");
        MethodInfo inRange = crafting.GetType().GetMethod("IsWithinRange");
        Assert.That((bool)inRange.Invoke(crafting, new object[] { terminalRoot.transform.position }), Is.False);
        Assert.That(light.GetComponent<Collider>().enabled, Is.False);
        Assert.That(body.GetComponent<Collider>().enabled, Is.False);
        Assert.That(light.GetComponent<Light>().enabled, Is.False);
        Assert.That(sparks.particleCount, Is.Zero);
        Assert.That(GameObject.Find("Terminal explosion"), Is.Not.Null);

        object states = terminalManagerType.GetField("states", BindingFlags.Instance | BindingFlags.NonPublic)
            .GetValue(terminalManager);
        PropertyInfo item = states.GetType().GetProperty("Item");
        int count = (int)states.GetType().GetProperty("Count").GetValue(states);
        Assert.That(count, Is.EqualTo(1));
        int bodyIndex = -1;
        for (int i = 0; i < count; i++)
        {
            object entry = item.GetValue(states, new object[] { i });
            if (entry.GetType().GetField("Id").GetValue(entry).Equals(bodyId)) bodyIndex = i;
        }
        Assert.That(bodyIndex, Is.GreaterThanOrEqualTo(0));
        object state = item.GetValue(states, new object[] { bodyIndex });
        object serverTime = networkManagerType.GetProperty("ServerTime").GetValue(manager);
        double now = (double)serverTime.GetType().GetProperty("Time").GetValue(serverTime);
        FieldInfo respawn = state.GetType().GetField("RespawnTime");
        Assert.That((double)respawn.GetValue(state) - now, Is.EqualTo(60d).Within(0.5d));
        respawn.SetValue(state, now - 1.5d);
        item.SetValue(states, state, new object[] { bodyIndex });
        yield return null;
        Assert.That((bool)available.GetValue(bodyTarget), Is.True);
        Assert.That((bool)inRange.Invoke(crafting, new object[] { terminalRoot.transform.position }), Is.True);
        Assert.That((bool)available.GetValue(lightTarget), Is.True);
        Assert.That(light.GetComponent<Collider>().enabled, Is.True);
        Assert.That(light.GetComponent<Light>().enabled, Is.True);
        float alpha = body.GetComponent<Renderer>().sharedMaterial.GetColor("_BaseColor").a;
        Assert.That(alpha, Is.GreaterThan(0f).And.LessThan(1f));
        Assert.That(light.GetComponent<Renderer>().sharedMaterial.GetColor("_BaseColor").a,
            Is.EqualTo(alpha).Within(0.01f));

        state = item.GetValue(states, new object[] { bodyIndex });
        respawn.SetValue(state, now - 4d);
        item.SetValue(states, state, new object[] { bodyIndex });
        yield return null;
        Assert.That(body.GetComponent<Renderer>().sharedMaterial.GetColor("_BaseColor").a, Is.EqualTo(1f));
    }

    [UnityTest]
    public IEnumerator TerminalExplosionDamagesNearbyTargetsAndChainsThroughWalls()
    {
        yield return SceneManager.LoadSceneAsync("Coronet", LoadSceneMode.Additive);
        yield return null;
        Scene scene = SceneManager.GetSceneByName("Coronet");
        Assert.That(SceneManager.SetActiveScene(scene), Is.True);

        Type networkManagerType = Type.GetType("Unity.Netcode.NetworkManager, Unity.Netcode.Runtime");
        Type networkObjectType = Type.GetType("Unity.Netcode.NetworkObject, Unity.Netcode.Runtime");
        Type terminalManagerType = Type.GetType("TerminalCombatManager, Assembly-CSharp");
        Type targetType = Type.GetType("TerminalCombatTarget, Assembly-CSharp");
        Type craftingType = Type.GetType("CraftingTerminal, Assembly-CSharp");
        Type dummyType = Type.GetType("CombatDummy, Assembly-CSharp");
        Type enemyType = Type.GetType("EnemyNpc, Assembly-CSharp");
        Type hamType = Type.GetType("PlayerHAM, Assembly-CSharp");
        manager = UnityEngine.Object.FindAnyObjectByType(networkManagerType) as Component;
        object config = networkManagerType.GetField("NetworkConfig").GetValue(manager);
        GameObject prefab = (GameObject)config.GetType().GetField("PlayerPrefab").GetValue(config);
        config.GetType().GetField("PlayerPrefab").SetValue(config, null);
        Type transportType = Type.GetType(
            "Unity.Netcode.Transports.SinglePlayer.SinglePlayerTransport, Unity.Netcode.Runtime");
        config.GetType().GetField("NetworkTransport").SetValue(config, manager.gameObject.AddComponent(transportType));
        Assert.That((bool)networkManagerType.GetMethod("StartHost").Invoke(manager, null), Is.True);
        yield return null;

        Vector3 origin = new Vector3(10000f, 51f, 10000f);
        GameObject source = Array.Find(scene.GetRootGameObjects(), item => item.name == "Crafting Terminal");
        GameObject second = Array.Find(scene.GetRootGameObjects(), item => item.name == "Power Cube Terminal");
        GameObject third = Array.Find(scene.GetRootGameObjects(), item => item.name == "Housing Terminal");
        source.transform.position = origin - Vector3.up;
        second.transform.position = origin + Vector3.right * 9f - Vector3.up;
        third.transform.position = origin + Vector3.right * 18f - Vector3.up;
        Component sourceTarget = source.transform.Find("Terminal body").GetComponent(targetType);
        Component secondTarget = second.transform.Find("Power cube terminal body").GetComponent(targetType);
        Component thirdTarget = third.transform.Find("Housing terminal body").GetComponent(targetType);

        GameObject inside = new GameObject("Explosion inner boundary terminal");
        inside.transform.position = origin + Vector3.left * 10.59f - Vector3.up;
        inside.AddComponent(craftingType);
        Component insideTarget = inside.transform.Find("Terminal body").GetComponent(targetType);
        GameObject outside = new GameObject("Explosion outer boundary terminal");
        outside.transform.position = origin + Vector3.left * 10.61f - Vector3.up;
        outside.AddComponent(craftingType);
        Component outsideTarget = outside.transform.Find("Terminal body").GetComponent(targetType);

        Component dummy = UnityEngine.Object.FindAnyObjectByType(dummyType) as Component;
        dummy.transform.position = origin + Vector3.right * 4.5f - Vector3.up;
        Component enemy = UnityEngine.Object.FindAnyObjectByType(enemyType) as Component;
        ((Behaviour)enemy).enabled = false;
        enemy.transform.position = origin + Vector3.left * 8f - Vector3.up;
        player = UnityEngine.Object.Instantiate(prefab);
        UnityEngine.Object.DestroyImmediate(player.GetComponent(Type.GetType("VehicleInteraction, Assembly-CSharp")));
        UnityEngine.Object.DestroyImmediate(player.GetComponent(Type.GetType("PlayerInventory, Assembly-CSharp")));
        ((Behaviour)player.GetComponent(Type.GetType("PlayerMovement, Assembly-CSharp"))).enabled = false;
        player.transform.position = Vector3.zero;
        player.AddComponent<BoxCollider>();
        networkObjectType.GetMethod("SpawnAsPlayerObject")
            .Invoke(player.GetComponent(networkObjectType), new object[] { 0UL, true });
        obstacle = GameObject.CreatePrimitive(PrimitiveType.Cube);
        obstacle.transform.position = origin + Vector3.left * 4f;
        obstacle.transform.localScale = new Vector3(0.5f, 4f, 4f);
        Physics.SyncTransforms();
        yield return null;
        player.transform.position = origin + Vector3.left * 9f;

        Component terminalManager = UnityEngine.Object.FindAnyObjectByType(terminalManagerType) as Component;
        MethodInfo damage = terminalManagerType.GetMethod("ApplyDamage", BindingFlags.Instance | BindingFlags.NonPublic);
        PropertyInfo integrity = targetType.GetProperty("Integrity");
        damage.Invoke(terminalManager, new object[] { secondTarget, 75f });
        damage.Invoke(terminalManager, new object[] { sourceTarget, 100f });

        Assert.That((float)hamType.GetProperty("Health").GetValue(player.GetComponent(hamType)), Is.EqualTo(75f),
            "The player must take damage once even with multiple colliders and a wall in between.");
        object enemyHam = enemyType.GetProperty("Ham").GetValue(enemy);
        Assert.That((float)enemyHam.GetType().GetField("Health").GetValue(enemyHam), Is.EqualTo(75f));
        Assert.That((float)dummyType.GetProperty("Health").GetValue(dummy), Is.EqualTo(50f),
            "Separate chain explosions must each deal damage.");
        Assert.That((float)integrity.GetValue(secondTarget), Is.Zero);
        Assert.That((float)integrity.GetValue(thirdTarget), Is.EqualTo(75f));
        Assert.That((float)integrity.GetValue(insideTarget), Is.EqualTo(75f));
        Assert.That((float)integrity.GetValue(outsideTarget), Is.EqualTo(100f));
    }

    [UnityTest]
    public IEnumerator VehicleDamagePersistsSmokesAndDestroysAtFivePercentWithRider()
    {
        yield return SceneManager.LoadSceneAsync("Coronet", LoadSceneMode.Additive);
        yield return null;
        Assert.That(SceneManager.SetActiveScene(SceneManager.GetSceneByName("Coronet")), Is.True);

        Type managerType = Type.GetType("Unity.Netcode.NetworkManager, Unity.Netcode.Runtime");
        Type networkObjectType = Type.GetType("Unity.Netcode.NetworkObject, Unity.Netcode.Runtime");
        Type referenceType = Type.GetType("Unity.Netcode.NetworkObjectReference, Unity.Netcode.Runtime");
        Type vehicleType = Type.GetType("Vehicle, Assembly-CSharp");
        Type combatType = Type.GetType("PlayerCombat, Assembly-CSharp");
        Type interactionType = Type.GetType("VehicleInteraction, Assembly-CSharp");
        Type storeType = Type.GetType("HostInventoryStore, Assembly-CSharp");
        manager = UnityEngine.Object.FindAnyObjectByType(managerType) as Component;
        object config = managerType.GetField("NetworkConfig").GetValue(manager);
        GameObject playerPrefab = (GameObject)config.GetType().GetField("PlayerPrefab").GetValue(config);
        config.GetType().GetField("PlayerPrefab").SetValue(config, null);
        Type transportType = Type.GetType(
            "Unity.Netcode.Transports.SinglePlayer.SinglePlayerTransport, Unity.Netcode.Runtime");
        config.GetType().GetField("NetworkTransport").SetValue(config, manager.gameObject.AddComponent(transportType));
        Assert.That((bool)managerType.GetMethod("StartHost").Invoke(manager, null), Is.True);
        yield return null;

        Component vehicle = null;
        foreach (UnityEngine.Object item in UnityEngine.Object.FindObjectsByType(vehicleType))
        {
            Component candidate = (Component)item;
            if ((bool)vehicleType.GetProperty("CanTowBarge").GetValue(candidate))
            {
                vehicle = candidate;
                break;
            }
        }
        Assert.That(vehicle, Is.Not.Null);
        Assert.That((float)vehicleType.GetProperty("MaximumChassisIntegrity").GetValue(vehicle), Is.EqualTo(1000f));
        string id = "integrity-test-" + Guid.NewGuid().ToString("N");
        vehicleType.GetField("vehicleId", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(vehicle, id);

        Vector3 position = new Vector3(10000f, 50f, 10000f);
        obstacle = GameObject.CreatePrimitive(PrimitiveType.Cube);
        obstacle.transform.position = position + Vector3.down * 0.5f;
        obstacle.transform.localScale = new Vector3(100f, 1f, 100f);
        object parkedPosition = vehicleType.GetField("parkedPosition", BindingFlags.Instance | BindingFlags.NonPublic)
            .GetValue(vehicle);
        parkedPosition.GetType().GetProperty("Value").SetValue(parkedPosition, position);
        vehicle.transform.position = position;
        player = UnityEngine.Object.Instantiate(playerPrefab);
        ((Behaviour)player.GetComponent(Type.GetType("PlayerMovement, Assembly-CSharp"))).enabled = false;
        player.transform.position = position + Vector3.right * 7f + Vector3.up;
        Component playerNetwork = player.GetComponent(networkObjectType);
        LogAssert.Expect(LogType.Exception, new System.Text.RegularExpressions.Regex("ServicesInitializationException"));
        networkObjectType.GetMethod("SpawnAsPlayerObject").Invoke(playerNetwork, new object[] { 0UL, true });
        Physics.SyncTransforms();
        yield return null;

        Component combat = player.GetComponent(combatType);
        object target = Activator.CreateInstance(referenceType, new object[] { vehicle.GetComponent(networkObjectType) });
        MethodInfo useAction = combatType.GetMethod("UseActionServerRpc", BindingFlags.Instance | BindingFlags.NonPublic);
        useAction.Invoke(combat, new[] { (object)0, target });
        yield return null;
        Assert.That((float)vehicleType.GetProperty("ChassisIntegrity").GetValue(vehicle), Is.EqualTo(988f));

        Type terminalTargetType = Type.GetType("TerminalCombatTarget, Assembly-CSharp");
        Type terminalManagerType = Type.GetType("TerminalCombatManager, Assembly-CSharp");
        GameObject blastTerminal = new GameObject("Vehicle blast test terminal");
        blastTerminal.transform.position = position + Vector3.forward * 8f;
        blastTerminal.AddComponent(Type.GetType("CraftingTerminal, Assembly-CSharp"));
        Component blastTarget = blastTerminal.transform.Find("Terminal body").GetComponent(terminalTargetType);
        Component terminalManager = UnityEngine.Object.FindAnyObjectByType(terminalManagerType) as Component;
        terminalManagerType.GetMethod("ApplyDamage", BindingFlags.Instance | BindingFlags.NonPublic)
            .Invoke(terminalManager, new object[] { blastTarget, 100f });
        Assert.That((float)vehicleType.GetProperty("ChassisIntegrity").GetValue(vehicle), Is.EqualTo(963f));

        MethodInfo damage = vehicleType.GetMethod("ApplyDamage");
        TargetInvocationException invalidDamage = Assert.Throws<TargetInvocationException>(
            () => damage.Invoke(vehicle, new object[] { float.NaN }));
        Assert.That(invalidDamage.InnerException, Is.TypeOf<ArgumentOutOfRangeException>());
        Assert.That((bool)damage.Invoke(vehicle, new object[] { 463f }), Is.True);
        yield return null;
        ParticleSystem smoke = vehicle.transform.Find("Vehicle Geometry/Chassis damage smoke")
            .GetComponent<ParticleSystem>();
        Assert.That(smoke.velocityOverLifetime.x.mode, Is.EqualTo(smoke.velocityOverLifetime.y.mode));
        Assert.That(smoke.velocityOverLifetime.z.mode, Is.EqualTo(smoke.velocityOverLifetime.y.mode));
        Assert.That(smoke.colorOverLifetime.enabled, Is.True);
        Assert.That(smoke.sizeOverLifetime.enabled, Is.True);
        Assert.That(smoke.GetComponent<ParticleSystemRenderer>().sharedMaterial.color, Is.EqualTo(Color.white));
        float halfDamageSmoke = smoke.emission.rateOverTime.constant;
        Assert.That(halfDamageSmoke, Is.GreaterThan(0f));
        FieldInfo nextSpark = vehicleType.GetField("nextDamageSparkTime", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.That((float)nextSpark.GetValue(vehicle) - Time.time, Is.InRange(0f, 5f));
        nextSpark.SetValue(vehicle, Mathf.Max(0.0001f, Time.time - 0.01f));
        yield return null;
        GameObject sparks = GameObject.Find("Chassis Damage Sparks");
        GameObject flash = GameObject.Find("Chassis Spark Flash");
        Assert.That(sparks, Is.Not.Null);
        Assert.That(sparks.GetComponent<ParticleSystem>().particleCount, Is.GreaterThan(0));
        Assert.That(flash, Is.Not.Null);
        Assert.That(flash.GetComponent<Light>().intensity, Is.GreaterThan(0f));
        Assert.That(flash.GetComponent<Light>().range, Is.GreaterThan(0f));
        Assert.That((float)nextSpark.GetValue(vehicle) - Time.time, Is.InRange(1.9f, 5f));
        yield return new WaitForSeconds(0.2f);
        Assert.That(flash == null, Is.True, "The spark light should be brief.");
        Assert.That((bool)damage.Invoke(vehicle, new object[] { 449f }), Is.True);
        yield return null;
        Assert.That((float)vehicleType.GetProperty("ChassisIntegrity").GetValue(vehicle), Is.EqualTo(51f));
        Assert.That(smoke.emission.rateOverTime.constant, Is.GreaterThan(halfDamageSmoke));
        object saved = storeType.GetMethod("LoadVehicle").Invoke(null, new object[] { id });
        Assert.That((float)saved.GetType().GetField("chassisDamage").GetValue(saved), Is.EqualTo(949f));
        saved.GetType().GetField("engineInstalled").SetValue(saved, true);
        saved.GetType().GetField("powerInstalled").SetValue(saved, true);
        Type itemType = Type.GetType("HostInventoryStore+SavedItem, Assembly-CSharp");
        object cargoItem = Activator.CreateInstance(itemType);
        itemType.GetField("itemId").SetValue(cargoItem, "scrap");
        itemType.GetField("itemName").SetValue(cargoItem, "Scrap");
        itemType.GetField("count").SetValue(cargoItem, 1);
        ((IList)saved.GetType().GetField("cargo").GetValue(saved)).Add(cargoItem);
        vehicleType.GetMethod("ApplySave").Invoke(vehicle, new[] { saved });
        Assert.That((float)vehicleType.GetProperty("ChassisIntegrity").GetValue(vehicle), Is.EqualTo(51f));

        player.transform.position = position + Vector3.right * 4f + Vector3.up;
        Physics.SyncTransforms();
        Component rider = player.GetComponent(interactionType);
        MethodInfo mount = interactionType.GetMethod("MountServerRpc", BindingFlags.Instance | BindingFlags.NonPublic);
        object rpcParams = Activator.CreateInstance(Type.GetType("Unity.Netcode.ServerRpcParams, Unity.Netcode.Runtime"));
        ulong vehicleId = (ulong)networkObjectType.GetProperty("NetworkObjectId")
            .GetValue(vehicle.GetComponent(networkObjectType));
        mount.Invoke(rider, new[] { (object)vehicleId, rpcParams });
        yield return null;
        Assert.That((bool)interactionType.GetProperty("IsRidingVehicle").GetValue(rider), Is.True);
        Assert.That((bool)damage.Invoke(vehicle, new object[] { 1f }), Is.True);
        yield return null;
        Assert.That((bool)interactionType.GetProperty("IsRidingVehicle").GetValue(rider), Is.False);
        Assert.That(vehicle, Is.Not.Null, "An in-scene vehicle must not be destroyed on despawn.");
        Component sceneNetworkObject = vehicle.GetComponent(networkObjectType);
        Assert.That((bool)networkObjectType.GetProperty("InScenePlaced").GetValue(sceneNetworkObject), Is.True);
        Assert.That((bool)vehicleType.GetProperty("IsSpawned").GetValue(vehicle), Is.False);
        Transform sceneGeometry = vehicle.transform.Find("Vehicle Geometry");
        Assert.That(sceneGeometry.gameObject.activeSelf, Is.False, "A destroyed vehicle must not remain visible or collidable.");
        saved = storeType.GetMethod("LoadVehicle").Invoke(null, new object[] { id });
        Assert.That((bool)saved.GetType().GetField("destroyed").GetValue(saved), Is.True);
        Assert.That((bool)saved.GetType().GetField("engineInstalled").GetValue(saved), Is.False);
        Assert.That((bool)saved.GetType().GetField("powerInstalled").GetValue(saved), Is.False);
        Assert.That(((IList)saved.GetType().GetField("cargo").GetValue(saved)).Count, Is.Zero);
        Assert.That(GameObject.Find("Vehicle explosion"), Is.Not.Null);

        networkObjectType.GetMethod("Spawn", new[] { typeof(bool) }).Invoke(sceneNetworkObject, new object[] { true });
        Assert.That(sceneGeometry.gameObject.activeSelf, Is.True, "A spawned scene vehicle must restore its geometry.");
        yield return null;
        yield return null;
        Assert.That((bool)vehicleType.GetProperty("IsSpawned").GetValue(vehicle), Is.False);
        Assert.That(sceneGeometry.gameObject.activeSelf, Is.False,
            "A scene vehicle saved as destroyed must disappear again after loading.");

        saved.GetType().GetField("assetId").SetValue(saved, "big_droid");
        storeType.GetMethod("SaveVehicle").Invoke(null, new[] { saved });
        foreach (object spawned in (IEnumerable)storeType.GetMethod("LoadSpawnedVehicles").Invoke(null, null))
            Assert.That((string)spawned.GetType().GetField("vehicleId").GetValue(spawned), Is.Not.EqualTo(id));

        Type garageType = Type.GetType("GarageTerminal, Assembly-CSharp");
        Component garage = UnityEngine.Object.FindAnyObjectByType(garageType) as Component;
        GameObject prefab = (GameObject)garageType.GetField("vehiclePrefab", BindingFlags.Instance | BindingFlags.NonPublic)
            .GetValue(garage);
        GameObject restored = UnityEngine.Object.Instantiate(prefab, position, Quaternion.identity);
        Component restoredVehicle = restored.GetComponent(vehicleType);
        vehicleType.GetMethod("ConfigureSpawn").Invoke(restoredVehicle, new object[] { id, "big_droid" });
        networkObjectType.GetMethod("Spawn", new[] { typeof(bool) })
            .Invoke(restored.GetComponent(networkObjectType), new object[] { true });
        yield return null;
        yield return null;
        Assert.That(restored == null, Is.True,
            "A dynamically spawned vehicle saved as destroyed must be despawned and destroyed.");
    }

    [Test]
    public void VehicleAssetsProvideChassisIntegrity()
    {
        Type loader = Type.GetType("VehicleAssetLoader, Assembly-CSharp");
        MethodInfo getAsset = loader.GetMethod("TryGetVehicleAsset");
        foreach (string id in new[] { "m68", "hover_airspeeder", "big_droid", "hm77", "m86",
            "scout_speeder", "cargo_hauler" })
        {
            object[] args = { id, null };
            Assert.That((bool)getAsset.Invoke(null, args), Is.True);
            float maximum = (float)args[1].GetType().GetField("chassisIntegrity").GetValue(args[1]);
            Assert.That(maximum, Is.GreaterThan(0f), id);
            if (id == "big_droid" || id == "hm77") Assert.That(maximum, Is.EqualTo(1000f), id);
        }
    }
}
