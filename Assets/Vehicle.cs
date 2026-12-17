using System;
using System.Collections.Generic;
using System.IO;
using TMPro;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

[RequireComponent(typeof(NetworkObject))]
public sealed class Vehicle : NetworkBehaviour
{
    public const ulong NoRider = ulong.MaxValue;
    public const float HoverHeight = 1.5f;
    public const float StarshipOrbitAltitude = 50f;
    public const float MaximumEnergy = 100f;
    public const int FreightBargeMaximumCargoCapacity = 1000;
    public const int FreightBargeMaximumStackSize = 250;
    private const float ReferenceMass = 4f;
    private const float EnergyConsumptionMultiplier = 0.2f;
    private const float OrbitTravelEnergyMultiplier = 0.2f;
    private const float IdleEnergyPerSecond = 0.00625f;
    private const float EnergyPerMeter = 0.000625f;
    private const float EnergySaveInterval = 5f;
    private const float EnergyApplyInterval = 0.5f;
    private float pendingEnergyElapsed, pendingEnergyDistance, pendingRechargeElapsed, pendingRepairElapsed;
    private float nextEnergyApply;
    private const double RechargeStationaryDelay = 0.25;
    private const float HitchExtension = 2.5f;
    private const float ReferenceTurnFootprint = 2f;
    private const float MinimumTurnRateMultiplier = 0.1f;
    private const float WarningFlashDuration = 0.15f;
    private const float WarningFlashGap = 0.15f;
    private const float WarningFlashPause = 1f;
    private const float WarningFlashCycle = WarningFlashDuration * 2f + WarningFlashGap + WarningFlashPause;

    [SerializeField] private string vehicleId;
    [SerializeField] private string vehicleName = "Vehicle";
    [Tooltip("Width (X) x Height (Y) x Length (Z), in cube units.")]
    [SerializeField] private Vector3Int dimensions = new Vector3Int(1, 1, 4);
    [SerializeField, Min(0)] private int cargoSlotCount = 4;
    [SerializeField, Range(1, 8)] private int engineSlotCount = 1;
    [SerializeField, Range(1, 8)] private int powerSlotCount = 1;
    [SerializeField, Min(1f)] private float maximumChassisIntegrity = 400f;
    [SerializeField] private Color color = new Color(0.08f, 0.28f, 0.38f);
    [SerializeField, Min(0.1f)] private float hoverRiseSpeed = 3f;
    [SerializeField, Min(0.1f)] private float hoverDropSpeed = 2f;
    [SerializeField] private bool canTowBarge;
    [SerializeField] private bool isFreightBarge;
    private bool isStarship;
    private bool isDestroyer;

    private readonly NetworkVariable<bool> ready = new NetworkVariable<bool>();
    private readonly NetworkVariable<bool> engineInstalled = new NetworkVariable<bool>();
    private readonly NetworkVariable<int> engineQuality = new NetworkVariable<int>();
    private readonly NetworkVariable<int> engineSpeed = new NetworkVariable<int>();
    private readonly NetworkVariable<int> engineExperimentPoints = new NetworkVariable<int>();
    private readonly NetworkVariable<bool> powerInstalled = new NetworkVariable<bool>();
    private readonly NetworkVariable<bool> powerRechargeable = new NetworkVariable<bool>();
    private readonly NetworkVariable<FixedString64Bytes> spawnedVehicleId = new NetworkVariable<FixedString64Bytes>();
    private readonly NetworkVariable<FixedString32Bytes> spawnedAssetId = new NetworkVariable<FixedString32Bytes>();
    private readonly NetworkVariable<int> powerQuality = new NetworkVariable<int>();
    private readonly NetworkVariable<float> powerEnergyUsed = new NetworkVariable<float>();
    private readonly NetworkVariable<float> chassisDamage = new NetworkVariable<float>();
    private readonly NetworkVariable<int> networkEngineSlotCount = new NetworkVariable<int>();
    private readonly NetworkVariable<int> networkPowerSlotCount = new NetworkVariable<int>();
    private readonly NetworkVariable<bool> poweredOn = new NetworkVariable<bool>();
    private readonly NetworkVariable<bool> headlightsOn = new NetworkVariable<bool>();
    private readonly NetworkVariable<bool> braking = new NetworkVariable<bool>();
    private readonly NetworkVariable<bool> reversing = new NetworkVariable<bool>();
    private readonly NetworkVariable<bool> warningLightsOn = new NetworkVariable<bool>();
    private readonly NetworkVariable<ulong> riderId = new NetworkVariable<ulong>(NoRider);
    private readonly NetworkVariable<Vector3> parkedPosition = new NetworkVariable<Vector3>();
    private readonly NetworkVariable<float> parkedYaw = new NetworkVariable<float>();
    private readonly NetworkVariable<ulong> towedBargeId = new NetworkVariable<ulong>(NoRider);
    private readonly NetworkVariable<ulong> towingVehicleId = new NetworkVariable<ulong>(NoRider);
    private readonly NetworkList<InventorySlot> cargo = new NetworkList<InventorySlot>();
    private readonly NetworkList<InventorySlot> extraEngineSlots = new NetworkList<InventorySlot>();
    private readonly NetworkList<InventorySlot> extraPowerSlots = new NetworkList<InventorySlot>();
    private Transform geometry;
    private Transform visuals;
    private BoxCollider bodyCollider;
    private Rigidbody vehicleRigidbody;
    private NetworkObject collisionIgnoredRider;
    private Collider[] ignoredRiderColliders;
    private TextMeshPro nameplate;
    private UnifiedNameplate nameplateStyle;
    private Light[] hoverLights;
    private GameObject headlights;
    private readonly Light[] headlightBeams = new Light[2];
    private Material headlightMaterial;
    private GameObject rearLights;
    private Material brakeLightMaterial;
    private Material reverseLightMaterial;
    private readonly Light[] brakeLights = new Light[2];
    private Light reverseLight;
    private GameObject warningLights;
    private Material warningLightMaterial;
    private Light[] warningLampLights = Array.Empty<Light>();
    private bool warningLightsLit;
    private ParticleSystem hoverDust;
    private AnimationCurve starshipDustSizeCurve;
    private float starshipDustSizeMultiplier;
    private ParticleSystem[] starshipExhaust;
    private ParticleSystem[] starshipFlames;
    private Light[] starshipThrusterLights;
    private bool starshipFlamesInOrbit;
    private Material thrusterMaterial;
    private Material exhaustMaterial;
    private float[] thrusterDustRemainders = Array.Empty<float>();
    private Vector3[] thrusterDustPositions = Array.Empty<Vector3>();
    private bool starshipDustContactArmed;
    private bool hasFlightVisualSample;
    private float previousFlightVisualHeight;
    private float lastAscentTime = float.NegativeInfinity;
    private float lastDescentTime = float.NegativeInfinity;
    private ParticleSystem damageSmoke;
    private Material damageSmokeMaterial;
    private bool damageSmokeMaterialMissing;
    private float nextDamageSparkTime;
    private readonly RaycastHit[] dustGroundHits = new RaycastHit[32];
    private float dustEmissionRemainder;
    private AudioSource engineAudio;
    private AudioClip engineAudioClip;
    private float engineAudioVolume;
    private float engineAudioPitch = 0.75f;
    private float starshipEngineSpool;
    private AudioSource thrusterAudio;
    private AudioClip thrusterAudioClip;
    private AudioSource touchdownAudio;
    private AudioClip touchdownAudioClip;
    private bool vehicleTouchdownArmed;
    private AudioSource[] steamAudio;
    private AudioClip steamAudioClip;
    private float[] steamReleaseTimes;
    private Material material;
    private Material hitchMaterial;
    private float nextPositionSave;
    private Vector3 lastSavedPosition;
    private float lastSavedYaw;
    private float currentHoverHeight;
    private float hoverEffectAmount;
    private float nextVehicleStateSave;
    private bool vehicleStateSavePending;
    private bool hasRiderSample;
    private Vector3 previousRiderPosition;
    private bool hasRechargePoseSample;
    private Vector3 previousRechargePosition;
    private float previousRechargeYaw;
    private double lastRechargeMovementTime;
    private ulong recentlyDetachedBargeId = NoRider;
    private bool destroyed;
    private bool despawnDestroyedOnUpdate;
    private string lastPilotPlayerId;
    private string ownerPlayerId;
    private readonly NavigationLightFineTracker navigationLightFines = new NavigationLightFineTracker();
    private bool missingNavigationPilotReported;

    public string VehicleName => vehicleName;
    public string VehicleId => vehicleId;
    internal string OwnerPlayerId => ownerPlayerId;
    public string AssetId => spawnedAssetId.Value.ToString();
    public bool IsReady => ready.Value;
    public bool HasEngine
    {
        get
        {
            if (!engineInstalled.Value || extraEngineSlots.Count != EngineSlotCount - 1) return false;
            foreach (InventorySlot slot in extraEngineSlots)
                if (slot.Count == 0) return false;
            return true;
        }
    }
    public float EngineSpeedMultiplier => engineSpeed.Value > 0 ? engineSpeed.Value / 100f : 1f;
    public float TurnRateMultiplier
    {
        get
        {
            float footprintScale = Mathf.Sqrt(Mathf.Max(1f, dimensions.x * (float)dimensions.z));
            return Mathf.Clamp(ReferenceTurnFootprint / footprintScale,
                MinimumTurnRateMultiplier, 1f);
        }
    }
    public bool HasPower
    {
        get
        {
            if (powerInstalled.Value) return true;
            foreach (InventorySlot slot in extraPowerSlots)
                if (slot.Count > 0) return true;
            return false;
        }
    }
    public int PowerQuality => powerQuality.Value;
    public float Mass => (float)dimensions.x * dimensions.y * dimensions.z
        + (isFreightBarge ? UsedCargoCapacity : 0);
    public float TowingLoadMultiplier => TryGetLinkedVehicle(towedBargeId.Value, out Vehicle barge)
        ? 1f + barge.Mass / FreightBargeMaximumCargoCapacity : 1f;
    public float TowingSpeedMultiplier => 1f / TowingLoadMultiplier;
    private float EnergyMassMultiplier => Mass / ReferenceMass * TowingLoadMultiplier;
    public float IdleEnergyConsumptionPerSecond => IdleEnergyPerSecond * EnergyMassMultiplier * EnergyConsumptionMultiplier;
    public float TravelEnergyConsumptionPerMeter => EnergyPerMeter * EnergyMassMultiplier
        * EnergyConsumptionMultiplier * (IsInOrbit ? OrbitTravelEnergyMultiplier : 1f);
    private bool IsInOrbit => isStarship
        && TryGetFlightGroundHeight(transform.position, out float groundHeight)
        && transform.position.y - groundHeight > StarshipOrbitAltitude;
    public float MaximumChassisIntegrity => maximumChassisIntegrity;
    public float ChassisIntegrity => Mathf.Max(0f, maximumChassisIntegrity - chassisDamage.Value);
    public float EnergyRemaining
    {
        get
        {
            float energy = powerInstalled.Value ? MaximumEnergy - powerEnergyUsed.Value : 0f;
            foreach (InventorySlot slot in extraPowerSlots)
                if (slot.Count > 0) energy += MaximumEnergy - slot.EnergyUsed;
            return Mathf.Max(0f, energy / PowerSlotCount);
        }
    }
    public bool IsOn => poweredOn.Value;
    public bool HeadlightsOn => headlightsOn.Value;
    public bool CanToggleWarningLights => canTowBarge || isStarship;
    public bool WarningLightsOn => warningLightsOn.Value;
    internal bool AreStoragePowerAndLightsOff => !poweredOn.Value && !headlightsOn.Value
        && !warningLightsOn.Value && !braking.Value && !reversing.Value;
    public bool IsOccupied => riderId.Value != NoRider;
    internal string LastPilotPlayerId => lastPilotPlayerId;
    public bool CanTransferItems(ulong requesterId) => !IsOccupied || riderId.Value == requesterId;
    public bool IsFreightBarge => isFreightBarge;
    public bool IsStarship => isStarship;
    public bool CanTowBarge => canTowBarge;
    public bool HasTowedBarge => towedBargeId.Value != NoRider;
    public bool TryGetTowedBarge(out Vehicle barge) => TryGetLinkedVehicle(towedBargeId.Value, out barge);
    public float RiderHeight => dimensions.y + currentHoverHeight;
    public int CargoSlotCount => cargoSlotCount;
    public int MaximumCargoStackSize => IsFreightBarge ? FreightBargeMaximumStackSize : PlayerInventory.MaximumStackSize;
    public int PowerSlotCount => IsSpawned && networkPowerSlotCount.Value > 0
        ? networkPowerSlotCount.Value : powerSlotCount;
    public int EngineSlotCount => IsSpawned && networkEngineSlotCount.Value > 0
        ? networkEngineSlotCount.Value : engineSlotCount;
    public NetworkList<InventorySlot> Cargo => cargo;
    public int UsedCargoCapacity
    {
        get
        {
            int total = 0;
            foreach (InventorySlot slot in cargo)
                total += slot.Count;
            return total;
        }
    }
    public bool CanAcceptCargoItem => !IsFreightBarge || UsedCargoCapacity < FreightBargeMaximumCargoCapacity;

    internal bool TryDestroyCargo(InventorySlot[] expectedCargo, out string message)
    {
        message = "Cannot destroy load: the HM-77 is unavailable.";
        if (!IsServer || !IsSpawned || !IsReady || !isFreightBarge) return false;
        if (!MatchesCargoSnapshot(expectedCargo))
        {
            message = "Load changed or is empty. Open the menu and try again.";
            return false;
        }

        HostInventoryStore.SavedVehicle state = CreateSave();
        state.cargo.Clear();
        if (!TrySave(state))
        {
            message = "Could not save the empty HM-77. Check the host log.";
            return false;
        }
        ApplySave(state);
        message = "HM-77 load destroyed.";
        return true;
    }

    private bool MatchesCargoSnapshot(InventorySlot[] expectedCargo)
    {
        if (expectedCargo == null || expectedCargo.Length == 0 || expectedCargo.Length != cargo.Count) return false;
        for (int i = 0; i < cargo.Count; i++)
            if (!cargo[i].Equals(expectedCargo[i])) return false;
        return true;
    }

    public InventorySlot GetEngineSlot(int index)
    {
        if (index < 0 || index >= EngineSlotCount)
            throw new ArgumentOutOfRangeException(nameof(index));
        if (index == 0)
            return engineInstalled.Value
                ? new InventorySlot("engine_cube", "Engine Cube", 1, engineQuality.Value,
                    engineSpeed.Value, engineExperimentPoints.Value)
                : default;
        return index - 1 < extraEngineSlots.Count ? extraEngineSlots[index - 1] : default;
    }

