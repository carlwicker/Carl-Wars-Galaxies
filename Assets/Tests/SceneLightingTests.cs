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
    public IEnumerator SampleSceneLightsEachTerminalWithoutStreetLightCubes()
    {
        yield return SceneManager.LoadSceneAsync("SampleScene", LoadSceneMode.Additive);
        Scene scene = SceneManager.GetSceneAt(SceneManager.sceneCount - 1);
        yield return null;
        try
        {
            GameObject[] roots = scene.GetRootGameObjects();
            var terminals = new[]
            {
                ("Crafting Terminal", "Terminal body", "Crafting terminal light cube"),
                ("Power Cube Terminal", "Power cube terminal body", "Power cube terminal light cube"),
                ("Vehicle Garage", "Vehicle spawn terminal", "Vehicle terminal light cube"),
                ("Vehicle Garage", "Delivery Mission Terminal", "Mission terminal light cube"),
                ("Starport", "Starship spawn terminal", "Starport terminal light cube"),
                ("North Shuttleport", "North Shuttleport Ticket Terminal", "Shuttle terminal light cube"),
                ("South Shuttleport", "South Shuttleport Ticket Terminal", "Shuttle terminal light cube")
            };
            foreach (GameObject root in roots)
            {
                Assert.That(root.name, Is.Not.EqualTo("Street Lights"));
                foreach (Transform child in root.GetComponentsInChildren<Transform>(true))
                    Assert.That(child.name, Is.Not.EqualTo("Street Light"));
            }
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
                Assert.That(cube.GetComponent<Collider>(), Is.Null);
                Assert.That(cube.GetComponent<Light>().enabled, Is.True);
                Assert.That(cube.GetComponent<Renderer>().sharedMaterial.GetColor("_EmissionColor").maxColorComponent,
                    Is.GreaterThan(1f));
            }
        }
        finally
        {
            SceneManager.UnloadSceneAsync(scene);
        }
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
