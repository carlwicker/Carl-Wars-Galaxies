using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

public sealed class PlayerLightCube : NetworkBehaviour
{
    private const int MinimumBrightness = 1;
    private const int MaximumBrightness = 10;
    private static readonly Color LightColor = new Color(0.65f, 0.85f, 1f);

    private readonly NetworkVariable<bool> lightOn = new NetworkVariable<bool>(false);
    private readonly NetworkVariable<int> brightness = new NetworkVariable<int>(5);
    private PlayerChat chat;
    private VehicleInteraction vehicleInteraction;
    private GameObject cube;
    private Light pointLight;
    private Material cubeMaterial;

    private void Awake()
    {
        chat = GetComponent<PlayerChat>();
        vehicleInteraction = GetComponent<VehicleInteraction>();
    }

    public override void OnNetworkSpawn()
    {
        if (!IsClient) return;

        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null)
        {
            Debug.LogError("Cannot create player light cube: URP Lit shader is unavailable.", this);
            return;
        }

        cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
        cube.name = "Player Light Cube";
        cube.transform.SetParent(transform, false);
        cube.transform.localPosition = new Vector3(0f, 0.6f, 1.2f);
        cube.transform.localScale = Vector3.one * 0.25f;
        Collider cubeCollider = cube.GetComponent<Collider>();
        cubeCollider.enabled = false;
        Destroy(cubeCollider);

        Renderer cubeRenderer = cube.GetComponent<Renderer>();
        cubeRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        cubeRenderer.receiveShadows = false;
        cubeMaterial = new Material(shader);
        cubeMaterial.color = LightColor;
        cubeMaterial.EnableKeyword("_EMISSION");
        cubeRenderer.sharedMaterial = cubeMaterial;

        pointLight = cube.AddComponent<Light>();
        pointLight.type = LightType.Point;
        pointLight.color = LightColor;
        pointLight.range = 9f;
        pointLight.shadows = LightShadows.None;

        lightOn.OnValueChanged += OnLightChanged;
        brightness.OnValueChanged += OnBrightnessChanged;
        ApplyLightState();
    }

    public override void OnNetworkDespawn()
    {
        lightOn.OnValueChanged -= OnLightChanged;
        brightness.OnValueChanged -= OnBrightnessChanged;
        if (cube != null) Destroy(cube);
        if (cubeMaterial != null) Destroy(cubeMaterial);
        cube = null;
        pointLight = null;
        cubeMaterial = null;
    }

    private void Update()
    {
        if (!IsSpawned || !IsOwner || (chat != null && (chat.IsChatActive || chat.IsExitMenuOpen))) return;
        Keyboard keyboard = Keyboard.current;
        if (keyboard == null) return;

        if (keyboard.lKey.wasPressedThisFrame
            && (vehicleInteraction == null || !vehicleInteraction.IsRidingVehicle)) ToggleLightServerRpc();

        if (!keyboard.leftCtrlKey.isPressed && !keyboard.rightCtrlKey.isPressed) return;
        if (keyboard.equalsKey.wasPressedThisFrame || keyboard.numpadPlusKey.wasPressedThisFrame)
            AdjustBrightnessServerRpc(1);
        else if (keyboard.minusKey.wasPressedThisFrame || keyboard.numpadMinusKey.wasPressedThisFrame)
            AdjustBrightnessServerRpc(-1);
    }

    private void LateUpdate()
    {
        if (cube == null || !cube.activeSelf) return;
        float time = Time.time;
        cube.transform.localPosition = new Vector3(
            Mathf.Sin(time * 1.4f) * 0.12f,
            0.6f + Mathf.Sin(time * 1.9f) * 0.08f,
            1.2f);
        cube.transform.localRotation = Quaternion.Euler(0f, time * 25f, Mathf.Sin(time * 1.4f) * 8f);
    }

    [ServerRpc]
    private void ToggleLightServerRpc()
    {
        lightOn.Value = !lightOn.Value;
    }

    [ServerRpc]
    private void AdjustBrightnessServerRpc(int direction)
    {
        if (!lightOn.Value || (direction != 1 && direction != -1)) return;
        brightness.Value = Mathf.Clamp(brightness.Value + direction, MinimumBrightness, MaximumBrightness);
    }

    private void OnLightChanged(bool previous, bool current) => ApplyLightState();
    private void OnBrightnessChanged(int previous, int current) => ApplyLightState();

    private void ApplyLightState()
    {
        if (cube == null) return;
        cube.SetActive(lightOn.Value);
        pointLight.intensity = brightness.Value;
        cubeMaterial.SetColor("_EmissionColor", LightColor * (brightness.Value * 0.8f));
    }
}
