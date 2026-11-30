using System.Collections.Generic;
using UnityEngine;

[DefaultExecutionOrder(10000)]
public sealed class UIDragManager : MonoBehaviour
{
    private static readonly Dictionary<string, Rect> PanelPositions = new Dictionary<string, Rect>();
    private static UIDragManager instance;
    private static string activePanel;
    private static Vector2 dragOffset;
    private static bool isLocked = true;

    public static bool IsLocked => isLocked;
    internal static Rect LockButton => new Rect(Screen.width - 140f, Screen.height - 42f, 128f, 30f);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Initialize()
    {
        EnsureInstance();
    }

    private static void EnsureInstance()
    {
        if (instance != null) return;

        GameObject manager = new GameObject(nameof(UIDragManager));
        instance = manager.AddComponent<UIDragManager>();
        DontDestroyOnLoad(manager);
    }

    public static Rect GetRect(string id, Rect defaultRect, float headerHeight = 26f)
    {
        return GetRect(id, defaultRect, new Rect(0f, 0f, defaultRect.width,
            Mathf.Min(headerHeight, defaultRect.height)));
    }

    public static Rect GetRect(string id, Rect defaultRect, Rect dragHandle)
    {
        EnsureInstance();

        if (!PanelPositions.TryGetValue(id, out Rect panel))
            panel = defaultRect;

        Event currentEvent = Event.current;
        if (!isLocked && currentEvent != null)
        {
            Rect handle = new Rect(panel.x + dragHandle.x, panel.y + dragHandle.y,
                dragHandle.width, dragHandle.height);
            if (currentEvent.type == EventType.MouseDown && currentEvent.button == 0
                && handle.Contains(currentEvent.mousePosition))
            {
                activePanel = id;
                dragOffset = currentEvent.mousePosition - panel.position;
                currentEvent.Use();
            }
            else if (activePanel == id && currentEvent.type == EventType.MouseDrag)
            {
                panel.position = currentEvent.mousePosition - dragOffset;
                panel.x = Mathf.Clamp(panel.x, 0f, Mathf.Max(0f, Screen.width - panel.width));
                panel.y = Mathf.Clamp(panel.y, 0f, Mathf.Max(0f, Screen.height - panel.height));
                currentEvent.Use();
            }
            else if (activePanel == id && currentEvent.type == EventType.MouseUp)
            {
                activePanel = null;
                currentEvent.Use();
            }
        }

        PanelPositions[id] = panel;
        return panel;
    }

    private void OnGUI()
    {
        if (GUI.Button(LockButton, isLocked ? "UI: Locked" : "UI: Unlocked"))
        {
            isLocked = !isLocked;
            if (isLocked) activePanel = null;
        }
    }
}
