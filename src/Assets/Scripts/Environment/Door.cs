using UnityEngine;
using System.Collections;
using System;
using UnityEngine.AI;

public class Door : MonoBehaviour
{
    public static event Action<GameObject, Door> OnDoorOpenEvent;
    public static event Action<GameObject, Door> OnDoorCloseEvent;
    public static event Action<GameObject, Door> OnDoorLockedEvent;
    public static event Action<GameObject, Door> OnDoorUnlockedEvent;
    public static event Action<GameObject, Door> OnDoorBarricadedEvent;
    public static event Action<GameObject, Door> OnDoorUnbarricadedEvent;
    [SerializeField] private bool isOpen;
    public bool IsOpen => isOpen;
    [SerializeField] private bool isLocked;
    public bool IsLocked => isLocked;
    private bool _isBarricaded;
    public bool IsBarricaded => _isBarricaded;
    private GameObject _barricader;
    public GameObject Barricader => _barricader;
    [SerializeField] private Vector3 pivotOffset; // local offset from transform.position for pivot
    [SerializeField] private float rotationSpeed = 180f; // degrees per second
    [SerializeField] private AnimationCurve rotationCurve = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);
    [Header("Barricade Settings")]
    [SerializeField] private Transform barricadeAnchor;
    public Transform BarricadeAnchor => barricadeAnchor;

    private bool _isAnimating;
    private float _openedAngle; // how much the door is currently opened (degrees)
    private NavMeshObstacle _navMeshObstacle;

    private void Awake()
    {
        _navMeshObstacle = GetComponent<NavMeshObstacle>();
        if (_navMeshObstacle != null)
        {
            // Allow pathing through closed doors; NPCs will open them.
            _navMeshObstacle.enabled = IsOpen;
            _navMeshObstacle.carving = true;
        }
    }

    public void Toggle(GameObject invoker)
    {
        if (_isAnimating) return;
        
        if (isLocked)
        {
            DLog.Log("Door is locked!");
            if (invoker.CompareTag("Player"))
                AudioEmitter.OnAudioEmit?.Invoke(transform.position, AudioManager.SoundType.DoorClosed);
            return;
        }

        // Block opening a barricaded door
        if (!isOpen && _isBarricaded)
        {
            DLog.Log("Door is barricaded and cannot be opened!");
            if (invoker != null && invoker.CompareTag("Player"))
            {
                // Play the same sound as attempting to open a locked/closed door
                AudioEmitter.OnAudioEmit?.Invoke(transform.position, AudioManager.SoundType.DoorClosed);
            }
            return;
        }

        if (isOpen)
        {
            CloseDoor(invoker);
            if (_navMeshObstacle != null)
                _navMeshObstacle.enabled = false;
            Invoke(nameof(EmitDoorClose), 0.3f);
        }
        else
        {
            OpenDoor(invoker);
            if (_navMeshObstacle != null)
                _navMeshObstacle.enabled = true;
            AudioEmitter.OnAudioEmit?.Invoke(transform.position, AudioManager.SoundType.DoorOpen);
        }
    }
    
    public void ToggleLock()
    {
        if (isLocked)
        {
            Unlock();
            AudioEmitter.OnAudioEmit?.Invoke(transform.position, AudioManager.SoundType.DoorUnlock);
        }
        else
        {
            if (isOpen)
            {
                DLog.Log("Cannot lock an open door!");
                return;
            }
            Lock();
            AudioEmitter.OnAudioEmit?.Invoke(transform.position, AudioManager.SoundType.DoorLock);
        }
    }

    public bool Barricade(GameObject barricader)
    {
        if (isOpen)
        {
            DLog.Log("Cannot barricade an open door.");
            return false;
        }
        if (_isBarricaded)
        {
            DLog.Log("Door is already barricaded.");
            return false;
        }
        _isBarricaded = true;
        _barricader = barricader;
        DLog.Log($"Door.Barricade: {name} barricaded by {barricader?.name}");
        OnDoorBarricadedEvent?.Invoke(barricader, this);
        return true;
    }

    public bool Unbarricade(GameObject unbarricader)
    {
        if (!_isBarricaded)
        {
            DLog.Log("Door is not barricaded.");
            return false;
        }
        // Only the barricader can unbarricade
        if (unbarricader != null && _barricader != null && unbarricader != _barricader)
        {
            DLog.Log("Only the barricader object can unbarricade this door.");
            return false;
        }
        _isBarricaded = false;
        _barricader = null;
        DLog.Log($"Door.Unbarricade: {name} unbarricaded by {unbarricader?.name}");
        OnDoorUnbarricadedEvent?.Invoke(unbarricader, this);
        return true;
    }

    private void Unlock()
    {
        isLocked = false;
        DLog.Log("Door unlocked!");
        DLog.Log($"Door.Unlock: Invoking OnDoorUnlockedEvent for this door {name}");
        OnDoorUnlockedEvent?.Invoke(null, this);
    }

    private void Lock()
    {
        isLocked = true;
        DLog.Log("Door locked!");
        DLog.Log($"Door.Lock: Invoking OnDoorLockedEvent for this door {name}");
        OnDoorLockedEvent?.Invoke(null, this);
    }
    
    private void OpenDoor(GameObject invoker)
    {
        if (invoker == null) return;

        // world pivot point
        Vector3 pivot = transform.position + transform.TransformVector(pivotOffset);

        // Determine direction relative to local Z-axis of the door (door extends along X)
        // Compute invoker position in door-local space and relative to pivot
        Vector3 localInvoker = transform.InverseTransformPoint(invoker.transform.position);
        Vector3 localPivot = transform.InverseTransformPoint(pivot);
        Vector3 localDir = localInvoker - localPivot;
        
        float angle;
        // If invoker is essentially at the pivot, fallback to previous geometric method
        if (localDir.sqrMagnitude < 0.0001f)
        {
            angle = ChooseBestOpenAngle(pivot, invoker.transform.position);
        }
        else
        {
            // Compare with local Z: positive Z means invoker is in front in local space
            angle = (localDir.z > 0f) ? -90f : 90f; // open away from invoker (check Z because door runs along X)
        }

        DLog.Log($"Door.OpenDoor: Invoking OnDoorOpenEvent for {invoker?.name}");
        OnDoorOpenEvent?.Invoke(invoker, this);
        StartCoroutine(RotateAroundPivot(pivot, angle));
        isOpen = true;
        _openedAngle = angle;
        DLog.Log($"{invoker.name} opened the door (angle {angle}).");
    }
    
    private void CloseDoor(GameObject invoker)
    {
        if (_isAnimating) return;

        if (Mathf.Approximately(_openedAngle, 0f))
        {
            // Nothing to do
            isOpen = false;
            return;
        }

        Vector3 pivot = transform.position + transform.TransformVector(pivotOffset);
        DLog.Log($"Door.CloseDoor: Invoking OnDoorCloseEvent for {invoker?.name}");
        OnDoorCloseEvent?.Invoke(invoker, this);
        StartCoroutine(RotateAroundPivot(pivot, -_openedAngle));
        DLog.Log($"{invoker?.name ?? "(unknown)"} closed the door.");
        isOpen = false;
        _openedAngle = 0f;
    }

    private IEnumerator RotateAroundPivot(Vector3 pivot, float totalAngle)
    {
        _isAnimating = true;
        
        Quaternion startRotation = transform.rotation;
        Quaternion targetRotation = startRotation * Quaternion.Euler(0f, totalAngle, 0f);
        
        // direction from pivot to current position (world)
        Vector3 startDirection = transform.position - pivot;
        
        float duration = Mathf.Max(0.0001f, Mathf.Abs(totalAngle) / rotationSpeed);
        float time = 0f;
        
        while (time < duration)
        {
            time += Time.deltaTime;
            float t = Mathf.Clamp01(time / duration);
            float eval = rotationCurve.Evaluate(t);
            
            Quaternion currentRotation = Quaternion.Slerp(startRotation, targetRotation, eval);
            
            // apply rotation and recompute position around pivot
            Vector3 newDir = currentRotation * Quaternion.Inverse(startRotation) * startDirection;
            transform.position = pivot + newDir;
            transform.rotation = currentRotation;
            
            yield return null;
        }
        
        // ensure final exact values
        transform.rotation = targetRotation;
        Vector3 finalDir = targetRotation * Quaternion.Inverse(startRotation) * startDirection;
        transform.position = pivot + finalDir;
        
        _isAnimating = false;
    }

    private float ChooseBestOpenAngle(Vector3 pivot, Vector3 invokerPosition)
    {
        const float a = 90f;
        const float b = -90f;

        Vector3 dir = transform.position - pivot;
        Quaternion rotA = Quaternion.Euler(0, a, 0);
        Quaternion rotB = Quaternion.Euler(0, b, 0);

        Vector3 posA = pivot + rotA * dir;
        Vector3 posB = pivot + rotB * dir;

        float distA = (invokerPosition - posA).sqrMagnitude;
        float distB = (invokerPosition - posB).sqrMagnitude;

        if (distA > distB + 0.0001f) return a;
        if (distB > distA + 0.0001f) return b;

        // Tie-breaker: use local Z test relative to pivot (door runs along X so compare Z)
        Vector3 localInvoker = transform.InverseTransformPoint(invokerPosition);
        Vector3 localPivot = transform.InverseTransformPoint(pivot);
        Vector3 localDir = localInvoker - localPivot;
        if (localDir.z > 0f) return b; else return a;
    }
    
    private void EmitDoorClose()
    {
        AudioEmitter.OnAudioEmit?.Invoke(transform.position, AudioManager.SoundType.DoorClose);
    }

    // Clears all static events. Called by StaticEventCleaner before scene reload.
    public static void ResetStaticEvents()
    {
        OnDoorOpenEvent = null;
        OnDoorCloseEvent = null;
        OnDoorLockedEvent = null;
        OnDoorUnlockedEvent = null;
        OnDoorBarricadedEvent = null;
        OnDoorUnbarricadedEvent = null;
    }
}
