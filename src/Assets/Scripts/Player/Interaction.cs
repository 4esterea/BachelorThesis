using UnityEngine;

public class Interaction : MonoBehaviour
{
    [Header("Settings")]
    [SerializeField] private float maxDistance = 2f; 
    private ServiceLocator _serviceLocator;
    private Eyes _eyes;
    private FurnitureGrabber _cachedFurnitureGrabber;
    private int _furnitureLayer = -1;
    private GameObject _lastTarget = null;
    private ItemHolder _itemHolder;
    private ItemPickup _heldItemWithUseEvents;
    private Shooter _pendingShooterTarget;
    private ItemType _pendingShooterHitItemType = ItemType.None;

    // Pre-allocated raycast buffer
    private readonly RaycastHit[] _rayHitBuffer = new RaycastHit[16];

    private static readonly System.Comparison<RaycastHit> RayHitDistanceCompare =
        (a, b) => a.distance.CompareTo(b.distance);

    private void Awake()
    {
        _serviceLocator = GetComponentInParent<ServiceLocator>();
        _serviceLocator.OnServiceLocatorInitialized += Initialize;
    }

    private void OnDestroy()
    {
        if (_serviceLocator != null)
        {
            _serviceLocator.OnServiceLocatorInitialized -= Initialize;
        }

        UnsubscribeFromHeldItem();
        UnsubscribeFromItemHolder();
    }

    private void Initialize()
    {
        _eyes = _serviceLocator.GetEyes();
        _cachedFurnitureGrabber = _serviceLocator.GetFurnitureGrabber();
        _furnitureLayer = LayerMask.NameToLayer("Furniture");
        EnsureItemHolderSubscribed();
    }


