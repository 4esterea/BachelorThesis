using System;
using UnityEngine;

public class ServiceLocator : MonoBehaviour
{
    public event Action OnServiceLocatorInitialized;
    
    private PlayerEngine _playerEngine;
    private PlayerMovement _playerMovement;
    private GroundCheck _groundCheck;
    private Interaction _interaction;
    private Eyes _eyes;
    private CameraSpring _cameraSpring;
    private InventoryManager _inventoryManager;
    private FurnitureGrabber _furnitureGrabber;
    private HotbarController _hotbarController;
    private ItemHolder _itemHolder;
    private ScreenFxController _screenFxController;

    private Camera _camera;

    private void Start()
    {
        _playerEngine = GetComponentInChildren<PlayerEngine>(true);
        _playerMovement = GetComponentInChildren<PlayerMovement>(true);
        _groundCheck = GetComponentInChildren<GroundCheck>(true);
        _interaction = GetComponentInChildren<Interaction>(true);
        _eyes = GetComponentInChildren<Eyes>(true);
        _cameraSpring = GetComponentInChildren<CameraSpring>(true);
        _furnitureGrabber = GetComponentInChildren<FurnitureGrabber>(true);
        _hotbarController = GetComponentInChildren<HotbarController>(true);
        _itemHolder = GetComponentInChildren<ItemHolder>(true);
        _screenFxController = GetComponentInChildren<ScreenFxController>(true);
        _inventoryManager = InventoryManager.Instance;

        _camera = Camera.main;
        if (_camera == null)
            _camera = GetComponentInChildren<Camera>(true);

        InvokeServiceLocatorInitializedSafely();
    }

    private void InvokeServiceLocatorInitializedSafely()
    {
        if (OnServiceLocatorInitialized == null)
            return;

        foreach (Action callback in OnServiceLocatorInitialized.GetInvocationList())
        {
            try
            {
                callback?.Invoke();
            }
            catch (Exception ex)
            {
                DLog.LogException(ex, this);
            }
        }
    }
    
    public PlayerEngine GetPlayerEngine() 
    {
        return _playerEngine;
    }
    public PlayerMovement GetPlayerMovement() 
    {
        return _playerMovement;
    }
    public GroundCheck GetGroundCheck() 
    {
        return _groundCheck;
    }
    public Interaction GetInteraction() 
    {
        return _interaction;
    }
    public Eyes GetEyes() 
    {
        return _eyes;
    }
    public CameraSpring GetCameraSpring() 
    {
        return _cameraSpring;
    }
    public Camera GetCamera() 
    {
        return _camera;
    }
    public InventoryManager GetInventoryManager()
    {
        return _inventoryManager;
    }
    public FurnitureGrabber GetFurnitureGrabber()
    {
        return _furnitureGrabber;
    }
    public HotbarController GetHotbarController()
    {
        return _hotbarController;
    }
    public ItemHolder GetItemHolder()
    {
        return _itemHolder;
    }
    public ScreenFxController GetScreenFxController()
    {
        return _screenFxController;
    }
}
