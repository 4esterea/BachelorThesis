using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.UIElements;

public class UIManager : MonoBehaviour
{
    [Header("References")] 
    [SerializeField] private UnityEngine.UI.Image crosshair;
    [SerializeField] private TextMeshProUGUI interactText;
    [SerializeField] private GameObject interactionPanel;
    [SerializeField] private TextMeshProUGUI charName;
    [SerializeField] private GameObject dialogueNameContainer;
    [SerializeField] private TextMeshProUGUI message;
    [SerializeField] private UIDocument root;
    [Header("Dialogue Window Settings")]
    [SerializeField] private float defaultLetterDisplayTime = 0.1f;
    [SerializeField] private float skipLetterDisplayTime = 0.01f;
    [SerializeField] private float jitterStrength = 10f;
    [Header("Color Settings")]
    [SerializeField] private Color angryColor;
    [SerializeField] private Color taskColor;
    [Header("Interaction Crosshair Settings")]
    [SerializeField] private float interactionCrosshairSize = 10f;
    [SerializeField] private float potentialGrabCrosshairSize = 14f;
    [SerializeField] private float grabbingCrosshairSize = 16f;
    [SerializeField] private float defaultCrosshairSize = 5f;   
    [SerializeField] private float crosshairAnimationSpeed = 0.5f;
    [SerializeField] private float defaultCrosshairAlpha = 0.4f;
    [SerializeField] private float interactionCrosshairAlpha = 0.8f;
    [SerializeField] private float defaultInteractionTextAlpha = 0f;
    [SerializeField] private float targetInteractionTextAlpha = 1f;
    [SerializeField] private bool debugCrosshairPriority = false;
    [Header("Debug Settings")]
    [SerializeField] private bool debugCrosshairVerbose = false;
    [SerializeField] private Sprite interactionCrosshairSprite;
    [SerializeField] private Sprite grabbingCrosshairSprite;
    [Header("Hotbar Settings")]
    [SerializeField] private int hotbarSize = 5;
    private VisualElement hotbar;
    private List<VisualElement> hotslots = new List<VisualElement>();
    private VisualElement phoneSlot;
    private VisualElement phoneSlotIcon;
    private VisualElement grabLineContainer;
    private List<VisualElement> grabLineSegments;
    [Header("Barricade Icon Settings")]
    [SerializeField] private Sprite barricadeIconSprite;
    
    [Header("Grab Line Settings")]
    [SerializeField] private int grabLineSegmentCount = 12;
    [SerializeField] private float grabLineSegmentLength = 8f;
    [SerializeField] private float grabLineSegmentThickness = 4f;
    [SerializeField] private Color grabLineColor = new Color(1f, 1f, 0f, 0.95f);

    [Header("Screen Transition")]
    [SerializeField] private float fadeInDuration = 0.6f;
    [SerializeField] private float fadeOutDuration = 0.4f;

    private VisualElement _fadeOverlay;
    private bool _isFading;
    private VisualElement _pauseOverlay;

    private DialogueVertexAnimator _dialogueVertexAnimator;

    private string _displayText = "";
    private string _defaultInteractionPrompt = "[E]";
    private string _interactionPromptOverride;
    
    private bool _crosshairIsDefault = true;
    
    private Coroutine _crosshairInteractionAnimation;
    private Coroutine _crosshairDefaultAnimation;
    private Sprite _defaultCrosshairSprite;
    private bool _isGrabbingCrosshair = false;
    // Sprite switch delay removed; sprite changes now handled by animation coroutine
    // private Coroutine _spriteDelayCoroutine; // removed
    private CrosshairType _lastActiveCrosshair = CrosshairType.Default;
    private enum CrosshairType { Default = 0, Interaction = 1, PotentialGrab = 2, Barricade = 3, Grabbing = 4 }
        [SerializeField] private float barricadeCrosshairSize = 16f;
    private bool[] _crosshairRequests = new bool[Enum.GetValues(typeof(CrosshairType)).Length];
    
    public static UIManager Instance { get; private set; }
    public UIDocument Root => root;

    public bool DebugCrosshairPriority => debugCrosshairPriority;
    public bool DebugCrosshairVerbose => debugCrosshairVerbose;
    
