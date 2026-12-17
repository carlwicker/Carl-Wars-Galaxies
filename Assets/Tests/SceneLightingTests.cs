using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

public class SceneLightingTests
{
    [UnityTest]
    public IEnumerator CoronetRainFollowsWindAndStopsIndoors()
    {
        yield return SceneManager.LoadSceneAsync("Coronet", LoadSceneMode.Additive);
        Scene scene = SceneManager.GetSceneAt(SceneManager.sceneCount - 1);
        yield return null;
        GameObject target = null;
        try
        {
            GameObject[] roots = scene.GetRootGameObjects();
            GameObject weatherObject = Array.Find(roots, item => item.name == "Coronet Weather");
            Assert.That(weatherObject, Is.Not.Null);
            Component weather = weatherObject.GetComponent("CoronetWeather");
            Type weatherType = weather.GetType();
            MethodInfo updateWeather = weatherType.GetMethod("UpdateWeather", BindingFlags.Instance | BindingFlags.NonPublic);
            MethodInfo isRaining = weatherType.GetMethod("IsRainingAtTime", BindingFlags.Static | BindingFlags.NonPublic);
            MethodInfo windAtTime = weatherType.GetMethod("WindAtTime", BindingFlags.Static | BindingFlags.NonPublic);
            ParticleSystem rain = weatherObject.GetComponentInChildren<ParticleSystem>();
            Assert.That(rain, Is.Not.Null);
            Assert.That(rain.main.simulationSpace, Is.EqualTo(ParticleSystemSimulationSpace.World));
            Assert.That(rain.collision.enabled, Is.True);
            Assert.That(rain.collision.type, Is.EqualTo(ParticleSystemCollisionType.World));
            Assert.That(rain.GetComponent<ParticleSystemRenderer>().renderMode, Is.EqualTo(ParticleSystemRenderMode.Stretch));

            Assert.That(isRaining.Invoke(null, new object[] { 0d }), Is.EqualTo(true));
            Assert.That(isRaining.Invoke(null, new object[] { 75d }), Is.EqualTo(false));
            Assert.That(isRaining.Invoke(null, new object[] { 180d }), Is.EqualTo(true));
            Assert.That(((Vector3)windAtTime.Invoke(null, new object[] { 0d })).magnitude, Is.EqualTo(0f));
            Vector3 wind = (Vector3)windAtTime.Invoke(null, new object[] { 20d });
            Assert.That(wind.magnitude, Is.GreaterThan(1f));
            Assert.That(((Vector3)windAtTime.Invoke(null, new object[] { 70d })).magnitude, Is.EqualTo(0f));

            GameObject rig = Array.Find(roots, item => item.name == "CameraRig");
            Component cameraFollow = rig.GetComponent("CameraFollow");
            MethodInfo setTarget = cameraFollow.GetType().GetMethod("SetTarget");
            target = new GameObject("Weather test target");
            target.transform.position = new Vector3(10000f, 10f, 10000f);
            setTarget.Invoke(cameraFollow, new object[] { target.transform });
            updateWeather.Invoke(weather, new object[] { 20d });
            Assert.That(rain.emission.enabled, Is.True);
            Assert.That(rain.transform.position, Is.EqualTo(target.transform.position + Vector3.up * 22f));
            Assert.That(rain.velocityOverLifetime.x.constant, Is.EqualTo(wind.x).Within(0.001f));
            Assert.That(rain.velocityOverLifetime.z.constant, Is.EqualTo(wind.z).Within(0.001f));
            Assert.That(rain.velocityOverLifetime.y.constant, Is.LessThan(0f));
            updateWeather.Invoke(weather, new object[] { 70d });
            Assert.That(rain.emission.enabled, Is.True);
            Assert.That(rain.velocityOverLifetime.x.constant, Is.Zero);
            Assert.That(rain.velocityOverLifetime.z.constant, Is.Zero);
            updateWeather.Invoke(weather, new object[] { 80d });
            Assert.That(rain.emission.enabled, Is.False);

            GameObject row = Array.Find(roots, item => item.name == "Northern Town City Buildings");
            Assert.That(row, Is.Not.Null);
            rain.Emit(1);
            Assert.That(rain.particleCount, Is.GreaterThan(0));
            target.transform.position = row.transform.GetChild(0).TransformPoint(new Vector3(0f, 1f, 0f));
            updateWeather.Invoke(weather, new object[] { 20d });
            Assert.That(rain.emission.enabled, Is.False, "Rain should not appear inside a building.");
            Assert.That(rain.particleCount, Is.Zero);
            target.transform.position = new Vector3(10000f, 10f, 10000f);
            updateWeather.Invoke(weather, new object[] { 20d });
            Assert.That(rain.emission.enabled, Is.True, "Rain should resume outside.");
            setTarget.Invoke(cameraFollow, new object[] { null });
        }
        finally
        {
            if (target != null) Object.Destroy(target);
            SceneManager.UnloadSceneAsync(scene);
        }
    }

    [UnityTest]
    public IEnumerator GroundIsFlatAcrossStarportAndShuttleportFootprints()
    {
        yield return SceneManager.LoadSceneAsync("Coronet", LoadSceneMode.Additive);
        Scene scene = SceneManager.GetSceneAt(SceneManager.sceneCount - 1);
        yield return null;
        try
        {
            GameObject[] roots = scene.GetRootGameObjects();
            GameObject ground = Array.Find(roots, item => item.name == "Ground Plane");
            Assert.That(ground, Is.Not.Null);
            Collider terrain = ground.GetComponent<Collider>();
            Assert.That(terrain, Is.Not.Null);
            float expectedHeight = ground.transform.TransformPoint(Vector3.zero).y;
            var areas = new[]
            {
                (name: "Starport", bounds: Rect.MinMaxRect(-58f, -54f, 58f, 73f)),
                (name: "North Shuttleport", bounds: Rect.MinMaxRect(-8.5f, -20f, 8.5f, 8.5f)),
                (name: "South Shuttleport", bounds: Rect.MinMaxRect(-8.5f, -20f, 8.5f, 8.5f))
            };
            foreach (var area in areas)
            {
                GameObject port = Array.Find(roots, item => item.name == area.name);
                Assert.That(port, Is.Not.Null);
                for (int x = 0; x <= 10; x++)
                for (int z = 0; z <= 10; z++)
                {
                    Vector3 point = port.transform.TransformPoint(
                        Mathf.Lerp(area.bounds.xMin, area.bounds.xMax, x / 10f), 0f,
                        Mathf.Lerp(area.bounds.yMin, area.bounds.yMax, z / 10f));
                    Assert.That(terrain.Raycast(new Ray(point + Vector3.up * 100f, Vector3.down),
                        out RaycastHit hit, 200f), Is.True, area.name);
                    Assert.That(hit.point.y, Is.EqualTo(expectedHeight).Within(0.001f), area.name);
                }
            }

            bool unevenOutsidePorts = false;
            for (int x = 150; x <= 250 && !unevenOutsidePorts; x += 10)
            {
                Vector3 point = new Vector3(x, expectedHeight + 100f, -320f);
                Assert.That(terrain.Raycast(new Ray(point, Vector3.down), out RaycastHit hit, 200f), Is.True);
                unevenOutsidePorts |= Mathf.Abs(hit.point.y - expectedHeight) > 0.01f;
            }
            Assert.That(unevenOutsidePorts, Is.True);
        }
        finally
        {
            SceneManager.UnloadSceneAsync(scene);
        }
    }

    [Test]
    public void CharacterProfileRoundTripsAndTruncatesUtf8Safely()
    {
        Type profile = Type.GetType("CharacterLoginManager, Assembly-CSharp");
        bool hadName = PlayerPrefs.HasKey("CharacterName");
        bool hadRace = PlayerPrefs.HasKey("CharacterRace");
        string oldName = PlayerPrefs.GetString("CharacterName");
        string oldRace = PlayerPrefs.GetString("CharacterRace");
        string localName = (string)profile.GetField("LocalCharacterName").GetValue(null);
        string localRace = (string)profile.GetField("LocalCharacterRace").GetValue(null);
        try
        {
            profile.GetMethod("Save").Invoke(null, new object[] { "  " + new string('A', 28) + "\U0001F680  ", "Wookiee" });
            profile.GetField("LocalCharacterName").SetValue(null, "changed");
            profile.GetField("LocalCharacterRace").SetValue(null, "Human");
            profile.GetMethod("Load").Invoke(null, null);
            Assert.That(profile.GetField("LocalCharacterName").GetValue(null), Is.EqualTo(new string('A', 28)));
            Assert.That(profile.GetField("LocalCharacterRace").GetValue(null), Is.EqualTo("Wookiee"));
            profile.GetMethod("Save").Invoke(null, new object[] { "   ", "Human" });
            Assert.That(profile.GetField("LocalCharacterName").GetValue(null), Is.EqualTo("Citizen"));
        }
        finally
        {
            if (hadName) PlayerPrefs.SetString("CharacterName", oldName);
            else PlayerPrefs.DeleteKey("CharacterName");
            if (hadRace) PlayerPrefs.SetString("CharacterRace", oldRace);
            else PlayerPrefs.DeleteKey("CharacterRace");
            PlayerPrefs.Save();
            profile.GetField("LocalCharacterName").SetValue(null, localName);
            profile.GetField("LocalCharacterRace").SetValue(null, localRace);
        }
    }

