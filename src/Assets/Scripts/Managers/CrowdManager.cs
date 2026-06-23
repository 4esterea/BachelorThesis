using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Serialization;

// Singleton manager that drives ALL crowd NPC logic in a single Update().
// Individual CrowdNPC instances have NO Update - everything is batched here.
//
// Panic pipeline:
//   1. Before the first gunshot NPCs only idle and wander.
//   2. First gunshot triggers permanent global panic for every crowd NPC.
//   3. Shooter position updates only keep flee/cower decisions aimed away from the live threat.
//   4. Panicked NPCs either flee to exits, hide at room SafePoints, or cower when cornered.
public class CrowdManager : MonoBehaviour
{
    public static CrowdManager Instance { get; private set; }
    private const string CrowdModelVariantsResourcePath = "Objects/NPC/FBX";
    private const string RoomTag = "Room";
    private const string SafePointTag = "SafePoint";
    private const float SafePointArrivalDistance = 2f;
#if UNITY_EDITOR
    private const float SafePointGizmoArrowLength = 1.2f;
    private const float SafePointGizmoHeadLength = 0.3f;
#endif

    [Header("Prefab & Presets")]
    [SerializeField] private GameObject crowdNpcPrefab;
    [SerializeField] private CrowdPersonality[] personalityPresets;
    [SerializeField] private int maxCrowdSize = 30;

    [Header("Threat Response")]
    [SerializeField] private float cowerProximityDistance = 3.5f;

    [Header("Flee Strategy")]
    [FormerlySerializedAs("safeRoomRadius")]
    [SerializeField] private float safePointPreferenceRadius = 20f;
    [SerializeField] private float exitDangerRadius = 15f;
    [SerializeField] private float npcEscapeDistance = 8f;
    [Header("Door Checks")]
    [SerializeField] private bool useDoorProximityChecks = true;

    [Header("Processing Batch sizes")]
    [SerializeField] private int wanderBatchSize     = 5;
    [SerializeField] private int navMeshPathfindingIterationsPerFrame = 5000;

    [Header("Cowering Breakdown")]
    [SerializeField, Range(0f, 1f)] private float cowerBreakdownChancePerSec = 0.05f;

    [Header("Debug")]
    [SerializeField] private bool debugLog = false;

#if UNITY_EDITOR
    [Header("Gizmos")]
    [SerializeField] private bool showPanicRadius   = true;
    [SerializeField] private bool showSafePointGizmos = true;
#endif

    // --- Internal state ---
    private List<CrowdNPC> _crowdNpcs;

    // Read-only access for Shooter NPC targeting.
    public List<CrowdNPC> CrowdNpcs => _crowdNpcs;
    private int _wanderProcessIndex   = 0;
    private float   _cowerProximitySqr;
    private float   _exitDangerRadiusSqr;
    private float   _safePointPreferenceRadiusSqr;
    private Vector3 _lastShooterPos;
    private bool    _globalPanicTriggered = false;
    private Transform _shooterTransform; // cached so flee/cower logic can follow the live shooter
    private Vector3 _blockedExitPos;         // exit the shooter entered from - permanently blocked
    private bool    _hasBlockedExit = false;  // true once shooter enters an exit

    // Pre-cached flee destinations (populated once in Awake from tagged scene objects)
    private Vector3[] _exitPositions;          // used for shooter proximity check
    private NavMeshObstacle[] _exitObstacles;  // NavMeshObstacle on each ExitPoint 
    private Vector3[] _escapePositions;        // actual flee targets outside
    private RoomHideData[] _rooms;
    private SafePointData[] _safePoints;

    private int[] _roomAssignedCounts;
    private int[] _roomOccupiedCounts;
    private bool[] _roomDoorsClosed;
    private bool[] _safePointAssigned;

    private struct RoomHideData
    {
        public string name;
        public List<Door> doors;
    }

    private struct SafePointData
    {
        public Transform point;
        public int roomIndex;
    }

    private struct SafePointAssignment
    {
        public int safePointIndex;
        public bool occupied;
    }

    private readonly Dictionary<CrowdNPC, SafePointAssignment> _safePointAssignments = new Dictionary<CrowdNPC, SafePointAssignment>();
    
