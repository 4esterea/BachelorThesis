using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Serialization;

// Collects spawn location data via serialized Transform arrays and randomizes
// positions of Player and Shooter at the start of each game.
public class SpawnManager : MonoBehaviour
{
    public static SpawnManager Instance { get; private set; }

    [Header("References")]
    [SerializeField] private GameObject playerRoot;

    [SerializeField] private GameObject shooterObject;

    [Header("Spawn Locations")]
    [SerializeField] private Transform[] playerSpawnPoints;

    [SerializeField] private Transform[] shooterSpawnPoints;

    [Header("Settings")]
    [SerializeField] private bool randomizePlayer = true;
    [SerializeField] private bool randomizeShooter = true;

    [Header("Room Key Spawning")]
    [SerializeField] private bool spawnRoomKeys = true;
    [SerializeField] private string roomTag = "Room";
    [SerializeField] private GameObject roomKeyPrefab;
    [SerializeField] private float roomKeyLift = 0.03f;
    [FormerlySerializedAs("roomKeyLocalRotation")]
    [SerializeField] private Vector3 roomKeyWorldRotation = new Vector3(90f, 30f, 90f);

    [Header("Room Scissors Spawning")]
    [SerializeField] private bool spawnRoomScissors = true;
    [SerializeField] private GameObject roomScissorsPrefab;
    [SerializeField] private float roomScissorsLift = 0.03f;
    [SerializeField] private Vector3 roomScissorsWorldRotation = new Vector3(90f, 30f, 90f);

    [Header("Crowd")]
    [SerializeField] private Transform[] crowdSpawnPoints;
    [SerializeField] private bool randomizeCrowd = true;

    [Header("Debug")]
    [SerializeField] private bool debugLog = true;
    [SerializeField] private bool debugSpawnPlayerAtCurrentPosition = false;

    // Track spawned items for cleanup on re-randomize
    private readonly List<GameObject> _spawnedItems = new List<GameObject>();
    private readonly List<Transform> _roomDrawerBuffer = new List<Transform>(32);
    private readonly List<Transform> _availableRoomDrawerBuffer = new List<Transform>(32);
    private readonly Dictionary<Transform, HashSet<Transform>> _reservedRoomDrawers = new Dictionary<Transform, HashSet<Transform>>();
    private GameObject _spawnedShooterInstance;

    private void Awake()
    {
        if (Instance == null)
        {
            Instance = this;
        }
        else
        {
            Destroy(gameObject);
            return;
        }
    }

    // Run all randomization. Call again on game restart.
    public void RandomizeAll()
    {
        if (randomizePlayer) RandomizePlayer();
        if (randomizeShooter) RandomizeShooter();
        RandomizeShooterModelVariant();

        if (spawnRoomKeys || spawnRoomScissors)
        {
            ClearSpawnedItems();
        }

        _reservedRoomDrawers.Clear();

        if (spawnRoomKeys) SpawnRoomKeysInRooms();
        if (spawnRoomScissors) SpawnRoomScissorsInRooms();
        if (randomizeCrowd) RandomizeCrowd();
    }

    private void RandomizeCrowd()
    {
        if (CrowdManager.Instance == null) return;
            CrowdManager.Instance.SpawnCrowd(crowdSpawnPoints);
    }

    // Player

    private void RandomizePlayer()
    {
        if (debugSpawnPlayerAtCurrentPosition)
        {
            if (debugLog) DLog.Log("[SpawnManager] Debug: skipping player spawn randomization, using current scene position.");
            return;
        }

        if (playerSpawnPoints == null || playerSpawnPoints.Length == 0)
        {
            if (debugLog) DLog.LogWarning("[SpawnManager] No player spawn points assigned.");
            return;
        }

        if (playerRoot == null)
        {
            GameObject go = GameObject.FindGameObjectWithTag("Player");
            if (go != null) playerRoot = go.transform.root.gameObject;
        }
        if (playerRoot == null)
        {
            DLog.LogError("[SpawnManager] Cannot find Player.");
            return;
        }

        Transform chosen = playerSpawnPoints[Random.Range(0, playerSpawnPoints.Length)];
        if (chosen == null) return;

        Vector3 pos = SampleNavMesh(chosen.position);

        // CharacterController blocks transform.position
        CharacterController cc = playerRoot.GetComponentInChildren<CharacterController>();
        if (cc != null) cc.enabled = false;

        playerRoot.transform.position = pos;
        playerRoot.transform.rotation = chosen.rotation;

        if (cc != null) cc.enabled = true;

        if (debugLog) DLog.Log($"[SpawnManager] Player -> {chosen.name} ({pos})");
    }

