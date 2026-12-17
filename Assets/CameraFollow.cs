using UnityEngine;
using UnityEngine.InputSystem;

public class CameraFollow : MonoBehaviour
{
    private static readonly string[] CompassDirections = { "N", "NE", "E", "SE", "S", "SW", "W", "NW" };

    [SerializeField] private Transform target;
    [SerializeField] private float smoothSpeed = 10f;

    [Header("Zoom Settings")]
    [SerializeField] private float zoomSpeed = 1.5f;
    [SerializeField] private float minZoom = 4f;
    [SerializeField] private float maxZoom = 60f;

    [Header("Orbit Settings")]
    [SerializeField] private float orbitSensitivity = 0.15f;
    [SerializeField] private float minPitch = 10f;
    [SerializeField] private float maxPitch = 75f;

    [Header("Dynamic Zoom Based on Pitch")]
    [SerializeField] private bool dynamicZoomOnRotation = true;
    [SerializeField] private float maxDistanceMultiplier = 1.5f;

    [Header("Ground Clearance")]
    [SerializeField] private float foregroundClearance = 1.5f;

    [Header("First-Person Settings")]
    [SerializeField] private float firstPersonHeight = 1.6f;
    [SerializeField, Range(20f, 120f)] private float firstPersonFieldOfView = 60f;
    [SerializeField] private float firstPersonLookSensitivity = 0.15f;
    [SerializeField, Range(-89f, 89f)] private float firstPersonMinPitch = -89f;
    [SerializeField, Range(-89f, 89f)] private float firstPersonMaxPitch = 89f;

    private Camera cam;
    private float targetZoom;
    private float yaw;
    private float pitch;
    private float firstPersonYaw;
    private float firstPersonPitch;
    private float startingZoom;
    private float startingYaw;
    private float startingPitch;
    private float rightButtonMovement;
    private Vector3 startingCameraLocalPosition;
    private bool startingCameraOrthographic;
    private float startingFieldOfView;
    private float startingNearClipPlane;
    private bool isFirstPerson;
    private GUIStyle compassLabelStyle;
    private GUIStyle compassMissionStyle;
    private PlayerInventory targetInventory;
    private VehicleInteraction targetVehicleInteraction;

    public bool IsFirstPerson => isFirstPerson;
    public Transform Target => target;

    public void SetTarget(Transform newTarget)
    {
        target = newTarget;
        targetInventory = target != null ? target.GetComponent<PlayerInventory>() : null;
        targetVehicleInteraction = target != null ? target.GetComponent<VehicleInteraction>() : null;
    }

    private void Start()
    {
        if (target != null)
        {
            targetInventory = target.GetComponent<PlayerInventory>();
            targetVehicleInteraction = target.GetComponent<VehicleInteraction>();
        }
        cam = GetComponentInChildren<Camera>();
        Vector3 angles = transform.eulerAngles;
        yaw = angles.y;
        pitch = Mathf.DeltaAngle(0f, angles.x);
        startingYaw = yaw;
        startingPitch = pitch;

        if (cam != null)
        {
            targetZoom = cam.orthographicSize;
            startingZoom = targetZoom;
            startingCameraLocalPosition = cam.transform.localPosition;
            startingCameraOrthographic = cam.orthographic;
            startingFieldOfView = cam.fieldOfView;
            startingNearClipPlane = cam.nearClipPlane;
        }
    }