    public void HandlePlayerInteraction()
    {
        RaycastHit hit;
        var fg = _cachedFurnitureGrabber;
        float effectiveMax = maxDistance;
        if (fg != null) effectiveMax = Mathf.Max(maxDistance, fg.MaxGrabDistance);
        var target = LookForObjectToInteract(out hit, effectiveMax);
        EnsureHeldItemSubscribed(GetHeldItemPickup());
        bool usedHeldItemThisFrame = TryUseHeldItem(target, hit);
        if (HandleHeldPhoneCallInteraction())
        {
            return;
        }
        // If target changed from last frame, reset crosshair to default to avoid stale requests (e.g., stuck barricade)
        if (target != _lastTarget)
        {
            UIManager.Instance.SetCrosshairToDefault();
        }

        // If ray hit an object, check tag and handle interaction
        if (target != null)
        {
            if (target.CompareTag("Door"))
            {
                var door = target.GetComponent<Door>();
                if (door != null)
                {
                    // Only show [E] when the interaction will succeed (door can be toggled or unlocked with key)
                    bool canInteract = false;
                    // check if player holds a key
                    if (InventoryManager.Instance != null)
                    {
                        int selectedSlot = InventoryManager.Instance.GetSelectedSlot();
                        GameObject heldItem = InventoryManager.Instance.GetItem(selectedSlot);
                        if (heldItem != null)
                        {
                            var ip = heldItem.GetComponent<ItemPickup>();
                            if (ip != null && ip.ItemName == "Key")
                            {
                                canInteract = true; // can unlock
                            }
                        }
                    }
                    // if not holding key, check door state: can toggle if open, or if closed and not locked and not barricaded
                    if (!canInteract)
                    {
                        if (door.IsOpen) canInteract = true;
                        else if (!door.IsBarricaded && !door.IsLocked) canInteract = true;
                    }
                    if (canInteract)
                    {
                        UIManager.Instance.SetCrosshairToInteraction();
                        if (UIManager.Instance.DebugCrosshairVerbose) DLog.Log($"Interaction DEBUG: SetCrosshairToInteraction on target={target.name} (door)");
                    }

                    if (InputHandler.IsTryingToInteract())
                    {
                        // Check if there is a key in hand
                        if (InventoryManager.Instance != null)
                        {
                            int selectedSlot = InventoryManager.Instance.GetSelectedSlot();
                            GameObject heldItem = InventoryManager.Instance.GetItem(selectedSlot);
                            
                            if (heldItem != null)
                            {
                                ItemPickup itemPickup = heldItem.GetComponent<ItemPickup>();
                                if (itemPickup != null && itemPickup.ItemName == "Key")
                                {
                                    door.ToggleLock();
                                    return;
                                }
                            }
                        }
                        
                        door.Toggle(gameObject);
                    }

                    return;
                }
            }

            if (target.CompareTag("NPC"))
            {
                var npc = hit.collider != null
                    ? hit.collider.GetComponentInParent<NPC>()
                    : target.GetComponentInParent<NPC>();
                if (npc != null)
                {
                    if (npc is Shooter)
                    {
                        UIManager.Instance.SetCrosshairToDefault();
                        return;
                    }

                    // Always show [E] for NPCs
                    UIManager.Instance.SetCrosshairToInteraction();
                    if (UIManager.Instance.DebugCrosshairVerbose) DLog.Log($"Interaction DEBUG: SetCrosshairToInteraction on target={target.name} (npc)");

                    if (InputHandler.IsTryingToInteract())
                    {
                        npc.IsInteracting = true;
                        DialogueManager.StartDialogue(npc, this, _eyes);
                    }
                    return;
                }
            }

            if (target.CompareTag("Item"))
            {
                var itemPickup = target.GetComponent<ItemPickup>();
                if (itemPickup != null)
                {
                    // only show [E] if we can successfully pick up the item
                    if (InventoryManager.Instance != null && InventoryManager.Instance.CanAcceptItem(target))
                    {
                        UIManager.Instance.SetCrosshairToInteraction();
                        if (UIManager.Instance.DebugCrosshairVerbose) DLog.Log($"Interaction DEBUG: SetCrosshairToInteraction on target={target.name} (item)");
                    }

                    if (InputHandler.IsTryingToInteract())
                    {
                        if (InventoryManager.Instance != null && InventoryManager.Instance.CanAcceptItem(target))
                        {
                            itemPickup.Pickup(InventoryManager.Instance.GetItemHolder());
                            InventoryManager.Instance.AddItem(target);
                        }
                        else
                        {
                            DLog.Log("Inventory is full!");
                        }
                    }
                    return;
                }
            }

            if (target.CompareTag("InfoBoard"))
            {
                var infoBoard = target.GetComponent<InfoBoard>();
                if (infoBoard != null)
                {
                    UIManager.Instance.SetCrosshairToInteraction();

                    if (InputHandler.IsTryingToInteract())
                    {
                        infoBoard.Interact();
                    }
                    return;
                }
            }

            var drawerFurniture = hit.collider != null
                ? hit.collider.GetComponentInParent<DrawerFurniture>()
                : target.GetComponentInParent<DrawerFurniture>();
            if (drawerFurniture != null && drawerFurniture.CanInteract(hit.collider))
            {
                UIManager.Instance.SetCrosshairToInteraction();

                if (InputHandler.IsTryingToInteract())
                {
                    drawerFurniture.TryInteract(hit.collider);
                }

                return;
            }

            if (IsMovableFurnitureTarget(target, hit))
            {
                // Try to get rigidbody
                var rb = hit.collider.attachedRigidbody;
                if (rb == null) rb = hit.collider.GetComponentInParent<Rigidbody>();
                if (rb != null)
                {
                    // Skip interaction (E) for Closet tag, but allow grab
                    bool isCloset = rb.CompareTag("Closet");
                    
                    // Check for barricade action via DoorDetector component on the furniture
                    var doorDetector = hit.collider.GetComponentInParent<DoorDetector>();
                    if (!isCloset && doorDetector != null && InputHandler.IsTryingToInteract())
                    {
                        if (doorDetector.TryBarricadeNearestDoor(out Door barricadedDoor))
                        {
                            DLog.Log($"Interaction: barricaded door {barricadedDoor.name} using {target.name}");
                        }
                        else
                        {
                            DLog.Log($"Interaction: no closed door found within range of {target.name} to barricade.");
                        }
                        return;
                    }
                    // If there is an actionable barricade on this furniture, show interaction (E), otherwise show potential grab if grabbable
                    Door nearestDoor;
                    if (!isCloset && doorDetector != null && doorDetector.IsNearestDoorInteractable(out nearestDoor))
                    {
                        // Use barricade-specific crosshair and show E prompt
                        UIManager.Instance.SetCrosshairToBarricade();
                        if (UIManager.Instance.DebugCrosshairVerbose)
                        {
                            DLog.Log($"Interaction DEBUG: SetCrosshairToBarricade on target={target.name} (door nearby: {nearestDoor?.name})\nStack: {System.Environment.StackTrace}");
                        }
                    }
                    else if (fg != null && !fg.IsGrabbing)
                    {
                        UIManager.Instance.SetCrosshairToPotentialGrab();
                        if (UIManager.Instance.DebugCrosshairVerbose)
                        {
                            DLog.Log($"Interaction DEBUG: SetCrosshairToPotentialGrab on target={target.name} (layer={LayerMask.LayerToName(target.layer)})\nStack: {System.Environment.StackTrace}");
                        }
                    }
                    else
                    {
                        UIManager.Instance.SetCrosshairToDefault();
                    }
                    // Start grabbing if left mousebutton held and not already grabbing
                    if (fg != null && !fg.IsGrabbing && !HasHeldItem() && !usedHeldItemThisFrame && InputHandler.IsLeftMouseButtonHeld())
                    {
                        // Clear crosshair state immediately when initiating a grab to prevent stale states
                        UIManager.Instance.SetCrosshairToDefault();
                        fg.StartGrab(rb, hit.point);
                    }
                    return;
                }
            }
        }

        UIManager.Instance.SetCrosshairToDefault();
        _lastTarget = target;
    }

