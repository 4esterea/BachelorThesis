using System;
using UnityEngine;

public class PlayerMovement : MonoBehaviour
{
    [Header("Movement Settings")] [SerializeField]
    private float movementSpeed = 7f;

    [SerializeField] private float groundAcceleration = 15f;
    [SerializeField] private float groundDeceleration = 10f;

    [Space(10)] [Header("Crouch Settings")] [SerializeField]
    private float crouchHeight = 0.875f;

    [SerializeField] private float standingHeight = 2f;
    [SerializeField] private float crouchSpeed = 10f;
    [SerializeField] private float crouchMovementMultiplier = 0.5f;

    [Space(10)] [Header("Stand-Up Check")] [SerializeField]
    private float headClearanceHeight = 0.05f;

    [Space(10)] [Header("Dynamic Crouch Settings")] [SerializeField]
    private float minCrouchHeight = 0.5f;

    [SerializeField] private float dynamicCrouchCheckDistance = 0.5f;
    [SerializeField] private float dynamicCrouchSpeed = 12f;
    [SerializeField] private float dynamicCrouchMargin = 0.05f;
    [SerializeField] private float crouchHeightThreshold = 0.05f;

    [Space(10)] [Header("Height-Based Speed")] [SerializeField]
    private bool useHeightBasedSpeed = true;

    [SerializeField] private float minCrouchSpeedMultiplier = 0.2f;

    [Space(10)] [Header("Sprint")] [SerializeField]
    private float sprintSpeedMultiplier = 1.6f;

    [Space(10)] [Header("Footsteps")] [SerializeField]
    private float walkFootstepInterval = 0.6f;

    [SerializeField] private float runFootstepInterval = 0.4f;
    [SerializeField] private bool debugFootsteps = false;

    [Space(10)] [Header("Jump & Air Control")] [SerializeField]
    private float jumpForce = 7f;

    [SerializeField] private float gravity = 20f;
    [SerializeField] private float airControl = 5f;

    [Space(10)] [Header("Slope Stick")] [SerializeField]
    private float pushdownStrength = 5f;

    [Space(10)] [Header("References")] [SerializeField]
    private Transform playerOrientation;

    [Header("Crowd Push")]
    [SerializeField] private float crowdPushStrength = 2f;
    [SerializeField] private float crowdPushDecay = 8f;

    private float _footstepEmitTimer = 0f;
    [SerializeField] private float footstepSpeedThreshold = 0.5f;

    private CharacterController _controller;
    private ServiceLocator _serviceLocator;
    private Eyes _eyes;

    private Vector3 _desiredMovement;
    private Vector3 _verticalVelocity;
    private Vector3 _crowdPushVelocity;

    private float _acceleration = 15f;
    private float _deceleration = 10f;

    // Crouching related variables
    private bool _isCrouching = false;
    private float _targetHeight;
    private float _currentMovementMultiplier = 1f;
    private float _eyeHeightRatio = 0.9f;
    private Vector3 _eyesOriginalLocalPosition;
    private Vector3 _originalCenter;
    private LayerMask _standObstacleLayerMask;

    public Vector3 Velocity => _controller != null ? _controller.velocity : Vector3.zero;
    public float MaxSpeed => movementSpeed;
    public bool IsJumping { get; private set; }

    // Cached footstep emitter (avoid per-step GameObject.Find)
    private Transform _cachedFootstepEmitter;
    private bool _footstepEmitterResolved;

#if UNITY_EDITOR
    private RaycastHit gizmoHit;
    private Vector3 gizmoOrigin;
    private float gizmoRadius = 0.6f;
    private float gizmoDist = 1.2f;
#endif

    [Space(10)] [Header("Dynamic Crouch Gizmos")] [SerializeField]
    private bool showDynamicCrouchGizmos = false;

    // Cached ray data for gizmo visualization (populated each frame in CheckForDynamicCrouch)
    private struct CrouchRayDebug
    {
        public Vector3 origin;
        public float castLength;
        public bool didHit;
        public float hitDistance;
        public bool isLimiting; // the ray that currently dictates dynamicHeight
    }
    private CrouchRayDebug[] _crouchRayDebug = new CrouchRayDebug[9]; // 8 circle + 1 center
    private bool _crouchGizmoDataValid = false;

