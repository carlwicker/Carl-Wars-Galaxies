using System;
using System.Text;
using Unity.Collections;
using Unity.Netcode;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

[DefaultExecutionOrder(100)]
public class PlayerChat : NetworkBehaviour
{
    private const float BubbleBarSpacing = 6f;

    [SerializeField] private float bubbleDuration = 8f;
    [SerializeField] private float bubbleHeight = 3.35f;
    [SerializeField] private Transform visualRoot;

    public bool IsChatActive { get; private set; }
    public bool IsExitMenuOpen { get; private set; }

    private TMP_Text bubbleText;
    private UnifiedNameplate bubbleNameplate;
    private NameplateBackground bubbleBackground;
    private PlayerHAM ham;
    private PlayerInteraction playerInteraction;
    private PlayerInventory playerInventory;
    private VehicleInteraction vehicleInteraction;
    private Vector3 bubbleBaseLocalPosition;
    private string chatInput = string.Empty;
    private int chatActivationFrame = -1;
    private bool focusInputOnNextGuiPass;
    private Coroutine hideBubbleCoroutine;
    private CursorLockMode previousCursorLockState;
    private bool previousCursorVisibility;
    private GUIStyle exitMenuTitleStyle;

    private void Awake()
    {
        ham = GetComponent<PlayerHAM>();
        playerInteraction = GetComponent<PlayerInteraction>();
        playerInventory = GetComponent<PlayerInventory>();
        vehicleInteraction = GetComponent<VehicleInteraction>();
        EnsureBubble();
    }

    private void LateUpdate()
    {
        if (bubbleText == null || !bubbleText.gameObject.activeInHierarchy || ham == null || !ham.IsSpawned)
            return;

        Camera camera = Camera.main;
        if (camera != null)
            PositionBubble(camera);
    }

    private void PositionBubble(Camera camera)
    {
        Transform bubbleTransform = bubbleText.transform;
        bubbleTransform.localPosition = bubbleBaseLocalPosition;
        bubbleTransform.rotation = camera.transform.rotation;

        Vector3 barAnchor = ham.GetBarAnchorScreenPosition(camera);
        if (barAnchor.z <= 0f || !bubbleBackground.TryGetBottomWorldPosition(out Vector3 bottomWorld))
            return;

        Vector3 bottomScreen = camera.WorldToScreenPoint(bottomWorld);
        if (bottomScreen.z <= 0f) return;

        float offset = PlayerHAM.GetBarTopScreenY(barAnchor) + BubbleBarSpacing - bottomScreen.y;
        if (offset > 0f)
        {
            Vector3 positionScreen = camera.WorldToScreenPoint(bubbleTransform.position);
            positionScreen.y += offset;
            bubbleTransform.position = camera.ScreenToWorldPoint(positionScreen);
        }
    }

    public override void OnNetworkDespawn()
    {
        CloseExitMenu();
        if (hideBubbleCoroutine != null)
        {
            StopCoroutine(hideBubbleCoroutine);
            hideBubbleCoroutine = null;
        }
    }

    private void Update()
    {
        if (!IsOwner) return;

        Keyboard keyboard = Keyboard.current;
        if (keyboard == null) return;

        bool enterPressed = keyboard.enterKey.wasPressedThisFrame
            || keyboard.numpadEnterKey.wasPressedThisFrame;
        HandleInput(keyboard.escapeKey.wasPressedThisFrame, enterPressed);
    }

    private void HandleInput(bool escapePressed, bool enterPressed)
    {
        if (IsChatActive)
        {
            if (escapePressed)
            {
                CancelChat();
            }
            else if (enterPressed && chatActivationFrame != Time.frameCount)
            {
                SendChat();
            }
            return;
        }

        if (escapePressed)
        {
            if ((playerInteraction != null && playerInteraction.DidHandleEscapeThisFrame)
                || (vehicleInteraction != null && vehicleInteraction.DidHandleEscapeThisFrame))
                return;

            if (IsExitMenuOpen)
                CloseExitMenu();
            else
                OpenExitMenu();
            return;
        }

        if (IsExitMenuOpen) return;

        if (enterPressed)
        {
            IsChatActive = true;
            chatActivationFrame = Time.frameCount;
            focusInputOnNextGuiPass = true;
        }
    }