    public InventorySlot GetPowerSlot(int index)
    {
        if (index < 0 || index >= PowerSlotCount)
            throw new ArgumentOutOfRangeException(nameof(index));
        if (index == 0)
            return powerInstalled.Value
                ? new InventorySlot(powerRechargeable.Value ? "rechargeable_power_cube" : "power_cube",
                    powerRechargeable.Value ? "Rechargeable Power Cube" : "Power Cube",
                    1, powerQuality.Value, energyUsed: powerEnergyUsed.Value)
                : default;
        return index - 1 < extraPowerSlots.Count ? extraPowerSlots[index - 1] : default;
    }

    public bool ConfigureEngineSlots(int count)
    {
        if (IsSpawned || count < 1 || count > 8)
        {
            Debug.LogError("Engine slot count must be between 1 and 8 and configured before spawning.", this);
            return false;
        }
        engineSlotCount = count;
        return true;
    }

    public bool ConfigurePowerSlots(int count)
    {
        if (IsSpawned || count < 1 || count > 8)
        {
            Debug.LogError("Power slot count must be between 1 and 8 and configured before spawning.", this);
            return false;
        }
        powerSlotCount = count;
        return true;
    }

    public bool ConfigureChassisIntegrity(float maximum)
    {
        if (IsSpawned || float.IsNaN(maximum) || float.IsInfinity(maximum) || maximum <= 0f)
        {
            Debug.LogError("Chassis integrity must be finite, positive, and configured before spawning.", this);
            return false;
        }
        maximumChassisIntegrity = maximum;
        return true;
    }

    private void Awake()
    {
        cargo.OnListChanged += OnCargoChanged;
        GameObject geometryObject = new GameObject("Vehicle Geometry");
        geometry = geometryObject.transform;
        geometry.SetParent(transform, false);

        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null) shader = Shader.Find("Standard");
        if (shader == null)
        {
            Debug.LogError("Could not find a shader for vehicle geometry.", this);
            enabled = false;
            return;
        }

        material = new Material(shader) { color = color };
        visuals = new GameObject("Vehicle Visuals").transform;
        visuals.SetParent(geometry, false);
        bodyCollider = geometryObject.AddComponent<BoxCollider>();

        vehicleRigidbody = geometryObject.AddComponent<Rigidbody>();
        vehicleRigidbody.isKinematic = true;
        vehicleRigidbody.useGravity = false;

        GameObject label = new GameObject("Vehicle Nameplate");
        label.transform.SetParent(visuals, false);
        nameplate = label.AddComponent<TextMeshPro>();
        nameplate.font = TMP_Settings.defaultFontAsset;
        nameplate.alignment = TextAlignmentOptions.Center;
        nameplate.fontSize = 32;
        nameplate.color = Color.white;
        nameplate.rectTransform.sizeDelta = new Vector2(20f, 5f);
        label.AddComponent<LookAtCamera>();
        nameplateStyle = label.AddComponent<UnifiedNameplate>();

