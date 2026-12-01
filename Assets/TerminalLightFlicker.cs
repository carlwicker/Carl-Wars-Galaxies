using UnityEngine;

[DisallowMultipleComponent]
public sealed class TerminalLightFlicker : MonoBehaviour
{
    private const float InitialDelayMin = 4f;
    private const float InitialDelayMax = 12f;
    private const float FlickerIntervalMin = 10f;
    private const float FlickerIntervalMax = 24f;
    private const float FlickerDurationMin = 0.18f;
    private const float FlickerDurationMax = 0.42f;

    private Light targetLight;
    private Material glowMaterial;
    private float baseIntensity;
    private Color baseEmission;
    private float nextFlickerTime;
    private float flickerEndTime;
    private float nextFlickerStep;
    private bool isFlickering;

    private void Awake()
    {
        targetLight = GetComponent<Light>();
        Renderer cubeRenderer = GetComponent<Renderer>();
        if (targetLight == null || cubeRenderer == null)
        {
            Debug.LogError("Terminal light flicker requires a Light and Renderer.", this);
            enabled = false;
            return;
        }

        glowMaterial = cubeRenderer.sharedMaterial;
        if (glowMaterial == null || !glowMaterial.HasProperty("_EmissionColor"))
        {
            Debug.LogError("Terminal light flicker requires an emissive material.", this);
            enabled = false;
            return;
        }

        baseIntensity = targetLight.intensity;
        baseEmission = glowMaterial.GetColor("_EmissionColor");
        nextFlickerTime = Time.time + Random.Range(InitialDelayMin, InitialDelayMax);
    }

    private void Update()
    {
        float now = Time.time;
        if (isFlickering)
        {
            if (now < flickerEndTime)
            {
                if (now >= nextFlickerStep)
                {
                    float intensity = Random.value < 0.2f ? 0f : Random.Range(0.25f, 0.75f);
                    SetLightLevel(intensity);
                    nextFlickerStep = now + Random.Range(0.035f, 0.09f);
                }
                return;
            }

            SetLightLevel(1f);
            isFlickering = false;
            flickerEndTime = 0f;
            nextFlickerTime = now + Random.Range(FlickerIntervalMin, FlickerIntervalMax);
            return;
        }

        if (now < nextFlickerTime) return;

        flickerEndTime = now + Random.Range(FlickerDurationMin, FlickerDurationMax);
        isFlickering = true;
        nextFlickerStep = now + Random.Range(0.035f, 0.09f);
        SetLightLevel(Random.value < 0.2f ? 0f : Random.Range(0.25f, 0.75f));
    }

    private void SetLightLevel(float multiplier)
    {
        targetLight.intensity = baseIntensity * multiplier;
        glowMaterial.SetColor("_EmissionColor", baseEmission * multiplier);
    }
}