    private void OnGUI()
    {
        if (!IsOwner) return;

        if (IsExitMenuOpen)
        {
            DrawExitMenu();
            return;
        }

        if (!IsChatActive) return;

        Rect chatPanel = UIDragManager.GetRect("player-chat",
            new Rect(12f, Screen.height - 72f, 420f, 60f), new Rect(0f, 0f, 18f, 60f));
        GUI.Box(chatPanel, GUIContent.none);
        if (!UIDragManager.IsLocked)
            GUI.Label(new Rect(chatPanel.x + 2f, chatPanel.y + 18f, 16f, 24f), "::");
        GUILayout.BeginArea(new Rect(chatPanel.x + 20f, chatPanel.y, chatPanel.width - 20f, chatPanel.height));
        GUILayout.BeginHorizontal();
        GUI.SetNextControlName("PlayerChatInput");
        chatInput = GUILayout.TextField(chatInput, 128, GUILayout.Width(300f), GUILayout.Height(26f));
        if (focusInputOnNextGuiPass)
        {
            GUI.FocusControl("PlayerChatInput");
            focusInputOnNextGuiPass = false;
        }

        if (GUILayout.Button("Say", GUILayout.Width(80f), GUILayout.Height(26f)))
        {
            SendChat();
            GUIUtility.ExitGUI();
        }
        GUILayout.EndHorizontal();
        GUILayout.EndArea();

    }

    private void OpenExitMenu()
    {
        previousCursorLockState = Cursor.lockState;
        previousCursorVisibility = Cursor.visible;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        IsExitMenuOpen = true;
    }

    private void CloseExitMenu()
    {
        if (!IsExitMenuOpen) return;

        IsExitMenuOpen = false;
        Cursor.lockState = previousCursorLockState;
        Cursor.visible = previousCursorVisibility;
    }

