using System.Collections;
using UnityEngine;

// Time-freeze / movement-block effects applied per tutorial step.
public partial class TutorialUIHandler
{
    private void ApplyStepEffects(TutorialStep step)
    {
        if (step.disableMovement && !_movementDisabled)
        {
            foreach (var eyes in FindObjectsOfType<Eyes>(false))
            {
                if (eyes == null) continue;
                _eyesStates[eyes] = eyes.RotationEnabled;
                eyes.SetRotationEnabled(false);
            }
            _movementDisabled = true;
        }

        if (step.freezeTime && !_timeFrozen)
        {
            SetTimescale(0f);
            _timeFrozen = true;
        }
        else if (!step.freezeTime && _timeFrozen)
        {
            SetTimescale(_savedTimeScale);
            _timeFrozen = false;
        }
    }

    private void ClearStepEffects()
    {
        if (_timeFrozen)
        {
            SetTimescale(_savedTimeScale);
            _timeFrozen = false;
        }
        if (_movementDisabled)
        {
            RestoreEyes();
            _movementDisabled = false;
        }
        if (_roomHighlightRenderer != null)
        {
            _roomHighlightRenderer.enabled = false;
            _roomHighlightRenderer = null;
        }

        if (_roomIconTracking)
        {
            _roomIconTracking = false;
            if (_roomIconElement != null)
                _roomIconElement.style.display = UnityEngine.UIElements.DisplayStyle.None;
        }

        _fixedHotbarTooltipTracking = false;

        RemoveItemOutline();
        RemoveDoorOutlines();
        RemoveFurnitureOutlines();
        _trackedRoomDoors.Clear();
        _trackedFurnitureTargets.Clear();
        _furnitureGroupTracking = false;
        _doorGroupTracking = false;
        _doorTooltipPositionInitialized = false;
        _furnitureStepRoom = null;
        _doorStepRoom = null;
        HideGroupTrackingIcons();

        _overlayRoot?.RemoveFromClassList("no-transition");
    }

    private void RestoreEyes()
    {
        foreach (var kv in _eyesStates)
            if (kv.Key != null) kv.Key.SetRotationEnabled(kv.Value);
        _eyesStates.Clear();
    }

    private void SetTimescale(float target)
    {
        if (_timescaleCoroutine != null) StopCoroutine(_timescaleCoroutine);
        _timescaleCoroutine = StartCoroutine(LerpTimescale(Time.timeScale, target, 0.3f));
    }

    private IEnumerator LerpTimescale(float from, float to, float dur)
    {
        float start = Time.unscaledTime;
        float end   = start + dur;
        while (Time.unscaledTime < end)
        {
            float t = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(start, end, Time.unscaledTime));
            Time.timeScale       = Mathf.LerpUnclamped(from, to, t);
            Time.fixedDeltaTime  = _savedFixedDeltaTime * Time.timeScale;
            yield return null;
        }
        Time.timeScale      = to;
        Time.fixedDeltaTime = _savedFixedDeltaTime * Mathf.Max(0.001f, to);
    }
}
