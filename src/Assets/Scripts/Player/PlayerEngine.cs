using System;
using UnityEngine;

public class PlayerEngine : MonoBehaviour
{
    private PlayerMovement _playerMovement;
    private Eyes _eyes;
    private Interaction _interaction;
    private GroundCheck _groundCheck;
    private ServiceLocator _serviceLocator;
    private CameraSpring _cameraSpring;
    private CharacterController _controller;
    
    private bool _isGrounded = false;
    
    private bool _isOnStairs = false;
    private bool _isDeathSequenceActive = false;
    
    private float _deltaTime = 0f;
    
    private void Awake()
    {
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
        
        _serviceLocator = GetComponentInParent<ServiceLocator>();

        _serviceLocator.OnServiceLocatorInitialized += Initialize;
    }

    private void OnEnable()
    {
        Shooter.OnPlayerKilled += HandlePlayerKilled;
    }

    private void OnDisable()
    {
        Shooter.OnPlayerKilled -= HandlePlayerKilled;
    }

    private void Initialize()
    {
        if (GetComponent<ScreenFxController>() == null)
            gameObject.AddComponent<ScreenFxController>();

        _playerMovement = _serviceLocator.GetPlayerMovement();
        _interaction = _serviceLocator.GetInteraction();
        _eyes = _serviceLocator.GetEyes();
        _groundCheck = _serviceLocator.GetGroundCheck();
        _cameraSpring = _serviceLocator.GetCameraSpring();
        _controller = _playerMovement.GetComponent<CharacterController>();
    }

    private void Update()
    {
        _deltaTime = Time.deltaTime;
        bool isResultsVisible = ResultsScreen.Instance != null && ResultsScreen.Instance.IsVisible;

        if (!EnsureInitialized())
        {
            UpdateAmbient();
            return;
        }
        
        _isGrounded = _groundCheck.CheckGround();
        _isOnStairs = _groundCheck.CheckStairs();

        if (_isDeathSequenceActive)
        {
            UpdateAmbient();
            return;
        }

        if (isResultsVisible)
        {
            InputHandler.ResetLookInput();
            UpdateAmbient();
            return;
        }
        
        _playerMovement.HandlePlayerMovement(_isGrounded, _isOnStairs, _deltaTime, DialogueManager.IsDialogueActive);

        UpdateAmbient();
        
        if (DialogueManager.IsDialogueActive)
        {
            DialogueManager.HandleDialogueInput();
        }
        else
        {
            _interaction.HandlePlayerInteraction();
        }
    }
    
    private void LateUpdate()
    {
        bool isResultsVisible = ResultsScreen.Instance != null && ResultsScreen.Instance.IsVisible;

        if (!EnsureInitialized())
        {
            return;
        }

        if (isResultsVisible)
        {
            InputHandler.ResetLookInput();
            return;
        }

        if (_isDeathSequenceActive)
        {
            if (_eyes != null && _playerMovement != null)
            {
                _eyes.HandlePlayerEyes(0f, _playerMovement.MaxSpeed, true, _deltaTime);
            }

            _cameraSpring.UpdateSpring(_deltaTime);
            return;
        }

        if (DialogueManager.IsDialogueActive)
        {
            DialogueManager.UpdateDialogueCamera();
        }
        else
        {
            _eyes.HandlePlayerEyes(_playerMovement.Velocity.magnitude, _playerMovement.MaxSpeed, _isGrounded, _deltaTime);
        }
        _cameraSpring.UpdateSpring(_deltaTime);

    }

    private void HandlePlayerKilled()
    {
        _isDeathSequenceActive = true;

        if (_eyes != null)
        {
            _eyes.BeginDeathFall();
        }
    }

    private void UpdateAmbient()
    {
        if (AudioManager.Instance == null)
        {
            return;
        }

        Vector3 ambientOrigin = transform.position;
        if (_eyes != null)
        {
            var eyesHolder = _eyes.EyesHolder;
            if (eyesHolder != null)
            {
                ambientOrigin = eyesHolder.position;
            }
        }

        AudioManager.Instance.UpdateAmbient(ambientOrigin, _deltaTime);
    }

    private bool EnsureInitialized()
    {
        if (_playerMovement != null && _interaction != null && _groundCheck != null && _eyes != null && _cameraSpring != null)
        {
            return true;
        }

        if (_serviceLocator == null)
        {
            _serviceLocator = GetComponentInParent<ServiceLocator>();
            if (_serviceLocator != null)
            {
                _serviceLocator.OnServiceLocatorInitialized -= Initialize;
                _serviceLocator.OnServiceLocatorInitialized += Initialize;
            }
        }

        if (_serviceLocator != null)
        {
            Initialize();
        }

        return _playerMovement != null && _interaction != null && _groundCheck != null && _eyes != null && _cameraSpring != null;
    }
}
