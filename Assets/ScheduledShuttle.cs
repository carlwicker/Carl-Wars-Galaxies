using System;
using TMPro;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;

[RequireComponent(typeof(NetworkObject))]
public sealed class ScheduledShuttle : NetworkBehaviour
{
    internal const float HullLength = 12f;
    private const float OrbitAltitude = 50f;
    private const float AscentSpeed = 12f;
    private const float CruiseSpeed = 40f;
    private const float DescentSpeed = 10f;
    private const float DockDuration = 8f;
    private const int MaximumPassengers = 8;
    private const int Docked = 0;
    private const int Ascending = 1;
    private const int Cruising = 2;
    private const int Descending = 3;

    private readonly NetworkVariable<int> flightState = new NetworkVariable<int>(Docked);
    private readonly NetworkVariable<int> dockedPortIndex = new NetworkVariable<int>(-1);
    private readonly NetworkVariable<int> destinationPortIndex = new NetworkVariable<int>(1);
    private readonly NetworkList<ulong> passengerIds = new NetworkList<ulong>();

    private readonly System.Collections.Generic.List<ShuttlePort> ports =
        new System.Collections.Generic.List<ShuttlePort>(2);
    private readonly System.Collections.Generic.List<(Renderer renderer, Light light, float offset)> navLamps =
        new System.Collections.Generic.List<(Renderer, Light, float)>(4);
    private ParticleSystem[] thrusterExhaust;
    private ParticleSystem[] thrusterFlames;
    private Light[] thrusterLights;
    private ParticleSystem thrusterDust;
    private Vector3[] thrusterDustPositions;
    private float[] thrusterDustRemainders;
    private readonly RaycastHit[] dustGroundHits = new RaycastHit[32];
    private AnimationCurve thrusterDustSizeCurve;
    private float thrusterDustSizeMultiplier = 10f;
    private bool thrusterDustContactArmed;
    private bool flamesInOrbit;
    private Material hullMaterial;
    private Material thrusterMaterial;
    private Material exhaustMaterial;
    private Material navMaterial;
    private AudioSource engineAudio;
    private AudioClip engineAudioClip;
    private AudioSource touchdownAudio;
    private AudioClip touchdownAudioClip;
    private AudioSource[] steamAudio;
    private AudioClip steamAudioClip;
    private float[] steamReleaseTimes;
    private readonly System.Collections.Generic.List<Material> navLampMaterials =
        new System.Collections.Generic.List<Material>(4);
    private double nextDepartureTime;
    private bool reportedInvalidPorts;
    private bool routeInitialized;
    private static ScheduledShuttle instance;

    public static ScheduledShuttle Instance => instance;
    public int DockedPortIndex => dockedPortIndex.Value;
    public bool IsDockedAtPort(int index) => flightState.Value == Docked && dockedPortIndex.Value == index;

    public string GetPortStatus(int index)
    {
        if (IsDockedAtPort(index)) return "Shuttle is boarding here.";
        if (flightState.Value == Docked) return $"Shuttle is boarding at {GetPortName(dockedPortIndex.Value)}.";
        if (destinationPortIndex.Value == index) return "Shuttle is en route here.";
        return $"Shuttle is en route to {GetPortName(destinationPortIndex.Value)}.";
    }

    private void Awake()
    {
        instance = this;
        NetworkTransform networkTransform = GetComponent<NetworkTransform>();
        if (networkTransform == null)
            networkTransform = gameObject.AddComponent<NetworkTransform>();
        networkTransform.AuthorityMode = NetworkTransform.AuthorityModes.Server;
        CreateGeometry();
    }

    public override void OnNetworkSpawn()
    {
        instance = this;
        if (!IsServer) return;
        LoadPorts();
        TryInitializeRoute();
    }

    private void Update()
    {
        UpdateNavigationLights();
        UpdateThrusters();
        if (!IsSpawned || !IsServer) return;

        if (ports.Count != 2) LoadPorts();
        if (ports.Count != 2)
        {
            if (!reportedInvalidPorts)
            {
                Debug.LogError("Scheduled shuttle requires exactly two shuttleports with indices 0 and 1.", this);
                reportedInvalidPorts = true;
            }
            return;
        }

        reportedInvalidPorts = false;
        if (!routeInitialized && !TryInitializeRoute()) return;
        double now = NetworkManager.ServerTime.Time;
        switch (flightState.Value)
        {
            case Docked:
                if (now >= nextDepartureTime) flightState.Value = Ascending;
                break;
            case Ascending:
                AdvanceVertical(OrbitAltitude, AscentSpeed, OnReachedOrbitAltitude);
                break;
            case Cruising:
                AdvanceCruise();
                break;
            case Descending:
                AdvanceDescent(now);
                break;
        }
    }

