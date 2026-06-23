using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

[RequireComponent(typeof(Collider))]
public class DoorDetector : MonoBehaviour
{
    private enum BarricadePlacementMode
    {
        ExactAttachSnap = 0,
        AttachPointWithAnchorOffset = 1,
        ClosestPointOnly = 2
    }

    public static event System.Action<GameObject, Door> OnFurnitureMovedToAnchorEvent;
    public static event System.Action<GameObject, Door> OnFurniturePositionedEvent;

    [Header("Detection")]
    [SerializeField] private float detectionRadius = 1.5f;

    [SerializeField] private LayerMask doorLayerMask;

    [SerializeField] private string doorTag = "Door";

    [SerializeField] private bool autoBarricadeForCloset = true;

    [SerializeField] private float positionedThreshold = 0.5f;

    [Header("Barricade Pose")]
    [SerializeField] private BarricadePlacementMode placementMode = BarricadePlacementMode.ExactAttachSnap;
    [SerializeField] private Transform barricadeAttachPoint;
    [SerializeField] private Vector3 barricadeAnchorOffset = Vector3.zero;
    [SerializeField] private Vector3 barricadeRotationOffset = Vector3.zero;
    [SerializeField] private bool alignRotationToAnchor = true;
    [SerializeField] private bool keepKinematicWhileBarricaded = true;