    #region Initialization

    private void Awake()
    {
        _serviceLocator = GetComponentInParent<ServiceLocator>();

        if (_serviceLocator != null)
            _serviceLocator.OnServiceLocatorInitialized += Initialize;
    }

    private void Initialize()
    {
        if (_controller == null)
            _controller = GetComponent<CharacterController>();

        if (_serviceLocator == null)
            _serviceLocator = GetComponentInParent<ServiceLocator>();

        if (_serviceLocator != null)
            _eyes = _serviceLocator.GetEyes();

        if (playerOrientation == null)
            playerOrientation = _eyes != null && _eyes.EyesHolder != null ? _eyes.EyesHolder : transform;

        if (_controller == null)
            return;

        _originalCenter = _controller.center;
        _targetHeight = _controller.height;
        _standObstacleLayerMask = ~(1 << LayerMask.NameToLayer("Player"));

        if (_eyes.EyesHolder != null)
        {
            _eyesOriginalLocalPosition = _eyes.EyesHolder.localPosition;
            SetupInitialEyePosition();
        }
    }

    private void SetupInitialEyePosition()
    {
        if (_eyes.EyesHolder != null)
        {
            // Set the initial eye position based on standing height
            Vector3 initialEyePosition = new Vector3(
                _eyesOriginalLocalPosition.x,
                CalculateEyePositionY(standingHeight),
                _eyesOriginalLocalPosition.z
            );

            _eyes.EyesHolder.localPosition = initialEyePosition;
        }
    }

    #endregion


    public void HandlePlayerMovement(bool isGrounded, bool isOnStairs, float deltaTime, bool isDialogueActive)
    {
        if (!EnsureInitialized())
            return;

        if (!isDialogueActive)
        {
            HandleJump(isGrounded, isOnStairs, deltaTime);
        }
        HandleCrouch(isGrounded);
        UpdatePlayerGravity(isGrounded, isOnStairs, deltaTime);
        UpdatePlayerMovement(deltaTime, isGrounded);
        UpdatePlayerRotation();
        UpdatePlayerHeight(deltaTime);

#if UNITY_EDITOR
        gizmoOrigin = transform.position + Vector3.up * 0.1f;
        Physics.SphereCast(gizmoOrigin, gizmoRadius, Vector3.down, out gizmoHit, gizmoDist);
#endif
    }

    #region Crouch


    private void HandleCrouch(bool isGrounded)
    {
        if (isGrounded)
        {
            // Input wants to crouch
            bool shouldCrouch = InputHandler.IsCrouching;

            // If trying to stand up, check if we can
            if (_isCrouching && !shouldCrouch)
            {
                shouldCrouch = !CanStandUp();
            }

            // Only update if the state is changing
            if (_isCrouching != shouldCrouch)
            {
                _isCrouching = shouldCrouch;

                if (_isCrouching)
                {
                    _targetHeight = crouchHeight;
                    _currentMovementMultiplier = crouchMovementMultiplier;
                }
                else
                {
                    _targetHeight = standingHeight;
                    _currentMovementMultiplier = 1f;
                }
            }

            if (_isCrouching)
            {
                bool isNearTargetHeight = Mathf.Abs(_controller.height - _targetHeight) < crouchHeightThreshold;
                bool isAlreadyDynamicCrouching = _targetHeight < crouchHeight - 0.01f;

                if (isNearTargetHeight || isAlreadyDynamicCrouching)
                {
                    CheckForDynamicCrouch();
                }
            }
        }
    }

