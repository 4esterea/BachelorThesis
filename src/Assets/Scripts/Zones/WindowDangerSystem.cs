using System.Collections.Generic;
using UnityEngine;

// Centralized window danger handler. 
[RequireComponent(typeof(Collider))]
public class WindowDangerSystem : MonoBehaviour
{
    public static WindowDangerSystem Instance { get; private set; }

    [Header("Window Detection")]
    [SerializeField] private LayerMask windowLayer;

    [Header("Exposure")]
    [Tooltip("How long the player must stay in the window zone before a penalty is applied.")]
    [SerializeField] private float exposurePenaltySeconds = 1f;

    [Header("Cooldown")]
    [SerializeField] private float cooldownSeconds = 5f;

    private readonly Dictionary<int, float> _lastTriggerTimes = new Dictionary<int, float>(128);
    private readonly Dictionary<int, float> _activeWindows = new Dictionary<int, float>(128);

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            return;
        }

        Instance = this;
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    private void OnTriggerEnter(Collider other)
    {
        if (!IsWindowCollider(other)) return;
        if (GameManager.Instance == null || GameManager.Instance.CurrentPhase != GamePhase.Active) return;

        var id = other.GetInstanceID();
        if (IsInCooldown(id, Time.time)) return;

        if (!_activeWindows.ContainsKey(id))
            _activeWindows[id] = Time.time;
    }

    private void OnTriggerStay(Collider other)
    {
        if (!IsWindowCollider(other)) return;

        if (GameManager.Instance == null || GameManager.Instance.CurrentPhase != GamePhase.Active)
        {
            _activeWindows.Remove(other.GetInstanceID());
            return;
        }

        var id = other.GetInstanceID();
        var now = Time.time;

        if (IsInCooldown(id, now)) return;

        if (!_activeWindows.TryGetValue(id, out var enterTime))
        {
            _activeWindows[id] = now;
            return;
        }

        if (now - enterTime < exposurePenaltySeconds) return;

        _activeWindows.Remove(id);
        _lastTriggerTimes[id] = now;

        DLog.Log($"[WindowDangerSystem] Player penalised at {other.gameObject.name} - exposed to window for {exposurePenaltySeconds}s.");
        if (ScoreManager.Instance != null)
            ScoreManager.Instance.RegisterWindowPenalty();
    }

    private void OnTriggerExit(Collider other)
    {
        if (!IsWindowCollider(other)) return;
        _activeWindows.Remove(other.GetInstanceID());
    }

    private bool IsInCooldown(int windowId, float now)
    {
        if (_lastTriggerTimes.TryGetValue(windowId, out var lastTime))
            return now - lastTime < cooldownSeconds;

        return false;
    }

    private bool IsWindowCollider(Collider other)
    {
        if (windowLayer.value != 0)
        {
            var layerBit = 1 << other.gameObject.layer;
            if ((windowLayer.value & layerBit) != 0) return true;
        }

        return false;
    }
}
