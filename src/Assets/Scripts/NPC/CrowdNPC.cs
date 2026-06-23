using UnityEngine;
using UnityEngine.AI;
using System.Collections.Generic;

// Lightweight crowd NPC. 
[RequireComponent(typeof(NavMeshAgent))]
[RequireComponent(typeof(CapsuleCollider))]
public class CrowdNPC : MonoBehaviour
{
    // Cached animation hashes
    private static readonly int HashMovement = Animator.StringToHash("Movement");
    private static readonly int HashCrouch = Animator.StringToHash("Crouch");
    private static readonly int HashLinearVelocity = Animator.StringToHash("LinearVelocity");
    private static readonly int HashDying = Animator.StringToHash("Dying");

    public enum CrowdState : byte
    {
        Idle,
        Wandering,
        Panicking,
        Fleeing,
        Cowering,   // frozen in place near the shooter, covering head
        Crouching,   // frozen at a safe point
        Dying       // dead
    }

    // --- Public state  ---
    public CrowdState State { get; private set; } = CrowdState.Idle;
    public bool IsDying => State == CrowdState.Dying;
    public Vector3 SpawnPosition { get; private set; }
    public float PanicTimer { get; set; }
    public float WanderIdleTimer { get; set; }

    public float WalkSpeed          { get; private set; }
    public float RunSpeed           { get; private set; }
    public float WanderRadius       { get; private set; }
    public float WanderIdleTime     { get; private set; }
    public float CowerChance        { get; private set; }
    public bool  CanSeeShooter       { get; set; }
    public float DistToShooterSqr    { get; set; }
    public Vector3 LastKnownShooterPos { get; set; }

    // --- Cached components 
    private NavMeshAgent _agent;
    private Animator     _animator;
    private Collider _selfCollider;
    private int  _currentAnimHash = 0;
    private bool _hasMovementState;
    private bool _hasCrouchState;
    private bool _hasDyingState;

    [Header("Visual Variants")]
    [SerializeField] private Transform modelRoot;
    [SerializeField] private float maxLinearVelocity = 3.5f;
    [SerializeField] private float dyingDespawnDelay = 2.5f;

    private const float ANIMATION_CROSSFADE = 0.15f;
    private const float VELOCITY_THRESHOLD_SQR = 0.01f; // Lookahead long enough that the door's swing animation finishes
    private const float DOOR_CHECK_DISTANCE = 2.5f;
    private const float DOOR_SPHERE_RADIUS  = 0.4f;
    private const float DEFAULT_WALK_SPEED = 1.5f;
    private const float DEFAULT_RUN_SPEED = 4.5f;
    private const float DEFAULT_WANDER_RADIUS = 8f;
    private const float DEFAULT_WANDER_IDLE_TIME = 1.5f;
    private const float DEFAULT_COWER_CHANCE = 0.25f;

    private readonly List<Renderer> _defaultRenderers = new List<Renderer>(16);
    private readonly List<Animator> _defaultAnimators = new List<Animator>(4);
    private bool _defaultVisualCached;
    private Animator _defaultVisualAnimator;
    private Transform _resolvedModelRoot;
    private GameObject _activeModelVariantInstance;
    private Animator _activeModelVariantAnimator;

    public void Init(CrowdPersonality personality)
    {
        _agent    = GetComponent<NavMeshAgent>();
        _animator = _activeModelVariantAnimator != null ? _activeModelVariantAnimator : GetComponentInChildren<Animator>(true);
        _selfCollider = GetComponent<Collider>();

        WalkSpeed      = personality != null ? personality.walkSpeed : DEFAULT_WALK_SPEED;
        RunSpeed       = personality != null ? personality.runSpeed : DEFAULT_RUN_SPEED;
        WanderRadius   = personality != null ? personality.wanderRadius : DEFAULT_WANDER_RADIUS;
        WanderIdleTime = personality != null ? personality.wanderIdleTime : DEFAULT_WANDER_IDLE_TIME;
        CowerChance    = personality != null ? personality.cowerChance : DEFAULT_COWER_CHANCE;

        SpawnPosition = transform.position;

        _agent.updatePosition  = true;
        _agent.updateRotation  = true;
        _agent.speed           = WalkSpeed;
        _agent.angularSpeed    = 360f;
        _agent.acceleration    = 8f;
        _agent.stoppingDistance = 0.5f;
        _agent.avoidancePriority = Random.Range(30, 70);

        // Ensure on NavMesh
        if (!_agent.isOnNavMesh &&
            NavMesh.SamplePosition(transform.position, out NavMeshHit hit, 5f, NavMesh.AllAreas))
        {
            _agent.Warp(hit.position);
        }

        // Cache optional animation states
        _hasMovementState = _animator != null && _animator.HasState(0, HashMovement);
        _hasCrouchState = _animator != null && _animator.HasState(0, HashCrouch);
        _hasDyingState = _animator != null && _animator.HasState(0, HashDying);

        State           = CrowdState.Idle;
        WanderIdleTimer = Random.Range(0f, WanderIdleTime);
        PanicTimer      = 0f;
        CanSeeShooter   = false;
        DistToShooterSqr = float.MaxValue;
        LastKnownShooterPos = Vector3.zero;

        _currentAnimHash = HashMovement;
        if (_animator != null && _hasMovementState) _animator.CrossFade(HashMovement, 0f);

        IgnoreFurnitureCollisionsForSelf();
    }

