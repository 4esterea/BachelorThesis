using UnityEngine;
using UnityEngine.InputSystem;

public static class InputHandler
{
    private static InputActions inputActions;
    
    public static Vector2 MovementInput { get; private set; }
    
    public static Vector2 CameraInput { get; private set; }
    
    public static bool IsCrouching { get; private set; }
    public static bool IsSprinting { get; private set; }
    
    public static bool InteractionInput { get; private set; }
    
    public static bool JumpInput { get; private set; }
    
    public static bool DropItemInput { get; private set; }
    
    public static bool LeftMouseButton { get; private set; }

    // Fired once when LMB is pressed. Subscribe to react to use-item actions without polling.
    public static event System.Action OnUseItem;

    // Fired once when Escape is pressed. Used for pause menu toggle.
    public static event System.Action OnPauseToggled;

    // PRIVATE METHODS

    private static void OnMovePerformed(InputAction.CallbackContext context)
    {
        MovementInput = context.ReadValue<Vector2>();
        
        // Raise tutorial events for individual WASD keys
        if (MovementInput.y > 0.5f)
            TutorialUIHandler.RaiseGlobalEvent("KeyW");
        if (MovementInput.x < -0.5f)
            TutorialUIHandler.RaiseGlobalEvent("KeyA");
        if (MovementInput.y < -0.5f)
            TutorialUIHandler.RaiseGlobalEvent("KeyS");
        if (MovementInput.x > 0.5f)
            TutorialUIHandler.RaiseGlobalEvent("KeyD");
    }
    
    private static void OnMoveCanceled(InputAction.CallbackContext context)
    {
        MovementInput = Vector2.zero;
    }
    
    private static void OnLookPerformed(InputAction.CallbackContext context)
    {
        CameraInput = context.ReadValue<Vector2>();
    }

    private static void OnLookCanceled(InputAction.CallbackContext context)
    {
        CameraInput = Vector2.zero;
    }
    
    private static void OnInteractionPerformed(InputAction.CallbackContext context)
    {
        InteractionInput = true;
        TutorialUIHandler.RaiseGlobalEvent("KeyInteract");
    }
    
    private static void OnInteractionCanceled(InputAction.CallbackContext context)
    {
        InteractionInput = false;
    }
    
    private static void OnJumpPerformed(InputAction.CallbackContext context)
    {
        JumpInput = true;
        TutorialUIHandler.RaiseGlobalEvent("KeyJump");
    }
    
    private static void OnJumpCanceled(InputAction.CallbackContext context)
    {
        JumpInput = false;
    }
    
    private static void OnCrouchPerformed(InputAction.CallbackContext context)
    {
        IsCrouching = true;
        TutorialUIHandler.RaiseGlobalEvent("KeyCrouch");
    }
    
    private static void OnCrouchCanceled(InputAction.CallbackContext context)
    {
        IsCrouching = false;
    }

    private static void OnSprintPerformed(InputAction.CallbackContext context)
    {
        IsSprinting = true;
        TutorialUIHandler.RaiseGlobalEvent("KeySprint");
    }

    private static void OnSprintCanceled(InputAction.CallbackContext context)
    {
        IsSprinting = false;
    }

    private static void OnDropPerformed(InputAction.CallbackContext context)
    {
        DropItemInput = true;
        TutorialUIHandler.RaiseGlobalEvent("KeyDrop");
    }
    
    private static void OnLeftMousePerformed(InputAction.CallbackContext context)
    {
        LeftMouseButton = true;
        OnUseItem?.Invoke();
    }
    
    private static void OnLeftMouseCanceled(InputAction.CallbackContext context)
    {
        LeftMouseButton = false;
    }

    private static void OnEscapePerformed(InputAction.CallbackContext context)
    {
        if (context.performed)
        {
            OnPauseToggled?.Invoke();
        }
    }

    private static void OnTabPerformed(InputAction.CallbackContext context)
    {
        // Toggle the Tasks UI when Tab is pressed
        if (context.performed)
        {
            DLog.Log("InputHandler: Tab pressed, toggling tasks UI");
            // TaskManager may not be initialized yet; safely call if available
            if (TaskManager.Instance != null)
            {
                TaskManager.Instance.ToggleTasksUI();
            }
        }
    }
    
    
    
    public static void Initialize()
    {
        DLog.Log("InputHandler: Initialize called");
        
        // Dispose previous InputActions to prevent leaked callbacks on scene reload
        if (inputActions != null)
        {
            Uninitialize();
            inputActions.Dispose();
            inputActions = null;
        }
        
        // Reset all static input state
        MovementInput   = Vector2.zero;
        CameraInput     = Vector2.zero;
        IsCrouching     = false;
        IsSprinting     = false;
        InteractionInput = false;
        JumpInput       = false;
        DropItemInput   = false;
        LeftMouseButton = false;
        OnUseItem       = null;   // clear event subscriptions on scene reload
        OnPauseToggled  = null;

        inputActions = new InputActions();
        
        inputActions.Enable();
        DLog.Log("InputHandler: InputActions enabled");
        
        inputActions.Player.Move.performed += OnMovePerformed;
        inputActions.Player.Move.canceled += OnMoveCanceled;
        
        inputActions.Player.Look.performed += OnLookPerformed;
        inputActions.Player.Look.canceled += OnLookCanceled;
        
        inputActions.Player.Crouch.performed += OnCrouchPerformed;
        inputActions.Player.Crouch.canceled += OnCrouchCanceled;
        inputActions.Player.Sprint.performed += OnSprintPerformed;
        inputActions.Player.Sprint.canceled += OnSprintCanceled;
        
        inputActions.Player.Interact.performed += OnInteractionPerformed;
        inputActions.Player.Interact.canceled += OnInteractionCanceled;
        
        inputActions.Player.Jump.performed += OnJumpPerformed;
        inputActions.Player.Jump.canceled += OnJumpCanceled;

        inputActions.Player.Drop.performed += OnDropPerformed;
        
        inputActions.Player.LMB.performed += OnLeftMousePerformed;
        inputActions.Player.LMB.canceled += OnLeftMouseCanceled;
        inputActions.Player.Tab.performed += OnTabPerformed;
        inputActions.Player.Escape.performed += OnEscapePerformed;
    }
    
