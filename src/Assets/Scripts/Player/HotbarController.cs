using UnityEngine;
using System.Collections;

public class HotbarController : MonoBehaviour
{
    [Header("Item Drop Settings")]
    [SerializeField] private float dropForce = 5f;
    [SerializeField] private float dropUpwardForce = 2f;
    
    private ServiceLocator _serviceLocator;
    private Eyes _eyes;
    private FurnitureGrabber _furnitureGrabber;
    private Coroutine _keySpinCoroutine;
    [SerializeField] private float keySpinDuration = 0.6f; // seconds
    
    private void Awake()
    {
        _serviceLocator = GetComponentInParent<ServiceLocator>();
        _serviceLocator.OnServiceLocatorInitialized += Initialize;
    }
    
    private void Initialize()
    {
        _eyes = _serviceLocator.GetEyes();
        _furnitureGrabber = _serviceLocator.GetFurnitureGrabber();
        // Subscribe to door events
        DLog.Log("HotbarController.Initialize: subscribing to Door events");
        Door.OnDoorOpenEvent += HandleDoorOpen;
        Door.OnDoorCloseEvent += HandleDoorClose;
        Door.OnDoorLockedEvent += HandleDoorLocked;
        Door.OnDoorUnlockedEvent += HandleDoorUnlocked;
    }
    
    private void Update()
    {
        if (InventoryManager.Instance == null) return;

        UpdatePhoneState();
        
        // Mouse wheel scrolling
        float scroll = InputHandler.GetMouseScrollDelta();
        // Prevent scrolling to change hotbar while grabbing furniture
        if (_furnitureGrabber != null && _furnitureGrabber.IsGrabbing)
        {
            // Consume scroll input but don't change slots
            if (scroll != 0)
            {
                DLog.Log("HotbarController: Ignoring scroll while grabbing");
            }
        }
        else
        {
        if (scroll < 0)
        {
            InventoryManager.Instance.SelectSlot((InventoryManager.Instance.GetSelectedSlot() + 1) % InventoryManager.Instance.GetTotalSlots());
        }
        else if (scroll > 0)
        {
            int newSlot = InventoryManager.Instance.GetSelectedSlot() - 1;
            if (newSlot < 0) newSlot = InventoryManager.Instance.GetTotalSlots() - 1;
            InventoryManager.Instance.SelectSlot(newSlot);
        }
        }
        
        // Number keys
        int numberPressed = InputHandler.GetHotbarNumberPressed();
        if (numberPressed >= 0 && numberPressed < InventoryManager.Instance.GetTotalSlots())
        {
            InventoryManager.Instance.SelectSlot(numberPressed);
        }

        if (InputHandler.IsTryingToTogglePhoneMute())
        {
            ToggleSelectedPhoneMute();
        }
        
        // Drop item
        if (InputHandler.IsTryingToDropItem())
        {
            DropCurrentItem();
        }
    }
    
    private void Start()
    {
        DLog.Log("HotbarController: Start called");
    }

    private void OnDestroy()
    {
        Door.OnDoorOpenEvent -= HandleDoorOpen;
        Door.OnDoorCloseEvent -= HandleDoorClose;
        Door.OnDoorLockedEvent -= HandleDoorLocked;
        Door.OnDoorUnlockedEvent -= HandleDoorUnlocked;
    }

    private void HandleDoorOpen(GameObject invoker, Door door)
    {
        DLog.Log($"HotbarController.HandleDoorOpen invoked by {invoker?.name}");
        // Allow when invoker is null (player-initiated lock/unlock) or invoker is the player
        if (invoker != null && !invoker.CompareTag("Player") && invoker.GetComponent<PlayerEngine>() == null)
        {
            DLog.Log("HotbarController: Door open invoked by non-player; skipping key spin.");
            return;
        }
        // Spin key clockwise
        StartKeySpin(1f);
    }

    private void HandleDoorClose(GameObject invoker, Door door)
    {
        DLog.Log($"HotbarController.HandleDoorClose invoked by {invoker?.name}");
        // Allow when invoker is null (player-initiated lock/unlock) or invoker is the player
        if (invoker != null && !invoker.CompareTag("Player") && invoker.GetComponent<PlayerEngine>() == null)
        {
            DLog.Log("HotbarController: Door close invoked by non-player; skipping key spin.");
            return;
        }
        // Spin key counter-clockwise
        StartKeySpin(-1f);
    }

    private void HandleDoorLocked(GameObject invoker, Door door)
    {
        DLog.Log($"HotbarController.HandleDoorLocked invoked for door {door?.name}");
        // Allow when invoker is null (player-initiated lock/unlock) or invoker is the player
        if (invoker != null && !invoker.CompareTag("Player") && invoker.GetComponent<PlayerEngine>() == null)
        {
            DLog.Log("HotbarController: Door lock invoked by non-player; skipping key spin.");
            return;
        }
        // Spin key counter-clockwise when locking
        StartKeySpin(-1f);
    }