    private void Awake()
    {
        if (Instance == null)
        {
            Instance = this;
        }

        if (Instance == this && GetComponent<MainMenuController>() == null)
        {
            gameObject.AddComponent<MainMenuController>();
        }

        if (debugCrosshairVerbose)
        {
            DLog.Log($"UIManager DEBUG: Awake. crosshair assigned? {crosshair != null}");
        }
    }

    private int _verboseFrameCounter = 0;
    private void Update()
    {
        if (!debugCrosshairVerbose) return;
        _verboseFrameCounter++;
        if (_verboseFrameCounter % 120 != 0) return; // log every ~2 seconds at 60FPS
        string reqs = string.Join(",", Array.ConvertAll(_crosshairRequests, b => b ? "1" : "0"));
        string spriteName = crosshair?.sprite?.name ?? "<null>";
        Vector2 size = crosshair?.rectTransform?.sizeDelta ?? Vector2.zero;
        DLog.Log($"UIManager VERBOSE: Update sample - active={_lastActiveCrosshair} requests=[{reqs}] sprite={spriteName} size={size}");
    }


    private void Start()
    {
        _dialogueVertexAnimator = new DialogueVertexAnimator(message, charName);
        if (interactText != null && !string.IsNullOrEmpty(interactText.text))
        {
            _defaultInteractionPrompt = interactText.text;
        }

        DefaultInteractionUI();
        if (root != null && root.rootVisualElement != null)
        {
            hotbar = root.rootVisualElement.Q<VisualElement>("hotbar");
            InitializeHotbar();
            BindGrabLineElements();
        }

        bool inMainMenu = GameManager.Instance != null && GameManager.Instance.CurrentPhase == GamePhase.MainMenu;
        SetHotbarVisible(!inMainMenu);
        
        if (InventoryManager.Instance != null)
        {
            InventoryManager.Instance.OnInventoryChangedEvent += UpdateHotbarUI;
            UpdateHotbarUI();
        }
        
        FurnitureGrabber.OnGrabUpdate += UpdateGrabLine;
        FurnitureGrabber.OnGrabUpdate += UpdateGrabCrosshair;
        
        // Grab default sprite (fallback)
        if (crosshair != null) _defaultCrosshairSprite = crosshair.sprite;
        // Auto load resources if not assigned in inspector
        if (interactionCrosshairSprite == null)
        {
            interactionCrosshairSprite = Resources.Load<Sprite>("Images/crosshair_hand");
        }
        if (grabbingCrosshairSprite == null)
        {
            grabbingCrosshairSprite = Resources.Load<Sprite>("Images/crosshair_grab");
        }
        if (barricadeIconSprite == null)
        {
            barricadeIconSprite = Resources.Load<Sprite>("Images/barricade_icon");
        }

        // --- Screen fade overlay (styled via USS #screen-fade) ---
        if (root != null && root.rootVisualElement != null)
        {
            _fadeOverlay = new VisualElement();
            _fadeOverlay.name = "screen-fade";
            _fadeOverlay.pickingMode = PickingMode.Ignore;
            root.rootVisualElement.Add(_fadeOverlay);
            StartCoroutine(FadeInCoroutine());

        }

        // --- Pause menu ---
        if (root != null && root.rootVisualElement != null)
        {
            _pauseOverlay = root.rootVisualElement.Q<VisualElement>("pause-overlay");
            if (_pauseOverlay != null)
            {
                _pauseOverlay.style.display = DisplayStyle.None;

                _pauseOverlay.Q<UnityEngine.UIElements.Button>("btn-resume")?.RegisterCallback<ClickEvent>(_ =>
                {
                    GameManager.Instance?.ResumeGame();
                });
                _pauseOverlay.Q<UnityEngine.UIElements.Button>("btn-pause-restart")?.RegisterCallback<ClickEvent>(_ =>
                {
                    GameManager.Instance?.ResumeGame();
                    GameManager.Instance?.RestartGame();
                });
                _pauseOverlay.Q<UnityEngine.UIElements.Button>("btn-pause-main-menu")?.RegisterCallback<ClickEvent>(_ =>
                {
                    GameManager.Instance?.ResumeGame();
                    GameManager.Instance?.ReturnToMainMenu();
                });
            }
        }
    }

