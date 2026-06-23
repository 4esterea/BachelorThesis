using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;
using UnityEngine.UIElements;

// Manages the easy-mode tutorial overlay.
public partial class TutorialUIHandler : MonoBehaviour
{
    private const string ReachedRoomEvent = "ReachedRoom";
    private const string ReachedEscapeEvent = "ReachedEscape";

    public UIDocument uiDocument;

    public float itemSearchMaxVerticalDelta = 2.5f;

    public float roomEnterDistance = 2.5f;

    public float safeExitNearDistance = 5f;

    public float safeExitDangerDistance = 10f;

    public float safeExitReachDistance = 3f;

    public float roomSearchMaxVerticalDelta = 2.5f;

    [FormerlySerializedAs("roomTrackingIcon")]
    [SerializeField] private Texture2D trackingIcon;

    [SerializeField] private Material itemOutlineMaterial;

    [SerializeField] private Material FurnitureOutline;

    // UI element references
    private VisualElement _overlayRoot;
    private VisualElement _maskSolid;
    private VisualElement _focusFrame, _tooltip;
    private Label _tooltipText;
    private VisualElement _tooltipIconSingle, _tooltipIconsWasd;
    private Label _btnSingle, _btnW, _btnA, _btnS, _btnD;
    private VisualElement _rootElement;
    private bool _bindingsDone;

    // Tutorial state
    private bool _active;
    private int _stepIndex = -1;
    private float _lastAdvanceTime = -1f;
    private bool _overlayVisible;
    private bool _movementDisabled;
    private bool _timeFrozen;
    private bool _waitingForGunshotStep;
    private bool _gunshotGatePassed;
    private bool _showHideBranchStep;
    private GameObject _hideBranchRoom;
    private GameObject _lockedTutorialRoom;
    private GameObject _escapeBranchExit;
    private GameObject _escapeBranchEscapePoint;
    private bool _branchUsesEscape;
    private string _branchStepTextOverride;
    private GameObject _hideBranchRoomBoundsObject;
    private MeshRenderer _roomHighlightRenderer;
    private bool _roomIconTracking;
    private readonly Dictionary<Renderer, Material[]> _outlinedItemOriginalMats = new Dictionary<Renderer, Material[]>();
    private bool _doorGroupTracking;
    private GameObject _doorStepRoom;
    private readonly List<Door> _trackedRoomDoors = new List<Door>();
    private readonly Dictionary<Renderer, Material[]> _outlinedDoorOriginalMats = new Dictionary<Renderer, Material[]>();
    private bool _furnitureGroupTracking;
    private GameObject _furnitureStepRoom;
    private readonly List<DoorDetector> _trackedFurnitureTargets = new List<DoorDetector>();
    private readonly Dictionary<Renderer, Material[]> _outlinedFurnitureOriginalMats = new Dictionary<Renderer, Material[]>();
    private readonly HashSet<string> _doneEvents = new HashSet<string>();

    // Follow-target (for UI element / world object tracking)
    private VisualElement _followElement;
    private GameObject   _followObject;
    private string       _followText;
    private VisualElement _offscreenArrow;
    private VisualElement _roomIconElement;
    private readonly List<VisualElement> _groupTrackingIcons = new List<VisualElement>();
    private bool _doorTooltipPositionInitialized;
    private Vector2 _doorTooltipPosition;
    private bool _fixedHotbarTooltipTracking;

    // Time management
    private float _savedTimeScale = 1f;
    private float _savedFixedDeltaTime = 0.02f;
    private Coroutine _timescaleCoroutine;
    private readonly Dictionary<Eyes, bool> _eyesStates = new Dictionary<Eyes, bool>();

    // Hide-schedule cancellation token
    // Incremented every time we want to show the overlay, which cancels any
    // pending hide-after-transition callback from the previous Hide() call.
    private int _hideGen;

    // Global event relay (static so any system can raise without a reference)
    public static System.Action<string> GlobalEvent;
    public static void RaiseGlobalEvent(string name) => GlobalEvent?.Invoke(name);

    // Step definition (serializable so it can be edited in the Inspector)

    [System.Serializable]
    public class TutorialStep
    {
        [TextArea(1, 4)]
        public string text;

        public string[] buttons;

        public string advanceEvent;

        public string[] requiredEvents;

        public bool freezeTime;

        public bool disableMovement;

        public string highlightElement;

        public string searchItemName;

        public bool waitForGunshotBeforeShowing;

        public bool escapeBranchStep;

        public bool hideOnlyStep;

        public bool escapeOnlyStep;

        public bool enableCurrentRoomWindowDangerZones;
    }

    [SerializeField]
    private TutorialStep[] _steps;

    // Called by Unity when the component is first added or Reset is chosen in the Inspector.
    private void Reset() => ResetToDefaults();

    [ContextMenu("Reset Steps to Defaults")]
    private void ResetToDefaults()
    {
        _steps = new TutorialStep[]
        {
            new TutorialStep
            {
                text           = "Use W, A, S, and D to walk.",
                buttons        = new[] { "W", "A", "S", "D" },
                requiredEvents = new[] { "KeyW", "KeyA", "KeyS", "KeyD" },
            },
            new TutorialStep
            {
                text           = "Hold Shift to sprint.",
                buttons        = new[] { "Shift" },
                requiredEvents = new[] { "KeySprint" },
            },
            new TutorialStep
            {
                text           = "Hold Ctrl to crouch.",
                buttons        = new[] { "Ctrl" },
                requiredEvents = new[] { "KeyCrouch" },
            },
            new TutorialStep
            {
                text           = "Press Space to jump.",
                buttons        = new[] { "Space" },
                requiredEvents = new[] { "KeyJump" },
            },
            new TutorialStep
            {
                text             = "This is your hotbar. Use number keys or the mouse wheel to select items.",
                highlightElement = "hotbar",
                freezeTime       = true,
                disableMovement  = true,
            },
            new TutorialStep
            {
                text             = "Your current tasks are shown here. They provide your basic action plan.",
                highlightElement = "tasks",
                freezeTime       = true,
                disableMovement  = true,
            },
            new TutorialStep
            {
                text            = "Gunfire has been reported. Act quickly and follow the protocol.",
                freezeTime      = true,
                disableMovement = true,
                waitForGunshotBeforeShowing = true,
            },
            new TutorialStep
            {
                text             = "Gunfire nearby. Hide in this room immediately.",
                freezeTime       = false,
                disableMovement  = false,
                escapeBranchStep = true,
                advanceEvent     = ReachedRoomEvent,
            },
            new TutorialStep
            {
                text           = "You reached the exit. Move to the final escape point now.",
                freezeTime     = false,
                disableMovement = false,
                escapeBranchStep = true,
                escapeOnlyStep = true,
                advanceEvent   = ReachedEscapeEvent,
            },
            new TutorialStep
            {
                text           = "Find a key in one of the drawers and pick it up.",
                advanceEvent   = "PickedKey",
                searchItemName = "Key",
                hideOnlyStep   = true,
            },
            new TutorialStep
            {
                text         = "Lock every door in this room using the key.",
                buttons      = new[] { "E" },
                advanceEvent = "DoorLocked",
            },
            new TutorialStep
            {
                text         = "Move furniture to the door to prepare a barricade.",
                advanceEvent = "FurniturePositioned",
            },
            new TutorialStep
            {
                text         = "Barricade the door with furniture to complete the core defense loop.",
                advanceEvent = "DoorBarricaded",
            },
            new TutorialStep
            {
                text           = "Find something for self-defense in this room.",
                advanceEvent   = "PickedSelfDefense",
                searchItemName = "SelfDefense",
                hideOnlyStep   = true,
            },
            new TutorialStep
            {
                text             = "Take the phone from the sixth hotbar slot.",
                buttons          = new[] { "6" },
                advanceEvent     = "PhoneSelected",
                highlightElement = "hotslot-phone",
                hideOnlyStep     = true,
            },
            new TutorialStep
            {
                text         = "Press M to mute the phone.",
                buttons      = new[] { "M" },
                advanceEvent = "PhoneMuted",
                highlightElement = "hotslot-phone",
                hideOnlyStep = true,
            },
            new TutorialStep
            {
                text = "Beware of the windows. Stay away from them whenever possible.",
                hideOnlyStep = true,
                enableCurrentRoomWindowDangerZones = true,
            },
        };
    }