    [Header("Movement")]
    [SerializeField] private float barricadeMoveDuration = 0.45f;
    [SerializeField] private float unbarricadeMoveDuration = 0.3f;
    [SerializeField] private float moveArcHeight = 0.08f;
    [SerializeField] private AnimationCurve moveEase = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);
    [SerializeField] private AnimationCurve rotEase = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);

    private readonly HashSet<Door> _nearbyDoors = new HashSet<Door>();
    private readonly List<Collider> _solidColliders = new List<Collider>();

    private SphereCollider _sphereTrigger;
    private Rigidbody _rigidbody;
    private NavMeshObstacle _navMeshObstacle;
    private Collider[] _cachedChildColliders = System.Array.Empty<Collider>();
    private Door _currentBarricadedDoor;
    private Coroutine _moveCoroutine;
    private bool _isPositionedForNearestDoor;
    private bool _isCloset;
    private bool _rbWasKinematicBeforeBarricade;
    private bool _navMeshObstacleWasEnabledBeforeBarricade;
    private float _positionedThresholdSqr;
    private Vector3 _originalPosition;
    private Quaternion _originalRotation;
    private bool _solidCollidersDirty = true;

    private void OnValidate()
    {
        SyncTriggerReference();
        EnsureDefaultSettings();
        CacheNavMeshObstacle();
        CacheSolidColliderSources();
        RefreshSolidColliders();

        if (_sphereTrigger != null)
        {
            _sphereTrigger.radius = detectionRadius;
        }

        if (Application.isPlaying)
        {
            RefreshBarricadePoseImmediate();
        }
    }

    private void Start()
    {
        SyncTriggerReference();
        EnsureDefaultSettings();
        ConfigureDetectionCollider();
        _rigidbody = GetComponent<Rigidbody>();
        CacheNavMeshObstacle();
        CacheSolidColliderSources();
        RefreshSolidColliders();

        if (doorLayerMask == 0)
        {
            int layer = LayerMask.NameToLayer("Door");
            if (layer >= 0)
            {
                doorLayerMask = 1 << layer;
            }
        }

        _originalPosition = transform.position;
        _originalRotation = transform.rotation;
        _positionedThresholdSqr = positionedThreshold * positionedThreshold;
        _isCloset = gameObject.CompareTag("Closet");
        AutoAssignAttachPointIfNeeded();
    }

    private void OnTransformChildrenChanged()
    {
        CacheSolidColliderSources();

        if (!Application.isPlaying)
        {
            RefreshSolidColliders();
        }
    }

    private void Update()
    {
        if (!TryGetNearestDoor(out Door nearestDoor))
        {
            _isPositionedForNearestDoor = false;
            return;
        }

        Transform anchor = GetDoorAnchor(nearestDoor);
        Vector3 desiredAnchorPosition = GetDesiredAnchorPosition(anchor);
        Vector3 referencePoint = GetCurrentReferenceWorldPoint(desiredAnchorPosition);

        _isPositionedForNearestDoor =
            (referencePoint - desiredAnchorPosition).sqrMagnitude <= _positionedThresholdSqr;
    }

    private void OnTriggerEnter(Collider other)
    {
        Door door = other.GetComponentInParent<Door>();
        if (door != null)
        {
            if (_nearbyDoors.Add(door))
            {
                DLog.Log($"DoorDetector: {gameObject.name} ENTERED door area of {other.gameObject.name} (door={door.name})");
                OnFurniturePositionedEvent?.Invoke(gameObject, door);

                if (_isCloset && autoBarricadeForCloset)
                {
                    TryAutoBarricadeCloset(door);
                }
            }

            return;
        }

        if (!string.IsNullOrEmpty(doorTag) && other.CompareTag(doorTag))
        {
            return;
        }

        if (((1 << other.gameObject.layer) & doorLayerMask) != 0)
        {
            return;
        }
    }

    private void OnTriggerExit(Collider other)
    {
        Door door = other.GetComponentInParent<Door>();
        if (door != null)
        {
            if (_nearbyDoors.Remove(door))
            {
                DLog.Log($"DoorDetector: {gameObject.name} EXITED door area of {other.gameObject.name} (door={door.name})");
                if (_isCloset && autoBarricadeForCloset && _currentBarricadedDoor == door)
                {
                    TryAutoUnbarricadeCloset(door);
                }
            }

            return;
        }
    }

    private void OnDrawGizmosSelected()
    {
        SyncTriggerReference();

        Gizmos.color = Color.cyan;
        Gizmos.DrawWireSphere(transform.position, detectionRadius);

        if (!TryFindNearestDoorInEditor(out Door nearestDoor))
        {
            return;
        }

        Transform anchor = GetDoorAnchor(nearestDoor);
        Vector3 desiredAnchorPosition = GetDesiredAnchorPosition(anchor);

        Gizmos.color = Color.cyan;
        Gizmos.DrawSphere(desiredAnchorPosition, 0.06f);

        Vector3 referencePoint = GetCurrentReferenceWorldPoint(desiredAnchorPosition);
        Gizmos.color = Color.yellow;
        Gizmos.DrawSphere(referencePoint, 0.05f);
        Gizmos.DrawLine(referencePoint, desiredAnchorPosition);

        if (barricadeAttachPoint != null)
        {
            Gizmos.color = Color.green;
            Gizmos.DrawSphere(barricadeAttachPoint.position, 0.045f);
        }
    }

    private void OnDisable()
    {
        StopMoveCoroutine();
    }

    private void OnDestroy()
    {
        StopMoveCoroutine();
    }

    public bool TryBarricadeNearestDoor(out Door barricadedDoor)
    {
        barricadedDoor = null;

        if (_moveCoroutine != null)
        {
            return false;
        }

        if (!TryGetNearestDoor(out Door nearestDoor))
        {
            return false;
        }

        if (nearestDoor.IsBarricaded)
        {
            return TryUnbarricadeDoor(nearestDoor, out barricadedDoor);
        }

        if (nearestDoor.IsOpen)
        {
            return false;
        }

        if (!nearestDoor.Barricade(gameObject))
        {
            return false;
        }

        barricadedDoor = nearestDoor;
        _currentBarricadedDoor = nearestDoor;
        DisableNavMeshObstacleForBarricade();

        Rigidbody rb = _rigidbody;
        if (rb != null)
        {
            _rbWasKinematicBeforeBarricade = rb.isKinematic;
            rb.isKinematic = true;
        }

        _originalPosition = transform.position;
        _originalRotation = transform.rotation;

        Pose targetPose = ComputeBarricadePose(nearestDoor);
        _moveCoroutine = StartCoroutine(AnimateToPose(
            targetPose.position,
            targetPose.rotation,
            barricadeMoveDuration,
            moveArcHeight,
            () =>
            {
                if (rb != null && !keepKinematicWhileBarricaded)
                {
                    rb.isKinematic = _rbWasKinematicBeforeBarricade;
                }

                OnFurnitureMovedToAnchorEvent?.Invoke(gameObject, nearestDoor);
            }));

        DLog.Log($"DoorDetector: {gameObject.name} barricaded door {nearestDoor.name}");
        return true;
    }

    public bool IsNearestDoorInteractable(out Door nearestDoor)
    {
        nearestDoor = null;

        if (_moveCoroutine != null)
        {
            return false;
        }

        if (!TryGetNearestDoor(out Door candidate))
        {
            return false;
        }

        nearestDoor = candidate;

        if (candidate.IsBarricaded)
        {
            return candidate.Barricader == gameObject;
        }

        return !candidate.IsOpen;
    }

    private bool TryUnbarricadeDoor(Door door, out Door barricadedDoor)
    {
        barricadedDoor = null;

        if (door.Barricader != gameObject)
        {
            DLog.Log($"DoorDetector: {gameObject.name} cannot unbarricade door {door.name} (barricaded by {door.Barricader?.name})");
            return false;
        }

        if (!door.Unbarricade(gameObject))
        {
            return false;
        }

        barricadedDoor = door;
        _currentBarricadedDoor = null;
        RestoreNavMeshObstacleAfterBarricade();

        Rigidbody rb = _rigidbody;
        if (rb != null)
        {
            rb.isKinematic = true;
        }

        _moveCoroutine = StartCoroutine(AnimateToPose(
            _originalPosition,
            _originalRotation,
            unbarricadeMoveDuration,
            moveArcHeight * 0.5f,
            () =>
            {
                if (rb != null)
                {
                    rb.isKinematic = _rbWasKinematicBeforeBarricade;
                }
            }));

        DLog.Log($"DoorDetector: {gameObject.name} unbarricaded door {door.name}");
        return true;
    }

    private void TryAutoBarricadeCloset(Door door)
    {
        if (door.IsOpen || door.IsBarricaded)
        {
            return;
        }

        if (door.Barricade(gameObject))
        {
            _currentBarricadedDoor = door;
            DisableNavMeshObstacleForBarricade();
        }
    }

    private void TryAutoUnbarricadeCloset(Door door)
    {
        if (door.Barricader != gameObject)
        {
            return;
        }

        if (door.Unbarricade(gameObject))
        {
            _currentBarricadedDoor = null;
            RestoreNavMeshObstacleAfterBarricade();
        }
    }

    private IEnumerator AnimateToPose(
        Vector3 targetPosition,
        Quaternion targetRotation,
        float duration,
        float arcHeight,
        System.Action onComplete)
    {
        Vector3 startPosition = transform.position;
        Quaternion startRotation = transform.rotation;

        float safeDuration = Mathf.Max(0.01f, duration);
        float elapsed = 0f;

        while (elapsed < safeDuration)
        {
            elapsed += Time.deltaTime;
            float normalizedTime = Mathf.Clamp01(elapsed / safeDuration);
            float moveT = EvaluateCurve01(moveEase, normalizedTime);
            float rotT = EvaluateCurve01(rotEase, normalizedTime);

            Vector3 position = Vector3.LerpUnclamped(startPosition, targetPosition, moveT);
            if (arcHeight > 0f)
            {
                position += Vector3.up * (Mathf.Sin(normalizedTime * Mathf.PI) * arcHeight);
            }

            Quaternion rotation = Quaternion.Slerp(startRotation, targetRotation, rotT);
            transform.SetPositionAndRotation(position, rotation);
            yield return null;
        }

        transform.SetPositionAndRotation(targetPosition, targetRotation);
        _moveCoroutine = null;
        onComplete?.Invoke();
    }

    private Pose ComputeBarricadePose(Door door)
    {
        Transform anchor = GetDoorAnchor(door);
        Vector3 desiredAnchorPosition = GetDesiredAnchorPosition(anchor);

        if (barricadeAttachPoint != null && placementMode != BarricadePlacementMode.ClosestPointOnly)
        {
            Vector3 localAttachPosition = transform.InverseTransformPoint(barricadeAttachPoint.position);
            Quaternion targetRotation = GetTargetRotationForAttachPoint(anchor);
            Vector3 targetPosition = desiredAnchorPosition - GetScaledWorldOffset(localAttachPosition, targetRotation);
            return new Pose(targetPosition, targetRotation);
        }

        Vector3 localContactPoint = GetClosestColliderLocalPoint(desiredAnchorPosition);
        Quaternion targetRootRotation = transform.rotation;
        Vector3 rootTargetPosition = desiredAnchorPosition - GetScaledWorldOffset(localContactPoint, targetRootRotation);
        return new Pose(rootTargetPosition, targetRootRotation);
    }

    private Quaternion GetDesiredRootRotation(Transform anchor, Quaternion fallbackRotation)
    {
        if (!alignRotationToAnchor)
        {
            return fallbackRotation;
        }

        return anchor.rotation * Quaternion.Euler(barricadeRotationOffset);
    }

    private Quaternion GetTargetRotationForAttachPoint(Transform anchor)
    {
        Quaternion desiredRootRotation = GetDesiredRootRotation(anchor, transform.rotation);
        if (placementMode == BarricadePlacementMode.AttachPointWithAnchorOffset)
        {
            return desiredRootRotation;
        }

        Quaternion localAttachRotation = Quaternion.Inverse(transform.rotation) * barricadeAttachPoint.rotation;
        return desiredRootRotation * Quaternion.Inverse(localAttachRotation);
    }

    private Vector3 GetCurrentReferenceWorldPoint(Vector3 desiredAnchorPosition)
    {
        if (barricadeAttachPoint != null)
        {
            return barricadeAttachPoint.position;
        }

        Vector3 localPoint = GetClosestColliderLocalPoint(desiredAnchorPosition);
        return transform.TransformPoint(localPoint);
    }

    private Vector3 GetClosestColliderLocalPoint(Vector3 targetWorldPosition)
    {
        RefreshSolidColliders();

        if (_solidColliders.Count == 0)
        {
            return Vector3.zero;
        }

        Vector3 bestPoint = transform.position;
        float bestDistanceSqr = float.MaxValue;

        for (int i = 0; i < _solidColliders.Count; i++)
        {
            Collider collider = _solidColliders[i];
            if (collider == null)
            {
                continue;
            }

            Vector3 point = collider.ClosestPoint(targetWorldPosition);
            float distanceSqr = (point - targetWorldPosition).sqrMagnitude;
            if (distanceSqr < bestDistanceSqr)
            {
                bestDistanceSqr = distanceSqr;
                bestPoint = point;
            }
        }

        return transform.InverseTransformPoint(bestPoint);
    }

    private Vector3 GetScaledWorldOffset(Vector3 localPoint, Quaternion rootRotation)
    {
        Vector3 scale = transform.lossyScale;
        return Matrix4x4.TRS(Vector3.zero, rootRotation, scale).MultiplyPoint3x4(localPoint);
    }

    private void RefreshSolidColliders()
    {
        if (_cachedChildColliders == null || _cachedChildColliders.Length == 0)
        {
            CacheSolidColliderSources();
        }

        if (!_solidCollidersDirty)
        {
            return;
        }

        _solidColliders.Clear();

        for (int i = 0; i < _cachedChildColliders.Length; i++)
        {
            Collider collider = _cachedChildColliders[i];
            if (collider == null || !collider.enabled)
            {
                continue;
            }

            if (collider == _sphereTrigger || collider.isTrigger)
            {
                continue;
            }

            _solidColliders.Add(collider);
        }

        _solidCollidersDirty = false;
    }

    private void CacheSolidColliderSources()
    {
        _cachedChildColliders = GetComponentsInChildren<Collider>(true);
        _solidCollidersDirty = true;
    }

    private bool TryGetNearestDoor(out Door nearestDoor)
    {
        nearestDoor = null;
        float bestDistanceSqr = float.MaxValue;

        foreach (Door door in _nearbyDoors)
        {
            if (door == null)
            {
                continue;
            }

            if (!string.IsNullOrEmpty(doorTag) && !door.CompareTag(doorTag))
            {
                continue;
            }

            float distanceSqr = (door.transform.position - transform.position).sqrMagnitude;
            if (distanceSqr < bestDistanceSqr)
            {
                bestDistanceSqr = distanceSqr;
                nearestDoor = door;
            }
        }

        return nearestDoor != null;
    }

    private bool TryFindNearestDoorInEditor(out Door nearestDoor)
    {
        nearestDoor = null;
        Collider[] overlaps = Physics.OverlapSphere(transform.position, detectionRadius);
        float bestDistanceSqr = float.MaxValue;

        for (int i = 0; i < overlaps.Length; i++)
        {
            Collider overlap = overlaps[i];
            if (overlap == null)
            {
                continue;
            }

            Door door = overlap.GetComponentInParent<Door>();
            if (door == null)
            {
                continue;
            }

            float distanceSqr = (door.transform.position - transform.position).sqrMagnitude;
            if (distanceSqr < bestDistanceSqr)
            {
                bestDistanceSqr = distanceSqr;
                nearestDoor = door;
            }
        }

        return nearestDoor != null;
    }

    private Transform GetDoorAnchor(Door door)
    {
        return door.BarricadeAnchor != null ? door.BarricadeAnchor : door.transform;
    }

    private Vector3 GetDesiredAnchorPosition(Transform anchor)
    {
        return anchor.position + anchor.TransformDirection(barricadeAnchorOffset);
    }

    private void EnsureDefaultSettings()
    {
        detectionRadius = Mathf.Max(0.01f, detectionRadius);
        positionedThreshold = Mathf.Max(0.01f, positionedThreshold);
        barricadeMoveDuration = Mathf.Max(0.01f, barricadeMoveDuration);
        unbarricadeMoveDuration = Mathf.Max(0.01f, unbarricadeMoveDuration);
        moveArcHeight = Mathf.Max(0f, moveArcHeight);
        _positionedThresholdSqr = positionedThreshold * positionedThreshold;

        if (moveEase == null || moveEase.length == 0)
        {
            moveEase = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);
        }

        if (rotEase == null || rotEase.length == 0)
        {
            rotEase = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);
        }
    }

    private void ConfigureDetectionCollider()
    {
        if (_sphereTrigger != null)
        {
            _sphereTrigger.isTrigger = true;
            _sphereTrigger.radius = detectionRadius;
            return;
        }

        Collider anyCollider = GetComponent<Collider>();
        if (anyCollider != null)
        {
            anyCollider.isTrigger = true;
        }
    }

    private void SyncTriggerReference()
    {
        _sphereTrigger = GetComponent<SphereCollider>();
    }

    private void AutoAssignAttachPointIfNeeded()
    {
        if (barricadeAttachPoint != null)
        {
            return;
        }

        barricadeAttachPoint = FindNamedChild(transform, "BarricadePoint")
            ?? FindNamedChild(transform, "BarricadeAttachPoint");
    }

    private static Transform FindNamedChild(Transform root, string childName)
    {
        for (int i = 0; i < root.childCount; i++)
        {
            Transform child = root.GetChild(i);
            if (child.name == childName)
            {
                return child;
            }

            Transform nested = FindNamedChild(child, childName);
            if (nested != null)
            {
                return nested;
            }
        }

        return null;
    }

    private void StopMoveCoroutine()
    {
        if (_moveCoroutine == null)
        {
            return;
        }

        StopCoroutine(_moveCoroutine);
        _moveCoroutine = null;
    }

    private void RefreshBarricadePoseImmediate()
    {
        if (_currentBarricadedDoor == null || _currentBarricadedDoor.Barricader != gameObject)
        {
            return;
        }

        StopMoveCoroutine();
        Pose pose = ComputeBarricadePose(_currentBarricadedDoor);
        transform.SetPositionAndRotation(pose.position, pose.rotation);
    }

    private void CacheNavMeshObstacle()
    {
        if (_navMeshObstacle == null)
        {
            _navMeshObstacle = GetComponent<NavMeshObstacle>();
        }
    }

    private void DisableNavMeshObstacleForBarricade()
    {
        CacheNavMeshObstacle();
        if (_navMeshObstacle == null)
        {
            return;
        }

        _navMeshObstacleWasEnabledBeforeBarricade = _navMeshObstacle.enabled;
        _navMeshObstacle.enabled = false;
    }

    private void RestoreNavMeshObstacleAfterBarricade()
    {
        CacheNavMeshObstacle();
        if (_navMeshObstacle == null)
        {
            return;
        }

        _navMeshObstacle.enabled = _navMeshObstacleWasEnabledBeforeBarricade;
    }

    private static float EvaluateCurve01(AnimationCurve curve, float time)
    {
        if (curve == null || curve.length == 0)
        {
            return time;
        }

        return Mathf.Clamp01(curve.Evaluate(time));
    }

    // Clears all static events. Called by StaticEventCleaner before scene reload.
    public static void ResetStaticEvents()
    {
        OnFurnitureMovedToAnchorEvent = null;
        OnFurniturePositionedEvent = null;
    }
}
