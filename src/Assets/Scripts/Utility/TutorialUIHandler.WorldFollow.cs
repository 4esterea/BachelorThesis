using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

// Per-frame world-to-screen tracking for tutorial steps that follow doors,
// furniture, or arbitrary world objects, plus the helpers that compute
// screen-space bounds and resolve the current room.
public partial class TutorialUIHandler
{
    private void UpdateFurnitureGroupFollow(float sw, float sh)
    {
        var cam = Camera.main;
        if (cam == null)
            return;

        for (int i = _trackedFurnitureTargets.Count - 1; i >= 0; i--)
        {
            if (_trackedFurnitureTargets[i] == null)
                _trackedFurnitureTargets.RemoveAt(i);
        }

        if (_trackedFurnitureTargets.Count == 0)
        {
            _furnitureGroupTracking = false;
            _doorTooltipPositionInitialized = false;
            RemoveFurnitureOutlines();
            HideGroupTrackingIcons();
            return;
        }

        List<Vector3> iconWorldPositions = new List<Vector3>(_trackedFurnitureTargets.Count);
        for (int i = 0; i < _trackedFurnitureTargets.Count; i++)
        {
            DoorDetector detector = _trackedFurnitureTargets[i];
            if (detector == null)
                continue;

            if (TryGetTrackingIconWorldPosition(detector.gameObject, out Vector3 iconWorldPosition))
                iconWorldPositions.Add(iconWorldPosition);
        }

        UpdateGroupTrackingIcons(iconWorldPositions, cam, sw, sh);

        if (_offscreenArrow != null)
            _offscreenArrow.RemoveFromClassList("show");

        PositionFixedTrackingTooltip(sw, sh);
    }

    private void UpdateDoorGroupFollow(float sw, float sh)
    {
        var cam = Camera.main;
        if (cam == null)
            return;

        for (int i = _trackedRoomDoors.Count - 1; i >= 0; i--)
        {
            if (_trackedRoomDoors[i] == null || _trackedRoomDoors[i].IsLocked)
                _trackedRoomDoors.RemoveAt(i);
        }

        if (_trackedRoomDoors.Count == 0)
        {
            _doorGroupTracking = false;
            _doorTooltipPositionInitialized = false;
            RemoveDoorOutlines();
            HideGroupTrackingIcons();
            return;
        }

        List<Vector3> iconWorldPositions = new List<Vector3>(_trackedRoomDoors.Count);
        for (int i = 0; i < _trackedRoomDoors.Count; i++)
        {
            Door door = _trackedRoomDoors[i];
            if (door == null)
                continue;

            if (TryGetTrackingIconWorldPosition(door, out Vector3 iconWorldPosition))
                iconWorldPositions.Add(iconWorldPosition);
        }

        UpdateGroupTrackingIcons(iconWorldPositions, cam, sw, sh);

        if (_offscreenArrow != null)
            _offscreenArrow.RemoveFromClassList("show");

        PositionFixedTrackingTooltip(sw, sh);
    }

    private Vector2 SmoothDoorTooltipPosition(Vector2 target)
    {
        if (!_doorTooltipPositionInitialized)
        {
            _doorTooltipPosition = target;
            _doorTooltipPositionInitialized = true;
            return target;
        }

        float t = 1f - Mathf.Exp(-14f * Time.unscaledDeltaTime);
        _doorTooltipPosition = Vector2.Lerp(_doorTooltipPosition, target, t);
        return _doorTooltipPosition;
    }