    public void SetHotbarVisible(bool visible)
    {
        if (root == null || root.rootVisualElement == null)
            return;

        if (hotbar == null)
            hotbar = root.rootVisualElement.Q<VisualElement>("hotbar");

        if (hotbar != null)
            hotbar.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
    }

    private void OnDestroy()
    {
        FurnitureGrabber.OnGrabUpdate -= UpdateGrabLine;
        FurnitureGrabber.OnGrabUpdate -= UpdateGrabCrosshair;
    }

    // Removed Update() loop for world-block markers; crosshair is used as barricade indicator instead

    // ShowBarricadeIconForObject removed since crosshair-based indicator is used.

    // HideBarricadeIcon removed; not needed.

    // HideBarricadeIconForObject removed; no world icon support.
    
    private void UpdateGrabLine(bool isGrabbing, Vector3 grabPoint, Vector3 screenCenter)
    {
        if (grabLineContainer == null || grabLineSegments == null) return;
        
        if (isGrabbing)
        {
            grabLineContainer.style.display = DisplayStyle.Flex;
            for (int i = 0; i < grabLineSegments.Count; i++)
                grabLineSegments[i].style.display = DisplayStyle.Flex;

            // Convert world positions to screen space for UI rendering
            Camera cam = Camera.main;
            if (cam != null)
            {
                Vector3 screenGrabPoint = cam.WorldToScreenPoint(grabPoint);
                Vector3 screenCenterPoint = cam.WorldToScreenPoint(screenCenter);
                Vector2 uiGrabPoint = new Vector2(screenGrabPoint.x, Screen.height - screenGrabPoint.y);
                Vector2 uiCenterPoint = new Vector2(screenCenterPoint.x, Screen.height - screenCenterPoint.y);
                
                // Place segments along direction from center to grabbed point
                for (int i = 0; i < grabLineSegments.Count; i++)
                {
                    float t = (i + 0.5f) / grabLineSegments.Count; // center of each segment
                    float segX = Mathf.Lerp(uiCenterPoint.x, uiGrabPoint.x, t);
                    float segY = Mathf.Lerp(uiCenterPoint.y, uiGrabPoint.y, t);
                    var seg = grabLineSegments[i];
                    seg.style.left = segX - (grabLineSegmentLength / 2f);
                    seg.style.top = segY - (grabLineSegmentThickness / 2f); // center the segment vertically
                    seg.style.width = grabLineSegmentLength;
                }
            }
        }
        else
        {
            grabLineContainer.style.display = DisplayStyle.None;
            for (int i = 0; i < grabLineSegments.Count; i++)
                grabLineSegments[i].style.display = DisplayStyle.None;
        }
    }

    private void UpdateGrabCrosshair(bool isGrabbing, Vector3 grabPoint, Vector3 screenCenter)
    {
        if (crosshair == null)
            return;

        if (isGrabbing)
        {
            _isGrabbingCrosshair = true;
            RequestCrosshair(CrosshairType.Grabbing);
            // No world-space barricade icons; ensure barricade crosshair is released
            ReleaseCrosshair(CrosshairType.Barricade);
        }
        else
        {
            // release grabbing state and restore default; Interaction may re-apply interaction if still hovered
            _isGrabbingCrosshair = false;
            ReleaseCrosshair(CrosshairType.Grabbing);
        }
    }

    private void InitializeHotbar()
    {
        hotslots.Clear();
        if (hotbar == null)
            return;

        for (int i = 0; i < hotbarSize; i++)
        {
            var slot = hotbar.Q<VisualElement>($"hotslot-{i}");
            if (slot == null)
                continue;

            var icon = slot.Q<VisualElement>($"slot-icon-{i}");
            if (icon != null)
                icon.style.display = DisplayStyle.None;

            slot.style.width = StyleKeyword.Null;
            slot.style.height = StyleKeyword.Null;

            hotslots.Add(slot);
        }

        phoneSlot = hotbar.Q<VisualElement>("hotslot-phone");
        phoneSlotIcon = hotbar.Q<VisualElement>("slot-icon-phone");

        int phoneSlotDisplayNumber = InventoryManager.Instance != null
            ? InventoryManager.Instance.GetPhoneSlotIndex() + 1
            : hotbarSize + 1;
        if (phoneSlot != null)
        {
            var phoneNumber = phoneSlot.Q<Label>(className: "slot-number");
            if (phoneNumber != null)
                phoneNumber.text = phoneSlotDisplayNumber.ToString();
        }

        if (phoneSlotIcon != null)
            phoneSlotIcon.style.display = DisplayStyle.None;
    }