    // Shooter

    private void RandomizeShooter()
    {
        if (shooterSpawnPoints == null || shooterSpawnPoints.Length == 0)
        {
            if (debugLog) DLog.LogWarning("[SpawnManager] No shooter spawn points assigned.");
            return;
        }

        Transform chosen = shooterSpawnPoints[Random.Range(0, shooterSpawnPoints.Length)];
        if (chosen == null) return;

        Vector3 pos = SampleNavMesh(chosen.position);
        Shooter shooter = EnsureShooterComponent(pos, chosen.rotation);
        if (shooter == null)
        {
            DLog.LogError("[SpawnManager] Cannot find Shooter.");
            return;
        }
        shooterObject = shooter.gameObject;

        // NPC base class sets _agent.nextPosition = _rb.position every frame, so we need to disable the NavMeshAgent while teleporting the shooter
        NavMeshAgent agent = shooterObject.GetComponent<NavMeshAgent>();
        Rigidbody rb = shooterObject.GetComponent<Rigidbody>();

        if (agent != null) agent.enabled = false;

        shooterObject.transform.position = pos;
        shooterObject.transform.rotation = chosen.rotation;

        if (rb != null)
        {
            rb.position = pos;
            rb.rotation = chosen.rotation;
        }

        if (agent != null)
        {
            agent.enabled = true;
            if (agent.isOnNavMesh) agent.Warp(pos);
        }

        if (debugLog) DLog.Log($"[SpawnManager] Shooter -> {chosen.name} ({pos})");
    }

    // Items

    private void RandomizeShooterModelVariant()
    {
        Shooter shooter = ResolveShooterComponent();
        if (shooter == null)
        {
            return;
        }

        shooter.RandomizeModelVariant();
    }

    private void SpawnRoomKeysInRooms()
    {
        GameObject keyPrefab = ResolveRoomKeyPrefab();
        if (keyPrefab == null)
        {
            DLog.LogWarning("[SpawnManager] Room key spawning enabled, but no key prefab was found.");
            return;
        }

        SpawnRoomItemInRandomDrawerPerRoom(
            keyPrefab,
            roomKeyLift,
            roomKeyWorldRotation,
            "key",
            PrepareDrawerSpawnedItemInstance);
    }

    private void SpawnRoomScissorsInRooms()
    {
        GameObject scissorsPrefab = ResolveRoomScissorsPrefab();
        if (scissorsPrefab == null)
        {
            DLog.LogWarning("[SpawnManager] Room scissors spawning enabled, but no scissors prefab was found.");
            return;
        }

        SpawnRoomItemInRandomDrawerPerRoom(
            scissorsPrefab,
            roomScissorsLift,
            roomScissorsWorldRotation,
            "scissors",
            PrepareDrawerSpawnedItemInstance);
    }

    private void SpawnRoomItemInRandomDrawerPerRoom(
        GameObject itemPrefab,
        float lift,
        Vector3 worldRotation,
        string itemLabel,
        System.Action<GameObject> prepareInstance)
    {
        if (itemPrefab == null)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(roomTag))
        {
            DLog.LogWarning($"[SpawnManager] Room {itemLabel} spawning skipped because roomTag is empty.");
            return;
        }

        GameObject[] rooms = GameObject.FindGameObjectsWithTag(roomTag);
        if (rooms == null || rooms.Length == 0)
        {
            if (debugLog) DLog.LogWarning($"[SpawnManager] No rooms found with tag '{roomTag}'.");
            return;
        }