    private bool HasStep(string advanceEvent)
    {
        if (_steps == null || string.IsNullOrEmpty(advanceEvent))
            return false;

        for (int i = 0; i < _steps.Length; i++)
        {
            TutorialStep step = _steps[i];
            if (step != null && step.advanceEvent == advanceEvent)
                return true;
        }

        return false;
    }

    private bool HasRequiredEvent(string evt)
    {
        if (_steps == null || string.IsNullOrEmpty(evt))
            return false;

        for (int i = 0; i < _steps.Length; i++)
        {
            TutorialStep step = _steps[i];
            if (step == null || step.requiredEvents == null) continue;
            for (int j = 0; j < step.requiredEvents.Length; j++)
            {
                if (step.requiredEvents[j] == evt) return true;
            }
        }
        return false;
    }

    private bool IsPreGunshotStep(int index)
    {
        if (_steps == null || index < 0) return false;
        for (int i = 0; i < _steps.Length; i++)
        {
            if (_steps[i] != null && _steps[i].waitForGunshotBeforeShowing)
                return index < i;
        }
        return false;
    }

    private bool HasWindowDangerStep()
    {
        if (_steps == null || _steps.Length == 0)
            return false;

        for (int i = 0; i < _steps.Length; i++)
        {
            TutorialStep step = _steps[i];
            if (step != null && step.enableCurrentRoomWindowDangerZones)
                return true;
        }

        return false;
    }

    // Unity lifecycle

    private void Awake()
    {
        if (uiDocument == null)
            uiDocument = GetComponent<UIDocument>();
        if (uiDocument == null && UIManager.Instance != null)
            uiDocument = UIManager.Instance.Root;
    }

    private void OnEnable()
    {
        GlobalEvent += HandleGlobalEvent;
        Shooter.OnGunshotFired += HandleShooterGunshotFired;
        Door.OnDoorLockedEvent += HandleTrackedDoorLocked;
        Door.OnDoorUnlockedEvent += HandleTrackedDoorUnlocked;
        Door.OnDoorBarricadedEvent += HandleTrackedDoorBarricaded;
        Door.OnDoorUnbarricadedEvent += HandleTrackedDoorUnbarricaded;
    }

    private void OnDisable()
    {
        GlobalEvent -= HandleGlobalEvent;
        Shooter.OnGunshotFired -= HandleShooterGunshotFired;
        Door.OnDoorLockedEvent -= HandleTrackedDoorLocked;
        Door.OnDoorUnlockedEvent -= HandleTrackedDoorUnlocked;
        Door.OnDoorBarricadedEvent -= HandleTrackedDoorBarricaded;
        Door.OnDoorUnbarricadedEvent -= HandleTrackedDoorUnbarricaded;
        RemoveDoorOutlines();
        RemoveFurnitureOutlines();
    }

    private void Start()
    {
        if (_steps == null || _steps.Length == 0 || !HasStep("PhoneMuted") || !HasWindowDangerStep()
            || !HasRequiredEvent("KeyJump"))
            ResetToDefaults();
        EnsureBindings();
    }

    private void Update()
    {
        // LMB fallback for click-to-advance steps (cursor may be locked).
        if (_active && _stepIndex >= 0 && _stepIndex < _steps.Length)
        {
            var step = _steps[_stepIndex];

            if (step.advanceEvent == ReachedRoomEvent && _hideBranchRoom != null && !_branchUsesEscape)
            {
                if (IsPlayerInsideRoomBounds())
                {
                    NotifyEvent(ReachedRoomEvent);
                }
            }
            else if (step.advanceEvent == ReachedRoomEvent && _branchUsesEscape && _escapeBranchExit != null)
            {
                GameObject player = GameObject.FindGameObjectWithTag("Player");
                if (player != null)
                {
                    float sqr = (player.transform.position - _escapeBranchExit.transform.position).sqrMagnitude;
                    if (sqr <= safeExitReachDistance * safeExitReachDistance)
                        NotifyEvent(ReachedRoomEvent);
                }
            }
            else if (step.advanceEvent == ReachedEscapeEvent && _branchUsesEscape && _escapeBranchEscapePoint != null)
            {
                GameObject player = GameObject.FindGameObjectWithTag("Player");
                if (player != null)
                {
                    float sqr = (player.transform.position - _escapeBranchEscapePoint.transform.position).sqrMagnitude;
                    if (sqr <= safeExitReachDistance * safeExitReachDistance)
                        NotifyEvent(ReachedEscapeEvent);
                }
            }

            bool requiresEvent = (step.requiredEvents != null && step.requiredEvents.Length > 0)
                                 || !string.IsNullOrEmpty(step.advanceEvent);
            if (!requiresEvent && Input.GetMouseButtonDown(0))
            {
                Advance();
            }
        }

        if (_roomIconTracking && _hideBranchRoomBoundsObject != null)
        {
            UpdateRoomIconTracking();
        }

        if (!_overlayVisible) return;

        var root = uiDocument.rootVisualElement;
        float sw = root.layout.width;
        float sh = root.layout.height;

        if (_furnitureGroupTracking)
        {
            UpdateFurnitureGroupFollow(sw, sh);
        }
        else if (_doorGroupTracking)
        {
            UpdateDoorGroupFollow(sw, sh);
        }
        else if (_followElement != null)
        {
            var wb = _followElement.worldBound;
            var overlayBound = _overlayRoot.worldBound;

            float holeLeft   = wb.x - overlayBound.x;
            float holeTop    = wb.y - overlayBound.y;
            float holeWidth  = wb.width;
            float holeHeight = wb.height;
            const float pad  = 6f;

            SetMaskHole(sw, sh);
            SetRect(_focusFrame, holeLeft - pad, holeTop - pad, holeWidth + pad * 2, holeHeight + pad * 2);
            if (_tooltipText != null) _tooltipText.text = _followText;
            PositionTooltip(Mathf.Clamp(holeLeft, 8, sw - 8 - 320), holeTop + holeHeight + 10f, wb);
        }
        else if (_followObject != null)
        {
            UpdateWorldObjectFollow(sw, sh);
        }
        else if (_fixedHotbarTooltipTracking)
        {
            PositionFixedTrackingTooltip(sw, sh);
        }
    }

    // Public API

    // Starts (or restarts) the tutorial from step 0. Called by GameManager.
    public void StartTutorial()
    {
        if (!EnsureBindings())
        {
            DLog.LogWarning("[Tutorial] StartTutorial: overlay bindings failed.");
            return;
        }

        // Increment hide-gen so any pending HideOverlay() scheduled callback becomes a no-op.
        _hideGen++;

        ClearStepEffects();
        _stepIndex       = -1;
        _active          = true;
        _lastAdvanceTime = -1f;
        _waitingForGunshotStep = false;
        _gunshotGatePassed = false;
        _showHideBranchStep = false;
        _hideBranchRoom = null;
        _lockedTutorialRoom = null;
        _hideBranchRoomBoundsObject = null;
        _roomHighlightRenderer = null;
        _roomIconTracking = false;
        _doorGroupTracking = false;
        _furnitureGroupTracking = false;
        _doorTooltipPositionInitialized = false;
        _doorStepRoom = null;
        _furnitureStepRoom = null;
        _trackedRoomDoors.Clear();
        _trackedFurnitureTargets.Clear();
        RemoveItemOutline();
        RemoveDoorOutlines();
        RemoveFurnitureOutlines();
        _escapeBranchExit = null;
        _escapeBranchEscapePoint = null;
        _branchUsesEscape = false;
        _branchStepTextOverride = null;
        _savedTimeScale      = Time.timeScale;
        _savedFixedDeltaTime = Time.fixedDeltaTime;

        _rootElement.RegisterCallback<PointerDownEvent>(OnPointerDown);

        AdvanceStep();
    }

    // Stops and hides the tutorial. Called by GameManager on non-easy difficulties.
    public void StopTutorial()
    {
        if (_active)
            EndTutorial();
        else
            HideOverlay();
    }

    // Event handling

    private void HandleGlobalEvent(string name) => NotifyEvent(name);