    private void BindGrabLineElements()
    {
        grabLineSegments = new List<VisualElement>(grabLineSegmentCount);
        if (root == null || root.rootVisualElement == null)
            return;

        grabLineContainer = root.rootVisualElement.Q<VisualElement>("grab-line-container");
        if (grabLineContainer == null)
            return;

        grabLineContainer.style.display = DisplayStyle.None;

        for (int i = 0; i < grabLineSegmentCount; i++)
        {
            var seg = grabLineContainer.Q<VisualElement>($"grab-line-seg-{i}");
            if (seg == null)
                continue;

            seg.style.width = grabLineSegmentLength;
            seg.style.height = grabLineSegmentThickness;
            seg.style.backgroundColor = grabLineColor;
            seg.style.display = DisplayStyle.None;
            grabLineSegments.Add(seg);
        }
    }

    private void UpdateHotbarUI()
    {
        if (InventoryManager.Instance == null) return;
        
        int currentSlot = InventoryManager.Instance.GetSelectedSlot();
        
        for (int i = 0; i < hotbarSize; i++)
        {
            if (i >= hotslots.Count || hotslots[i] == null)
                continue;

            var icon = hotslots[i].Q<VisualElement>($"slot-icon-{i}");
            if (icon == null)
                continue;
            
            // Update selection
            if (i == currentSlot)
                hotslots[i].AddToClassList("selected");
            else
                hotslots[i].RemoveFromClassList("selected");
            
            // Update icon
            GameObject slotItem = InventoryManager.Instance.GetItem(i);
            if (slotItem != null)
            {
                var itemPickup = slotItem.GetComponent<ItemPickup>();
                if (itemPickup != null && itemPickup.ItemIcon != null)
                {
                    icon.style.backgroundImage = new StyleBackground(itemPickup.ItemIcon);
                    icon.style.display = DisplayStyle.Flex;
                }
                else
                {
                    icon.style.backgroundImage = null;
                    icon.style.display = DisplayStyle.None;
                }
            }
            else
            {
                icon.style.backgroundImage = null;
                icon.style.display = DisplayStyle.None;
            }
        }

            if (phoneSlot != null && phoneSlotIcon != null)
            {
            int phoneSlotIndex = InventoryManager.Instance.GetPhoneSlotIndex();
            if (currentSlot == phoneSlotIndex)
            {
                phoneSlot.AddToClassList("selected");
            }
            else
            {
                phoneSlot.RemoveFromClassList("selected");
            }

            GameObject currentPhone = InventoryManager.Instance.GetPhoneItem();
            if (currentPhone != null)
            {
                var phonePickup = currentPhone.GetComponent<ItemPickup>();
                if (phonePickup != null && phonePickup.ItemIcon != null)
                {
                    phoneSlotIcon.style.backgroundImage = new StyleBackground(phonePickup.ItemIcon);
                    phoneSlotIcon.style.display = DisplayStyle.Flex;
                }
                else
                {
                    phoneSlotIcon.style.backgroundImage = null;
                    phoneSlotIcon.style.display = DisplayStyle.None;
                }
            }
            else
            {
                phoneSlotIcon.style.backgroundImage = null;
                phoneSlotIcon.style.display = DisplayStyle.None;
            }
        }
    }



    public void HideInteractionUI(bool state)
    {
        interactText.gameObject.SetActive(!state);
        crosshair.gameObject.SetActive(!state);
        
        if (!state)
        {
            DefaultInteractionUI();
        }
    }