    private void AdvanceVertical(float altitude, float speed, Action onReached)
    {
        if (!TryGetPort(dockedPortIndex.Value, out ShuttlePort port)
            || !port.TryGetLandingPosition(out Vector3 landingPosition)) return;
        Vector3 target = landingPosition + Vector3.up * altitude;
        transform.position = Vector3.MoveTowards(transform.position, target, speed * Time.deltaTime);
        if ((transform.position - target).sqrMagnitude <= 0.01f)
        {
            transform.position = target;
            onReached();
        }
    }

    private void OnReachedOrbitAltitude()
    {
        flightState.Value = Cruising;
    }

    private void AdvanceCruise()
    {
        if (!TryGetPort(destinationPortIndex.Value, out ShuttlePort destination)
            || !destination.TryGetLandingPosition(out Vector3 landingPosition)) return;
        Vector3 target = landingPosition + Vector3.up * OrbitAltitude;
        Vector3 direction = target - transform.position;
        if (direction.sqrMagnitude > 0.001f)
            transform.rotation = Quaternion.LookRotation(new Vector3(direction.x, 0f, direction.z), Vector3.up);
        transform.position = Vector3.MoveTowards(transform.position, target, CruiseSpeed * Time.deltaTime);
        if ((transform.position - target).sqrMagnitude <= 0.01f)
        {
            transform.position = target;
            flightState.Value = Descending;
        }
    }

    private void AdvanceDescent(double now)
    {
        if (!TryGetPort(destinationPortIndex.Value, out ShuttlePort destination)
            || !destination.TryGetLandingPosition(out Vector3 landingPosition)) return;
        transform.position = Vector3.MoveTowards(transform.position, landingPosition, DescentSpeed * Time.deltaTime);
        if ((transform.position - landingPosition).sqrMagnitude > 0.04f) return;

        transform.position = landingPosition;
        int arrivedPort = destinationPortIndex.Value;
        dockedPortIndex.Value = arrivedPort;
        destinationPortIndex.Value = 1 - arrivedPort;
        flightState.Value = Docked;
        nextDepartureTime = now + DockDuration;
        DisembarkPassengers(landingPosition);
    }

    public bool CanBoardAt(int portIndex)
    {
        return IsServer && IsDockedAtPort(portIndex) && passengerIds.Count < MaximumPassengers;
    }

    public bool TryBoardPlayer(NetworkObject player, int portIndex, out string message)
    {
        message = "The shuttle is not boarding at this port.";
        if (player == null || !CanBoardAt(portIndex)
            || !TryGetPort(portIndex, out ShuttlePort port) || !port.CanInteract(player.transform.position))
            return false;
        return TryAddPassenger(player, out message);
    }

    internal bool TryRestorePassenger(NetworkObject player, out string message)
    {
        message = "The saved shuttle is unavailable or full.";
        if (!IsServer || !IsSpawned || !routeInitialized || passengerIds.Count >= MaximumPassengers
            || player == null) return false;
        return TryAddPassenger(player, out message);
    }

    private bool TryAddPassenger(NetworkObject player, out string message)
    {
        if (player.transform.parent != null)
        {
            message = "You are already aboard a vehicle.";
            return false;
        }
        if (!player.TrySetParent(NetworkObject, false))
        {
            message = "Could not board the shuttle.";
            Debug.LogError(message, this);
            return false;
        }

        int seat = passengerIds.Count;
        player.transform.localPosition = new Vector3(((seat % 3) - 1) * 1.5f, 6.2f, -3f + (seat / 3) * 2f);
        player.transform.localRotation = Quaternion.identity;
        passengerIds.Add(player.NetworkObjectId);
        message = "You boarded the shuttle.";
        return true;
    }

    public void RemovePassenger(NetworkObject player)
    {
        if (!IsServer || player == null) return;
        ForgetPassenger(player.NetworkObjectId);
        if (player.transform.parent == transform && !player.TryRemoveParent(true))
            Debug.LogError($"Could not remove passenger {player.NetworkObjectId} from the shuttle.", this);
    }

