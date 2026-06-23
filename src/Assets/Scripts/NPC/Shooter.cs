using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif
using UnityEngine.AI;
using System.Collections.Generic;

public class Shooter : NPC
{
    private static Shooter _cachedInstance;
    public static Shooter CachedInstance => _cachedInstance;
    public static GameObject SelectedModelVariantPrefab { get; private set; }
    private static readonly int HashIsFiring = Animator.StringToHash("IsFiring");
    private static readonly int HashShooterMovement = Animator.StringToHash("ShooterMovement");
    private static readonly int HashGrabRifle = Animator.StringToHash("GrabRifle");
    private static readonly int HashDying = Animator.StringToHash("Dying");
    private const string ShooterAnimatorControllerResourcePath = "Objects/NPC/Shooter/ShooterAnimatorController";
    private static RuntimeAnimatorController _cachedShooterAnimatorController;
    public static event System.Action<Vector3> OnShooterAlert;
    public static event System.Action<Vector3> OnPlayerSighted;
    public static event System.Action<Vector3> OnGunshotFired;
    public static event System.Action<Vector3> OnShooterPositionUpdate;
    public static event System.Action OnShooterNeutralized;
    public void Neutralize(ItemType hitItemType = ItemType.None)
    {
        if (_isNeutralized)
        {
            return;
        }

        EmitNeutralizeHitSounds(hitItemType);

        _isNeutralized = true;
        CancelPendingPlayerKill();
        _playerVisible = false;
        _investigatingSound = false;

        if (_breachingDoor)
        {
            ResetDoorBreach();
        }

        if (_agent != null)
        {
            if (_agent.isOnNavMesh)
            {
                _agent.isStopped = true;
                _agent.ResetPath();
            }

            _agent.enabled = false;
        }

        if (_rb != null)
        {
            _rb.linearVelocity = Vector3.zero;
            _rb.angularVelocity = Vector3.zero;
            _rb.isKinematic = true;
        }

        if (_animator == null)
        {
            _animator = ResolveVisualAnimator();
        }

        if (_animator != null)
        {
            _animator.SetFloat(HashIsFiring, 0f);
            if (_animator.HasState(0, HashDying))
            {
                _animator.CrossFade(HashDying, 0.08f);
            }
        }

        OnShooterNeutralized?.Invoke();
    }

    public static event System.Action OnPlayerKilled;

    public static event System.Action<CrowdNPC> OnNPCShot;

    public static event System.Action<Vector3> OnShooterEnteredExit;

    // --- FSM ---
    private enum ShooterState { Approaching, Wander, Chase, Search }
    [SerializeField] private float destinationReachedThreshold = 1.5f;
    [SerializeField] private float minDistanceToNewTarget = 5f;

    [Header("Raycast Settings")]
    [SerializeField] private float raycastRange = 50f;
    [SerializeField] private LayerMask obstacleLayerMask = ~0;
    [SerializeField] private float preKillFiringDuration = 0.5f;
    [SerializeField] private float firingAnimDuration = 1f;
    [SerializeField] private float firingAnimFadeDuration = 0.2f;
    [SerializeField] private float firingAimHoldDuration = 0.5f;

    [Header("Weapon Attach")]
    [SerializeField] private SkinnedMeshRenderer shooterSkinnedMesh;
    [SerializeField] private HumanBodyBones humanoidHandBone = HumanBodyBones.RightHand;
    [SerializeField] private GameObject weaponPrefab;
    [SerializeField] private Transform weaponInstance;
    [SerializeField] private Vector3 weaponLocalPosition = Vector3.zero;
    [SerializeField] private Vector3 weaponLocalEuler = Vector3.zero;
    [SerializeField] private WeaponRotationOrder weaponRotationOrder = WeaponRotationOrder.XYZ;
    [SerializeField] private Vector3 weaponLocalScale = Vector3.one;
    [SerializeField] private bool followHandBone = true;

    private enum WeaponRotationOrder
    {
        XYZ,
        XZY,
        YXZ,
        YZX,
        ZXY,
        ZYX
    }

    [Header("Chase Settings")]
    [SerializeField] private float chaseSpeedMultiplier = 1.5f;
    [SerializeField] private float searchDuration = 5f;
    [Header("Wander (Player Bias)")]
    [SerializeField] private float playerWanderRadius = 12f;
    [SerializeField] private bool usePlayerBiasedWander = true;
    [SerializeField] private float wanderBiasRampDuration = 180f;
    [SerializeField] private float wanderBiasAlternationDuration = 60f;
    [Range(0f, 1f)]
    [SerializeField] private float wanderBiasStartChance = 0.5f;
    [Range(0f, 1f)]
    [SerializeField] private float wanderBiasEndChance = 0.9f;

    [Header("Crowd Events")]
    [SerializeField] private float gunshotInterval = 1.2f;
    [SerializeField] private float positionUpdateInterval = 0.5f;
    [Header("NPC Targeting")]
    [SerializeField] private float npcShootIntervalMin = 2f;
    [SerializeField] private float npcShootIntervalMax = 4f;
    [SerializeField] private float npcShootRange = 20f;
    [SerializeField] private LayerMask npcVisibilityMask = ~0;

    [Header("Footsteps")]
    [SerializeField] private bool emitFootsteps = true;
    [SerializeField] private float walkFootstepInterval = 0.6f;
    [SerializeField] private float runFootstepInterval = 0.4f;
    [SerializeField] private float footstepSpeedThreshold = 0.5f;
    [SerializeField] private Transform footstepEmitter;
    [SerializeField] private bool debugFootsteps = false;

    [Header("Hearing")]
    [SerializeField] private float hearingWalkRadius = 12f;
    [SerializeField] private float hearingRunRadius = 20f;
    [SerializeField] private float hearingIgnoreSelfRadius = 0.75f;
    [SerializeField] private float hearingCooldown = 0.15f;
    [SerializeField] private bool debugHearing = false;

    [Header("Player Grace Period")]
    [SerializeField] private float initialPlayerIgnoreDuration = 5f;

    [Header("Door Breach")]
    [SerializeField] private float doorBreachRange = 1.6f;
    [SerializeField] private float doorBreachRadius = 0.25f;
    [SerializeField] private int doorShotsRequired = 2;
    [SerializeField] private float doorShotInterval = 0.75f;
    [SerializeField] private bool debugDoorBreach = false;
    [SerializeField] private float failedBreachCooldown = 30f;

    [Header("Debug")]
    [SerializeField] private bool showDebugRay = true;
    [SerializeField] private bool showWanderTarget = true;
    [SerializeField] private bool debugWanderLog = false;
    [SerializeField] private bool debugNpcTargeting = false;
    [SerializeField] private bool debugNpcTargetingVerbose = false;

    // --- Private state ---
    private Vector3      _currentWanderTarget;
    private bool         _hasSetDestination = false;
    private float        _playerInSightTime = 0f;
    private bool         _playerVisible     = false;
    private bool         _playerKilled      = false;
    private ShooterState _state             = ShooterState.Approaching;
    private float        _baseSpeed;
    private Vector3      _lastKnownPlayerPos;
    private float        _searchTimer;
    private float        _matchStartTime = 0f;
    private bool         _nextWanderNearPlayer = false;