    private void DefaultInteractionUI()
    {
        crosshair.rectTransform.sizeDelta = new Vector2(defaultCrosshairSize, defaultCrosshairSize);
        crosshair.color = new Color(1, 1, 1, defaultCrosshairAlpha);
        interactText.color = new Color(1, 1, 1, defaultInteractionTextAlpha);
        ApplyInteractionPrompt();
        if (_defaultCrosshairSprite == null && crosshair != null)
            _defaultCrosshairSprite = crosshair.sprite;
        _crosshairIsDefault = true;
        // clear any current crosshair requests, go to default
        for (int i = 0; i < _crosshairRequests.Length; i++) _crosshairRequests[i] = false;
        UpdateActiveCrosshair();
        
        _crosshairInteractionAnimation = null;
        _crosshairDefaultAnimation = null;
        // Clear barricade crosshair request when resetting
        ReleaseCrosshair(CrosshairType.Barricade);
    }
    
    
    private Coroutine typeRoutine = null;
    private DialogueParameters currentDialogue;
    private int currentDialogueIndex = 0;

    private void EnsureCoroutineStopped(ref Coroutine routine)
    {
        if (routine != null)
        {
            StopCoroutine(routine);
            routine = null;
        }
    }

    public void StartDialogue(DialogueParameters dialogue, int startIndex = 0)
    {
        EnsureCoroutineStopped(ref typeRoutine);
        _dialogueVertexAnimator.textAnimating = false;
        _dialogueVertexAnimator.SkipToEndOfCurrentMessage(); // Make sure any previous animation is properly terminated
    
        // Clear the message text first to force a full refresh
        message.text = "";
        message.ForceMeshUpdate();
    
        currentDialogue = dialogue;
        currentDialogueIndex = startIndex;
        StartCoroutine(_dialogueVertexAnimator.AnimateTextStatic(charName.text, TextAnimationType.shake));
        DisplayCurrentLine();
    }

    public void DisplayCurrentLine()
    {
        if (currentDialogue == null || currentDialogueIndex >= currentDialogue.line.Length)
        {
            // End of dialogue
            return;
        }

        // Stop any active animations and force a reset
        EnsureCoroutineStopped(ref typeRoutine);
        _dialogueVertexAnimator.Reset();
    
        // Clear the text specifically before setting the new line
        message.text = "";
        message.ForceMeshUpdate();
    
        string currentLine = currentDialogue.line[currentDialogueIndex];
        List<DialogueCommand> commands = DialogueUtility.ProcessInputString(currentLine, out string totalTextMessage);
    
        DialogueManager.IsMessageInProgress = true;
        // Start typing animation with callback when animation completes
        typeRoutine = StartCoroutine(_dialogueVertexAnimator.AnimateTextIn(commands, totalTextMessage, OnLineComplete));
    }

    private void OnLineComplete()
    {
        DialogueManager.EndMessage(out var newIndex);
        currentDialogueIndex = newIndex;
    }

    
    public void ShowDialoguePanel(bool state)
    {
        interactionPanel.SetActive(state);
    }
    
    public void SetDialogueName(string nameOfCharacter)
    {
        if (charName == null)
            return;

        string displayName = string.IsNullOrWhiteSpace(nameOfCharacter)
            ? string.Empty
            : nameOfCharacter.Trim();

        charName.text = displayName;
        UpdateDialogueNameVisibility(!string.IsNullOrEmpty(displayName));
    }
    
    public void SetDialogueColor(Color color)
    {
        charName.color = color;
        message.color = color;
    }

    private void UpdateDialogueNameVisibility(bool visible)
    {
        GameObject target = ResolveDialogueNameContainer();
        if (target != null)
            target.SetActive(visible);
    }

    private GameObject ResolveDialogueNameContainer()
    {
        if (dialogueNameContainer != null)
            return dialogueNameContainer;

        if (charName == null)
            return null;

        Transform parent = charName.transform.parent;
        if (parent != null && parent.gameObject != interactionPanel)
            return parent.gameObject;

        return charName.gameObject;
    }
    
