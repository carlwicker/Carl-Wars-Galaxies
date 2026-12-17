using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(CharacterController))]
public class PlayerMovement : NetworkBehaviour
{
    [SerializeField] private float moveSpeed = 6f;
    [SerializeField, Min(1f)] private float vehicleSpeedMultiplier = 5f;
    [SerializeField, Min(0.1f)] private float vehicleAcceleration = 12f;
    [SerializeField, Min(0.1f)] private float vehicleBraking = 24f;
    [SerializeField, Min(0.1f)] private float vehicleCoastingDeceleration = 2f;
    [SerializeField, Min(0.1f)] private float vehicleSteeringSpeed = 90f;
    [SerializeField] private float rotationSpeed = 15f;
    [SerializeField] private float gravity = -9.81f;
    [SerializeField, Min(0.1f)] private float jumpSpeed = 2f;

    private CharacterController controller;
    private PlayerChat playerChat;
    private VehicleInteraction vehicleInteraction;
    private PlayerInventory inventory;
    private CameraFollow cameraFollow;
    private Vector3 velocity;
    private bool missingVehicleReported;
    private bool missingFlightGroundReported;
    private Vehicle controlledVehicle;
    private float vehicleSpeed;
    private bool reverseGear;
    private bool wasOnShuttle;
    private Vector3 spawnPosition;
    private Quaternion spawnRotation;
    private bool spawnPositionInitialized;
    private GameObject ownerMarker;
    private Material ownerMarkerMaterial;
    public bool IsBraking { get; private set; }
    public bool IsReversing { get; private set; }
    private readonly Matrix4x4 isoMatrix = Matrix4x4.Rotate(Quaternion.Euler(0, 45f, 0));

    private void Awake()
    {
        controller = GetComponent<CharacterController>();
        playerChat = GetComponent<PlayerChat>();
        vehicleInteraction = GetComponent<VehicleInteraction>();
        inventory = GetComponent<PlayerInventory>();
    }

    public override void OnNetworkSpawn()
    {
        if (IsOwner)
        {
            PlaceAtGroundOnSpawn();
            spawnPosition = transform.position;
            spawnRotation = transform.rotation;
            spawnPositionInitialized = true;
            CreateOwnerMarker();
            cameraFollow = FindAnyObjectByType<CameraFollow>();
            if (cameraFollow != null)
            {
                cameraFollow.SetTarget(transform);
            }
        }
    }

    public override void OnNetworkDespawn()
    {
        if (ownerMarker != null) Destroy(ownerMarker);
        if (ownerMarkerMaterial != null) Destroy(ownerMarkerMaterial);
        ownerMarker = null;
        ownerMarkerMaterial = null;
    }

    private void CreateOwnerMarker()
    {
        ownerMarker = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        ownerMarker.name = "Owner-only player marker";
        ownerMarker.transform.SetParent(transform, false);
        ownerMarker.transform.localPosition = Vector3.up
            * (controller.center.y + controller.height * 0.5f + 0.4f);
        ownerMarker.transform.localScale = Vector3.one * 0.18f;
        Destroy(ownerMarker.GetComponent<Collider>());

        ownerMarkerMaterial = RuntimeGlowMaterial.Create(
            new Color(1f, 0.8f, 0.05f), new Color(5f, 4f, 0.1f));
        if (ownerMarkerMaterial == null)
        {
            Destroy(ownerMarker);
            ownerMarker = null;
            return;
        }

        ownerMarker.GetComponent<Renderer>().sharedMaterial = ownerMarkerMaterial;
        Light glow = ownerMarker.AddComponent<Light>();
        glow.type = LightType.Point;
        glow.color = new Color(1f, 0.8f, 0.1f);
        glow.intensity = 0.8f;
        glow.range = 1.5f;
        glow.shadows = LightShadows.None;
    }

    internal void RespawnAtSpawn()
    {
        if (!IsOwner || !spawnPositionInitialized)
        {
            Debug.LogError("Cannot respawn player: initial spawn position is unavailable.", this);
            return;
        }

        if (vehicleInteraction != null)
            vehicleInteraction.Teleport(spawnPosition, spawnRotation);
        else
        {
            controller.enabled = false;
            transform.SetPositionAndRotation(spawnPosition, spawnRotation);
            controller.enabled = true;
        }

        velocity = Vector3.zero;
        vehicleSpeed = 0f;
        reverseGear = false;
        controlledVehicle = null;
        wasOnShuttle = false;
        missingVehicleReported = false;
        missingFlightGroundReported = false;
        SetDrivingSignals(null, false, false);
    }

