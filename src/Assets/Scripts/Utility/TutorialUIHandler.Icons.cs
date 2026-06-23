using UnityEngine;
using UnityEngine.UIElements;

// Tooltip key icons + low-level layout/mask helpers for the tutorial overlay.
public partial class TutorialUIHandler
{
    private void LoadIcons(string[] buttons)
    {
        if (_tooltipIconSingle != null) _tooltipIconSingle.style.display = DisplayStyle.None;
        if (_tooltipIconsWasd  != null) _tooltipIconsWasd.style.display  = DisplayStyle.None;

        if (buttons == null || buttons.Length == 0) return;

        if (buttons.Length == 1 && _tooltipIconSingle != null && _btnSingle != null)
        {
            _btnSingle.text = buttons[0];
            _tooltipIconSingle.style.display = DisplayStyle.Flex;
        }
        else if (buttons.Length == 4 && _tooltipIconsWasd != null
                 && _btnW != null && _btnA != null && _btnS != null && _btnD != null)
        {
            _btnW.text = buttons[0]; _btnA.text = buttons[1];
            _btnS.text = buttons[2]; _btnD.text = buttons[3];
            _tooltipIconsWasd.style.display = DisplayStyle.Flex;
        }
    }

    private void UpdateKeyIcon(string name)
    {
        switch (name)
        {
            case "KeyW": _btnW?.AddToClassList("icon-pressed"); break;
            case "KeyA": _btnA?.AddToClassList("icon-pressed"); break;
            case "KeyS": _btnS?.AddToClassList("icon-pressed"); break;
            case "KeyD": _btnD?.AddToClassList("icon-pressed"); break;
            // Any other required event with a single-key tooltip lights up the single icon.
            default:     _btnSingle?.AddToClassList("icon-pressed"); break;
        }
    }

    private void ResetKeyIcons()
    {
        _btnW?.RemoveFromClassList("icon-pressed");
        _btnA?.RemoveFromClassList("icon-pressed");
        _btnS?.RemoveFromClassList("icon-pressed");
        _btnD?.RemoveFromClassList("icon-pressed");
        _btnSingle?.RemoveFromClassList("icon-pressed");
    }

    private void SetRect(VisualElement e, float l, float t, float w, float h)
    {
        if (e == null) return;
        e.style.position = Position.Absolute;
        e.style.left  = l; e.style.top    = t;
        e.style.width = w; e.style.height = h;
    }

    private void SetMaskHole(float screenWidth, float screenHeight)
    {
        SetMaskFull(screenWidth, screenHeight);
    }

    private void ClearMaskHole()
    {
        if (_maskSolid == null) return;
        _maskSolid.style.display = DisplayStyle.None;
        _maskSolid.style.borderTopWidth    = 0f;
        _maskSolid.style.borderLeftWidth   = 0f;
        _maskSolid.style.borderRightWidth  = 0f;
        _maskSolid.style.borderBottomWidth = 0f;
    }

    private void SetMaskFull(float screenWidth, float screenHeight)
    {
        if (_maskSolid == null) return;
        float hugeBorder = Mathf.Max(screenWidth, screenHeight) + 16f;

        _maskSolid.style.display = DisplayStyle.Flex;
        _maskSolid.style.left = -hugeBorder;
        _maskSolid.style.top = -hugeBorder;
        _maskSolid.style.width = 0f;
        _maskSolid.style.height = 0f;
        _maskSolid.style.borderTopWidth = hugeBorder;
        _maskSolid.style.borderLeftWidth = hugeBorder;
        _maskSolid.style.borderRightWidth = hugeBorder;
        _maskSolid.style.borderBottomWidth = hugeBorder;
    }
}