    private bool IsMovableFurnitureTarget(GameObject target, RaycastHit hit)
    {
        if (target == null)
        {
            return false;
        }

        if (_furnitureLayer >= 0 && target.layer == _furnitureLayer)
        {
            return true;
        }

        if (target.CompareTag("Chair"))
        {
            return true;
        }

        if (hit.collider != null)
        {
            Transform root = hit.collider.transform.root;
            if (root != null && root.CompareTag("Chair"))
            {
                return true;
            }
        }

        return false;
    }

    private bool TryUseHeldItem(GameObject target, RaycastHit hit)
    {
        if (!InputHandler.IsTryingToUseItem())
        {
            return false;
        }

        ItemPickup heldItem = GetHeldItemPickup();
        if (heldItem == null)
        {
            return false;
        }

        if (IsPassiveHeldItem(heldItem))
        {
            return false;
        }

        EnsureItemHolderSubscribed();
        EnsureHeldItemSubscribed(heldItem);
        Shooter shooterTarget = CanNeutralizeShooter(heldItem) ? GetShooterTarget(target, hit) : null;

        if (heldItem.CanHandleHeldUseWithAnimator())
        {
            if (heldItem.IsHeldUseAnimationPlaying)
            {
                return true;
            }

            _pendingShooterTarget = shooterTarget;
            _pendingShooterHitItemType = heldItem.ItemType;
            heldItem.TryBeginHeldUseAnimation();
            return true;
        }

        if (_itemHolder == null)
        {
            shooterTarget?.Neutralize(heldItem.ItemType);
            return true;
        }

        if (_itemHolder.IsSwinging)
        {
            return true;
        }

        _pendingShooterTarget = shooterTarget;
        _pendingShooterHitItemType = heldItem.ItemType;
        _itemHolder.PlaySwing();
        return true;
    }

    private void HandleItemSwingPeak()
    {
        if (_pendingShooterTarget == null)
        {
            return;
        }

        _pendingShooterTarget.Neutralize(_pendingShooterHitItemType);
        _pendingShooterTarget = null;
        _pendingShooterHitItemType = ItemType.None;
    }

    private void HandleHeldItemUseImpact()
    {
        if (_pendingShooterTarget == null)
        {
            return;
        }

        _pendingShooterTarget.Neutralize(_pendingShooterHitItemType);
        _pendingShooterTarget = null;
        _pendingShooterHitItemType = ItemType.None;
    }

    private void EnsureItemHolderSubscribed()
    {
        Transform itemHolderTransform = InventoryManager.Instance != null
            ? InventoryManager.Instance.GetItemHolder()
            : null;

        ItemHolder nextItemHolder = itemHolderTransform != null
            ? itemHolderTransform.GetComponent<ItemHolder>()
            : null;

        if (ReferenceEquals(_itemHolder, nextItemHolder))
        {
            return;
        }

        UnsubscribeFromItemHolder();
        _itemHolder = nextItemHolder;

        if (_itemHolder != null)
        {
            _itemHolder.OnSwingPeak += HandleItemSwingPeak;
        }
    }

    private void UnsubscribeFromItemHolder()
    {
        if (_itemHolder != null)
        {
            _itemHolder.OnSwingPeak -= HandleItemSwingPeak;
            _itemHolder = null;
        }

        _pendingShooterTarget = null;
        _pendingShooterHitItemType = ItemType.None;
    }