    public static void Uninitialize()
    {
        inputActions.Disable();
        
        inputActions.Player.Move.performed -= OnMovePerformed;
        inputActions.Player.Move.canceled -= OnMoveCanceled;
        
        inputActions.Player.Look.performed -= OnLookPerformed;
        inputActions.Player.Look.canceled -= OnLookCanceled;
        
        inputActions.Player.Crouch.performed -= OnCrouchPerformed;
        inputActions.Player.Crouch.canceled -= OnCrouchCanceled;
        inputActions.Player.Sprint.performed -= OnSprintPerformed;
        inputActions.Player.Sprint.canceled -= OnSprintCanceled;

        inputActions.Player.Interact.performed -= OnInteractionPerformed;
        inputActions.Player.Interact.canceled -= OnInteractionCanceled;

        inputActions.Player.Jump.performed -= OnJumpPerformed;
        inputActions.Player.Jump.canceled -= OnJumpCanceled;

        inputActions.Player.Drop.performed -= OnDropPerformed;
        
        inputActions.Player.LMB.performed -= OnLeftMousePerformed;
        inputActions.Player.LMB.canceled -= OnLeftMouseCanceled;
        inputActions.Player.Tab.performed -= OnTabPerformed;
        inputActions.Player.Escape.performed -= OnEscapePerformed;
    }
    
    public static void DisableInput()
    {
        inputActions.Disable();
    }
    
    public static void EnableInput()
    {
        inputActions.Enable();
    }

    public static void EnableEscape()
    {
        inputActions.Player.Escape.Enable();
    }

    public static void EnableJump()
    {
        inputActions.Player.Jump.Enable();
    }
    
    public static void EnableInteraction()
    {
        inputActions.Player.Interact.Enable();
    }
    
    public static bool IsTryingToSkip()
    {
        return inputActions.Player.Jump.WasPressedThisFrame() || inputActions.Player.Interact.WasPressedThisFrame();
    }
    
    public static bool IsTryingToInteract()
    {
        return inputActions.Player.Interact.WasPressedThisFrame();
    }
    
    public static bool IsTryingToJump()
    {
        return inputActions.Player.Jump.WasPressedThisFrame();
    }

    public static bool IsTryingToDropItem()
    {
        if (inputActions == null) return false;
        bool result = inputActions.Player.Drop.WasPressedThisFrame();
        if (result) DLog.Log("Drop key pressed");
        return result;
    }

    public static bool IsTryingToUseItem()
    {
        if (inputActions == null) return false;
        return inputActions.Player.LMB.WasPressedThisFrame();
    }

    public static bool IsTryingToTogglePhoneMute()
    {
        return Keyboard.current != null && Keyboard.current.mKey.wasPressedThisFrame;
    }

    public static float GetMouseScrollDelta()
    {
        if (inputActions == null)
        {
            DLog.LogWarning("InputHandler: inputActions is null in GetMouseScrollDelta");
            return 0f;
        }
        float scroll = Input.mouseScrollDelta.y;
        if (scroll != 0)
        {
            DLog.Log($"GetMouseScrollDelta: {scroll}");
        }
        return scroll;
    }

    public static int GetHotbarNumberPressed()
    {
        if (inputActions == null)
        {
            DLog.LogWarning("InputHandler: inputActions is null in GetHotbarNumberPressed");
            return -1;
        }
        
        if (inputActions.Player._1.WasPressedThisFrame())
        {
            DLog.Log("Key 1 pressed");
            return 0;
        }
        if (inputActions.Player._2.WasPressedThisFrame())
        {
            DLog.Log("Key 2 pressed");
            return 1;
        }
        if (inputActions.Player._3.WasPressedThisFrame())
        {
            DLog.Log("Key 3 pressed");
            return 2;
        }
        if (inputActions.Player._4.WasPressedThisFrame())
        {
            DLog.Log("Key 4 pressed");
            return 3;
        }
        if (inputActions.Player._5.WasPressedThisFrame())
        {
            DLog.Log("Key 5 pressed");
            return 4;
        }
        if (inputActions.Player._6.WasPressedThisFrame())
        {
            DLog.Log("Key 6 pressed");
            return 5;
        }
        if (inputActions.Player._7.WasPressedThisFrame())
        {
            DLog.Log("Key 7 pressed");
            return 6;
        }
        if (inputActions.Player._8.WasPressedThisFrame())
        {
            DLog.Log("Key 8 pressed");
            return 7;
        }
        return -1;
    }
    
    public static void ResetStaticEvents()
    {
        OnUseItem = null;
        OnPauseToggled = null;
    }

    public static void ResetLookInput()
    {
        CameraInput = Vector2.zero;
    }
    
    public static bool IsLeftMouseButtonHeld()
    {
        return LeftMouseButton;
    }
}