    public void SetCrosshairToInteraction(string promptText = null)
    {
        SetInteractionPromptOverride(promptText);
        // Request the interaction crosshair (higher priority than default but lower than grab/potential grab)
        // Ensure potential-grab is not active when showing interaction
        ReleaseCrosshair(CrosshairType.PotentialGrab);
        ReleaseCrosshair(CrosshairType.Barricade);
        RequestCrosshair(CrosshairType.Interaction);
    }
    public void SetCrosshairToDefault()
    {
        if (debugCrosshairVerbose) DLog.Log("UIManager DEBUG: SetCrosshairToDefault");
        SetInteractionPromptOverride(null);
        // Release higher-priority requests and let priority choose default if nothing else active
        ReleaseCrosshair(CrosshairType.Interaction);
        ReleaseCrosshair(CrosshairType.PotentialGrab);
        ReleaseCrosshair(CrosshairType.Barricade);
        // If nothing else, ApplyCrosshair will show default
        UpdateActiveCrosshair();
    }
    public void SetCrosshairToGrabbing()
    {
        if (debugCrosshairVerbose) DLog.Log("UIManager DEBUG: SetCrosshairToGrabbing");
        SetInteractionPromptOverride(null);
        ReleaseCrosshair(CrosshairType.Barricade);
        RequestCrosshair(CrosshairType.Grabbing);
    }
        

    public void SetCrosshairToPotentialGrab()
    {
        if (debugCrosshairPriority) DLog.Log("UIManager: Request PotentialGrab");
        SetInteractionPromptOverride(null);
        // Prevent interaction priority from blocking potential-grab; clear interaction
        ReleaseCrosshair(CrosshairType.Interaction);
        ReleaseCrosshair(CrosshairType.Barricade);
        RequestCrosshair(CrosshairType.PotentialGrab);
    }

    public void SetCrosshairToBarricade()
    {
        if (debugCrosshairPriority) DLog.Log("UIManager: Request Barricade");
        SetInteractionPromptOverride(null);
        // Barricade is higher priority than interaction & potential grab
        ReleaseCrosshair(CrosshairType.Interaction);
        ReleaseCrosshair(CrosshairType.PotentialGrab);
        RequestCrosshair(CrosshairType.Barricade);
    }

    public void SetInteractionPromptOverride(string promptText)
    {
        _interactionPromptOverride = string.IsNullOrEmpty(promptText) ? null : promptText;
        ApplyInteractionPrompt();
    }

    private void ApplyInteractionPrompt()
    {
        if (interactText == null)
        {
            return;
        }

        interactText.text = string.IsNullOrEmpty(_interactionPromptOverride)
            ? _defaultInteractionPrompt
            : _interactionPromptOverride;
    }


    private IEnumerator CrosshairAnimationCoroutine(float targetSize, float crosshairTargetAlpha, float interactionTargetAlpha, Sprite spriteAtCompletion = null, bool immediateSprite = true)
    {
        float elapsedTime = 0f;
        RectTransform rectTransform = crosshair.rectTransform;
        Vector2 currentSize = rectTransform.sizeDelta;
        Vector2 targetSizeDelta = new Vector2(targetSize, targetSize);
    
        // Store initial colors at the start
        Color crosshairStartColor = crosshair.color;
        Color interactTextStartColor = interactText.color;

        if (debugCrosshairPriority && spriteAtCompletion != null)
        {
            DLog.Log($"UIManager: Crosshair sprite change scheduled. immediate={immediateSprite}, sprite={spriteAtCompletion.name}");
        }
        if (debugCrosshairVerbose)
        {
            DLog.Log($"UIManager VERBOSE: Starting CrosshairAnimationCoroutine - targetSize={targetSize} immediate={immediateSprite} spriteAtCompletion={(spriteAtCompletion==null?"null":spriteAtCompletion.name)}");
            DLog.Log($"UIManager VERBOSE: Current crosshair sprite: {crosshair?.sprite?.name ?? "null"} size {crosshair?.rectTransform?.sizeDelta}");
        }
        if (spriteAtCompletion != null && immediateSprite)
        {
            crosshair.sprite = spriteAtCompletion;
        }
        while (elapsedTime < crosshairAnimationSpeed)
        {
            float t = elapsedTime / crosshairAnimationSpeed;
        
            // Size interpolation
            rectTransform.sizeDelta = Vector2.Lerp(currentSize, targetSizeDelta, t);
            if (float.IsNaN(rectTransform.sizeDelta.x) || float.IsInfinity(rectTransform.sizeDelta.x) || rectTransform.sizeDelta.x > 2000f || rectTransform.sizeDelta.y > 2000f)
            {
                DLog.LogError($"UIManager ERROR: Crosshair size abnormal: {rectTransform.sizeDelta} t={t} currentSize={currentSize} target={targetSizeDelta} sprite={(spriteAtCompletion==null?"null":spriteAtCompletion.name)}\nStack: {Environment.StackTrace}");
            }
        
            // Color interpolation using initial colors
            crosshair.color = Color.Lerp(crosshairStartColor, new Color(1, 1, 1, crosshairTargetAlpha), t);
            interactText.color = Color.Lerp(interactTextStartColor, new Color(1, 1, 1, interactionTargetAlpha), t);
        
            elapsedTime += Time.deltaTime;
            yield return null;
        }

        // Set final values
        _crosshairDefaultAnimation = null;
        _crosshairInteractionAnimation = null;
        rectTransform.sizeDelta = targetSizeDelta;
        crosshair.color = new Color(1, 1, 1, crosshairTargetAlpha);
        interactText.color = new Color(1, 1, 1, interactionTargetAlpha);
        if (spriteAtCompletion != null && !immediateSprite)
        {
            if (debugCrosshairPriority) DLog.Log($"UIManager: Applying deferred sprite {spriteAtCompletion?.name}");
            crosshair.sprite = spriteAtCompletion;
        }
        if (debugCrosshairVerbose)
        {
            DLog.Log($"UIManager VERBOSE: CrosshairAnimation complete. sprite:{crosshair?.sprite?.name} size:{rectTransform.sizeDelta} alpha:{crosshair.color.a}");
        }
    
        _crosshairIsDefault = (targetSize == defaultCrosshairSize);
    }