    private void PlaceAtGroundOnSpawn()
    {
        UnevenGround ground = FindAnyObjectByType<UnevenGround>();
        Collider groundCollider = ground != null ? ground.GetComponent<Collider>() : null;
        if (groundCollider == null || !groundCollider.enabled)
        {
            Debug.LogError("Cannot place player at spawn: active terrain collider was not found.", this);
            return;
        }

        Bounds groundBounds = groundCollider.bounds;
        float rayOriginHeight = groundBounds.max.y + controller.height + controller.skinWidth;
        Vector3 rayOrigin = new Vector3(transform.position.x, rayOriginHeight, transform.position.z);
        float rayDistance = rayOriginHeight - groundBounds.min.y + controller.height;
        if (!groundCollider.Raycast(new Ray(rayOrigin, Vector3.down), out RaycastHit hit, rayDistance))
        {
            Debug.LogError("Cannot place player at spawn: no terrain is beneath the spawn position.", this);
            return;
        }

        float footOffset = controller.height * 0.5f - controller.center.y;
        Vector3 spawnPosition = transform.position;
        spawnPosition.y = hit.point.y + footOffset + controller.skinWidth;
        controller.enabled = false;
        transform.position = spawnPosition;
        controller.enabled = true;
        velocity = Vector3.zero;
        if (vehicleInteraction != null) vehicleInteraction.SnapNetworkTransform();
    }

    private void Update()
    {
        if (!IsOwner) return;
        if (inventory != null && !inventory.IsReady) return;

        if (transform.parent != null && transform.parent.GetComponent<ScheduledShuttle>() != null)
        {
            velocity = Vector3.zero;
            vehicleSpeed = 0f;
            SetDrivingSignals(null, false, false);
            wasOnShuttle = true;
            return;
        }
        if (wasOnShuttle)
        {
            velocity = Vector3.zero;
            vehicleSpeed = 0f;
            controlledVehicle = null;
            wasOnShuttle = false;
        }

        if (playerChat == null || !playerChat.IsChatActive)
        {
            Vehicle vehicle = null;
            if (vehicleInteraction != null && vehicleInteraction.IsRidingVehicle)
            {
                if (!vehicleInteraction.TryGetRiddenVehicle(out vehicle))
                {
                    if (!missingVehicleReported)
                        Debug.LogError("Cannot move: the mounted vehicle is missing.", this);
                    missingVehicleReported = true;
                    return;
                }
                vehicle.RefreshRiderCollision();
            }
            missingVehicleReported = false;
            HandleMovement(vehicle);
            if (vehicle != null && vehicle.IsStarship && vehicle.IsOn)
                HandleStarshipAltitude(vehicle);
            else
                ApplyGravity(vehicle);
        }
        else
            SetDrivingSignals(controlledVehicle, false, false);
    }