    private void LateUpdate()
    {
        if (target == null) return;

        bool ridingVehicle = targetVehicleInteraction != null && targetVehicleInteraction.IsRidingVehicle;
        if (ridingVehicle)
        {
            if (isFirstPerson) ToggleCameraMode();
        }
        else if (Keyboard.current != null && Keyboard.current.vKey.wasPressedThisFrame)
        {
            ToggleCameraMode();
        }

        if (isFirstPerson)
        {
            UpdateFirstPerson();
            return;
        }

        Vector3 desiredPosition = target.position;
        transform.position = Vector3.Lerp(transform.position, desiredPosition, smoothSpeed * Time.deltaTime);

        if (Mouse.current != null)
        {
            if (Mouse.current.rightButton.wasPressedThisFrame)
            {
                rightButtonMovement = 0f;
            }

            if (Mouse.current.rightButton.isPressed || Mouse.current.rightButton.wasReleasedThisFrame)
            {
                Vector2 dragDelta = Mouse.current.delta.ReadValue();
                rightButtonMovement += dragDelta.magnitude;

                if (dragDelta.sqrMagnitude > 0f)
                {
                    yaw += dragDelta.x * orbitSensitivity;
                    pitch = Mathf.Clamp(pitch - dragDelta.y * orbitSensitivity, minPitch, maxPitch);
                    transform.rotation = Quaternion.Euler(pitch, yaw, 0f);
                }
            }

            if (Mouse.current.rightButton.wasReleasedThisFrame && rightButtonMovement < 5f)
            {
                ResetView();
            }

            if (cam != null)
            {
                float scrollValue = Mouse.current.scroll.ReadValue().y;
                if (Mathf.Abs(scrollValue) > 0.001f)
                {
                    targetZoom -= Mathf.Sign(scrollValue) * zoomSpeed;
                    targetZoom = Mathf.Clamp(targetZoom, minZoom, maxZoom);
                }
            }
        }

        if (cam != null && cam.orthographic)
        {
            float zoomWithPitch = targetZoom;
            if (dynamicZoomOnRotation)
            {
                float pitchT = Mathf.InverseLerp(maxPitch, minPitch, pitch);
                zoomWithPitch = Mathf.Lerp(targetZoom, targetZoom * maxDistanceMultiplier, pitchT);
            }

            cam.orthographicSize = Mathf.Lerp(cam.orthographicSize, zoomWithPitch, smoothSpeed * Time.deltaTime);

            // Move back along the viewing direction so the orthographic foreground starts above the ground.
            cam.transform.localPosition = startingCameraLocalPosition;
            Vector3 nearBottom = cam.transform.position
                + cam.transform.forward * cam.nearClipPlane
                - cam.transform.up * cam.orthographicSize;
            float downwardSlope = -cam.transform.forward.y;
            if (downwardSlope > 0.001f)
            {
                float lift = target.position.y + foregroundClearance - nearBottom.y;
                if (lift > 0f)
                {
                    cam.transform.position -= cam.transform.forward * (lift / downwardSlope);
                }
            }
        }
    }

    private void ResetView()
    {
        yaw = startingYaw;
        pitch = startingPitch;
        targetZoom = startingZoom;
        transform.rotation = Quaternion.Euler(pitch, yaw, 0f);
    }

    public void ToggleCameraMode()
    {
        if (!isFirstPerson && targetVehicleInteraction != null && targetVehicleInteraction.IsRidingVehicle)
            return;

        isFirstPerson = !isFirstPerson;

        if (cam == null)
        {
            cam = GetComponentInChildren<Camera>();
        }

        if (isFirstPerson)
        {
            firstPersonYaw = transform.eulerAngles.y;
            firstPersonPitch = 0f;

            if (cam != null)
            {
                cam.orthographic = false;
                cam.fieldOfView = firstPersonFieldOfView;
                cam.transform.localPosition = Vector3.zero;
                cam.nearClipPlane = Mathf.Min(cam.nearClipPlane, 0.01f);
            }
        }
        else
        {
            yaw = transform.eulerAngles.y;
            pitch = Mathf.Clamp(pitch, minPitch, maxPitch);
            transform.rotation = Quaternion.Euler(pitch, yaw, 0f);

            if (cam != null)
            {
                cam.orthographic = startingCameraOrthographic;
                cam.fieldOfView = startingFieldOfView;
                cam.transform.localPosition = startingCameraLocalPosition;
                cam.nearClipPlane = startingNearClipPlane;
            }
        }

        rightButtonMovement = 0f;
    }