    private void RequestCrosshair(CrosshairType type)
    {
        int idx = (int)type;
        _crosshairRequests[idx] = true;
        if (debugCrosshairPriority) DLog.Log($"UIManager: RequestCrosshair {type}. requests=[{string.Join(",", Array.ConvertAll(_crosshairRequests, b => b ? "1" : "0"))}]");
        if (debugCrosshairVerbose) DLog.Log($"UIManager DEBUG: RequestCrosshair called by {Environment.StackTrace}");
        UpdateActiveCrosshair();
    }

    private void ReleaseCrosshair(CrosshairType type)
    {
        int idx = (int)type;
        _crosshairRequests[idx] = false;
        if (debugCrosshairPriority) DLog.Log($"UIManager: ReleaseCrosshair {type}. requests=[{string.Join(",", Array.ConvertAll(_crosshairRequests, b => b ? "1" : "0"))}]");
        if (debugCrosshairVerbose) DLog.Log($"UIManager DEBUG: ReleaseCrosshair called by {Environment.StackTrace}");
        UpdateActiveCrosshair();
    }

    private void UpdateActiveCrosshair()
    {
        CrosshairType active = CrosshairType.Default;
        for (int i = _crosshairRequests.Length - 1; i >= 0; i--)
        {
            if (_crosshairRequests[i])
            {
                active = (CrosshairType)i;
                break;
            }
        }
        if (debugCrosshairPriority) DLog.Log($"UIManager: UpdateActive => active={active}, lastActive={_lastActiveCrosshair}");
        ApplyCrosshair(active);
    }