        int spawnedCount = 0;
        for (int i = 0; i < rooms.Length; i++)
        {
            GameObject room = rooms[i];
            if (room == null)
            {
                continue;
            }

            _roomDrawerBuffer.Clear();
            CollectRoomDrawers(room.transform, _roomDrawerBuffer);

            if (_roomDrawerBuffer.Count == 0)
            {
                continue;
            }

            _availableRoomDrawerBuffer.Clear();
            HashSet<Transform> reservedDrawers = GetOrCreateReservedDrawers(room.transform);
            for (int drawerIndex = 0; drawerIndex < _roomDrawerBuffer.Count; drawerIndex++)
            {
                Transform drawer = _roomDrawerBuffer[drawerIndex];
                if (drawer != null && !reservedDrawers.Contains(drawer))
                {
                    _availableRoomDrawerBuffer.Add(drawer);
                }
            }

            if (_availableRoomDrawerBuffer.Count == 0)
            {
                if (debugLog)
                {
                    DLog.LogWarning($"[SpawnManager] Room '{room.name}' has no free drawers left for {itemLabel} spawning.");
                }

                continue;
            }

            Transform chosenDrawer = _availableRoomDrawerBuffer[Random.Range(0, _availableRoomDrawerBuffer.Count)];
            if (chosenDrawer == null)
            {
                continue;
            }

            Vector3 spawnPosition = GetDrawerSpawnPosition(chosenDrawer, lift);
            Quaternion spawnRotation = Quaternion.Euler(worldRotation);
            GameObject itemInstance = Instantiate(itemPrefab, spawnPosition, spawnRotation);
            itemInstance.name = itemPrefab.name;
            itemInstance.transform.SetParent(chosenDrawer, true);
            itemInstance.transform.rotation = spawnRotation;
            prepareInstance?.Invoke(itemInstance);
            _spawnedItems.Add(itemInstance);
            reservedDrawers.Add(chosenDrawer);
            spawnedCount++;

            if (debugLog)
            {
                DLog.Log($"[SpawnManager] Room {itemLabel} '{itemInstance.name}' -> room '{room.name}', drawer '{chosenDrawer.name}'.");
            }
        }