    private void UpdateFirstPerson()
    {
        if (target == null) return;

        transform.position = target.position + Vector3.up * firstPersonHeight;

        if (Mouse.current != null && Mouse.current.rightButton.isPressed)
        {
            Vector2 dragDelta = Mouse.current.delta.ReadValue();
            if (dragDelta.sqrMagnitude > 0f)
            {
                firstPersonYaw += dragDelta.x * firstPersonLookSensitivity;
                firstPersonPitch = Mathf.Clamp(
                    firstPersonPitch - dragDelta.y * firstPersonLookSensitivity,
                    firstPersonMinPitch,
                    firstPersonMaxPitch);
            }
        }

        transform.rotation = Quaternion.Euler(firstPersonPitch, firstPersonYaw, 0f);
        if (cam != null)
        {
            cam.transform.localPosition = Vector3.zero;
            cam.orthographic = false;
            cam.fieldOfView = firstPersonFieldOfView;
        }
    }

    private void OnGUI()
    {
        if (target == null) return;

        float width = Mathf.Min(220f, Screen.width - 24f);
        if (width <= 0f) return;

        Rect bounds = UIDragManager.GetRect("camera-compass",
            new Rect((Screen.width - width) * 0.5f, 8f, width, 66f), 66f);
        if (Event.current.type != EventType.Repaint) return;

        if (compassLabelStyle == null)
        {
            compassLabelStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = 12
            };
            compassMissionStyle = new GUIStyle(compassLabelStyle)
            {
                fontStyle = FontStyle.Bold,
                fontSize = 14
            };
        }

        GUI.BeginGroup(bounds);

        float heading = Mathf.Repeat(transform.eulerAngles.y, 360f);
        for (int i = 0; i < CompassDirections.Length; i++)
        {
            float delta = Mathf.DeltaAngle(heading, i * 45f);
            if (Mathf.Abs(delta) > 90f) continue;

            float x = width * (0.5f + delta / 180f);
            GUI.Label(new Rect(x - 20f, 0f, 40f, 18f), CompassDirections[i], compassLabelStyle);
        }

        float markerY = 17f;
        if (targetInventory != null
            && targetInventory.TryGetSelectedWaypoint(out WaypointData waypoint)
            && targetInventory.IsWaypointSceneLoaded(waypoint)
            && TryGetCompassMarker(target.position, waypoint.Position, heading, out float waypointOffset))
        {
            float margin = Mathf.Min(18f, width * 0.5f);
            float x = Mathf.Clamp(width * (0.5f + waypointOffset / 180f), margin, width - margin);
            compassMissionStyle.normal.textColor = new Color(0.1f, 0.8f, 1f);
            string marker = "W";
            if (waypointOffset <= -90f) marker = "<" + marker;
            else if (waypointOffset >= 90f) marker += ">";
            GUI.Label(new Rect(x - 18f, markerY, 36f, 18f), marker, compassMissionStyle);
            markerY += 17f;
        }

        if (targetInventory != null
            && targetInventory.TryGetDeliveryDestination(out Vector3 destination, out bool isLoad)
            && TryGetCompassMarker(target.position, destination, heading, out float markerOffset))
        {
            float margin = Mathf.Min(18f, width * 0.5f);
            float x = Mathf.Clamp(width * (0.5f + markerOffset / 180f), margin, width - margin);
            compassMissionStyle.normal.textColor = isLoad ? new Color(0.1f, 0.8f, 1f) : new Color(1f, 0.55f, 0.08f);
            string marker = isLoad ? "L" : "U";
            if (markerOffset <= -90f) marker = "<" + marker;
            else if (markerOffset >= 90f) marker += ">";
            GUI.Label(new Rect(x - 18f, markerY, 36f, 18f), marker, compassMissionStyle);
            markerY += 17f;
        }

        GUI.Label(new Rect(width * 0.5f - 20f, Mathf.Max(34f, markerY), 40f, 15f), "^", compassLabelStyle);
        GUI.EndGroup();
    }

    private static bool TryGetCompassMarker(Vector3 origin, Vector3 destination, float heading, out float offset)
    {
        Vector3 direction = destination - origin;
        if (direction.x * direction.x + direction.z * direction.z < 0.0001f)
        {
            offset = 0f;
            return false;
        }
        float bearing = Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg;
        offset = Mathf.Clamp(Mathf.DeltaAngle(heading, bearing), -90f, 90f);
        return true;
    }
}