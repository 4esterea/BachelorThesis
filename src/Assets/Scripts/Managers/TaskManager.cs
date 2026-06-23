using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

public class TaskManager : MonoBehaviour
{
    public static TaskManager Instance { get; private set; }

    [Serializable]
    public class TaskEntry
    {
        public string id;
        public string description;
        public bool completed;
    }

    private static readonly (string id, string description)[] AllTasks =
    {
        ("take_key", "Take Key"),
        ("lock_door", "Lock Door"),
        ("barricade_door", "Barricade Door"),
        ("find_weapon", "Find Something for Self-Defense"),
        ("mute_phone", "Mute Phone"),
        ("stay_quiet_and_survive", "Be Quiet and Survive"),
        ("escape", "Escape"),
        ("neutralize_shooter", "Neutralize Shooter"),
    };

    private List<TaskEntry> _tasks = new List<TaskEntry>();
    public IReadOnlyList<TaskEntry> Tasks => _tasks;

    private VisualElement _tasksContainer;
    private Dictionary<string, VisualElement> _taskElements = new Dictionary<string, VisualElement>();

    private bool _tasksVisible = true;
    private bool _allowTasksToggle = true;
    private bool _revealTasksOnFirstGunshot;
    private bool _revealedTasksCanToggle = true;
    private bool _revealedTasksVisible = true;
    private const float kTaskPanelTransitionDuration = 0.18f;

    private void Awake()
    {
        if (Instance == null) Instance = this;
        else Destroy(gameObject);
    }

    private void Start()
    {
        _tasks.Clear();
        foreach (var (id, desc) in AllTasks)
            _tasks.Add(new TaskEntry { id = id, description = desc, completed = false });

        InventoryManager im = InventoryManager.Instance;
        if (im != null)
            im.OnItemAddedEvent += OnItemAdded;

        Door.OnDoorLockedEvent += OnDoorLocked;
        Door.OnDoorBarricadedEvent += OnDoorBarricaded;
        DoorDetector.OnFurniturePositionedEvent += OnFurniturePositioned;
        Shooter.OnGunshotFired += OnGunshotFired;

        StartCoroutine(DelayedSetupUI());
    }

    private void OnDestroy()
    {
        InventoryManager im = InventoryManager.Instance;
        if (im != null)
            im.OnItemAddedEvent -= OnItemAdded;

        Door.OnDoorLockedEvent -= OnDoorLocked;
        Door.OnDoorBarricadedEvent -= OnDoorBarricaded;
        DoorDetector.OnFurniturePositionedEvent -= OnFurniturePositioned;
        Shooter.OnGunshotFired -= OnGunshotFired;
    }

    private IEnumerator DelayedSetupUI()
    {
        yield return null;
        BindUI();
    }

    private void BindUI()
    {
        if (UIManager.Instance == null || UIManager.Instance.Root == null) return;

        _tasksContainer = UIManager.Instance.Root.rootVisualElement.Q<VisualElement>("tasks");
        if (_tasksContainer == null) return;

        _taskElements.Clear();
        foreach (var (id, _) in AllTasks)
        {
            var el = _tasksContainer.Q<VisualElement>($"task-{id}");
            if (el != null)
                _taskElements[id] = el;
        }

        // Reveal all entries with a staggered animation.
        StartCoroutine(RevealAllTasks());
        ApplyTasksVisibilityState();
    }

    private IEnumerator RevealAllTasks()
    {
        foreach (var (id, _) in AllTasks)
        {
            if (_taskElements.TryGetValue(id, out var el))
            {
                yield return null;
                el.AddToClassList("show");
            }
        }
    }


    public void CompleteTask(string id) => MarkTaskComplete(id);

    public bool IsTaskComplete(string id)
    {
        var t = _tasks.Find(x => x.id == id);
        return t != null && t.completed;
    }

    public void ToggleTasksUI()
    {
        if (!_allowTasksToggle) return;
        if (_tasksContainer == null) return;

        _tasksVisible = !_tasksVisible;
        ApplyTasksVisibilityState();
    }

    public void ConfigureVisibility(bool showTasks, bool canToggle)
    {
        ConfigureVisibility(showTasks, canToggle, false);
    }

    public void ConfigureVisibility(bool showTasks, bool canToggle, bool revealOnFirstGunshot)
    {
        _revealTasksOnFirstGunshot = revealOnFirstGunshot;
        _revealedTasksVisible = showTasks;
        _revealedTasksCanToggle = canToggle;
        _tasksVisible = revealOnFirstGunshot ? false : showTasks;
        _allowTasksToggle = revealOnFirstGunshot ? false : canToggle;
        ApplyTasksVisibilityState();
    }

