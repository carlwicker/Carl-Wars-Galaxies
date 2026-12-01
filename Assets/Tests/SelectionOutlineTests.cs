using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

public class SelectionOutlineTests
{
    [UnityTest]
    public IEnumerator OrbFollowsSelectedTargetAndRendererVisibility()
    {
        GameObject target = GameObject.CreatePrimitive(PrimitiveType.Cube);
        GameObject other = GameObject.CreatePrimitive(PrimitiveType.Cube);
        GameObject selection = new GameObject("Selection visibility test");
        Type outlineType = Type.GetType("SelectionOutline, Assembly-CSharp");
        Component outline = selection.AddComponent(outlineType);
        try
        {
            MethodInfo setTarget = outlineType.GetMethod("SetTarget");
            setTarget.Invoke(outline, new object[] { target.transform });
            Renderer original = target.GetComponent<Renderer>();
            GameObject orb = (GameObject)outlineType.GetField("selectionOrb", BindingFlags.Instance | BindingFlags.NonPublic)
                .GetValue(outline);
            Assert.That(orb.activeSelf, Is.True);
            Assert.That(orb.GetComponent<Collider>().enabled, Is.False);
            Assert.That(orb.GetComponent<Renderer>().sharedMaterial.GetColor("_EmissionColor").r, Is.GreaterThan(1f));
            Assert.That(target.transform.Find("Selection Outline"), Is.Null);
            Assert.That(orb.transform.position.y, Is.EqualTo(original.bounds.max.y + 0.4f).Within(0.001f));
            target.transform.position = new Vector3(3f, 4f, 5f);
            target.transform.localScale = new Vector3(2f, 3f, 4f);
            yield return null;
            Assert.That(orb.transform.position.x, Is.EqualTo(3f).Within(0.001f));
            Assert.That(orb.transform.position.y, Is.EqualTo(original.bounds.max.y + 0.4f).Within(0.001f));
            Assert.That(orb.transform.position.z, Is.EqualTo(5f).Within(0.001f));
            Assert.That(orb.transform.lossyScale.x, Is.EqualTo(0.5f).Within(0.001f));
            original.enabled = false;
            yield return null;
            Assert.That(orb.activeSelf, Is.False);
            original.enabled = true;
            yield return null;
            Assert.That(orb.activeSelf, Is.True);
            other.transform.position = new Vector3(-2f, 1f, 0f);
            setTarget.Invoke(outline, new object[] { other.transform });
            Assert.That(orb.activeSelf, Is.True);
            Assert.That(orb.transform.position.x, Is.EqualTo(-2f).Within(0.001f));
            other.SetActive(false);
            yield return null;
            Assert.That(orb.activeSelf, Is.False);
            Assert.That(outlineType.GetProperty("Target").GetValue(outline), Is.Null);
            setTarget.Invoke(outline, new object[] { target.transform });
            setTarget.Invoke(outline, new object[] { null });
            Assert.That(orb.activeSelf, Is.False);
            setTarget.Invoke(outline, new object[] { target.transform });
            ((Behaviour)outline).enabled = false;
            Assert.That(orb.activeSelf, Is.False);
        }
        finally
        {
            Object.Destroy(target);
            Object.Destroy(other);
            Object.Destroy(selection);
        }
    }