    private void DrawExitMenu()
    {
        float width = Mathf.Min(320f, Screen.width - 24f);
        float height = 190f;
        Rect panel = new Rect(
            (Screen.width - width) * 0.5f,
            (Screen.height - height) * 0.5f,
            width,
            height);
        Color previousGuiColor = GUI.color;
        GUI.color = new Color(0f, 0f, 0f, 0.65f);
        GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), Texture2D.whiteTexture);
        GUI.color = previousGuiColor;
        GUI.Box(panel, GUIContent.none);
        GUILayout.BeginArea(panel);
        GUILayout.Space(18f);

        if (exitMenuTitleStyle == null)
        {
            exitMenuTitleStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = 22,
                fontStyle = FontStyle.Bold
            };
        }

        GUILayout.Label("Game Menu", exitMenuTitleStyle, GUILayout.Height(36f));
        GUILayout.Space(14f);
        if (GUILayout.Button("Resume", GUILayout.Height(36f)))
            CloseExitMenu();
        GUILayout.Space(8f);
        if (GUILayout.Button("Exit Game", GUILayout.Height(36f)))
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
        GUILayout.EndArea();
    }

    private void SendChat()
    {
        string message = chatInput.Trim();
        if (!string.IsNullOrEmpty(message))
        {
            if (string.Equals(message, "/way", StringComparison.OrdinalIgnoreCase))
                CreateWaypointFromSelection();
            else
                SendChatServerRpc(new FixedString128Bytes(TruncateMessage(message)));
        }

        CloseChatWindow();
    }

    private void CreateWaypointFromSelection()
    {
        if (playerInteraction == null || playerInventory == null)
        {
            Debug.LogError("Cannot create a waypoint because the player interaction or inventory component is missing.", this);
            return;
        }

        Transform target = playerInteraction.SelectedTarget;
        if (target == null)
        {
            playerInventory.ShowWaypointStatus("Select a target before entering /way.");
            return;
        }

        TMP_Text nameplate = target.GetComponentInChildren<TMP_Text>();
        string waypointName = nameplate != null && !string.IsNullOrWhiteSpace(nameplate.text)
            ? nameplate.text : target.name;
        if (!TryGetWaypointFootprint(target, out Vector3 position, out float radius))
        {
            playerInventory.ShowWaypointStatus("Cannot determine the selected target's size.");
            return;
        }

        UnityEngine.SceneManagement.Scene targetScene = target.gameObject.scene;
        string sceneName = targetScene.IsValid() && targetScene.name != "DontDestroyOnLoad"
            ? targetScene.name : UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
        playerInventory.RequestAddWaypoint(waypointName, sceneName, position, radius);
    }

    internal static bool TryGetWaypointFootprint(Transform target, out Vector3 position, out float radius)
    {
        Bounds bounds = default;
        bool found = false;
        foreach (MeshRenderer renderer in target.GetComponentsInChildren<MeshRenderer>())
        {
            if (!renderer.enabled || renderer.GetComponentInParent<TMP_Text>() != null) continue;
            if (found) bounds.Encapsulate(renderer.bounds);
            else bounds = renderer.bounds;
            found = true;
        }

        if (!found)
        {
            foreach (Collider collider in target.GetComponentsInChildren<Collider>())
            {
                if (!collider.enabled || collider.isTrigger) continue;
                if (found) bounds.Encapsulate(collider.bounds);
                else bounds = collider.bounds;
                found = true;
            }
        }

        if (!found)
        {
            position = default;
            radius = 0f;
            return false;
        }

        position = new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
        radius = new Vector2(bounds.extents.x, bounds.extents.z).magnitude + 1f;
        return true;
    }

    private void CancelChat()
    {
        CloseChatWindow();
    }

    private void CloseChatWindow()
    {
        chatInput = string.Empty;
        IsChatActive = false;
        chatActivationFrame = -1;
        focusInputOnNextGuiPass = false;
        GUI.FocusControl(null);
    }

    [ServerRpc]
    private void SendChatServerRpc(FixedString128Bytes message)
    {
        ShowMessageClientRpc(message);
    }

    [ClientRpc]
    private void ShowMessageClientRpc(FixedString128Bytes message)
    {
        if (bubbleText == null) return;

        string text = message.ToString().Trim();
        bubbleText.gameObject.SetActive(!string.IsNullOrEmpty(text));
        bubbleText.text = string.IsNullOrEmpty(text) ? string.Empty : $"[{text}]";
        if (!string.IsNullOrEmpty(text))
        {
            bubbleNameplate.Refresh();
        }

        if (hideBubbleCoroutine != null)
        {
            StopCoroutine(hideBubbleCoroutine);
        }

        if (!string.IsNullOrEmpty(text))
        {
            hideBubbleCoroutine = StartCoroutine(HideBubbleAfterDelay());
        }
    }

    private System.Collections.IEnumerator HideBubbleAfterDelay()
    {
        yield return new WaitForSeconds(bubbleDuration);
        if (bubbleText != null)
        {
            bubbleText.gameObject.SetActive(false);
            bubbleText.text = string.Empty;
        }
        hideBubbleCoroutine = null;
    }

    private void EnsureBubble()
    {
        Transform bubbleParent = visualRoot != null ? visualRoot : transform;
        Transform existingBubble = bubbleParent.Find("Chat Bubble");
        if (existingBubble != null)
        {
            bubbleText = existingBubble.GetComponent<TMP_Text>();
            if (bubbleText != null)
            {
                ConfigureBubbleAppearance();
                return;
            }
        }

        GameObject bubbleObject = new GameObject("Chat Bubble");
        bubbleObject.transform.SetParent(bubbleParent, false);
        bubbleObject.transform.localPosition = new Vector3(0f, bubbleHeight, 0f);
        bubbleObject.transform.localScale = Vector3.one * 0.2f;

        TextMeshPro bubble = bubbleObject.AddComponent<TextMeshPro>();
        bubble.text = string.Empty;
        bubble.fontSize = 24f;
        bubble.alignment = TextAlignmentOptions.Center;
        bubble.textWrappingMode = TextWrappingModes.Normal;
        bubble.rectTransform.sizeDelta = new Vector2(30f, 5f);
        bubble.gameObject.AddComponent<LookAtCamera>();
        bubbleText = bubble;
        ConfigureBubbleAppearance();
        bubble.gameObject.SetActive(false);
    }

    private void ConfigureBubbleAppearance()
    {
        bubbleText.color = Color.white;
        bubbleNameplate = bubbleText.GetComponent<UnifiedNameplate>();
        if (bubbleNameplate == null)
        {
            bubbleNameplate = bubbleText.gameObject.AddComponent<UnifiedNameplate>();
        }
        bubbleBackground = bubbleText.GetComponent<NameplateBackground>();
        bubbleBaseLocalPosition = bubbleText.transform.localPosition;
    }

    private static string TruncateMessage(string value)
    {
        const int maxUtf8Bytes = 125;
        int length = value.Length;

        while (length > 0 && Encoding.UTF8.GetByteCount(value.Substring(0, length)) > maxUtf8Bytes)
        {
            length--;
            if (length > 0 && char.IsHighSurrogate(value[length - 1]) && char.IsLowSurrogate(value[length]))
            {
                length--;
            }
        }

        return value.Substring(0, length);
    }
}