    private void ApplyCrosshair(CrosshairType active)
    {
        if (crosshair == null)
        {
            DLog.LogError("UIManager ERROR: crosshair (Image) reference is null. Please assign it in the inspector.");
            return;
        }
        // Stop existing animations
        if (_crosshairInteractionAnimation != null)
        {
            StopCoroutine(_crosshairInteractionAnimation);
            _crosshairInteractionAnimation = null;
        }
        if (_crosshairDefaultAnimation != null)
        {
            StopCoroutine(_crosshairDefaultAnimation);
            _crosshairDefaultAnimation = null;
        }
        // No manual sprite delay coroutine used; CrosshairAnimationCoroutine handles sprite timing

        if (debugCrosshairPriority) DLog.Log($"UIManager: Active crosshair -> {active}, lastActive -> {_lastActiveCrosshair}");
        if (debugCrosshairVerbose)
        {
            bool activeInHierarchy = crosshair != null && crosshair.gameObject != null && crosshair.gameObject.activeInHierarchy;
            DLog.Log($"UIManager VERBOSE: Crosshair activeInHierarchy={activeInHierarchy}");
        }
        if (debugCrosshairVerbose)
        {
            var spriteName = crosshair?.sprite?.name ?? "<null>";
            var spriteHash = crosshair?.sprite?.GetHashCode() ?? 0;
            DLog.Log($"UIManager VERBOSE: crossh sprite:{spriteName} hash:{spriteHash} rect:{crosshair?.rectTransform?.sizeDelta}");
        }
        switch (active)
        {
            case CrosshairType.Grabbing:
                _isGrabbingCrosshair = true;
                // Grabbing sprite should be applied immediately
                if (grabbingCrosshairSprite != null) crosshair.sprite = grabbingCrosshairSprite;
                _crosshairInteractionAnimation = StartCoroutine(CrosshairAnimationCoroutine(grabbingCrosshairSize, interactionCrosshairAlpha, defaultInteractionTextAlpha, grabbingCrosshairSprite, true));
                break;
            case CrosshairType.PotentialGrab:
                _isGrabbingCrosshair = false;
                // If we are switching from grabbing to PotentialGrab, delay sprite change by performing at animation end
                // Sprite will be set by CrosshairAnimationCoroutine using immediateSprite flag
                _crosshairInteractionAnimation = StartCoroutine(CrosshairAnimationCoroutine(potentialGrabCrosshairSize, interactionCrosshairAlpha, defaultInteractionTextAlpha, interactionCrosshairSprite, true));
                break;
            case CrosshairType.Barricade:
                _isGrabbingCrosshair = false;
                // barricade replaces the crosshair sprite with barricade icon and shows interaction
                if (barricadeIconSprite != null) crosshair.sprite = barricadeIconSprite;
                _crosshairInteractionAnimation = StartCoroutine(CrosshairAnimationCoroutine(barricadeCrosshairSize, interactionCrosshairAlpha, targetInteractionTextAlpha, barricadeIconSprite, true));
                break;
            case CrosshairType.Interaction:
                _isGrabbingCrosshair = false;
                // do not change sprite, only animate; but if we transitioned from grabbing we should delay sprite change
                // If previous was grabbing, sprite change is performed at animation completion by CrosshairAnimationCoroutine
                _crosshairInteractionAnimation = StartCoroutine(CrosshairAnimationCoroutine(interactionCrosshairSize, interactionCrosshairAlpha, targetInteractionTextAlpha, null, true));
                break;
            default:
                _isGrabbingCrosshair = false;
                // Default handled by CrosshairAnimationCoroutine; sprite will be set at end if previous was grabbing
                // Always defer default sprite application until animation completes to prevent flicker from previous grabbing size
                _crosshairDefaultAnimation = StartCoroutine(CrosshairAnimationCoroutine(defaultCrosshairSize, defaultCrosshairAlpha, defaultInteractionTextAlpha, _defaultCrosshairSprite, false));
                break;
        }
        _lastActiveCrosshair = active;
    }
    private IEnumerator FadeInCoroutine()
    {
        _isFading = true;
        yield return null;
        yield return null;
        _fadeOverlay.AddToClassList("fade-hidden");
        yield return new WaitForSecondsRealtime(fadeInDuration + 0.05f);
        _fadeOverlay.style.display = DisplayStyle.None;
        _isFading = false;
    }

    public void FadeOutAndExecute(Action onComplete)
    {
        if (_fadeOverlay == null || _isFading) { onComplete?.Invoke(); return; }
        StartCoroutine(FadeOutCoroutine(onComplete));
    }

    private IEnumerator FadeOutCoroutine(Action onComplete)
    {
        _isFading = true;
        _fadeOverlay.style.display = DisplayStyle.Flex;
        _fadeOverlay.pickingMode = PickingMode.Position;
        _fadeOverlay.RemoveFromClassList("fade-hidden");
        yield return new WaitForSecondsRealtime(fadeOutDuration + 0.05f);
        _isFading = false;
        onComplete?.Invoke();
    }

    public void ShowPauseMenu(bool visible)
    {
        if (_pauseOverlay == null) return;
        _pauseOverlay.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
    }
}