    [UnityTest]
    public IEnumerator OrbIsLargerAndAboveTargetNameplate()
    {
        GameObject target = GameObject.CreatePrimitive(PrimitiveType.Cube);
        Type textType = Type.GetType("TMPro.TextMeshPro, Unity.TextMeshPro");
        Type settingsType = Type.GetType("TMPro.TMP_Settings, Unity.TextMeshPro");
        Assert.That(textType, Is.Not.Null);
        Assert.That(settingsType, Is.Not.Null);
        GameObject nameplateObject = new GameObject("Test nameplate");
        nameplateObject.transform.SetParent(target.transform, false);
        nameplateObject.transform.localPosition = Vector3.up * 4f;
        Component nameplate = nameplateObject.AddComponent(textType);
        object font = settingsType.GetProperty("defaultFontAsset", BindingFlags.Public | BindingFlags.Static)
            .GetValue(null);
        Assert.That(font, Is.Not.Null);
        textType.GetProperty("font").SetValue(nameplate, font);
        textType.GetProperty("fontSize").SetValue(nameplate, 32f);
        textType.GetProperty("text").SetValue(nameplate, "Selected target");

        GameObject selection = new GameObject("Selection nameplate test");
        Type outlineType = Type.GetType("SelectionOutline, Assembly-CSharp");
        Component outline = selection.AddComponent(outlineType);
        try
        {
            outlineType.GetMethod("SetTarget").Invoke(outline, new object[] { target.transform });
            yield return null;

            GameObject orb = (GameObject)outlineType
                .GetField("selectionOrb", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(outline);
            Renderer nameplateRenderer = (Renderer)nameplate.GetComponent(typeof(Renderer));
            Assert.That(nameplateRenderer, Is.Not.Null);
            Assert.That(orb.transform.lossyScale.x, Is.EqualTo(0.5f).Within(0.001f));
            Assert.That(orb.transform.position.y,
                Is.GreaterThan(nameplateRenderer.bounds.max.y));
        }
        finally
        {
            Object.Destroy(target);
            Object.Destroy(selection);
        }
    }

    [Test]
    public void DroppedPickupRestoresWithoutTemplateAndReusesExistingReplica()
    {
        Type pickupType = Type.GetType("WorldPickup, Assembly-CSharp");
        Assert.That(pickupType, Is.Not.Null);
        Assert.That(Object.FindObjectsByType(pickupType, FindObjectsInactive.Include), Is.Empty,
            "This test must start before world pickups are spawned.");

        var spawn = pickupType.GetMethod("SpawnDroppedReplica");
        const string id = "drop-regression-test";
        object[] args = { id, "radioactive", "Radioactive resource", 5, new Vector3(3f, 4f, 5f),
            800, 9, 3, 700, 25f, 600, 500, 400, 300 };
        Component replica = null;
        try
        {
            spawn.Invoke(null, args);
            Object[] pickups = Object.FindObjectsByType(pickupType, FindObjectsInactive.Include);
            Assert.That(pickups.Length, Is.EqualTo(1));
            replica = (Component)pickups[0];
            Assert.That(replica.transform.position, Is.EqualTo(args[4]));
            Assert.That(replica.transform.localScale, Is.EqualTo(Vector3.one));
            Assert.That(replica.GetComponent<BoxCollider>(), Is.Not.Null);
            Assert.That(pickupType.GetProperty("CanBePickedUp").GetValue(replica), Is.EqualTo(true));
            Assert.That(pickupType.GetProperty("PotentialEnergy").GetValue(replica), Is.EqualTo(600));
            Assert.That(pickupType.GetProperty("EntangleResistance").GetValue(replica), Is.EqualTo(300));

            replica.gameObject.SetActive(false);
            args[3] = 2;
            args[4] = new Vector3(8f, 9f, 10f);
            spawn.Invoke(null, args);
            Assert.That(Object.FindObjectsByType(pickupType, FindObjectsInactive.Include).Length, Is.EqualTo(1));
            Assert.That(replica.gameObject.activeSelf, Is.True);
            Assert.That(replica.transform.position, Is.EqualTo(args[4]));
            Assert.That(pickupType.GetProperty("ItemCount").GetValue(replica), Is.EqualTo(2));
        }
        finally
        {
            if (replica != null) Object.DestroyImmediate(replica.gameObject);
        }
    }

    [Test]
    public void DroppedPickupDoesNotCloneUnrelatedPickupComponents()
    {
        Type pickupType = Type.GetType("WorldPickup, Assembly-CSharp");
        Assert.That(pickupType, Is.Not.Null);
        GameObject template = GameObject.CreatePrimitive(PrimitiveType.Cube);
        template.AddComponent(pickupType);
        template.AddComponent<Rigidbody>();
        Component replica = null;
        try
        {
            pickupType.GetMethod("SpawnDroppedReplica").Invoke(null, new object[]
            {
                "drop-independent-test", "metal", "Metal", 1, Vector3.zero,
                100, 0, 0, 0, 0f, 0, 0, 0, 0
            });
            foreach (Object pickup in Object.FindObjectsByType(pickupType, FindObjectsInactive.Include))
            {
                if ((string)pickupType.GetProperty("PickupId").GetValue(pickup) == "drop-independent-test")
                    replica = (Component)pickup;
            }

            Assert.That(replica, Is.Not.Null);
            Assert.That(replica.GetComponent<Rigidbody>(), Is.Null);
        }
        finally
        {
            Object.DestroyImmediate(template);
            if (replica != null) Object.DestroyImmediate(replica.gameObject);
        }
    }

    [UnityTest]
    public IEnumerator PistolRangeFollowsPlayerAndGroundAtTenMeters()
    {
        Type interactionType = Type.GetType("PlayerInteraction, Assembly-CSharp");
        Type groundType = Type.GetType("UnevenGround, Assembly-CSharp");
        Assert.That(interactionType, Is.Not.Null);
        Assert.That(groundType, Is.Not.Null);

        GameObject player = new GameObject("Range test player");
        GameObject terrain = new GameObject("Range test terrain");
        GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
        Material material = null;
        try
        {
            terrain.AddComponent<MeshFilter>();
            terrain.AddComponent<MeshCollider>();
            terrain.AddComponent(groundType);
            player.transform.position = new Vector3(10000f, 10f, 10000f);
            ground.transform.position = new Vector3(10000f, 2f, 10000f);
            ground.transform.localScale = new Vector3(200f, 2f, 200f);
            Physics.SyncTransforms();

            Component interaction = player.AddComponent(interactionType);
            Shader shader = Shader.Find("Sprites/Default");
            Assert.That(shader, Is.Not.Null);
            material = new Material(shader);
            interactionType.GetField("interactionIndicatorMaterial", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(interaction, material);
            interactionType.GetMethod("CreatePistolRangeIndicator", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(interaction, null);
            interactionType.GetField("pistolRangeGround", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(interaction, ground.GetComponent<Collider>());
            MethodInfo update = interactionType.GetMethod("LateUpdate", BindingFlags.Instance | BindingFlags.NonPublic);
            player.transform.position += new Vector3(3f, 0f, 4f);
            player.transform.rotation = Quaternion.Euler(0f, 90f, 0f);
            update.Invoke(interaction, null);

            LineRenderer ring = player.GetComponentInChildren<LineRenderer>();
            Assert.That(ring, Is.Not.Null);
            Assert.That(ring.loop, Is.True);
            Assert.That(ring.startColor, Is.EqualTo(Color.green));
            Assert.That(ring.endColor, Is.EqualTo(Color.green));
            Assert.That(ring.startWidth, Is.InRange(0.001f, 0.05f));
            Assert.That(ring.endWidth, Is.EqualTo(ring.startWidth));
            for (int i = 0; i < ring.positionCount; i++)
            {
                Vector3 point = ring.GetPosition(i);
                Vector2 offset = new Vector2(point.x - player.transform.position.x, point.z - player.transform.position.z);
                Assert.That(offset.magnitude, Is.EqualTo(10f).Within(0.002f));
                Assert.That(point.y, Is.EqualTo(3.15f).Within(0.001f));
            }

            interactionType.GetMethod("OnNetworkDespawn").Invoke(interaction, null);
            yield return null;
            Assert.That(player.GetComponentInChildren<LineRenderer>(), Is.Null);
        }
        finally
        {
            Object.Destroy(player);
            Object.Destroy(terrain);
            Object.Destroy(ground);
            if (material != null) Object.Destroy(material);
        }
    }

    [UnityTest]
    public IEnumerator WorldMenuRequiresSelectedTargetAndActionRange()
    {
        Type interactionType = Type.GetType("PlayerInteraction, Assembly-CSharp");
        Type pickupType = Type.GetType("WorldPickup, Assembly-CSharp");
        Type outlineType = Type.GetType("SelectionOutline, Assembly-CSharp");
        Assert.That(interactionType, Is.Not.Null);
        Assert.That(pickupType, Is.Not.Null);
        Assert.That(outlineType, Is.Not.Null);

        GameObject player = new GameObject("Interaction test player");
        GameObject first = GameObject.CreatePrimitive(PrimitiveType.Cube);
        GameObject second = GameObject.CreatePrimitive(PrimitiveType.Cube);
        try
        {
            Component interaction = player.AddComponent(interactionType);
            first.AddComponent(pickupType);
            second.AddComponent(pickupType);
            first.transform.position = new Vector3(2.01f, 0f, 0f);
            second.transform.position = new Vector3(1f, 0f, 0f);
            MethodInfo click = interactionType.GetMethod("HandleWorldTargetClick", BindingFlags.Instance | BindingFlags.NonPublic);
            MethodInfo valid = interactionType.GetMethod("IsWorldMenuTargetValid", BindingFlags.Instance | BindingFlags.NonPublic);
            MethodInfo close = interactionType.GetMethod("CloseRadialMenu", BindingFlags.Instance | BindingFlags.NonPublic);
            FieldInfo menuOpen = interactionType.GetField("radialMenuOpen", BindingFlags.Instance | BindingFlags.NonPublic);
            PropertyInfo target = outlineType.GetProperty("Target");

            click.Invoke(interaction, new object[] { first.transform, Vector2.zero });
            Component outline = player.GetComponent(outlineType);
            Assert.That(target.GetValue(outline), Is.EqualTo(first.transform));
            Assert.That(menuOpen.GetValue(interaction), Is.EqualTo(false));

            click.Invoke(interaction, new object[] { first.transform, Vector2.zero });
            Assert.That(menuOpen.GetValue(interaction), Is.EqualTo(false), "Outside the action circle");
            first.transform.position = new Vector3(2f, 10f, 0f);
            click.Invoke(interaction, new object[] { first.transform, Vector2.zero });
            Assert.That(menuOpen.GetValue(interaction), Is.EqualTo(true), "At the action-circle boundary");
            Assert.That(valid.Invoke(interaction, null), Is.EqualTo(true));

            first.transform.position = new Vector3(2.01f, 0f, 0f);
            Assert.That(valid.Invoke(interaction, null), Is.EqualTo(false), "Moving out of range invalidates the menu");
            close.Invoke(interaction, null);
            click.Invoke(interaction, new object[] { second.transform, Vector2.zero });
            Assert.That(target.GetValue(outline), Is.EqualTo(second.transform));
            Assert.That(menuOpen.GetValue(interaction), Is.EqualTo(false), "Changing target only selects it");
            click.Invoke(interaction, new object[] { second.transform, Vector2.zero });
            Assert.That(menuOpen.GetValue(interaction), Is.EqualTo(true));
            second.SetActive(false);
            Assert.That(valid.Invoke(interaction, null), Is.EqualTo(false), "Collected targets invalidate the menu");
        }
        finally
        {
            Object.Destroy(player);
            Object.Destroy(first);
            Object.Destroy(second);
        }
        yield return null;
    }

    [UnityTest]
    public IEnumerator CraftingTerminalRequiresSelectionAndActionRange()
    {
        Type interactionType = Type.GetType("PlayerInteraction, Assembly-CSharp");
        Type terminalType = Type.GetType("CraftingTerminal, Assembly-CSharp");
        Assert.That(interactionType, Is.Not.Null);
        Assert.That(terminalType, Is.Not.Null);

        GameObject player = new GameObject("Interaction test player");
        GameObject terminal = new GameObject("Interaction test terminal");
        try
        {
            Component interaction = player.AddComponent(interactionType);
            terminal.AddComponent(terminalType);
            terminal.transform.position = new Vector3(3f, 0f, 0f);
            MethodInfo click = interactionType.GetMethod("HandleWorldTargetClick", BindingFlags.Instance | BindingFlags.NonPublic);
            FieldInfo craftingOpen = interactionType.GetField("craftingOpen", BindingFlags.Instance | BindingFlags.NonPublic);

            click.Invoke(interaction, new object[] { terminal.transform, Vector2.zero });
            click.Invoke(interaction, new object[] { terminal.transform, Vector2.zero });
            Assert.That(craftingOpen.GetValue(interaction), Is.EqualTo(false));
            terminal.transform.position = new Vector3(2f, 0f, 0f);
            click.Invoke(interaction, new object[] { terminal.transform, Vector2.zero });
            Assert.That(craftingOpen.GetValue(interaction), Is.EqualTo(true));
        }
        finally
        {
            Object.Destroy(player);
            Object.Destroy(terminal);
        }
        yield return null;
    }

    [UnityTest]
    public IEnumerator PowerCubeVendorIsSelectableAtAnyDistanceButActionsRequireRange()
    {
        Type interactionType = Type.GetType("PlayerInteraction, Assembly-CSharp");
        Type vendorType = Type.GetType("PowerCubeVendor, Assembly-CSharp");
        Assert.That(interactionType, Is.Not.Null);
        Assert.That(vendorType, Is.Not.Null);

        GameObject player = new GameObject("Vendor test player");
        GameObject vendor = new GameObject("Vendor test machine");
        GameObject cameraObject = null;
        try
        {
            Component interaction = player.AddComponent(interactionType);
            Component machine = vendor.AddComponent(vendorType);
            MethodInfo click = interactionType.GetMethod("HandleWorldTargetClick", BindingFlags.Instance | BindingFlags.NonPublic);
            MethodInfo select = interactionType.GetMethod("SelectWorldTarget", BindingFlags.Instance | BindingFlags.NonPublic);
            MethodInfo valid = interactionType.GetMethod("IsWorldMenuTargetValid", BindingFlags.Instance | BindingFlags.NonPublic);
            MethodInfo label = interactionType.GetMethod("GetActionLabel", BindingFlags.Instance | BindingFlags.NonPublic);
            FieldInfo menuOpen = interactionType.GetField("radialMenuOpen", BindingFlags.Instance | BindingFlags.NonPublic);
            FieldInfo mainCamera = interactionType.GetField("mainCamera", BindingFlags.Instance | BindingFlags.NonPublic);
            cameraObject = new GameObject("Vendor selection camera", typeof(Camera));
            Camera camera = cameraObject.GetComponent<Camera>();
            camera.orthographic = true;
            camera.pixelRect = new Rect(0f, 0f, 800f, 600f);
            camera.transform.position = new Vector3(0f, 1f, -10f);
            camera.transform.rotation = Quaternion.identity;
            mainCamera.SetValue(interaction, camera);

            vendor.transform.position = new Vector3(0f, 0f, 250f);
            Physics.SyncTransforms();
            select.Invoke(interaction, new object[] { new Vector2(400f, 300f), Vector2.zero });
            Type outlineType = Type.GetType("SelectionOutline, Assembly-CSharp");
            Assert.That(outlineType.GetProperty("Target").GetValue(player.GetComponent(outlineType)),
                Is.EqualTo(vendor.transform));
            Assert.That(vendorType.GetMethod("CanInteract").Invoke(machine, new object[] { player.transform.position }), Is.False);
            Assert.That(menuOpen.GetValue(interaction), Is.EqualTo(false));

            vendor.transform.position = new Vector3(2.01f, 0f, 0f);
            click.Invoke(interaction, new object[] { vendor.transform, Vector2.zero });
            click.Invoke(interaction, new object[] { vendor.transform, Vector2.zero });
            Assert.That(menuOpen.GetValue(interaction), Is.EqualTo(false));
            Assert.That(vendorType.GetMethod("CanInteract").Invoke(machine, new object[] { player.transform.position }), Is.False);

            vendor.transform.position = new Vector3(2f, 0f, 0f);
            click.Invoke(interaction, new object[] { vendor.transform, Vector2.zero });
            Assert.That(menuOpen.GetValue(interaction), Is.EqualTo(true));
            Assert.That(label.Invoke(interaction, new object[] { 0, -1, -1 }), Is.EqualTo("Free Power Cube"));
            Assert.That(valid.Invoke(interaction, null), Is.True);
            Assert.That(vendorType.GetMethod("CanInteract").Invoke(machine, new object[] { player.transform.position }), Is.True);

            vendor.SetActive(false);
            Assert.That(valid.Invoke(interaction, null), Is.False);
            Assert.That(vendorType.GetMethod("CanInteract").Invoke(machine, new object[] { player.transform.position }), Is.False);
        }
        finally
        {
            Object.Destroy(player);
            Object.Destroy(vendor);
            Object.Destroy(cameraObject);
        }
        yield return null;
    }

    [UnityTest]
    public IEnumerator CubeAndScaledVehicleShowAGlowingOrbThatClears()
    {
        Type outlineType = Type.GetType("SelectionOutline, Assembly-CSharp");
        Assert.That(outlineType, Is.Not.Null);
        Material template = Resources.Load<Material>("RuntimeGlow");
        Assert.That(template, Is.Not.Null);
        Assert.That(template.shader.isSupported, Is.True);

        GameObject cameraObject = new GameObject("Selection test camera");
        GameObject owner = new GameObject("Selection test owner");
        GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
        RenderTexture target = new RenderTexture(128, 128, 24);
        Texture2D pixels = new Texture2D(128, 128, TextureFormat.RGB24, false);
        Material cubeMaterial = null;
        try
        {
            const int testLayer = 30;
            cube.layer = testLayer;
            cube.transform.position = new Vector3(100f, 500f, 100f);
            Shader unlitShader = Shader.Find("Universal Render Pipeline/Unlit");
            Assert.That(unlitShader, Is.Not.Null);
            cubeMaterial = new Material(unlitShader);
            cubeMaterial.color = Color.blue;
            cube.GetComponent<Renderer>().sharedMaterial = cubeMaterial;

            Camera camera = cameraObject.AddComponent<Camera>();
            camera.transform.position = cube.transform.position + new Vector3(0f, 0f, -10f);
            camera.orthographic = true;
            camera.orthographicSize = 3f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.black;
            camera.cullingMask = 1 << testLayer;
            camera.targetTexture = target;

            Component outline = owner.AddComponent(outlineType);
            var setTarget = outlineType.GetMethod("SetTarget");
            Assert.That(setTarget, Is.Not.Null);
            setTarget.Invoke(outline, new object[] { cube.transform });
            yield return new WaitForEndOfFrame();
            Assert.That(CountYellowPixels(target, pixels), Is.GreaterThan(0), "Front-facing cube");

            cube.transform.localScale = new Vector3(1f, 1f, 4f);
            cube.transform.rotation = Quaternion.Euler(15f, 30f, 0f);
            yield return new WaitForEndOfFrame();
            Assert.That(CountYellowPixels(target, pixels), Is.GreaterThan(0), "Scaled, rotated vehicle");

            setTarget.Invoke(outline, new object[] { null });
            yield return new WaitForEndOfFrame();
            Assert.That(CountYellowPixels(target, pixels), Is.Zero, "Deselected object");
        }
        finally
        {
            cameraObject.GetComponent<Camera>().targetTexture = null;
            Object.Destroy(cameraObject);
            Object.Destroy(owner);
            Object.Destroy(cube);
            Object.Destroy(cubeMaterial);
            Object.Destroy(pixels);
            target.Release();
            Object.Destroy(target);
        }
    }

    private static int CountYellowPixels(RenderTexture target, Texture2D pixels)
    {
        RenderTexture previous = RenderTexture.active;
        RenderTexture.active = target;
        pixels.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
        pixels.Apply();
        RenderTexture.active = previous;

        int count = 0;
        foreach (Color pixel in pixels.GetPixels())
        {
            if (pixel.r > 0.7f && pixel.g > 0.6f && pixel.b < 0.3f) count++;
        }
        return count;
    }
}