    public void ApplyRandomModelVariant(GameObject[] variants, GameObject excludedVariant = null)
    {
        CacheDefaultVisualIfNeeded();

        GameObject selectedVariant = PickRandomVariant(variants, excludedVariant);
        if (selectedVariant == null)
        {
            RestoreDefaultVisual();
            return;
        }

        if (!TryApplyModelVariant(selectedVariant))
        {
            RestoreDefaultVisual();
        }
    }

    private void IgnoreFurnitureCollisionsForSelf()
    {
        if (_selfCollider == null)
            return;

        int furnitureLayer = LayerMask.NameToLayer("Furniture");

        // Prefer layer-based filtering (fast and explicit).
        if (furnitureLayer >= 0)
        {
            var allColliders = FindObjectsByType<Collider>(FindObjectsSortMode.None);
            for (int i = 0; i < allColliders.Length; i++)
            {
                Collider other = allColliders[i];
                if (other == null || other == _selfCollider || other.isTrigger)
                    continue;
                if (other.gameObject.layer != furnitureLayer)
                    continue;

                Physics.IgnoreCollision(_selfCollider, other, true);
            }
            return;
        }

        // Fallback when layer does not exist in project settings: use tag.
        GameObject[] taggedFurniture;
        try
        {
            taggedFurniture = GameObject.FindGameObjectsWithTag("Furniture");
        }
        catch (UnityException)
        {
            return;
        }

        for (int i = 0; i < taggedFurniture.Length; i++)
        {
            GameObject go = taggedFurniture[i];
            if (go == null)
                continue;

            Collider[] cols = go.GetComponentsInChildren<Collider>(true);
            for (int c = 0; c < cols.Length; c++)
            {
                Collider other = cols[c];
                if (other == null || other == _selfCollider || other.isTrigger)
                    continue;

                Physics.IgnoreCollision(_selfCollider, other, true);
            }
        }
    }

    private void CacheDefaultVisualIfNeeded()
    {
        if (_defaultVisualCached)
        {
            return;
        }

        _defaultRenderers.Clear();
        _defaultAnimators.Clear();
        _defaultRenderers.AddRange(GetComponentsInChildren<Renderer>(true));
        _defaultAnimators.AddRange(GetComponentsInChildren<Animator>(true));
        _defaultVisualAnimator = GetComponentInChildren<Animator>(true);
        _defaultVisualCached = true;
    }

    private bool TryApplyModelVariant(GameObject variantPrefab)
    {
        if (!IsSafeVisualVariant(variantPrefab))
        {
            DLog.LogWarning($"[CrowdNPC] Variant '{(variantPrefab != null ? variantPrefab.name : "null")}' is not a visual-only model prefab.");
            return false;
        }

        DestroyActiveModelVariant();

        Transform resolvedRoot = ResolveModelRoot();
        GameObject variantInstance = Instantiate(variantPrefab, resolvedRoot, false);
        variantInstance.name = variantPrefab.name;

        Animator variantAnimator = variantInstance.GetComponentInChildren<Animator>(true);
        if (variantAnimator == null)
        {
            DLog.LogWarning($"[CrowdNPC] Variant '{variantPrefab.name}' has no Animator and cannot be used.");
            if (Application.isPlaying)
            {
                Destroy(variantInstance);
            }
            else
            {
                DestroyImmediate(variantInstance);
            }

            return false;
        }

        if (_defaultVisualAnimator != null)
        {
            variantAnimator.runtimeAnimatorController = _defaultVisualAnimator.runtimeAnimatorController;
            variantAnimator.applyRootMotion = false;
            variantAnimator.updateMode = _defaultVisualAnimator.updateMode;
            variantAnimator.cullingMode = _defaultVisualAnimator.cullingMode;
            variantAnimator.speed = _defaultVisualAnimator.speed;
        }

        SetRenderersEnabled(_defaultRenderers, false);
        SetAnimatorsEnabled(_defaultAnimators, false);

        _activeModelVariantInstance = variantInstance;
        _activeModelVariantAnimator = variantAnimator;
        return true;
    }