    private void OnItemAdded(GameObject item)
    {
        if (item == null) return;
        var ip = item.GetComponent<ItemPickup>();
        if (ip == null) return;

        if (ip.ItemName != null && ip.ItemName.Equals("Key", StringComparison.OrdinalIgnoreCase))
            MarkTaskComplete("take_key");

        if (ip.ItemType == ItemType.Scissors || ip.ItemType == ItemType.FireExtinguisher)
            MarkTaskComplete("find_weapon");
    }

    private void OnDoorLocked(GameObject invoker, Door door)
    {
        if (door == null) return;
        GameObject room = ResolveRoomFromDoor(door.transform);
        if (room == null || !AreAllRoomDoorsLocked(room)) return;

        MarkTaskComplete("lock_door");
        TutorialUIHandler.RaiseGlobalEvent("DoorLocked");
    }

    private void OnFurniturePositioned(GameObject furniture, Door door)
    {
        TutorialUIHandler.RaiseGlobalEvent("FurniturePositioned");
    }

    private void OnDoorBarricaded(GameObject barricader, Door door)
    {
        if (door == null) return;
        GameObject room = ResolveRoomFromDoor(door.transform);
        if (room == null || !AreAllRoomDoorsBarricaded(room)) return;

        MarkTaskComplete("barricade_door");
        TutorialUIHandler.RaiseGlobalEvent("DoorBarricaded");
    }

    private void OnGunshotFired(Vector3 _)
    {
        if (!_revealTasksOnFirstGunshot) return;

        _revealTasksOnFirstGunshot = false;
        _tasksVisible = _revealedTasksVisible;
        _allowTasksToggle = _revealedTasksCanToggle;
        ApplyTasksVisibilityState();
    }

    private void MarkTaskComplete(string id)
    {
        var task = _tasks.Find(x => x.id == id);
        if (task == null || task.completed) return;

        task.completed = true;
        DLog.Log($"TaskManager: Completed task: {task.description} ({id})");

        if (_taskElements.TryGetValue(id, out var row))
        {
            row.AddToClassList("task-completed");
            StartCoroutine(PulseTaskCompletion(row));
        }

        if (ScoreManager.Instance != null)
            ScoreManager.Instance.RegisterTaskCompleted(id);
    }

    private IEnumerator PulseTaskCompletion(VisualElement row)
    {
        row.AddToClassList("task-pulse");
        yield return new WaitForSeconds(0.4f);
        row.RemoveFromClassList("task-pulse");
    }

    private void ApplyTasksVisibilityState()
    {
        if (_tasksContainer == null) return;
        _tasksContainer.style.display = DisplayStyle.Flex;

        if (_tasksVisible)
        {
            _tasksContainer.RemoveFromClassList("tasks-hidden");
            _tasksContainer.pickingMode = PickingMode.Position;
            return;
        }

        _tasksContainer.AddToClassList("tasks-hidden");
        if (_allowTasksToggle)
            StartCoroutine(DisablePickingAfterDelay(kTaskPanelTransitionDuration));
        else
            _tasksContainer.pickingMode = PickingMode.Ignore;
    }

    private IEnumerator DisablePickingAfterDelay(float delay)
    {
        yield return new WaitForSeconds(delay);
        if (_tasksContainer != null)
            _tasksContainer.pickingMode = PickingMode.Ignore;
    }

    private static GameObject ResolveRoomFromDoor(Transform doorTransform)
    {
        Transform current = doorTransform;
        while (current != null)
        {
            if (current.CompareTag("Room"))
                return current.gameObject;
            current = current.parent;
        }
        return null;
    }

    private static bool AreAllRoomDoorsLocked(GameObject room)
    {
        if (room == null) return false;
        Door[] doors = room.GetComponentsInChildren<Door>(true);
        if (doors == null || doors.Length == 0) return false;
        for (int i = 0; i < doors.Length; i++)
            if (doors[i] == null || !doors[i].IsLocked) return false;
        return true;
    }

    private static bool AreAllRoomDoorsBarricaded(GameObject room)
    {
        if (room == null) return false;
        Door[] doors = room.GetComponentsInChildren<Door>(true);
        if (doors == null || doors.Length == 0) return false;
        for (int i = 0; i < doors.Length; i++)
            if (doors[i] == null || !doors[i].IsBarricaded) return false;
        return true;
    }
}