        if (debugLog)
        {
            DLog.Log($"[SpawnManager] Spawned {spawnedCount} room {itemLabel}(s) across {rooms.Length} room(s).");
        }
    }

    private HashSet<Transform> GetOrCreateReservedDrawers(Transform roomRoot)
    {
        if (roomRoot == null)
        {
            return null;
        }

        if (!_reservedRoomDrawers.TryGetValue(roomRoot, out HashSet<Transform> reserved))
        {
            reserved = new HashSet<Transform>();
            _reservedRoomDrawers.Add(roomRoot, reserved);
        }

        return reserved;
    }

    private void ClearSpawnedItems()
    {
        for (int i = _spawnedItems.Count - 1; i >= 0; i--)
        {
            if (_spawnedItems[i] != null)
            {
                Destroy(_spawnedItems[i]);
            }
        }

        _spawnedItems.Clear();
    }

    private GameObject ResolveRoomKeyPrefab()
    {
        if (roomKeyPrefab != null)
        {
            return roomKeyPrefab;
        }

        roomKeyPrefab = Resources.Load<GameObject>("Prefabs/Key");
        return roomKeyPrefab;
    }

    private GameObject ResolveRoomScissorsPrefab()
    {
        if (roomScissorsPrefab != null)
        {
            return roomScissorsPrefab;
        }

        roomScissorsPrefab = Resources.Load<GameObject>("Prefabs/Scissors");
        return roomScissorsPrefab;
    }

    private void CollectRoomDrawers(Transform roomRoot, List<Transform> results)
    {
        if (roomRoot == null || results == null)
        {
            return;
        }

        DrawerFurniture[] drawerFurnitures = roomRoot.GetComponentsInChildren<DrawerFurniture>(true);
        for (int i = 0; i < drawerFurnitures.Length; i++)
        {
            DrawerFurniture drawerFurniture = drawerFurnitures[i];
            if (drawerFurniture == null)
            {
                continue;
            }

            drawerFurniture.AddDrawerTransformsTo(results);
        }
    }

    private Vector3 GetDrawerSpawnPosition(Transform drawer, float lift)
    {
        if (drawer == null)
        {
            return Vector3.zero;
        }

        if (TryGetCombinedBounds(drawer, out Bounds bounds))
        {
            return bounds.center + drawer.up * lift;
        }

        return drawer.position + drawer.up * lift;
    }

    private void PrepareDrawerSpawnedItemInstance(GameObject itemInstance)
    {
        if (itemInstance == null)
        {
            return;
        }

        Rigidbody rb = itemInstance.GetComponent<Rigidbody>();
        if (rb != null)
        {
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
            rb.isKinematic = true;
        }

        ItemPickup pickup = itemInstance.GetComponent<ItemPickup>();
        if (pickup != null)
        {
            pickup.RefreshRuntimeState();
        }
    }

    private static bool TryGetCombinedBounds(Transform root, out Bounds bounds)
    {
        bounds = default;
        if (root == null)
        {
            return false;
        }

        bool hasBounds = false;
        Collider[] colliders = root.GetComponentsInChildren<Collider>(true);
        for (int i = 0; i < colliders.Length; i++)
        {
            Collider collider = colliders[i];
            if (collider == null || !collider.enabled || collider.isTrigger)
            {
                continue;
            }

            if (!hasBounds)
            {
                bounds = collider.bounds;
                hasBounds = true;
            }
            else
            {
                bounds.Encapsulate(collider.bounds);
            }
        }

        if (hasBounds)
        {
            return true;
        }

        Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < renderers.Length; i++)
        {
            Renderer renderer = renderers[i];
            if (renderer == null || !renderer.enabled)
            {
                continue;
            }

            if (!hasBounds)
            {
                bounds = renderer.bounds;
                hasBounds = true;
            }
            else
            {
                bounds.Encapsulate(renderer.bounds);
            }
        }

        return hasBounds;
    }

    private Shooter ResolveShooterComponent()
    {
        if (_spawnedShooterInstance != null && _spawnedShooterInstance.scene.IsValid() && _spawnedShooterInstance.scene.isLoaded)
        {
            Shooter spawnedShooter = _spawnedShooterInstance.GetComponent<Shooter>();
            if (spawnedShooter != null)
            {
                return spawnedShooter;
            }
        }

        if (shooterObject != null && shooterObject.scene.IsValid() && shooterObject.scene.isLoaded)
        {
            Shooter shooterOnObject = shooterObject.GetComponent<Shooter>();
            if (shooterOnObject != null)
            {
                return shooterOnObject;
            }
        }

        Shooter cachedShooter = Shooter.CachedInstance;
        if (cachedShooter != null)
        {
            shooterObject = cachedShooter.gameObject;
            return cachedShooter;
        }

        Shooter foundShooter = FindFirstObjectByType<Shooter>();
        if (foundShooter != null)
        {
            shooterObject = foundShooter.gameObject;
        }

        return foundShooter;
    }

    private Shooter EnsureShooterComponent(Vector3 spawnPosition, Quaternion spawnRotation)
    {
        Shooter existingShooter = ResolveShooterComponent();
        if (existingShooter != null)
        {
            return existingShooter;
        }

        if (shooterObject == null)
        {
            return null;
        }

        Shooter prefabShooter = shooterObject.GetComponent<Shooter>();
        if (prefabShooter == null)
        {
            return null;
        }

        _spawnedShooterInstance = Instantiate(shooterObject, spawnPosition, spawnRotation);
        _spawnedShooterInstance.name = shooterObject.name;

        if (GameManager.Instance != null)
        {
            GameManager.Instance.RegisterShooterObject(_spawnedShooterInstance);
        }

        bool shouldBeActive = GameManager.Instance == null
            || GameManager.Instance.CurrentPhase == GamePhase.Calm
            || GameManager.Instance.CurrentPhase == GamePhase.Active;
        _spawnedShooterInstance.SetActive(shouldBeActive);

        return _spawnedShooterInstance.GetComponent<Shooter>();
    }

    private static Vector3 SampleNavMesh(Vector3 position, float radius = 5f)
    {
        if (NavMesh.SamplePosition(position, out NavMeshHit hit, radius, NavMesh.AllAreas))
        {
            return hit.position;
        }
        return position;
    }

#if UNITY_EDITOR
    private void OnDrawGizmos()
    {
        DrawSpawnPointGizmos(playerSpawnPoints, Color.green, "P");
        DrawSpawnPointGizmos(shooterSpawnPoints, Color.red, "S");
        DrawSpawnPointGizmos(crowdSpawnPoints, Color.magenta, "C");
    }

    private static void DrawSpawnPointGizmos(Transform[] points, Color color, string label)
    {
        if (points == null) return;

        for (int i = 0; i < points.Length; i++)
        {
            Transform t = points[i];
            if (t == null) continue;

            Gizmos.color = color;
            Gizmos.DrawWireSphere(t.position, 0.4f);
            Gizmos.DrawLine(t.position, t.position + Vector3.up * 1.5f);

            // Direction arrow
            Vector3 forward = t.forward * 0.8f;
            Gizmos.DrawLine(t.position + Vector3.up * 0.5f, t.position + Vector3.up * 0.5f + forward);

            // Label
            UnityEditor.Handles.color = color;
            UnityEditor.Handles.Label(t.position + Vector3.up * 1.7f, $"{label}{i}");
        }
    }
#endif
}