    private Rect WorldBoundsScreenRect(Bounds bounds, Camera cam, Vector3 fallbackPosition)
    {
        Vector3 center = bounds.center;
        Vector3 extents = bounds.extents;
        Vector3[] corners = new Vector3[8];
        int index = 0;

        for (int xi = -1; xi <= 1; xi += 2)
        {
            for (int yi = -1; yi <= 1; yi += 2)
            {
                for (int zi = -1; zi <= 1; zi += 2)
                {
                    corners[index++] = center + Vector3.Scale(extents, new Vector3(xi, yi, zi));
                }
            }
        }

        float minX = float.MaxValue;
        float minY = float.MaxValue;
        float maxX = float.MinValue;
        float maxY = float.MinValue;

        for (int i = 0; i < corners.Length; i++)
        {
            Vector3 screenPoint = cam.WorldToScreenPoint(corners[i]);
            if (screenPoint.z < 0f)
                continue;

            minX = Mathf.Min(minX, screenPoint.x);
            minY = Mathf.Min(minY, screenPoint.y);
            maxX = Mathf.Max(maxX, screenPoint.x);
            maxY = Mathf.Max(maxY, screenPoint.y);
        }

        if (minX == float.MaxValue)
        {
            Vector3 screenPoint = cam.WorldToScreenPoint(fallbackPosition);
            minX = screenPoint.x - 24f;
            maxX = screenPoint.x + 24f;
            minY = screenPoint.y - 24f;
            maxY = screenPoint.y + 24f;
        }

        return new Rect(minX, minY, Mathf.Max(32f, maxX - minX), Mathf.Max(32f, maxY - minY));
    }

    private GameObject ResolveCurrentDoorStepRoom()
    {
        if (_lockedTutorialRoom != null)
            return _lockedTutorialRoom;
        if (_doorStepRoom != null)
            return _doorStepRoom;

        GameObject player = GameObject.FindGameObjectWithTag("Player");
        GameObject[] rooms;
        try { rooms = GameObject.FindGameObjectsWithTag("Room"); }
        catch { rooms = Array.Empty<GameObject>(); }

        if (rooms == null || rooms.Length == 0)
            return _hideBranchRoom;

        if (player != null)
        {
            Vector3 playerPosition = player.transform.position;
            GameObject nearestRoom = null;
            float bestSqr = float.MaxValue;

            for (int i = 0; i < rooms.Length; i++)
            {
                GameObject room = rooms[i];
                if (room == null)
                    continue;

                Transform boundsTransform = room.transform.Find("Bounds");
                BoxCollider boundsCollider = boundsTransform != null ? boundsTransform.GetComponent<BoxCollider>() : null;
                if (boundsCollider != null && boundsCollider.bounds.Contains(playerPosition))
                    return room;

                float sqr = (room.transform.position - playerPosition).sqrMagnitude;
                if (sqr < bestSqr)
                {
                    bestSqr = sqr;
                    nearestRoom = room;
                }
            }

            if (nearestRoom != null)
                return nearestRoom;
        }

        return _hideBranchRoom;
    }

    private static bool IsDoorInsideRoom(Door door, GameObject room)
    {
        if (door == null || room == null)
            return false;

        Transform current = door.transform;
        while (current != null)
        {
            if (current.gameObject == room)
                return true;

            current = current.parent;
        }

        return false;
    }

    private static bool AreAllRoomDoorsLocked(GameObject room)
    {
        if (room == null)
            return false;

        Door[] doors = room.GetComponentsInChildren<Door>(true);
        if (doors == null || doors.Length == 0)
            return false;

        for (int i = 0; i < doors.Length; i++)
        {
            if (doors[i] == null || !doors[i].IsLocked)
                return false;
        }

        return true;
    }

    private static bool AreAllRoomDoorsBarricaded(GameObject room)
    {
        if (room == null)
            return false;

        Door[] doors = room.GetComponentsInChildren<Door>(true);
        if (doors == null || doors.Length == 0)
            return false;

        for (int i = 0; i < doors.Length; i++)
        {
            if (doors[i] == null || !doors[i].IsBarricaded)
                return false;
        }

        return true;
    }

