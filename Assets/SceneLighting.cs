using Unity.Netcode;
using UnityEngine;
using UnityEngine.Rendering;

[RequireComponent(typeof(Light))]
public sealed class SceneLighting : MonoBehaviour
{
    private const double DaySeconds = 5 * 60;
    private const double CycleSeconds = 2 * DaySeconds;
    private const double TransitionSeconds = DaySeconds / 10;
    internal const double DefaultTimeOffsetSeconds = DaySeconds / 2;
    private const float MaxSunBrightness = 2f;

    private Light sunLight;
    private float daytimeSunIntensity;
    private Color daytimeAmbient;
    private double sceneStartTime;
    private PlayerInteraction hostPlayer;
    private static Rect ControlsPanel => UIDragManager.GetRect("lighting-controls",
        new Rect(Mathf.Max(12f, Screen.width - 182f), 12f, 170f, 96f), 22f);

    private void Awake()
    {
        sunLight = GetComponent<Light>();
        if (sunLight.type != LightType.Directional)
        {
            Debug.LogError("SceneLighting requires a directional light.", this);
            enabled = false;
            return;
        }

        daytimeSunIntensity = sunLight.intensity;
        daytimeAmbient = RenderSettings.ambientSkyColor;
        sceneStartTime = Time.realtimeSinceStartupAsDouble;
        RenderSettings.ambientMode = AmbientMode.Flat;
        ApplyDaylight(1f, 1f, 0.3f);
    }

    private void Update()
    {
        NetworkManager manager = NetworkManager.Singleton;
        bool networkActive = manager != null && manager.IsListening && (manager.IsServer || manager.IsConnectedClient);
        if (networkActive)
        {
            if (hostPlayer == null || !hostPlayer.IsSpawned)
                hostPlayer = FindHostPlayer(manager);
        }
        else
        {
            hostPlayer = null;
        }

        double elapsed = networkActive ? manager.ServerTime.Time : Time.realtimeSinceStartupAsDouble - sceneStartTime;
        double offset = hostPlayer != null ? hostPlayer.LightingTimeOffset : DefaultTimeOffsetSeconds;
        float brightness = hostPlayer != null ? hostPlayer.SunBrightness : 1f;
        double cycleTime = elapsed + offset;
        transform.rotation = SunRotationAtTime(cycleTime);
        ApplyDaylight(DaylightAtTime(cycleTime), brightness, SunIntensityAtTime(cycleTime));
    }

    private static PlayerInteraction FindHostPlayer(NetworkManager manager)
    {
        foreach (NetworkObject player in manager.SpawnManager.SpawnedObjects.Values)
        {
            if (player.IsPlayerObject && player.OwnerClientId == NetworkManager.ServerClientId)
                return player.GetComponent<PlayerInteraction>();
        }
        return null;
    }

    private void OnGUI()
    {
        NetworkManager manager = NetworkManager.Singleton;
        if (manager == null || !manager.IsListening || !manager.IsConnectedClient) return;

        GUI.Box(ControlsPanel, GUIContent.none);
        GUI.BeginGroup(ControlsPanel);
        if (hostPlayer == null)
        {
            GUI.Label(new Rect(6f, 24f, 158f, 20f), "Synchronizing time...");
            GUI.EndGroup();
            return;
        }

        GUI.Label(new Rect(6f, 2f, 158f, 20f), "Lighting");
        float hours = HoursAtTime(manager.ServerTime.Time + hostPlayer.LightingTimeOffset);
        int minutes = Mathf.FloorToInt(hours * 60f) % (24 * 60);
        bool canControl = manager.IsHost;
        GUI.Label(new Rect(6f, 22f, 158f, 20f),
            $"Time: {minutes / 60:00}:{minutes % 60:00}" + (canControl ? "" : " (host only)"));
        bool previousEnabled = GUI.enabled;
        GUI.enabled = previousEnabled && canControl;
        float selectedHours = GUI.HorizontalSlider(new Rect(8f, 42f, 154f, 16f), hours, 0f, 24f);
        if (canControl && selectedHours != hours)
            hostPlayer.SetLightingTimeOffset(CycleTimeAtHours(selectedHours) - manager.ServerTime.Time);

        GUI.Label(new Rect(6f, 57f, 158f, 20f), $"Sun: {Mathf.RoundToInt(hostPlayer.SunBrightness * 100f)}%");
        float selectedBrightness = GUI.HorizontalSlider(new Rect(8f, 77f, 154f, 16f),
            hostPlayer.SunBrightness, 0f, MaxSunBrightness);
        if (canControl && selectedBrightness != hostPlayer.SunBrightness)
            hostPlayer.SetSunBrightness(selectedBrightness);
        GUI.enabled = previousEnabled;
        GUI.EndGroup();
    }

    public static bool IsPointerOverControls(Vector2 position)
    {
        NetworkManager manager = NetworkManager.Singleton;
        return manager != null && manager.IsListening && manager.IsConnectedClient
            && ControlsPanel.Contains(position);
    }

    private static double CycleTimeAtHours(float hours)
    {
        return Mathf.Repeat(hours - 6f, 24f) * CycleSeconds / 24d;
    }

    private static float HoursAtTime(double seconds)
    {
        double cycleTime = ((seconds % CycleSeconds) + CycleSeconds) % CycleSeconds;
        return (float)((cycleTime * 24d / CycleSeconds + 6d) % 24d);
    }

    private static Quaternion SunRotationAtTime(double seconds)
    {
        double cycleTime = ((seconds % CycleSeconds) + CycleSeconds) % CycleSeconds;
        float angle = (float)(cycleTime * 2d * System.Math.PI / CycleSeconds);
        Vector3 sunDirection = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f);
        return Quaternion.LookRotation(-sunDirection, Vector3.forward);
    }

    private static float SunIntensityAtTime(double seconds)
    {
        float daylight = DaylightAtTime(seconds);
        if (daylight <= 0f) return 0f;

        double cycleTime = ((seconds % CycleSeconds) + CycleSeconds) % CycleSeconds;
        float angle = (float)(cycleTime * 2d * System.Math.PI / CycleSeconds);
        float sunElevation = Mathf.Clamp01(Mathf.Sin(angle));
        return daylight * Mathf.Lerp(0.1f, 0.3f, sunElevation);
    }

    private static float DaylightAtTime(double seconds)
    {
        double timeOfCycle = ((seconds % CycleSeconds) + CycleSeconds) % CycleSeconds;
        if (timeOfCycle >= DaySeconds)
        {
            return 0f;
        }

        double fade = System.Math.Min(timeOfCycle / TransitionSeconds, (DaySeconds - timeOfCycle) / TransitionSeconds);
        return Mathf.SmoothStep(0f, 1f, (float)System.Math.Min(fade, 1d));
    }

    private void ApplyDaylight(float daylight, float brightness, float sunIntensity)
    {
        sunLight.intensity = daytimeSunIntensity * sunIntensity * brightness;
        RenderSettings.ambientLight = Color.Lerp(Color.black, daytimeAmbient, daylight);
    }
}
