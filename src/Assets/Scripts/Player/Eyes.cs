using System;
using System.Collections;
using UnityEngine;

public class Eyes : MonoBehaviour
{
    [Header("Camera Settings")]
    [SerializeField] private float sensitivity = 100f;
    [SerializeField] private float defaultFOV = 75f;
    
    [Space(10)]
    [Header("Lean Settings")]
    [SerializeField] private float sideLeanAngle = 3f;
    [SerializeField] private float forwardLeanAngle = 3f;
    [SerializeField] private float leanSpeed = 5f;
    [SerializeField] private float leanOffset = 0.1f;
    
    [Space(10)]
    [Header("Head Bob Settings")]
    [SerializeField] private float bobFrequency = 2f;
    [SerializeField] private float bobHeight = 0.1f;
    [SerializeField] private float bobSway = 0.05f;
    [SerializeField] private float bobSpeedMultiplier = 1f;
    [SerializeField] private float bobFadeSpeed = 5f;
    [SerializeField] private float breathingFadeSpeed = 5f;
    [SerializeField] private float magnitudeForMovingState = 0.5f;
    
    [Space(10)]
    [Header("Breathing Settings")]
    [SerializeField] private float breathingFrequency = 0.8f; // Slower for breathing
    [SerializeField] private float breathingHeight = 0.02f;   // Tiny vertical bob
    
    [Space(10)]
    [Header("Vertigo Settings")]
    [SerializeField] private float vertigoTimeToBuildup = 1.5f;
    [SerializeField] private float vertigoBuildupSpeed = 3f;
    [SerializeField] private float vertigoRecoverySpeed = 1f;