    private void CheckForDynamicCrouch()
    {
        // Start with our normal crouch height as target
        float dynamicHeight = crouchHeight;

        // Position to start casting from (feet position)
        Vector3 feetPosition = transform.position - new Vector3(0, _controller.height / 2f - _controller.center.y, 0);

        // Check in multiple directions around the player
        int rayCount = 8;
        float checkRadius = _controller.radius * 2f;
        float castLength = crouchHeight + dynamicCrouchCheckDistance;

        int limitingIndex = -1;

        for (int i = 0; i < rayCount; i++)
        {
            // Calculate direction in a circle
            float angle = i * (360f / rayCount);
            Vector3 direction = Quaternion.Euler(0, angle, 0) * Vector3.forward;

            // Position offset based on radius
            Vector3 offsetPosition = feetPosition + direction * checkRadius;

            bool didHit = Physics.Raycast(offsetPosition, Vector3.up, out RaycastHit hit,
                castLength, _standObstacleLayerMask);

            _crouchRayDebug[i].origin = offsetPosition;
            _crouchRayDebug[i].castLength = castLength;
            _crouchRayDebug[i].didHit = didHit;
            _crouchRayDebug[i].hitDistance = didHit ? hit.distance : 0f;
            _crouchRayDebug[i].isLimiting = false;

            if (didHit)
            {
                // Calculate how tall we can be under this obstacle (with a buffer)
                float availableHeight = hit.distance - dynamicCrouchMargin;

                // Update dynamic height to the lowest obstacle found
                if (availableHeight < dynamicHeight)
                {
                    dynamicHeight = availableHeight;
                    limitingIndex = i;
                }
            }
        }

        // Also check directly above the player (center)
        bool centerDidHit = Physics.Raycast(feetPosition, Vector3.up, out RaycastHit centerHit,
            castLength, _standObstacleLayerMask);

        _crouchRayDebug[8].origin = feetPosition;
        _crouchRayDebug[8].castLength = castLength;
        _crouchRayDebug[8].didHit = centerDidHit;
        _crouchRayDebug[8].hitDistance = centerDidHit ? centerHit.distance : 0f;
        _crouchRayDebug[8].isLimiting = false;

        if (centerDidHit)
        {
            float centerAvailableHeight = centerHit.distance - dynamicCrouchMargin;
            if (centerAvailableHeight < dynamicHeight)
            {
                dynamicHeight = centerAvailableHeight;
                limitingIndex = 8;
            }
        }

        if (limitingIndex >= 0)
            _crouchRayDebug[limitingIndex].isLimiting = true;

        _crouchGizmoDataValid = true;

        // Clamp the height between minimum crouch height and normal crouch height
        dynamicHeight = Mathf.Clamp(dynamicHeight, minCrouchHeight, crouchHeight);

        // Update target height to the dynamically calculated value
        _targetHeight = dynamicHeight;
    }


    private bool CanStandUp()
    {
        // The height we need to check (difference between stand and crouch + safety margin)
        float requiredClearance = (standingHeight - crouchHeight) + headClearanceHeight;

        // Create two points for the capsulecast (bottom and top of where we need to check)
        Vector3 point1 = transform.position + _controller.center;
        Vector3 point2 = point1 + Vector3.up * requiredClearance;

        // Use a slightly smaller radius than the controller to prevent false positives from walls
        float capsuleRadius = _controller.radius * 0.9f;

#if UNITY_EDITOR
        // Visualize the capsule for debugging
        Debug.DrawLine(point1, point2, Color.yellow, 0.1f);
        Debug.DrawRay(point1 + Vector3.left * capsuleRadius, Vector3.up * requiredClearance, Color.yellow, 0.1f);
        Debug.DrawRay(point1 + Vector3.right * capsuleRadius, Vector3.up * requiredClearance, Color.yellow, 0.1f);
        Debug.DrawRay(point1 + Vector3.forward * capsuleRadius, Vector3.up * requiredClearance, Color.yellow, 0.1f);
        Debug.DrawRay(point1 + Vector3.back * capsuleRadius, Vector3.up * requiredClearance, Color.yellow, 0.1f);
#endif

        // Check if there's enough clearance using a capsulecast with the custom mask that excludes Player
        return !Physics.CheckCapsule(
            point1,
            point2,
            capsuleRadius,
            _standObstacleLayerMask,
            QueryTriggerInteraction.Ignore
        );
    }