    private void HandleDoorUnlocked(GameObject invoker, Door door)
    {
        DLog.Log($"HotbarController.HandleDoorUnlocked invoked for door {door?.name}");
        // Allow when invoker is null (player-initiated lock/unlock) or invoker is the player
        if (invoker != null && !invoker.CompareTag("Player") && invoker.GetComponent<PlayerEngine>() == null)
        {
            DLog.Log("HotbarController: Door unlock invoked by non-player; skipping key spin.");
            return;
        }
        // Spin key clockwise when unlocking
        StartKeySpin(1f);
    }

    private void StartKeySpin(float direction)
    {
        DLog.Log($"StartKeySpin called with direction={direction}");
        if (InventoryManager.Instance == null) return;
        int selectedSlot = InventoryManager.Instance.GetSelectedSlot();
        GameObject item = InventoryManager.Instance.GetItem(selectedSlot);
        DLog.Log($"StartKeySpin: selectedSlot={selectedSlot}, item={item}");
        if (item == null) return;
        var pickup = item.GetComponent<ItemPickup>();
        DLog.Log($"StartKeySpin: ItemPickup component = {pickup}");
        if (pickup == null) return;
        if (pickup.ItemName != "Key") return;

        if (_keySpinCoroutine != null)
        {
            DLog.Log("StartKeySpin: spin already in progress, ignoring new request");
            return; // do not interrupt an ongoing spin
        }
        _keySpinCoroutine = StartCoroutine(KeySpinCoroutine(item.transform, keySpinDuration, direction));
    }

    private IEnumerator KeySpinCoroutine(Transform keyTransform, float duration, float direction)
    {
        if (keyTransform == null) yield break;
        DLog.Log($"KeySpinCoroutine: spinning {keyTransform.name}, duration={duration}, direction={direction}");
        keyTransform.gameObject.SetActive(true);
        // Rotate the held item root directly so the spin axis is always the key's own local X axis.
        Transform spinTarget = keyTransform;
        DLog.Log($"KeySpinCoroutine: spin target = {spinTarget.name}");

        // Animate the X euler component directly so the key always spins on its held X axis,
        // regardless of the base Y/Z pose baked into the prefab.
        float totalAngle = 360f * direction;
        float elapsed = 0f;
        Vector3 startLocalEuler = spinTarget.localEulerAngles;
        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float tNorm = Mathf.Clamp01(elapsed / duration);
            float ease = Mathf.SmoothStep(0f, 1f, tNorm);
            spinTarget.localEulerAngles = new Vector3(
                startLocalEuler.x + totalAngle * ease,
                startLocalEuler.y,
                startLocalEuler.z);
            yield return null;
        }

        spinTarget.localEulerAngles = new Vector3(
            startLocalEuler.x + totalAngle,
            startLocalEuler.y,
            startLocalEuler.z);
        _keySpinCoroutine = null;
    }
    
    private void DropCurrentItem()
    {
        if (InventoryManager.Instance == null || _eyes == null)
            return;
        
        int selectedSlot = InventoryManager.Instance.GetSelectedSlot();
        GameObject item = InventoryManager.Instance.GetItem(selectedSlot);
        
        if (item == null)
        {
            DLog.Log("No item to drop");
            return;
        }

        if (!InventoryManager.Instance.CanDropItemAt(selectedSlot))
        {
            DLog.Log("Selected item cannot be dropped.");
            return;
        }
        
        // Calculate drop position
        Vector3 dropPosition = _eyes.transform.position + _eyes.transform.forward * 1.5f;
        
        // Detach from the holder
        item.transform.SetParent(null);
        item.transform.position = dropPosition;
        item.SetActive(true);
        
        // Enable Rigidbody physics
        Rigidbody rb = item.GetComponent<Rigidbody>();
        if (rb != null)
        {
            rb.isKinematic = false;

        }
        

        Collider col = item.GetComponent<Collider>();
        if (col != null)
        {
            col.enabled = true;
        }
        
        // Apply force
        Vector3 dropDirection = _eyes.transform.forward + Vector3.up * 0.5f;
        if (rb != null)
        {
            rb.AddForce(dropDirection.normalized * dropForce + Vector3.up * dropUpwardForce, ForceMode.Impulse);
        }
        
        // Remove from inventory
        InventoryManager.Instance.RemoveItemAt(selectedSlot);
        
        DLog.Log($"Dropped {item.name}");
    }

    private void ToggleSelectedPhoneMute()
    {
        if (InventoryManager.Instance == null)
        {
            return;
        }

        GameObject selectedItem = InventoryManager.Instance.GetItem(InventoryManager.Instance.GetSelectedSlot());
        if (selectedItem == null)
        {
            return;
        }

        PhoneController phoneController = selectedItem.GetComponent<PhoneController>();
        if (phoneController == null)
        {
            return;
        }

        phoneController.ToggleMute();
    }

    private void UpdatePhoneState()
    {
        if (InventoryManager.Instance == null)
        {
            return;
        }

        GameObject phoneItem = InventoryManager.Instance.GetPhoneItem();
        if (phoneItem == null)
        {
            return;
        }

        PhoneController phoneController = phoneItem.GetComponent<PhoneController>();
        if (phoneController == null)
        {
            return;
        }

        bool isPhoneHeld = InventoryManager.Instance.GetSelectedSlot() == InventoryManager.Instance.GetPhoneSlotIndex();
        phoneController.TickPhoneState(isPhoneHeld);
    }
}