    private void RestoreDefaultVisual()
    {
        CacheDefaultVisualIfNeeded();
        DestroyActiveModelVariant();
        SetRenderersEnabled(_defaultRenderers, true);
        SetAnimatorsEnabled(_defaultAnimators, true);
        _activeModelVariantAnimator = null;
    }

    private void DestroyActiveModelVariant()
    {
        if (_activeModelVariantInstance == null)
        {
            return;
        }

        if (Application.isPlaying)
        {
            Destroy(_activeModelVariantInstance);
        }
        else
        {
            DestroyImmediate(_activeModelVariantInstance);
        }

        _activeModelVariantInstance = null;
        _activeModelVariantAnimator = null;
    }

    private Transform ResolveModelRoot()
    {
        if (modelRoot != null)
        {
            return modelRoot;
        }

        if (_resolvedModelRoot != null)
        {
            return _resolvedModelRoot;
        }

        _resolvedModelRoot = transform.Find("ModelRoot");
        if (_resolvedModelRoot != null)
        {
            return _resolvedModelRoot;
        }

        GameObject rootObject = new GameObject("ModelRoot");
        _resolvedModelRoot = rootObject.transform;
        _resolvedModelRoot.SetParent(transform, false);
        return _resolvedModelRoot;
    }

    private static GameObject PickRandomVariant(GameObject[] variants, GameObject excludedVariant)
    {
        if (variants == null || variants.Length == 0)
        {
            return null;
        }

        List<GameObject> candidates = new List<GameObject>(variants.Length);
        for (int i = 0; i < variants.Length; i++)
        {
            GameObject candidate = variants[i];
            if (candidate == null || candidate == excludedVariant || !IsSafeVisualVariant(candidate))
            {
                continue;
            }

            candidates.Add(candidate);
        }

        if (candidates.Count == 0)
        {
            return null;
        }

        return candidates[Random.Range(0, candidates.Count)];
    }

    private static bool IsSafeVisualVariant(GameObject variantPrefab)
    {
        if (variantPrefab == null)
        {
            return false;
        }

        return variantPrefab.GetComponentInChildren<CrowdNPC>(true) == null
               && variantPrefab.GetComponentInChildren<NPC>(true) == null
               && variantPrefab.GetComponentInChildren<Shooter>(true) == null
               && variantPrefab.GetComponentInChildren<NavMeshAgent>(true) == null
               && variantPrefab.GetComponentInChildren<Rigidbody>(true) == null
               && variantPrefab.GetComponentInChildren<Collider>(true) == null;
    }

    private static void SetRenderersEnabled(List<Renderer> renderers, bool enabled)
    {
        for (int i = 0; i < renderers.Count; i++)
        {
            Renderer renderer = renderers[i];
            if (renderer != null)
            {
                renderer.enabled = enabled;
            }
        }
    }

    private static void SetAnimatorsEnabled(List<Animator> animators, bool enabled)
    {
        for (int i = 0; i < animators.Count; i++)
        {
            Animator animator = animators[i];
            if (animator != null)
            {
                animator.enabled = enabled;
            }
        }
    }

    // Set NavMesh destination. 
    public void SetDestination(Vector3 target)
    {
        if (_agent.isOnNavMesh)
            _agent.SetDestination(target);
    }

    // Enter panic/flee state. Called by CrowdManager when a threat is detected.
    public void SetPanic(float panicDuration)
    {
        if (State == CrowdState.Panicking ||
            State == CrowdState.Fleeing   ||
            State == CrowdState.Cowering) return;

        State      = CrowdState.Panicking;
        PanicTimer = panicDuration;
        _agent.speed = RunSpeed;
        _agent.ResetPath(); // immediately stop moving to old (pre-panic) destination
    }

    // Enter cowering state (frozen, close to shooter).
    public void SetCowering(float panicDuration)
    {
        if (State == CrowdState.Cowering) return;

        State = CrowdState.Cowering;
        _agent.isStopped = true;
        _agent.updateRotation = false;
        PanicTimer = panicDuration;
    }