    private void UpdatePlayerHeight(float deltaTime)
    {
        if (Mathf.Abs(_controller.height - _targetHeight) > 0.01f)
        {
            // Use dynamic crouch speed when automatically adjusting to fit under obstacles
            float speedToUse = _isCrouching && _targetHeight < crouchHeight ? dynamicCrouchSpeed : crouchSpeed;

            // Smoothly interpolate between current height and target height
            float newHeight = Mathf.Lerp(_controller.height, _targetHeight, speedToUse * deltaTime);
            newHeight = Mathf.Max(newHeight, minCrouchHeight);

            // Calculate the new center dynamically based on height
            float heightDifference = standingHeight - newHeight;
            Vector3 newCenter = _originalCenter;
            newCenter.y -= heightDifference * 0.5f;

            // Update the controller's height and center
            _controller.height = newHeight;
            _controller.center = newCenter;

            // Update movement speed based on crouch height
            if (_isCrouching && useHeightBasedSpeed)
            {
                UpdateCrouchSpeedBasedOnHeight(newHeight);
            }

            // Update eye position using the calculation function
            if (_eyes.EyesHolder)
            {
                Vector3 targetEyesPosition = new Vector3(
                    _eyesOriginalLocalPosition.x,
                    CalculateEyePositionY(newHeight),
                    _eyesOriginalLocalPosition.z
                );

                // Faster camera movement for better responsiveness
                float eyeSpeed = speedToUse * 2.5f;
                _eyes.EyesHolder.localPosition = Vector3.Lerp(
                    _eyes.EyesHolder.localPosition,
                    targetEyesPosition,
                    eyeSpeed * deltaTime);
            }
        }
    }


    private void UpdateCrouchSpeedBasedOnHeight(float currentHeight)
    {
        if (useHeightBasedSpeed)
        {
            // Normalize height between 0 and 1 (min crouch height to standing height)
            float heightRatio = Mathf.InverseLerp(minCrouchHeight, crouchHeight, currentHeight);

            // Linear interpolation between min multiplier and crouch multiplier
            float multiplier = Mathf.Lerp(minCrouchSpeedMultiplier, crouchMovementMultiplier, heightRatio);

            // Apply multiplier
            _currentMovementMultiplier = multiplier;
        }
    }


    private float CalculateEyePositionY(float height)
    {
        // Calculate eye height as percentage of total character height from the bottom
        float eyeHeight = height * _eyeHeightRatio;
        float bottomOffset = -height / 2 + _controller.center.y;
        float positionFromCenter = eyeHeight + bottomOffset;

        return positionFromCenter;
    }

    #endregion

