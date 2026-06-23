using System;
using UnityEngine;

public class ItemPickup : MonoBehaviour
{
    private const string IdleStateName = "Idle";

    [Header("Item Data")]
    [SerializeField] private ItemType itemType = ItemType.None;
    [SerializeField] private string itemName;
    [SerializeField] private Sprite itemIcon;

    [Header("Held Transform")]
    [SerializeField] private Vector3 heldLocalPosition = Vector3.zero;
    [SerializeField] private Vector3 heldLocalRotation = new Vector3(0f, 180f, 0f);
    [SerializeField] private bool overrideHeldLocalScale = false;
    [SerializeField] private Vector3 heldLocalScale = Vector3.one;

    [Header("Held Animation")]
    [SerializeField] private Animator heldAnimator;
    [SerializeField] private float swingCrossFadeDuration = 0.02f;

    private Rigidbody _rb;
    private Collider _col;
    private Vector3 _defaultHeldLocalScale;
    private bool _hasDefaultHeldLocalScale;
    private int _swingStateHash;
    private int _idleStateHash;
    private bool _isUseAnimationPlaying;
    private bool _enteredSwingState;
    private bool _impactTriggeredThisUse;

    public ItemType ItemType => itemType;
    public string ItemName => string.IsNullOrEmpty(itemName) ? itemType.ToString() : itemName;
    public Sprite ItemIcon => itemIcon;
    public bool IsHeldUseAnimationPlaying => _isUseAnimationPlaying;

    public event Action OnHeldUseImpact;

    private void Awake()
    {
        _rb = GetComponent<Rigidbody>();
        _col = GetComponent<Collider>();
        CacheDefaultHeldLocalScale();
        EnsureHeldAnimatorReference();
        RebuildAnimatorHashes();
        RefreshRuntimeState();
    }

    private void OnEnable()
    {
        RefreshRuntimeState();

        if (!Application.isPlaying || !IsHeldByItemHolder())
        {
            return;
        }

        RestoreHeldDefaultPose();
    }

    private void OnDisable()
    {
        ResetHeldUseAnimationState();
        SetHeldAnimatorEnabled(false);

        if (!Application.isPlaying || !IsHeldByItemHolder())
        {
            return;
        }

        RestoreHeldDefaultPose();
    }

    private void Update()
    {
        if (!_isUseAnimationPlaying || heldAnimator == null)
        {
            return;
        }

        AnimatorStateInfo stateInfo = heldAnimator.GetCurrentAnimatorStateInfo(0);
        string heldUseStateName = GetHeldUseStateName();
        bool isSwingState = stateInfo.shortNameHash == _swingStateHash
            || (!string.IsNullOrEmpty(heldUseStateName) && stateInfo.IsName(heldUseStateName));

        if (isSwingState)
        {
            _enteredSwingState = true;

            if (!heldAnimator.IsInTransition(0) && stateInfo.normalizedTime >= 1f)
            {
                FinishHeldUseAnimation();
            }

            return;
        }

        if (_enteredSwingState)
        {
            FinishHeldUseAnimation();
        }
    }

    private void OnValidate()
    {
        EnsureHeldAnimatorReference();
        RebuildAnimatorHashes();

        if (!Application.isPlaying)
        {
            return;
        }

        RefreshRuntimeState();
        ApplyHeldTransformIfNeeded();
    }

    public void Pickup(Transform holder)
    {
        CacheDefaultHeldLocalScale();
        EnsureHeldAnimatorReference();
        RebuildAnimatorHashes();

        transform.SetParent(holder, false);
        ApplyHeldTransform();
        ResetHeldUseAnimationState();
        SetHeldAnimatorEnabled(true);

        if (_rb != null)
        {
            _rb.isKinematic = true;
        }

        if (_col != null)
        {
            _col.enabled = false;
        }

        gameObject.SetActive(false);

        DLog.Log($"ItemPickup: picked up '{ItemName}' (type={itemType}), parented to '{holder.name}'");

        if (itemType == ItemType.Key)
        {
            TutorialUIHandler.RaiseGlobalEvent("PickedKey");
        }
        else if (itemType == ItemType.Scissors || itemType == ItemType.FireExtinguisher)
        {
            TutorialUIHandler.RaiseGlobalEvent("PickedSelfDefense");
        }
    }

    public void Drop(Vector3 worldPosition, Vector3 forceImpulse)
    {
        ResetHeldUseAnimationState();
        transform.SetParent(null);
        transform.position = worldPosition;
        SetHeldAnimatorEnabled(false);
        gameObject.SetActive(true);

        if (_rb != null)
        {
            _rb.isKinematic = false;
            _rb.AddForce(forceImpulse, ForceMode.Impulse);
        }

        if (_col != null)
        {
            _col.enabled = true;
        }
    }

    public bool CanHandleHeldUseWithAnimator()
    {
        EnsureHeldAnimatorReference();
        return heldAnimator != null && HasAnimatorState(_swingStateHash);
    }