    private void HandleShooterGunshotFired(Vector3 _)
    {
        if (!_active) return;

        if (_waitingForGunshotStep)
        {
            _waitingForGunshotStep = false;
            _gunshotGatePassed = true;

            _showHideBranchStep = TryResolvePostGunshotBranch(out _hideBranchRoom, out _escapeBranchExit, out _escapeBranchEscapePoint, out float nearestSafeExitDistance);
            _branchUsesEscape = _escapeBranchExit != null && _hideBranchRoom == null;

            _hideBranchRoomBoundsObject = null;
            if (_hideBranchRoom != null)
            {
                Transform boundsTransform = _hideBranchRoom.transform.Find("Bounds");
                if (boundsTransform != null)
                    _hideBranchRoomBoundsObject = boundsTransform.gameObject;
            }
            _branchStepTextOverride = _branchUsesEscape
                ? "Safe exit is nearby. Move to this exit immediately."
                : null;

            if (_branchUsesEscape)
                DLog.Log($"[Tutorial] Escape branch selected. Nearest safe exit distance: {nearestSafeExitDistance:F2}m (threshold: {safeExitNearDistance:F2}m).");
            AdvanceStep();
        }
    }

    private void HandleTrackedDoorLocked(GameObject _, Door door)
    {
        RefreshTrackedDoorTargets(door);
    }

    private void HandleTrackedDoorUnlocked(GameObject _, Door door)
    {
        RefreshTrackedDoorTargets(door);
    }

    private void HandleTrackedDoorBarricaded(GameObject _, Door door)
    {
        RefreshTrackedFurnitureTargets(door);
    }

    private void HandleTrackedDoorUnbarricaded(GameObject _, Door door)
    {
        RefreshTrackedFurnitureTargets(door);
    }

    private static bool IsFurnitureBarricadeStep(TutorialStep step)
    {
        return step != null && step.advanceEvent == "FurniturePositioned";
    }

    private void NotifyEvent(string name)
    {
        if (string.IsNullOrEmpty(name) || _stepIndex < 0 || _stepIndex >= _steps.Length) return;

        var step = _steps[_stepIndex];

        if (IsFurnitureBarricadeStep(step))
        {
            if (name != "DoorBarricaded")
                return;

            if (_furnitureStepRoom == null)
                _furnitureStepRoom = ResolveCurrentDoorStepRoom();

            if (_furnitureStepRoom == null || !AreAllRoomDoorsBarricaded(_furnitureStepRoom))
                return;

            if (Time.unscaledTime - _lastAdvanceTime < 0.1f) return;
            _lastAdvanceTime = Time.unscaledTime;
            AdvanceStep();
            return;
        }

        if (step.requiredEvents != null && step.requiredEvents.Length > 0)
        {
            bool isRequired = false;
            foreach (var e in step.requiredEvents)
                if (e == name) { isRequired = true; break; }
            if (!isRequired) return;

            _doneEvents.Add(name);
            UpdateKeyIcon(name);

            bool allDone = true;
            foreach (var e in step.requiredEvents)
                if (!_doneEvents.Contains(e)) { allDone = false; break; }

            if (allDone)
            {
                if (Time.unscaledTime - _lastAdvanceTime < 0.1f) return;
                _lastAdvanceTime = Time.unscaledTime;
                // Brief delay so the player sees all keys highlighted before advancing.
                StartCoroutine(DelayedAdvance(0.8f));
            }
        }
        else if (!string.IsNullOrEmpty(step.advanceEvent) && step.advanceEvent == name)
        {
            if (step.advanceEvent == ReachedRoomEvent && !_branchUsesEscape)
            {
                GameObject lockedRoom = _hideBranchRoom != null ? _hideBranchRoom : ResolveCurrentDoorStepRoom();
                if (lockedRoom != null)
                {
                    _lockedTutorialRoom = lockedRoom;
                    _doorStepRoom = lockedRoom;
                    _furnitureStepRoom = lockedRoom;
                }
            }

            if (Time.unscaledTime - _lastAdvanceTime < 0.1f) return;
            _lastAdvanceTime = Time.unscaledTime;
            AdvanceStep();
        }
    }

    private void OnPointerDown(PointerDownEvent evt)
    {
        if (evt.button != (int)MouseButton.LeftMouse) return;
        if (_stepIndex < 0 || _stepIndex >= _steps.Length) return;

        var step = _steps[_stepIndex];
        bool requiresEvent = (step.requiredEvents != null && step.requiredEvents.Length > 0)
                             || !string.IsNullOrEmpty(step.advanceEvent);
        if (requiresEvent) return;

        evt.StopPropagation();
        Advance();
    }

    private void Advance()
    {
        if (Time.unscaledTime - _lastAdvanceTime < 0.1f) return;
        _lastAdvanceTime = Time.unscaledTime;
        AdvanceStep();
    }

    // Step progression

    private void AdvanceStep()
    {
        ClearStepEffects();
        _doneEvents.Clear();
        ResetKeyIcons();

        if (_stepIndex + 1 >= _steps.Length)
        {
            EndTutorial();
            return;
        }

        int nextIndex = _stepIndex + 1;
        while (nextIndex < _steps.Length)
        {
            var candidate = _steps[nextIndex];
            if (candidate.escapeBranchStep && !_showHideBranchStep)
            {
                nextIndex++;
                continue;
            }
            if (candidate.hideOnlyStep && _branchUsesEscape)
            {
                nextIndex++;
                continue;
            }
            if (candidate.escapeOnlyStep && !_branchUsesEscape)
            {
                nextIndex++;
                continue;
            }
            if (!IsFurnitureBarricadeStep(candidate)
                && !string.IsNullOrEmpty(candidate.advanceEvent)
                && candidate.advanceEvent == "DoorBarricaded"
                && nextIndex > 0
                && IsFurnitureBarricadeStep(_steps[nextIndex - 1])
                && AreAllRoomDoorsBarricaded(ResolveCurrentDoorStepRoom()))
            {
                nextIndex++;
                continue;
            }
            break;
        }

        if (nextIndex >= _steps.Length)
        {
            EndTutorial();
            return;
        }

        var nextStep = _steps[nextIndex];
        if (nextStep.waitForGunshotBeforeShowing && !_gunshotGatePassed)
        {
            _waitingForGunshotStep = true;
            HideOverlay();
            return;
        }

        _stepIndex = nextIndex;
        var step = _steps[_stepIndex];

        // Consume the gate so future wait-for-gunshot steps (if any) can block again.
        if (step.waitForGunshotBeforeShowing)
            _gunshotGatePassed = false;

        ApplyStepEffects(step);

        if (step.enableCurrentRoomWindowDangerZones)
            EnableCurrentRoomWindowDangerZones();

        if (step.advanceEvent == "PickedSelfDefense" && HasScissorsInInventory())
        {
            StartCoroutine(DelayedAdvance(0.05f));
        }
        else if (step.advanceEvent == "PhoneSelected" && IsPhoneCurrentlySelected())
        {
            StartCoroutine(DelayedAdvance(0.05f));
        }
        else if (step.advanceEvent == "PhoneMuted" && IsPhoneCurrentlyMuted())
        {
            StartCoroutine(DelayedAdvance(0.05f));
        }

        if (IsPreGunshotStep(_stepIndex))
        {
            // Steps without a highlightElement (movement keys) get the flat
            // tooltip-over-hotbar treatment with full-screen darkening.
            // Steps that DO have a highlightElement (hotbar, tasks) fall through
            // to the standard ShowHighlight path below so the tooltip flies to
            // the element with its outline + darkening, exactly like before.
            if (string.IsNullOrEmpty(step.highlightElement))
            {
                ShowPreGunshotTooltip(step.text, step.buttons, null);
                return;
            }
        }

        // Make sure the hotbar-pinned tooltip mode does not leak into later steps
        // that need their own positioning (highlights, world targets, centered tips).
        _fixedHotbarTooltipTracking = false;

        if (step.escapeBranchStep)
        {
            _followElement = null;
            bool isEscapeEntryStep = step.advanceEvent == ReachedRoomEvent;
            string branchText = isEscapeEntryStep && !string.IsNullOrEmpty(_branchStepTextOverride)
                ? _branchStepTextOverride
                : step.text;

            // Hide branch (room): no darkening overlay, just MeshRenderer highlight +
            // a tracking icon at the Bounds center.
            if (!_branchUsesEscape && _hideBranchRoomBoundsObject != null && step.advanceEvent == ReachedRoomEvent)
            {
                _roomHighlightRenderer = _hideBranchRoomBoundsObject.GetComponent<MeshRenderer>();
                if (_roomHighlightRenderer != null)
                    _roomHighlightRenderer.enabled = true;

                ShowRoomIconTracking(branchText, step.buttons);

                if (IsPlayerInsideRoomBounds())
                    StartCoroutine(DelayedNotifyEvent(ReachedRoomEvent, 0.05f));

                return;
            }

            // Escape branch or fallback: use the standard world-target overlay.
            GameObject branchTarget;
            if (_branchUsesEscape)
                branchTarget = step.advanceEvent == ReachedEscapeEvent ? _escapeBranchEscapePoint : _escapeBranchExit;
            else
                branchTarget = _hideBranchRoom;

            if (branchTarget != null)
                ShowWorldTarget(branchTarget, branchText, step.buttons);
            else
                ShowCentered(branchText, step.buttons);

            return;
        }

        if (!string.IsNullOrEmpty(step.searchItemName))
        {
            _followElement = null;
            ShowNearestItem(step.searchItemName, step.text, step.buttons);
            return;
        }

        if (IsFurnitureBarricadeStep(step))
        {
            _followElement = null;
            ShowRoomFurnitureTargets(step.text, step.buttons);
            return;
        }

        if (step.advanceEvent == "DoorLocked")
        {
            _followElement = null;
            ShowRoomDoorTargets(step.text, step.buttons);
            return;
        }

        if (step.enableCurrentRoomWindowDangerZones)
        {
            _followElement = null;
            _followObject = null;
            _followText = step.text;
            ShowHotbarTooltipWithoutDarkening(step.text, step.buttons);
            return;
        }

        if (!string.IsNullOrEmpty(step.highlightElement))
        {
            var target = uiDocument.rootVisualElement.Q(step.highlightElement);
            if (target != null)
            {
                _followElement = target;
                _followObject  = null;
                _followText    = step.text;
                ShowHighlight(target, step.text, step.buttons);
                return;
            }
        }

        _followElement = null;
        _followObject  = null;
        _followText    = null;
        ShowCentered(step.text, step.buttons);
    }