    // Enter crouching state (frozen at a safe point).
    public void SetCrouching(float panicDuration)
    {
        if (State == CrowdState.Crouching) return;

        State = CrowdState.Crouching;
        _agent.isStopped = true;
        _agent.updateRotation = false;
        PanicTimer = panicDuration;
    }

    // Exit cowering/crouching (e.g. shooter moved away).
    public void StopCowering()
    {
        if (State != CrowdState.Cowering && State != CrowdState.Crouching) return;
        _agent.isStopped = false;
        _agent.updateRotation = true;
        _agent.ResetPath(); // clear old path before re-evaluating flee target
        State = CrowdState.Panicking;
        _agent.speed = RunSpeed;
    }

    // Return to wandering. Only called when far from shooter and timer expired.
    public void CalmDown()
    {
        if (State == CrowdState.Cowering || State == CrowdState.Crouching)
        {
            _agent.isStopped = false;
            _agent.updateRotation = true;
        }

        State           = CrowdState.Idle;
        WanderIdleTimer = WanderIdleTime;
        _agent.speed    = WalkSpeed;
    }

    // Set state directly. Used by CrowdManager for Wandering/Fleeing transitions.
    public void SetState(CrowdState newState)
    {
        if ((State == CrowdState.Cowering || State == CrowdState.Crouching) && (newState != CrowdState.Cowering && newState != CrowdState.Crouching))
        {
            _agent.isStopped = false;
            _agent.updateRotation = true;
        }
        if (newState == CrowdState.Panicking)
            _agent.ResetPath(); // ensure no stale destination carries over
        State = newState;
    }

    public void Die()
    {
        if (State == CrowdState.Dying) return;
        State = CrowdState.Dying;

        if (_agent != null)
        {
            _agent.isStopped = true;
            _agent.ResetPath();
        }

        var collider = GetComponent<Collider>();
        if (collider != null) collider.enabled = false;

        if (_animator != null && _hasDyingState)
        {
            _currentAnimHash = HashDying;
            _animator.CrossFade(HashDying, ANIMATION_CROSSFADE);
        }
    }


    // Returns true if agent has reached its current destination.
    public bool HasReachedDestination()
    {
        if (!_agent.isOnNavMesh) return true;
        if (_agent.pathPending)  return false;
        return _agent.remainingDistance <= _agent.stoppingDistance;
    }


    // Sync animation to actual agent velocity. Called every frame by CrowdManager.
    public void SyncAnimation()
    {
        if (_animator == null || _agent == null) return;

        if (State == CrowdState.Dying)
        {
            _animator.SetFloat(HashLinearVelocity, 0f);
            if (_hasDyingState && _currentAnimHash != HashDying)
            {
                _currentAnimHash = HashDying;
                _animator.CrossFade(HashDying, ANIMATION_CROSSFADE);
            }
            return;
        }

        float speed = new Vector3(_agent.velocity.x, 0f, _agent.velocity.z).magnitude;
        float normalized = maxLinearVelocity > 0f ? Mathf.Clamp01(speed / maxLinearVelocity) : 0f;
        _animator.SetFloat(HashLinearVelocity, normalized);

        int targetHash;

        if (State == CrowdState.Crouching || State == CrowdState.Cowering)
            targetHash = _hasCrouchState ? HashCrouch : HashMovement;
        else
            targetHash = HashMovement;

        if (targetHash != _currentAnimHash)
        {
            _currentAnimHash = targetHash;
            _animator.CrossFade(targetHash, ANIMATION_CROSSFADE);
        }
    }


    // Door interaction
    public bool ScanDoorAhead(out Door blockedBy)
    {
        blockedBy = null;
        if (_agent == null || !_agent.isOnNavMesh) return false;

        Vector3 dir;
        if (_agent.desiredVelocity.sqrMagnitude > VELOCITY_THRESHOLD_SQR)
            dir = _agent.desiredVelocity.normalized;
        else if (_agent.velocity.sqrMagnitude > VELOCITY_THRESHOLD_SQR)
            dir = _agent.velocity.normalized;
        else
            return false; // not moving and no path desire -> nothing to predict

        Vector3 origin = transform.position + Vector3.up * 0.5f;
        if (!Physics.SphereCast(origin, DOOR_SPHERE_RADIUS, dir, out RaycastHit hit,
                DOOR_CHECK_DISTANCE, ~0, QueryTriggerInteraction.Collide))
            return false;

        Door door = hit.collider.GetComponentInParent<Door>();
        if (door == null || door.IsOpen) return false;

        if (door.IsLocked || door.IsBarricaded)
        {
            blockedBy = door;
            return true;
        }

        door.Toggle(gameObject);
        return false;
    }
}