    internal void ForgetPassenger(ulong playerId)
    {
        if (!IsServer) return;
        for (int i = passengerIds.Count - 1; i >= 0; i--)
            if (passengerIds[i] == playerId) passengerIds.RemoveAt(i);
    }

    internal bool HasPassenger(ulong playerId)
    {
        return passengerIds.Contains(playerId);
    }

    private void DisembarkPassengers(Vector3 landingPosition)
    {
        for (int i = passengerIds.Count - 1; i >= 0; i--)
        {
            ulong playerId = passengerIds[i];
            passengerIds.RemoveAt(i);
            if (!NetworkManager.SpawnManager.SpawnedObjects.TryGetValue(playerId, out NetworkObject player))
                continue;
            if (!player.TryRemoveParent(true))
            {
                Debug.LogError($"Could not disembark shuttle passenger {playerId}.", this);
                continue;
            }
            player.transform.position = landingPosition + Vector3.right * (8f + i * 1.5f);
            player.transform.rotation = Quaternion.identity;
        }
    }

    private void LoadPorts()
    {
        ports.Clear();
        foreach (ShuttlePort port in FindObjectsByType<ShuttlePort>())
            if (port != null && port.isActiveAndEnabled && port.IsSpawned)
                ports.Add(port);
        ports.Sort((left, right) => left.PortIndex.CompareTo(right.PortIndex));
    }

    private bool TryInitializeRoute()
    {
        if (!TryGetPort(0, out ShuttlePort origin)
            || !origin.TryGetLandingPosition(out Vector3 landingPosition))
            return false;

        transform.SetPositionAndRotation(landingPosition, Quaternion.identity);
        dockedPortIndex.Value = 0;
        destinationPortIndex.Value = 1;
        flightState.Value = Docked;
        nextDepartureTime = NetworkManager.ServerTime.Time + DockDuration;
        routeInitialized = true;
        return true;
    }

    private bool TryGetPort(int index, out ShuttlePort port)
    {
        if (ports.Count != 2)
        {
            LoadPorts();
        }
        if (index >= 0 && index < ports.Count && ports[index].PortIndex == index)
        {
            port = ports[index];
            return true;
        }
        port = null;
        return false;
    }

    private string GetPortName(int index)
    {
        return TryGetPort(index, out ShuttlePort port) ? port.PortName : "the other shuttleport";
    }