    [Space(10)]
    [Header("Death Fall")]
    [SerializeField] private float deathFallDuration = 0.9f;
    [SerializeField] private Vector3 deathFallPositionOffset = new Vector3(0f, -0.65f, 0.15f);
    [SerializeField] private Vector3 deathFallEulerOffset = new Vector3(72f, 0f, 18f);
    [SerializeField] private AnimationCurve deathFallCurve = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);
    
    [Space(10)]
    [Header("References")]
    [SerializeField] private Transform eyesHolder;
    [SerializeField] private Transform playerOrientation;
    [SerializeField] private Camera eyes;
    
    
    private float _currentYRotation = 0f;
    private float _currentXRotation = 0f;
    private float _currentSideLean = 0f;
    private float _currentForwardLean = 0f;

    // allow external code to disable camera rotation (e.g., during UI/tutorial)
    private bool _rotationEnabled = true;
    public bool RotationEnabled => _rotationEnabled;
    public void SetRotationEnabled(bool enabled) => _rotationEnabled = enabled;
    
    private float _bobTimer = 0f;
    private float _breathingTimer = 0f;
    private float _bobAmplitude = 0f;
    
    private float  _vertigoTimer = 0f;
    private float _targetVertigoFOV;
    
        
    private bool _isMoving = false;
    private bool _isVertigo = false;
    private bool _isDeathFalling = false;

    
    private Coroutine _vertigoCoroutine;
    private Coroutine _deathFallCoroutine;
    private float _deathFallBlend = 0f;
    
    private const float DECIMATE = 0.01f;
    
    public Transform EyesHolder => eyesHolder;


    private void Start()
    {
        _targetVertigoFOV = defaultFOV + 30f;
    }


    public void HandlePlayerEyes(float moveSpeed, float maxSpeed, bool isGrounded, float deltaTime)
    {
        UpdateEyesPosition();
        UpdateEyesRotation();

        if (_isDeathFalling)
        {
            ApplyDeathFall();
            return;
        }

        UpdateVertigoEffect(isGrounded, deltaTime);
        LeanTowardsInputDirection(moveSpeed, maxSpeed, isGrounded, deltaTime);
        UpdateHeadBob(moveSpeed, isGrounded, deltaTime);
        ApplyTransforms();
    }

    public void BeginDeathFall()
    {
        if (_isDeathFalling)
        {
            return;
        }

        _isDeathFalling = true;
        _rotationEnabled = false;
        InputHandler.ResetLookInput();

        if (_deathFallCoroutine != null)
        {
            StopCoroutine(_deathFallCoroutine);
        }

        _deathFallCoroutine = StartCoroutine(DeathFallCoroutine());
    }

    public void ResetDeathFall()
    {
        if (_deathFallCoroutine != null)
        {
            StopCoroutine(_deathFallCoroutine);
            _deathFallCoroutine = null;
        }

        _isDeathFalling = false;
        _deathFallBlend = 0f;
        _rotationEnabled = true;
        InputHandler.ResetLookInput();
        UpdateEyesPosition();
        UpdateEyesRotation();
    }

    [ContextMenu("Debug/Play Death Fall")]
    private void DebugPlayDeathFall()
    {
        if (!Application.isPlaying)
        {
            return;
        }

        BeginDeathFall();
    }

    [ContextMenu("Debug/Reset Death Fall")]
    private void DebugResetDeathFall()
    {
        if (!Application.isPlaying)
        {
            return;
        }

        ResetDeathFall();
    }
    
    // Method that handles the camera rotation
    private void UpdateEyesRotation()
    {
        // Get only the X rotation from the holder
        Vector3 holderEuler = eyesHolder.rotation.eulerAngles;
        float holderXRotation = holderEuler.x;
    
        // Calculate input-based rotation (skip when rotation is disabled)
        if (_rotationEnabled)
        {
            _currentYRotation += InputHandler.CameraInput.x * sensitivity * DECIMATE;
            _currentXRotation -= InputHandler.CameraInput.y * sensitivity * DECIMATE;
            _currentXRotation = Mathf.Clamp(_currentXRotation, -90f, 90f);
        }
        else
        {
            // ensure look input is reset while rotation is disabled so it doesn't accumulate when re-enabled
            InputHandler.ResetLookInput();
        }    
        // Combine holder's X rotation with input rotations
        float finalXRotation = holderXRotation + _currentXRotation;
    
        // Set the rotation combining holder X with input X and Y
        eyes.transform.rotation = Quaternion.Euler(finalXRotation, _currentYRotation, 0);
    
        // Player orientation only uses input Y rotation
        playerOrientation.rotation = Quaternion.Euler(0, _currentYRotation, 0);
    }
    
    private void UpdateEyesPosition()
    {
        eyes.transform.position = eyesHolder.position;
    }

    private void LeanTowardsInputDirection(float moveSpeed, float maxSpeed, bool isGrounded, float deltaTime)
    {
        Vector2 movementInput = InputHandler.MovementInput; // Still use input for direction
        bool isMoving = moveSpeed > magnitudeForMovingState; // Match UpdateHeadBob threshold

        // Calculate lean direction based on input, but scale by moveSpeed
        float speedFactor = Mathf.Clamp01(moveSpeed / maxSpeed); // Normalize to max speed (e.g., 7f from PlayerMovement)
        float targetSideLean = movementInput.x * sideLeanAngle * speedFactor;
        float targetForwardLean = movementInput.y * forwardLeanAngle * speedFactor;

        // Smoothly adjust lean based on actual speed
        if (isMoving && isGrounded)
        {
            _currentSideLean = Mathf.Lerp(_currentSideLean, targetSideLean, leanSpeed * deltaTime);
            _currentForwardLean = Mathf.Lerp(_currentForwardLean, targetForwardLean, leanSpeed * deltaTime);
        }
        else
        {
            _currentSideLean = Mathf.Lerp(_currentSideLean, 0f, leanSpeed * deltaTime);
            _currentForwardLean = Mathf.Lerp(_currentForwardLean, 0f, leanSpeed * deltaTime);
        }
    }

    private void UpdateHeadBob(float moveSpeed, bool isGrounded, float deltaTime)
    {
        bool wasMoving = _isMoving;
        _isMoving = moveSpeed > magnitudeForMovingState;
        
        if (_isMoving && isGrounded)
        {
            // Ramp up bob, fade out breathing
            _bobTimer += Time.deltaTime * bobFrequency * (moveSpeed * bobSpeedMultiplier);
            _bobAmplitude = Mathf.Lerp(_bobAmplitude, 1f, deltaTime * breathingFadeSpeed);
        }
        else
        {
            // Fade bob to 0, ease into breathing
            _bobTimer += Time.deltaTime * bobFrequency * bobSpeedMultiplier * 0.5f; // Slow cycle when stopping
            _bobAmplitude = Mathf.Lerp(_bobAmplitude, 0f, deltaTime * bobFadeSpeed);

            if (_bobAmplitude < magnitudeForMovingState) // Start breathing as bob fades
            {
                _breathingTimer += Time.deltaTime * breathingFrequency;
                if (_bobAmplitude < 0.01f)
                    _bobAmplitude = 0f; // Lock to 0 when fully faded
            }
        }
    }

    private void ApplyTransforms()
    {
        // Apply lean (incremental)
        eyes.transform.Rotate(_currentForwardLean, 0f, -_currentSideLean);
        Vector3 leanOffsetVector = (eyes.transform.right * (_currentSideLean / sideLeanAngle) +
                                    eyes.transform.forward * (_currentForwardLean / forwardLeanAngle)) * leanOffset;

        // Apply blended bob and breathing
        float bobCycle = Mathf.Sin(_bobTimer);
        float breathingCycle = Mathf.Sin(_breathingTimer);

        // Blend movement bob and breathing
        float moveBobHeight = bobCycle * bobHeight * _bobAmplitude;
        float breathingBobHeight = breathingCycle * breathingHeight * (1f - _bobAmplitude); // Breathing fades as bob ramps up
        Vector3 bobOffset = Vector3.up * (moveBobHeight + breathingBobHeight);

        if (bobSway > 0f && _bobAmplitude > 0.01f)
            bobOffset += eyes.transform.right * (Mathf.Cos(_bobTimer) * bobSway * _bobAmplitude);

        eyes.transform.localPosition += leanOffsetVector + bobOffset;
    }

    private void ApplyDeathFall()
    {
        Quaternion deathRotation = Quaternion.Euler(
            deathFallEulerOffset.x * _deathFallBlend,
            deathFallEulerOffset.y * _deathFallBlend,
            deathFallEulerOffset.z * _deathFallBlend);

        eyes.transform.rotation = eyes.transform.rotation * deathRotation;

        Transform basis = eyesHolder != null ? eyesHolder : transform;
        Vector3 deathOffset = basis.TransformDirection(deathFallPositionOffset * _deathFallBlend);
        eyes.transform.position += deathOffset;
    }

    private void UpdateVertigoEffect(bool isGrounded, float deltaTime)
    {
        if (!isGrounded)
        {
            _vertigoTimer += deltaTime;

            if (_vertigoTimer >= vertigoTimeToBuildup && !_isVertigo)
            {
                DLog.Log("Vertigo");
                _isVertigo = true;
                _vertigoCoroutine = StartCoroutine(VertigoAnimation(defaultFOV, _targetVertigoFOV, vertigoBuildupSpeed));
            }
        }
        else
        {
            _vertigoTimer = 0f;

            // Only start recovery if we were actually in vertigo and FOV isn't already at default
            if (_isVertigo || (_vertigoCoroutine != null))
            {
                _isVertigo = false;
                if (_vertigoCoroutine != null)
                {
                    StopCoroutine(_vertigoCoroutine);
                }
                // Only start recovery coroutine if FOV is not already at default
                if (Mathf.Abs(eyes.fieldOfView - defaultFOV) > 0.01f)
                {
                    _vertigoCoroutine = StartCoroutine(VertigoAnimation(eyes.fieldOfView, defaultFOV, vertigoRecoverySpeed));
                }
                else
                {
                    _vertigoCoroutine = null;
                }
            }
        }
    }

    public void MoveEyesTowardsInteraction()
    {
        InputHandler.ResetLookInput();
        
        // Use Head transform if assigned, otherwise fall back to NPC center with offset
        Vector3 targetPosition;
        if (DialogueManager.InteractionNpc.Head != null)
        {
            targetPosition = DialogueManager.InteractionNpc.Head.position;
        }
        else
        {
            // Fallback: aim at NPC position + height offset (approximate head height)
            targetPosition = DialogueManager.InteractionNpc.transform.position + Vector3.up * 1.6f;
            DLog.LogWarning($"NPC {DialogueManager.InteractionNpc.name} has no Head transform assigned. Using fallback position.");
        }
        
        Vector3 direction = targetPosition - eyes.transform.position;
        Quaternion rotation = Quaternion.LookRotation(direction);
        eyes.transform.rotation = rotation;
        playerOrientation.rotation = rotation;
    }

    private IEnumerator VertigoAnimation(float currentFOV, float targetFOV, float vertigoTimer)
    {
        float elapsedTime = 0f;
        float initialFOV = currentFOV;

        while (elapsedTime < vertigoTimer)
        {
            float t = Mathf.Clamp01(elapsedTime / vertigoTimer);
            eyes.fieldOfView = Mathf.Lerp(initialFOV, targetFOV, t);
        
            elapsedTime += Time.deltaTime;

            yield return null;
        }
    
        _vertigoCoroutine = null;
        eyes.fieldOfView = targetFOV;
    }

    private IEnumerator DeathFallCoroutine()
    {
        float duration = Mathf.Max(0.01f, deathFallDuration);
        float elapsed = 0f;

        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float normalizedTime = Mathf.Clamp01(elapsed / duration);
            _deathFallBlend = deathFallCurve != null && deathFallCurve.length > 0
                ? deathFallCurve.Evaluate(normalizedTime)
                : normalizedTime;
            yield return null;
        }

        _deathFallBlend = deathFallCurve != null && deathFallCurve.length > 0
            ? deathFallCurve.Evaluate(1f)
            : 1f;
        _deathFallCoroutine = null;
    }
}
