using UnityEngine;
using Cysharp.Threading.Tasks;
using System.Threading;

public class InfoBoard : MonoBehaviour
{
    [Header("Content")]
    [SerializeField] private string boardTitle = "Evacuation Plan";

    [SerializeField] private Color titleColor = new Color(0.3f, 0.6f, 1f, 1f);

    [TextArea(3, 10)]
    [SerializeField] private string[] infoLines = new string[]
    {
        "Follow the arrows to the nearest exit."
    };

    [Header("Emission Pulse")]
    [SerializeField] private GameObject _pulseTargetObject;

    [SerializeField] private Material _pulseMaterial;

    [SerializeField] private string _emissionProperty = "_EmissionAmount";

    [SerializeField] private float _emissionMin = 0f;

    [SerializeField] private float _emissionMax = 3.6f;

    [SerializeField] private float _pulseDuration = 1.5f;

    [SerializeField] private float _totalPulseDuration = 0f;

    private bool _wasRead;
    private bool _isPulsing;
    private int _emissionPropertyId;
    private CancellationTokenSource _pulseCts;


    // Whether this board has been read by the player.
    public bool WasRead => _wasRead;

    // Title of this board for crosshair text.
    public string BoardTitle => boardTitle;
    private void Awake()
    {
        if (!string.IsNullOrEmpty(_emissionProperty))
            _emissionPropertyId = Shader.PropertyToID(_emissionProperty);
    }

    private void OnDestroy()
    {
        StopPulse();
    }

    // Called by the Interaction system when the player presses E while looking at this board.
    // Shows the evacuation plan text and toggles the arrow guide pulse on/off.
    public void Interact()
    {
        ShowContent();

        if (!_wasRead)
        {
            _wasRead = true;
            DLog.Log($"[InfoBoard] Player read: {boardTitle}");
        }

        if (_isPulsing)
            StopPulse();
        else
            StartPulse();
    }


    private void ShowContent()
    {
        if (UIManager.Instance == null) return;
        DialogueManager.StartInfoBoardDialogue(boardTitle, titleColor, infoLines);
    }


    private void StartPulse()
    {
        if (_pulseMaterial == null)
        {
            DLog.LogWarning($"[InfoBoard] {boardTitle}: no pulse material assigned.");
            return;
        }

        if (_pulseTargetObject != null)
            _pulseTargetObject.SetActive(true);

        _isPulsing = true;

        _pulseCts?.Cancel();
        _pulseCts?.Dispose();
        _pulseCts = new CancellationTokenSource();

        PulseEmissionAsync(_pulseCts.Token).Forget();
    }

    private void StopPulse()
    {
        _isPulsing = false;

        _pulseCts?.Cancel();
        _pulseCts?.Dispose();
        _pulseCts = null;

        if (_pulseMaterial != null)
            _pulseMaterial.SetFloat(_emissionPropertyId, _emissionMin);

        if (_pulseTargetObject != null)
            _pulseTargetObject.SetActive(false);
    }

    private async UniTaskVoid PulseEmissionAsync(CancellationToken cancellationToken)
    {
        float elapsed = 0f;
        float halfCycle = _pulseDuration * 0.5f;

        if (halfCycle <= 0f) halfCycle = 0.75f;

        while (!cancellationToken.IsCancellationRequested)
        {
            if (_totalPulseDuration > 0f && elapsed >= _totalPulseDuration)
            {
                StopPulse();
                return;
            }

            float t = Mathf.PingPong(elapsed / halfCycle, 1f);
            _pulseMaterial.SetFloat(_emissionPropertyId, Mathf.Lerp(_emissionMin, _emissionMax, t));

            elapsed += Time.deltaTime;

            await UniTask.Yield(PlayerLoopTiming.Update, cancellationToken);
        }
    }
}