        RebuildGeometry();
    }

    public bool ConfigureFromAsset(string id, string displayName, Vector3Int assetDimensions,
        int assetCargoSlotCount, Color assetColor, float assetHoverRiseSpeed, float assetHoverDropSpeed)
    {
        if (IsSpawned)
        {
            Debug.LogError("Vehicle assets must be applied before the vehicle is network-spawned.", this);
            return false;
        }

        if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(displayName)
            || assetDimensions.x <= 0 || assetDimensions.y <= 0 || assetDimensions.z <= 0
            || assetCargoSlotCount < 0 || assetHoverRiseSpeed < 0.1f || assetHoverDropSpeed < 0.1f)
        {
            Debug.LogError("Vehicle asset contains invalid configuration values.", this);
            return false;
        }

        vehicleId = id;
        vehicleName = displayName;
        dimensions = assetDimensions;
        cargoSlotCount = assetCargoSlotCount;
        color = assetColor;
        hoverRiseSpeed = assetHoverRiseSpeed;
        hoverDropSpeed = assetHoverDropSpeed;
        canTowBarge = id == "big_droid";
        isFreightBarge = id == "hm77";
        isStarship = VehicleAssetLoader.TryGetVehicleAsset(id, out VehicleAssetData.VehicleDefinition definition)
            && definition.isStarship;
        isDestroyer = id == "starship_destroyer";

        if (visuals == null || bodyCollider == null || material == null || nameplate == null)
        {
            Debug.LogError("Vehicle geometry has not been initialized.", this);
            return false;
        }

        material.color = color;
        RebuildGeometry();
        return true;
    }

    private void RebuildGeometry()
    {
        vehicleRigidbody.mass = Mass;
        starshipExhaust = null;
        starshipFlames = null;
        starshipThrusterLights = null;
        thrusterDustRemainders = new float[isStarship ? engineSlotCount : 0];
        thrusterDustPositions = new Vector3[thrusterDustRemainders.Length];
        for (int i = 0; i < thrusterDustPositions.Length; i++)
            thrusterDustPositions[i] = ThrusterPosition(i);
        starshipDustContactArmed = false;
        hasFlightVisualSample = false;

        for (int i = visuals.childCount - 1; i >= 0; i--)
        {
            Transform child = visuals.GetChild(i);
            if (child != nameplate.transform)
                Destroy(child.gameObject);
        }

        GameObject body = GameObject.CreatePrimitive(PrimitiveType.Cube);
        body.name = "Vehicle Body";
        body.transform.SetParent(visuals, false);
        body.transform.localPosition = new Vector3(0f, dimensions.y * 0.5f, 0f);
        body.transform.localScale = dimensions;
        Collider bodyPrimitiveCollider = body.GetComponent<Collider>();
        bodyPrimitiveCollider.enabled = false;
        Destroy(bodyPrimitiveCollider);
        body.GetComponent<Renderer>().sharedMaterial = material;

        bodyCollider.center = new Vector3(0f, dimensions.y * 0.5f, 0f);
        bodyCollider.size = dimensions;
        nameplate.text = vehicleName;
        nameplateStyle.Refresh();
        nameplate.transform.localPosition = new Vector3(0f, dimensions.y + 1.5f, 0f);
        nameplate.transform.localScale = Vector3.one * 0.1f;
        if (isStarship)
        {
            if (thrusterMaterial == null)
                thrusterMaterial = new Material(material.shader) { color = new Color(0.13f, 0.17f, 0.21f) };
            float width = ThrusterWidth();
            for (int i = 0; i < engineSlotCount; i++)
            {
                GameObject thruster = GameObject.CreatePrimitive(PrimitiveType.Cube);
                thruster.name = $"Downward Thruster {i + 1}";
                thruster.transform.SetParent(visuals, false);
                thruster.transform.localPosition = ThrusterPosition(i) + Vector3.up * 0.2f;
                thruster.transform.localScale = new Vector3(width, 0.4f, width);
                Collider thrusterCollider = thruster.GetComponent<Collider>();
                thrusterCollider.enabled = false;
                Destroy(thrusterCollider);
                thruster.GetComponent<Renderer>().sharedMaterial = thrusterMaterial;
            }
        }
        if (canTowBarge || isFreightBarge)
        {
            if (hitchMaterial == null)
                hitchMaterial = new Material(material.shader) { color = new Color(0.7f, 0.7f, 0.7f) };
            GameObject hitch = GameObject.CreatePrimitive(PrimitiveType.Cube);
            hitch.name = "Hitch Point";
            hitch.transform.SetParent(visuals, false);
            hitch.transform.localPosition = new Vector3(0f, 0.5f,
                (isFreightBarge ? 1f : -1f) * (dimensions.z * 0.5f + HitchExtension * 0.5f));
            hitch.transform.localScale = new Vector3(0.6f, 0.4f, HitchExtension);
            Collider hitchCollider = hitch.GetComponent<Collider>();
            hitchCollider.enabled = false;
            Destroy(hitchCollider);
            hitch.GetComponent<Renderer>().sharedMaterial = hitchMaterial;
        }
    }

    public override void OnNetworkSpawn()
    {
        destroyed = false;
        despawnDestroyedOnUpdate = false;
        if (geometry != null) geometry.gameObject.SetActive(true);
        if (IsServer) ready.Value = false;

        if (!spawnedAssetId.Value.IsEmpty)
        {
            string assetId = spawnedAssetId.Value.ToString();
            if (!VehicleAssetLoader.TryGetVehicleAsset(assetId, out VehicleAssetData.VehicleDefinition asset)
                || asset.dimensions == null || asset.color == null || asset.physics == null)
            {
                Debug.LogError($"Could not configure spawned vehicle asset '{assetId}'.", this);
                return;
            }
            engineSlotCount = asset.dedicatedSlots != null ? asset.dedicatedSlots.engine : 1;
            powerSlotCount = asset.dedicatedSlots != null ? asset.dedicatedSlots.power : 1;
            if (engineSlotCount < 1 || engineSlotCount > 8 || powerSlotCount < 1 || powerSlotCount > 8)
            {
                Debug.LogError($"Invalid dedicated slot counts for vehicle asset '{assetId}'.", this);
                return;
            }
            maximumChassisIntegrity = asset.chassisIntegrity;
            vehicleId = spawnedVehicleId.Value.ToString();
            vehicleName = asset.name;
            dimensions = asset.dimensions.ToVector3Int();
            cargoSlotCount = asset.cargoSlots;
            color = asset.color.ToColor();
            hoverRiseSpeed = asset.physics.hoverRiseSpeed;
            hoverDropSpeed = asset.physics.hoverDropSpeed;
            canTowBarge = assetId == "big_droid";
            isFreightBarge = assetId == "hm77";
            isStarship = asset.isStarship;
            isDestroyer = assetId == "starship_destroyer";
            material.color = color;
            RebuildGeometry();
        }
        vehicleRigidbody.mass = Mass;
        riderId.OnValueChanged += OnRiderChanged;
        poweredOn.OnValueChanged += OnPoweredChanged;
        RefreshRiderCollision();
        if (IsClient)
        {
            CreateEngineAudio();
            ApplyEngineAudioState(poweredOn.Value);
        }
        if (IsClient && !isFreightBarge)
        {
            CreateHeadlights();
            headlightsOn.OnValueChanged += OnHeadlightsChanged;
            ApplyHeadlightState();
        }
        if (IsClient)
        {
            CreateRearLights();
            UpdateRearLights();
        }
        if (IsClient && (CanToggleWarningLights || isFreightBarge))
        {
            CreateWarningLights();
            warningLightsOn.OnValueChanged += OnWarningLightsChanged;
            UpdateWarningLights();
        }
        if (visuals != null && hoverLights == null)
            CreateHoverLights();

        if (IsClient && hoverDust == null && material != null)
            CreateHoverDust();
        if (IsClient && isStarship && starshipExhaust == null && hoverDust != null)
            CreateStarshipExhaust();

        if (!IsServer) return;
        if (geometry == null || bodyCollider == null || string.IsNullOrWhiteSpace(vehicleId)
            || dimensions.x <= 0 || dimensions.y <= 0 || dimensions.z <= 0 || cargoSlotCount < 0
            || engineSlotCount < 1 || engineSlotCount > 8 || powerSlotCount < 1 || powerSlotCount > 8 || float.IsNaN(maximumChassisIntegrity)
            || float.IsInfinity(maximumChassisIntegrity) || maximumChassisIntegrity <= 0f)
        {
            Debug.LogError("Vehicle needs a unique ID and positive dimensions.", this);
            return;
        }

        try
        {
            networkEngineSlotCount.Value = engineSlotCount;
            networkPowerSlotCount.Value = powerSlotCount;
            InitializeExtraEngineSlots();
            InitializeExtraPowerSlots();
            HostInventoryStore.SavedVehicle saved = HostInventoryStore.LoadVehicle(vehicleId);
            if (saved != null && saved.destroyed)
            {
                destroyed = true;
                despawnDestroyedOnUpdate = true;
                return;
            }
            if (saved == null)
            {
                Vector3 position = transform.position;
                if (!TryGetGroundHeight(position, out float groundHeight))
                    throw new InvalidDataException("Could not find ground beneath the vehicle.");
                position.y = groundHeight;
                parkedPosition.Value = position;
                parkedYaw.Value = transform.eulerAngles.y;
                HostInventoryStore.SavedVehicle initialState = CreateSave();
                InstallStartingCubes(initialState);
                ApplySave(initialState);
            }
            else
            {
                if (!IsValidEnergyUsed(saved.powerEnergyUsed)
                    || (saved.extraPowerSlots != null && saved.extraPowerSlots.Count > powerSlotCount - 1))
                    throw new InvalidDataException("Vehicle power cube energy is invalid.");
                if (saved.extraEngineSlots != null && saved.extraEngineSlots.Count > engineSlotCount - 1)
                    throw new InvalidDataException("Vehicle engine slots exceed its capacity.");
                if (float.IsNaN(saved.chassisDamage) || float.IsInfinity(saved.chassisDamage)
                    || saved.chassisDamage < 0f || saved.chassisDamage >= maximumChassisIntegrity * 0.95f)
                    throw new InvalidDataException("Vehicle chassis damage is invalid.");
                if (saved.extraPowerSlots != null)
                    foreach (HostInventoryStore.SavedPowerSlot slot in saved.extraPowerSlots)
                        if (!IsValidEnergyUsed(slot.energyUsed))
                            throw new InvalidDataException("Vehicle power cube energy is invalid.");
                if (saved.isOn && (!saved.engineInstalled || !HasUsablePower(saved)))
                    throw new InvalidDataException("A powered vehicle is missing a charged power cube or engine.");
                bool migratedEngineSlots = saved.isOn && !HasAllSavedEngines(saved);
                if (migratedEngineSlots && saved.extraEngineSlots != null && saved.extraEngineSlots.Count > 0)
                    throw new InvalidDataException("A powered vehicle is missing a required engine.");
                if (saved.cargo == null || saved.cargo.Count > cargoSlotCount)
                    throw new InvalidDataException("Vehicle cargo is invalid.");
                foreach (HostInventoryStore.SavedItem item in saved.cargo)
                {
                    if (!IsValidCargoItem(item))
                        throw new InvalidDataException("Vehicle cargo contains an invalid item.");
                }

                bool grantStartingCubes = !saved.starterCubesGranted;
                if (grantStartingCubes)
                    InstallStartingCubes(saved);
                else if (migratedEngineSlots)
                {
                    saved.isOn = false;
                    Debug.LogWarning($"Vehicle '{vehicleName}' was powered off because it needs {engineSlotCount} engines.", this);
                }
                if (saved.cargo.RemoveAll(item => item.itemId == PlayerInventory.DeliveryCargoId) > 0
                    || grantStartingCubes || migratedEngineSlots)
                    HostInventoryStore.SaveVehicle(saved);
                parkedPosition.Value = new Vector3(saved.x, saved.y, saved.z);
                parkedYaw.Value = saved.yaw;
                ApplySave(saved);
            }
            lastSavedPosition = parkedPosition.Value;
            lastSavedYaw = parkedYaw.Value;
            transform.SetPositionAndRotation(parkedPosition.Value, Quaternion.Euler(0f, parkedYaw.Value, 0f));
            ready.Value = true;
        }
        catch (IOException exception) { ReportSaveError("load", exception); }
        catch (UnauthorizedAccessException exception) { ReportSaveError("load", exception); }
        catch (InvalidDataException exception) { ReportSaveError("load", exception); }
        catch (ArgumentException exception) { ReportSaveError("load", exception); }
    }

    private bool IsValidCargoItem(HostInventoryStore.SavedItem item)
    {
        return item != null && !string.IsNullOrWhiteSpace(item.itemId)
            && !string.IsNullOrWhiteSpace(item.itemName) && item.count > 0
            && item.count <= MaximumCargoStackSize && IsValidEnergyUsed(item.energyUsed);
    }

    public override void OnNetworkDespawn()
    {
        navigationLightFines.Reset();
        hasRechargePoseSample = false;
        if (IsServer)
        {
            if (NetworkManager != null && NetworkManager.ShutdownInProgress && IsOccupied
                && NetworkManager.SpawnManager.SpawnedObjects.TryGetValue(riderId.Value, out NetworkObject rider)
                && rider.TryGetComponent(out PlayerInventory riderInventory))
            {
                riderInventory.SaveBeforeTransportShutdown();
                if (!riderInventory.IsLocationRestorePending)
                {
                    CharacterController riderController = rider.GetComponent<CharacterController>();
                    float footOffset = riderController != null
                        ? riderController.height * 0.5f - riderController.center.y : 1f;
                    parkedPosition.Value = rider.transform.position - Vector3.up * footOffset;
                    parkedYaw.Value = rider.transform.eulerAngles.y;
                    if (!destroyed && ready.Value) TrySave(CreateSave());
                }
            }
            if (!destroyed && isFreightBarge && towingVehicleId.Value != NoRider && ready.Value)
                TrySave(CreateSave());
            if (TryGetLinkedVehicle(towedBargeId.Value, out Vehicle barge))
            {
                barge.TrySave(barge.CreateSave());
                barge.towingVehicleId.Value = NoRider;
            }
            if (TryGetLinkedVehicle(towingVehicleId.Value, out Vehicle tractor))
                tractor.towedBargeId.Value = NoRider;
        }
        if (IsServer && !destroyed && ready.Value && vehicleStateSavePending)
            TrySave(CreateSave());
        riderId.OnValueChanged -= OnRiderChanged;
        poweredOn.OnValueChanged -= OnPoweredChanged;
        headlightsOn.OnValueChanged -= OnHeadlightsChanged;
        warningLightsOn.OnValueChanged -= OnWarningLightsChanged;
        if (engineAudio != null)
        {
            engineAudio.Stop();
            engineAudio.clip = null;
            Destroy(engineAudio);
        }
        if (engineAudioClip != null)
        {
            Destroy(engineAudioClip);
            engineAudioClip = null;
        }
        engineAudio = null;
        engineAudioVolume = 0f;
        engineAudioPitch = 0.75f;
        starshipEngineSpool = 0f;
        if (thrusterAudio != null)
        {
            thrusterAudio.Stop();
            thrusterAudio.clip = null;
            Destroy(thrusterAudio);
        }
        if (thrusterAudioClip != null) Destroy(thrusterAudioClip);
        thrusterAudio = null;
        thrusterAudioClip = null;
        if (touchdownAudio != null)
        {
            touchdownAudio.Stop();
            touchdownAudio.clip = null;
            Destroy(touchdownAudio);
        }
        if (touchdownAudioClip != null) Destroy(touchdownAudioClip);
        touchdownAudio = null;
        touchdownAudioClip = null;
        vehicleTouchdownArmed = false;
        ThrusterEffects.DestroySteamAudio(ref steamAudio, ref steamAudioClip, ref steamReleaseTimes);
        if (headlights != null) Destroy(headlights);
        if (headlightMaterial != null) Destroy(headlightMaterial);
        headlights = null;
        Array.Clear(headlightBeams, 0, headlightBeams.Length);
        headlightMaterial = null;
        if (rearLights != null) Destroy(rearLights);
        if (brakeLightMaterial != null) Destroy(brakeLightMaterial);
        if (reverseLightMaterial != null) Destroy(reverseLightMaterial);
        rearLights = null;
        brakeLightMaterial = null;
        reverseLightMaterial = null;
        Array.Clear(brakeLights, 0, brakeLights.Length);
        reverseLight = null;
        if (warningLights != null) Destroy(warningLights);
        warningLights = null;
        if (warningLightMaterial != null) Destroy(warningLightMaterial);
        warningLightMaterial = null;
        warningLampLights = Array.Empty<Light>();
        warningLightsLit = false;
        ClearRiderCollisionIgnore();
        if (hoverLights != null)
            foreach (Light light in hoverLights)
                if (light != null) light.enabled = false;
        if (hoverDust != null) hoverDust.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        if (starshipExhaust != null)
            foreach (ParticleSystem exhaust in starshipExhaust)
                if (exhaust != null) exhaust.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        if (starshipFlames != null)
            foreach (ParticleSystem flame in starshipFlames)
                if (flame != null) flame.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        if (starshipThrusterLights != null)
            foreach (Light light in starshipThrusterLights)
                if (light != null) light.enabled = false;
        if (damageSmoke != null) damageSmoke.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        nextDamageSparkTime = 0f;
        dustEmissionRemainder = 0f;
        Array.Clear(thrusterDustRemainders, 0, thrusterDustRemainders.Length);
        starshipDustContactArmed = false;
        hasFlightVisualSample = false;
        lastAscentTime = float.NegativeInfinity;
        lastDescentTime = float.NegativeInfinity;
        hoverEffectAmount = 0f;
        if (visuals != null) visuals.localPosition = Vector3.zero;
        if (NetworkObject.InScenePlaced && geometry != null)
            geometry.gameObject.SetActive(false);
    }

    private void LateUpdate()
    {
        if (IsServer && despawnDestroyedOnUpdate)
        {
            despawnDestroyedOnUpdate = false;
            DespawnVehicle();
            return;
        }
        if (!IsSpawned || !ready.Value || geometry == null) return;

        RefreshRiderCollision();
        if (IsServer && IsOccupied
            && NetworkManager.SpawnManager.SpawnedObjects.TryGetValue(riderId.Value, out NetworkObject restoringRider)
            && restoringRider.TryGetComponent(out PlayerInventory restoringInventory)
            && restoringInventory.IsLocationRestorePending)
        {
            hasRiderSample = false;
            hasRechargePoseSample = false;
            transform.SetPositionAndRotation(parkedPosition.Value, Quaternion.Euler(0f, parkedYaw.Value, 0f));
            return;
        }
        float distanceTravelled = 0f;
        if (IsOccupied && NetworkManager.SpawnManager.SpawnedObjects.TryGetValue(riderId.Value, out NetworkObject rider))
        {
            if (IsServer)
            {
                if (hasRiderSample)
                {
                    Vector3 displacement = rider.transform.position - previousRiderPosition;
                    displacement.y = 0f;
                    distanceTravelled = displacement.magnitude;
                }
                previousRiderPosition = rider.transform.position;
                hasRiderSample = true;
            }
            CharacterController controller = rider.GetComponent<CharacterController>();
            float footOffset = controller != null ? controller.height * 0.5f - controller.center.y : 1f;
            transform.position = rider.transform.position - Vector3.up * footOffset;
            transform.rotation = Quaternion.Euler(0f, rider.transform.eulerAngles.y, 0f);
            if (IsServer)
            {
                parkedPosition.Value = transform.position;
                parkedYaw.Value = transform.eulerAngles.y;
                if (Time.time >= nextPositionSave
                    && ((parkedPosition.Value - lastSavedPosition).sqrMagnitude > 0.01f
                        || Mathf.Abs(Mathf.DeltaAngle(lastSavedYaw, parkedYaw.Value)) > 1f))
                {
                    nextPositionSave = Time.time + 1f;
                    if (TrySave(CreateSave()))
                    {
                        lastSavedPosition = parkedPosition.Value;
                        lastSavedYaw = parkedYaw.Value;
                    }
                }
            }
        }
        else
        {
            hasRiderSample = false;
            if (IsServer && isStarship
                && TryGetFlightGroundHeight(parkedPosition.Value, out float groundHeight)
                && parkedPosition.Value.y > groundHeight)
            {
                float descent = Mathf.Min(hoverDropSpeed * Time.deltaTime, parkedPosition.Value.y - groundHeight);
                Vector3 center = bodyCollider.bounds.center;
                Vector3 halfExtents = Vector3.Scale(bodyCollider.size, geometry.lossyScale) * 0.5f;
                foreach (RaycastHit hit in Physics.BoxCastAll(center, halfExtents, Vector3.down,
                    transform.rotation, descent, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                {
                    if (hit.collider.transform.IsChildOf(transform)) continue;
                    descent = Mathf.Min(descent, Mathf.Max(0f, hit.distance - 0.01f));
                }
                parkedPosition.Value -= Vector3.up * descent;
            }
            if (IsServer && isStarship) SaveMovedPosition();
            if (IsServer && isFreightBarge && TryGetLinkedVehicle(towingVehicleId.Value, out Vehicle tractor))
            {
                if (TryCalculateBargePose(tractor.transform.position, tractor.transform.rotation,
                    out Vector3 position, out Quaternion rotation))
                {
                    transform.SetPositionAndRotation(position, rotation);
                    parkedPosition.Value = position;
                    parkedYaw.Value = rotation.eulerAngles.y;
                    SaveMovedPosition();
                }
            }
            else
                transform.SetPositionAndRotation(parkedPosition.Value, Quaternion.Euler(0f, parkedYaw.Value, 0f));
        }

        if (IsServer && isStarship) UpdateNavigationLightFine();

        if (IsServer)
        {
            if (canTowBarge && !HasTowedBarge) TryAttachNearbyBarge();
            bool charging = false;
            bool repairing = false;
            bool hasRechargeablePower = (powerInstalled.Value && powerRechargeable.Value)
                || HasExtraRechargeablePower();
            bool stationary = IsStationaryForRecharge(transform.position, transform.eulerAngles.y, Time.timeAsDouble);
            bool canRechargePower = hasRechargeablePower && stationary && CanRechargePower();
            if (canRechargePower || chassisDamage.Value > 0f)
            {
                foreach (GarageTerminal garage in FindObjectsByType<GarageTerminal>())
                {
                    if (garage.IsRepairGarage)
                    {
                        if (chassisDamage.Value > 0f && garage.ContainsVehicle(transform, dimensions))
                            repairing = true;
                    }
                    else if (canRechargePower && CanRechargeAt(garage)) charging = true;
                    if (charging && repairing) break;
                }
                if (canRechargePower && !charging && !isStarship)
                {
                    foreach (PlayerInventory inventory in FindObjectsByType<PlayerInventory>())
                    {
                        if (!CanRechargeAtDeliveryTile(inventory)) continue;
                        charging = true;
                        break;
                    }
                }
            }
            // Energy and repair change every frame; batch them so replicated values update a few times per second.
            if (poweredOn.Value)
            {
                pendingEnergyElapsed += Time.deltaTime;
                pendingEnergyDistance += distanceTravelled;
            }
            if (charging) pendingRechargeElapsed += Time.deltaTime;
            if (repairing) pendingRepairElapsed += Time.deltaTime;
            if (Time.time >= nextEnergyApply)
            {
                nextEnergyApply = Time.time + EnergyApplyInterval;
                if (pendingEnergyElapsed > 0f || pendingEnergyDistance > 0f)
                    ConsumeEnergy(pendingEnergyElapsed, pendingEnergyDistance, charging);
                if (pendingRechargeElapsed > 0f) RechargePower(pendingRechargeElapsed);
                if (pendingRepairElapsed > 0f) RepairChassis(pendingRepairElapsed);
                pendingEnergyElapsed = pendingEnergyDistance = pendingRechargeElapsed = pendingRepairElapsed = 0f;
            }
            if (vehicleStateSavePending && Time.time >= nextVehicleStateSave)
            {
                nextVehicleStateSave = Time.time + EnergySaveInterval;
                if (TrySave(CreateSave())) vehicleStateSavePending = false;
            }
        }

        Vehicle towingVehicle = null;
        bool hasTractor = isFreightBarge && TryGetLinkedVehicle(towingVehicleId.Value, out towingVehicle);
        bool hovering = poweredOn.Value || (hasTractor && towingVehicle.IsOn);
        float targetHoverHeight = hovering && !isStarship ? HoverHeight : 0f;
        if (hasTractor)
        {
            currentHoverHeight = towingVehicle.currentHoverHeight;
        }
        else if (Mathf.Abs(currentHoverHeight - targetHoverHeight) > 0.001f)
        {
            float speed = targetHoverHeight > currentHoverHeight ? hoverRiseSpeed : hoverDropSpeed;
            currentHoverHeight = Mathf.MoveTowards(currentHoverHeight, targetHoverHeight, speed * Time.deltaTime);
        }
        else
        {
            currentHoverHeight = targetHoverHeight;
        }

        geometry.localPosition = Vector3.up * currentHoverHeight;
        UpdateDamageSmoke();
        UpdateHoverEffects(hovering);
        UpdateEngineAudio();
        if (IsClient)
        {
            if (!isStarship) UpdateVehicleTouchdown(currentHoverHeight);
            UpdateSteamAudio(Time.time);
        }
        UpdateWarningLights();
        UpdateRearLights();
    }

    private void OnPoweredChanged(bool previousValue, bool newValue)
    {
        if (IsServer && !newValue)
        {
            braking.Value = false;
            reversing.Value = false;
        }
        if (IsClient)
        {
            if (engineAudio == null) CreateEngineAudio();
            ApplyEngineAudioState(newValue);
        }
    }

    private void CreateEngineAudio()
    {
        if (engineAudio != null) return;

        engineAudio = gameObject.AddComponent<AudioSource>();
        engineAudio.loop = true;
        engineAudio.playOnAwake = false;
        engineAudio.spatialBlend = 1f;
        engineAudio.rolloffMode = AudioRolloffMode.Linear;
        engineAudio.minDistance = 2f;
        engineAudio.maxDistance = ThrusterEffects.AudioMaxDistance;
        engineAudio.dopplerLevel = 0f;
        if (isStarship)
        {
            engineAudio.minDistance = dimensions.magnitude * 0.5f + 5f;
        }

        if (isStarship)
        {
            engineAudioClip = ThrusterEffects.CreateStarshipEngineClip(dimensions);
        }
        else
        {
            const int sampleRate = 44100;
            const int sampleCount = sampleRate * 2;
            float[] samples = new float[sampleCount];
            System.Random random = new System.Random(vehicleId != null
                ? StringComparer.Ordinal.GetHashCode(vehicleId) : 12345);
            float filteredNoise = 0f;
            float baseFrequency = Mathf.Round(Mathf.Clamp(
                74f - dimensions.magnitude * 1.7f - dimensions.x * 0.7f
                    - dimensions.y * 1.2f - dimensions.z * 0.5f,
                24f, 72f));

            for (int i = 0; i < sampleCount; i++)
            {
                float time = (float)i / sampleRate;
                float white = (float)(random.NextDouble() * 2d - 1d);
                filteredNoise = Mathf.Clamp(filteredNoise * 0.985f + white * 0.015f, -1f, 1f);
                float hum = Mathf.Sin(Mathf.PI * 2f * baseFrequency * time) * 0.18f
                    + Mathf.Sin(Mathf.PI * 2f * baseFrequency * 2f * time) * 0.065f
                    + Mathf.Sin(Mathf.PI * 2f * baseFrequency * 4f * time) * 0.025f;
                float mechanicalPulse = Mathf.Sin(Mathf.PI * 2f * 8f * time) * 0.035f;
                samples[i] = Mathf.Clamp(hum + filteredNoise * 0.32f + mechanicalPulse, -1f, 1f);
            }

            engineAudioClip = AudioClip.Create("Procedural Vehicle Engine", sampleCount, 1, sampleRate, false);
            engineAudioClip.SetData(samples, 0);
        }

        engineAudio.clip = engineAudioClip;
        engineAudio.volume = 0f;
        engineAudio.pitch = engineAudioPitch;
        if (isStarship) CreateThrusterAudio();
    }

    private void CreateTouchdownAudio()
    {
        touchdownAudio = ThrusterEffects.CreateTouchdownAudioSource(
            gameObject, dimensions, isStarship, out touchdownAudioClip);
    }

    private void UpdateVehicleTouchdown(float height)
    {
        if (height > 0.1f)
            vehicleTouchdownArmed = true;
        else if (height <= 0.001f && vehicleTouchdownArmed)
        {
            vehicleTouchdownArmed = false;
            HandleTouchdown();
        }
    }

    private void HandleTouchdown()
    {
        if (IsClient && touchdownAudio == null) CreateTouchdownAudio();
        if (touchdownAudio != null) touchdownAudio.Play();
        if (IsClient && !isFreightBarge) ScheduleSteamReleases(Time.time);
    }

    private void ScheduleSteamReleases(float now)
    {
        if (steamAudio == null) CreateSteamAudio();
        ThrusterEffects.ScheduleSteamReleases(steamReleaseTimes, now);
    }

    private void UpdateSteamAudio(float now)
    {
        ThrusterEffects.UpdateSteamAudio(steamAudio, steamReleaseTimes, now);
    }

    private void CreateSteamAudio()
    {
        Vector3[] positions = new Vector3[engineSlotCount];
        for (int i = 0; i < positions.Length; i++)
            positions[i] = isStarship ? ThrusterPosition(i)
                : new Vector3(0f, dimensions.y * 0.5f, 0f);
        ThrusterEffects.CreateSteamAudio(geometry, positions, engineAudio.minDistance, engineAudio.maxDistance,
            out steamAudio, out steamAudioClip, out steamReleaseTimes);
    }

    private void CreateThrusterAudio()
    {
        int seed = vehicleId != null ? StringComparer.Ordinal.GetHashCode(vehicleId) : 12345;
        thrusterAudio = ThrusterEffects.CreateAudioSource(gameObject,
            engineAudio.rolloffMode, engineAudio.minDistance, engineAudio.maxDistance,
            seed, out thrusterAudioClip);
    }

    private void UpdateThrusterAudio(bool firing, float deltaTime)
    {
        ThrusterEffects.UpdateAudio(thrusterAudio, firing, deltaTime);
    }

    private void ApplyEngineAudioState(bool powered)
    {
        if (engineAudio == null) return;
        if (powered && !engineAudio.isPlaying)
        {
            engineAudioPitch = isStarship ? Mathf.Lerp(0.4f, 1f, starshipEngineSpool)
                : Mathf.Lerp(0.35f, 1f, engineAudioVolume / 0.5f);
            engineAudio.pitch = engineAudioPitch;
            engineAudio.Play();
        }
    }

    private void UpdateEngineAudio()
    {
        if (engineAudio == null) return;

        bool powered = poweredOn.Value;
        if (isStarship)
        {
            UpdateStarshipEngineAudio(powered, Time.deltaTime);
            return;
        }
        UpdateVehicleEngineAudio(powered, Time.deltaTime);
    }

    private void UpdateVehicleEngineAudio(bool powered, float deltaTime)
    {
        engineAudioVolume = Mathf.MoveTowards(engineAudioVolume, powered ? 0.5f : 0f, deltaTime * 0.5f);
        engineAudioPitch = Mathf.MoveTowards(engineAudioPitch, powered ? 1f : 0.35f, deltaTime * 0.325f);
        engineAudio.volume = engineAudioVolume;
        engineAudio.pitch = engineAudioPitch;

        if (!powered && engineAudioVolume <= 0f && engineAudio.isPlaying)
            engineAudio.Stop();
    }

    private void UpdateStarshipEngineAudio(bool powered, float deltaTime)
    {
        starshipEngineSpool = Mathf.MoveTowards(starshipEngineSpool, powered ? 1f : 0f,
            deltaTime / (powered ? 3f : 2.5f));
        engineAudio.volume = 0.55f * starshipEngineSpool;
        engineAudio.pitch = Mathf.Lerp(0.4f, 1f, starshipEngineSpool);
        if (!powered && starshipEngineSpool <= 0f && engineAudio.isPlaying)
            engineAudio.Stop();
    }

    private void UpdateHoverEffects(bool hovering)
    {
        hoverEffectAmount = Mathf.MoveTowards(hoverEffectAmount, hovering ? 1f : 0f, 2f * Time.deltaTime);
        float swayAmount = hoverEffectAmount * Mathf.Clamp01(currentHoverHeight / HoverHeight);
        visuals.localPosition = new Vector3(
            Mathf.Sin(Time.time * 1.2f) * 0.04f * swayAmount,
            Mathf.Sin(Time.time * 1.8f) * 0.05f * swayAmount,
            0f);
        if (hoverLights != null)
            foreach (Light light in hoverLights)
            {
                if (light == null) continue;
                light.intensity = 5f * hoverEffectAmount;
                light.enabled = hoverEffectAmount > 0f;
            }
        if (isStarship) UpdateStarshipExhaust(hovering);
        UpdateHoverDust(hovering);
    }

    private bool HasExtraRechargeablePower()
    {
        foreach (InventorySlot slot in extraPowerSlots)
            if (slot.Count > 0 && slot.ItemId.ToString() == "rechargeable_power_cube") return true;
        return false;
    }

    private bool CanRechargeAt(GarageTerminal garage)
    {
        if (garage.IsRepairGarage) return false;
        return isStarship
            ? garage.IsStarport && garage.ContainsAuthorizedStarship(this, dimensions)
            : !garage.IsStarport && garage.ContainsVehicle(transform, dimensions);
    }

    private bool CanRechargeAtDeliveryTile(PlayerInventory inventory)
    {
        return !isStarship && inventory.ContainsDeliveryRechargeTile(transform, dimensions);
    }

    private bool CanRechargePower()
    {
        return !isStarship || IsLanded();
    }

    private bool IsStationaryForRecharge(Vector3 position, float yaw, double now)
    {
        if (!hasRechargePoseSample || position != previousRechargePosition
            || Mathf.Abs(Mathf.DeltaAngle(previousRechargeYaw, yaw)) > 0.001f)
        {
            lastRechargeMovementTime = now;
            previousRechargePosition = position;
            previousRechargeYaw = yaw;
        }
        hasRechargePoseSample = true;
        return now - lastRechargeMovementTime >= RechargeStationaryDelay;
    }

    private void ConsumeEnergy(float elapsed, float distanceTravelled, bool charging)
    {
        if (!poweredOn.Value) return;
        float remaining = IdleEnergyConsumptionPerSecond * elapsed
            + TravelEnergyConsumptionPerMeter * distanceTravelled;
        if (powerInstalled.Value && !(charging && powerRechargeable.Value))
        {
            float used = Mathf.Min(remaining, MaximumEnergy - powerEnergyUsed.Value);
            powerEnergyUsed.Value += used;
            remaining -= used;
        }

        for (int i = 0; i < extraPowerSlots.Count && remaining > 0f; i++)
        {
            InventorySlot slot = extraPowerSlots[i];
            if (slot.Count == 0 || (charging && slot.ItemId.ToString() == "rechargeable_power_cube")) continue;
            float used = Mathf.Min(remaining, MaximumEnergy - slot.EnergyUsed);
            if (used <= 0f) continue;
            slot.EnergyUsed += used;
            remaining -= used;
            extraPowerSlots[i] = slot;
        }
        vehicleStateSavePending = true;
        if (EnergyRemaining <= 0f)
        {
            poweredOn.Value = false;
            nextVehicleStateSave = 0f;
        }
    }

    private void RechargePower(float elapsed)
    {
        float amount = MaximumEnergy * elapsed / 120f;
        bool changed = false;
        if (powerInstalled.Value && powerRechargeable.Value && powerEnergyUsed.Value > 0f)
        {
            powerEnergyUsed.Value = Mathf.Max(0f, powerEnergyUsed.Value - amount);
            changed = true;
        }
        for (int i = 0; i < extraPowerSlots.Count; i++)
        {
            InventorySlot slot = extraPowerSlots[i];
            if (slot.Count == 0 || slot.ItemId.ToString() != "rechargeable_power_cube" || slot.EnergyUsed <= 0f)
                continue;
            slot.EnergyUsed = Mathf.Max(0f, slot.EnergyUsed - amount);
            extraPowerSlots[i] = slot;
            changed = true;
        }
        if (changed) vehicleStateSavePending = true;
    }

    private void RepairChassis(float elapsed)
    {
        if (elapsed <= 0f || chassisDamage.Value <= 0f) return;
        float repairAmount = maximumChassisIntegrity * elapsed / 120f;
        chassisDamage.Value = Mathf.Max(0f, chassisDamage.Value - repairAmount);
        vehicleStateSavePending = true;
    }

    public void ConfigureSpawn(string id, string assetId)
    {
        if (IsSpawned) throw new InvalidOperationException("Configure the vehicle before spawning.");
        spawnedVehicleId.Reset(new FixedString64Bytes(id));
        spawnedAssetId.Reset(new FixedString32Bytes(assetId));
    }

    private void OnGUI()
    {
        if (!IsSpawned || !IsClient || !ready.Value
            || !ShouldShowBars(NetworkManager.Singleton?.LocalClient?.PlayerObject)) return;
        Camera hudCamera = Camera.main;
        if (hudCamera == null) return;
        Vector3 screenPosition = hudCamera.WorldToScreenPoint(
            transform.position + Vector3.up * (dimensions.y + currentHoverHeight + 2.7f));
        if (screenPosition.z <= 0f) return;
        if (IsFreightBarge)
        {
            PlayerHAM.DrawPool(screenPosition.x - 72f, Screen.height - screenPosition.y - 14f,
                UsedCargoCapacity, new Color(0.15f, 0.75f, 0.9f),
                $"Capacity {UsedCargoCapacity} / {FreightBargeMaximumCargoCapacity}",
                FreightBargeMaximumCargoCapacity);
        }
        else
        {
            PlayerHAM.DrawPool(screenPosition.x - 72f, Screen.height - screenPosition.y - 14f,
                EnergyRemaining, new Color(0.15f, 0.75f, 0.9f),
                HasPower ? $"Energy {EnergyRemaining:0}%" : "No power cube");
        }
        PlayerHAM.DrawPool(screenPosition.x - 72f, Screen.height - screenPosition.y + 2f,
            ChassisIntegrity, new Color(0.85f, 0.48f, 0.12f),
            maximum: maximumChassisIntegrity);
    }

    private bool ShouldShowBars(NetworkObject localPlayer)
    {
        if (localPlayer == null) return false;
        if (IsSelectedOrRiddenBy(localPlayer)) return true;
        ulong partnerId = isFreightBarge ? towingVehicleId.Value : towedBargeId.Value;
        return TryGetLinkedVehicle(partnerId, out Vehicle partner) && partner.IsSelectedOrRiddenBy(localPlayer);
    }

    private bool IsSelectedOrRiddenBy(NetworkObject localPlayer)
    {
        PlayerInteraction interaction = localPlayer.GetComponent<PlayerInteraction>();
        return (interaction != null && interaction.SelectedTarget == transform)
            || (riderId.Value != NoRider && riderId.Value == localPlayer.NetworkObjectId);
    }

    public bool ApplyDamage(float amount)
    {
        if (float.IsNaN(amount) || float.IsInfinity(amount) || amount < 0f)
            throw new ArgumentOutOfRangeException(nameof(amount), "Damage must be finite and non-negative.");
        if (!IsServer || !IsSpawned || !IsReady || destroyed)
        {
            Debug.LogError("Chassis damage requires a ready vehicle on the server.", this);
            return false;
        }
        if (amount == 0f) return true;

        float newDamage = Mathf.Min(maximumChassisIntegrity, chassisDamage.Value + amount);
        bool willDestroy = newDamage >= maximumChassisIntegrity * 0.95f;
        VehicleInteraction riderInteraction = null;
        Vector3 exitPosition = default;
        if (willDestroy && IsOccupied)
        {
            if (!NetworkManager.SpawnManager.SpawnedObjects.TryGetValue(riderId.Value, out NetworkObject rider)
                || !rider.TryGetComponent(out riderInteraction) || !riderInteraction.IsRiding(this)
                || !TryGetSafeDestructionExit(riderInteraction, out exitPosition))
            {
                Debug.LogError("Cannot destroy an occupied vehicle without safely dismounting its rider.", this);
                return false;
            }
        }

        HostInventoryStore.SavedVehicle state = CreateSave();
        state.chassisDamage = newDamage;
        if (willDestroy)
        {
            state.destroyed = true;
            state.engineInstalled = false;
            state.extraEngineSlots.Clear();
            state.powerInstalled = false;
            state.extraPowerSlots.Clear();
            state.cargo.Clear();
            state.isOn = false;
        }
        if (!TrySave(state)) return false;
        chassisDamage.Value = newDamage;
        if (willDestroy)
        {
            destroyed = true;
            if (riderInteraction != null) riderInteraction.DismountForDestroyedVehicle(this, exitPosition);
            PlayExplosionClientRpc(geometry.position + Vector3.up * (dimensions.y * 0.5f));
            DespawnVehicle();
        }
        return true;
    }

    private void UpdateDamageSmoke()
    {
        if (!IsClient) return;
        float damageFraction = Mathf.Clamp01(chassisDamage.Value / maximumChassisIntegrity);
        if (damageFraction <= 0f && damageSmoke == null) return;
        if (damageSmoke == null)
        {
            if (damageSmokeMaterialMissing) return;
            Material particleMaterial = Resources.Load<Material>("HoverDust");
            if (particleMaterial == null)
            {
                damageSmokeMaterialMissing = true;
                Debug.LogError("Could not load the particle material for chassis smoke.", this);
                return;
            }
            damageSmokeMaterial = new Material(particleMaterial) { color = Color.white };
            GameObject smokeObject = new GameObject("Chassis damage smoke");
            smokeObject.transform.SetParent(geometry, false);
            smokeObject.transform.localPosition = Vector3.up * dimensions.y;
            damageSmoke = smokeObject.AddComponent<ParticleSystem>();
            ParticleSystem.MainModule main = damageSmoke.main;
            main.loop = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.5f, 3f);
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.4f, 1f);
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(0.2f, 0.19f, 0.18f, 0.65f), new Color(0.4f, 0.39f, 0.37f, 0.65f));
            ParticleSystemRenderer smokeRenderer = smokeObject.GetComponent<ParticleSystemRenderer>();
            smokeRenderer.sharedMaterial = damageSmokeMaterial;
            smokeRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            smokeRenderer.receiveShadows = false;
            ParticleSystem.ShapeModule shape = damageSmoke.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(dimensions.x * 0.7f, 0.1f, dimensions.z * 0.7f);
            ParticleSystem.SizeOverLifetimeModule size = damageSmoke.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.7f, 1f, 1.8f));
            Gradient fade = new Gradient();
            fade.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.8f, 0.2f),
                    new GradientAlphaKey(0f, 1f) });
            ParticleSystem.ColorOverLifetimeModule color = damageSmoke.colorOverLifetime;
            color.enabled = true;
            color.color = new ParticleSystem.MinMaxGradient(fade);
            ParticleSystem.VelocityOverLifetimeModule velocity = damageSmoke.velocityOverLifetime;
            velocity.enabled = true;
            velocity.space = ParticleSystemSimulationSpace.World;
            velocity.x = new ParticleSystem.MinMaxCurve(0f, 0f);
            velocity.y = new ParticleSystem.MinMaxCurve(0.5f, 1.5f);
            velocity.z = new ParticleSystem.MinMaxCurve(0f, 0f);
        }
        ParticleSystem.EmissionModule emission = damageSmoke.emission;
        emission.rateOverTime = damageFraction * 35f;
        if (damageFraction <= 0f)
        {
            nextDamageSparkTime = 0f;
            return;
        }
        if (!damageSmoke.isPlaying) damageSmoke.Play();
        if (nextDamageSparkTime <= 0f)
            nextDamageSparkTime = Time.time + UnityEngine.Random.Range(2f, 5f);
        else if (Time.time >= nextDamageSparkTime)
        {
            EmitDamageSparks();
            nextDamageSparkTime = Time.time + UnityEngine.Random.Range(2f, 5f);
        }
    }

    private void EmitDamageSparks()
    {
        Vector3 position = geometry.TransformPoint(
            UnityEngine.Random.Range(-0.4f, 0.4f) * dimensions.x, dimensions.y,
            UnityEngine.Random.Range(-0.4f, 0.4f) * dimensions.z);
        GameObject sparksObject = new GameObject("Chassis Damage Sparks");
        sparksObject.transform.position = position;
        ParticleSystem sparks = sparksObject.AddComponent<ParticleSystem>();
        sparks.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        ParticleSystem.MainModule main = sparks.main;
        main.duration = 0.3f;
        main.loop = false;
        main.playOnAwake = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.2f, 0.6f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(2f, 5f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.035f, 0.08f);
        main.startColor = new Color(4f, 3.2f, 1.2f);
        main.gravityModifier = 1.5f;
        main.maxParticles = 24;
        ParticleSystem.EmissionModule emission = sparks.emission;
        emission.rateOverTime = 0f;
        ParticleSystem.ShapeModule shape = sparks.shape;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = 0.08f;
        ParticleSystem.ColorOverLifetimeModule color = sparks.colorOverLifetime;
        color.enabled = true;
        Gradient fade = new Gradient();
        fade.SetKeys(
            new[] { new GradientColorKey(new Color(1f, 0.95f, 0.6f), 0f),
                new GradientColorKey(new Color(1f, 0.25f, 0.02f), 1f) },
            new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
        color.color = new ParticleSystem.MinMaxGradient(fade);
        ParticleSystemRenderer renderer = sparksObject.GetComponent<ParticleSystemRenderer>();
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;

        GameObject flashObject = new GameObject("Chassis Spark Flash");
        flashObject.transform.position = position;
        Light flash = flashObject.AddComponent<Light>();
        flash.type = LightType.Point;
        flash.color = new Color(1f, 0.7f, 0.3f);
        flash.intensity = 12f;
        flash.range = 5f;
        flash.shadows = LightShadows.None;
        sparks.Play();
        sparks.Emit(16);
        Destroy(flashObject, 0.15f);
        Destroy(sparksObject, 1f);
    }

    [ClientRpc]
    private void PlayExplosionClientRpc(Vector3 position)
    {
        GameObject effect = new GameObject("Vehicle explosion");
        effect.transform.position = position;
        ParticleSystem particles = effect.AddComponent<ParticleSystem>();
        particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        ParticleSystem.MainModule main = particles.main;
        main.loop = false;
        main.duration = 0.5f;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.5f, 1.5f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(3f, 9f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.5f, 1.5f);
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.25f, 0.02f), Color.yellow);
        ParticleSystem.EmissionModule emission = particles.emission;
        emission.rateOverTime = 0f;
        emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 60) });
        ParticleSystem.ShapeModule shape = particles.shape;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        particles.Play();
        Destroy(effect, 2f);
    }

    private static bool IsValidEnergyUsed(float value)
    {
        return !float.IsNaN(value) && !float.IsInfinity(value) && value >= 0f && value <= MaximumEnergy;
    }

    private void CreateHeadlights()
    {
        if (visuals == null || material == null)
        {
            Debug.LogError("Cannot create vehicle headlights without vehicle geometry.", this);
            return;
        }

        headlights = new GameObject("Headlights");
        headlights.transform.SetParent(visuals, false);
        headlights.transform.localPosition = new Vector3(0f, Mathf.Min(0.5f, dimensions.y * 0.5f),
            dimensions.z * 0.5f + 0.13f);
        headlightMaterial = RuntimeGlowMaterial.Create(
            new Color(0.7f, 0.75f, 0.8f), new Color(3f, 2.85f, 2.4f));
        if (headlightMaterial == null) return;

        for (int side = -1; side <= 1; side += 2)
        {
            GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube.name = side < 0 ? "Left Headlight Cube" : "Right Headlight Cube";
            cube.transform.SetParent(headlights.transform, false);
            cube.transform.localPosition = Vector3.right * (side * dimensions.x * 0.3f);
            cube.transform.localScale = Vector3.one * 0.25f;
            Collider cubeCollider = cube.GetComponent<Collider>();
            cubeCollider.enabled = false;
            Destroy(cubeCollider);
            Renderer cubeRenderer = cube.GetComponent<Renderer>();
            cubeRenderer.sharedMaterial = headlightMaterial;
            cubeRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            Light beam = cube.AddComponent<Light>();
            beam.type = LightType.Spot;
            beam.color = new Color(1f, 0.95f, 0.8f);
            beam.range = 100f;
            beam.spotAngle = 55f;
            beam.intensity = 1000f;
            beam.shadows = LightShadows.None;
            beam.enabled = false;
            headlightBeams[(side + 1) / 2] = beam;
        }
    }

    private void OnHeadlightsChanged(bool previous, bool current)
    {
        ApplyHeadlightState();
        UpdateRearLights();
    }

    private void ApplyHeadlightState()
    {
        if (headlightMaterial == null) return;
        headlightMaterial.SetColor("_EmissionColor",
            headlightsOn.Value ? new Color(3f, 2.85f, 2.4f) : Color.black);
        foreach (Light beam in headlightBeams)
            if (beam != null) beam.enabled = headlightsOn.Value;
    }

    private void CreateRearLights()
    {
        if (visuals == null || material == null)
        {
            Debug.LogError("Cannot create rear lights without vehicle geometry.", this);
            return;
        }

        rearLights = new GameObject("Rear Lights");
        rearLights.transform.SetParent(visuals, false);
        rearLights.transform.localPosition = new Vector3(0f, Mathf.Min(0.5f, dimensions.y * 0.5f),
            -dimensions.z * 0.5f - 0.13f);
        brakeLightMaterial = new Material(material.shader) { color = new Color(0.35f, 0.015f, 0.01f) };
        reverseLightMaterial = new Material(material.shader) { color = new Color(0.65f, 0.65f, 0.65f) };
        brakeLightMaterial.EnableKeyword("_EMISSION");
        reverseLightMaterial.EnableKeyword("_EMISSION");

        for (int side = -1; side <= 1; side++)
        {
            GameObject lamp = GameObject.CreatePrimitive(PrimitiveType.Cube);
            lamp.name = side == 0 ? "Reverse Light" : side < 0 ? "Left Brake Light" : "Right Brake Light";
            lamp.transform.SetParent(rearLights.transform, false);
            lamp.transform.localPosition = Vector3.right * (side * dimensions.x * 0.3f);
            lamp.transform.localScale = Vector3.one * 0.25f;
            Collider lampCollider = lamp.GetComponent<Collider>();
            lampCollider.enabled = false;
            Destroy(lampCollider);
            Renderer lampRenderer = lamp.GetComponent<Renderer>();
            lampRenderer.sharedMaterial = side == 0 ? reverseLightMaterial : brakeLightMaterial;
            lampRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            Light light = lamp.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = side == 0 ? Color.white : new Color(1f, 0.02f, 0.01f);
            light.range = side == 0 ? 6f : 3f;
            light.intensity = side == 0 ? 12f : 3f;
            light.shadows = LightShadows.None;
            light.enabled = false;
            if (side == 0) reverseLight = light;
            else brakeLights[(side + 1) / 2] = light;
        }
    }

    private void UpdateRearLights()
    {
        if (brakeLightMaterial == null || reverseLightMaterial == null) return;
        Vehicle source = this;
        if (isFreightBarge)
        {
            if (!TryGetLinkedVehicle(towingVehicleId.Value, out source))
                source = null;
        }
        bool mainLights = source != null && source.headlightsOn.Value;
        bool isBraking = source != null && source.braking.Value;
        bool isReversing = source != null && source.reversing.Value;
        bool brakeLightsOn = mainLights || isBraking;
        float intensity = isBraking ? 2f : 1f;
        brakeLightMaterial.SetColor("_EmissionColor",
            brakeLightsOn ? new Color(3f, 0.03f, 0.01f) * intensity : Color.black);
        foreach (Light light in brakeLights)
        {
            if (light == null) continue;
            light.enabled = brakeLightsOn;
            light.intensity = 3f * intensity;
        }

        double time = NetworkManager != null && NetworkManager.IsListening
            ? NetworkManager.ServerTime.Time : Time.time;
        bool reverseLit = isReversing && IsReverseLightPulseActive(time);
        if (reverseLight != null) reverseLight.enabled = reverseLit;
        reverseLightMaterial.SetColor("_EmissionColor", reverseLit ? Color.white * 10f : Color.black);
    }

    private static bool IsReverseLightPulseActive(double time)
    {
        return Math.Max(0d, time) % 1d < 0.5d;
    }

    private void CreateWarningLights()
    {
        if (visuals == null || material == null)
        {
            Debug.LogError("Cannot create vehicle warning lights without vehicle geometry.", this);
            return;
        }

        warningLightMaterial = new Material(material.shader)
            { color = isStarship ? Color.white : new Color(1f, 0.24f, 0.01f) };
        warningLightMaterial.EnableKeyword("_EMISSION");
        warningLightMaterial.SetColor("_EmissionColor", Color.black);
        string lightName = isStarship ? "Navigation Light" : "Warning Light";
        warningLights = new GameObject(isStarship ? "Navigation Lights" : "Warning Lights");
        warningLights.transform.SetParent(visuals, false);

        float side = dimensions.x * 0.5f + 0.04f;
        float end = dimensions.z * 0.5f + 0.04f;
        float bodyHeight = dimensions.y * 0.58f;
        Vector3[] positions =
        {
            new Vector3(-dimensions.x * 0.32f, bodyHeight, -end),
            new Vector3(dimensions.x * 0.32f, bodyHeight, -end),
            new Vector3(-dimensions.x * 0.38f, dimensions.y + 0.04f, -dimensions.z * 0.38f),
            new Vector3(dimensions.x * 0.38f, dimensions.y + 0.04f, -dimensions.z * 0.38f),
            new Vector3(-dimensions.x * 0.38f, dimensions.y + 0.04f, dimensions.z * 0.38f),
            new Vector3(dimensions.x * 0.38f, dimensions.y + 0.04f, dimensions.z * 0.38f),
            new Vector3(-side, bodyHeight, -dimensions.z * 0.32f),
            new Vector3(-side, bodyHeight, dimensions.z * 0.32f),
            new Vector3(side, bodyHeight, -dimensions.z * 0.32f),
            new Vector3(side, bodyHeight, dimensions.z * 0.32f)
        };
        if (isDestroyer)
        {
            Vector3[] destroyerPositions =
            {
                new Vector3(-dimensions.x * 0.32f, bodyHeight, end),
                new Vector3(dimensions.x * 0.32f, bodyHeight, end),
                new Vector3(-dimensions.x * 0.38f, 0.04f, -dimensions.z * 0.38f),
                new Vector3(dimensions.x * 0.38f, 0.04f, -dimensions.z * 0.38f),
                new Vector3(-dimensions.x * 0.38f, 0.04f, dimensions.z * 0.38f),
                new Vector3(dimensions.x * 0.38f, 0.04f, dimensions.z * 0.38f)
            };
            Vector3[] allPositions = new Vector3[positions.Length + destroyerPositions.Length];
            positions.CopyTo(allPositions, 0);
            destroyerPositions.CopyTo(allPositions, positions.Length);
            positions = allPositions;
        }
        warningLampLights = new Light[positions.Length];

        for (int i = 0; i < positions.Length; i++)
        {
            GameObject lamp = GameObject.CreatePrimitive(PrimitiveType.Cube);
            lamp.name = $"{lightName} {i + 1}";
            lamp.transform.SetParent(warningLights.transform, false);
            lamp.transform.localPosition = positions[i];
            lamp.transform.localScale = Vector3.one * (isDestroyer ? 0.8f : 0.32f);
            Collider lampCollider = lamp.GetComponent<Collider>();
            lampCollider.enabled = false;
            Destroy(lampCollider);
            Renderer lampRenderer = lamp.GetComponent<Renderer>();
            lampRenderer.sharedMaterial = warningLightMaterial;
            lampRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            Light glow = lamp.AddComponent<Light>();
            glow.type = LightType.Point;
            glow.color = isStarship ? Color.white : new Color(1f, 0.22f, 0.015f);
            glow.range = isDestroyer ? 5f : 2f;
            glow.intensity = 3f;
            glow.shadows = LightShadows.None;
            glow.enabled = false;
            warningLampLights[i] = glow;
        }
    }

    private void OnWarningLightsChanged(bool previous, bool current) => UpdateWarningLights();

    private void UpdateWarningLights()
    {
        if (warningLightMaterial == null) return;

        bool enabled = CanToggleWarningLights && warningLightsOn.Value;
        if (isFreightBarge && TryGetLinkedVehicle(towingVehicleId.Value, out Vehicle tractor))
            enabled = tractor.canTowBarge && tractor.warningLightsOn.Value;

        bool lit = enabled && IsWarningLightPulseActive(Time.time);
        if (lit == warningLightsLit) return;

        warningLightsLit = lit;
        warningLightMaterial.SetColor("_EmissionColor",
            lit ? (isStarship ? Color.white * 12f : new Color(12f, 3.2f, 0.08f)) : Color.black);
        foreach (Light glow in warningLampLights)
            if (glow != null) glow.enabled = lit;
    }

    private static bool IsWarningLightPulseActive(float time)
    {
        float cycleTime = Mathf.Repeat(time, WarningFlashCycle);
        return cycleTime < WarningFlashDuration
            || (cycleTime >= WarningFlashDuration + WarningFlashGap
                && cycleTime < WarningFlashDuration * 2f + WarningFlashGap);
    }

    private void CreateHoverLights()
    {
        int count = isFreightBarge ? 3 : 1;
        hoverLights = new Light[count];
        for (int i = 0; i < count; i++)
        {
            GameObject lightObject = new GameObject("Hover Glow");
            lightObject.transform.SetParent(visuals, false);
            float z = count == 1 ? 0f : (i - 1) * dimensions.z / 3f;
            lightObject.transform.localPosition = new Vector3(0f, 0.1f, z);
            lightObject.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            Light light = lightObject.AddComponent<Light>();
            light.type = LightType.Spot;
            light.color = new Color(0.2f, 0.8f, 1f);
            light.range = 5f;
            light.spotAngle = 120f;
            light.shadows = LightShadows.None;
            light.enabled = false;
            hoverLights[i] = light;
        }
    }

    private void CreateHoverDust()
    {
        bool heavyDust = canTowBarge || isFreightBarge || isStarship;
        hoverDust = ThrusterEffects.CreateDust(transform, heavyDust, isStarship, out starshipDustSizeCurve);
        starshipDustSizeMultiplier = 10f;
    }

    private float ThrusterWidth() => ThrusterEffects.GetWidth(dimensions);

    private Vector3 ThrusterPosition(int index)
    {
        return ThrusterEffects.GetPosition(dimensions, engineSlotCount, index);
    }

    private void CreateStarshipExhaust()
    {
        ParticleSystemRenderer dustRenderer = hoverDust.GetComponent<ParticleSystemRenderer>();
        Vector3[] positions = new Vector3[engineSlotCount];
        for (int i = 0; i < positions.Length; i++)
            positions[i] = ThrusterPosition(i);
        if (!ThrusterEffects.TryCreate(visuals, positions, ThrusterWidth(), dustRenderer.mesh, exhaustMaterial,
            out starshipExhaust, out starshipFlames, out starshipThrusterLights, out exhaustMaterial))
            return;
        starshipFlamesInOrbit = false;
    }

    private void UpdateStarshipExhaust(bool powered)
    {
        if (starshipExhaust == null) return;
        float height = transform.position.y;
        if (powered && hasFlightVisualSample)
        {
            if (height > previousFlightVisualHeight + 0.0001f)
            {
                lastAscentTime = Time.time;
                lastDescentTime = float.NegativeInfinity;
            }
            else if (height < previousFlightVisualHeight - 0.0001f)
            {
                lastDescentTime = Time.time;
                lastAscentTime = float.NegativeInfinity;
            }
        }
        previousFlightVisualHeight = height;
        hasFlightVisualSample = true;
        bool ascending = powered && Time.time - lastAscentTime < 0.15f;
        bool inOrbit = IsInOrbit;
        UpdateThrusterAudio(ascending, Time.deltaTime);
        ThrusterEffects.Update(starshipExhaust, starshipFlames, starshipThrusterLights,
            powered, ascending, inOrbit, ref starshipFlamesInOrbit);
        if (!powered)
        {
            lastAscentTime = float.NegativeInfinity;
            lastDescentTime = float.NegativeInfinity;
        }
    }

    private void UpdateHoverDust(bool hovering)
    {
        if (hoverDust == null) return;
        if (isStarship)
        {
            UpdateStarshipDust(hovering);
            return;
        }
        if (!hovering)
        {
            if (hoverDust.isPlaying || hoverDust.particleCount > 0)
                hoverDust.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            dustEmissionRemainder = 0f;
            return;
        }

        if (!hoverDust.isPlaying) hoverDust.Play();
        float rate = isFreightBarge ? 420f : canTowBarge ? 300f
            : Mathf.Min(120f, 45f + (float)dimensions.x * dimensions.z * 2f);
        dustEmissionRemainder += rate * Time.deltaTime;
        int count = Mathf.Min(Mathf.FloorToInt(dustEmissionRemainder), 120);
        dustEmissionRemainder -= Mathf.Floor(dustEmissionRemainder);
        for (int i = 0; i < count; i++)
        {
            Vector3 offset = new Vector3(
                UnityEngine.Random.Range(-dimensions.x * 0.5f - 0.6f, dimensions.x * 0.5f + 0.6f),
                0f,
                UnityEngine.Random.Range(-dimensions.z * 0.5f - 0.6f, dimensions.z * 0.5f + 0.6f));
            Vector3 sample = transform.position + transform.rotation * offset;
            if (!TryFindDustGround(sample, 6f, out RaycastHit ground)) continue;

            Vector3 outward = Vector3.ProjectOnPlane(transform.rotation * offset, ground.normal).normalized;
            if (outward.sqrMagnitude < 0.01f) outward = transform.right;
            ParticleSystem.EmitParams particle = new ParticleSystem.EmitParams
            {
                position = ground.point + ground.normal * 0.12f,
                velocity = outward * UnityEngine.Random.Range(2f, 4f) + ground.normal * 0.15f
            };
            hoverDust.Emit(particle, 1);
        }
    }

    private void UpdateStarshipDust(bool hovering)
    {
        if (ThrusterEffects.UpdateDust(hoverDust, transform, visuals, thrusterDustPositions,
            ThrusterWidth(), thrusterDustRemainders, dustGroundHits, hovering,
            Time.time - lastDescentTime < 0.15f, IsLanded(), ref starshipDustContactArmed,
            starshipDustSizeCurve, ref starshipDustSizeMultiplier, Time.deltaTime))
            HandleTouchdown();
    }

    private bool TryFindDustGround(Vector3 sample, float rayDistance, out RaycastHit ground)
    {
        return ThrusterEffects.TryFindDustGround(sample, rayDistance, dustGroundHits, isStarship, out ground);
    }

    public HostInventoryStore.SavedVehicle CreateSave()
    {
        HostInventoryStore.SavedVehicle state = new HostInventoryStore.SavedVehicle
        {
            vehicleId = vehicleId,
            assetId = spawnedAssetId.Value.ToString(),
            ownerPlayerId = ownerPlayerId,
            x = parkedPosition.Value.x,
            y = parkedPosition.Value.y,
            z = parkedPosition.Value.z,
            yaw = parkedYaw.Value,
            engineInstalled = engineInstalled.Value,
            engineQuality = engineQuality.Value,
            engineSpeed = engineSpeed.Value,
            engineExperimentPoints = engineExperimentPoints.Value,
            powerInstalled = powerInstalled.Value,
            powerRechargeable = powerRechargeable.Value,
            powerQuality = powerQuality.Value,
            powerEnergyUsed = powerEnergyUsed.Value,
            chassisDamage = chassisDamage.Value,
            starterCubesGranted = true,
            isOn = poweredOn.Value,
            extraEngineSlots = new List<HostInventoryStore.SavedEngineSlot>(),
            extraPowerSlots = new List<HostInventoryStore.SavedPowerSlot>()
        };
        foreach (InventorySlot slot in extraEngineSlots)
            state.extraEngineSlots.Add(new HostInventoryStore.SavedEngineSlot
            {
                installed = slot.Count > 0,
                quality = slot.Quality,
                speed = slot.Speed,
                experimentPoints = slot.ExperimentPoints
            });
        foreach (InventorySlot slot in extraPowerSlots)
            state.extraPowerSlots.Add(new HostInventoryStore.SavedPowerSlot
            {
                installed = slot.Count > 0,
                rechargeable = slot.ItemId.ToString() == "rechargeable_power_cube",
                quality = slot.Quality,
                energyUsed = slot.EnergyUsed
            });
        foreach (InventorySlot slot in cargo)
        {
            state.cargo.Add(new HostInventoryStore.SavedItem
            {
                itemId = slot.ItemId.ToString(),
                itemName = slot.ItemName.ToString(),
                count = slot.Count,
                quality = slot.Quality,
                conductivity = slot.Conductivity,
                speed = slot.Speed,
                experimentPoints = slot.ExperimentPoints,
                energyUsed = slot.EnergyUsed,
                potentialEnergy = slot.PotentialEnergy,
                coldResistance = slot.ColdResistance,
                decayResistance = slot.DecayResistance,
                entangleResistance = slot.EntangleResistance
            });
        }
        return state;
    }

    internal void InstallStartingCubes(HostInventoryStore.SavedVehicle state)
    {
        state.starterCubesGranted = true;
        if (isFreightBarge) return;
        if (!state.engineInstalled)
        {
            state.engineInstalled = true;
            state.engineQuality = 0;
            state.engineSpeed = 0;
            state.engineExperimentPoints = 0;
        }
        if (state.extraEngineSlots == null) state.extraEngineSlots = new List<HostInventoryStore.SavedEngineSlot>();
        while (state.extraEngineSlots.Count < engineSlotCount - 1) state.extraEngineSlots.Add(default);
        for (int i = 0; i < state.extraEngineSlots.Count; i++)
            if (!state.extraEngineSlots[i].installed)
                state.extraEngineSlots[i] = new HostInventoryStore.SavedEngineSlot { installed = true };
        if (!state.powerInstalled)
        {
            state.powerInstalled = true;
            state.powerRechargeable = true;
            state.powerQuality = 0;
            state.powerEnergyUsed = 0f;
        }
        if (state.extraPowerSlots == null) state.extraPowerSlots = new List<HostInventoryStore.SavedPowerSlot>();
        while (state.extraPowerSlots.Count < powerSlotCount - 1) state.extraPowerSlots.Add(default);
        for (int i = 0; i < state.extraPowerSlots.Count; i++)
            if (!state.extraPowerSlots[i].installed)
                state.extraPowerSlots[i] = new HostInventoryStore.SavedPowerSlot { installed = true, rechargeable = true };
    }

    public void ApplySave(HostInventoryStore.SavedVehicle state)
    {
        ownerPlayerId = state.ownerPlayerId;
        engineInstalled.Value = state.engineInstalled;
        engineQuality.Value = state.engineQuality;
        engineSpeed.Value = state.engineSpeed;
        engineExperimentPoints.Value = state.engineExperimentPoints;
        InitializeExtraEngineSlots();
        for (int i = 0; i < extraEngineSlots.Count; i++)
        {
            HostInventoryStore.SavedEngineSlot slot = state.extraEngineSlots != null && i < state.extraEngineSlots.Count
                ? state.extraEngineSlots[i] : default;
            extraEngineSlots[i] = slot.installed
                ? new InventorySlot("engine_cube", "Engine Cube", 1, slot.quality, slot.speed, slot.experimentPoints)
                : default;
        }
        powerInstalled.Value = state.powerInstalled;
        powerRechargeable.Value = state.powerRechargeable;
        powerQuality.Value = state.powerQuality;
        powerEnergyUsed.Value = state.powerEnergyUsed;
        chassisDamage.Value = state.chassisDamage;
        InitializeExtraPowerSlots();
        for (int i = 0; i < extraPowerSlots.Count; i++)
        {
            HostInventoryStore.SavedPowerSlot slot = state.extraPowerSlots != null && i < state.extraPowerSlots.Count
                ? state.extraPowerSlots[i] : default;
            extraPowerSlots[i] = slot.installed
                ? new InventorySlot(slot.rechargeable ? "rechargeable_power_cube" : "power_cube",
                    slot.rechargeable ? "Rechargeable Power Cube" : "Power Cube", 1, slot.quality, energyUsed: slot.energyUsed)
                : default;
        }
        poweredOn.Value = state.isOn;
        cargo.Clear();
        foreach (HostInventoryStore.SavedItem item in state.cargo)
            cargo.Add(new InventorySlot(item.itemId, item.itemName, item.count, item.quality,
                item.speed, item.experimentPoints, item.conductivity, item.energyUsed,
                item.potentialEnergy, item.coldResistance, item.decayResistance, item.entangleResistance));
        vehicleStateSavePending = false;
    }

    private void InitializeExtraEngineSlots()
    {
        while (extraEngineSlots.Count < engineSlotCount - 1) extraEngineSlots.Add(default);
        while (extraEngineSlots.Count > engineSlotCount - 1) extraEngineSlots.RemoveAt(extraEngineSlots.Count - 1);
    }

    private bool HasAllSavedEngines(HostInventoryStore.SavedVehicle state)
    {
        if (!state.engineInstalled) return false;
        if (engineSlotCount == 1) return true;
        if (state.extraEngineSlots == null || state.extraEngineSlots.Count != engineSlotCount - 1) return false;
        foreach (HostInventoryStore.SavedEngineSlot slot in state.extraEngineSlots)
            if (!slot.installed) return false;
        return true;
    }

    private void InitializeExtraPowerSlots()
    {
        while (extraPowerSlots.Count < powerSlotCount - 1) extraPowerSlots.Add(default);
        while (extraPowerSlots.Count > powerSlotCount - 1) extraPowerSlots.RemoveAt(extraPowerSlots.Count - 1);
    }

    private static bool HasUsablePower(HostInventoryStore.SavedVehicle state)
    {
        if (state.powerInstalled && state.powerEnergyUsed < MaximumEnergy) return true;
        if (state.extraPowerSlots != null)
            foreach (HostInventoryStore.SavedPowerSlot slot in state.extraPowerSlots)
                if (slot.installed && slot.energyUsed < MaximumEnergy) return true;
        return false;
    }

    internal static void RemovePowerCube(HostInventoryStore.SavedVehicle state, int index)
    {
        if (index == 0)
        {
            state.powerInstalled = false;
            state.powerRechargeable = false;
            state.powerQuality = 0;
            state.powerEnergyUsed = 0f;
        }
        else state.extraPowerSlots[index - 1] = default;
        if (!HasUsablePower(state)) state.isOn = false;
    }

    public bool TrySetPower(bool value, ulong requesterId)
    {
        if (isFreightBarge || !IsServer || !IsReady || (IsOccupied && riderId.Value != requesterId)
            || (value && (!HasEngine || !HasPower || EnergyRemaining <= 0f))) return false;
        HostInventoryStore.SavedVehicle state = CreateSave();
        state.isOn = value;
        if (!TrySave(state)) return false;
        poweredOn.Value = value;
        vehicleStateSavePending = false;
        return true;
    }

    public bool TryToggleHeadlights(ulong requesterId)
    {
        if (isFreightBarge || !IsServer || !IsReady || (IsOccupied && riderId.Value != requesterId)) return false;
        headlightsOn.Value = !headlightsOn.Value;
        return true;
    }

    internal bool SetDrivingState(ulong requesterId, bool isBraking, bool isReversing)
    {
        if (!IsServer || !IsReady || !IsOn || riderId.Value != requesterId) return false;
        braking.Value = isBraking;
        reversing.Value = isReversing;
        return true;
    }

    public bool TryToggleWarningLights(ulong requesterId)
    {
        if (!CanToggleWarningLights || !IsServer || !IsReady || (IsOccupied && riderId.Value != requesterId)) return false;
        warningLightsOn.Value = !warningLightsOn.Value;
        if (warningLightsOn.Value) navigationLightFines.Reset();
        return true;
    }

    private void UpdateNavigationLightFine()
    {
        if (!IsFlyingWithoutNavigationLights()
            || !NetworkManager.SpawnManager.SpawnedObjects.TryGetValue(riderId.Value, out NetworkObject pilot))
        {
            navigationLightFines.Reset();
            missingNavigationPilotReported = false;
            return;
        }
        if (!pilot.TryGetComponent(out PlayerInventory inventory))
        {
            if (!missingNavigationPilotReported)
                Debug.LogError("Cannot charge navigation light fines: pilot inventory is missing.", this);
            missingNavigationPilotReported = true;
            navigationLightFines.Reset();
            return;
        }
        missingNavigationPilotReported = false;
        if (!inventory.IsReady)
        {
            navigationLightFines.Reset();
            return;
        }
        double now = NetworkManager.ServerTime.Time;
        int fine = navigationLightFines.Update(riderId.Value, now, out bool started);
        if (started) inventory.WarnNavigationLightsOff();
        if (fine > 0) navigationLightFines.RecordAttempt(now, inventory.TryChargeNavigationLightFine(fine));
    }

    private bool IsFlyingWithoutNavigationLights()
    {
        return isStarship && IsOccupied && !warningLightsOn.Value && !IsLanded();
    }

    public bool TryMount(PlayerInteraction player)
    {
        if (player == null || isFreightBarge || !IsServer || !IsReady || IsOccupied
            || (isStarship && !IsLanded())) return false;
        return TryRestoreMount(player);
    }

    internal void SetStoredShipOwner(string playerId)
    {
        ownerPlayerId = playerId;
    }

    internal bool TryStoreStarship(string playerId)
    {
        if (!IsServer || !IsSpawned || !IsReady || !isStarship || IsOccupied || !AreStoragePowerAndLightsOff
            || string.IsNullOrWhiteSpace(playerId)
            || (!string.IsNullOrEmpty(ownerPlayerId) && ownerPlayerId != playerId)) return false;
        HostInventoryStore.SavedVehicle state = CreateSave();
        state.ownerPlayerId = playerId;
        state.stored = true;
        if (!TrySave(state)) return false;
        ownerPlayerId = playerId;
        vehicleStateSavePending = false;
        DespawnVehicle();
        return true;
    }

    private void DespawnVehicle()
    {
        NetworkObject.Despawn(!NetworkObject.InScenePlaced);
    }

    internal bool TryRestoreMount(PlayerInteraction player)
    {
        if (player == null || isFreightBarge || !IsServer || !IsReady || IsOccupied) return false;
        PlayerInventory pilotInventory = player.GetComponent<PlayerInventory>();
        lastPilotPlayerId = pilotInventory != null ? pilotInventory.AuthenticatedPlayerId : null;
        riderId.Value = player.NetworkObjectId;
        return true;
    }

    public bool Dismount(PlayerInteraction player)
    {
        if (!IsServer || riderId.Value != player.NetworkObjectId) return false;
        CharacterController controller = player.GetComponent<CharacterController>();
        float footOffset = controller.height * 0.5f - controller.center.y;
        parkedPosition.Value = player.transform.position - Vector3.up * footOffset;
        parkedYaw.Value = player.transform.eulerAngles.y;
        bool saved = TrySave(CreateSave());
        riderId.Value = NoRider;
        return saved;
    }

    public bool IsLanded()
    {
        return IsLandedAt(transform.position, transform.rotation);
    }

    internal bool IsRiderLanded(CharacterController rider)
    {
        return IsLandedAt(RiderGeometryPosition(rider), rider.transform.rotation);
    }

    private bool IsLandedAt(Vector3 position, Quaternion rotation)
    {
        if (TryGetFlightGroundHeight(position, out float height)
            && Mathf.Abs(position.y - height) <= 0.25f) return true;
        UnevenGround terrain = FindAnyObjectByType<UnevenGround>();
        Collider ground = terrain != null ? terrain.GetComponent<Collider>() : null;
        if (ground == null || bodyCollider == null) return false;
        Physics.SyncTransforms();
        Vector3 halfExtents = Vector3.Scale(bodyCollider.size, geometry.lossyScale) * 0.5f;
        Vector3 center = position + rotation * Vector3.Scale(bodyCollider.center, geometry.lossyScale);
        foreach (RaycastHit hit in Physics.BoxCastAll(center, halfExtents,
            Vector3.down, rotation, 0.25f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            if (hit.collider == ground) return true;
        return false;
    }

    public bool TryGetFlightGroundHeight(Vector3 position, out float height)
    {
        StarportEnvironment starport = FindAnyObjectByType<StarportEnvironment>();
        if (starport != null && starport.TryGetPadSurfaceHeight(position, out height))
            return true;
        UnevenGround terrain = FindAnyObjectByType<UnevenGround>();
        Collider ground = terrain != null ? terrain.GetComponent<Collider>() : null;
        if (ground != null)
        {
            Bounds bounds = ground.bounds;
            Vector3 origin = new Vector3(position.x, bounds.max.y + 1f, position.z);
            if (ground.Raycast(new Ray(origin, Vector3.down), out RaycastHit hit, bounds.size.y + 2f))
            {
                height = hit.point.y;
                return true;
            }
        }
        height = 0f;
        return false;
    }

    private void OnRiderChanged(ulong previous, ulong current)
    {
        if (IsServer)
        {
            navigationLightFines.Reset();
            braking.Value = false;
            reversing.Value = false;
        }

        hasRiderSample = false;
        RefreshRiderCollision();
    }

    public void RefreshRiderCollision()
    {
        NetworkObject rider = null;
        if (IsOccupied && NetworkManager != null)
            NetworkManager.SpawnManager.SpawnedObjects.TryGetValue(riderId.Value, out rider);

        if (collisionIgnoredRider != rider)
        {
            ClearRiderCollisionIgnore();
            collisionIgnoredRider = rider;
            if (rider != null) ignoredRiderColliders = rider.GetComponents<Collider>();
        }

        if (bodyCollider == null || !bodyCollider.enabled || ignoredRiderColliders == null) return;
        foreach (Collider collider in ignoredRiderColliders)
        {
            if (collider != null && collider.enabled && collider.gameObject.activeInHierarchy
                && !Physics.GetIgnoreCollision(collider, bodyCollider))
                Physics.IgnoreCollision(collider, bodyCollider, true);
        }
    }

    private void ClearRiderCollisionIgnore()
    {
        if (bodyCollider != null && ignoredRiderColliders != null)
        {
            foreach (Collider collider in ignoredRiderColliders)
            {
                if (collider != null && collider.enabled && collider.gameObject.activeInHierarchy)
                    Physics.IgnoreCollision(collider, bodyCollider, false);
            }
        }
        collisionIgnoredRider = null;
        ignoredRiderColliders = null;
    }

    private bool TryGetLinkedVehicle(ulong id, out Vehicle vehicle)
    {
        vehicle = null;
        return id != NoRider && NetworkManager != null
            && NetworkManager.SpawnManager.SpawnedObjects.TryGetValue(id, out NetworkObject obj)
            && obj != null && obj.TryGetComponent(out vehicle) && vehicle.IsReady;
    }

    private Vector3 HitchPosition(Vector3 position, Quaternion rotation, bool front)
    {
        return position + rotation * new Vector3(0f, 0f,
            (front ? 1f : -1f) * (dimensions.z * 0.5f + HitchExtension));
    }

    private void TryAttachNearbyBarge()
    {
        Vector3 rear = HitchPosition(transform.position, transform.rotation, false);
        if (recentlyDetachedBargeId != NoRider)
        {
            if (TryGetLinkedVehicle(recentlyDetachedBargeId, out Vehicle detached))
            {
                Vector3 separation = detached.HitchPosition(detached.transform.position, detached.transform.rotation, true) - rear;
                separation.y = 0f;
                if (separation.sqrMagnitude <= 1.5f * 1.5f) return;
            }
            recentlyDetachedBargeId = NoRider;
        }
        foreach (NetworkObject obj in NetworkManager.SpawnManager.SpawnedObjects.Values)
        {
            if (obj == null || !obj.TryGetComponent(out Vehicle barge) || !barge.isFreightBarge
                || !barge.IsReady || barge.towingVehicleId.Value != NoRider) continue;
            if (!IsBargeInHitchRange(barge)) continue;
            if (!barge.TryCalculateBargePose(transform.position, transform.rotation, out Vector3 position,
                    out Quaternion rotation, this)
                || !barge.IsBargePoseClear(position, rotation, this)) continue;
            if (Physics.ComputePenetration(barge.bodyCollider, position + Vector3.up * barge.currentHoverHeight, rotation,
                    bodyCollider, geometry.position, transform.rotation, out _, out _)) continue;
            barge.towingVehicleId.Value = NetworkObjectId;
            towedBargeId.Value = barge.NetworkObjectId;
            break;
        }
    }

    private bool IsBargeInHitchRange(Vehicle barge)
    {
        Vector3 rear = HitchPosition(transform.position, transform.rotation, false);
        Vector3 difference = barge.HitchPosition(barge.transform.position, barge.transform.rotation, true) - rear;
        if (Mathf.Abs(difference.y) > 2f) return false;
        difference.y = 0f;
        return difference.sqrMagnitude <= 0.75f * 0.75f
            && Vector3.Dot(transform.forward, barge.transform.forward) >= 0.94f;
    }

    public bool TryDetachBarge(ulong requesterId)
    {
        if (!IsServer || !IsReady || (IsOccupied && riderId.Value != requesterId)
            || !TryGetLinkedVehicle(towedBargeId.Value, out Vehicle barge)) return false;
        if (!barge.TrySave(barge.CreateSave())) return false;
        recentlyDetachedBargeId = barge.NetworkObjectId;
        barge.towingVehicleId.Value = NoRider;
        towedBargeId.Value = NoRider;
        return true;
    }

    private bool TryCalculateBargePose(Vector3 tractorPosition, Quaternion tractorRotation,
        out Vector3 position, out Quaternion rotation, Vehicle tractor = null)
    {
        position = transform.position;
        rotation = transform.rotation;
        if (tractor == null && !TryGetLinkedVehicle(towingVehicleId.Value, out tractor)) return false;
        Vector3 hitch = tractor.HitchPosition(tractorPosition, tractorRotation, false);
        Vector3 direction = hitch - transform.position;
        direction.y = 0f;
        if (direction.sqrMagnitude < 0.0001f) return false;
        direction.Normalize();
        rotation = Quaternion.LookRotation(direction, Vector3.up);
        position = hitch - direction * (dimensions.z * 0.5f + HitchExtension);
        if (!TryGetBargeGroundHeight(position, out float height)) return false;
        position.y = height;
        return true;
    }

    private bool TryGetBargeGroundHeight(Vector3 position, out float height)
    {
        height = float.NegativeInfinity;
        foreach (RaycastHit hit in Physics.RaycastAll(position + Vector3.up * 100f, Vector3.down, 200f,
                     Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
        {
            if ((hit.collider.GetComponent<GroundGrid>() != null || hit.collider is TerrainCollider)
                && hit.point.y > height)
                height = hit.point.y;
        }
        return height != float.NegativeInfinity || TryGetGroundHeight(position, out height);
    }

    private bool IsBargePoseClear(Vector3 position, Quaternion rotation, Vehicle tractor)
    {
        Vector3 oldGeometryPosition = geometry.position;
        Vector3 newGeometryPosition = position + Vector3.up * currentHoverHeight;
        Vector3 halfExtents = Vector3.Scale(bodyCollider.size, geometry.lossyScale) * 0.5f;
        Vector3 center = newGeometryPosition + rotation * Vector3.Scale(bodyCollider.center, geometry.lossyScale);
        Collider[] overlaps = Physics.OverlapBox(center, halfExtents, rotation, ~0, QueryTriggerInteraction.Ignore);
        foreach (Collider obstacle in overlaps)
        {
            if (obstacle == null || obstacle.transform.IsChildOf(transform)
                || obstacle.transform.IsChildOf(tractor.transform)
                || obstacle.GetComponent<GroundGrid>() != null || obstacle is TerrainCollider) continue;
            if (Physics.ComputePenetration(bodyCollider, newGeometryPosition, rotation,
                    obstacle, obstacle.transform.position, obstacle.transform.rotation, out _, out float newDepth)
                && (!Physics.ComputePenetration(bodyCollider, oldGeometryPosition, transform.rotation,
                        obstacle, obstacle.transform.position, obstacle.transform.rotation, out _, out float oldDepth)
                    || newDepth > oldDepth + 0.001f))
                return false;
        }
        Vector3 displacement = newGeometryPosition - oldGeometryPosition;
        float distance = displacement.magnitude;
        if (distance > 0.001f)
        {
            Vector3 oldCenter = oldGeometryPosition + transform.rotation * Vector3.Scale(bodyCollider.center, geometry.lossyScale);
            foreach (RaycastHit hit in Physics.BoxCastAll(oldCenter, halfExtents, displacement / distance,
                         transform.rotation, distance, ~0, QueryTriggerInteraction.Ignore))
            {
                if (hit.collider == null || hit.collider.transform.IsChildOf(transform)
                    || hit.collider.transform.IsChildOf(tractor.transform)
                    || hit.collider.GetComponent<GroundGrid>() != null || hit.collider is TerrainCollider
                    || hit.distance <= 0.001f)
                    continue;
                return false;
            }
        }
        return true;
    }

    private bool IsBargeMovementClear(Vector3 tractorPosition, Quaternion tractorRotation)
    {
        if (!TryGetLinkedVehicle(towedBargeId.Value, out Vehicle barge)) return true;
        if (!barge.TryCalculateBargePose(tractorPosition, tractorRotation, out Vector3 position,
                out Quaternion rotation, this) || !barge.IsBargePoseClear(position, rotation, this))
            return false;
        Vector3 bargeGeometryPosition = position + Vector3.up * barge.currentHoverHeight;
        Vector3 tractorGeometryPosition = tractorPosition + Vector3.up * currentHoverHeight;
        return !Physics.ComputePenetration(barge.bodyCollider, bargeGeometryPosition, rotation,
            bodyCollider, tractorGeometryPosition, tractorRotation, out _, out _);
    }

    private void SaveMovedPosition()
    {
        if (Time.time < nextPositionSave
            || ((parkedPosition.Value - lastSavedPosition).sqrMagnitude <= 0.01f
                && Mathf.Abs(Mathf.DeltaAngle(lastSavedYaw, parkedYaw.Value)) <= 1f)) return;
        nextPositionSave = Time.time + 1f;
        if (TrySave(CreateSave()))
        {
            lastSavedPosition = parkedPosition.Value;
            lastSavedYaw = parkedYaw.Value;
        }
    }

    public Quaternion ConstrainRiderRotation(CharacterController rider, Quaternion desiredRotation)
    {
        Physics.SyncTransforms();
        Quaternion current = Quaternion.Euler(0f, rider.transform.eulerAngles.y, 0f);
        float angle = Mathf.DeltaAngle(current.eulerAngles.y, desiredRotation.eulerAngles.y);
        int steps = Mathf.CeilToInt(Mathf.Abs(angle));
        Vector3 position = RiderGeometryPosition(rider);
        Vector3 halfExtents = Vector3.Scale(bodyCollider.size, geometry.lossyScale) * 0.5f;

        for (int i = 1; i <= steps; i++)
        {
            Quaternion candidate = Quaternion.Euler(0f, current.eulerAngles.y + angle * i / steps, 0f);
            Vector3 tractorPosition = position - Vector3.up * currentHoverHeight;
            if (!IsBargeMovementClear(tractorPosition, candidate))
                return Quaternion.Euler(0f, current.eulerAngles.y + angle * (i - 1) / steps, 0f);
            Vector3 center = position + candidate * Vector3.Scale(bodyCollider.center, geometry.lossyScale);
            Collider[] overlaps = Physics.OverlapBox(center, halfExtents, candidate,
                ~0, QueryTriggerInteraction.Ignore);
            foreach (Collider obstacle in overlaps)
            {
                if (!IsBlockingCollider(obstacle, rider)) continue;
                if (Physics.ComputePenetration(bodyCollider, position, candidate,
                        obstacle, obstacle.transform.position, obstacle.transform.rotation,
                        out _, out float candidateDepth)
                    && (!Physics.ComputePenetration(bodyCollider, position, current,
                            obstacle, obstacle.transform.position, obstacle.transform.rotation,
                            out _, out float currentDepth)
                        || candidateDepth > currentDepth + 0.001f))
                    return Quaternion.Euler(0f, current.eulerAngles.y + angle * (i - 1) / steps, 0f);
            }
        }
        return desiredRotation;
    }

    public Vector3 ConstrainRiderMovement(CharacterController rider, Vector3 movement)
    {
        float distance = movement.magnitude;
        if (distance <= 0f) return movement;

        Physics.SyncTransforms();
        Quaternion rotation = Quaternion.Euler(0f, rider.transform.eulerAngles.y, 0f);
        Vector3 position = RiderGeometryPosition(rider);
        Vector3 halfExtents = Vector3.Scale(bodyCollider.size, geometry.lossyScale) * 0.5f;
        Vector3 center = position + rotation * Vector3.Scale(bodyCollider.center, geometry.lossyScale);
        Vector3 direction = movement / distance;
        const float clearance = 0.01f;
        RaycastHit[] hits = Physics.BoxCastAll(center, halfExtents, direction, rotation,
            distance + clearance, ~0, QueryTriggerInteraction.Ignore);
        foreach (RaycastHit hit in hits)
        {
            if (!IsBlockingCollider(hit.collider, rider)) continue;
            if (hit.distance == 0f)
            {
                bool alreadyPenetrating = Physics.ComputePenetration(bodyCollider, position, rotation,
                    hit.collider, hit.collider.transform.position, hit.collider.transform.rotation,
                    out _, out float currentDepth);
                if (alreadyPenetrating && IsAscendingOutOfGround(hit.collider, movement)) continue;
                bool penetratesAhead = Physics.ComputePenetration(bodyCollider,
                    position + direction * Mathf.Min(distance, clearance), rotation,
                    hit.collider, hit.collider.transform.position, hit.collider.transform.rotation,
                    out _, out float nextDepth);
                if (!penetratesAhead || nextDepth <= currentDepth + 0.0001f) continue;
            }
            distance = Mathf.Min(distance, Mathf.Max(0f, hit.distance - clearance));
        }
        if (TryGetLinkedVehicle(towedBargeId.Value, out _))
        {
            float allowed = 0f;
            int steps = Mathf.CeilToInt(distance / 0.1f);
            Vector3 tractorPosition = position - Vector3.up * currentHoverHeight;
            for (int i = 1; i <= steps; i++)
            {
                float candidate = distance * i / steps;
                if (!IsBargeMovementClear(tractorPosition + direction * candidate, rotation)) break;
                allowed = candidate;
            }
            distance = allowed;
        }
        return direction * distance;
    }

    public bool IsRiderPositionClear(CharacterController rider, Vector3 previousPosition)
    {
        Quaternion rotation = Quaternion.Euler(0f, rider.transform.eulerAngles.y, 0f);
        Vector3 position = RiderGeometryPosition(rider);
        if (!IsBargeMovementClear(position - Vector3.up * currentHoverHeight, rotation)) return false;
        Vector3 previousGeometryPosition = position + previousPosition - rider.transform.position;
        Vector3 halfExtents = Vector3.Scale(bodyCollider.size, geometry.lossyScale) * 0.5f;
        Vector3 center = position + rotation * Vector3.Scale(bodyCollider.center, geometry.lossyScale);
        Collider[] overlaps = Physics.OverlapBox(center, halfExtents, rotation,
            ~0, QueryTriggerInteraction.Ignore);
        foreach (Collider obstacle in overlaps)
        {
            if (!IsBlockingCollider(obstacle, rider)) continue;
            if (!Physics.ComputePenetration(bodyCollider, position, rotation,
                    obstacle, obstacle.transform.position, obstacle.transform.rotation,
                    out _, out float newDepth)) continue;
            bool alreadyPenetrating = Physics.ComputePenetration(bodyCollider, previousGeometryPosition, rotation,
                obstacle, obstacle.transform.position, obstacle.transform.rotation,
                out _, out float previousDepth);
            if (alreadyPenetrating && IsAscendingOutOfGround(obstacle, rider.transform.position - previousPosition))
                continue;
            if (!alreadyPenetrating || newDepth > previousDepth + 0.001f) return false;
        }
        return true;
    }

    private Vector3 RiderGeometryPosition(CharacterController rider)
    {
        float footOffset = rider.height * 0.5f - rider.center.y;
        return rider.transform.position - Vector3.up * footOffset + Vector3.up * currentHoverHeight;
    }

    private bool IsAscendingOutOfGround(Collider obstacle, Vector3 movement)
    {
        // Mesh penetration depths can increase while a large hull moves away from uneven ground.
        return isStarship && movement.y > 0f && movement.x == 0f && movement.z == 0f
            && (obstacle.GetComponent<UnevenGround>() != null || obstacle is TerrainCollider);
    }

    private bool IsBlockingCollider(Collider obstacle, CharacterController rider)
    {
        return obstacle != null && obstacle != bodyCollider
            && !obstacle.transform.IsChildOf(transform)
            && !obstacle.transform.IsChildOf(rider.transform)
            && !(TryGetLinkedVehicle(towedBargeId.Value, out Vehicle barge)
                && obstacle.transform.IsChildOf(barge.transform))
            && !Physics.GetIgnoreLayerCollision(bodyCollider.gameObject.layer, obstacle.gameObject.layer)
            && !Physics.GetIgnoreCollision(bodyCollider, obstacle);
    }

    public Vector3 GetMountPosition()
    {
        Vector3 position = parkedPosition.Value;
        if (!isStarship && TryGetGroundHeight(position, out float groundHeight)) position.y = groundHeight;
        return position + Vector3.up;
    }

    public Quaternion GetMountRotation()
    {
        return Quaternion.Euler(0f, parkedYaw.Value, 0f);
    }

    public Vector3 GetExitPosition()
    {
        Vector3 position = parkedPosition.Value + Quaternion.Euler(0f, parkedYaw.Value, 0f) * Vector3.right
            * (dimensions.x * 0.5f + 1.5f);
        if (TryGetGroundHeight(position, out float groundHeight))
            position.y = groundHeight + 1f;
        else
            position.y += 1f;
        return position;
    }

    private bool TryGetSafeDestructionExit(VehicleInteraction rider, out Vector3 position)
    {
        position = default;
        CharacterController controller = rider.GetComponent<CharacterController>();
        if (controller == null) return false;
        Quaternion rotation = Quaternion.Euler(0f, parkedYaw.Value, 0f);
        Vector3[] directions = { Vector3.right, Vector3.left, Vector3.forward, Vector3.back };
        foreach (Vector3 direction in directions)
        {
            float extent = direction.x != 0f ? dimensions.x * 0.5f : dimensions.z * 0.5f;
            Vector3 candidate = parkedPosition.Value + rotation * direction * (extent + controller.radius + 1f);
            if (!TryGetGroundHeight(candidate, out float height)) continue;
            candidate.y = height + controller.height * 0.5f - controller.center.y + 0.05f;
            Vector3 center = candidate + rotation * controller.center;
            float radius = Mathf.Max(0.01f, controller.radius - 0.02f);
            float halfSegment = Mathf.Max(0f, controller.height * 0.5f - controller.radius);
            Collider[] overlaps = Physics.OverlapCapsule(center + Vector3.up * halfSegment,
                center - Vector3.up * halfSegment, radius, Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore);
            bool blocked = false;
            foreach (Collider overlap in overlaps)
            {
                if (overlap.transform == rider.transform || overlap.transform.IsChildOf(rider.transform)
                    || overlap.transform == transform || overlap.transform.IsChildOf(transform)) continue;
                blocked = true;
                break;
            }
            if (blocked) continue;
            position = candidate;
            return true;
        }
        return false;
    }

    public bool IsWithinRange(Vector3 position, float range)
    {
        return bodyCollider != null
            && (bodyCollider.ClosestPoint(position) - position).sqrMagnitude <= range * range;
    }

    internal Vector3 ClosestCombatPoint(Vector3 position)
    {
        return bodyCollider.ClosestPoint(position);
    }

    internal bool HasGroundAtParkedPosition()
    {
        return isStarship || TryFindGroundHeight(parkedPosition.Value, out _);
    }

    private bool TryGetGroundHeight(Vector3 position, out float height)
    {
        if (TryFindGroundHeight(position, out height)) return true;
        height = position.y;
        Debug.LogError($"Could not find ground beneath {vehicleName}.", this);
        return false;
    }

    private static bool TryFindGroundHeight(Vector3 position, out float height)
    {
        RaycastHit[] hits = Physics.RaycastAll(position + Vector3.up * 100f, Vector3.down, 200f,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        bool found = false;
        height = float.NegativeInfinity;
        foreach (RaycastHit hit in hits)
        {
            if (hit.collider.GetComponentInParent<Vehicle>() == null
                && hit.collider.GetComponentInParent<PlayerInteraction>() == null
                && hit.collider.GetComponentInParent<WorldPickup>() == null
                && hit.collider.GetComponentInParent<CraftingTerminal>() == null
                && hit.point.y > height)
            {
                height = hit.point.y;
                found = true;
            }
        }
        return found;
    }

    private bool TrySave(HostInventoryStore.SavedVehicle state)
    {
        try
        {
            HostInventoryStore.SaveVehicle(state);
            return true;
        }
        catch (IOException exception) { ReportSaveError("save", exception); }
        catch (UnauthorizedAccessException exception) { ReportSaveError("save", exception); }
        catch (InvalidDataException exception) { ReportSaveError("save", exception); }
        catch (ArgumentException exception) { ReportSaveError("save", exception); }
        return false;
    }

    private void ReportSaveError(string action, Exception exception)
    {
        Debug.LogError($"Could not {action} vehicle {vehicleId}: {exception.Message}", this);
    }

    private void OnCargoChanged(NetworkListEvent<InventorySlot> change)
    {
        if (isFreightBarge && vehicleRigidbody != null)
            vehicleRigidbody.mass = Mass;
    }

    public override void OnDestroy()
    {
        cargo.OnListChanged -= OnCargoChanged;
        cargo.Dispose();
        extraEngineSlots.Dispose();
        extraPowerSlots.Dispose();
        if (material != null) Destroy(material);
        if (hitchMaterial != null) Destroy(hitchMaterial);
        if (thrusterMaterial != null) Destroy(thrusterMaterial);
        if (exhaustMaterial != null) Destroy(exhaustMaterial);
        if (damageSmokeMaterial != null) Destroy(damageSmokeMaterial);
        if (brakeLightMaterial != null) Destroy(brakeLightMaterial);
        if (reverseLightMaterial != null) Destroy(reverseLightMaterial);
        base.OnDestroy();
    }
}

internal sealed class NavigationLightFineTracker
{
    private const double Interval = 5.0;
    private const int Fine = 500;
    private ulong pilot = Vehicle.NoRider;
    private double nextFine;
    private double nextAttempt;

    internal int Update(ulong currentPilot, double now, out bool started)
    {
        started = pilot != currentPilot;
        if (started)
        {
            pilot = currentPilot;
            nextFine = now + Interval;
            nextAttempt = 0;
        }
        return now >= nextFine && now >= nextAttempt ? Fine : 0;
    }

    internal void RecordAttempt(double now, bool applied)
    {
        if (applied) nextFine += Interval;
        else nextAttempt = now + 1.0;
    }

    internal void Reset()
    {
        pilot = Vehicle.NoRider;
        nextFine = 0;
        nextAttempt = 0;
    }
}