    private void CreateGeometry()
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null) shader = Shader.Find("Standard");
        if (shader == null)
        {
            Debug.LogError("Could not find a shader for shuttle geometry.", this);
            enabled = false;
            return;
        }

        hullMaterial = new Material(shader) { color = new Color(0.3f, 0.34f, 0.38f) };
        thrusterMaterial = new Material(shader) { color = new Color(0.15f, 0.32f, 0.42f) };
        navMaterial = new Material(shader);
        navMaterial.EnableKeyword("_EMISSION");

        GameObject body = GameObject.CreatePrimitive(PrimitiveType.Cube);
        body.name = "Shuttle Hull (6 x 6 x 12)";
        body.transform.SetParent(transform, false);
        body.transform.localPosition = new Vector3(0f, 3f, 0f);
        body.transform.localScale = new Vector3(6f, 6f, HullLength);
        body.GetComponent<Renderer>().sharedMaterial = hullMaterial;
        BoxCollider bodyCollider = GetComponent<BoxCollider>();
        if (bodyCollider == null) bodyCollider = gameObject.AddComponent<BoxCollider>();
        bodyCollider.center = new Vector3(0f, 3f, 0f);
        bodyCollider.size = new Vector3(6f, 6f, HullLength);
        Collider primitiveCollider = body.GetComponent<Collider>();
        Destroy(primitiveCollider);

        Rigidbody bodyRigidbody = GetComponent<Rigidbody>();
        if (bodyRigidbody == null) bodyRigidbody = gameObject.AddComponent<Rigidbody>();
        bodyRigidbody.isKinematic = true;
        bodyRigidbody.useGravity = false;

        Vector3[] exhaustPositions = new Vector3[4];
        int thrusterIndex = 0;
        for (int side = -1; side <= 1; side += 2)
        for (int end = -1; end <= 1; end += 2)
        {
            GameObject thruster = GameObject.CreatePrimitive(PrimitiveType.Cube);
            thruster.name = "Shuttle Thruster";
            thruster.transform.SetParent(transform, false);
            thruster.transform.localPosition = new Vector3(side * 2f, 0.25f, end * 4f);
            thruster.transform.localScale = new Vector3(1.1f, 0.7f, 1.1f);
            thruster.GetComponent<Renderer>().sharedMaterial = thrusterMaterial;
            Destroy(thruster.GetComponent<Collider>());
            exhaustPositions[thrusterIndex++] = thruster.transform.localPosition
                + Vector3.down * (thruster.transform.localScale.y * 0.5f + 0.1f);
        }
        thrusterDustPositions = exhaustPositions;
        thrusterDustRemainders = new float[exhaustPositions.Length];
        thrusterDust = ThrusterEffects.CreateDust(transform, true, true, out thrusterDustSizeCurve);
        Vector3Int shuttleDimensions = new Vector3Int(6, 6, 12);
        ThrusterEffects.TryCreate(transform, exhaustPositions,
            ThrusterEffects.GetWidth(shuttleDimensions),
            thrusterDust != null ? thrusterDust.GetComponent<ParticleSystemRenderer>().mesh : null, exhaustMaterial,
            out thrusterExhaust, out thrusterFlames, out thrusterLights, out exhaustMaterial);
        engineAudio = gameObject.AddComponent<AudioSource>();
        engineAudio.loop = true;
        engineAudio.playOnAwake = false;
        engineAudio.spatialBlend = 1f;
        engineAudio.rolloffMode = AudioRolloffMode.Linear;
        engineAudio.minDistance = shuttleDimensions.magnitude * 0.5f + 5f;
        engineAudio.maxDistance = ThrusterEffects.AudioMaxDistance;
        engineAudio.dopplerLevel = 0f;
        engineAudioClip = ThrusterEffects.CreateStarshipEngineClip(shuttleDimensions);
        engineAudio.clip = engineAudioClip;

        CreateNavigationLamp(new Vector3(-2.7f, 3.2f, 5.2f), Color.red, 0f);
        CreateNavigationLamp(new Vector3(2.7f, 3.2f, 5.2f), Color.green, 0.35f);
        CreateNavigationLamp(new Vector3(-2.7f, 5.8f, -5.2f), Color.red, 0.7f);
        CreateNavigationLamp(new Vector3(2.7f, 5.8f, -5.2f), Color.green, 1.05f);

        GameObject label = new GameObject("Shuttle Nameplate");
        label.transform.SetParent(transform, false);
        label.transform.localPosition = new Vector3(0f, 7.5f, 0f);
        label.transform.localScale = Vector3.one * 0.1f;
        TextMeshPro text = label.AddComponent<TextMeshPro>();
        text.font = TMP_Settings.defaultFontAsset;
        text.fontSize = 32f;
        text.alignment = TextAlignmentOptions.Center;
        text.rectTransform.sizeDelta = new Vector2(20f, 4f);
        text.text = "Planetary Shuttle";
        label.AddComponent<UnifiedNameplate>();
        label.AddComponent<LookAtCamera>();
    }

    private void CreateNavigationLamp(Vector3 position, Color color, float offset)
    {
        GameObject lamp = GameObject.CreatePrimitive(PrimitiveType.Cube);
        lamp.name = "Always-on Flashing Navigation Light";
        lamp.transform.SetParent(transform, false);
        lamp.transform.localPosition = position;
        lamp.transform.localScale = Vector3.one * 0.45f;
        Renderer renderer = lamp.GetComponent<Renderer>();
        Material lampMaterial = new Material(navMaterial);
        renderer.sharedMaterial = lampMaterial;
        navLampMaterials.Add(lampMaterial);
        Destroy(lamp.GetComponent<Collider>());
        Light light = lamp.AddComponent<Light>();
        light.type = LightType.Point;
        light.color = color;
        light.range = 10f;
        light.intensity = 4f;
        light.shadows = LightShadows.None;
        navLamps.Add((renderer, light, offset));
    }

    private void UpdateNavigationLights()
    {
        if (navLamps.Count == 0) return;
        double clock = IsSpawned && NetworkManager != null
            ? NetworkManager.ServerTime.Time : Time.time;
        foreach (var lamp in navLamps)
        {
            float pulse = Mathf.Repeat((float)clock + lamp.offset, 1.4f);
            bool lit = pulse < 0.22f || (pulse >= 0.38f && pulse < 0.6f);
            lamp.renderer.sharedMaterial.SetColor("_EmissionColor",
                lit ? ColorForLamp(lamp.light.color) * 8f : Color.black);
            lamp.light.enabled = lit;
        }
    }

    private static Color ColorForLamp(Color color)
    {
        return color == Color.red ? new Color(1f, 0.05f, 0.03f) : new Color(0.05f, 1f, 0.08f);
    }

    private void UpdateThrusters()
    {
        bool powered = IsSpawned && flightState.Value != Docked;
        bool ascending = powered && flightState.Value == Ascending;
        bool inOrbit = flightState.Value == Cruising || flightState.Value == Descending;
        ThrusterEffects.Update(thrusterExhaust, thrusterFlames, thrusterLights,
            powered, ascending, inOrbit, ref flamesInOrbit);
        ThrusterEffects.UpdateAudio(engineAudio, powered, Time.deltaTime);
        if (IsSpawned && IsClient)
        {
            UpdateThrusterDust(powered, flightState.Value == Descending);
            UpdateSteamAudio(Time.time);
        }
    }

    private void UpdateThrusterDust(bool powered, bool descending)
    {
        bool landed = ThrusterEffects.TryFindDustGround(transform.position, 6f, dustGroundHits,
            true, out RaycastHit ground) && transform.position.y - ground.point.y <= 0.05f;
        if (ThrusterEffects.UpdateDust(thrusterDust, transform, transform, thrusterDustPositions,
            ThrusterEffects.GetWidth(new Vector3Int(6, 6, 12)), thrusterDustRemainders,
            dustGroundHits, powered, descending, landed, ref thrusterDustContactArmed,
            thrusterDustSizeCurve, ref thrusterDustSizeMultiplier, Time.deltaTime))
        {
            if (touchdownAudio == null)
                touchdownAudio = ThrusterEffects.CreateTouchdownAudioSource(
                    gameObject, new Vector3(6f, 6f, 12f), true, out touchdownAudioClip);
            touchdownAudio.Play();
            if (steamAudio == null)
                ThrusterEffects.CreateSteamAudio(transform, thrusterDustPositions,
                    engineAudio.minDistance, engineAudio.maxDistance,
                    out steamAudio, out steamAudioClip, out steamReleaseTimes);
            ThrusterEffects.ScheduleSteamReleases(steamReleaseTimes, Time.time);
        }
    }

    private void UpdateSteamAudio(float now)
    {
        ThrusterEffects.UpdateSteamAudio(steamAudio, steamReleaseTimes, now);
    }

    public override void OnNetworkDespawn()
    {
        if (IsServer && NetworkManager != null && NetworkManager.ShutdownInProgress)
        {
            foreach (ulong passengerId in passengerIds)
                if (NetworkManager.SpawnManager.SpawnedObjects.TryGetValue(passengerId, out NetworkObject passenger)
                    && passenger.TryGetComponent(out PlayerInventory inventory))
                    inventory.SaveBeforeTransportShutdown();
        }
        if (instance == this) instance = null;
        if (thrusterDust != null) thrusterDust.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        if (thrusterDustRemainders != null) Array.Clear(thrusterDustRemainders, 0, thrusterDustRemainders.Length);
        thrusterDustContactArmed = false;
        if (touchdownAudio != null) touchdownAudio.Stop();
        ThrusterEffects.DestroySteamAudio(ref steamAudio, ref steamAudioClip, ref steamReleaseTimes);
        if (IsServer && passengerIds.Count > 0 && TryGetPort(dockedPortIndex.Value, out ShuttlePort port)
            && port.TryGetLandingPosition(out Vector3 landingPosition))
            DisembarkPassengers(landingPosition);
    }

    public override void OnDestroy()
    {
        if (instance == this) instance = null;
        if (hullMaterial != null) Destroy(hullMaterial);
        if (thrusterMaterial != null) Destroy(thrusterMaterial);
        if (exhaustMaterial != null) Destroy(exhaustMaterial);
        if (navMaterial != null) Destroy(navMaterial);
        if (engineAudio != null)
        {
            engineAudio.Stop();
            engineAudio.clip = null;
            Destroy(engineAudio);
        }
        if (engineAudioClip != null) Destroy(engineAudioClip);
        if (touchdownAudio != null)
        {
            touchdownAudio.Stop();
            touchdownAudio.clip = null;
            Destroy(touchdownAudio);
        }
        if (touchdownAudioClip != null) Destroy(touchdownAudioClip);
        ThrusterEffects.DestroySteamAudio(ref steamAudio, ref steamAudioClip, ref steamReleaseTimes);
        foreach (Material lampMaterial in navLampMaterials)
            if (lampMaterial != null) Destroy(lampMaterial);
        base.OnDestroy();
    }
}
