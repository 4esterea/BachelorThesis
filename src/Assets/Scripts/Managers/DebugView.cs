using TMPro;
using UnityEngine;

public class DebugView : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private TextMeshProUGUI fpsText;
    [Header("Settings")]
    [SerializeField] private float updateInterval = 1f; // Update interval in seconds

    private float _timer = 0f;

    private void Update()
    {
        _timer += Time.deltaTime;
        if (_timer >= updateInterval)
        {
            UpdateFPSText();
            _timer = 0f;
        }
    }

    private void UpdateFPSText()
    {
        float fps = 1f / Time.deltaTime;
        fpsText.SetText("FPS: {0}", Mathf.Round(fps));
    }
}