    private void HandleMovement(Vehicle vehicle)
    {
        if (vehicle != controlledVehicle)
        {
            controlledVehicle = vehicle;
            vehicleSpeed = 0f;
            reverseGear = false;
            missingFlightGroundReported = false;
        }

        if (vehicle != null)
        {
            if (!vehicle.IsOn)
            {
                vehicleSpeed = 0f;
                SetDrivingSignals(vehicle, false, false);
                return;
            }

            HandleVehicleMovement(vehicle);
            return;
        }

        SetDrivingSignals(null, false, false);
        if (Keyboard.current == null) return;

        if (controller.isGrounded
            && Keyboard.current.spaceKey.wasPressedThisFrame)
        {
            velocity.y = jumpSpeed;
        }

        float x = 0f;
        float z = 0f;

        if (Keyboard.current.aKey.isPressed || Keyboard.current.leftArrowKey.isPressed) x -= 1f;
        if (Keyboard.current.dKey.isPressed || Keyboard.current.rightArrowKey.isPressed) x += 1f;
        if (Keyboard.current.sKey.isPressed || Keyboard.current.downArrowKey.isPressed) z -= 1f;
        if (Keyboard.current.wKey.isPressed || Keyboard.current.upArrowKey.isPressed) z += 1f;

        float turnInput = (Keyboard.current.eKey.isPressed ? 1f : 0f)
            - (Keyboard.current.qKey.isPressed ? 1f : 0f);
        if (turnInput != 0f)
        {
            Quaternion turn = Quaternion.Euler(0f, turnInput * 90f * Time.deltaTime, 0f);
            Quaternion desiredRotation = transform.rotation * turn;
            transform.rotation = vehicle != null
                ? vehicle.ConstrainRiderRotation(controller, desiredRotation) : desiredRotation;
            return;
        }
        Vector3 input = new Vector3(x, 0f, z).normalized;

        if (input.sqrMagnitude >= 0.01f)
        {
            Vector3 moveDirection = isoMatrix.MultiplyVector(input);
            if (cameraFollow != null)
            {
                Vector3 cameraForward = cameraFollow.transform.forward;
                cameraForward.y = 0f;

                if (cameraForward.sqrMagnitude > 0.0001f)
                {
                    cameraForward.Normalize();
                    Vector3 cameraRight = Vector3.Cross(Vector3.up, cameraForward);
                    moveDirection = cameraRight * input.x + cameraForward * input.z;
                }
            }

            moveDirection.Normalize();
            Quaternion targetRotation = Quaternion.LookRotation(moveDirection, Vector3.up);
            float turnFraction = 1f - Mathf.Exp(-rotationSpeed * Time.deltaTime);
            Quaternion rotation = Quaternion.Slerp(transform.rotation, targetRotation, turnFraction);
            Vector3 movement = moveDirection * moveSpeed * Time.deltaTime;
            Move(movement, vehicle);
            transform.rotation = rotation;
        }
    }