    private void UpdateWorldObjectFollow(float sw, float sh)
    {
        var cam = Camera.main;
        if (cam == null || _followObject == null) return;

        var vp   = cam.WorldToViewportPoint(_followObject.transform.position);
        var rect = WorldObjectScreenRect(_followObject, cam);

        const float margin = 24f;
        bool behind    = vp.z < 0f;
        bool offscreen = behind
                         || rect.x < margin || rect.y < margin
                         || rect.x + rect.width  > sw - margin
                         || rect.y + rect.height > sh - margin;

        if (offscreen)
        {
            if (_tooltip != null) _tooltip.RemoveFromClassList("tooltip-visible");

            if (_offscreenArrow != null)
            {
                var center = new Vector2(sw * 0.5f, sh * 0.5f);
                Vector2 proj;
                if (!behind)
                {
                    proj = new Vector2(vp.x * sw, vp.y * sh);
                }
                else
                {
                    proj = new Vector2((1f - vp.x) * sw, (1f - vp.y) * sh);
                }

                var dir = (proj - center).normalized;
                float ang = Mathf.Atan2(-dir.y, dir.x) * Mathf.Rad2Deg;
                _offscreenArrow.style.rotate = new StyleRotate(Angle.Degrees(ang));

                float halfW = sw * 0.5f - 24f;
                float halfH = sh * 0.5f - 24f;
                float t     = float.MaxValue;
                if (Mathf.Abs(dir.x) > 0.0001f) t = Mathf.Min(t, halfW / Mathf.Abs(dir.x));
                if (Mathf.Abs(dir.y) > 0.0001f) t = Mathf.Min(t, halfH / Mathf.Abs(dir.y));
                if (t == float.MaxValue) t = halfW;
                var pos = center + dir * t;

                const float arrowW = 36f, arrowH = 36f;
                float arrowLeft = Mathf.Clamp(pos.x - arrowW * 0.5f, 8f, sw - 8f - arrowW);
                float arrowTop  = Mathf.Clamp(sh - pos.y - arrowH * 0.5f, 8f, sh - 8f - arrowH);
                _offscreenArrow.style.left = arrowLeft;
                _offscreenArrow.style.top  = arrowTop;
                _offscreenArrow.AddToClassList("show");

                if (_tooltip != null)
                {
                    if (_tooltipText != null) _tooltipText.text = _followText;
                    PositionTooltip(
                        Mathf.Clamp(arrowLeft, 8, sw - 8 - 320),
                        Mathf.Clamp(arrowTop + arrowH + 8f, 8, sh - 8 - 120f),
                        new Rect(arrowLeft, arrowTop, arrowW, arrowH));
                    _tooltip.style.display = DisplayStyle.Flex;
                    _tooltip.style.opacity = 1f;
                    _tooltip.AddToClassList("tooltip-visible");
                }
            }
        }
        else
        {
            if (_offscreenArrow != null) _offscreenArrow.RemoveFromClassList("show");

            float left   = rect.x;
            float top    = sh - (rect.y + rect.height);
            float width  = rect.width;
            float height = rect.height;

            if (_tooltipText != null) _tooltipText.text = _followText;
            PositionTooltip(Mathf.Clamp(left, 8, sw - 8 - 320), top + height + 10f,
                            new Rect(left, top, width, height));

            if (_tooltip != null)
            {
                _tooltip.style.display = DisplayStyle.Flex;
                _tooltip.style.opacity = 1f;
                _tooltip.AddToClassList("tooltip-visible");
            }
        }
    }

    private Rect WorldObjectScreenRect(GameObject go, Camera cam)
    {
        if (go == null) return default;
        var r = go.GetComponentInChildren<Renderer>();
        Vector3[] pts;
        if (r != null)
        {
            var b = r.bounds; var c = b.center; var e = b.extents;
            pts = new Vector3[8]; int i = 0;
            for (int xi = -1; xi <= 1; xi += 2)
                for (int yi = -1; yi <= 1; yi += 2)
                    for (int zi = -1; zi <= 1; zi += 2)
                        pts[i++] = c + Vector3.Scale(e, new Vector3(xi, yi, zi));
        }
        else pts = new[] { go.transform.position };

        float minX = float.MaxValue, minY = float.MaxValue;
        float maxX = float.MinValue, maxY = float.MinValue;
        foreach (var p in pts)
        {
            var sp = cam.WorldToScreenPoint(p);
            if (sp.z < 0) continue;
            minX = Mathf.Min(minX, sp.x); minY = Mathf.Min(minY, sp.y);
            maxX = Mathf.Max(maxX, sp.x); maxY = Mathf.Max(maxY, sp.y);
        }
        if (minX == float.MaxValue)
        {
            var sp = cam.WorldToScreenPoint(go.transform.position);
            minX = sp.x - 24; maxX = sp.x + 24; minY = sp.y - 24; maxY = sp.y + 24;
        }
        return new Rect(minX, minY, Mathf.Max(32, maxX - minX), Mathf.Max(32, maxY - minY));
    }
}