    private void EndTutorial()
    {
        ClearStepEffects();
        HideOverlay();

        _stepIndex = -1;
        _active    = false;
        _rootElement?.UnregisterCallback<PointerDownEvent>(OnPointerDown);

        RestoreEyes();
        if (_timescaleCoroutine != null) StopCoroutine(_timescaleCoroutine);
        _timescaleCoroutine = StartCoroutine(LerpTimescale(Time.timeScale, _savedTimeScale, 0.3f));
    }

    private IEnumerator DelayedAdvance(float delay)
    {
        yield return new WaitForSecondsRealtime(delay);
        AdvanceStep();
    }

    private IEnumerator DelayedNotifyEvent(string eventName, float delay)
    {
        yield return new WaitForSecondsRealtime(delay);
        NotifyEvent(eventName);
    }

    // World-object search & follow

    // Finds the nearest scene object whose ItemPickup.ItemName matches itemName
    // and begins tracking it. If none is found, falls back to a centered tooltip.
    private void ShowNearestItem(string itemName, string text, string[] buttons)
    {
        LoadIcons(buttons);
        if (_tooltipText != null) _tooltipText.text = text;

        GameObject nearest  = null;
        float      bestDist = float.MaxValue;
        var        cam      = Camera.main;
        Vector3    refPos   = cam != null ? cam.transform.position : Vector3.zero;

        GameObject[] items;
        try { items = GameObject.FindGameObjectsWithTag("Item"); }
        catch { items = new GameObject[0]; }

        GameObject player = GameObject.FindGameObjectWithTag("Player");
        bool hasPlayerY = player != null;
        float playerY = hasPlayerY ? player.transform.position.y : 0f;
        bool restrictToCurrentRoom = string.Equals(itemName, "Key", StringComparison.OrdinalIgnoreCase)
            || string.Equals(itemName, "SelfDefense", StringComparison.OrdinalIgnoreCase)
            || string.Equals(itemName, "Scissors", StringComparison.OrdinalIgnoreCase);
        GameObject preferredRoom = restrictToCurrentRoom ? ResolveCurrentTutorialItemRoom() : null;

        foreach (var go in items)
        {
            if (go == null) continue;
            var pickup = go.GetComponent<ItemPickup>();
            if (pickup == null) continue;
            if (!MatchesTutorialSearchItem(pickup, itemName)) continue;
            if (preferredRoom != null && !IsObjectInsideRoom(go.transform, preferredRoom)) continue;

            if (hasPlayerY)
            {
                float yDelta = Mathf.Abs(go.transform.position.y - playerY);
                if (yDelta > itemSearchMaxVerticalDelta) continue;
            }

            float d = (go.transform.position - refPos).sqrMagnitude;
            if (d < bestDist) { bestDist = d; nearest = go; }
        }

        if (nearest == null)
        {
            DLog.LogWarning($"[Tutorial] ShowNearestItem: no 'Item' with name '{itemName}' found; falling back to centered tooltip.");
            _followObject = null;
            ShowCentered(text, buttons);
            return;
        }

        _followObject = nearest;
        _followText   = text;

        // Apply outline material to the found item.
        ApplyItemOutline(nearest);

        // No masks/focus-frame for world-space items - only tooltip + offscreen arrow.
        _overlayRoot?.AddToClassList("no-transition");
        MakeOverlayVisible(showFocusFrame: false);

        // Zero out all masks so there is no darkening.
        ClearMaskHole();
    }

    private static bool MatchesTutorialSearchItem(ItemPickup pickup, string itemName)
    {
        if (pickup == null || string.IsNullOrEmpty(itemName))
            return false;

        if (string.Equals(itemName, "SelfDefense", StringComparison.OrdinalIgnoreCase))
            return pickup.ItemType == ItemType.Scissors || pickup.ItemType == ItemType.FireExtinguisher;

        return string.Equals(pickup.ItemName, itemName, StringComparison.OrdinalIgnoreCase);
    }

    private GameObject ResolveCurrentTutorialItemRoom()
    {
        if (_lockedTutorialRoom != null)
            return _lockedTutorialRoom;
        if (_furnitureStepRoom != null)
            return _furnitureStepRoom;
        if (_doorStepRoom != null)
            return _doorStepRoom;

        return ResolveCurrentDoorStepRoom();
    }

    private static bool IsObjectInsideRoom(Transform target, GameObject room)
    {
        if (target == null || room == null)
            return false;

        Transform current = target;
        while (current != null)
        {
            if (current.gameObject == room)
                return true;

            current = current.parent;
        }

        return false;
    }

    private static bool IsPhoneCurrentlySelected()
    {
        return InventoryManager.Instance != null
               && InventoryManager.Instance.GetSelectedSlot() == InventoryManager.Instance.GetPhoneSlotIndex();
    }

    private static bool IsPhoneCurrentlyMuted()
    {
        if (InventoryManager.Instance == null)
            return false;

        GameObject phoneItem = InventoryManager.Instance.GetPhoneItem();
        if (phoneItem == null)
            return false;

        PhoneController phoneController = phoneItem.GetComponent<PhoneController>();
        return phoneController != null && phoneController.IsMuted;
    }

    private static bool HasScissorsInInventory()
    {
        if (InventoryManager.Instance == null)
            return false;

        var items = InventoryManager.Instance.GetAllItems();
        if (items == null)
            return false;

        for (int i = 0; i < items.Count; i++)
        {
            GameObject item = items[i];
            if (item == null)
                continue;

            ItemPickup pickup = item.GetComponent<ItemPickup>();
            if (pickup != null && pickup.ItemType == ItemType.Scissors)
                return true;
        }

        return false;
    }

    private void EnableCurrentRoomWindowDangerZones()
    {
        GameObject room = ResolveCurrentTutorialItemRoom();
        if (room == null)
            return;

        EnableRoomWindowDangerZones(room);
    }