    private void Awake()
    {
        if (Instance == null)
            Instance = this;
        else
        {
            Destroy(gameObject);
            return;
        }

        _crowdNpcs = new List<CrowdNPC>(maxCrowdSize);
        PrecomputeRadii();
        CacheFleeLocations();
        ResetSafePointTracking();

        if (navMeshPathfindingIterationsPerFrame > 0)
            NavMesh.pathfindingIterationsPerFrame = navMeshPathfindingIterationsPerFrame;
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    private void OnEnable()
    {
        CacheShooterTransformIfNeeded();
        Shooter.OnGunshotFired          += HandleGunshotFired;
        Shooter.OnShooterPositionUpdate += HandleShooterPositionUpdate;
        Shooter.OnNPCShot               += HandleNPCShot;
        Shooter.OnShooterEnteredExit    += HandleShooterEnteredExit;
    }

    private void OnDisable()
    {
        Shooter.OnGunshotFired          -= HandleGunshotFired;
        Shooter.OnShooterPositionUpdate -= HandleShooterPositionUpdate;
        Shooter.OnNPCShot               -= HandleNPCShot;
        Shooter.OnShooterEnteredExit    -= HandleShooterEnteredExit;
    }

    private void PrecomputeRadii()
    {
        _cowerProximitySqr       = cowerProximityDistance * cowerProximityDistance;
        _exitDangerRadiusSqr     = exitDangerRadius * exitDangerRadius;
        _safePointPreferenceRadiusSqr = safePointPreferenceRadius * safePointPreferenceRadius;
    }

    // Cache positions of ExitPoint, Escape, and SafePoint child objects once at startup.
    // Each ExitPoint (door) is paired with its nearest Escape (outside target) by proximity.
    private void CacheFleeLocations()
    {
        GameObject[] exits = GameObject.FindGameObjectsWithTag("ExitPoint");
        _exitPositions = new Vector3[exits.Length];
        _exitObstacles = new NavMeshObstacle[exits.Length];
        for (int i = 0; i < exits.Length; i++)
        {
            _exitPositions[i] = exits[i].transform.position;
            _exitObstacles[i] = exits[i].GetComponent<NavMeshObstacle>();
        }

        GameObject[] escapes = GameObject.FindGameObjectsWithTag("Escape");
        Vector3[] rawEscapePositions = new Vector3[escapes.Length];
        for (int i = 0; i < escapes.Length; i++)
            rawEscapePositions[i] = escapes[i].transform.position;

        _escapePositions = new Vector3[_exitPositions.Length];
        for (int e = 0; e < _exitPositions.Length; e++)
        {
            float bestSqr = float.MaxValue;
            int bestIdx = 0;
            for (int s = 0; s < rawEscapePositions.Length; s++)
            {
                float sqr = (_exitPositions[e] - rawEscapePositions[s]).sqrMagnitude;
                if (sqr < bestSqr)
                {
                    bestSqr = sqr;
                    bestIdx = s;
                }
            }

            _escapePositions[e] = rawEscapePositions.Length > 0
                ? rawEscapePositions[bestIdx]
                : _exitPositions[e];
        }

        GameObject[] roomObjects = GameObject.FindGameObjectsWithTag(RoomTag);
        _rooms = new RoomHideData[roomObjects.Length];

        List<SafePointData> safePoints = new List<SafePointData>();
        HashSet<Door> allDoors = new HashSet<Door>();
        Dictionary<Transform, int> roomRootIndices = new Dictionary<Transform, int>(roomObjects.Length);

        for (int roomIndex = 0; roomIndex < roomObjects.Length; roomIndex++)
        {
            GameObject roomObject = roomObjects[roomIndex];
            Transform roomRoot = roomObject != null ? roomObject.transform : null;
            Door[] roomDoorComponents = roomRoot != null ? roomRoot.GetComponentsInChildren<Door>(true) : System.Array.Empty<Door>();
            List<Door> roomDoors = new List<Door>(roomDoorComponents.Length);

            for (int i = 0; i < roomDoorComponents.Length; i++)
            {
                Door door = roomDoorComponents[i];
                if (door == null) continue;
                roomDoors.Add(door);
                allDoors.Add(door);
            }

            _rooms[roomIndex] = new RoomHideData
            {
                name = roomObject != null ? roomObject.name : $"Room_{roomIndex}",
                doors = roomDoors
            };

            if (roomRoot != null && !roomRootIndices.ContainsKey(roomRoot))
                roomRootIndices.Add(roomRoot, roomIndex);
        }

        GameObject[] safePointObjects = GameObject.FindGameObjectsWithTag(SafePointTag);
        for (int i = 0; i < safePointObjects.Length; i++)
        {
            GameObject safePointObject = safePointObjects[i];
            Transform safePointTransform = safePointObject != null ? safePointObject.transform : null;
            if (safePointTransform == null) continue;

            safePoints.Add(new SafePointData
            {
                point = safePointTransform,
                roomIndex = ResolveSafePointRoomIndex(safePointTransform, roomRootIndices)
            });
        }

        _safePoints = safePoints.ToArray();
        _safePointAssigned = new bool[_safePoints.Length];
        _roomAssignedCounts = new int[_rooms.Length];
        _roomOccupiedCounts = new int[_rooms.Length];
        _roomDoorsClosed = new bool[_rooms.Length];

        if (debugLog)
            DLog.Log($"[CrowdManager] Cached {_exitPositions.Length} exits, {rawEscapePositions.Length} escapes, {_rooms.Length} rooms, {_safePoints.Length} safe points, {allDoors.Count} doors.");
    }

    private static int ResolveSafePointRoomIndex(Transform safePointTransform, Dictionary<Transform, int> roomRootIndices)
    {
        if (safePointTransform == null || roomRootIndices == null || roomRootIndices.Count == 0)
            return -1;

        Transform current = safePointTransform.parent;
        while (current != null)
        {
            if (roomRootIndices.TryGetValue(current, out int roomIndex))
                return roomIndex;

            current = current.parent;
        }

        // Standalone SafePoints still work as hide targets, but never participate in room door-closing.
        return -1;
    }

    private void ResetSafePointTracking()
    {
        _safePointAssignments.Clear();

        if (_safePointAssigned != null)
        {
            for (int i = 0; i < _safePointAssigned.Length; i++)
            {
                _safePointAssigned[i] = false;
            }
        }

        if (_roomAssignedCounts == null) return;

        for (int i = 0; i < _roomAssignedCounts.Length; i++)
        {
            _roomAssignedCounts[i] = 0;
            _roomOccupiedCounts[i] = 0;
            _roomDoorsClosed[i] = false;
        }
    }

    private void AssignSafePoint(CrowdNPC npc, int safePointIndex)
    {
        if (npc == null) return;
        ClearSafePointAssignment(npc);
        if (_safePoints == null || _safePointAssigned == null) return;
        if (safePointIndex < 0 || safePointIndex >= _safePoints.Length) return;
        if (_safePointAssigned[safePointIndex]) return;

        _safePointAssigned[safePointIndex] = true;
        int roomIndex = _safePoints[safePointIndex].roomIndex;
        if (roomIndex >= 0 && roomIndex < _roomAssignedCounts.Length)
            _roomAssignedCounts[roomIndex]++;

        _safePointAssignments[npc] = new SafePointAssignment
        {
            safePointIndex = safePointIndex,
            occupied = false
        };
    }

    private void ClearSafePointAssignment(CrowdNPC npc)
    {
        if (npc == null) return;
        if (!_safePointAssignments.TryGetValue(npc, out SafePointAssignment assignment)) return;

        _safePointAssignments.Remove(npc);
        int safePointIndex = assignment.safePointIndex;
        if (_safePoints == null || safePointIndex < 0 || safePointIndex >= _safePoints.Length) return;

        int roomIndex = _safePoints[safePointIndex].roomIndex;
        if (_safePointAssigned != null)
            _safePointAssigned[safePointIndex] = false;

        if (roomIndex >= 0 && roomIndex < _roomAssignedCounts.Length)
        {
            _roomAssignedCounts[roomIndex] = Mathf.Max(0, _roomAssignedCounts[roomIndex] - 1);
            if (assignment.occupied)
                _roomOccupiedCounts[roomIndex] = Mathf.Max(0, _roomOccupiedCounts[roomIndex] - 1);
        }
    }

    private void MarkSafePointOccupied(CrowdNPC npc, GameObject invoker)
    {
        if (npc == null) return;
        if (!_safePointAssignments.TryGetValue(npc, out SafePointAssignment assignment)) return;
        if (assignment.occupied) return;

        int safePointIndex = assignment.safePointIndex;
        if (_safePoints == null || safePointIndex < 0 || safePointIndex >= _safePoints.Length) return;

        assignment.occupied = true;
        _safePointAssignments[npc] = assignment;

        int roomIndex = _safePoints[safePointIndex].roomIndex;
        if (roomIndex >= 0 && roomIndex < _roomOccupiedCounts.Length)
        {
            _roomOccupiedCounts[roomIndex]++;
            TryCloseRoomDoors(roomIndex, invoker);
        }
    }

    private void TryCloseRoomDoors(int roomIndex, GameObject invoker)
    {
        if (_rooms == null || roomIndex < 0 || roomIndex >= _rooms.Length) return;
        if (_roomDoorsClosed[roomIndex]) return;
        if (_roomAssignedCounts[roomIndex] == 0) return;
        if (_roomOccupiedCounts[roomIndex] < _roomAssignedCounts[roomIndex]) return;

        List<Door> doors = _rooms[roomIndex].doors;
        if (doors == null || doors.Count == 0)
        {
            _roomDoorsClosed[roomIndex] = true;
            return;
        }

        for (int i = 0; i < doors.Count; i++)
        {
            Door door = doors[i];
            if (door == null) continue;
            if (door.IsOpen && !door.IsLocked && !door.IsBarricaded)
                door.Toggle(invoker);
        }

        _roomDoorsClosed[roomIndex] = true;
    }

    private string GetRoomLabel(int roomIndex)
    {
        if (_rooms != null && roomIndex >= 0 && roomIndex < _rooms.Length && !string.IsNullOrEmpty(_rooms[roomIndex].name))
            return _rooms[roomIndex].name;

        return $"Room_{roomIndex}";
    }

    private bool TryGetAssignedSafePoint(CrowdNPC npc, out SafePointAssignment assignment)
    {
        if (npc == null)
        {
            assignment = default;
            return false;
        }

        return _safePointAssignments.TryGetValue(npc, out assignment);
    }

    private bool IsNearAssignedSafePoint(CrowdNPC npc, Vector3 npcPos)
    {
        if (!TryGetAssignedSafePoint(npc, out SafePointAssignment assignment)) return false;

        int safePointIndex = assignment.safePointIndex;
        if (_safePoints == null || safePointIndex < 0 || safePointIndex >= _safePoints.Length) return false;

        Transform safePoint = _safePoints[safePointIndex].point;
        if (safePoint == null) return false;

        return (npcPos - safePoint.position).sqrMagnitude <= SafePointArrivalDistance * SafePointArrivalDistance;
    }

    private void AlignNpcToSafePoint(CrowdNPC npc, int safePointIndex)
    {
        if (npc == null || _safePoints == null || safePointIndex < 0 || safePointIndex >= _safePoints.Length) return;

        Transform safePoint = _safePoints[safePointIndex].point;
        if (safePoint == null) return;

        Vector3 forward = Vector3.ProjectOnPlane(safePoint.forward, Vector3.up);
        if (forward.sqrMagnitude <= 0.0001f) return;

        npc.transform.rotation = Quaternion.LookRotation(forward.normalized, Vector3.up);
    }

    public void SpawnCrowd(Transform[] spawnPoints)
    {
        if (crowdNpcPrefab == null)
        {
            if (debugLog) DLog.LogWarning("[CrowdManager] Missing crowd NPC prefab.");
            return;
        }

        ResetThreatStateForNewRun();

        for (int i = _crowdNpcs.Count - 1; i >= 0; i--)
            if (_crowdNpcs[i] != null) Destroy(_crowdNpcs[i].gameObject);
        _crowdNpcs.Clear();
        ResetSafePointTracking();

        if (spawnPoints == null || spawnPoints.Length == 0) return;

        GameObject[] resolvedModelVariants = ResolveCrowdModelVariants();
        GameObject excludedShooterVariant = Shooter.SelectedModelVariantPrefab;
        bool usingFallbackPersonality = personalityPresets == null || personalityPresets.Length == 0;

        if (debugLog && usingFallbackPersonality)
            DLog.LogWarning("[CrowdManager] No crowd personality presets assigned. Spawning NPCs with fallback defaults.");

        for (int i = 0; i < maxCrowdSize; i++)
        {
            Transform sp = spawnPoints[i % spawnPoints.Length];
            if (sp == null) continue;

            Vector2 rndOffset = Random.insideUnitCircle * 3f;
            Vector3 candidate = sp.position + new Vector3(rndOffset.x, 0f, rndOffset.y);
            Vector3 pos = candidate;
            if (NavMesh.SamplePosition(candidate, out NavMeshHit hit, 5f, NavMesh.AllAreas))
                pos = hit.position;

            GameObject go  = Instantiate(crowdNpcPrefab, pos, sp.rotation);
            go.name        = $"CrowdNPC_{i}";
            CrowdNPC npc   = go.GetComponent<CrowdNPC>();
            if (npc == null) { Destroy(go); continue; }

            npc.ApplyRandomModelVariant(resolvedModelVariants, excludedShooterVariant);
            npc.Init(GetRandomPersonality());
            _crowdNpcs.Add(npc);
        }

        if (debugLog) DLog.Log($"[CrowdManager] Spawned {_crowdNpcs.Count} crowd NPCs.");
    }

    // No-arg overload for backward compatibility.
    public void SpawnCrowd()
    {
        if (debugLog) DLog.LogWarning("[CrowdManager] SpawnCrowd() called without points.");
    }

    private CrowdPersonality GetRandomPersonality()
    {
        if (personalityPresets == null || personalityPresets.Length == 0)
            return null;

        for (int i = 0; i < personalityPresets.Length; i++)
        {
            CrowdPersonality personality = personalityPresets[Random.Range(0, personalityPresets.Length)];
            if (personality != null)
                return personality;
        }

        return null;
    }

    private void ResetThreatStateForNewRun()
    {
        _globalPanicTriggered = false;
        _lastShooterPos = Vector3.zero;
        _blockedExitPos = Vector3.zero;
        _hasBlockedExit = false;

        if (_exitObstacles == null) return;

        for (int i = 0; i < _exitObstacles.Length; i++)
        {
            NavMeshObstacle obstacle = _exitObstacles[i];
            if (obstacle != null && obstacle.enabled)
            {
                obstacle.enabled = false;
            }
        }
    }

    // --- Update Pipeline ---

    private void Update()
    {
        int count = _crowdNpcs.Count;
        if (count == 0) return;

        float dt = Time.deltaTime;

        ProcessWanderBatch(dt);          // Phase 1: staggered wander
        ProcessPanicAndFlee(dt);         // Phase 2: all NPCs - timers, flee, cowering
        SyncAnimations();                // Phase 3: animation sync
        ProcessDoorChecks();             // Phase 4: door checks
    }

    // --- Phase 1: Wander ---

    private void ProcessWanderBatch(float dt)
    {
        int count = _crowdNpcs.Count;
        int processed = 0;

        while (processed < wanderBatchSize && processed < count)
        {
            int idx = _wanderProcessIndex % count;
            _wanderProcessIndex++;
            processed++;

            CrowdNPC npc = _crowdNpcs[idx];
            if (npc == null) continue;
            if (npc.State == CrowdNPC.CrowdState.Panicking ||
                npc.State == CrowdNPC.CrowdState.Fleeing   ||
                npc.State == CrowdNPC.CrowdState.Cowering  ||
                npc.State == CrowdNPC.CrowdState.Crouching) continue;

            switch (npc.State)
            {
                case CrowdNPC.CrowdState.Idle:
                    npc.WanderIdleTimer -= dt * wanderBatchSize;
                    if (npc.WanderIdleTimer <= 0f)
                    {
                        npc.SetDestination(GetRandomWanderTarget(npc.SpawnPosition, npc.WanderRadius));
                        npc.SetState(CrowdNPC.CrowdState.Wandering);
                    }
                    break;

                case CrowdNPC.CrowdState.Wandering:
                    if (npc.HasReachedDestination())
                    {
                        npc.SetState(CrowdNPC.CrowdState.Idle);
                        npc.WanderIdleTimer = npc.WanderIdleTime + Random.Range(-0.5f, 0.5f);
                    }
                    break;
            }
        }
    }

    // --- Phase 2: Panic timers, flee, cowering ---

    private void ProcessPanicAndFlee(float dt)
    {
        int count = _crowdNpcs.Count;

        // Iterate backwards so removal in HandleFleeingNPC doesn't corrupt indices
        for (int i = count - 1; i >= 0; i--)
        {
            CrowdNPC npc = _crowdNpcs[i];
            if (npc == null) continue;

            Vector3 npcPos = npc.transform.position;

            switch (npc.State)
            {
                case CrowdNPC.CrowdState.Panicking:
                    HandlePanickingNPC(npc, npcPos);
                    break;

                case CrowdNPC.CrowdState.Fleeing:
                    HandleFleeingNPC(npc, npcPos);
                    break;

                case CrowdNPC.CrowdState.Cowering:
                case CrowdNPC.CrowdState.Crouching:
                    HandleCoweringNPC(npc, npcPos, dt);
                    break;
            }
        }
    }

    // --- Flee logic ---
    //
    // Simple split by distance to shooter:
    //   - Within safePointPreferenceRadius -> HIDE: find nearest free safe point, fallback to exit, then cower
    //   - Outside safePointPreferenceRadius -> RUN: find nearest safe exit, fallback to safe point, then cower
    //
    // Safe points use exact authored positions; exits keep the existing
    // distance-based fallback logic away from the shooter.

    private void HandlePanickingNPC(CrowdNPC npc, Vector3 npcPos)
    {
        ClearSafePointAssignment(npc);
        if (!_globalPanicTriggered) return;

        if (IsNearEscapePoint(npcPos))
        {
            _crowdNpcs.Remove(npc);
            Destroy(npc.gameObject);
            if (debugLog) DLog.Log($"[CrowdManager] NPC {npc.name} already outside - removed.");
            return;
        }

        Vector3 shooterPos = _shooterTransform != null
            ? _shooterTransform.position
            : _lastShooterPos;

        float distToShooterSqr = (npcPos - shooterPos).sqrMagnitude;
        if (distToShooterSqr < _cowerProximitySqr && Random.value < npc.CowerChance)
        {
            npc.SetCowering(0f);
            return;
        }

        Vector3 fleeTarget = Vector3.zero;
        bool found = false;
        bool isSafePointTarget = false;
        int safePointIndex = -1;

        if (distToShooterSqr <= _safePointPreferenceRadiusSqr)
        {
            found = TryPickSafePoint(npcPos, out fleeTarget, out safePointIndex);
            if (found)
            {
                AssignSafePoint(npc, safePointIndex);
                isSafePointTarget = true;
            }
            else
            {
                found = TryPickSafeExit(npcPos, shooterPos, out fleeTarget);
            }
        }
        else
        {
            found = TryPickSafeExit(npcPos, shooterPos, out fleeTarget);
            if (!found)
            {
                found = TryPickSafePoint(npcPos, out fleeTarget, out safePointIndex);
                if (found)
                {
                    AssignSafePoint(npc, safePointIndex);
                    isSafePointTarget = true;
                }
            }
        }

        if (!found)
        {
            npc.SetCowering(0f);
            if (debugLog) DLog.Log($"[CrowdManager] NPC {npc.name} no safe destination - cowering.");
            return;
        }

        if (isSafePointTarget)
        {
            if (NavMesh.SamplePosition(fleeTarget, out NavMeshHit safePointHit, 1f, NavMesh.AllAreas))
                fleeTarget = safePointHit.position;
        }
        else
        {
            Vector2 jitter = Random.insideUnitCircle * 1.5f;
            fleeTarget += new Vector3(jitter.x, 0f, jitter.y);
            if (NavMesh.SamplePosition(fleeTarget, out NavMeshHit snapHit, 3f, NavMesh.AllAreas))
                fleeTarget = snapHit.position;
        }

        npc.SetDestination(fleeTarget);
        npc.SetState(CrowdNPC.CrowdState.Fleeing);
    }

    // Find the nearest safe exit that is not blocked and not near the shooter.
    // Returns the paired Escape destination (outside).
    private bool TryPickSafeExit(Vector3 npcPos, Vector3 shooterPos, out Vector3 escapeTarget)
    {
        escapeTarget = Vector3.zero;
        float bestDistSqr = float.MaxValue;
        bool found = false;

        for (int i = 0; i < _exitPositions.Length; i++)
        {
            Vector3 exitPos = _exitPositions[i];

            // Block the exit the shooter entered from
            if (_hasBlockedExit && (exitPos - _blockedExitPos).sqrMagnitude < 25f)
                continue;

            // Skip exits near the shooter's current position
            if ((exitPos - shooterPos).sqrMagnitude < _exitDangerRadiusSqr)
                continue;

            float npcToExitSqr = (exitPos - npcPos).sqrMagnitude;
            if (npcToExitSqr >= bestDistSqr)
                continue;

            bestDistSqr = npcToExitSqr;
            escapeTarget = _escapePositions[i];
            found = true;
        }

        return found;
    }

    private bool TryPickSafePoint(Vector3 npcPos, out Vector3 safePointPos, out int safePointIndex)
    {
        safePointPos = Vector3.zero;
        safePointIndex = -1;
        float bestDistSqr = float.MaxValue;
        if (_safePoints == null || _safePointAssigned == null) return false;

        for (int i = 0; i < _safePoints.Length; i++)
        {
            Transform point = _safePoints[i].point;
            if (point == null) continue;
            if (_safePointAssigned[i]) continue;

            int roomIndex = _safePoints[i].roomIndex;
            if (roomIndex >= 0 && roomIndex < _roomDoorsClosed.Length && _roomDoorsClosed[roomIndex])
                continue;

            float distSqr = (point.position - npcPos).sqrMagnitude;
            if (distSqr >= bestDistSqr) continue;

            bestDistSqr = distSqr;
            safePointPos = point.position;
            safePointIndex = i;
        }

        return safePointIndex >= 0;
    }


    private bool IsNearEscapePoint(Vector3 npcPos)
    {
        float escapeDistance = Mathf.Max(0f, npcEscapeDistance);
        float escapeThreshSqr = escapeDistance * escapeDistance;
        for (int i = 0; i < _escapePositions.Length; i++)
        {
            if ((npcPos - _escapePositions[i]).sqrMagnitude <= escapeThreshSqr)
                return true;
        }
        return false;
    }

    private void HandleFleeingNPC(CrowdNPC npc, Vector3 npcPos)
    {
        // Already outside - remove immediately, don't let calm-down re-route back in
        if (IsNearEscapePoint(npcPos))
        {
            ClearSafePointAssignment(npc);
            _crowdNpcs.Remove(npc);
            Destroy(npc.gameObject);
            if (debugLog) DLog.Log($"[CrowdManager] NPC {npc.name} escaped (proximity). Remaining: {_crowdNpcs.Count}.");
            return;
        }

        // NPC reached its flee destination
        if (npc.HasReachedDestination() || IsNearAssignedSafePoint(npc, npcPos))
        {
            if (TryGetAssignedSafePoint(npc, out SafePointAssignment assignment))
            {
                npc.SetCrouching(0f);
                AlignNpcToSafePoint(npc, assignment.safePointIndex);
                MarkSafePointOccupied(npc, npc.gameObject);

                if (debugLog)
                {
                    int roomIndex = assignment.safePointIndex >= 0 && assignment.safePointIndex < _safePoints.Length
                        ? _safePoints[assignment.safePointIndex].roomIndex
                        : -1;
                    DLog.Log($"[CrowdManager] NPC {npc.name} hiding at SafePoint in {GetRoomLabel(roomIndex)}.");
                }

                return;
            }

            // Otherwise re-enter Panicking to recalculate flee direction
            npc.SetState(CrowdNPC.CrowdState.Panicking);
        }
    }

    private void HandleCoweringNPC(CrowdNPC npc, Vector3 npcPos, float dt)
    {
        if (_globalPanicTriggered &&
            npc.State == CrowdNPC.CrowdState.Crouching &&
            TryGetAssignedSafePoint(npc, out SafePointAssignment assignment) &&
            assignment.occupied)
        {
            return;
        }

        // Random breakdown: cowering NPC panics and starts fleeing
        if (Random.value < cowerBreakdownChancePerSec * dt)
        {
            npc.StopCowering();
            return;
        }

        // If the shooter has moved away, stop cowering and flee
        if (!_globalPanicTriggered ||
            (npcPos - _lastShooterPos).sqrMagnitude > _cowerProximitySqr * 4f)
        {
            npc.StopCowering();
            return;
        }
    }

    // --- Event handlers ---

    // Fired periodically while shooter has player in sight. Gunshots cause GLOBAL panic.
    // After the first shot, every NPC in the building panics regardless of distance.
    private void HandleGunshotFired(Vector3 shooterPosition)
    {
        _lastShooterPos     = shooterPosition;
        _globalPanicTriggered = true;

        // Enable NavMeshObstacles on exits near the shooter to physically block pathfinding
        BlockExitsNearShooter(shooterPosition);

        int count = _crowdNpcs.Count;
        for (int i = 0; i < count; i++)
        {
            CrowdNPC npc = _crowdNpcs[i];
            if (npc == null) continue;
            if (npc.State == CrowdNPC.CrowdState.Panicking ||
                npc.State == CrowdNPC.CrowdState.Fleeing   ||
                npc.State == CrowdNPC.CrowdState.Cowering  ||
                npc.State == CrowdNPC.CrowdState.Crouching) continue;

            // Global panic - no distance check. A gunshot echoes through the entire building.
            npc.LastKnownShooterPos = shooterPosition;
            npc.SetPanic(0f);
        }

        if (debugLog) DLog.Log($"[CrowdManager] Gunshot at {shooterPosition} - global panic.");
    }

    // Fired every 0.5 s by Shooter to keep the threat position current.
    private void HandleShooterPositionUpdate(Vector3 shooterPosition)
    {
        _lastShooterPos = shooterPosition;
    }

    // Fired by Shooter when it kills a CrowdNPC.
    private void HandleNPCShot(CrowdNPC npc)
    {
        if (npc == null)
        {
            if (debugLog) DLog.Log("[CrowdManager] NPC shot ignored: npc is null.");
            return;
        }
        if (npc.IsDying)
        {
            if (debugLog) DLog.Log($"[CrowdManager] NPC shot ignored: {npc.name} already dying.");
            return;
        }
        ClearSafePointAssignment(npc);
        _crowdNpcs.Remove(npc);
        npc.Die();

        if (debugLog) DLog.Log($"[CrowdManager] NPC {npc.name} killed by shooter. Remaining: {_crowdNpcs.Count}.");
    }

    // Fired once when the shooter reaches its approach exit. Permanently blocks that exit for NPC flee routing.
    private void HandleShooterEnteredExit(Vector3 exitPosition)
    {
        _blockedExitPos = exitPosition;
        _hasBlockedExit = true;
        if (debugLog) DLog.Log($"[CrowdManager] Blocked exit at {exitPosition} - NPCs will not flee through it.");
    }

    // Enable the pre-placed (disabled) NavMeshObstacle on every ExitPoint
    // within exitDangerRadius of the shooter. This physically carves the
    // NavMesh so NPCs can't pathfind through dangerous exits.
    private void BlockExitsNearShooter(Vector3 shooterPos)
    {
        for (int i = 0; i < _exitPositions.Length; i++)
        {
            if (_exitObstacles[i] == null) continue;
            if (_exitObstacles[i].enabled) continue; // already blocked

            if ((_exitPositions[i] - shooterPos).sqrMagnitude < _exitDangerRadiusSqr)
            {
                _exitObstacles[i].enabled = true;
                if (debugLog) DLog.Log($"[CrowdManager] Enabled NavMeshObstacle on exit {i} near shooter.");
            }
        }
    }

    private void SyncAnimations()
    {
        int count = _crowdNpcs.Count;
        for (int i = 0; i < count; i++)
        {
            CrowdNPC npc = _crowdNpcs[i];
            if (npc == null) continue;
            npc.SyncAnimation();
        }
    }

    // Per-frame predictive door scan for every moving NPC.
    private void ProcessDoorChecks()
    {
        if (!useDoorProximityChecks) return;
        int count = _crowdNpcs.Count;
        for (int i = 0; i < count; i++)
        {
            CrowdNPC npc = _crowdNpcs[i];
            if (npc == null) continue;
            if (npc.State == CrowdNPC.CrowdState.Idle ||
                npc.State == CrowdNPC.CrowdState.Cowering ||
                npc.State == CrowdNPC.CrowdState.Crouching) continue;

            if (npc.ScanDoorAhead(out _))
                RerouteBlockedNpc(npc);
        }
    }

    private void CacheShooterTransformIfNeeded()
    {
        if (_shooterTransform != null)
        {
            return;
        }

        Shooter shooter = Shooter.CachedInstance;
        if (shooter != null)
        {
            _shooterTransform = shooter.transform;
        }
    }

    private GameObject[] ResolveCrowdModelVariants()
    {
        GameObject[] variants = Resources.LoadAll<GameObject>(CrowdModelVariantsResourcePath);
        if (variants == null || variants.Length == 0)
        {
            if (debugLog)
                DLog.LogWarning($"[CrowdManager] No crowd model variants found in Resources/{CrowdModelVariantsResourcePath}.");
        }

        return variants;
    }

    // Called when a crowd NPC walks up to a door that cannot be opened. 
    private void RerouteBlockedNpc(CrowdNPC npc)
    {
        NavMeshAgent agent = npc.GetComponent<NavMeshAgent>();
        if (agent != null && agent.isOnNavMesh)
        {
            agent.ResetPath();
            agent.velocity = Vector3.zero;
        }

        switch (npc.State)
        {
            case CrowdNPC.CrowdState.Idle:
            case CrowdNPC.CrowdState.Wandering:
                npc.SetDestination(GetRandomWanderTarget(npc.SpawnPosition, npc.WanderRadius));
                npc.SetState(CrowdNPC.CrowdState.Wandering);
                break;

            case CrowdNPC.CrowdState.Fleeing:
            case CrowdNPC.CrowdState.Panicking:
                // Drop the current safe-point reservation and bounce back to
                // Panicking; the next ProcessPanicAndFlee tick will re-evaluate
                // safe points / exits from the NPC's current position.
                ClearSafePointAssignment(npc);
                npc.SetState(CrowdNPC.CrowdState.Panicking);
                break;
        }
    }
    
    private static Vector3 GetRandomWanderTarget(Vector3 center, float radius)
    {
        Vector2 rnd       = Random.insideUnitCircle * radius;
        Vector3 candidate = center + new Vector3(rnd.x, 0f, rnd.y);

        if (NavMesh.SamplePosition(candidate, out NavMeshHit hit, radius, NavMesh.AllAreas))
            return hit.position;

        return center;
    }

#if UNITY_EDITOR
    private void OnDrawGizmos()
    {
        if (showSafePointGizmos)
            DrawSafePointGizmos();

        if (_globalPanicTriggered && showPanicRadius)
        {
            Gizmos.color = new Color(1f, 0f, 0f, 0.2f);
            Gizmos.DrawWireSphere(_lastShooterPos, cowerProximityDistance);
        }
    }

    private void DrawSafePointGizmos()
    {
        GameObject[] safePointObjects;
        try
        {
            safePointObjects = GameObject.FindGameObjectsWithTag(SafePointTag);
        }
        catch (UnityException)
        {
            return;
        }

        for (int i = 0; i < safePointObjects.Length; i++)
        {
            GameObject safePointObject = safePointObjects[i];
            if (safePointObject == null) continue;

            Transform point = safePointObject.transform;
            Vector3 start = point.position;
            Vector3 forward = Vector3.ProjectOnPlane(point.forward, Vector3.up);
            if (forward.sqrMagnitude <= 0.0001f)
                forward = Vector3.forward;
            else
                forward.Normalize();

            Vector3 end = start + forward * SafePointGizmoArrowLength;
            Vector3 left = Quaternion.AngleAxis(-160f, Vector3.up) * forward * SafePointGizmoHeadLength;
            Vector3 right = Quaternion.AngleAxis(160f, Vector3.up) * forward * SafePointGizmoHeadLength;

            Gizmos.color = Color.cyan;
            Gizmos.DrawSphere(start, 0.12f);
            Gizmos.DrawLine(start, end);
            Gizmos.DrawLine(end, end + left);
            Gizmos.DrawLine(end, end + right);
        }
    }
#endif
}

