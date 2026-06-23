using System.Collections;
using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public class DrawerFurniture : MonoBehaviour
{
    [System.Serializable]
    private class DrawerEntry
    {
        public string label;
        public Transform drawer;
    }

    private struct DrawerRuntimeState
    {
        public Vector3 closedLocalPosition;
        public bool isOpen;
        public Coroutine animationCoroutine;
    }

    [Header("Drawer Setup")]
    [SerializeField] private bool autoPopulateWhenEmpty = true;
    [SerializeField] private string drawerNameContains = "Drawer";
    [SerializeField] private bool closeOtherDrawersOnOpen;
    [SerializeField] private List<DrawerEntry> drawers = new List<DrawerEntry>();

    [Header("Open Settings")]
    [SerializeField] private Vector3 openLocalDirection = Vector3.right;
    [SerializeField] private float openDistance = 0.25f;
    [SerializeField] private float openDuration = 0.18f;
    [SerializeField] private AnimationCurve openCurve = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);

    private DrawerRuntimeState[] _runtimeStates;

    private void Reset()
    {
        AutoPopulateDrawers(forceRebuild: true);
    }

    private void Awake()
    {
        EnsureDefinitionsAreValid();
        BuildRuntimeState();
    }

    private void OnValidate()
    {
        if (autoPopulateWhenEmpty && drawers.Count == 0)
        {
            AutoPopulateDrawers(forceRebuild: true);
        }

        EnsureDefinitionsAreValid();

        if (Application.isPlaying)
        {
            RefreshDrawerTransformsImmediate();
        }
    }

    private void OnDisable()
    {
        if (_runtimeStates == null)
        {
            return;
        }

        for (int i = 0; i < _runtimeStates.Length; i++)
        {
            if (_runtimeStates[i].animationCoroutine != null)
            {
                StopCoroutine(_runtimeStates[i].animationCoroutine);
                _runtimeStates[i].animationCoroutine = null;
            }
        }
    }

    [ContextMenu("Auto Populate Drawers")]
    private void AutoPopulateDrawersContextMenu()
    {
        AutoPopulateDrawers(forceRebuild: true);
    }

    public bool CanInteract(Collider hitCollider)
    {
        return TryGetDrawerIndex(hitCollider, out _);
    }

    public bool TryInteract(Collider hitCollider)
    {
        if (!TryGetDrawerIndex(hitCollider, out int drawerIndex))
        {
            return false;
        }

        ToggleDrawer(drawerIndex);
        return true;
    }

    public bool TryGetDrawerIndex(Collider hitCollider, out int drawerIndex)
    {
        drawerIndex = -1;

        if (hitCollider == null)
        {
            return false;
        }

        Transform hitTransform = hitCollider.transform;
        for (int i = 0; i < drawers.Count; i++)
        {
            Transform drawer = drawers[i].drawer;
            if (drawer == null)
            {
                continue;
            }

            if (hitTransform == drawer || hitTransform.IsChildOf(drawer))
            {
                drawerIndex = i;
                return true;
            }
        }

        return false;
    }

    public int AddDrawerTransformsTo(List<Transform> results)
    {
        if (results == null)
        {
            return 0;
        }

        if (autoPopulateWhenEmpty && drawers.Count == 0)
        {
            AutoPopulateDrawers(forceRebuild: true);
        }

        EnsureDefinitionsAreValid();

        int addedCount = 0;
        for (int i = 0; i < drawers.Count; i++)
        {
            Transform drawer = drawers[i].drawer;
            if (drawer == null)
            {
                continue;
            }

            results.Add(drawer);
            addedCount++;
        }

        return addedCount;
    }

    private void ToggleDrawer(int drawerIndex)
    {
        if (!IsValidDrawerIndex(drawerIndex))
        {
            return;
        }

        bool targetOpenState = !_runtimeStates[drawerIndex].isOpen;

        if (targetOpenState && closeOtherDrawersOnOpen)
        {
            for (int i = 0; i < drawers.Count; i++)
            {
                if (i == drawerIndex)
                {
                    continue;
                }

                SetDrawerOpen(i, false);
            }
        }

        SetDrawerOpen(drawerIndex, targetOpenState);
    }

    private void SetDrawerOpen(int drawerIndex, bool shouldOpen)
    {
        if (!IsValidDrawerIndex(drawerIndex))
        {
            return;
        }

        DrawerEntry entry = drawers[drawerIndex];
        if (entry.drawer == null)
        {
            return;
        }

        ref DrawerRuntimeState state = ref _runtimeStates[drawerIndex];
        if (state.animationCoroutine != null)
        {
            StopCoroutine(state.animationCoroutine);
            state.animationCoroutine = null;
        }

        Vector3 targetLocalPosition = shouldOpen
            ? state.closedLocalPosition + GetOpenOffset(entry.drawer)
            : state.closedLocalPosition;

        state.animationCoroutine = StartCoroutine(AnimateDrawer(drawerIndex, targetLocalPosition, shouldOpen));
    }

    private IEnumerator AnimateDrawer(int drawerIndex, Vector3 targetLocalPosition, bool shouldOpen)
    {
        Transform drawer = drawers[drawerIndex].drawer;
        if (drawer == null)
        {
            yield break;
        }

        Vector3 startLocalPosition = drawer.localPosition;
        float duration = Mathf.Max(0.01f, openDuration);
        AnimationCurve curve = openCurve != null && openCurve.length > 0
            ? openCurve
            : AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);

        float elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float normalizedTime = Mathf.Clamp01(elapsed / duration);
            float t = Mathf.Clamp01(curve.Evaluate(normalizedTime));
            drawer.localPosition = Vector3.LerpUnclamped(startLocalPosition, targetLocalPosition, t);
            yield return null;
        }

        drawer.localPosition = targetLocalPosition;
        _runtimeStates[drawerIndex].isOpen = shouldOpen;
        _runtimeStates[drawerIndex].animationCoroutine = null;
    }

    private void BuildRuntimeState()
    {
        _runtimeStates = new DrawerRuntimeState[drawers.Count];

        for (int i = 0; i < drawers.Count; i++)
        {
            if (drawers[i].drawer == null)
            {
                continue;
            }

            _runtimeStates[i].closedLocalPosition = drawers[i].drawer.localPosition;
            _runtimeStates[i].isOpen = false;
        }
    }

    private Vector3 GetOpenOffset(Transform drawer)
    {
        Vector3 direction = openLocalDirection.sqrMagnitude > 0.0001f
            ? openLocalDirection.normalized
            : Vector3.right;

        if (drawer == null)
        {
            return direction * Mathf.Max(0f, openDistance);
        }

        Vector3 worldDirection = drawer.TransformDirection(direction);
        Vector3 parentLocalDirection = drawer.parent != null
            ? drawer.parent.InverseTransformDirection(worldDirection)
            : worldDirection;

        if (parentLocalDirection.sqrMagnitude <= 0.0001f)
        {
            parentLocalDirection = Vector3.right;
        }

        return parentLocalDirection.normalized * Mathf.Max(0f, openDistance);
    }

    private void EnsureDefinitionsAreValid()
    {
        openDistance = Mathf.Max(0f, openDistance);
        openDuration = Mathf.Max(0.01f, openDuration);

        if (openCurve == null || openCurve.length == 0)
        {
            openCurve = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);
        }

        for (int i = drawers.Count - 1; i >= 0; i--)
        {
            DrawerEntry entry = drawers[i];
            if (entry == null || entry.drawer == null)
            {
                drawers.RemoveAt(i);
                continue;
            }

            if (string.IsNullOrWhiteSpace(entry.label))
            {
                entry.label = entry.drawer.name;
            }
        }
    }

    private void AutoPopulateDrawers(bool forceRebuild)
    {
        if (!forceRebuild && drawers.Count > 0)
        {
            return;
        }

        drawers.Clear();
        List<Transform> foundDrawers = new List<Transform>();
        CollectDrawerTransforms(transform, foundDrawers);

        for (int i = 0; i < foundDrawers.Count; i++)
        {
            drawers.Add(new DrawerEntry
            {
                label = foundDrawers[i].name,
                drawer = foundDrawers[i]
            });
        }
    }

    private void CollectDrawerTransforms(Transform root, List<Transform> foundDrawers)
    {
        string requiredName = drawerNameContains ?? string.Empty;

        for (int i = 0; i < root.childCount; i++)
        {
            Transform child = root.GetChild(i);
            if (child.name.IndexOf(requiredName, System.StringComparison.OrdinalIgnoreCase) >= 0)
            {
                foundDrawers.Add(child);
            }

            CollectDrawerTransforms(child, foundDrawers);
        }
    }

    private bool IsValidDrawerIndex(int drawerIndex)
    {
        return drawerIndex >= 0
            && drawerIndex < drawers.Count
            && _runtimeStates != null
            && drawerIndex < _runtimeStates.Length;
    }

    private void RefreshDrawerTransformsImmediate()
    {
        if (_runtimeStates == null)
        {
            return;
        }

        for (int i = 0; i < drawers.Count && i < _runtimeStates.Length; i++)
        {
            Transform drawer = drawers[i].drawer;
            if (drawer == null)
            {
                continue;
            }

            if (_runtimeStates[i].animationCoroutine != null)
            {
                StopCoroutine(_runtimeStates[i].animationCoroutine);
                _runtimeStates[i].animationCoroutine = null;
            }

            Vector3 targetLocalPosition = _runtimeStates[i].isOpen
                ? _runtimeStates[i].closedLocalPosition + GetOpenOffset(drawer)
                : _runtimeStates[i].closedLocalPosition;

            drawer.localPosition = targetLocalPosition;
        }
    }
}