    // Alert/event timers
    private float _gunshotTimer        = 0f;
    private float _positionUpdateTimer = 0f;
    private float _npcShootTimer       = 0f;
    private float _nextGunshotInterval = 0f;
    private float _nextNpcShootInterval = 0f;
    private int   _indoorAreaMask;     // Walkable only (excludes Outside)
    private Animator _animator;
    private enum FiringPhase { None, FadeIn, Hold, FadeOut }
    private FiringPhase _firingPhase = FiringPhase.None;
    private float _firingPhaseTimer = 0f;
    private float _currentFiringHoldDuration = 0f;
    private bool _pendingFirstShot = false;
    private bool _firstShotFired = false;
    private bool _startedShooterMovement = false;
    private Vector3 _pendingFirstShotPos;
    private bool _pendingPlayerKill = false;
    private float _pendingPlayerKillTimer = 0f;
    private float _aimHoldTimer = 0f;
    private Transform _aimTarget;
    private Transform _handBone;
    private Transform _weaponSocket;
    private bool _warnedMissingHandBone = false;
    private float _footstepEmitTimer = 0f;
    private Transform _cachedFootstepEmitter;
    private bool _footstepEmitterResolved = false;
    private float _lastHeardTime = -999f;
    private float _ignorePlayerUntilTime = -1f;
    private bool _investigatingSound = false;
    private Door _breachDoor;
    private int _breachShotsFired = 0;
    private float _breachShotTimer = 0f;
    private bool _breachingDoor = false;
    private readonly Dictionary<Door, float> _failedBreachUntil = new Dictionary<Door, float>();
    private bool _isNeutralized = false;
    private readonly List<Renderer> _defaultRenderers = new List<Renderer>(16);
    private readonly List<Animator> _defaultAnimators = new List<Animator>(4);
    private bool _defaultVisualCached = false;
    private Animator _defaultVisualAnimator;
    private Transform _defaultHead;
    private SkinnedMeshRenderer _defaultShooterSkinnedMesh;
    private Transform _resolvedModelRoot;
    private GameObject _activeModelVariantInstance;
    private Animator _activeModelVariantAnimator;
    private SkinnedMeshRenderer _activeModelVariantSkinnedMesh;

    private void OnEnable()
    {
        _cachedInstance = this;
        AudioEmitter.OnAudioEmit += HandleAudioEmit;
    }

    private void OnDisable()
    {
        if (_cachedInstance == this)
        {
            _cachedInstance = null;
        }

        AudioEmitter.OnAudioEmit -= HandleAudioEmit;
    }

    private void Start()
    {
        _matchStartTime = Time.time;
        _animator = ResolveVisualAnimator();
        DisableVisualAnimatorRootMotion();
        if (_animator != null)
            _animator.SetFloat(HashIsFiring, 0f);

        _nextGunshotInterval = gunshotInterval;
        _nextNpcShootInterval = GetRandomInterval(npcShootIntervalMin, npcShootIntervalMax);

        GameObject player = GameObject.FindGameObjectWithTag("Player");
        if (player != null)
            _playerTransform = player.transform;

        if (_agent != null)
            _baseSpeed = _agent.speed;

        // Precompute area mask that excludes the "Outside" area
        int outsideAreaIndex = NavMesh.GetAreaFromName("Outside");
        _indoorAreaMask = outsideAreaIndex >= 0
            ? NavMesh.AllAreas & ~(1 << outsideAreaIndex)
            : NavMesh.AllAreas;

        // Pick a random configured FirstShotPoint as the initial approach target.
        PickApproachTarget();
    }