    public bool TryBeginHeldUseAnimation()
    {
        if (!CanHandleHeldUseWithAnimator())
        {
            return false;
        }

        if (_isUseAnimationPlaying)
        {
            return true;
        }

        _isUseAnimationPlaying = true;
        _enteredSwingState = false;
        _impactTriggeredThisUse = false;
        heldAnimator.CrossFadeInFixedTime(_swingStateHash, swingCrossFadeDuration, 0, 0f);
        return true;
    }

    public void AnimationEvent_HeldUseImpact()
    {
        if (_impactTriggeredThisUse)
        {
            return;
        }

        _impactTriggeredThisUse = true;
        OnHeldUseImpact?.Invoke();
    }

    public void AnimationEvent_HeldUseFinished()
    {
        FinishHeldUseAnimation();
    }

    public void ConfigureRuntimeItem(ItemType newItemType, string newItemName, Sprite newItemIcon = null)
    {
        itemType = newItemType;
        itemName = newItemName;

        if (newItemIcon != null)
        {
            itemIcon = newItemIcon;
        }

        RebuildAnimatorHashes();
    }

    public void RefreshRuntimeState()
    {
        EnsureHeldAnimatorReference();
        RebuildAnimatorHashes();
        SetHeldAnimatorEnabled(IsHeldByItemHolder());
    }

    private void CacheDefaultHeldLocalScale()
    {
        if (_hasDefaultHeldLocalScale)
        {
            return;
        }

        _defaultHeldLocalScale = transform.localScale;
        _hasDefaultHeldLocalScale = true;
    }

    private void ApplyHeldTransformIfNeeded()
    {
        if (!IsHeldByItemHolder())
        {
            return;
        }

        CacheDefaultHeldLocalScale();
        ApplyHeldTransform();
    }

    private void ApplyHeldTransform()
    {
        transform.localPosition = heldLocalPosition;
        transform.localRotation = Quaternion.Euler(heldLocalRotation);
        transform.localScale = overrideHeldLocalScale ? heldLocalScale : _defaultHeldLocalScale;
    }

    private bool IsHeldByItemHolder()
    {
        Transform parent = transform.parent;
        return parent != null && parent.GetComponent<ItemHolder>() != null;
    }

    private void EnsureHeldAnimatorReference()
    {
        if (heldAnimator != null)
        {
            return;
        }

        heldAnimator = GetComponent<Animator>();
        if (heldAnimator == null)
        {
            heldAnimator = GetComponentInChildren<Animator>(true);
        }
    }

    private void SetHeldAnimatorEnabled(bool shouldEnable)
    {
        if (heldAnimator == null)
        {
            return;
        }

        if (heldAnimator.enabled == shouldEnable)
        {
            if (shouldEnable)
            {
                RestoreHeldDefaultPose();
            }

            return;
        }

        heldAnimator.enabled = shouldEnable;

        if (shouldEnable)
        {
            RestoreHeldDefaultPose();
        }
    }

    private void RebuildAnimatorHashes()
    {
        string heldUseStateName = GetHeldUseStateName();
        _swingStateHash = string.IsNullOrWhiteSpace(heldUseStateName) ? 0 : Animator.StringToHash(heldUseStateName);
        _idleStateHash = Animator.StringToHash(IdleStateName);
    }

    private bool HasAnimatorState(int stateHash)
    {
        return heldAnimator != null
            && heldAnimator.runtimeAnimatorController != null
            && stateHash != 0
            && heldAnimator.HasState(0, stateHash);
    }

    private void PlayIdleIfAvailable()
    {
        if (heldAnimator == null || !HasAnimatorState(_idleStateHash))
        {
            return;
        }

        heldAnimator.Play(_idleStateHash, 0, 0f);
    }

    private void FinishHeldUseAnimation()
    {
        if (!_isUseAnimationPlaying)
        {
            return;
        }

        _isUseAnimationPlaying = false;
        _enteredSwingState = false;
        _impactTriggeredThisUse = false;

        if (heldAnimator != null && HasAnimatorState(_idleStateHash))
        {
            heldAnimator.CrossFadeInFixedTime(_idleStateHash, swingCrossFadeDuration, 0, 0f);
        }
    }

    private void ResetHeldUseAnimationState()
    {
        _isUseAnimationPlaying = false;
        _enteredSwingState = false;
        _impactTriggeredThisUse = false;
    }

    private void RestoreHeldDefaultPose()
    {
        EnsureHeldAnimatorReference();
        RebuildAnimatorHashes();

        if (heldAnimator != null)
        {
            heldAnimator.Rebind();
            heldAnimator.Update(0f);
            PlayIdleIfAvailable();
            heldAnimator.Update(0f);
        }

        ApplyHeldTransformIfNeeded();
    }

    private string GetHeldUseStateName()
    {
        switch (itemType)
        {
            case ItemType.FireExtinguisher:
                return "Swing";
            case ItemType.Scissors:
                return "Stab";
            default:
                return string.Empty;
        }
    }
}