    [UnityTest]
    public IEnumerator CoronetIncludesHousingTerminal()
    {
        yield return SceneManager.LoadSceneAsync("Coronet", LoadSceneMode.Additive);
        Scene scene = SceneManager.GetSceneAt(SceneManager.sceneCount - 1);
        yield return null;
        try
        {
            GameObject terminal = Array.Find(scene.GetRootGameObjects(), item => item.name == "Housing Terminal");
            Assert.That(terminal, Is.Not.Null);
            Assert.That(terminal.GetComponent("HousingTerminal"), Is.Not.Null);
            Component nameplate = terminal.transform.Find("Housing terminal nameplate").GetComponent("TextMeshPro");
            Assert.That(nameplate.GetType().GetProperty("text").GetValue(nameplate),
                Is.EqualTo("Housing Terminal"));
            Transform lightCube = terminal.transform.Find("Housing terminal light cube");
            Assert.That(lightCube, Is.Not.Null);
            Type flickerType = Type.GetType("TerminalLightFlicker, Assembly-CSharp");
            Assert.That(flickerType, Is.Not.Null);
            Assert.That(lightCube.GetComponent(flickerType), Is.Not.Null);
            Type housingType = terminal.GetComponent("HousingTerminal").GetType();
            MethodInfo deedPrice = housingType.GetMethod("GetDeedPrice");
            MethodInfo dailyMaintenance = housingType.GetMethod("GetDailyMaintenance");
            Assert.That(deedPrice.Invoke(null, new object[] { 0 }), Is.Zero);
            Assert.That(deedPrice.Invoke(null, new object[] { 1 }), Is.Zero);
            Assert.That(deedPrice.Invoke(null, new object[] { 2 }), Is.Zero);
            Assert.That(dailyMaintenance.Invoke(null, new object[] { 0 }), Is.EqualTo(100));
            Assert.That(dailyMaintenance.Invoke(null, new object[] { 1 }), Is.EqualTo(250));
            Assert.That(dailyMaintenance.Invoke(null, new object[] { 2 }), Is.EqualTo(500));
        }
        finally
        {
            SceneManager.UnloadSceneAsync(scene);
        }
    }