    public void RandomizeModelVariant()
    {
        CacheDefaultVisualIfNeeded();

        GameObject selectedVariant = PickRandomModelVariant();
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

    protected override void Update()
    {
        if (_isNeutralized)
        {
            return;
        }

        base.Update();
        TickFiringAnimation();
        TickAimHold();
        TickPendingFirstShot();
        TickPendingPlayerKill();

        // Shooter is completely silent during approach - no events, no detection
        if (_state == ShooterState.Approaching) return;

        TickFootsteps();
        PerformPlayerRaycast();
        TickDoorBreach();
        TickPositionBroadcast();
        TickNPCTargeting();
    }

    private void LateUpdate()
    {
        TickWeaponAttachFromGrabRifle();
        if (!followHandBone || _weaponSocket == null) return;
        if (_handBone == null)
            _handBone = FindHandBone();
        if (_handBone == null)
        {
            if (!_warnedMissingHandBone)
            {
                DLog.LogWarning("[Shooter] Hand bone still not found at runtime. Weapon will not follow hand.");
                _warnedMissingHandBone = true;
            }
            return;
        }

        _weaponSocket.position = _handBone.position;
        _weaponSocket.rotation = _handBone.rotation;
    }

    private void TickWeaponAttachFromGrabRifle()
    {
        if (_animator == null) return;

        bool hasWeaponSource = weaponInstance != null || weaponPrefab != null;
        bool weaponAlreadyAttached = weaponInstance != null && _weaponSocket != null && weaponInstance.parent == _weaponSocket;
        if (!hasWeaponSource || weaponAlreadyAttached) return;

        AnimatorStateInfo state = _animator.GetCurrentAnimatorStateInfo(0);
        if (state.IsName("GrabRifle"))
        {
            AttachWeaponToHand();
            return;
        }

        if (_animator.IsInTransition(0))
        {
            AnimatorStateInfo next = _animator.GetNextAnimatorStateInfo(0);
            if (next.IsName("GrabRifle"))
                AttachWeaponToHand();
        }
    }

    protected override void UpdateDestination()
    {
        if (!_agent.isOnNavMesh) return;

        switch (_state)
        {
            case ShooterState.Approaching:
                UpdateApproaching();
                break;

            case ShooterState.Wander:
                UpdateWander();
                break;

            case ShooterState.Chase:
                UpdateChase();
                break;

            case ShooterState.Search:
                UpdateSearch();
                break;
        }
    }


    // Find a random FirstShotPoint in the scene and walk to it.
    private void PickApproachTarget()
    {
        GameObject[] points = GameObject.FindGameObjectsWithTag("FirstShotPoint");
        GameObject chosen = points[Random.Range(0, points.Length)];
        _currentWanderTarget = chosen.transform.position;
        _hasSetDestination = false;
        _state = ShooterState.Approaching;
        DLog.Log($"[Shooter] Approaching FirstShotPoint: {chosen.name} at {_currentWanderTarget}.");
    }

    // Walk towards target. On arrival: fire first shot, block nearest exit, restrict to indoor NavMesh.
    private void UpdateApproaching()
    {
        if (!_hasSetDestination)
        {
            _agent.SetDestination(_currentWanderTarget);
            _hasSetDestination = true;
        }

        float distSqr = (transform.position - _currentWanderTarget).sqrMagnitude;
        float threshSqr = destinationReachedThreshold * destinationReachedThreshold;

        if (distSqr <= threshSqr)
        {
            if (!_pendingFirstShot && !_firstShotFired)
            {
                _pendingFirstShot = true;
                _pendingFirstShotPos = transform.position;
                StartShooterMovementTransition();
            }
            return;
        }
    }

    private void StartShooterMovementTransition()
    {
        if (_animator == null || _startedShooterMovement) return;

        _startedShooterMovement = true;
        if (_animator.HasState(0, HashGrabRifle))
            _animator.CrossFade(HashGrabRifle, 0.05f);
        else if (_animator.HasState(0, HashShooterMovement))
            _animator.CrossFade(HashShooterMovement, 0.05f);
    }

    private void TickPendingFirstShot()
    {
        if (!_pendingFirstShot || _firstShotFired) return;

        if (_animator == null)
        {
            FireFirstShot(_pendingFirstShotPos);
            return;
        }

        if (!_startedShooterMovement)
            StartShooterMovementTransition();

        if (_animator.IsInTransition(0)) return;

        AnimatorStateInfo state = _animator.GetCurrentAnimatorStateInfo(0);
        if (state.IsName("ShooterMovement"))
            FireFirstShot(transform.position);
    }

    private void FireFirstShot(Vector3 pos)
    {
        _pendingFirstShot = false;
        _firstShotFired = true;
        _ignorePlayerUntilTime = Time.time + Mathf.Max(0f, initialPlayerIgnoreDuration);

        DLog.Log($"[Shooter] Reached FirstShotPoint - firing first shot at {pos}.");

        // Block the nearest exit
        BlockNearestExit(pos);

        // Fire events - global panic
        OnShooterAlert?.Invoke(pos);
        OnGunshotFired?.Invoke(pos);
        TriggerFiringAnimation(_playerTransform);

        // Restrict to Walkable areas only - shooter can no longer path outside
        _agent.areaMask = _indoorAreaMask;

        TransitionTo(ShooterState.Wander);
        SetNewRandomDestination();
    }

    [ContextMenu("Attach Weapon To Hand")]
    public void AttachWeaponToHand()
    {
        _handBone = FindHandBone();
        _warnedMissingHandBone = false;
        if (_handBone == null)
        {
            DLog.LogWarning("[Shooter] Hand bone not found. Weapon will not be attached.");
            return;
        }

        if (weaponInstance == null && weaponPrefab != null)
        {
            weaponInstance = InstantiateWeaponPrefab();
            if (weaponInstance != null)
                weaponInstance.name = weaponPrefab.name;
        }

        if (weaponInstance == null)
        {
            DLog.LogWarning("[Shooter] Weapon instance or prefab not set.");
            return;
        }

        EnsureWeaponSocket();
        weaponInstance.SetParent(_weaponSocket, false);
        ApplyWeaponOffsets();
    }

    private void EnsureWeaponSocket()
    {
        if (_weaponSocket != null) return;

        var socketObj = new GameObject("WeaponSocket");
        _weaponSocket = socketObj.transform;
        _weaponSocket.SetParent(transform, false);
        _weaponSocket.position = _handBone.position;
        _weaponSocket.rotation = _handBone.rotation;
        _weaponSocket.localScale = Vector3.one;
    }

    private void ApplyWeaponOffsets()
    {
        if (weaponInstance == null) return;
        weaponInstance.localPosition = weaponLocalPosition;
        weaponInstance.localRotation = BuildWeaponRotation(weaponLocalEuler, weaponRotationOrder);
        weaponInstance.localScale = weaponLocalScale;
    }

    private static Quaternion BuildWeaponRotation(Vector3 euler, WeaponRotationOrder order)
    {
        Quaternion qx = Quaternion.AngleAxis(euler.x, Vector3.right);
        Quaternion qy = Quaternion.AngleAxis(euler.y, Vector3.up);
        Quaternion qz = Quaternion.AngleAxis(euler.z, Vector3.forward);

        switch (order)
        {
            case WeaponRotationOrder.XYZ:
                return qz * qy * qx;
            case WeaponRotationOrder.XZY:
                return qy * qz * qx;
            case WeaponRotationOrder.YXZ:
                return qz * qx * qy;
            case WeaponRotationOrder.YZX:
                return qx * qz * qy;
            case WeaponRotationOrder.ZXY:
                return qy * qx * qz;
            case WeaponRotationOrder.ZYX:
                return qx * qy * qz;
            default:
                return qz * qy * qx;
        }
    }

    private Transform InstantiateWeaponPrefab()
    {
        if (weaponPrefab == null) return null;
        GameObject runtimeObj = Instantiate(weaponPrefab);
        return runtimeObj != null ? runtimeObj.transform : null;
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        DisableVisualAnimatorRootMotion();

        if (weaponInstance != null)
        {
            if (_animator == null)
                _animator = ResolveVisualAnimator();

            bool runtimeAttached = !Application.isPlaying || (_weaponSocket != null && weaponInstance.parent == _weaponSocket);

            _handBone = FindHandBone();
            _warnedMissingHandBone = false;
            if (_handBone != null && runtimeAttached)
            {
                EnsureWeaponSocket();
                if (weaponInstance.parent != _weaponSocket)
                    weaponInstance.SetParent(_weaponSocket, false);
                _weaponSocket.position = _handBone.position;
                _weaponSocket.rotation = _handBone.rotation;
            }

            if (runtimeAttached)
                ApplyWeaponOffsets();
        }
    }
#endif

    private Transform FindHandBone()
    {
        if (_animator == null)
            _animator = ResolveVisualAnimator();

        if (_animator == null)
        {
            return null;
        }

        if (!_animator.isHuman)
        {
            DLog.LogWarning($"[Shooter] Animator '{_animator.name}' is not Humanoid. Cannot resolve '{humanoidHandBone}' from avatar.");
            return null;
        }

        return _animator.GetBoneTransform(humanoidHandBone);
    }

    private void EmitGunshotSound()
    {
        Vector3 shotOrigin = weaponInstance != null ? weaponInstance.position : (head != null ? head.position : transform.position);
        AudioEmitter.OnAudioEmit?.Invoke(shotOrigin, AudioManager.SoundType.Gunshot);
    }

    private void TriggerFiringAnimation()
    {
        TriggerFiringAnimationInternal(true, firingAnimDuration);
    }

    private void TriggerFiringAnimation(Transform aimTarget)
    {
        if (aimTarget != null)
            StartAimHold(aimTarget);
        TriggerFiringAnimationInternal(true, firingAnimDuration);
    }

    private void TriggerFiringAnimation(Transform aimTarget, float holdDuration, bool playSound)
    {
        if (aimTarget != null)
            StartAimHold(aimTarget, holdDuration);
        TriggerFiringAnimationInternal(playSound, holdDuration);
    }

    private void TriggerFiringAnimationInternal(bool playSound, float holdDuration)
    {
        if (playSound)
            EmitGunshotSound();

        if (_animator == null) return;

        bool alreadyFiring = _firingPhase != FiringPhase.None;
        _firingPhaseTimer = 0f;
        _currentFiringHoldDuration = Mathf.Max(0f, holdDuration);

        if (alreadyFiring || firingAnimFadeDuration <= 0f)
        {
            _animator.SetFloat(HashIsFiring, 1f);
            _firingPhase = FiringPhase.Hold;
        }
        else
        {
            _animator.SetFloat(HashIsFiring, 0f);
            _firingPhase = FiringPhase.FadeIn;
        }
    }

    private void TickFiringAnimation()
    {
        if (_animator == null || _firingPhase == FiringPhase.None) return;

        _firingPhaseTimer += Time.deltaTime;

        switch (_firingPhase)
        {
            case FiringPhase.FadeIn:
            {
                float fade = Mathf.Max(0.01f, firingAnimFadeDuration);
                float t = Mathf.Clamp01(_firingPhaseTimer / fade);
                _animator.SetFloat(HashIsFiring, t);
                if (t >= 1f)
                {
                    _firingPhase = FiringPhase.Hold;
                    _firingPhaseTimer = 0f;
                }
                break;
            }
            case FiringPhase.Hold:
            {
                _animator.SetFloat(HashIsFiring, 1f);
                if (_firingPhaseTimer >= _currentFiringHoldDuration)
                {
                    if (firingAnimFadeDuration > 0f)
                    {
                        _firingPhase = FiringPhase.FadeOut;
                        _firingPhaseTimer = 0f;
                    }
                    else
                    {
                        _animator.SetFloat(HashIsFiring, 0f);
                        _firingPhase = FiringPhase.None;
                        _firingPhaseTimer = 0f;
                    }
                }
                break;
            }
            case FiringPhase.FadeOut:
            {
                float fade = Mathf.Max(0.01f, firingAnimFadeDuration);
                float t = Mathf.Clamp01(_firingPhaseTimer / fade);
                _animator.SetFloat(HashIsFiring, 1f - t);
                if (t >= 1f)
                {
                    _animator.SetFloat(HashIsFiring, 0f);
                    _firingPhase = FiringPhase.None;
                    _firingPhaseTimer = 0f;
                }
                break;
            }
        }
    }

    private void StartAimHold(Transform target, float durationOverride = -1f)
    {
        _aimTarget = target;
        _aimHoldTimer = durationOverride > 0f ? durationOverride : firingAimHoldDuration;
    }

    private void TickAimHold()
    {
        if (_aimHoldTimer <= 0f || _aimTarget == null) return;

        _aimHoldTimer -= Time.deltaTime;
        if (_aimHoldTimer <= 0f)
        {
            _aimHoldTimer = 0f;
            _aimTarget = null;
        }
    }

    protected override void HandleRotation()
    {
        if (_aimHoldTimer > 0f && _aimTarget != null)
        {
            Vector3 toTarget = _aimTarget.position - transform.position;
            toTarget.y = 0f;
            if (toTarget.sqrMagnitude > 0.001f)
            {
                Quaternion targetRot = Quaternion.LookRotation(toTarget.normalized);
                float speed = 360f; // fast snap while firing
                _rb.rotation = Quaternion.RotateTowards(_rb.rotation, targetRot, speed * Time.deltaTime);
            }
            return;
        }

        base.HandleRotation();
    }

    // Find the nearest ExitPoint to the given position and fire OnShooterEnteredExit to block it.
    private void BlockNearestExit(Vector3 fromPos)
    {
        GameObject[] exits = GameObject.FindGameObjectsWithTag("ExitPoint");
        if (exits == null || exits.Length == 0) return;

        float bestSqr = float.MaxValue;
        Vector3 bestPos = Vector3.zero;

        for (int i = 0; i < exits.Length; i++)
        {
            float sqr = (exits[i].transform.position - fromPos).sqrMagnitude;
            if (sqr < bestSqr)
            {
                bestSqr = sqr;
                bestPos = exits[i].transform.position;
            }
        }

        OnShooterEnteredExit?.Invoke(bestPos);
    }

    // --- Wander ---

    private void UpdateWander()
    {
        _agent.speed = _baseSpeed;

        float distSqr = (transform.position - _currentWanderTarget).sqrMagnitude;
        float threshSqr = destinationReachedThreshold * destinationReachedThreshold;

        if (distSqr < threshSqr)
            SetNewRandomDestination();

        if (!_hasSetDestination)
        {
            _agent.SetDestination(_currentWanderTarget);
            _hasSetDestination = true;
        }
    }

    private void UpdateChase()
    {
        if (_playerTransform == null) return;

        _agent.speed = _baseSpeed * chaseSpeedMultiplier;
        _lastKnownPlayerPos = _playerTransform.position;
        _agent.SetDestination(_lastKnownPlayerPos);
    }

    private void UpdateSearch()
    {
        _agent.speed = _investigatingSound ? _baseSpeed * chaseSpeedMultiplier : _baseSpeed;
        if (_agent.isStopped && !_breachingDoor)
            _agent.isStopped = false;
        _searchTimer += Time.deltaTime;

        float distSqr = (transform.position - _lastKnownPlayerPos).sqrMagnitude;
        float threshSqr = destinationReachedThreshold * destinationReachedThreshold;

        // Reached last known position or timed out - return to wander
        if (distSqr < threshSqr || _searchTimer >= searchDuration)
        {
            _investigatingSound = false;
            if (_breachingDoor) ResetDoorBreach();
            TransitionTo(ShooterState.Wander);
            SetNewRandomDestination();
            return;
        }

        _agent.SetDestination(_lastKnownPlayerPos);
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
        _defaultHead = Head;
        _defaultShooterSkinnedMesh = shooterSkinnedMesh != null
            ? shooterSkinnedMesh
            : GetComponentInChildren<SkinnedMeshRenderer>(true);
        _defaultVisualCached = true;
    }

    private GameObject PickRandomModelVariant()
    {
        GameObject[] variants = ResolveModelVariants();
        if (variants == null || variants.Length == 0)
        {
            return null;
        }

        List<GameObject> candidates = new List<GameObject>(variants.Length);
        for (int i = 0; i < variants.Length; i++)
        {
            GameObject candidate = variants[i];
            if (candidate == null || !IsSafeVisualVariant(candidate))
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

    private GameObject[] ResolveModelVariants()
    {
        return Resources.LoadAll<GameObject>("Objects/NPC/FBX");
    }

    private bool TryApplyModelVariant(GameObject variantPrefab)
    {
        if (!IsSafeVisualVariant(variantPrefab))
        {
            DLog.LogWarning($"[Shooter] Variant '{(variantPrefab != null ? variantPrefab.name : "null")}' is not a visual-only model prefab.");
            return false;
        }

        DestroyActiveModelVariant();

        Transform resolvedRoot = ResolveModelRoot();
        GameObject variantInstance = Instantiate(variantPrefab, resolvedRoot, false);
        variantInstance.name = variantPrefab.name;

        Animator variantAnimator = variantInstance.GetComponentInChildren<Animator>(true);
        if (variantAnimator == null)
        {
            DLog.LogWarning($"[Shooter] Variant '{variantPrefab.name}' has no Animator and cannot be used.");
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

        RuntimeAnimatorController shooterController = ResolveShooterAnimatorController();
        if (shooterController != null)
        {
            variantAnimator.runtimeAnimatorController = shooterController;
        }

        if (_defaultVisualAnimator != null)
        {
            variantAnimator.applyRootMotion = false;
            variantAnimator.updateMode = _defaultVisualAnimator.updateMode;
            variantAnimator.cullingMode = _defaultVisualAnimator.cullingMode;
            variantAnimator.speed = _defaultVisualAnimator.speed;
        }

        SetRenderersEnabled(_defaultRenderers, false);
        SetAnimatorsEnabled(_defaultAnimators, false);

        _activeModelVariantInstance = variantInstance;
        _activeModelVariantAnimator = variantAnimator;
        _activeModelVariantSkinnedMesh = variantInstance.GetComponentInChildren<SkinnedMeshRenderer>(true);
        shooterSkinnedMesh = _activeModelVariantSkinnedMesh != null ? _activeModelVariantSkinnedMesh : _defaultShooterSkinnedMesh;
        _animator = variantAnimator;
        DisableVisualAnimatorRootMotion();
        OverrideVisualReferences(variantAnimator, ResolveVariantHead(variantInstance.transform, variantAnimator));
        SelectedModelVariantPrefab = variantPrefab;

        _handBone = null;
        _warnedMissingHandBone = false;
        _footstepEmitterResolved = false;
        _cachedFootstepEmitter = null;

        return true;
    }

    private void RestoreDefaultVisual()
    {
        CacheDefaultVisualIfNeeded();
        DestroyActiveModelVariant();
        SetRenderersEnabled(_defaultRenderers, true);
        SetAnimatorsEnabled(_defaultAnimators, true);

        _activeModelVariantAnimator = null;
        _activeModelVariantSkinnedMesh = null;
        shooterSkinnedMesh = _defaultShooterSkinnedMesh;
        _animator = _defaultVisualAnimator;
        DisableVisualAnimatorRootMotion();
        OverrideVisualReferences(_defaultVisualAnimator, _defaultHead);
        SelectedModelVariantPrefab = null;

        _handBone = null;
        _warnedMissingHandBone = false;
        _footstepEmitterResolved = false;
        _cachedFootstepEmitter = null;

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
        _activeModelVariantSkinnedMesh = null;
    }

    private Transform ResolveModelRoot()
    {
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

    private Animator ResolveVisualAnimator()
    {
        if (_activeModelVariantAnimator != null)
        {
            return _activeModelVariantAnimator;
        }

        if (_animator != null)
        {
            return _animator;
        }

        return GetComponentInChildren<Animator>(true);
    }

    private void DisableVisualAnimatorRootMotion()
    {
        Animator visualAnimator = ResolveVisualAnimator();
        if (visualAnimator != null)
        {
            visualAnimator.applyRootMotion = false;
        }
    }

    private SkinnedMeshRenderer ResolveVisualSkinnedMeshRenderer()
    {
        if (_activeModelVariantSkinnedMesh != null)
        {
            return _activeModelVariantSkinnedMesh;
        }

        if (shooterSkinnedMesh != null)
        {
            return shooterSkinnedMesh;
        }

        return GetComponentInChildren<SkinnedMeshRenderer>(true);
    }

    private Transform ResolveVariantHead(Transform variantRoot, Animator variantAnimator)
    {
            Transform humanoidHead = variantAnimator.GetBoneTransform(HumanBodyBones.Head);
                return humanoidHead;
    }

    private static bool IsSafeVisualVariant(GameObject variantPrefab)
    {
        if (variantPrefab == null)
        {
            return false;
        }

        return variantPrefab.GetComponentInChildren<Shooter>(true) == null
               && variantPrefab.GetComponentInChildren<NPC>(true) == null
               && variantPrefab.GetComponentInChildren<CrowdNPC>(true) == null
               && variantPrefab.GetComponentInChildren<NavMeshAgent>(true) == null
               && variantPrefab.GetComponentInChildren<Rigidbody>(true) == null
               && variantPrefab.GetComponentInChildren<Collider>(true) == null;
    }

    private RuntimeAnimatorController ResolveShooterAnimatorController()
    {
        if (_cachedShooterAnimatorController != null)
        {
            return _cachedShooterAnimatorController;
        }

        _cachedShooterAnimatorController = Resources.Load<RuntimeAnimatorController>(ShooterAnimatorControllerResourcePath);
        if (_cachedShooterAnimatorController != null)
        {
            return _cachedShooterAnimatorController;
        }

        Animator rootAnimator = GetComponent<Animator>();
        return rootAnimator != null ? rootAnimator.runtimeAnimatorController : null;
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

    private void HandleAudioEmit(Vector3 position, AudioManager.SoundType soundType)
    {
        TryHearSound(position, soundType);
    }

    public static void NotifyPhoneRingHeard(Vector3 position)
    {
        if (_cachedInstance != null)
        {
            _cachedInstance.HearPhoneRing(position);
        }
    }

    private void HearPhoneRing(Vector3 position)
    {
        if (_playerKilled || _isNeutralized || _state == ShooterState.Approaching) return;
        if (IsIgnoringPlayer()) return;
        if (_playerVisible) return;

        if (hearingCooldown > 0f && Time.time - _lastHeardTime < hearingCooldown)
            return;

        _lastHeardTime = Time.time;
        _lastKnownPlayerPos = position;
        _investigatingSound = true;
        _searchTimer = 0f;

        if (debugHearing)
            DLog.Log($"[Shooter] Heard phone ring at {position} (state={_state}).");

        if (_agent != null && _agent.isOnNavMesh)
            _agent.SetDestination(position);

        TransitionTo(ShooterState.Search);
    }

    private void TryHearSound(Vector3 position, AudioManager.SoundType soundType)
    {
        if (_playerKilled || _state == ShooterState.Approaching) return;
        if (IsIgnoringPlayer()) return;
        if (_playerVisible) return;

        if (soundType != AudioManager.SoundType.Footstep && soundType != AudioManager.SoundType.FootstepRun)
            return;

        float radius = soundType == AudioManager.SoundType.FootstepRun ? hearingRunRadius : hearingWalkRadius;
        if (radius <= 0f) return;

        Vector3 toSound = position - transform.position;
        float distSqr = toSound.sqrMagnitude;
        if (hearingIgnoreSelfRadius > 0f && distSqr <= hearingIgnoreSelfRadius * hearingIgnoreSelfRadius)
            return;

        if (distSqr > radius * radius) return;

        if (hearingCooldown > 0f && Time.time - _lastHeardTime < hearingCooldown)
            return;

        _lastHeardTime = Time.time;
        HearSound(position, soundType);
    }

    private void HearSound(Vector3 position, AudioManager.SoundType soundType)
    {
        _lastKnownPlayerPos = position;
        _investigatingSound = true;
        _searchTimer = 0f;

        if (debugHearing)
            DLog.Log($"[Shooter] Heard {soundType} at {position} (state={_state}).");

        if (_agent != null && _agent.isOnNavMesh)
            _agent.SetDestination(position);

        TransitionTo(ShooterState.Search);
    }

    private void TickFootsteps()
    {
        if (!emitFootsteps || _rb == null) return;

        Vector3 horizontalVel = new Vector3(_rb.linearVelocity.x, 0f, _rb.linearVelocity.z);
        float speed = horizontalVel.magnitude;
        if (speed < footstepSpeedThreshold)
        {
            _footstepEmitTimer = 0f;
            return;
        }

        float interval = _state == ShooterState.Chase ? runFootstepInterval : walkFootstepInterval;
        if (interval <= 0f) return;

        if (debugFootsteps)
            DLog.Log($"[Shooter] Footstep: state={_state}, speed={speed:F2}, interval={interval:F2}.");

        _footstepEmitTimer += Time.deltaTime;
        if (_footstepEmitTimer >= interval)
        {
            Transform emitter = ResolveFootstepEmitter();
            Vector3 emitPos = emitter != null ? emitter.position : transform.position;
            AudioEmitter.OnAudioEmit?.Invoke(emitPos, AudioManager.SoundType.FootstepShooter);
            _footstepEmitTimer = 0f;
        }
    }

    private Transform ResolveFootstepEmitter()
    {
        if (_footstepEmitterResolved) return _cachedFootstepEmitter;

        if (footstepEmitter != null)
            _cachedFootstepEmitter = footstepEmitter;
        else
            _cachedFootstepEmitter = FindTransformByName(transform, "FootstepEmitter");

        _footstepEmitterResolved = true;
        return _cachedFootstepEmitter;
    }

    private static Transform FindTransformByName(Transform root, string transformName)
    {
        if (root == null || string.IsNullOrEmpty(transformName))
            return null;

        Transform[] children = root.GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < children.Length; i++)
        {
            Transform child = children[i];
            if (child != null && string.Equals(child.name, transformName, System.StringComparison.OrdinalIgnoreCase))
                return child;
        }

        return null;
    }

    private void TickDoorBreach()
    {
        // Breach in any active movement state. Skip while the player is in sight
        // (just shoot them) or dead, and during the silent Approaching phase.
        bool canBreach = _state != ShooterState.Approaching;
        if (!canBreach || _playerVisible || _playerKilled)
        {
            if (_breachingDoor) ResetDoorBreach();
            return;
        }

        if (_breachingDoor)
        {
            if (_breachDoor == null || _breachDoor.IsOpen)
            {
                ResetDoorBreach();
                return;
            }

            if (_agent != null)
                _agent.isStopped = true;

            _breachShotTimer += Time.deltaTime;
            if (_breachShotTimer >= Mathf.Max(0.01f, doorShotInterval))
            {
                _breachShotTimer = 0f;
                FireDoorShot();
                _breachShotsFired++;
            }

            if (_breachShotsFired >= Mathf.Max(1, doorShotsRequired))
            {
                if (_breachDoor.IsLocked)
                    _breachDoor.ToggleLock();

                if (_breachDoor.IsBarricaded)
                {
                    // Door is barricaded - breach sounds happen but door stays closed.
                    // Abandon investigation and pick a new destination.
                    if (debugDoorBreach)
                        DLog.Log($"[Shooter] Breached door '{_breachDoor.name}' but barricade holds. Moving on.");

                    if (failedBreachCooldown > 0f)
                        _failedBreachUntil[_breachDoor] = Time.time + failedBreachCooldown;

                    ResetDoorBreach();
                    _investigatingSound = false;
                    TransitionTo(ShooterState.Wander);
                    SetNewRandomDestination();
                }
                else
                {
                    _breachDoor.Toggle(gameObject);

                    if (debugDoorBreach)
                        DLog.Log($"[Shooter] Breached door '{_breachDoor.name}' after {_breachShotsFired} shots.");

                    ResetDoorBreach();

                    if (_agent != null && _agent.isOnNavMesh && _lastKnownPlayerPos != Vector3.zero)
                        _agent.SetDestination(_lastKnownPlayerPos);
                }
            }

            return;
        }

        if (doorBreachRange <= 0f || doorBreachRadius <= 0f) return;

        Vector3 origin = transform.position + Vector3.up * 0.9f;
        Vector3 dir = transform.forward;
        if (Physics.SphereCast(origin, doorBreachRadius, dir, out RaycastHit hit, doorBreachRange, ~0, QueryTriggerInteraction.Ignore))
        {
            Door door = hit.collider.GetComponentInParent<Door>();
            if (door != null && !door.IsOpen)
            {
                if (door.IsLocked || door.IsBarricaded)
                {
                    if (_failedBreachUntil.TryGetValue(door, out float until) && Time.time < until)
                    {
                        if (debugDoorBreach)
                            DLog.Log($"[Shooter] Skipping door '{door.name}' on failed-breach cooldown ({until - Time.time:F1}s left).");
                    }
                    else
                    {
                        StartDoorBreach(door);
                    }
                }
                else
                {
                    door.Toggle(gameObject);
                    if (debugDoorBreach)
                        DLog.Log($"[Shooter] Opened unlocked door '{door.name}' while investigating.");
                }
            }
        }
    }

    private void StartDoorBreach(Door door)
    {
        _breachingDoor = true;
        _breachDoor = door;
        _breachShotsFired = 0;
        _breachShotTimer = 0f;

        if (debugDoorBreach)
            DLog.Log($"[Shooter] Door ahead '{door.name}' - breaching.");

        if (_agent != null)
            _agent.isStopped = true;

        FireDoorShot();
        _breachShotsFired = 1;
    }

    private void FireDoorShot()
    {
        OnGunshotFired?.Invoke(transform.position);
        TriggerFiringAnimation(_breachDoor != null ? _breachDoor.transform : null);
    }

    private void ResetDoorBreach()
    {
        _breachingDoor = false;
        _breachDoor = null;
        _breachShotsFired = 0;
        _breachShotTimer = 0f;

        if (_agent != null)
            _agent.isStopped = false;
    }


    private void TransitionTo(ShooterState newState)
    {
        if (_state == newState) return;
        _state = newState;

        switch (newState)
        {
            case ShooterState.Search:
                _searchTimer = 0f;
                break;
            case ShooterState.Wander:
                _hasSetDestination = false;
                break;
        }
    }

    private void SetNewRandomDestination()
    {
        bool preferNearPlayer = false;
        if (usePlayerBiasedWander && _playerTransform != null && playerWanderRadius > 0f)
        {
            float elapsed = Time.time - _matchStartTime;
            if (wanderBiasAlternationDuration > 0f && elapsed <= wanderBiasAlternationDuration)
            {
                preferNearPlayer = _nextWanderNearPlayer;
                _nextWanderNearPlayer = !_nextWanderNearPlayer;
            }
            else
            {
                float t = wanderBiasRampDuration > 0f
                    ? Mathf.Clamp01(elapsed / wanderBiasRampDuration)
                    : 1f;
                float chance = Mathf.Lerp(wanderBiasStartChance, wanderBiasEndChance, t);
                preferNearPlayer = Random.value < Mathf.Clamp01(chance);
            }
        }

        const int maxAttempts = 30;
        int areaMask = _agent != null ? _agent.areaMask : NavMesh.AllAreas;
        float minDistSqr = minDistanceToNewTarget * minDistanceToNewTarget;

        if (preferNearPlayer)
        {
            Vector3 center = _playerTransform.position;
            float radius = playerWanderRadius;
            float searchRadius = Mathf.Max(1f, radius);

            for (int attempts = 0; attempts < maxAttempts; attempts++)
            {
                Vector2 rnd = Random.insideUnitCircle * radius;
                Vector3 randomPoint = new Vector3(center.x + rnd.x, center.y, center.z + rnd.y);

                if (NavMesh.SamplePosition(randomPoint, out NavMeshHit hit, searchRadius, areaMask))
                {
                    float distSqrToNew = (transform.position - hit.position).sqrMagnitude;
                    if (distSqrToNew >= minDistSqr)
                    {
                        _currentWanderTarget = hit.position;
                        _hasSetDestination   = false;
                        return;
                    }
                }
            }
        }

        Vector3 fallbackCenter = transform.position;
        float fallbackRadius = Mathf.Max(8f, playerWanderRadius);
        float fallbackSearchRadius = Mathf.Max(2f, fallbackRadius);

        for (int attempts = 0; attempts < maxAttempts; attempts++)
        {
            Vector2 rnd = Random.insideUnitCircle * fallbackRadius;
            Vector3 randomPoint = new Vector3(fallbackCenter.x + rnd.x, fallbackCenter.y, fallbackCenter.z + rnd.y);

            if (!NavMesh.SamplePosition(randomPoint, out NavMeshHit hit, fallbackSearchRadius, areaMask))
                continue;

            if ((transform.position - hit.position).sqrMagnitude < minDistSqr)
                continue;

            _currentWanderTarget = hit.position;
            _hasSetDestination = false;
            return;
        }

        if (debugWanderLog)
            DLog.LogWarning($"[Shooter {gameObject.name}] Failed to find wander point after {maxAttempts} attempts.");
    }

    private void PerformPlayerRaycast()
    {
        if (_playerTransform == null || _playerKilled) return;
        if (IsIgnoringPlayer())
        {
            HandleLostSight();
            return;
        }

        Vector3 rayOrigin       = head != null ? head.position : transform.position + Vector3.up * 1.5f;
        Vector3 toPlayer        = _playerTransform.position - rayOrigin;
        Vector3 directionToPlayer = toPlayer.normalized;
        float   distanceToPlayer  = Mathf.Sqrt(toPlayer.sqrMagnitude);
        float   rayDistance       = Mathf.Min(distanceToPlayer, raycastRange);

#if UNITY_EDITOR
        if (showDebugRay)
            Debug.DrawRay(rayOrigin, directionToPlayer * rayDistance, _playerVisible ? Color.red : Color.yellow);
#endif

        if (Physics.Raycast(rayOrigin, directionToPlayer, out RaycastHit hit, raycastRange, obstacleLayerMask))
        {
            if (hit.collider.CompareTag("Player"))
            {
                _investigatingSound = false;
                if (_breachingDoor) ResetDoorBreach();

                if (!_playerVisible)
                {
                    _playerVisible     = true;
                    _playerInSightTime = 0f;
                    _gunshotTimer      = 0f;
                    _nextGunshotInterval = gunshotInterval;

                    OnPlayerSighted?.Invoke(transform.position);

                    // Fire alert every time shooter re-acquires the player
                    OnShooterAlert?.Invoke(transform.position);

                    // Transition to Chase
                    TransitionTo(ShooterState.Chase);
                }

                _playerInSightTime += Time.deltaTime;

                _lastKnownPlayerPos = _playerTransform.position;

                if (!_pendingPlayerKill)
                {
                    BeginPlayerKillSequence();
                    return;
                }

                // If we're already in the kill sequence, skip periodic gunshots.
                if (_pendingPlayerKill) return;

                // Periodic gunshot simulation while player is in sight
                _gunshotTimer += Time.deltaTime;
                if (_gunshotTimer >= _nextGunshotInterval)
                {
                    _gunshotTimer = 0f;
                    OnGunshotFired?.Invoke(transform.position);
                    TriggerFiringAnimation(_playerTransform);
                    _nextGunshotInterval = gunshotInterval;
                }
            }
            else
            {
                HandleLostSight();
            }
        }
        else
        {
            HandleLostSight();
        }
    }

    private void HandleLostSight()
    {
        if (_playerVisible)
        {
            // Just lost sight - go to Search
            _playerVisible     = false;
            _playerInSightTime = 0f;
            _gunshotTimer = 0f;
            CancelPendingPlayerKill();
            _investigatingSound = false;
            if (_breachingDoor) ResetDoorBreach();

            if (_playerTransform != null)
                _lastKnownPlayerPos = _playerTransform.position;

            if (_agent != null && _agent.isOnNavMesh && _lastKnownPlayerPos != Vector3.zero)
            {
                _agent.isStopped = false;
                _agent.ResetPath();
                _agent.SetDestination(_lastKnownPlayerPos);
            }

            TransitionTo(ShooterState.Search);
        }
    }

    private void BeginPlayerKillSequence()
    {
        if (_pendingPlayerKill || _playerKilled) return;

        _pendingPlayerKill = true;
        _pendingPlayerKillTimer = Mathf.Max(0.01f, preKillFiringDuration);
        _playerInSightTime = 0f;

        if (_playerTransform != null)
            StartAimHold(_playerTransform, _pendingPlayerKillTimer);
        TriggerFiringAnimationInternal(false, preKillFiringDuration);
    }

    private void TickPendingPlayerKill()
    {
        if (!_pendingPlayerKill) return;

        _pendingPlayerKillTimer -= Time.deltaTime;
        if (_pendingPlayerKillTimer > 0f) return;

        _pendingPlayerKill = false;
        _pendingPlayerKillTimer = 0f;

        // Gunshot at the moment of kill
        EmitGunshotSound();
        OnGunshotFired?.Invoke(transform.position);
        KillPlayer();
    }

    private void CancelPendingPlayerKill()
    {
        if (!_pendingPlayerKill) return;

        _pendingPlayerKill = false;
        _pendingPlayerKillTimer = 0f;
        _firingPhase = FiringPhase.None;
        _firingPhaseTimer = 0f;
        _currentFiringHoldDuration = 0f;

        if (_animator != null)
            _animator.SetFloat(HashIsFiring, 0f);
    }

    private static float GetRandomInterval(float min, float max)
    {
        if (max < min)
        {
            float tmp = min;
            min = max;
            max = tmp;
        }

        min = Mathf.Max(0.01f, min);
        max = Mathf.Max(min, max);
        return Random.Range(min, max);
    }

    private void EmitNeutralizeHitSounds(ItemType hitItemType)
    {
        AudioEmitter.OnAudioEmit?.Invoke(transform.position, AudioManager.SoundType.ShooterHurt);

        switch (hitItemType)
        {
            case ItemType.FireExtinguisher:
                AudioEmitter.OnAudioEmit?.Invoke(transform.position, AudioManager.SoundType.ShooterMetalHit);
                break;

            case ItemType.Scissors:
                AudioEmitter.OnAudioEmit?.Invoke(transform.position, AudioManager.SoundType.ShooterStab);
                break;
        }
    }

    // Broadcasts shooter position on a fixed interval so CrowdManager can track the threat.
    private void TickPositionBroadcast()
    {
        _positionUpdateTimer += Time.deltaTime;
        if (_positionUpdateTimer >= positionUpdateInterval)
        {
            _positionUpdateTimer = 0f;
            OnShooterPositionUpdate?.Invoke(transform.position);
        }
    }

    // During the Active phase, periodically try to spot and shoot visible CrowdNPCs.
    // This simulates the shooter attacking bystanders, not only the player.
    private void TickNPCTargeting()
    {
        _npcShootTimer += Time.deltaTime;
        if (_npcShootTimer < _nextNpcShootInterval) return;
        _npcShootTimer = 0f;
        _nextNpcShootInterval = GetRandomInterval(npcShootIntervalMin, npcShootIntervalMax);

        if (_playerKilled)
        {
            if (debugNpcTargeting) DLog.Log("[Shooter] NPC targeting skipped: player already killed.");
            return;
        }

        string phaseLabel =GameManager.Instance.CurrentPhase.ToString();

        if (GameManager.Instance == null || GameManager.Instance.CurrentPhase != GamePhase.Active)
        {
            if (debugNpcTargeting) DLog.Log($"[Shooter] NPC targeting skipped: phase={phaseLabel}.");
            return;
        }

        if (CrowdManager.Instance == null)
        {
            if (debugNpcTargeting) DLog.Log("[Shooter] NPC targeting skipped: CrowdManager.Instance missing.");
            return;
        }

        // Find all visible NPCs within range
        var npcs = CrowdManager.Instance.CrowdNpcs;
        if (npcs == null || npcs.Count == 0)
        {
            if (debugNpcTargeting) DLog.Log("[Shooter] NPC targeting skipped: no crowd NPCs.");
            return;
        }

        if (debugNpcTargeting)
            DLog.Log($"[Shooter] NPC targeting tick: phase={phaseLabel}, state={_state}, total={npcs.Count}.");

        Vector3 rayOrigin = head != null ? head.position : transform.position + Vector3.up * 1.5f;
        float rangeSqr = npcShootRange * npcShootRange;
        int visibilityMask = npcVisibilityMask.value != 0 ? npcVisibilityMask.value : ~0;

        int inRange = 0;
        int visible = 0;
        int blocked = 0;
        int noHit = 0;
        int dying = 0;
        CrowdNPC bestTarget = null;
        float bestDistSqr = float.MaxValue;

        int count = npcs.Count;
        for (int i = 0; i < count; i++)
        {
            CrowdNPC npc = npcs[i];
            if (npc == null) continue;
            if (npc.IsDying)
            {
                dying++;
                continue;
            }

            Vector3 toNpc = npc.transform.position + Vector3.up * 1f - rayOrigin;
            float distSqr = toNpc.sqrMagnitude;
            if (distSqr > rangeSqr) continue;
            inRange++;

            bool npcTagged = npc.CompareTag("NPC") || npc.transform.root.CompareTag("NPC");
            if (!npcTagged)
            {
                if (debugNpcTargetingVerbose)
                    DLog.Log($"[Shooter] NPC skipped: {npc.name} tag={npc.tag} rootTag={npc.transform.root.tag}.");
                continue;
            }

            // Only raycast if this NPC is closer than the current best.
            if (distSqr >= bestDistSqr) continue;

            // LOS check (tag-based; treat no hit as clear)
            float dist = Mathf.Sqrt(distSqr);
            Vector3 dir = toNpc / dist;

            if (Physics.Raycast(rayOrigin, dir, out RaycastHit hit, dist, visibilityMask, QueryTriggerInteraction.Collide))
            {
                bool hitThisNpc = hit.collider.transform == npc.transform || hit.collider.transform.IsChildOf(npc.transform);
                bool hitIsNpcTag = hit.collider.CompareTag("NPC") || hit.collider.transform.root.CompareTag("NPC");

                if (hitThisNpc && hitIsNpcTag)
                {
                    visible++;
                    bestTarget = npc;
                    bestDistSqr = distSqr;
                    if (debugNpcTargetingVerbose) DLog.Log($"[Shooter] NPC visible: {npc.name}.");
                }
                else
                {
                    blocked++;
                    if (debugNpcTargetingVerbose)
                        DLog.Log($"[Shooter] NPC blocked: {npc.name} hit {hit.collider.name} (tag={hit.collider.tag}).");
                }
            }
            else
            {
                // No obstacle hit -> assume clear LOS to tagged NPC
                visible++;
                bestTarget = npc;
                bestDistSqr = distSqr;
                noHit++;
                if (debugNpcTargetingVerbose) DLog.Log($"[Shooter] NPC visible (no obstacle): {npc.name}.");
            }
        }

        if (debugNpcTargeting)
            DLog.Log($"[Shooter] NPC targeting summary: inRange={inRange}, visible={visible}, blocked={blocked}, noHit={noHit}, dying={dying}, range={npcShootRange}, mask={visibilityMask}, best={(bestTarget != null ? bestTarget.name : "none")}.");

        if (bestTarget != null)
        {
            DLog.Log($"[Shooter] Shot nearest CrowdNPC {bestTarget.name}.");
            OnGunshotFired?.Invoke(transform.position); // global panic
            TriggerFiringAnimation(bestTarget.transform);
            OnNPCShot?.Invoke(bestTarget);
        }
        else if (debugNpcTargeting)
        {
            DLog.Log("[Shooter] NPC targeting: no visible NPCs to shoot.");
        }
    }

    private void KillPlayer()
    {
        _playerKilled = true;
        DLog.Log($"[Shooter] Player killed by {gameObject.name}.");
        OnPlayerKilled?.Invoke();
    }

    // Clears all static events and cached state.
    public static void ResetStaticState()
    {
        OnShooterAlert = null;
        OnPlayerSighted = null;
        OnGunshotFired = null;
        OnShooterPositionUpdate = null;
        OnShooterNeutralized = null;
        OnPlayerKilled = null;
        OnNPCShot = null;
        OnShooterEnteredExit = null;
        SelectedModelVariantPrefab = null;
        _cachedInstance = null;
        _cachedShooterAnimatorController = null;
    }

    public void ResetShooter()
    {
        _isNeutralized      = false;
        _playerKilled        = false;
        _playerVisible       = false;
        _playerInSightTime   = 0f;
        _gunshotTimer        = 0f;
        _positionUpdateTimer = 0f;
        _npcShootTimer       = 0f;
        _nextGunshotInterval = gunshotInterval;
        _nextNpcShootInterval = GetRandomInterval(npcShootIntervalMin, npcShootIntervalMax);
        _state               = ShooterState.Approaching;
        _searchTimer         = 0f;
        _hasSetDestination   = false;
        _pendingFirstShot    = false;
        _firstShotFired      = false;
        _startedShooterMovement = false;
        _pendingFirstShotPos = Vector3.zero;
        _pendingPlayerKill   = false;
        _pendingPlayerKillTimer = 0f;
        _firingPhase         = FiringPhase.None;
        _firingPhaseTimer    = 0f;
        _currentFiringHoldDuration = 0f;
        _aimHoldTimer        = 0f;
        _aimTarget           = null;
        _footstepEmitTimer   = 0f;
        _lastHeardTime       = -999f;
        _ignorePlayerUntilTime = -1f;
        _investigatingSound  = false;
        _matchStartTime      = Time.time;
        _nextWanderNearPlayer = false;
        if (_breachingDoor) ResetDoorBreach();

        if (_animator != null)
            _animator.SetFloat(HashIsFiring, 0f);

        if (_rb != null)
        {
            _rb.isKinematic = false;
        }

        if (_agent != null)
        {
            if (!_agent.enabled)
            {
                _agent.enabled = true;
            }

            _agent.speed    = _baseSpeed;
            _agent.areaMask = NavMesh.AllAreas; // restore full navigation for next approach
            _agent.isStopped = false;
        }
    }

    private bool IsIgnoringPlayer()
    {
        return !_playerKilled
               && !_isNeutralized
               && initialPlayerIgnoreDuration > 0f
               && Time.time < _ignorePlayerUntilTime;
    }

    public bool IsPlayerVisible    => _playerVisible;
    public float PlayerInSightTime => _playerInSightTime;

    private Transform head => Head;

#if UNITY_EDITOR
    private void OnDrawGizmos()
    {
        if (showWanderTarget && _currentWanderTarget != Vector3.zero)
        {
            Gizmos.color = Color.green;
            Gizmos.DrawLine(transform.position, _currentWanderTarget);
            Gizmos.color = Color.yellow;
            Gizmos.DrawWireSphere(_currentWanderTarget, destinationReachedThreshold);
            Gizmos.color = new Color(1f, 0.5f, 0f, 0.3f);
            Gizmos.DrawWireSphere(transform.position, minDistanceToNewTarget);
        }

        // Show search target in Search state
        if (_state == ShooterState.Search && _lastKnownPlayerPos != Vector3.zero)
        {
            Gizmos.color = Color.magenta;
            Gizmos.DrawWireSphere(_lastKnownPlayerPos, 1f);
            Gizmos.DrawLine(transform.position, _lastKnownPlayerPos);
        }
    }
#endif
}