    private void EnsureHeldItemSubscribed(ItemPickup heldItem)
    {
        if (ReferenceEquals(_heldItemWithUseEvents, heldItem))
        {
            return;
        }

        UnsubscribeFromHeldItem();
        _heldItemWithUseEvents = heldItem;

        if (_heldItemWithUseEvents != null)
        {
            _heldItemWithUseEvents.OnHeldUseImpact += HandleHeldItemUseImpact;
        }
    }

    private void UnsubscribeFromHeldItem()
    {
        if (_heldItemWithUseEvents != null)
        {
            _heldItemWithUseEvents.OnHeldUseImpact -= HandleHeldItemUseImpact;
            _heldItemWithUseEvents = null;
        }

        _pendingShooterTarget = null;
        _pendingShooterHitItemType = ItemType.None;
    }

    private bool HasHeldItem()
    {
        return GetHeldItemPickup() != null;
    }

    private ItemPickup GetHeldItemPickup()
    {
        if (InventoryManager.Instance == null)
        {
            return null;
        }

        GameObject heldItem = InventoryManager.Instance.GetItem(InventoryManager.Instance.GetSelectedSlot());
        return heldItem != null ? heldItem.GetComponent<ItemPickup>() : null;
    }

    private Shooter GetShooterTarget(GameObject target, RaycastHit hit)
    {
        if (hit.collider != null)
        {
            Shooter shooter = hit.collider.GetComponentInParent<Shooter>();
            if (shooter != null)
            {
                return shooter;
            }
        }

        return target != null ? target.GetComponentInParent<Shooter>() : null;
    }

    private static bool IsPassiveHeldItem(ItemPickup itemPickup)
    {
        return itemPickup != null
            && (itemPickup.ItemType == ItemType.Key
                || itemPickup.ItemName == "Key"
                || itemPickup.ItemType == ItemType.Phone
                || itemPickup.ItemName == "Phone");
    }

    private static bool CanNeutralizeShooter(ItemPickup itemPickup)
    {
        if (itemPickup == null)
        {
            return false;
        }

        return itemPickup.ItemType == ItemType.FireExtinguisher
            || itemPickup.ItemType == ItemType.Scissors;
    }

    private bool HandleHeldPhoneCallInteraction()
    {
        ItemPickup heldItem = GetHeldItemPickup();
        if (heldItem == null || heldItem.ItemType != ItemType.Phone)
        {
            return false;
        }

        PhoneController phoneController = heldItem.GetComponent<PhoneController>();
        if (phoneController == null || !phoneController.IsIncomingCallActive)
        {
            return false;
        }

        UIManager.Instance.SetCrosshairToInteraction("\nPress E to dismiss");

        if (InputHandler.IsTryingToInteract())
        {
            phoneController.TryDismissIncomingCall();
            UIManager.Instance.SetCrosshairToDefault();
        }

        return true;
    }

    private GameObject LookForObjectToInteract(out RaycastHit outHit, float maxDistOverride = -1f)
    {
        outHit = default(RaycastHit);
        if (_eyes == null)
        {
            // DLog.LogWarning("LookForObjectToInteract called but Eyes is null.");
            return null;
        }

        Vector3 origin = _eyes.transform.position;
        Vector3 dir = _eyes.transform.forward;
        float effectiveMax = maxDistance;
        if (maxDistOverride > 0) effectiveMax = maxDistOverride;
#if UNITY_EDITOR
        Debug.DrawRay(origin, dir * effectiveMax, Color.cyan, 0.1f);
#endif

        int hitCount = Physics.RaycastNonAlloc(origin, dir, _rayHitBuffer, effectiveMax, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        if (hitCount == 0)
        {
            return null;
        }

        // Sort only the valid portion of the buffer by distance
        System.Array.Sort(_rayHitBuffer, 0, hitCount, System.Collections.Generic.Comparer<RaycastHit>.Create(RayHitDistanceCompare));

        Transform selfRoot = transform.root;
        for (int i = 0; i < hitCount; i++)
        {
            ref RaycastHit hit = ref _rayHitBuffer[i];
            if (hit.collider == null) continue;
            if (hit.collider.transform.IsChildOf(selfRoot)) continue;

            var go = hit.collider.gameObject;
            outHit = hit;
            return go;
        }

        // DLog.Log("Raycast: only self-hits within distance " + maxDistance);
        return null;
    }
}