    private void UpdatePlayerMovement(float deltaTime, bool isGrounded)
    {
        // Apply movement multiplier directly to the input, not to movementSpeed
        Vector2 movementInput = InputHandler.MovementInput;

        // Calculate the desired movement direction
        float currentMaxSpeed = movementSpeed * _currentMovementMultiplier;
        // Do not allow sprinting while crouching
        if (InputHandler.IsSprinting && movementInput.magnitude > 0.1f && !_isCrouching)
        {
            currentMaxSpeed *= sprintSpeedMultiplier;
        }

        Vector3 moveDirection = playerOrientation.forward * movementInput.y + playerOrientation.right * movementInput.x;
        moveDirection = moveDirection.normalized * currentMaxSpeed;

        if (moveDirection != Vector3.zero)
        {
            // Apply drag to the desired movement
            _desiredMovement = Vector3.Lerp(_desiredMovement, moveDirection, _acceleration * deltaTime);
        }
        else
        {
            _desiredMovement = Vector3.Lerp(_desiredMovement, moveDirection, _deceleration * deltaTime);
        }

        // Keep the vertical velocity separate from the horizontal movement
        Vector3 finalMovement = new Vector3(_desiredMovement.x, _verticalVelocity.y, _desiredMovement.z);

        // Apply crowd push (accumulated from OnControllerColliderHit)
        finalMovement.x += _crowdPushVelocity.x;
        finalMovement.z += _crowdPushVelocity.z;
        _crowdPushVelocity = Vector3.Lerp(_crowdPushVelocity, Vector3.zero, crowdPushDecay * deltaTime);

        if (!IsJumping)
        {
            float sphereRadius = _controller.radius * 0.95f;
            float castDist = 1.2f; 
            Vector3 origin = transform.position + Vector3.up * 0.1f; 

            if (Physics.SphereCast(origin, sphereRadius, Vector3.down, out RaycastHit hit, castDist))
            {
                float slopeAngle = Vector3.Angle(hit.normal, Vector3.up);
                // DLog.Log($"raycast slopeAngle:{slopeAngle} normal:{hit.normal}");
                if (slopeAngle > 0f && slopeAngle < _controller.slopeLimit && !isGrounded)
                {
                    Vector3 pushDown = -hit.normal * (pushdownStrength * Time.deltaTime);
                    // DLog.Log("pushDown:" + pushDown);
                    finalMovement += pushDown;
                }
            }
        }

        // Footstep handling: emit footstep event while moving on the ground
        // Only emit footsteps when player actively provides movement input (avoids constant steps when standing)
        bool isMovingInput = movementInput.magnitude > 0.1f;

        if (isGrounded && !IsJumping && isMovingInput)
        {
            if (_isCrouching)
            {
                _footstepEmitTimer = 0f;
                _controller.Move(finalMovement * deltaTime);
                return;
            }

            // Choose constant interval depending on state: crouch, sprint, walk
            float interval = walkFootstepInterval;
            AudioManager.SoundType footstepType = AudioManager.SoundType.Footstep;
            if (InputHandler.IsSprinting)
            {
                interval = runFootstepInterval;
                footstepType = AudioManager.SoundType.FootstepRun;
            }

            if (debugFootsteps)
                DLog.Log($"Footstep: selectedInterval={interval:F2}, movingInput={movementInput.magnitude:F2}, isCrouching={_isCrouching}, isSprinting={InputHandler.IsSprinting}, type={footstepType}");

            _footstepEmitTimer += deltaTime;
            if (_footstepEmitTimer >= interval)
            {
                // Resolve FootstepEmitter once (avoid per-step O(n) scene scan)
                if (!_footstepEmitterResolved)
                {
                    var emitterObj = GameObject.Find("FootstepEmitter");
                    if (emitterObj != null)
                        _cachedFootstepEmitter = emitterObj.transform;
                    _footstepEmitterResolved = true;
                }

                Vector3 emitPos = _cachedFootstepEmitter != null ? _cachedFootstepEmitter.position : transform.position;
                AudioEmitter.OnAudioEmit?.Invoke(emitPos, footstepType);

                _footstepEmitTimer = 0f;
            }
        }
        else
        {
            _footstepEmitTimer = 0f;
        }

        _controller.Move(finalMovement * deltaTime);
    }

    // Called by Unity when CharacterController.Move() collides with a solid collider.
    // Accumulates push velocity from crowd NPCs.
    private void OnControllerColliderHit(ControllerColliderHit hit)
    {
        // Only react to CrowdNPC collisions (TryGetComponent avoids null-alloc)
        if (!hit.gameObject.TryGetComponent<CrowdNPC>(out _)) return;

        // Push direction: from NPC toward player (horizontal only)
        Vector3 pushDir = hit.point - hit.transform.position;
        pushDir.y = 0f;

        if (pushDir.sqrMagnitude < 0.001f) return;

        pushDir.Normalize();
        _crowdPushVelocity += pushDir * crowdPushStrength;
    }


    private void HandleJump(bool isGrounded, bool isOnStairs, float deltaTime)
    {
        // Track if we're currently in a jump
        if (!isGrounded && _verticalVelocity.y > 0)
        {
            IsJumping = true;
        }
        else if (isGrounded && !isOnStairs)
        {
            IsJumping = false;
        }

        // Handle jump input
        if ((isGrounded || isOnStairs) && InputHandler.IsTryingToJump())
        {
            _verticalVelocity.y = jumpForce;
            IsJumping = true;

            // Apply horizontal boost in movement direction
            Vector2 movementInput = InputHandler.MovementInput;
            if (movementInput.magnitude > 0.1f)
            {
                Vector3 jumpDirection = playerOrientation.forward * movementInput.y +
                                        playerOrientation.right * movementInput.x;
                jumpDirection = jumpDirection.normalized;

                float jumpBoost = 1.3f;
                _desiredMovement += jumpDirection * jumpBoost;
            }

            // Emit jump sound (AudioManager will handle clip selection)
            try
            {
                AudioEmitter.OnAudioEmit?.Invoke(transform.position, AudioManager.SoundType.Jump);
            }
            catch (System.Exception)
            {
                // ignore if audio subsystem missing
            }
         }
    }


