using System.Collections.Generic;
using UnityEngine;

public class InventoryManager : MonoBehaviour
{
    private const string DefaultPhonePrefabResourcePath = "Prefabs/Phone";

    public static InventoryManager Instance { get; private set; }

    [Header("Inventory Settings")]
    [SerializeField] private int maxSlots = 8;
    [SerializeField] private Transform itemHolder;

    [Header("Phone Slot")]
    [SerializeField] private bool spawnPhoneOnStart = true;
    [SerializeField] private GameObject phonePrefabOverride;

    private readonly List<GameObject> items = new List<GameObject>();
    private GameObject phoneItem;
    private int selectedSlot;

    public delegate void OnInventoryChanged();
    public event OnInventoryChanged OnInventoryChangedEvent;
    public delegate void OnItemAdded(GameObject item);
    public event OnItemAdded OnItemAddedEvent;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;

        if (itemHolder != null)
        {
            var holder = itemHolder.GetComponent<ItemHolder>();
            if (holder == null)
            {
                holder = itemHolder.gameObject.AddComponent<ItemHolder>();
            }

            if (holder.followTarget == null && Camera.main != null)
            {
                holder.followTarget = Camera.main.transform;
            }
        }

        EnsurePhoneSlotInitialized();
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
        }
    }

    public bool AddItem(GameObject item)
    {
        if (item == null)
        {
            return false;
        }

        if (IsPhoneItem(item))
        {
            return AssignPhoneItem(item, true);
        }

        if (items.Count >= maxSlots)
        {
            DLog.Log("Inventory is full!");
            return false;
        }

        items.Add(item);
        selectedSlot = items.Count - 1;
        UpdateActiveItem();
        OnInventoryChangedEvent?.Invoke();
        OnItemAddedEvent?.Invoke(item);
        DLog.Log($"Added {item.name} to inventory. Total items: {items.Count}");
        return true;
    }

    public void RemoveItemAt(int index)
    {
        if (IsPhoneSlot(index))
        {
            if (phoneItem == null)
            {
                return;
            }

            GameObject removedPhone = phoneItem;
            phoneItem = null;

            if (selectedSlot == index)
            {
                selectedSlot = 0;
            }

            UpdateActiveItem();
            OnInventoryChangedEvent?.Invoke();
            DLog.Log($"Removed {removedPhone.name} from phone slot.");
            return;
        }

        if (index < 0 || index >= items.Count)
        {
            return;
        }

        GameObject item = items[index];
        items.RemoveAt(index);

        if (selectedSlot >= items.Count && selectedSlot < maxSlots && items.Count > 0)
        {
            selectedSlot = items.Count - 1;
        }

        UpdateActiveItem();
        OnInventoryChangedEvent?.Invoke();
        DLog.Log($"Removed {item.name} from inventory at index {index}. Total items: {items.Count}");
    }

    public GameObject GetItem(int index)
    {
        if (IsPhoneSlot(index))
        {
            return phoneItem;
        }

        if (index >= 0 && index < items.Count)
        {
            return items[index];
        }

        return null;
    }

    public IReadOnlyList<GameObject> GetAllItems()
    {
        return items;
    }

    public int GetItemCount()
    {
        return items.Count;
    }

    public int GetMaxSlots()
    {
        return maxSlots;
    }

    public int GetTotalSlots()
    {
        return maxSlots + 1;
    }

    public int GetPhoneSlotIndex()
    {
        return maxSlots;
    }

    public GameObject GetPhoneItem()
    {
        return phoneItem;
    }

    public bool CanDropItemAt(int index)
    {
        return !IsPhoneSlot(index) && GetItem(index) != null;
    }

    public bool CanAcceptItem(GameObject item)
    {
        if (item == null)
        {
            return false;
        }

        if (IsPhoneItem(item))
        {
            return phoneItem == null || phoneItem == item;
        }

        return !IsFull();
    }

    public bool IsFull()
    {
        return items.Count >= maxSlots;
    }

    public Transform GetItemHolder()
    {
        return itemHolder;
    }

    public void SelectSlot(int index)
    {
        if (index < 0 || index >= GetTotalSlots())
        {
            return;
        }

        selectedSlot = index;
        UpdateActiveItem();
        OnInventoryChangedEvent?.Invoke();
        if (selectedSlot == GetPhoneSlotIndex())
        {
            TutorialUIHandler.RaiseGlobalEvent("PhoneSelected");
        }
        DLog.Log($"Selected slot {selectedSlot}");
    }

    public int GetSelectedSlot()
    {
        return selectedSlot;
    }

    private void UpdateActiveItem()
    {
        if (selectedSlot < 0)
        {
            selectedSlot = 0;
        }
        else if (selectedSlot >= GetTotalSlots())
        {
            selectedSlot = GetTotalSlots() - 1;
        }

        for (int i = 0; i < items.Count; i++)
        {
            if (items[i] != null)
            {
                items[i].SetActive(i == selectedSlot);
            }
        }

        if (phoneItem != null)
        {
            phoneItem.SetActive(true);

            PhoneController phoneController = phoneItem.GetComponent<PhoneController>();
            if (phoneController != null)
            {
                phoneController.SetVisualVisible(selectedSlot == GetPhoneSlotIndex());
            }
        }
    }

    private void EnsurePhoneSlotInitialized()
    {
        if (phoneItem != null)
        {
            PreparePhoneItem(phoneItem);
            UpdateActiveItem();
            return;
        }

        ItemPickup existingPhonePickup = FindPhonePickupInHolder();
        if (existingPhonePickup != null)
        {
            AssignPhoneItem(existingPhonePickup.gameObject, false);
            return;
        }

        if (!spawnPhoneOnStart)
        {
            return;
        }

        GameObject phonePrefab = phonePrefabOverride != null
            ? phonePrefabOverride
            : Resources.Load<GameObject>(DefaultPhonePrefabResourcePath);

        if (phonePrefab == null)
        {
            DLog.LogWarning("InventoryManager: phone prefab not found for dedicated phone slot.");
            return;
        }

        GameObject phoneInstance = Instantiate(phonePrefab);
        phoneInstance.name = phonePrefab.name;
        AssignPhoneItem(phoneInstance, false);
    }

    private bool AssignPhoneItem(GameObject item, bool autoSelect)
    {
        if (item == null)
        {
            return false;
        }

        PreparePhoneItem(item);
        phoneItem = item;

        ItemPickup pickup = phoneItem.GetComponent<ItemPickup>();
        if (pickup != null && itemHolder != null && phoneItem.transform.parent != itemHolder)
        {
            pickup.Pickup(itemHolder);
        }

        if (autoSelect)
        {
            selectedSlot = GetPhoneSlotIndex();
        }

        UpdateActiveItem();
        OnInventoryChangedEvent?.Invoke();
        OnItemAddedEvent?.Invoke(item);
        DLog.Log($"Assigned {item.name} to dedicated phone slot.");
        return true;
    }

    private void PreparePhoneItem(GameObject item)
    {
        ItemPickup pickup = item.GetComponent<ItemPickup>();
        if (pickup == null)
        {
            pickup = item.AddComponent<ItemPickup>();
        }

        pickup.ConfigureRuntimeItem(ItemType.Phone, "Phone", pickup.ItemIcon);

        if (item.GetComponent<PhoneController>() == null)
        {
            item.AddComponent<PhoneController>();
        }
    }

    private ItemPickup FindPhonePickupInHolder()
    {
        if (itemHolder == null)
        {
            return null;
        }

        ItemPickup[] pickups = itemHolder.GetComponentsInChildren<ItemPickup>(true);
        for (int i = 0; i < pickups.Length; i++)
        {
            if (IsPhonePickup(pickups[i]))
            {
                return pickups[i];
            }
        }

        return null;
    }

    private bool IsPhoneItem(GameObject item)
    {
        if (item == null)
        {
            return false;
        }

        return IsPhonePickup(item.GetComponent<ItemPickup>());
    }

    private static bool IsPhonePickup(ItemPickup pickup)
    {
        return pickup != null
            && (pickup.ItemType == ItemType.Phone || pickup.ItemName == "Phone");
    }

    private bool IsPhoneSlot(int index)
    {
        return index == GetPhoneSlotIndex();
    }
}
