using System;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

public class SceneLightingTests
{
    [TestCase(0d, 0f)]
    [TestCase(60d, 0.5f)]
    [TestCase(120d, 1f)]
    [TestCase(600d, 1f)]
    [TestCase(1080d, 1f)]
    [TestCase(1140d, 0.5f)]
    [TestCase(1200d, 0f)]
    [TestCase(1800d, 0f)]
    [TestCase(2399d, 0f)]
    [TestCase(2400d, 0f)]
    [TestCase(2460d, 0.5f)]
    public void DaylightFadesWithinTwentyMinuteDayAndStaysBlackAllNight(double seconds, float expected)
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
    public void TimeSliderMapsToAContinuingTwentyMinuteDayAndNight(float selectedHour, float expectedHourAfterTenMinutes)
    {
        Type type = Type.GetType("SceneLighting, Assembly-CSharp");
        MethodInfo toCycle = type.GetMethod("CycleTimeAtHours", BindingFlags.NonPublic | BindingFlags.Static);
        MethodInfo toHours = type.GetMethod("HoursAtTime", BindingFlags.NonPublic | BindingFlags.Static);
        double selectedCycle = (double)toCycle.Invoke(null, new object[] { selectedHour });
        float selected = (float)toHours.Invoke(null, new object[] { selectedCycle });
        Assert.That(selected, Is.EqualTo(selectedHour == 24f ? 0f : selectedHour).Within(0.001f));
        float later = (float)toHours.Invoke(null, new object[] { selectedCycle + 600d });
        Assert.That(later, Is.EqualTo(expectedHourAfterTenMinutes).Within(0.001f));
    }

    [TestCase(0d, 1f, 0f)]
    [TestCase(600d, 0f, 1f)]
    [TestCase(1200d, -1f, 0f)]
    [TestCase(1800d, 0f, -1f)]
    [TestCase(-1200d, -1f, 0f)]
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
    [TestCase(600d, 0.3f)]
    [TestCase(1200d, 0f)]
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