    [UnityTest]
    public IEnumerator StarportCreatesFlashingLandingMarkersAndWalkingNpcs()
    {
        yield return SceneManager.LoadSceneAsync("Coronet", LoadSceneMode.Additive);
        Scene scene = SceneManager.GetSceneAt(SceneManager.sceneCount - 1);
        yield return null;
        try
        {
            GameObject starport = Array.Find(scene.GetRootGameObjects(), item => item.name == "Starport");
            Assert.That(starport, Is.Not.Null);
            GameObject groundObject = Array.Find(scene.GetRootGameObjects(), item => item.name == "Ground Plane");
            Assert.That(groundObject, Is.Not.Null);
            Collider ground = groundObject.GetComponent<Collider>();
            Assert.That(ground, Is.Not.Null);
            float worldGroundHeight = groundObject.transform.TransformPoint(Vector3.zero).y;
            Assert.That(starport.transform.Find("Starport Ground Tile"), Is.Null);
            Mesh groundMesh = groundObject.GetComponent<MeshFilter>().sharedMesh;
            int flatVertexCount = 0;
            foreach (Vector3 vertex in groundMesh.vertices)
            {
                flatVertexCount++;
                Assert.That(vertex.y, Is.EqualTo(0f).Within(0.0001f),
                    "The entire scene ground plane should be flat.");
            }
            Assert.That(flatVertexCount, Is.EqualTo(groundMesh.vertexCount));
            Transform standardTerminal = starport.transform.Find("Starport Terminal");
            Assert.That(standardTerminal, Is.Not.Null);
            Component terminalNameplate = standardTerminal.Find("Garage terminal nameplate")
                .GetComponent("TextMeshPro");
            Assert.That(terminalNameplate, Is.Not.Null);
            Assert.That(terminalNameplate.GetType().GetProperty("text").GetValue(terminalNameplate),
                Is.EqualTo("Starport Terminal"));
            Type environmentType = Type.GetType("StarportEnvironment, Assembly-CSharp");
            string[] ids = { "starship_scout", "starship_freighter", "starship_interceptor", "starship_destroyer" };
            Vector2[] sizes = { new Vector2(4f, 8f), new Vector2(8f, 12f), new Vector2(5f, 7f), new Vector2(20f, 80f) };
            var footprints = new System.Collections.Generic.List<Rect>();
            for (int i = 0; i < ids.Length; i++)
            for (int number = 1; number <= 3; number++)
            {
                Transform pad = starport.transform.Find($"{ids[i]} Landing Pad {number}");
                Assert.That(pad, Is.Not.Null);
                Bounds bounds = pad.GetComponent<MeshFilter>().sharedMesh.bounds;
                Vector3 scaledSize = Vector3.Scale(bounds.size, pad.lossyScale);
                Assert.That(scaledSize.x, Is.EqualTo(sizes[i].x + 5f).Within(0.01f));
                Assert.That(scaledSize.y, Is.EqualTo(0.25f).Within(0.01f));
                Assert.That(scaledSize.z, Is.EqualTo(sizes[i].y + 5f).Within(0.01f));
                for (int x = -1; x <= 1; x++)
                for (int z = -1; z <= 1; z++)
                {
                    Vector3 corner = pad.TransformPoint(bounds.center
                        + new Vector3(x * bounds.extents.x, 0f, z * bounds.extents.z));
                    Assert.That(ground.Raycast(new Ray(corner + Vector3.up * 100f, Vector3.down),
                        out RaycastHit groundHit, 200f), Is.True);
                    Assert.That(groundHit.point.y, Is.EqualTo(worldGroundHeight).Within(0.01f));
                }
                Vector3 worldCenter = pad.TransformPoint(bounds.center);
                Rect footprint = new Rect(worldCenter.x - scaledSize.x * 0.5f,
                    worldCenter.z - scaledSize.z * 0.5f, scaledSize.x, scaledSize.z);
                foreach (Rect other in footprints) Assert.That(footprint.Overlaps(other), Is.False);
                footprints.Add(footprint);
                Assert.That(pad.childCount, Is.EqualTo(4));
                int corners = 0;
                foreach (Transform lamp in pad)
                {
                    Light light = lamp.GetComponent<Light>();
                    Assert.That(light, Is.Not.Null);
                    Assert.That(light.color, Is.EqualTo(Color.white));
                    Assert.That(lamp.GetComponent<Collider>(), Is.Null);
                    Vector3 offset = lamp.localPosition - bounds.center;
                    Assert.That(Mathf.Abs(offset.x) + lamp.localScale.x * 0.5f,
                        Is.EqualTo(bounds.extents.x).Within(0.01f));
                    Assert.That(Mathf.Abs(offset.z) + lamp.localScale.z * 0.5f,
                        Is.EqualTo(bounds.extents.z).Within(0.01f));
                    Assert.That(lamp.position.y,
                        Is.EqualTo(pad.position.y + scaledSize.y * 0.5f + 0.125f).Within(0.01f));
                    int corner = (offset.x > 0f ? 2 : 0) + (offset.z > 0f ? 1 : 0);
                    corners |= 1 << corner;
                }
                Assert.That(corners, Is.EqualTo(15));
                Transform terminal = starport.transform.Find($"{ids[i]} Pad {number} Ship Terminal");
                Assert.That(terminal, Is.Not.Null);
                Assert.That(terminal.localScale, Is.EqualTo(standardTerminal.localScale));
                Assert.That(Quaternion.Angle(terminal.localRotation, Quaternion.Euler(0f, 90f, 0f)),
                    Is.LessThan(0.01f));
                Assert.That(terminal.GetComponent<Collider>(), Is.Not.Null);
                Type markerType = Type.GetType("PadTerminalMarker, Assembly-CSharp");
                Component marker = terminal.GetComponent(markerType);
                Assert.That(marker, Is.Not.Null);
                Assert.That(markerType.GetProperty("PadIndex").GetValue(marker), Is.EqualTo(i * 3 + number - 1));
                Vector3 terminalLocal = starport.transform.InverseTransformPoint(terminal.position);
                Assert.That(terminalLocal.x - terminal.localScale.z * 0.5f, Is.GreaterThan(bounds.max.x));
                Transform terminalLight = starport.transform.Find($"{ids[i]} Pad {number} terminal light cube");
                Assert.That(terminalLight, Is.Not.Null);
                Assert.That(terminalLight.position.x, Is.EqualTo(terminal.position.x).Within(0.001f));
                Assert.That(terminalLight.position.z, Is.EqualTo(terminal.position.z).Within(0.001f));
                Assert.That(terminalLight.position.y, Is.GreaterThan(terminal.position.y + 1f));
                Assert.That(terminalLight.GetComponent<Collider>().isTrigger, Is.True);
                Assert.That(terminalLight.GetComponent("TerminalCombatTarget"), Is.Not.Null);
                Assert.That(terminal.GetComponent("TerminalCombatTarget"), Is.Not.Null);
                AssertSharedTerminalIntegrity(terminal, terminalLight);
                Light lightCube = terminalLight.GetComponent<Light>();
                Assert.That(lightCube, Is.Not.Null);
                Assert.That(lightCube.enabled, Is.True);
                Assert.That(terminalLight.GetComponent<Renderer>().sharedMaterial.GetColor("_EmissionColor").maxColorComponent,
                    Is.GreaterThan(1f));
                Transform padNameplate = terminal.Find("Pad terminal nameplate");
                AssertNameplateAboveLight(padNameplate, terminalLight);
                Component padNameplateText = padNameplate.GetComponent("TextMeshPro");
                Assert.That(padNameplateText.GetType().GetProperty("text").GetValue(padNameplateText),
                    Is.EqualTo("Starship Storage Terminal"));
            }
            Assert.That(footprints.Count, Is.EqualTo(12));
            Component environment = starport.GetComponent(environmentType);
            environmentType.GetMethod("ClearPadOccupancy", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(environment, null);
            MethodInfo refresh = environmentType.GetMethod("RefreshLandingStrobes",
                BindingFlags.Instance | BindingFlags.NonPublic);
            foreach (double time in new[] { 0d, 0.3d, 0.4d })
            {
                refresh.Invoke(environment, new object[] { time });
                foreach (string id in ids)
                for (int number = 1; number <= 3; number++)
                    AssertPadLights(starport.transform.Find($"{id} Landing Pad {number}"), time != 0.3d);
            }
            GameObject referenceCapsule = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            Mesh capsuleMesh = referenceCapsule.GetComponent<MeshFilter>().sharedMesh;
            Object.Destroy(referenceCapsule);
            for (int i = 1; i <= 4; i++)
            {
                Transform npc = starport.transform.Find($"Starport NPC {i}");
                Assert.That(npc, Is.Not.Null);
                Transform body = npc.Find("Body");
                Assert.That(body, Is.Not.Null);
                Assert.That(body.GetComponent<MeshFilter>().sharedMesh, Is.EqualTo(capsuleMesh));
                Assert.That(body.localPosition, Is.EqualTo(Vector3.up));
                Assert.That(body.localScale, Is.EqualTo(Vector3.one));
                Collider npcCollider = npc.GetComponent<Collider>();
                Assert.That(npcCollider, Is.Not.Null);
                Assert.That(npcCollider.isTrigger, Is.True);
            }
            Type type = Type.GetType("StarportEnvironment, Assembly-CSharp");
            MethodInfo position = type.GetMethod("NpcPosition", BindingFlags.Static | BindingFlags.NonPublic);
            Vector3 start = (Vector3)position.Invoke(null, new object[] { 0, 0d });
            Vector3 later = (Vector3)position.Invoke(null, new object[] { 0, 10d });
            Assert.That(Vector3.Distance(start, later), Is.GreaterThan(1f));
        }
        finally
        {
            SceneManager.UnloadSceneAsync(scene);
        }
    }

    [UnityTest]
    public IEnumerator StarportVehicleGarageProvidesClearRechargeAndSpawnArea()
    {
        yield return SceneManager.LoadSceneAsync("Coronet", LoadSceneMode.Additive);
        Scene scene = SceneManager.GetSceneAt(SceneManager.sceneCount - 1);
        yield return null;
        GameObject vehicle = new GameObject("Recharge footprint test");
        try
        {
            GameObject[] roots = scene.GetRootGameObjects();
            GameObject garage = Array.Find(roots, item => item.name == "Starport Vehicle Garage");
            GameObject originalGarage = Array.Find(roots, item => item.name == "Vehicle Garage");
            GameObject starport = Array.Find(roots, item => item.name == "Starport");
            GameObject ground = Array.Find(roots, item => item.name == "Ground Plane");
            Assert.That(garage, Is.Not.Null);
            Assert.That(originalGarage, Is.Not.Null);
            Assert.That(starport, Is.Not.Null);
            Assert.That(ground, Is.Not.Null);

            Type garageType = Type.GetType("GarageTerminal, Assembly-CSharp");
            Component terminal = garage.GetComponent(garageType);
            BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic;
            Assert.That(garageType.GetField("vehiclePrefab", fields).GetValue(terminal), Is.Not.Null);
            Assert.That(garageType.GetField("restoreSavedVehicles", fields).GetValue(terminal), Is.False);
            Assert.That(garageType.GetField("restoreSavedVehicles", fields)
                .GetValue(originalGarage.GetComponent(garageType)), Is.True);
            Assert.That(garage.transform.Find("Delivery Mission Terminal"), Is.Null);
            Transform garageTerminal = garage.transform.Find("Vehicle spawn terminal");
            Assert.That(garageTerminal, Is.Not.Null);
            Transform garageNameplate = garageTerminal.Find("Garage terminal nameplate");
            Component garageNameplateText = garageNameplate.GetComponent("TextMeshPro");
            Assert.That(garageNameplateText.GetType().GetProperty("text").GetValue(garageNameplateText),
                Is.EqualTo("Vehicle Garage Terminal"));
            Vector3 terminalPosition = (Vector3)garageType.GetProperty("TerminalPosition").GetValue(terminal);
            Assert.That((bool)garageType.GetMethod("CanInteract").Invoke(terminal, new object[] { terminalPosition }), Is.True);

            Transform tile = garage.transform.Find("Blue garage tile");
            Assert.That(tile, Is.Not.Null);
            Bounds bounds = tile.GetComponent<Renderer>().bounds;
            Assert.That(bounds.size.x, Is.EqualTo(15f).Within(0.01f));
            Assert.That(bounds.size.z, Is.EqualTo(25f).Within(0.01f));
            Bounds originalBounds = originalGarage.transform.Find("Blue garage tile").GetComponent<Renderer>().bounds;
            Assert.That(originalBounds.size.x, Is.EqualTo(bounds.size.x).Within(0.01f));
            Assert.That(originalBounds.size.z, Is.EqualTo(bounds.size.z).Within(0.01f));
            Type loaderType = Type.GetType("VehicleAssetLoader, Assembly-CSharp");
            MethodInfo getAsset = loaderType.GetMethod("TryGetVehicleAsset");
            foreach (string id in (string[])garageType.GetField("VehicleAssets").GetValue(null))
            {
                object[] args = { id, null };
                Assert.That((bool)getAsset.Invoke(null, args), Is.True, id);
                object dimensions = args[1].GetType().GetField("dimensions").GetValue(args[1]);
                int width = (int)dimensions.GetType().GetField("width").GetValue(dimensions);
                int length = (int)dimensions.GetType().GetField("length").GetValue(dimensions);
                Assert.That((bounds.size.x - width) * 0.5f, Is.GreaterThanOrEqualTo(4.99f), id);
                Assert.That((bounds.size.z - length) * 0.5f, Is.GreaterThanOrEqualTo(4.99f), id);
            }
            Rect footprint = Rect.MinMaxRect(bounds.min.x, bounds.min.z, bounds.max.x, bounds.max.z);
            foreach (string asset in new[] { "starship_scout", "starship_freighter", "starship_interceptor", "starship_destroyer" })
            for (int i = 1; i <= 3; i++)
            {
                Bounds pad = starport.transform.Find($"{asset} Landing Pad {i}").GetComponent<Renderer>().bounds;
                Assert.That(footprint.Overlaps(Rect.MinMaxRect(pad.min.x, pad.min.z, pad.max.x, pad.max.z)), Is.False);
            }

            Assert.That(ground.GetComponent<Collider>().Raycast(
                new Ray(garage.transform.position + Vector3.up * 100f, Vector3.down), out RaycastHit hit, 200f), Is.True);
            vehicle.transform.position = hit.point;
            MethodInfo contains = garageType.GetMethod("ContainsVehicle");
            Vector3Int largest = new Vector3Int(5, 5, 15);
            foreach (Vector3 direction in new[] { Vector3.right, Vector3.left, Vector3.forward, Vector3.back })
            {
                vehicle.transform.position = hit.point + direction * 5f;
                Assert.That((bool)contains.Invoke(terminal, new object[] { vehicle.transform, largest }), Is.True);
                vehicle.transform.position = hit.point + direction * 5.01f;
                Assert.That((bool)contains.Invoke(terminal, new object[] { vehicle.transform, largest }), Is.False);
            }

            Physics.SyncTransforms();
            foreach (Collider obstacle in Physics.OverlapBox(hit.point + Vector3.up * 2.5f,
                new Vector3(2.5f, 2.5f, 7.5f), Quaternion.identity,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                Assert.That(obstacle, Is.EqualTo(ground.GetComponent<Collider>()), obstacle.name);

            vehicle.transform.position = hit.point;
            Type vehicleType = Type.GetType("Vehicle, Assembly-CSharp");
            Component groundVehicle = vehicle.AddComponent(vehicleType);
            MethodInfo apply = loaderType.GetMethod("ApplyAssetToVehicle", new[] { vehicleType, typeof(string) });
            MethodInfo canRecharge = vehicleType.GetMethod("CanRechargeAt", fields);
            apply.Invoke(null, new object[] { groundVehicle, "m68" });
            Assert.That((bool)canRecharge.Invoke(groundVehicle, new[] { terminal }), Is.True);
            apply.Invoke(null, new object[] { groundVehicle, "starship_scout" });
            Assert.That((bool)canRecharge.Invoke(groundVehicle, new[] { terminal }), Is.False);
        }
        finally
        {
            Object.Destroy(vehicle);
            SceneManager.UnloadSceneAsync(scene);
        }
    }

    [UnityTest]
    public IEnumerator StarportStrobesWarnForVehiclesAndShipsWithoutClearance()
    {
        yield return SceneManager.LoadSceneAsync("Coronet", LoadSceneMode.Additive);
        Scene scene = SceneManager.GetSceneAt(SceneManager.sceneCount - 1);
        yield return null;
        GameObject shipObject = null;
        try
        {
            GameObject starport = Array.Find(scene.GetRootGameObjects(), item => item.name == "Starport");
            Type environmentType = Type.GetType("StarportEnvironment, Assembly-CSharp");
            Component environment = starport.GetComponent(environmentType);
            MethodInfo clear = environmentType.GetMethod("ClearPadOccupancy", BindingFlags.Instance | BindingFlags.NonPublic);
            MethodInfo mark = environmentType.GetMethod("MarkVehicle", BindingFlags.Instance | BindingFlags.NonPublic);
            MethodInfo refresh = environmentType.GetMethod("RefreshLandingStrobes", BindingFlags.Instance | BindingFlags.NonPublic);
            MethodInfo setClearance = environmentType.GetMethod("SetPadClearance", BindingFlags.Instance | BindingFlags.NonPublic);
            Transform first = starport.transform.Find("starship_scout Landing Pad 1");
            Transform second = starport.transform.Find("starship_scout Landing Pad 2");
            Vector3 firstCenter = first.TransformPoint(first.GetComponent<MeshFilter>().sharedMesh.bounds.center);
            Vector3 secondCenter = second.TransformPoint(second.GetComponent<MeshFilter>().sharedMesh.bounds.center);
            shipObject = new GameObject("Starport strobe test ship");
            Type vehicleType = Type.GetType("Vehicle, Assembly-CSharp");
            Component ship = shipObject.AddComponent(vehicleType);
            ((Behaviour)ship).enabled = false;
            object ready = vehicleType.GetField("ready", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(ship);
            ready.GetType().GetProperty("Value").SetValue(ready, true);
            FieldInfo starship = vehicleType.GetField("isStarship", BindingFlags.Instance | BindingFlags.NonPublic);
            starship.SetValue(ship, true);
            shipObject.transform.position = firstCenter + Vector3.up * 300f;
            clear.Invoke(environment, null);
            mark.Invoke(environment, new object[] { ship });
            refresh.Invoke(environment, new object[] { 0d });
            AssertPadLights(first, true, Color.red);
            AssertPadLights(second, true);
            refresh.Invoke(environment, new object[] { 0.3d });
            AssertPadLights(first, false, Color.red);
            refresh.Invoke(environment, new object[] { 0.4d });
            AssertPadLights(first, true, Color.red);
            setClearance.Invoke(environment, new object[] { 0, true });
            refresh.Invoke(environment, new object[] { 0.4d });
            AssertPadLights(first, true, Color.red);
            Assert.That(first.GetComponent<Renderer>().sharedMaterial.GetColor("_EmissionColor"), Is.EqualTo(Color.black));
            clear.Invoke(environment, null);
            refresh.Invoke(environment, new object[] { 0.3d });
            AssertPadLights(first, false, Color.green);
            refresh.Invoke(environment, new object[] { 0.4d });
            AssertPadLights(first, true, Color.green);
            mark.Invoke(environment, new object[] { ship });
            setClearance.Invoke(environment, new object[] { 0, false });
            refresh.Invoke(environment, new object[] { 0.4d });
            AssertPadLights(first, true, Color.red);
            shipObject.transform.position = secondCenter;
            clear.Invoke(environment, null);
            mark.Invoke(environment, new object[] { ship });
            refresh.Invoke(environment, new object[] { 0.4d });
            AssertPadLights(first, true);
            AssertPadLights(second, true, Color.red);
            starship.SetValue(ship, false);
            clear.Invoke(environment, null);
            mark.Invoke(environment, new object[] { ship });
            refresh.Invoke(environment, new object[] { 0.4d });
            AssertPadLights(second, true, Color.red);
            setClearance.Invoke(environment, new object[] { 1, true });
            refresh.Invoke(environment, new object[] { 0.3d });
            AssertPadLights(second, false, Color.red);
            refresh.Invoke(environment, new object[] { 0.4d });
            AssertPadLights(second, true, Color.red);
            shipObject.transform.position = secondCenter + Vector3.right * 100f;
            clear.Invoke(environment, null);
            mark.Invoke(environment, new object[] { ship });
            refresh.Invoke(environment, new object[] { 0.4d });
            AssertPadLights(second, true, Color.green);
            setClearance.Invoke(environment, new object[] { 1, false });
            refresh.Invoke(environment, new object[] { 0.4d });
            AssertPadLights(second, true);
        }
        finally
        {
            if (shipObject != null) Object.Destroy(shipObject);
            SceneManager.UnloadSceneAsync(scene);
        }
    }

    private static void AssertPadLights(Transform pad, bool lit)
    {
        AssertPadLights(pad, lit, Color.white);
    }

    private static void AssertPadLights(Transform pad, bool lit, Color color)
    {
        foreach (Transform lamp in pad)
        {
            Assert.That(lamp.GetComponent<Light>().enabled, Is.EqualTo(lit));
            Assert.That(lamp.GetComponent<Light>().color, Is.EqualTo(color));
            Color emission = lamp.GetComponent<Renderer>().sharedMaterial.GetColor("_EmissionColor");
            Assert.That(emission, Is.EqualTo(lit ? color * 8f : Color.black));
        }
    }

    [Test]
    public void LandingClearanceExpiresOnlyBeforeLandingAndReleasesAfterDeparture()
    {
        Type type = Type.GetType("GarageTerminal, Assembly-CSharp");
        MethodInfo release = type.GetMethod("ShouldReleaseClearance", BindingFlags.Static | BindingFlags.NonPublic);
        object[] state = { true, false, false, 119d, 120d, false };
        Assert.That((bool)release.Invoke(null, state), Is.False);
        state[3] = 120d;
        Assert.That((bool)release.Invoke(null, state), Is.True);

        state[1] = true;
        state[2] = true;
        Assert.That((bool)release.Invoke(null, state), Is.False);
        Assert.That(state[5], Is.True);
        state[2] = false;
        state[3] = 500d;
        Assert.That((bool)release.Invoke(null, state), Is.False);
        state[1] = false;
        Assert.That((bool)release.Invoke(null, state), Is.True);
        state[0] = false;
        state[1] = true;
        Assert.That((bool)release.Invoke(null, state), Is.True);
    }

    [Test]
    public void UnauthorizedStayUsesContinuousFiveSecondIntervalsAndRetriesFailures()
    {
        Type tracker = Type.GetType("LandingPenaltyTracker, Assembly-CSharp");
        BindingFlags flags = BindingFlags.Static | BindingFlags.NonPublic;
        MethodInfo getStay = tracker.GetMethod("GetUnauthorizedStay", flags);
        MethodInfo penalty = tracker.GetMethod("GetLandingPenalty", flags);
        MethodInfo record = tracker.GetMethod("RecordLandingPenalty", flags);
        object stay = getStay.Invoke(null, new object[] { null, null, 0, "pilot", 100d });
        Type stayType = stay.GetType();
        FieldInfo nextPenalty = stayType.GetField("NextPenalty");
        FieldInfo nextAttempt = stayType.GetField("NextAttempt");
        Assert.That(nextPenalty.GetValue(stay), Is.EqualTo(105d));
        Assert.That(penalty.Invoke(null, new object[] { 104.99d, nextPenalty.GetValue(stay), 0d, true, true }).ToString(), Is.EqualTo("None"));
        Assert.That(penalty.Invoke(null, new object[] { 105d, nextPenalty.GetValue(stay), 0d, true, true }).ToString(), Is.EqualTo("Fine"));
        Assert.That(penalty.Invoke(null, new object[] { 105d, nextPenalty.GetValue(stay), 0d, false, false }).ToString(), Is.EqualTo("Damage"));
        Assert.That(penalty.Invoke(null, new object[] { 105d, nextPenalty.GetValue(stay), 0d, true, false }).ToString(), Is.EqualTo("None"));
        Assert.That(getStay.Invoke(null, new object[] { stay, null, 0, "pilot", 105d }), Is.SameAs(stay));
        record.Invoke(null, new object[] { stay, 105d, true });
        Assert.That(nextPenalty.GetValue(stay), Is.EqualTo(110d));
        record.Invoke(null, new object[] { stay, 110d, false });
        Assert.That(nextPenalty.GetValue(stay), Is.EqualTo(110d));
        Assert.That(penalty.Invoke(null, new object[] { 110.5d, nextPenalty.GetValue(stay), nextAttempt.GetValue(stay), true, true }).ToString(), Is.EqualTo("None"));
        Assert.That(penalty.Invoke(null, new object[] { 111d, nextPenalty.GetValue(stay), nextAttempt.GetValue(stay), true, true }).ToString(), Is.EqualTo("Fine"));
        object newPad = getStay.Invoke(null, new object[] { stay, null, 1, "pilot", 111d });
        Assert.That(newPad, Is.Not.SameAs(stay));
        Assert.That(nextPenalty.GetValue(newPad), Is.EqualTo(116d));
        object newPilot = getStay.Invoke(null, new object[] { stay, null, 0, "other", 111d });
        Assert.That(newPilot, Is.Not.SameAs(stay));
        object reentry = getStay.Invoke(null, new object[] { null, null, 0, "pilot", 111d });
        Assert.That(nextPenalty.GetValue(reentry), Is.EqualTo(116d));
    }

    [Test]
    public void PadFinesTrackOccupiedVehiclesAndUnauthorizedStarships()
    {
        Type vehicleType = Type.GetType("Vehicle, Assembly-CSharp");
        Type trackerType = Type.GetType("LandingPenaltyTracker, Assembly-CSharp");
        MethodInfo shouldTrack = trackerType.GetMethod("ShouldTrackVehicleForPadFine",
            BindingFlags.Static | BindingFlags.NonPublic);
        GameObject vehicleObject = new GameObject("Pad fine vehicle test");
        try
        {
            Component vehicle = vehicleObject.AddComponent(vehicleType);
            ((Behaviour)vehicle).enabled = false;
            FieldInfo readyField = vehicleType.GetField("ready", BindingFlags.Instance | BindingFlags.NonPublic);
            object ready = readyField.GetValue(vehicle);
            ready.GetType().GetProperty("Value").SetValue(ready, true);

            Assert.That((bool)shouldTrack.Invoke(null, new object[] { vehicle }), Is.False);

            FieldInfo starshipField = vehicleType.GetField("isStarship", BindingFlags.Instance | BindingFlags.NonPublic);
            starshipField.SetValue(vehicle, true);
            Assert.That((bool)shouldTrack.Invoke(null, new object[] { vehicle }), Is.True);

            starshipField.SetValue(vehicle, false);
            FieldInfo riderField = vehicleType.GetField("riderId", BindingFlags.Instance | BindingFlags.NonPublic);
            object riderId = riderField.GetValue(vehicle);
            riderId.GetType().GetProperty("Value").SetValue(riderId, 1UL);
            Assert.That((bool)shouldTrack.Invoke(null, new object[] { vehicle }), Is.True);
        }
        finally
        {
            Object.DestroyImmediate(vehicleObject);
        }
    }

    [UnityTest]
    public IEnumerator DifferentPadRequestTransfersClearanceOnlyWhenAnotherPadIsAvailable()
    {
        yield return SceneManager.LoadSceneAsync("Coronet", LoadSceneMode.Additive);
        Scene scene = SceneManager.GetSceneAt(SceneManager.sceneCount - 1);
        yield return null;
        Type baseType = Type.GetType("Unity.Netcode.NetworkVariableBase, Unity.Netcode.Runtime");
        FieldInfo ignoreWarning = baseType.GetField("IgnoreInitializeWarning", BindingFlags.Static | BindingFlags.NonPublic);
        bool oldIgnoreWarning = (bool)ignoreWarning.GetValue(null);
        GameObject shipObject = null;
        GameObject playerObject = null;
        GameObject otherPlayerObject = null;
        try
        {
            GameObject starport = Array.Find(scene.GetRootGameObjects(), item => item.name == "Starport");
            Type garageType = Type.GetType("GarageTerminal, Assembly-CSharp");
            Type environmentType = Type.GetType("StarportEnvironment, Assembly-CSharp");
            Type vehicleType = Type.GetType("Vehicle, Assembly-CSharp");
            Type networkObjectType = Type.GetType("Unity.Netcode.NetworkObject, Unity.Netcode.Runtime");
            Component garage = starport.GetComponent(garageType);
            Component environment = starport.GetComponent(environmentType);
            BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic;
            object reservations = garageType.GetField("landingClearances", fields).GetValue(garage);
            object players = garageType.GetField("clearancePlayers", fields).GetValue(garage);
            MethodInfo add = reservations.GetType().GetMethod("Add");
            PropertyInfo item = reservations.GetType().GetProperty("Item");
            MethodInfo hasClearance = garageType.GetMethod("HasShipLandingClearance", fields);
            ignoreWarning.SetValue(null, true);
            for (int i = 0; i < 12; i++)
            {
                add.Invoke(reservations, new object[] { ulong.MaxValue });
                add.Invoke(players, new object[] { ulong.MaxValue });
            }
            Assert.That((bool)hasClearance.Invoke(garage, new object[] { 42UL, 17UL }), Is.False);
            Assert.That((bool)hasClearance.Invoke(garage, new object[] { ulong.MaxValue, 17UL }), Is.False);
            Assert.That((bool)hasClearance.Invoke(garage, new object[] { 42UL, ulong.MaxValue }), Is.False);
            Array clearanceShips = Array.CreateInstance(vehicleType, 12);
            double[] deadlines = new double[12];
            bool[] landed = new bool[12];
            garageType.GetField("clearanceShips", fields).SetValue(garage, clearanceShips);
            garageType.GetField("clearanceDeadlines", fields).SetValue(garage, deadlines);
            garageType.GetField("clearanceLanded", fields).SetValue(garage, landed);

            shipObject = new GameObject("Clearance reassignment ship");
            shipObject.transform.position = starport.transform.position + Vector3.up * 300f;
            Component ship = shipObject.AddComponent(vehicleType);
            ((Behaviour)ship).enabled = false;
            vehicleType.GetMethod("ConfigureSpawn").Invoke(ship, new object[] { "test-ship", "starship_scout" });
            networkObjectType.GetProperty("NetworkObjectId").SetValue(shipObject.GetComponent(networkObjectType), 42UL);
            playerObject = new GameObject("Clearance reassignment player");
            playerObject.transform.position = shipObject.transform.position;
            Component player = playerObject.AddComponent(networkObjectType);
            networkObjectType.GetProperty("NetworkObjectId").SetValue(player, 17UL);
            otherPlayerObject = new GameObject("Other clearance player");
            otherPlayerObject.transform.position = shipObject.transform.position;
            Component otherPlayer = otherPlayerObject.AddComponent(networkObjectType);
            networkObjectType.GetProperty("NetworkObjectId").SetValue(otherPlayer, 18UL);
            MethodInfo assign = garageType.GetMethod("TryAssignLandingClearance", fields);

            object[] request = { ship, player, true, 100d, null };
            Assert.That((bool)assign.Invoke(garage, request), Is.False);
            Assert.That((string)request[4], Does.Contain("before requesting"));
            request[2] = false;
            Assert.That((bool)assign.Invoke(garage, request), Is.True, request[4] as string);
            Assert.That(item.GetValue(reservations, new object[] { 0 }), Is.EqualTo(42UL));
            Assert.That((bool)hasClearance.Invoke(garage, new object[] { 42UL, 17UL }), Is.True);
            Assert.That((bool)hasClearance.Invoke(garage, new object[] { 42UL, 18UL }), Is.False);
            Assert.That((bool)hasClearance.Invoke(garage, new object[] { 43UL, 17UL }), Is.False);
            Assert.That(deadlines[0], Is.EqualTo(220d));
            request[3] = 110d;
            Assert.That((bool)assign.Invoke(garage, request), Is.True);
            Assert.That(deadlines[0], Is.EqualTo(220d));

            garageType.GetMethod("ForgetLandingClearancePlayer", fields).Invoke(garage, new object[] { 17UL });
            Assert.That((bool)hasClearance.Invoke(garage, new object[] { 42UL, 17UL }), Is.False);
            request[2] = true;
            Assert.That((bool)assign.Invoke(garage, request), Is.False);
            request[2] = false;
            Assert.That((bool)assign.Invoke(garage, request), Is.True);

            request[1] = otherPlayer;
            request[2] = true;
            Assert.That((bool)assign.Invoke(garage, request), Is.False);
            Assert.That((string)request[4], Does.Contain("before requesting"));
            Assert.That(item.GetValue(reservations, new object[] { 0 }), Is.EqualTo(42UL));
            request[2] = false;
            Assert.That((bool)assign.Invoke(garage, request), Is.True);
            Assert.That((bool)hasClearance.Invoke(garage, new object[] { 42UL, 18UL }), Is.True);
            Assert.That((bool)hasClearance.Invoke(garage, new object[] { 42UL, 17UL }), Is.False);
            Assert.That(deadlines[0], Is.EqualTo(220d));
            request[1] = player;
            request[2] = true;
            Assert.That((bool)assign.Invoke(garage, request), Is.False);
            request[1] = otherPlayer;
            request[2] = true;
            request[3] = 150d;
            Assert.That((bool)assign.Invoke(garage, request), Is.True, request[4] as string);
            Assert.That((string)request[4], Does.Contain("pad 2"));
            Assert.That(item.GetValue(reservations, new object[] { 0 }), Is.EqualTo(ulong.MaxValue));
            Assert.That(item.GetValue(reservations, new object[] { 1 }), Is.EqualTo(42UL));
            Assert.That(clearanceShips.GetValue(0), Is.Null);
            Assert.That(clearanceShips.GetValue(1), Is.EqualTo(ship));
            Assert.That(item.GetValue(players, new object[] { 1 }), Is.EqualTo(18UL));
            Assert.That(deadlines[1], Is.EqualTo(270d));
            Assert.That(landed[1], Is.False);

            item.SetValue(reservations, 101UL, new object[] { 0 });
            item.SetValue(reservations, 102UL, new object[] { 2 });
            landed[1] = true;
            request[3] = 160d;
            Assert.That((bool)assign.Invoke(garage, request), Is.False);
            Assert.That((string)request[4], Does.Contain("Current clearance remains"));
            Assert.That(item.GetValue(reservations, new object[] { 1 }), Is.EqualTo(42UL));
            Assert.That(deadlines[1], Is.EqualTo(270d));
            Assert.That(landed[1], Is.True);
            item.SetValue(reservations, ulong.MaxValue, new object[] { 2 });
            Assert.That((bool)assign.Invoke(garage, request), Is.True);
            Assert.That(item.GetValue(reservations, new object[] { 1 }), Is.EqualTo(ulong.MaxValue));
            Assert.That(item.GetValue(reservations, new object[] { 2 }), Is.EqualTo(42UL));
            Assert.That((bool)hasClearance.Invoke(garage, new object[] { 42UL, 18UL }), Is.True);
            Assert.That(deadlines[2], Is.EqualTo(280d));
            Assert.That(landed[2], Is.False);

            environmentType.GetMethod("Update", fields).Invoke(environment, null);
            environmentType.GetMethod("RefreshLandingStrobes", fields).Invoke(environment, new object[] { 0d });
            AssertPadLights(starport.transform.Find("starship_scout Landing Pad 2"), true);
            AssertPadLights(starport.transform.Find("starship_scout Landing Pad 3"), true, Color.green);
            garageType.GetMethod("ClearLandingClearance", fields).Invoke(garage, new object[] { 2 });
            Assert.That((bool)hasClearance.Invoke(garage, new object[] { 42UL, 18UL }), Is.False);
        }
        finally
        {
            if (shipObject != null) Object.Destroy(shipObject);
            if (playerObject != null) Object.Destroy(playerObject);
            if (otherPlayerObject != null) Object.Destroy(otherPlayerObject);
            ignoreWarning.SetValue(null, oldIgnoreWarning);
            SceneManager.UnloadSceneAsync(scene);
        }
    }

    [UnityTest]
    public IEnumerator ReservedPadFlashesGreenAndCannotBeUsedForAnotherSpawn()
    {
        yield return SceneManager.LoadSceneAsync("Coronet", LoadSceneMode.Additive);
        Scene scene = SceneManager.GetSceneAt(SceneManager.sceneCount - 1);
        yield return null;
        Type baseType = Type.GetType("Unity.Netcode.NetworkVariableBase, Unity.Netcode.Runtime");
        FieldInfo ignoreWarning = baseType.GetField("IgnoreInitializeWarning", BindingFlags.Static | BindingFlags.NonPublic);
        bool oldIgnoreWarning = (bool)ignoreWarning.GetValue(null);
        var ships = new System.Collections.Generic.List<GameObject>();
        try
        {
            GameObject starport = Array.Find(scene.GetRootGameObjects(), item => item.name == "Starport");
            Type garageType = Type.GetType("GarageTerminal, Assembly-CSharp");
            Type environmentType = Type.GetType("StarportEnvironment, Assembly-CSharp");
            Component garage = starport.GetComponent(garageType);
            Component environment = starport.GetComponent(environmentType);
            object reservations = garageType.GetField("landingClearances", BindingFlags.Instance | BindingFlags.NonPublic)
                .GetValue(garage);
            MethodInfo add = reservations.GetType().GetMethod("Add");
            PropertyInfo item = reservations.GetType().GetProperty("Item");
            ignoreWarning.SetValue(null, true);
            for (int i = 0; i < 12; i++) add.Invoke(reservations, new object[] { ulong.MaxValue });
            item.SetValue(reservations, 100UL, new object[] { 0 });

            MethodInfo update = environmentType.GetMethod("Update", BindingFlags.Instance | BindingFlags.NonPublic);
            MethodInfo refresh = environmentType.GetMethod("RefreshLandingStrobes", BindingFlags.Instance | BindingFlags.NonPublic);
            update.Invoke(environment, null);
            refresh.Invoke(environment, new object[] { 0d });
            Transform first = starport.transform.Find("starship_scout Landing Pad 1");
            Transform second = starport.transform.Find("starship_scout Landing Pad 2");
            Material firstMaterial = first.GetComponent<Renderer>().sharedMaterial;
            Material secondMaterial = second.GetComponent<Renderer>().sharedMaterial;
            Assert.That(firstMaterial, Is.SameAs(secondMaterial));
            Assert.That(firstMaterial.GetColor("_EmissionColor"), Is.EqualTo(Color.black));
            Assert.That(secondMaterial.GetColor("_EmissionColor"), Is.EqualTo(Color.black));
            AssertPadLights(first, true, Color.green);
            AssertPadLights(second, true);

            Type vehicleType = Type.GetType("Vehicle, Assembly-CSharp");
            Type networkObjectType = Type.GetType("Unity.Netcode.NetworkObject, Unity.Netcode.Runtime");
            MethodInfo clear = environmentType.GetMethod("ClearPadOccupancy", BindingFlags.Instance | BindingFlags.NonPublic);
            MethodInfo mark = environmentType.GetMethod("MarkVehicle", BindingFlags.Instance | BindingFlags.NonPublic);
            MethodInfo unauthorizedPad = garageType.GetMethod("FindUnauthorizedPad", BindingFlags.Instance | BindingFlags.NonPublic);
            Component[] vehicles = new Component[2];
            Vector3 center = first.TransformPoint(first.GetComponent<MeshFilter>().sharedMesh.bounds.center);
            for (int i = 0; i < vehicles.Length; i++)
            {
                GameObject ship = new GameObject("Clearance test ship");
                ships.Add(ship);
                ship.transform.position = center + Vector3.up * 300f;
                vehicles[i] = ship.AddComponent(vehicleType);
                ((Behaviour)vehicles[i]).enabled = false;
                vehicleType.GetField("isStarship", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(vehicles[i], true);
                object ready = vehicleType.GetField("ready", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(vehicles[i]);
                ready.GetType().GetProperty("Value").SetValue(ready, true);
                networkObjectType.GetProperty("NetworkObjectId").SetValue(ship.GetComponent(networkObjectType), 100UL + (ulong)i);
            }
            Assert.That(unauthorizedPad.Invoke(garage, new object[] { vehicles[0] }), Is.EqualTo(-1));
            Assert.That(unauthorizedPad.Invoke(garage, new object[] { vehicles[1] }), Is.EqualTo(0));
            ships[1].transform.position = second.TransformPoint(second.GetComponent<MeshFilter>().sharedMesh.bounds.center);
            Assert.That(unauthorizedPad.Invoke(garage, new object[] { vehicles[1] }), Is.EqualTo(1));
            ships[1].transform.position = center + Vector3.up * 300f;
            clear.Invoke(environment, null);
            mark.Invoke(environment, new object[] { vehicles[0] });
            refresh.Invoke(environment, new object[] { 0d });
            AssertPadLights(first, true, Color.green);

            object[] heightArgs = { center, 0f };
            MethodInfo groundHeight = vehicleType.GetMethod("TryGetFlightGroundHeight");
            Assert.That((bool)groundHeight.Invoke(vehicles[0], heightArgs), Is.True);
            ships[0].transform.position = new Vector3(center.x, (float)heightArgs[1], center.z);
            clear.Invoke(environment, null);
            mark.Invoke(environment, new object[] { vehicles[0] });
            refresh.Invoke(environment, new object[] { 0d });
            AssertPadLights(first, true, Color.yellow);
            refresh.Invoke(environment, new object[] { 0.3d });
            AssertPadLights(first, false, Color.yellow);
            mark.Invoke(environment, new object[] { vehicles[1] });
            refresh.Invoke(environment, new object[] { 0d });
            AssertPadLights(first, true, Color.red);
            refresh.Invoke(environment, new object[] { 0.3d });
            AssertPadLights(first, false, Color.red);
            clear.Invoke(environment, null);
            mark.Invoke(environment, new object[] { vehicles[0] });
            refresh.Invoke(environment, new object[] { 0.4d });
            AssertPadLights(first, true, Color.yellow);
            ships[0].transform.position = center + Vector3.up * 300f;
            clear.Invoke(environment, null);
            mark.Invoke(environment, new object[] { vehicles[0] });
            refresh.Invoke(environment, new object[] { 0.4d });
            AssertPadLights(first, true, Color.green);
            clear.Invoke(environment, null);
            mark.Invoke(environment, new object[] { vehicles[1] });
            refresh.Invoke(environment, new object[] { 0.4d });
            AssertPadLights(first, true, Color.red);
            clear.Invoke(environment, null);
            refresh.Invoke(environment, new object[] { 0.4d });
            AssertPadLights(first, true, Color.green);

            MethodInfo find = environmentType.GetMethod("TryFindSpawnPosition");
            object[] args = { "starship_scout", new Vector3Int(4, 2, 8), -1, Vector3.zero, null };
            Assert.That((bool)find.Invoke(environment, args), Is.True);
            Assert.That((int)args[2], Is.EqualTo(1));
            Assert.That((string)args[4], Is.EqualTo("landing pad 2"));
            item.SetValue(reservations, 101UL, new object[] { 1 });
            item.SetValue(reservations, 102UL, new object[] { 2 });
            Assert.That((bool)find.Invoke(environment, args), Is.False);
            item.SetValue(reservations, ulong.MaxValue, new object[] { 0 });
            update.Invoke(environment, null);
            refresh.Invoke(environment, new object[] { 0d });
            Assert.That(first.GetComponent<Renderer>().sharedMaterial.GetColor("_EmissionColor"), Is.EqualTo(Color.black));
            AssertPadLights(first, true);
            Assert.That((bool)find.Invoke(environment, args), Is.True);
            Assert.That((int)args[2], Is.EqualTo(0));
            Assert.That((string)args[4], Is.EqualTo("landing pad 1"));
        }
        finally
        {
            foreach (GameObject ship in ships) Object.Destroy(ship);
            ignoreWarning.SetValue(null, oldIgnoreWarning);
            SceneManager.UnloadSceneAsync(scene);
        }
    }

    [UnityTest]
    public IEnumerator StarportUsesEachFreeMatchingPadAndReportsWhenBlocked()
    {
        yield return SceneManager.LoadSceneAsync("Coronet", LoadSceneMode.Additive);
        Scene scene = SceneManager.GetSceneAt(SceneManager.sceneCount - 1);
        yield return null;
        var blockers = new System.Collections.Generic.List<GameObject>();
        try
        {
            GameObject starport = Array.Find(scene.GetRootGameObjects(), item => item.name == "Starport");
            Type environmentType = Type.GetType("StarportEnvironment, Assembly-CSharp");
            Component environment = starport.GetComponent(environmentType);
            MethodInfo find = environmentType.GetMethod("TryFindSpawnPosition");
            var positions = new System.Collections.Generic.List<Vector3>();
            for (int i = 0; i < 3; i++)
            {
                object[] args = { "starship_scout", new Vector3Int(4, 2, 8), -1, Vector3.zero, null };
                Assert.That((bool)find.Invoke(environment, args), Is.True, args[4] as string);
                Assert.That((int)args[2], Is.EqualTo(i));
                Vector3 position = (Vector3)args[3];
                Assert.That(positions.Contains(position), Is.False);
                positions.Add(position);
                GameObject blocker = new GameObject("Occupied pad test");
                blockers.Add(blocker);
                blocker.transform.position = position + Vector3.up;
                blocker.AddComponent<BoxCollider>();
            }
            object[] blocked = { "starship_scout", new Vector3Int(4, 2, 8), -1, Vector3.zero, null };
            Assert.That((bool)find.Invoke(environment, blocked), Is.False);
            Assert.That(blocked[4], Does.Contain("occupied or blocked"));
            object[] other = { "starship_freighter", new Vector3Int(8, 3, 12), -1, Vector3.zero, null };
            Assert.That((bool)find.Invoke(environment, other), Is.True, other[4] as string);
        }
        finally
        {
            foreach (GameObject blocker in blockers) Object.Destroy(blocker);
            SceneManager.UnloadSceneAsync(scene);
        }
    }

    [UnityTest]
    public IEnumerator CoronetLightsEachTerminalWithoutStreetLightCubes()
    {
        yield return SceneManager.LoadSceneAsync("Coronet", LoadSceneMode.Additive);
        Scene scene = SceneManager.GetSceneAt(SceneManager.sceneCount - 1);
        yield return null;
        try
        {
            GameObject[] roots = scene.GetRootGameObjects();
            var terminals = new[]
            {
                ("Crafting Terminal", "Terminal body", "Crafting terminal light cube", "Terminal nameplate"),
                ("Power Cube Terminal", "Power cube terminal body", "Power cube terminal light cube", "Power cube terminal nameplate"),
                ("Housing Terminal", "Housing terminal body", "Housing terminal light cube", "Housing terminal nameplate"),
                ("Vehicle Garage", "Vehicle spawn terminal", "Vehicle terminal light cube", "Vehicle spawn terminal/Garage terminal nameplate"),
                ("Vehicle Garage", "Delivery Mission Terminal", "Mission terminal light cube", "Delivery Mission Terminal/Mission terminal nameplate"),
                ("Starport Vehicle Garage", "Vehicle spawn terminal", "Vehicle terminal light cube", "Vehicle spawn terminal/Garage terminal nameplate"),
                ("Starport", "Starport Terminal", "Starport terminal light cube", "Starport Terminal/Garage terminal nameplate"),
                ("North Shuttleport", "North Shuttleport Ticket Terminal", "Shuttle terminal light cube", "North Shuttleport Ticket Terminal/Shuttle Ticket Terminal Nameplate"),
                ("South Shuttleport", "South Shuttleport Ticket Terminal", "Shuttle terminal light cube", "South Shuttleport Ticket Terminal/Shuttle Ticket Terminal Nameplate")
            };
            foreach (GameObject root in roots)
            {
                Assert.That(root.name, Is.Not.EqualTo("Street Lights"));
                foreach (Transform child in root.GetComponentsInChildren<Transform>(true))
                    Assert.That(child.name, Is.Not.EqualTo("Street Light"));
            }
            GameObject powerTerminal = Array.Find(roots, item => item.name == "Power Cube Terminal");
            Assert.That(powerTerminal, Is.Not.Null);
            Transform referenceBody = powerTerminal.transform.Find("Power cube terminal body");
            Assert.That(referenceBody, Is.Not.Null);
            Transform referenceScreen = referenceBody.Find("Power cube display");
            Assert.That(referenceScreen, Is.Not.Null);
            foreach (var terminal in terminals)
            {
                GameObject root = Array.Find(roots, item => item.name == terminal.Item1);
                Assert.That(root, Is.Not.Null, terminal.Item1);
                Transform body = root.transform.Find(terminal.Item2);
                Transform cube = root.transform.Find(terminal.Item3);
                Assert.That(body, Is.Not.Null, terminal.Item2);
                Assert.That(cube, Is.Not.Null, terminal.Item3);
                Assert.That(cube.position.x, Is.EqualTo(body.position.x).Within(0.001f));
                Assert.That(cube.position.z, Is.EqualTo(body.position.z).Within(0.001f));
                Assert.That(cube.position.y, Is.GreaterThan(body.position.y + 1f));
                Assert.That(cube.GetComponent<Collider>().isTrigger, Is.True);
                Assert.That(cube.GetComponent("TerminalCombatTarget"), Is.Not.Null);
                Assert.That(body.GetComponent("TerminalCombatTarget"), Is.Not.Null);
                AssertSharedTerminalIntegrity(body, cube);
                Assert.That(cube.GetComponent<Light>().enabled, Is.True);
                Assert.That(cube.GetComponent<Renderer>().sharedMaterial.GetColor("_EmissionColor").maxColorComponent,
                    Is.GreaterThan(1f));
                AssertNameplateAboveLight(root.transform.Find(terminal.Item4), cube);
                Transform screen = body == referenceBody ? referenceScreen : body.Find("Terminal screen");
                AssertScreenMatches(body, screen, referenceScreen);
            }
            GameObject starport = Array.Find(roots, item => item.name == "Starport");
            Assert.That(starport, Is.Not.Null);
            Transform starportTerminal = starport.transform.Find("Starport Terminal");
            Assert.That(Quaternion.Angle(starportTerminal.localRotation, Quaternion.Euler(0f, 180f, 0f)),
                Is.LessThan(0.01f));
            GameObject garage = Array.Find(roots, item => item.name == "Vehicle Garage");
            Assert.That(Quaternion.Angle(garage.transform.Find("Vehicle spawn terminal").localRotation,
                Quaternion.identity), Is.LessThan(0.01f));
            string[] shipTypes = { "starship_scout", "starship_freighter", "starship_interceptor", "starship_destroyer" };
            foreach (string shipType in shipTypes)
            for (int number = 1; number <= 3; number++)
            {
                Transform body = starport.transform.Find($"{shipType} Pad {number} Ship Terminal");
                Assert.That(body, Is.Not.Null);
                AssertScreenMatches(body, body.Find("Terminal screen"), referenceScreen);
            }
        }
        finally
        {
            SceneManager.UnloadSceneAsync(scene);
        }
    }

    private static void AssertSharedTerminalIntegrity(Transform body, Transform light)
    {
        Component bodyTarget = body.GetComponent("TerminalCombatTarget");
        Component lightTarget = light.GetComponent("TerminalCombatTarget");
        PropertyInfo integrityId = bodyTarget.GetType().GetProperty("IntegrityId",
            BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.That(integrityId.GetValue(lightTarget), Is.EqualTo(integrityId.GetValue(bodyTarget)));
    }

    private static void AssertScreenMatches(Transform body, Transform screen, Transform referenceScreen)
    {
        Assert.That(screen, Is.Not.Null);
        Assert.That(screen.GetComponent<Collider>(), Is.Null);
        Assert.That(screen.GetComponent<MeshFilter>().sharedMesh,
            Is.EqualTo(referenceScreen.GetComponent<MeshFilter>().sharedMesh));
        Material material = screen.GetComponent<Renderer>().sharedMaterial;
        Material bodyMaterial = body.GetComponent<Renderer>().sharedMaterial;
        Assert.That(bodyMaterial, Is.EqualTo(Resources.Load<Material>("TerminalBody")));
        Assert.That(bodyMaterial.shader.name, Is.EqualTo("Universal Render Pipeline/Lit"));
        Assert.That(bodyMaterial.color, Is.EqualTo(Color.gray));
        Assert.That(material.color, Is.EqualTo(referenceScreen.GetComponent<Renderer>().sharedMaterial.color));
        Assert.That(material.color.g, Is.GreaterThan(material.color.r));
        Assert.That(material.color.g, Is.GreaterThan(material.color.b));
        Color emission = material.GetColor("_EmissionColor");
        Assert.That(material.IsKeywordEnabled("_EMISSION"), Is.True);
        Assert.That(emission.g, Is.GreaterThan(1f));
        Assert.That(emission.g, Is.GreaterThan(emission.r));
        Assert.That(emission.g, Is.GreaterThan(emission.b));
        Assert.That(Vector3.Distance(screen.localPosition, referenceScreen.localPosition), Is.LessThan(0.001f));
        Assert.That(Vector3.Distance(screen.lossyScale, referenceScreen.lossyScale), Is.LessThan(0.001f));
        Assert.That(body.GetComponent<Collider>(), Is.Not.Null);
    }

    private static void AssertNameplateAboveLight(Transform nameplate, Transform cube)
    {
        Assert.That(nameplate, Is.Not.Null);
        Assert.That(nameplate.position.x, Is.EqualTo(cube.position.x).Within(0.001f));
        Assert.That(nameplate.position.z, Is.EqualTo(cube.position.z).Within(0.001f));
        Transform background = nameplate.Find("Nameplate Background");
        Assert.That(background, Is.Not.Null);
        Assert.That(background.GetComponent<Renderer>().bounds.min.y,
            Is.GreaterThan(cube.GetComponent<Renderer>().bounds.max.y));
    }

    [UnityTest]
    public IEnumerator GroundRespondsToSunAndVehicleHeadlights()
    {
        Shader shader = Shader.Find("Custom/GroundCheckerboard");
        Assert.That(shader, Is.Not.Null);
        Assert.That(shader.isSupported, Is.True);

        GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
        GameObject cameraObject = new GameObject("Ground lighting test camera");
        GameObject sunObject = new GameObject("Ground lighting test sun");
        GameObject vehicleObject = new GameObject("Ground lighting test vehicle");
        Material material = new Material(shader);
        RenderTexture target = new RenderTexture(128, 128, 24);
        Texture2D pixels = new Texture2D(128, 128, TextureFormat.RGB24, false);
        Light originalSun = RenderSettings.sun;
        Material headlightMaterial = null;
        try
        {
            const int layer = 30;
            Vector3 center = new Vector3(10000f, 1000f, 10000f);
            ground.layer = layer;
            ground.transform.position = center;
            ground.transform.localScale = Vector3.one * 2f;
            material.SetColor("_ColorA", Color.gray);
            material.SetColor("_ColorB", Color.gray);
            ground.GetComponent<Renderer>().sharedMaterial = material;

            Camera camera = cameraObject.AddComponent<Camera>();
            camera.transform.position = center + Vector3.up * 12f;
            camera.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            camera.orthographic = true;
            camera.orthographicSize = 10f;
            camera.cullingMask = 1 << layer;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.black;
            camera.targetTexture = target;

            Light sun = sunObject.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.cullingMask = 1 << layer;
            sun.intensity = 1f;
            sun.shadows = LightShadows.None;
            sun.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            sun.enabled = false;
            RenderSettings.sun = sun;

            Type vehicleType = Type.GetType("Vehicle, Assembly-CSharp");
            Assert.That(vehicleType, Is.Not.Null);
            vehicleObject.transform.position = center;
            Component vehicle = vehicleObject.AddComponent(vehicleType);
            vehicleType.GetMethod("CreateHeadlights", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(vehicle, null);
            headlightMaterial = (Material)vehicleType.GetField("headlightMaterial",
                BindingFlags.Instance | BindingFlags.NonPublic).GetValue(vehicle);
            Assert.That(headlightMaterial.IsKeywordEnabled("_EMISSION"), Is.True);
            Assert.That(headlightMaterial.GetColor("_EmissionColor").maxColorComponent, Is.GreaterThan(1f));
            vehicleType.GetMethod("ApplyHeadlightState", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(vehicle, null);
            Assert.That(headlightMaterial.GetColor("_EmissionColor").maxColorComponent, Is.Zero,
                "Headlight cubes should not glow while the lights are off.");
            Light[] beams = vehicleObject.GetComponentsInChildren<Light>(true);
            Assert.That(beams.Length, Is.EqualTo(2));

            yield return null;
            camera.Render();
            float unlit = GroundPixelBrightness(camera, target, pixels, center + Vector3.forward * 5f);

            sun.enabled = true;
            yield return null;
            camera.Render();
            float sunlit = GroundPixelBrightness(camera, target, pixels, center + Vector3.forward * 5f);
            Assert.That(sunlit, Is.GreaterThan(unlit + 0.05f), "Sun should light the ground.");

            sun.enabled = false;
            foreach (Light beam in beams) beam.enabled = true;
            yield return null;
            camera.Render();
            float ahead = GroundPixelBrightness(camera, target, pixels, center + Vector3.forward * 5f);
            float behind = GroundPixelBrightness(camera, target, pixels, center - Vector3.forward * 4f);
            Assert.That(ahead, Is.GreaterThan(unlit + 0.05f), "Headlights should illuminate the ground ahead.");
            Assert.That(ahead, Is.GreaterThan(behind + 0.05f), "Headlights should not illuminate behind the vehicle.");

            vehicleObject.transform.rotation = Quaternion.Euler(0f, 90f, 0f);
            yield return null;
            camera.Render();
            float turnedAhead = GroundPixelBrightness(camera, target, pixels, center + Vector3.right * 5f);
            float oldDirection = GroundPixelBrightness(camera, target, pixels, center + Vector3.forward * 5f);
            Assert.That(turnedAhead, Is.GreaterThan(oldDirection + 0.05f), "Headlight beams should follow the vehicle.");
        }
        finally
        {
            RenderSettings.sun = originalSun;
            cameraObject.GetComponent<Camera>().targetTexture = null;
            Object.Destroy(ground);
            Object.Destroy(cameraObject);
            Object.Destroy(sunObject);
            Object.Destroy(vehicleObject);
            if (headlightMaterial != null) Object.Destroy(headlightMaterial);
            Object.Destroy(material);
            Object.Destroy(pixels);
            target.Release();
            Object.Destroy(target);
        }
    }

    private static float GroundPixelBrightness(Camera camera, RenderTexture target, Texture2D pixels, Vector3 position)
    {
        RenderTexture previous = RenderTexture.active;
        RenderTexture.active = target;
        pixels.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
        pixels.Apply();
        RenderTexture.active = previous;
        Vector3 viewport = camera.WorldToViewportPoint(position);
        Color pixel = pixels.GetPixel((int)(viewport.x * target.width), (int)(viewport.y * target.height));
        return (pixel.r + pixel.g + pixel.b) / 3f;
    }

    [TestCase(0d, 0f)]
    [TestCase(15d, 0.5f)]
    [TestCase(30d, 1f)]
    [TestCase(150d, 1f)]
    [TestCase(270d, 1f)]
    [TestCase(285d, 0.5f)]
    [TestCase(300d, 0f)]
    [TestCase(450d, 0f)]
    [TestCase(599d, 0f)]
    [TestCase(600d, 0f)]
    [TestCase(615d, 0.5f)]
    public void DaylightFadesWithinFiveMinuteDayAndStaysBlackAllNight(double seconds, float expected)
    {
        Type type = Type.GetType("SceneLighting, Assembly-CSharp");
        Assert.That(type, Is.Not.Null);
        MethodInfo evaluate = type.GetMethod("DaylightAtTime", BindingFlags.NonPublic | BindingFlags.Static);
        Assert.That(evaluate, Is.Not.Null);
        Assert.That((float)evaluate.Invoke(null, new object[] { seconds }), Is.EqualTo(expected).Within(0.0001f));
    }

    [TestCase(0f, 6f)]
    [TestCase(6f, 12f)]
    [TestCase(12f, 18f)]
    [TestCase(18f, 0f)]
    [TestCase(24f, 6f)]
    public void TimeSliderMapsToAContinuingFiveMinuteDayAndNight(float selectedHour, float expectedHourAfterTwoAndHalfMinutes)
    {
        Type type = Type.GetType("SceneLighting, Assembly-CSharp");
        MethodInfo toCycle = type.GetMethod("CycleTimeAtHours", BindingFlags.NonPublic | BindingFlags.Static);
        MethodInfo toHours = type.GetMethod("HoursAtTime", BindingFlags.NonPublic | BindingFlags.Static);
        double selectedCycle = (double)toCycle.Invoke(null, new object[] { selectedHour });
        float selected = (float)toHours.Invoke(null, new object[] { selectedCycle });
        Assert.That(selected, Is.EqualTo(selectedHour == 24f ? 0f : selectedHour).Within(0.001f));
        float later = (float)toHours.Invoke(null, new object[] { selectedCycle + 150d });
        Assert.That(later, Is.EqualTo(expectedHourAfterTwoAndHalfMinutes).Within(0.001f));
    }

    [TestCase(0d, 1f, 0f)]
    [TestCase(150d, 0f, 1f)]
    [TestCase(300d, -1f, 0f)]
    [TestCase(450d, 0f, -1f)]
    [TestCase(-300d, -1f, 0f)]
    public void SunTravelsFromEastOverheadToWestAndBelowHorizon(double seconds, float x, float y)
    {
        Type type = Type.GetType("SceneLighting, Assembly-CSharp");
        MethodInfo rotationAtTime = type.GetMethod("SunRotationAtTime", BindingFlags.NonPublic | BindingFlags.Static);
        Quaternion rotation = (Quaternion)rotationAtTime.Invoke(null, new object[] { seconds });
        Vector3 directionToSun = -(rotation * Vector3.forward);
        Assert.That(directionToSun.x, Is.EqualTo(x).Within(0.0001f));
        Assert.That(directionToSun.y, Is.EqualTo(y).Within(0.0001f));
        Assert.That(directionToSun.z, Is.Zero.Within(0.0001f));
    }

    [TestCase(0d, 0f)]
    [TestCase(150d, 0.3f)]
    [TestCase(300d, 0f)]
    public void SunIntensityPeaksAtThirtyPercentAndIsOffAtNight(double seconds, float expected)
    {
        Type type = Type.GetType("SceneLighting, Assembly-CSharp");
        MethodInfo evaluate = type.GetMethod("SunIntensityAtTime", BindingFlags.NonPublic | BindingFlags.Static);
        Assert.That(evaluate, Is.Not.Null);
        Assert.That((float)evaluate.Invoke(null, new object[] { seconds }), Is.EqualTo(expected).Within(0.0001f));
    }

    [Test]
    public void NightTurnsOffEnvironmentalLightWithoutChangingLocalLights()
    {
        Type type = Type.GetType("SceneLighting, Assembly-CSharp");
        Assert.That(type, Is.Not.Null);
        AmbientMode originalMode = RenderSettings.ambientMode;
        Color originalSky = RenderSettings.ambientSkyColor;
        Color originalEquator = RenderSettings.ambientEquatorColor;
        Color originalGround = RenderSettings.ambientGroundColor;
        GameObject sunObject = new GameObject("Test sun");
        GameObject localObject = new GameObject("Test local light");
        try
        {
            Light sun = sunObject.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.intensity = 5f;
            Light local = localObject.AddComponent<Light>();
            local.type = LightType.Point;
            local.intensity = 3f;
            Component cycle = sunObject.AddComponent(type);
            MethodInfo apply = type.GetMethod("ApplyDaylight", BindingFlags.NonPublic | BindingFlags.Instance);
            Assert.That(apply, Is.Not.Null);

            apply.Invoke(cycle, new object[] { 0f, 2f, 0f });
            Assert.That(sun.intensity, Is.Zero);
            Assert.That(RenderSettings.ambientLight, Is.EqualTo(Color.black));
            Assert.That(local.intensity, Is.EqualTo(3f));
            Assert.That(local.enabled, Is.True);

            apply.Invoke(cycle, new object[] { 1f, 1f, 0.3f });
            Assert.That(sun.intensity, Is.EqualTo(1.5f));
            Assert.That(RenderSettings.ambientLight, Is.EqualTo(originalSky));

            apply.Invoke(cycle, new object[] { 0.5f, 2f, 0.2f });
            Assert.That(sun.intensity, Is.EqualTo(2f));
            Assert.That(local.intensity, Is.EqualTo(3f));
            Assert.That(RenderSettings.ambientLight, Is.EqualTo(Color.Lerp(Color.black, originalSky, 0.5f)));

            apply.Invoke(cycle, new object[] { 1f, 0f, 0.3f });
            Assert.That(sun.intensity, Is.Zero);
            Assert.That(RenderSettings.ambientLight, Is.EqualTo(originalSky));
            Assert.That(local.intensity, Is.EqualTo(3f));
        }
        finally
        {
            Object.DestroyImmediate(sunObject);
            Object.DestroyImmediate(localObject);
            RenderSettings.ambientMode = originalMode;
            RenderSettings.ambientSkyColor = originalSky;
            RenderSettings.ambientEquatorColor = originalEquator;
            RenderSettings.ambientGroundColor = originalGround;
        }
    }
}