    private void HandleVehicleMovement(Vehicle vehicle)
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard == null)
        {
            SetDrivingSignals(vehicle, false, false);
            return;
        }

        float turnRate = vehicleSteeringSpeed * vehicle.TurnRateMultiplier;
        float steering = (keyboard.dKey.isPressed ? 1f : 0f)
            - (keyboard.aKey.isPressed ? 1f : 0f);
        float onSpotTurn = (keyboard.eKey.isPressed ? 1f : 0f)
            - (keyboard.qKey.isPressed ? 1f : 0f);
        if (vehicle.IsStarship && vehicle.IsRiderLanded(controller))
        {
            vehicleSpeed = 0f;
            float landedTurn = steering + onSpotTurn;
            if (landedTurn != 0f)
            {
                Quaternion turn = Quaternion.Euler(0f, landedTurn * turnRate * 0.1f * Time.deltaTime, 0f);
                transform.rotation = vehicle.ConstrainRiderRotation(controller, transform.rotation * turn);
            }
            SetDrivingSignals(vehicle, false, false);
            return;
        }

        bool forwardInput = keyboard.wKey.isPressed;
        bool reverseInput = keyboard.sKey.isPressed;
        bool braking = (forwardInput && reverseInput)
            || (forwardInput && vehicleSpeed < -0.01f)
            || (reverseInput && vehicleSpeed > 0.01f);
        if (forwardInput != reverseInput)
            reverseGear = reverseInput;

        if (forwardInput && reverseInput)
        {
            vehicleSpeed = Mathf.MoveTowards(vehicleSpeed, 0f, vehicleBraking * Time.deltaTime);
        }
        else if (forwardInput || reverseInput)
        {
            float direction = reverseGear ? -1f : 1f;
            float reverseSpeedMultiplier = reverseGear ? 0.5f : 1f;
            float maximumSpeed = moveSpeed * vehicleSpeedMultiplier * vehicle.EngineSpeedMultiplier
                * reverseSpeedMultiplier * vehicle.TowingSpeedMultiplier;
            if (Mathf.Abs(vehicleSpeed) > 0.01f && Mathf.Sign(vehicleSpeed) != direction)
                vehicleSpeed = Mathf.MoveTowards(vehicleSpeed, 0f, vehicleBraking * Time.deltaTime);
            else
                vehicleSpeed = Mathf.MoveTowards(vehicleSpeed, direction * maximumSpeed,
                    vehicleAcceleration * vehicle.TowingSpeedMultiplier * Time.deltaTime);
        }
        else
        {
            vehicleSpeed = Mathf.MoveTowards(vehicleSpeed, 0f, vehicleCoastingDeceleration * Time.deltaTime);
        }

        bool stationarySteering = (vehicle.CanTowBarge || vehicle.IsStarship)
            && Mathf.Abs(vehicleSpeed) <= 0.01f;
        if (steering != 0f && (Mathf.Abs(vehicleSpeed) > 0.01f || stationarySteering))
        {
            float travelDirection = stationarySteering ? 1f : Mathf.Sign(vehicleSpeed);
            float steeringSpeed = stationarySteering ? turnRate * 0.2f : turnRate;
            Quaternion turn = Quaternion.Euler(0f,
                steering * steeringSpeed * travelDirection * Time.deltaTime, 0f);
            transform.rotation = vehicle.ConstrainRiderRotation(controller, transform.rotation * turn);
        }
        if (onSpotTurn != 0f)
        {
            Quaternion turn = Quaternion.Euler(0f,
                onSpotTurn * turnRate * Time.deltaTime, 0f);
            transform.rotation = vehicle.ConstrainRiderRotation(controller, transform.rotation * turn);
        }

        Vector3 movement = transform.forward * vehicleSpeed * Time.deltaTime;
        if (!Move(movement, vehicle))
            vehicleSpeed = 0f;
        SetDrivingSignals(vehicle, braking, vehicleSpeed < -0.01f);
    }

    public bool IsReverseGear => reverseGear;

    private void SetDrivingSignals(Vehicle vehicle, bool braking, bool reversing)
    {
        IsBraking = braking;
        IsReversing = reversing;
        if (vehicleInteraction != null)
            vehicleInteraction.ReportDrivingState(vehicle, braking, reversing);
    }

    private void ApplyGravity(Vehicle vehicle)
    {
        if (controller.isGrounded && velocity.y < 0)
        {
            velocity.y = -2f;
        }

        velocity.y += gravity * Time.deltaTime;
        Vector3 movement = velocity * Time.deltaTime;
        if (!Move(movement, vehicle) && velocity.y < 0f) velocity.y = -2f;
    }

    private void HandleStarshipAltitude(Vehicle vehicle)
    {
        Keyboard keyboard = Keyboard.current;
        float input = keyboard != null
            ? (keyboard.leftShiftKey.isPressed || keyboard.rightShiftKey.isPressed ? 1f : 0f)
                - (keyboard.leftCtrlKey.isPressed || keyboard.rightCtrlKey.isPressed ? 1f : 0f)
            : 0f;
        if (input == 0f)
        {
            bool stationary = Mathf.Abs(vehicleSpeed) <= 0.01f
                && (keyboard == null || (!keyboard.wKey.isPressed && !keyboard.sKey.isPressed));
            if (stationary && vehicle.TryGetFlightGroundHeight(transform.position, out float groundHeight))
            {
                float footOffset = controller.height * 0.5f - controller.center.y;
                float altitude = transform.position.y - footOffset - groundHeight;
                if (altitude < Vehicle.StarshipOrbitAltitude)
                {
                    ApplyGravity(vehicle);
                    return;
                }
            }
            velocity.y = 0f;
            return;
        }

        velocity.y = 0f;
        float distance = input * 6f * Time.deltaTime;
        if (distance < 0f)
        {
            if (!vehicle.TryGetFlightGroundHeight(transform.position, out float groundHeight))
            {
                if (!missingFlightGroundReported)
                {
                    Debug.LogWarning("Cannot descend: no terrain beneath the starship.", vehicle);
                    if (vehicleInteraction != null)
                        vehicleInteraction.ShowLocalStatus("Fly back over terrain before descending.");
                    missingFlightGroundReported = true;
                }
                return;
            }
            missingFlightGroundReported = false;
            float footOffset = controller.height * 0.5f - controller.center.y;
            distance = Mathf.Max(distance, groundHeight + footOffset - transform.position.y);
            distance = Mathf.Min(distance, 0f);
        }
        Move(Vector3.up * distance, vehicle);
    }

    private bool Move(Vector3 movement, Vehicle vehicle)
    {
        if (vehicle == null)
        {
            controller.Move(movement);
            return true;
        }

        Vector3 constrainedMovement = vehicle.ConstrainRiderMovement(controller, movement);
        Vector3 previousPosition = transform.position;
        controller.Move(constrainedMovement);
        if (!vehicle.IsRiderPositionClear(controller, previousPosition))
        {
            controller.enabled = false;
            transform.position = previousPosition;
            controller.enabled = true;
            vehicle.RefreshRiderCollision();
            return false;
        }
        return (constrainedMovement - movement).sqrMagnitude < 0.000001f;
    }
}