    private static void EnableRoomWindowDangerZones(GameObject room)
    {
        if (room == null)
            return;

        Transform[] roomTransforms = room.GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < roomTransforms.Length; i++)
        {
            Transform current = roomTransforms[i];
            if (current == null || current.name.IndexOf("WindowDangerZone", StringComparison.OrdinalIgnoreCase) < 0)
                continue;

            MeshRenderer[] renderers = current.GetComponentsInChildren<MeshRenderer>(true);
            for (int j = 0; j < renderers.Length; j++)
            {
                if (renderers[j] != null)
                    renderers[j].enabled = true;
            }
        }
    }

    private void ShowRoomDoorTargets(string text, string[] buttons)
    {
        _doorStepRoom = ResolveCurrentDoorStepRoom();
        if (_doorStepRoom == null)
        {
            ShowCentered(text, buttons);
            return;
        }

        if (AreAllRoomDoorsLocked(_doorStepRoom))
        {
            if (Time.unscaledTime - _lastAdvanceTime >= 0.1f)
            {
                _lastAdvanceTime = Time.unscaledTime;
                StartCoroutine(DelayedAdvance(0.05f));
            }
            return;
        }

        RefreshRoomDoorTargets(_doorStepRoom, text, buttons);

        if (_trackedRoomDoors.Count == 0)
            ShowCentered(text, buttons);
    }

    private void RefreshTrackedDoorTargets(Door changedDoor)
    {
        if (!_active || changedDoor == null || _stepIndex < 0 || _stepIndex >= _steps.Length)
            return;

        TutorialStep step = _steps[_stepIndex];
        if (step == null || step.advanceEvent != "DoorLocked")
            return;

        if (_doorStepRoom == null)
            _doorStepRoom = ResolveCurrentDoorStepRoom();

        if (_doorStepRoom == null || !IsDoorInsideRoom(changedDoor, _doorStepRoom))
            return;

        if (AreAllRoomDoorsLocked(_doorStepRoom))
        {
            RemoveDoorOutlines();
            _trackedRoomDoors.Clear();
            _doorGroupTracking = false;
            return;
        }

        RefreshRoomDoorTargets(_doorStepRoom, step.text, step.buttons);
    }

    private void RefreshRoomDoorTargets(GameObject room, string text, string[] buttons)
    {
        _doorStepRoom = room;
        _doorGroupTracking = false;
        _doorTooltipPositionInitialized = false;
        _trackedRoomDoors.Clear();
        RemoveDoorOutlines();
        HideGroupTrackingIcons();

        LoadIcons(buttons);
        if (_tooltipText != null) _tooltipText.text = text;

        Door[] doors = room != null ? room.GetComponentsInChildren<Door>(true) : null;
        if (doors != null)
        {
            for (int i = 0; i < doors.Length; i++)
            {
                Door door = doors[i];
                if (door == null || door.IsLocked)
                    continue;

                _trackedRoomDoors.Add(door);
                ApplyDoorOutline(door);
            }
        }

        _followElement = null;
        _followObject = null;
        _followText = text;

        if (_trackedRoomDoors.Count <= 0)
            return;

        _doorGroupTracking = true;
        _overlayRoot?.AddToClassList("no-transition");
        MakeOverlayVisible(showFocusFrame: false);

        ClearMaskHole();
    }

    private void ShowRoomFurnitureTargets(string text, string[] buttons)
    {
        if (buttons == null || buttons.Length == 0)
            buttons = new[] { "E" };

        _furnitureStepRoom = ResolveCurrentDoorStepRoom();
        if (_furnitureStepRoom == null)
        {
            ShowCentered(text, buttons);
            return;
        }

        if (AreAllRoomDoorsBarricaded(_furnitureStepRoom))
        {
            if (Time.unscaledTime - _lastAdvanceTime >= 0.1f)
            {
                _lastAdvanceTime = Time.unscaledTime;
                StartCoroutine(DelayedAdvance(0.05f));
            }
            return;
        }

        RefreshRoomFurnitureTargets(_furnitureStepRoom, text, buttons);

        if (_trackedFurnitureTargets.Count == 0)
            ShowCentered(text, buttons);
    }

    private void RefreshTrackedFurnitureTargets(Door changedDoor)
    {
        if (!_active || changedDoor == null || _stepIndex < 0 || _stepIndex >= _steps.Length)
            return;

        TutorialStep step = _steps[_stepIndex];
        if (!IsFurnitureBarricadeStep(step))
            return;

        if (_furnitureStepRoom == null)
            _furnitureStepRoom = ResolveCurrentDoorStepRoom();

        if (_furnitureStepRoom == null || !IsDoorInsideRoom(changedDoor, _furnitureStepRoom))
            return;

        if (AreAllRoomDoorsBarricaded(_furnitureStepRoom))
        {
            RemoveFurnitureOutlines();
            _trackedFurnitureTargets.Clear();
            _furnitureGroupTracking = false;
            _doorTooltipPositionInitialized = false;
            return;
        }

        RefreshRoomFurnitureTargets(_furnitureStepRoom, step.text, step.buttons);
    }

    private void RefreshRoomFurnitureTargets(GameObject room, string text, string[] buttons)
    {
        _furnitureStepRoom = room;
        _furnitureGroupTracking = false;
        _doorTooltipPositionInitialized = false;
        _trackedFurnitureTargets.Clear();
        RemoveFurnitureOutlines();
        HideGroupTrackingIcons();

        LoadIcons(buttons);
        if (_tooltipText != null) _tooltipText.text = text;

        Door[] doors = room != null ? room.GetComponentsInChildren<Door>(true) : null;
        DoorDetector[] detectors = room != null ? room.GetComponentsInChildren<DoorDetector>(true) : null;
        HashSet<DoorDetector> usedDetectors = new HashSet<DoorDetector>();

        if (doors != null && detectors != null)
        {
            for (int i = 0; i < doors.Length; i++)
            {
                Door door = doors[i];
                if (door == null || door.IsBarricaded)
                    continue;

                DoorDetector nearestDetector = FindNearestFurnitureDetectorForDoor(door, detectors, usedDetectors, doors);
                if (nearestDetector == null)
                    continue;

                usedDetectors.Add(nearestDetector);
                _trackedFurnitureTargets.Add(nearestDetector);
                ApplyFurnitureOutline(nearestDetector.gameObject);
            }
        }

        _followElement = null;
        _followObject = null;
        _followText = text;

        if (_trackedFurnitureTargets.Count <= 0)
            return;

        _furnitureGroupTracking = true;
        _overlayRoot?.AddToClassList("no-transition");
        MakeOverlayVisible(showFocusFrame: false);

        ClearMaskHole();
    }

    private DoorDetector FindNearestFurnitureDetectorForDoor(Door door, DoorDetector[] detectors, HashSet<DoorDetector> usedDetectors, Door[] roomDoors)
    {
        Vector3 doorReferencePosition = door.BarricadeAnchor != null ? door.BarricadeAnchor.position : door.transform.position;
        DoorDetector bestUnused = null;
        float bestUnusedDistance = float.MaxValue;
        DoorDetector bestAny = null;
        float bestAnyDistance = float.MaxValue;

        for (int i = 0; i < detectors.Length; i++)
        {
            DoorDetector detector = detectors[i];
            if (detector == null)
                continue;

            GameObject detectorObject = detector.gameObject;
            if (IsDetectorAlreadyBarricadingAnotherDoor(detectorObject, roomDoors, door))
                continue;

            float sqrDistance = (detector.transform.position - doorReferencePosition).sqrMagnitude;
            if (!usedDetectors.Contains(detector) && sqrDistance < bestUnusedDistance)
            {
                bestUnusedDistance = sqrDistance;
                bestUnused = detector;
            }

            if (sqrDistance < bestAnyDistance)
            {
                bestAnyDistance = sqrDistance;
                bestAny = detector;
            }
        }

        return bestUnused != null ? bestUnused : bestAny;
    }

    private static bool IsDetectorAlreadyBarricadingAnotherDoor(GameObject detectorObject, Door[] roomDoors, Door currentDoor)
    {
        if (detectorObject == null || roomDoors == null)
            return false;

        for (int i = 0; i < roomDoors.Length; i++)
        {
            Door roomDoor = roomDoors[i];
            if (roomDoor == null || roomDoor == currentDoor)
                continue;

            if (roomDoor.IsBarricaded && roomDoor.Barricader == detectorObject)
                return true;
        }

        return false;
    }

    private void ShowWorldTarget(GameObject target, string text, string[] buttons)
    {
        if (target == null)
        {
            ShowCentered(text, buttons);
            return;
        }

        LoadIcons(buttons);
        if (_tooltipText != null) _tooltipText.text = text;

        _followObject = target;
        _followText = text;
        _followElement = null;

        // No masks/focus-frame for world-space targets - only tooltip + offscreen arrow.
        _overlayRoot?.AddToClassList("no-transition");
        MakeOverlayVisible(showFocusFrame: false);

        ClearMaskHole();
    }

    // Starts room icon tracking mode: no overlay masks/darkening.
    // Shows the icon + tooltip at the Bounds center, updated per-frame.
    private void ShowRoomIconTracking(string text, string[] buttons)
    {
        LoadIcons(buttons);
        if (_tooltipText != null) _tooltipText.text = text;
        _followText = text;
        _followObject = null;
        _followElement = null;
        _roomIconTracking = true;

        // Show only the tooltip + icon, NOT the overlay masks.
        _overlayRoot.style.display = DisplayStyle.Flex;
        _overlayRoot.style.opacity = 1f;
        _hideGen++;

        // Hide masks and focus frame - we don't want darkening.
        ClearMaskHole();
        if (_focusFrame != null) _focusFrame.style.display = DisplayStyle.None;

        if (_tooltip != null)
        {
            _tooltip.style.display = DisplayStyle.Flex;
            _tooltip.style.opacity = 1f;
            _tooltip.AddToClassList("tooltip-visible");
        }

        if (_roomIconElement != null)
            _roomIconElement.style.display = DisplayStyle.Flex;

        _overlayVisible = true;
    }

    private void UpdateRoomIconTracking()
    {
        var cam = Camera.main;
        if (cam == null || _hideBranchRoomBoundsObject == null) return;

        Vector3 boundsCenter;
        if (!TryGetTrackingIconWorldPosition(_hideBranchRoomBoundsObject, out boundsCenter))
            boundsCenter = _hideBranchRoomBoundsObject.transform.position;
        Vector3 screenPos = cam.WorldToScreenPoint(boundsCenter);

        var root = uiDocument.rootVisualElement;
        float sw = root.layout.width;
        float sh = root.layout.height;

        bool behind = screenPos.z < 0f;

        // Convert screen coords (bottom-left origin) to UI Toolkit coords (top-left origin).
        float uiX = screenPos.x;
        float uiY = sh - screenPos.y;

        const float iconW = 48f;
        const float iconH = 48f;

        if (behind || uiX < -iconW || uiX > sw + iconW || uiY < -iconH || uiY > sh + iconH)
        {
            // Offscreen: show arrow pointing toward the room.
            if (_roomIconElement != null) _roomIconElement.style.display = DisplayStyle.None;

            if (_offscreenArrow != null)
            {
                var center = new Vector2(sw * 0.5f, sh * 0.5f);
                Vector2 proj;
                if (!behind)
                    proj = new Vector2(uiX, uiY);
                else
                    proj = new Vector2(sw - uiX, sh - uiY);

                var dir = (proj - center).normalized;
                float ang = Mathf.Atan2(-(proj.y - center.y), proj.x - center.x) * Mathf.Rad2Deg;
                _offscreenArrow.style.rotate = new StyleRotate(Angle.Degrees(ang));

                float halfW = sw * 0.5f - 24f;
                float halfH = sh * 0.5f - 24f;
                float t = float.MaxValue;
                if (Mathf.Abs(dir.x) > 0.0001f) t = Mathf.Min(t, halfW / Mathf.Abs(dir.x));
                if (Mathf.Abs(dir.y) > 0.0001f) t = Mathf.Min(t, halfH / Mathf.Abs(dir.y));
                if (t == float.MaxValue) t = halfW;
                var pos = center + dir * t;

                const float arrowW = 36f, arrowH = 36f;
                _offscreenArrow.style.left = Mathf.Clamp(pos.x - arrowW * 0.5f, 8f, sw - 8f - arrowW);
                _offscreenArrow.style.top  = Mathf.Clamp(pos.y - arrowH * 0.5f, 8f, sh - 8f - arrowH);
                _offscreenArrow.AddToClassList("show");
            }
        }
        else
        {
            // On-screen: place the icon at the projected position.
            if (_offscreenArrow != null) _offscreenArrow.RemoveFromClassList("show");

            if (_roomIconElement != null)
            {
                _roomIconElement.style.display = DisplayStyle.Flex;
                _roomIconElement.style.left = uiX - iconW * 0.5f;
                _roomIconElement.style.top  = uiY - iconH * 0.5f;
            }

            // Position tooltip below the icon with a slightly larger offset.
            if (_tooltipText != null) _tooltipText.text = _followText;
            PositionTooltip(
                Mathf.Clamp(uiX - 160f, 8f, sw - 8f - 320f),
                uiY + iconH * 0.5f + 16f,
                new Rect(uiX - iconW * 0.5f, uiY - iconH * 0.5f, iconW, iconH));
        }
    }

    // Pre-gunshot steps without a highlight target: full-screen darkening, no
    // focus frame, tooltip pinned centered above the hotbar via Update()'s
    // _fixedHotbarTooltipTracking branch.
    private void ShowPreGunshotTooltip(string text, string[] buttons, VisualElement highlightTarget)
    {
        LoadIcons(buttons);
        if (_tooltipText != null) _tooltipText.text = text;

        _followText = text;
        _followElement = null;
        _followObject = null;
        _fixedHotbarTooltipTracking = true;

        var root = uiDocument.rootVisualElement;
        float sw = root.layout.width;
        float sh = root.layout.height;

        SetMaskFull(sw, sh);
        MakeOverlayVisible(showFocusFrame: false);

        if (_offscreenArrow != null) _offscreenArrow.RemoveFromClassList("show");
    }

    private void ShowHotbarTooltipWithoutDarkening(string text, string[] buttons)
    {
        LoadIcons(buttons);
        if (_tooltipText != null) _tooltipText.text = text;

        _followText = text;
        _followElement = null;
        _followObject = null;
        _fixedHotbarTooltipTracking = true;

        _overlayRoot.style.display = DisplayStyle.Flex;
        _overlayRoot.style.opacity = 1f;
        _hideGen++;

        ClearMaskHole();
        if (_focusFrame != null) _focusFrame.style.display = DisplayStyle.None;
        if (_offscreenArrow != null) _offscreenArrow.RemoveFromClassList("show");

        if (_tooltip != null)
        {
            _tooltip.style.display = DisplayStyle.Flex;
            _tooltip.style.opacity = 1f;
            _tooltip.AddToClassList("tooltip-visible");
        }

        _overlayVisible = true;
    }

    private bool IsPlayerInsideRoomBounds()
    {
        if (_hideBranchRoomBoundsObject == null) return false;

        GameObject player = GameObject.FindGameObjectWithTag("Player");
        if (player == null) return false;

        BoxCollider boxCollider = _hideBranchRoomBoundsObject.GetComponent<BoxCollider>();
        if (boxCollider != null && boxCollider.enabled)
            return boxCollider.bounds.Contains(player.transform.position);

        return (_hideBranchRoomBoundsObject.transform.position - player.transform.position).sqrMagnitude
               <= roomEnterDistance * roomEnterDistance;
    }

    private bool TryResolvePostGunshotBranch(out GameObject room, out GameObject escapeExit, out GameObject escapePoint, out float nearestSafeExitDistance)
    {
        room = null;
        escapeExit = null;
        escapePoint = null;
        nearestSafeExitDistance = float.PositiveInfinity;

        GameObject player = GameObject.FindGameObjectWithTag("Player");
        if (player == null) return false;

        Vector3 playerPos = player.transform.position;

        bool nearSafeExit = IsPlayerNearSafeExit(playerPos, out nearestSafeExitDistance, out escapeExit);
        if (nearSafeExit)
        {
            escapePoint = ResolveNearestEscapePoint(escapeExit.transform.position);
            return true;
        }

        // Important: IsPlayerNearSafeExit can still report the nearest safe exit via out params
        // even when it is farther than the near threshold. Clear these for hide-branch flow.
        escapeExit = null;
        escapePoint = null;

        if (nearestSafeExitDistance < float.PositiveInfinity)
            DLog.Log($"[Tutorial] Nearest safe exit distance: {nearestSafeExitDistance:F2}m (not near enough for skip).");
        else
            DLog.Log("[Tutorial] No safe exit point found for current shooter/player positions.");

        GameObject[] rooms;
        try { rooms = GameObject.FindGameObjectsWithTag("Room"); }
        catch { rooms = new GameObject[0]; }

        if (rooms == null || rooms.Length == 0) return false;

        float bestPlayerDistSqr = float.MaxValue;
        GameObject best = null;

        for (int i = 0; i < rooms.Length; i++)
        {
            GameObject candidate = rooms[i];
            if (candidate == null) continue;

            if (!IsTutorialHideRoomCandidate(candidate))
                continue;

            float yDelta = Mathf.Abs(candidate.transform.position.y - playerPos.y);
            if (yDelta > roomSearchMaxVerticalDelta) continue;

            BoxCollider boundsCollider = GetRoomBoundsCollider(candidate);
            if (boundsCollider != null && boundsCollider.enabled && boundsCollider.bounds.Contains(playerPos))
            {
                room = candidate;
                return true;
            }

            Vector3 referencePosition = boundsCollider != null
                ? boundsCollider.bounds.center
                : candidate.transform.position;

            float playerDistSqr = (referencePosition - playerPos).sqrMagnitude;

            if (playerDistSqr < bestPlayerDistSqr)
            {
                bestPlayerDistSqr = playerDistSqr;
                best = candidate;
            }
        }

        if (best == null) return false;

        room = best;
        return true;
    }

    private static bool IsTutorialHideRoomCandidate(GameObject room)
    {
        if (room == null)
            return false;

        string roomName = room.name;
        if (roomName.IndexOf("Kitchen", StringComparison.OrdinalIgnoreCase) >= 0)
            return false;
        if (roomName.IndexOf("Theater", StringComparison.OrdinalIgnoreCase) >= 0)
            return false;

        return true;
    }

    private static BoxCollider GetRoomBoundsCollider(GameObject room)
    {
        if (room == null)
            return null;

        Transform boundsTransform = room.transform.Find("Bounds");
        if (boundsTransform == null)
            return null;

        return boundsTransform.GetComponent<BoxCollider>();
    }

    private GameObject ResolveNearestEscapePoint(Vector3 fromPosition)
    {
        GameObject[] escapes;
        try { escapes = GameObject.FindGameObjectsWithTag("Escape"); }
        catch { escapes = new GameObject[0]; }

        if (escapes == null || escapes.Length == 0)
            return null;

        float bestSqr = float.MaxValue;
        GameObject best = null;
        for (int i = 0; i < escapes.Length; i++)
        {
            var esc = escapes[i];
            if (esc == null) continue;
            float d = (esc.transform.position - fromPosition).sqrMagnitude;
            if (d < bestSqr)
            {
                bestSqr = d;
                best = esc;
            }
        }

        return best;
    }

    private bool IsPlayerNearSafeExit(Vector3 playerPos, out float nearestSafeExitDistance, out GameObject nearestSafeExit)
    {
        nearestSafeExitDistance = float.PositiveInfinity;
        nearestSafeExit = null;

        GameObject[] exits;
        try { exits = GameObject.FindGameObjectsWithTag("ExitPoint"); }
        catch { exits = new GameObject[0]; }

        if (exits == null || exits.Length == 0)
            return false;

        var shooter = Shooter.CachedInstance;
        bool hasShooter = shooter != null;
        Vector3 shooterPos = hasShooter ? shooter.transform.position : Vector3.zero;

        float dangerSqr = safeExitDangerDistance * safeExitDangerDistance;

        for (int i = 0; i < exits.Length; i++)
        {
            var exit = exits[i];
            if (exit == null) continue;

            Vector3 exitPos = exit.transform.position;
            float playerDistSqr = (exitPos - playerPos).sqrMagnitude;

            if (hasShooter)
            {
                float shooterDistSqr = (exitPos - shooterPos).sqrMagnitude;
                if (shooterDistSqr <= dangerSqr) continue;
                if (playerDistSqr >= shooterDistSqr) continue;
            }

            float playerDist = Mathf.Sqrt(playerDistSqr);
            if (playerDist < nearestSafeExitDistance)
            {
                nearestSafeExitDistance = playerDist;
                nearestSafeExit = exit;
            }
        }

        if (nearestSafeExitDistance == float.PositiveInfinity)
            return false;

        return nearestSafeExitDistance <= safeExitNearDistance;
    }


    // Display

    // Highlights a specific UI element with a darkened border around it.
    private void ShowHighlight(VisualElement target, string text, string[] buttons)
    {
        if (target == null) { ShowCentered(text, buttons); return; }

        LoadIcons(buttons);
        if (_tooltipText != null) _tooltipText.text = text;

        var root = uiDocument.rootVisualElement;
        float sw = root.layout.width;
        float sh = root.layout.height;

        var wb           = target.worldBound;
        var overlayBound = _overlayRoot.worldBound;

        float holeLeft   = wb.x - overlayBound.x;
        float holeTop    = wb.y - overlayBound.y;
        float holeWidth  = wb.width;
        float holeHeight = wb.height;
        const float pad  = 6f;

        MakeOverlayVisible(showFocusFrame: true);
        SetMaskHole(sw, sh);
        SetRect(_focusFrame, holeLeft - pad, holeTop - pad, holeWidth + pad * 2, holeHeight + pad * 2);
        PositionTooltip(Mathf.Clamp(holeLeft, 8, sw - 8 - 320), holeTop + holeHeight + 10f, wb);
    }

    // Shows a full-screen darkened overlay with a centered tooltip (no element highlight).
    private void ShowCentered(string text, string[] buttons, int retries = 5)
    {
        if (_overlayRoot == null) return;

        var root = uiDocument.rootVisualElement;
        float sw = root.layout.width;
        float sh = root.layout.height;

        if (sw <= 0 || sh <= 0)
        {
            if (retries > 0)
                root.schedule.Execute(() => ShowCentered(text, buttons, retries - 1)).StartingIn(50);
            return;
        }

        LoadIcons(buttons);
        if (_tooltipText != null) _tooltipText.text = text;

        SetMaskFull(sw, sh);

        MakeOverlayVisible(showFocusFrame: false);
        CenterTooltip(sw, sh);
    }

    private void CenterTooltip(float sw, float sh, int retries = 5)
    {
        if (_tooltip == null) return;

        float tw = _tooltip.layout.width;
        float th = _tooltip.layout.height;

        if ((tw <= 0 || th <= 0) && retries > 0)
        {
            uiDocument.rootVisualElement.schedule
                .Execute(() => CenterTooltip(sw, sh, retries - 1))
                .StartingIn(16);
            // Provisional placement using fallback size so the tooltip isn't visibly offset.
            tw = tw > 0 ? tw : 240f;
            th = th > 0 ? th : 80f;
        }

        float left = Mathf.Max(8f, (sw - tw) * 0.5f);
        float top  = Mathf.Max(8f, (sh - th) * 0.5f);
        _tooltip.style.left = left;
        _tooltip.style.top  = top;
    }

    // Makes the overlay visible. Increments _hideGen first so any scheduled
    // display:none from a previous HideOverlay() call becomes a no-op.
    private void MakeOverlayVisible(bool showFocusFrame)
    {
        _hideGen++;

        _overlayRoot.style.display = DisplayStyle.Flex;
        _overlayRoot.style.opacity = 1f;
        _overlayRoot.AddToClassList("overlay-visible");

        if (_focusFrame != null)
        {
            _focusFrame.style.display = showFocusFrame ? DisplayStyle.Flex : DisplayStyle.None;
            _focusFrame.style.opacity = showFocusFrame ? 1f : 0f;
            if (showFocusFrame) _focusFrame.AddToClassList("focus-visible");
            else _focusFrame.RemoveFromClassList("focus-visible");
        }

        if (_tooltip != null)
        {
            _tooltip.style.display = DisplayStyle.Flex;
            _tooltip.style.opacity = 1f;
            _tooltip.AddToClassList("tooltip-visible");
        }

        _overlayVisible = true;
    }

    private void HideOverlay()
    {
        if (_overlayRoot == null) return;

        _overlayRoot.RemoveFromClassList("overlay-visible");
        _overlayRoot.style.opacity = 0f;

        if (_focusFrame != null)
        {
            _focusFrame.RemoveFromClassList("focus-visible");
            _focusFrame.style.opacity = 0f;
        }
        if (_tooltip != null)
        {
            _tooltip.RemoveFromClassList("tooltip-visible");
            _tooltip.style.opacity = 0f;
        }

        // Schedule display:none after the CSS fade-out transition (220ms).
        // The _hideGen token ensures this is cancelled if MakeOverlayVisible() is
        // called before the timer fires.
        int gen = ++_hideGen;
        uiDocument.rootVisualElement.schedule
            .Execute(() => { if (_hideGen == gen) _overlayRoot.style.display = DisplayStyle.None; })
            .StartingIn(220);

        _overlayVisible = false;
        _followElement = null;
        _followObject = null;
        _furnitureGroupTracking = false;
        _doorGroupTracking = false;
        _doorTooltipPositionInitialized = false;
        _roomIconTracking = false;
        if (_roomIconElement != null) _roomIconElement.style.display = DisplayStyle.None;
        HideGroupTrackingIcons();
        if (_offscreenArrow != null) _offscreenArrow.RemoveFromClassList("show");
    }

    private void PositionTooltip(float left, float top, Rect? avoid = null)
    {
        if (_tooltip == null || uiDocument == null) return;

        var root = uiDocument.rootVisualElement;
        float sw = root.layout.width;
        float sh = root.layout.height;
        float tw = _tooltip.layout.width  > 0 ? _tooltip.layout.width  : 320f;
        float th = _tooltip.layout.height > 0 ? _tooltip.layout.height : 120f;

        left = Mathf.Clamp(left, 8f, Mathf.Max(8f, sw - 8f - tw));

        if (avoid.HasValue)
        {
            var a = avoid.Value;
            float below = a.y + a.height + 8f;
            float above = a.y - th - 8f;

            bool canPlaceBelow = below + th <= sh - 8f;
            bool canPlaceAbove = above >= 8f;

            // If caller requested a position below the target, prefer below first.
            bool prefersBelow = top >= a.y + a.height * 0.5f;

            if (prefersBelow)
            {
                if (canPlaceBelow) top = below;
                else if (canPlaceAbove) top = above;
                else top = (a.y > (sh - (a.y + a.height))) ? 8f : Mathf.Max(8f, sh - th - 8f);
            }
            else
            {
                if (canPlaceAbove) top = above;
                else if (canPlaceBelow) top = below;
                else top = (a.y > (sh - (a.y + a.height))) ? 8f : Mathf.Max(8f, sh - th - 8f);
            }
        }
        else if (top + th > sh)
        {
            top = Mathf.Max(8f, sh - th - 8f);
        }

        // Final vertical clamp as a safety net.
        top = Mathf.Clamp(top, 8f, Mathf.Max(8f, sh - 8f - th));

        _tooltip.style.left = left;
        _tooltip.style.top  = top;

        if (_tooltip.layout.width <= 0)
            root.schedule.Execute(() => PositionTooltip(left, top, avoid)).StartingIn(50);
    }

    private void PositionFixedTrackingTooltip(float sw, float sh)
    {
        if (_tooltipText != null)
            _tooltipText.text = _followText;

        float left = sw * 0.5f - 160f;
        float top = Mathf.Clamp(96f, 8f, Mathf.Max(8f, sh - 128f));

        if (uiDocument != null)
        {
            VisualElement hotbar = uiDocument.rootVisualElement.Q("hotbar");
            if (hotbar != null)
            {
                Rect hotbarBounds = hotbar.worldBound;
                if (hotbarBounds.width > 0f && hotbarBounds.height > 0f)
                {
                    float tooltipWidth = _tooltip != null && _tooltip.layout.width > 0f ? _tooltip.layout.width : 320f;
                    float tooltipHeight = _tooltip != null && _tooltip.layout.height > 0f ? _tooltip.layout.height : 120f;
                    left = hotbarBounds.x + (hotbarBounds.width - tooltipWidth) * 0.5f;
                    top = hotbarBounds.y - tooltipHeight - 16f;
                }
            }
        }

        PositionTooltip(
            Mathf.Clamp(left, 8f, Mathf.Max(8f, sw - 8f - 320f)),
            Mathf.Clamp(top, 8f, Mathf.Max(8f, sh - 128f)));

        if (_tooltip != null)
        {
            _tooltip.style.display = DisplayStyle.Flex;
            _tooltip.style.opacity = 1f;
            _tooltip.AddToClassList("tooltip-visible");
        }
    }

    private void EnsureGroupTrackingIconCount(int count)
    {
        if (_groupTrackingIcons.Count >= count)
            return;

        DLog.LogWarning($"[Tutorial] Requested {count} tracking icons, but only {_groupTrackingIcons.Count} are defined in MainUI.uxml.");
    }

    private void HideGroupTrackingIcons()
    {
        for (int i = 0; i < _groupTrackingIcons.Count; i++)
            _groupTrackingIcons[i].style.display = DisplayStyle.None;
    }

    private void UpdateGroupTrackingIcons(IList<Vector3> worldPositions, Camera cam, float sw, float sh)
    {
        if (cam == null || worldPositions == null)
            return;

        EnsureGroupTrackingIconCount(worldPositions.Count);

        for (int i = 0; i < _groupTrackingIcons.Count; i++)
        {
            if (i >= worldPositions.Count)
            {
                _groupTrackingIcons[i].style.display = DisplayStyle.None;
                continue;
            }

            Vector3 screenPos = cam.WorldToScreenPoint(worldPositions[i]);
            if (screenPos.z < 0f)
            {
                _groupTrackingIcons[i].style.display = DisplayStyle.None;
                continue;
            }

            float uiX = screenPos.x;
            float uiY = sh - screenPos.y;
            const float iconW = 48f;
            const float iconH = 48f;

            bool offscreen = uiX < -iconW || uiX > sw + iconW || uiY < -iconH || uiY > sh + iconH;
            if (offscreen)
            {
                _groupTrackingIcons[i].style.display = DisplayStyle.None;
                continue;
            }

            _groupTrackingIcons[i].style.display = DisplayStyle.Flex;
            _groupTrackingIcons[i].style.left = uiX - iconW * 0.5f;
            _groupTrackingIcons[i].style.top = uiY - iconH * 0.5f;
        }
    }

    private bool TryGetTrackingIconWorldPosition(Door door, out Vector3 worldPosition)
    {
        if (door == null)
        {
            worldPosition = Vector3.zero;
            return false;
        }

        return TryGetTrackingIconWorldPosition(door.gameObject, out worldPosition);
    }

    private bool TryGetTrackingIconWorldPosition(GameObject target, out Vector3 worldPosition)
    {
        if (target == null)
        {
            worldPosition = Vector3.zero;
            return false;
        }

        Renderer[] renderers = target.GetComponentsInChildren<Renderer>(true);
        bool hasBounds = false;
        Bounds bounds = default;

        for (int i = 0; i < renderers.Length; i++)
        {
            Renderer renderer = renderers[i];
            if (renderer == null)
                continue;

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

        if (hasBounds)
        {
            worldPosition = bounds.center;
            return true;
        }

        worldPosition = target.transform.position + Vector3.up * 0.75f;
        return true;
    }

    // Binding

    private bool EnsureBindings()
    {
        if (_bindingsDone && _overlayRoot != null && uiDocument != null) return true;

        if (uiDocument == null && UIManager.Instance != null)
            uiDocument = UIManager.Instance.Root;
        if (uiDocument == null)
        {
            DLog.LogWarning("[Tutorial] EnsureBindings: no UIDocument found.");
            return false;
        }

        var root = uiDocument.rootVisualElement;
        if (root == null) return false;

        _overlayRoot = root.Q("tutorial-overlay");
        if (_overlayRoot == null)
        {
            DLog.LogWarning("[Tutorial] EnsureBindings: 'tutorial-overlay' element not found in UXML.");
            return false;
        }

        // Start hidden.
        _overlayRoot.style.display = DisplayStyle.None;
        _overlayRoot.style.opacity = 0f;

        _maskSolid = _overlayRoot.Q("mask-solid");
        _focusFrame = _overlayRoot.Q("focus-frame");
        _tooltip    = _overlayRoot.Q("tooltip");
        _tooltipText        = _overlayRoot.Q<Label>("tooltip-text");
        _tooltipIconSingle  = _overlayRoot.Q("tooltip-icon-single");
        _tooltipIconsWasd   = _overlayRoot.Q("tooltip-icons-wasd");
        _btnSingle = _overlayRoot.Q<Label>("icon-single");
        _btnW      = _overlayRoot.Q<Label>("icon-w");
        _btnA      = _overlayRoot.Q<Label>("icon-a");
        _btnS      = _overlayRoot.Q<Label>("icon-s");
        _btnD      = _overlayRoot.Q<Label>("icon-d");
        _offscreenArrow = _overlayRoot.Q("offscreen-arrow");
        _rootElement    = root;

        _roomIconElement = _overlayRoot.Q<VisualElement>("room-tracking-icon");
        if (_roomIconElement != null)
        {
            _roomIconElement.style.display = DisplayStyle.None;
            if (trackingIcon != null)
                _roomIconElement.style.backgroundImage = new StyleBackground(trackingIcon);
        }

        _groupTrackingIcons.Clear();
        for (int i = 0; i < 8; i++)
        {
            var icon = _overlayRoot.Q<VisualElement>($"group-tracking-icon-{i}");
            if (icon == null)
                continue;

            icon.style.display = DisplayStyle.None;
            if (trackingIcon != null)
                icon.style.backgroundImage = new StyleBackground(trackingIcon);
            _groupTrackingIcons.Add(icon);
        }

        var closeBtn = _overlayRoot.Q<Button>("tooltip-close");
        if (closeBtn != null) closeBtn.clicked += StopTutorial;

        _bindingsDone = true;
        return true;
    }
}