    private void UpdatePlayerGravity(bool isGrounded, bool isOnStairs, float deltaTime)
    {
        if (isGrounded && !isOnStairs)
        {
            // Only reset vertical velocity if we're not jumping
            if (_verticalVelocity.y < 0)
            {
                _verticalVelocity.y = 0f;
                IsJumping = false;
            }

            _acceleration = groundAcceleration;
            _deceleration = groundDeceleration;
        }
        else if (isOnStairs)
        {
            // Keep jumping state when on stairs but not actively jumping
            if (_verticalVelocity.y < 0)
            {
                _verticalVelocity.y = -10f;

                // Only set IsJumping to false if we're not actually jumping
                // This prevents the jump camera effect from ending prematurely
                if (IsJumping && _verticalVelocity.y <= -2f)
                {
                    IsJumping = false;
                }
            }

            _acceleration = groundAcceleration;
            _deceleration = groundDeceleration;
        }
        else
        {
            _verticalVelocity.y -= gravity * deltaTime;

            // If we're falling fast enough, we're no longer jumping
            if (IsJumping && _verticalVelocity.y < -5f)
            {
                IsJumping = false;
            }

            _acceleration = airControl;
            _deceleration = airControl;
        }
    }


    private void UpdatePlayerRotation()
    {
        if (playerOrientation == null)
            return;

        transform.rotation = Quaternion.Euler(0, playerOrientation.eulerAngles.y, 0);
    }

    private bool EnsureInitialized()
    {
        if (_controller != null && playerOrientation != null)
            return true;

        Initialize();
        return _controller != null && playerOrientation != null;
    }


#if UNITY_EDITOR
    void OnDrawGizmos()
    {
        Gizmos.color = Color.yellow;
        Gizmos.DrawLine(gizmoOrigin, gizmoOrigin + Vector3.down * gizmoDist);
        Gizmos.DrawWireSphere(gizmoOrigin, gizmoRadius);

        if (gizmoHit.collider != null)
        {
            Gizmos.color = Color.red;
            Gizmos.DrawSphere(gizmoHit.point, 0.07f);

            Gizmos.color = Color.cyan;
            Gizmos.DrawLine(gizmoHit.point, gizmoHit.point + gizmoHit.normal * 0.5f);
        }

        if (showDynamicCrouchGizmos && _crouchGizmoDataValid && _crouchRayDebug != null)
        {
            for (int i = 0; i < _crouchRayDebug.Length; i++)
            {
                var data = _crouchRayDebug[i];
                if (data.castLength <= 0f) continue;

                Vector3 origin = data.origin;

                if (data.didHit)
                {
                    // Red for the ray that currently dictates crouch height, yellow for other hits
                    Color hitColor = data.isLimiting ? Color.red : new Color(1f, 0.75f, 0f); // orange-yellow
                    Vector3 hitPoint = origin + Vector3.up * data.hitDistance;

                    // Segment up to the hit (colored) + remainder (faint) so you can see full cast length
                    Gizmos.color = hitColor;
                    Gizmos.DrawLine(origin, hitPoint);
                    Gizmos.DrawSphere(hitPoint, 0.04f);

                    Gizmos.color = new Color(hitColor.r, hitColor.g, hitColor.b, 0.25f);
                    Gizmos.DrawLine(hitPoint, origin + Vector3.up * data.castLength);
                }
                else
                {
                    // Green - ray is clear, no obstacle within cast length
                    Gizmos.color = Color.green;
                    Gizmos.DrawLine(origin, origin + Vector3.up * data.castLength);
                }

                // Small marker at the origin (blue for center ray, white for circle rays)
                Gizmos.color = (i == 8) ? Color.cyan : Color.white;
                Gizmos.DrawSphere(origin, 0.025f);
            }
        }
    }
#endif
}
