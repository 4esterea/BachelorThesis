using UnityEngine;

[DisallowMultipleComponent]
public class PhoneController : MonoBehaviour
{
    private const string FullVolumeTextureResourcePath = "Materials/Textures/screen_fullvolume";
    private const string MuteTextureResourcePath = "Materials/Textures/screen_mute";
    private const string CallTextureResourcePath = "Materials/Textures/screen_call";
    private const string PhoneRingClipResourcePath = "Audio/Sounds/phonering";
    private const string MuteClipResourcePath = "Audio/Sounds/mute";
    private const string UnmuteClipResourcePath = "Audio/Sounds/unmute";
    private const string EndCallClipResourcePath = "Audio/Sounds/endcall";
    private static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");
    private static readonly int EmissionMapId = Shader.PropertyToID("_EmissionMap");

    [Header("References")]
    [SerializeField] private Renderer targetRenderer;
    [SerializeField] private Renderer[] visualRenderers;
    [SerializeField] private int screenMaterialIndex = 1;
    [SerializeField] private AudioSource[] controlledAudioSources;

    [Header("State")]
    [SerializeField] private bool startMuted;

    [Header("Incoming Call")]
    [SerializeField] private float minCallDelayFromActivePhase = 20f;
    [SerializeField] private float maxCallDelayFromActivePhase = 120f;

    [Header("Audio Volumes")]
    [SerializeField] private float ringVolume = 1f;
    [SerializeField] private float muteSoundVolume = 1f;
    [SerializeField] private float unmuteSoundVolume = 1f;
    [SerializeField] private float endCallSoundVolume = 1f;

    private Material _screenMaterialInstance;
    private Texture _fullVolumeTexture;
    private Texture _muteTexture;
    private Texture _callTexture;
    private AudioClip _ringClip;
    private AudioClip _muteClip;
    private AudioClip _unmuteClip;
    private AudioClip _endCallClip;
    private AudioSource _ringAudioSource;
    private AudioSource _feedbackAudioSource;
    private float _audibleRingElapsed;
    private bool _isMuted;
    private bool _audioSourcesCached;
    private float[] _cachedVolumes;
    private bool _wasActivePhaseLastTick;
    private float _activePhaseStartTime = -1f;
    private float _scheduledCallDelay = -1f;
    private bool _incomingCallActive;
    private bool _callResolvedThisActivePhase;
    private Transform _playerTransform;

    public bool IsMuted => _isMuted;
    public bool IsIncomingCallActive => _incomingCallActive;

    private void Awake()
    {
        ResolveReferences();
        ResolveAudioSources();
        EnsureAudioSourcesCached();
        LoadResources();
        ResolvePlayerTransform();
        _isMuted = startMuted;
        ApplyMuteState();
        ApplyScreenTexture();
    }

    private void Start()
    {
        ResolvePlayerTransform();
    }

    private void OnEnable()
    {
        ResolveReferences();
        ResolveAudioSources();
        EnsureAudioSourcesCached();
        LoadResources();
        ResolvePlayerTransform();
        ApplyMuteState();
        ApplyScreenTexture();
        UpdateRingingPlayback();
    }

    private void OnDestroy()
    {
    }

    public void TickPhoneState(bool isHeld)
    {
        UpdateActivePhaseState();
        TryTriggerScheduledIncomingCall();
        TickAudibleRingDanger();
        UpdateRingingPlayback();
    }

    public void ToggleMute()
    {
        SetMuted(!_isMuted);
    }

    public void SetVisualVisible(bool visible)
    {
        ResolveReferences();

        if (visualRenderers == null || visualRenderers.Length == 0)
        {
            return;
        }

        for (int i = 0; i < visualRenderers.Length; i++)
        {
            if (visualRenderers[i] != null)
            {
                visualRenderers[i].enabled = visible;
            }
        }
    }

    public void SetMuted(bool muted)
    {
        if (_isMuted == muted)
        {
            return;
        }

        _isMuted = muted;
        ApplyMuteState();

        if (_isMuted)
        {
            PlayFeedbackClip(_muteClip, muteSoundVolume);
            StopRinging();
            TaskManager.Instance?.CompleteTask("mute_phone");
            TutorialUIHandler.RaiseGlobalEvent("PhoneMuted");
        }
        else
        {
            PlayFeedbackClip(_unmuteClip, unmuteSoundVolume);
        }

        ApplyScreenTexture();
        UpdateRingingPlayback();
    }

    public bool TryDismissIncomingCall()
    {
        if (!_incomingCallActive)
        {
            return false;
        }

        PlayFeedbackClip(_endCallClip, endCallSoundVolume);
        EndIncomingCall(true);
        return true;
    }

    [ContextMenu("Debug/Trigger Incoming Call")]
    private void DebugTriggerIncomingCall()
    {
        BeginIncomingCall(true);
    }

    [ContextMenu("Debug/Reset Incoming Call")]
    private void DebugResetIncomingCall()
    {
        EndIncomingCall(false);
        _callResolvedThisActivePhase = false;
        ApplyScreenTexture();
    }

    private void UpdateActivePhaseState()
    {
        bool isActivePhase = GameManager.Instance != null && GameManager.Instance.CurrentPhase == GamePhase.Active;

        if (isActivePhase && !_wasActivePhaseLastTick)
        {
            _activePhaseStartTime = Time.time;
            _scheduledCallDelay = Random.Range(
                Mathf.Min(minCallDelayFromActivePhase, maxCallDelayFromActivePhase),
                Mathf.Max(minCallDelayFromActivePhase, maxCallDelayFromActivePhase));
            _callResolvedThisActivePhase = false;
            _incomingCallActive = false;
            ApplyScreenTexture();
        }
        else if (!isActivePhase && _wasActivePhaseLastTick)
        {
            ResetActivePhaseCallState();
        }

        _wasActivePhaseLastTick = isActivePhase;
    }

    private void TryTriggerScheduledIncomingCall()
    {
        if (!_wasActivePhaseLastTick || _callResolvedThisActivePhase || _incomingCallActive)
        {
            return;
        }

        if (_activePhaseStartTime < 0f || _scheduledCallDelay < 0f)
        {
            return;
        }

        if ((Time.time - _activePhaseStartTime) < _scheduledCallDelay)
        {
            return;
        }

        if (_isMuted)
        {
            return;
        }

        BeginIncomingCall(true);
    }

    private void BeginIncomingCall(bool keepScheduledState)
    {
        LoadResources();
        _incomingCallActive = true;
        _audibleRingElapsed = 0f;

        if (!keepScheduledState)
        {
            _callResolvedThisActivePhase = false;
        }

        ApplyScreenTexture();
        UpdateRingingPlayback();
    }

    private void EndIncomingCall(bool markResolvedForPhase)
    {
        _incomingCallActive = false;
        _audibleRingElapsed = 0f;
        if (markResolvedForPhase)
        {
            _callResolvedThisActivePhase = true;
        }

        StopRinging();
        ApplyScreenTexture();
    }

    private void ResetActivePhaseCallState()
    {
        _wasActivePhaseLastTick = false;
        _activePhaseStartTime = -1f;
        _scheduledCallDelay = -1f;
        _callResolvedThisActivePhase = false;
        _incomingCallActive = false;
        _audibleRingElapsed = 0f;
        StopRinging();
        ApplyScreenTexture();
    }

    private void ResolveReferences()
    {
        if (targetRenderer == null)
        {
            targetRenderer = GetComponent<Renderer>();
        }

        if (targetRenderer == null)
        {
            targetRenderer = GetComponentInChildren<Renderer>(true);
        }

        if (targetRenderer == null)
        {
            return;
        }

        if (visualRenderers == null || visualRenderers.Length == 0)
        {
            visualRenderers = GetComponentsInChildren<Renderer>(true);
        }

        Material[] materials = targetRenderer.materials;
        if (screenMaterialIndex < 0 || screenMaterialIndex >= materials.Length)
        {
            DLog.LogWarning($"PhoneController: invalid screen material index {screenMaterialIndex} on {name}.");
            return;
        }

        _screenMaterialInstance = materials[screenMaterialIndex];
    }

    private void ResolveAudioSources()
    {
        if (controlledAudioSources == null || controlledAudioSources.Length == 0)
        {
            controlledAudioSources = GetComponentsInChildren<AudioSource>(true);
        }

        if (_ringAudioSource == null)
        {
            for (int i = 0; i < controlledAudioSources.Length; i++)
            {
                if (controlledAudioSources[i] != null)
                {
                    _ringAudioSource = controlledAudioSources[i];
                    break;
                }
            }
        }

        if (_ringAudioSource == null)
        {
            _ringAudioSource = gameObject.AddComponent<AudioSource>();
        }

        _ringAudioSource.playOnAwake = false;
        _ringAudioSource.loop = true;
        _ringAudioSource.spatialBlend = 0f;
        _ringAudioSource.dopplerLevel = 0f;
        _ringAudioSource.volume = ringVolume;

        if (_feedbackAudioSource == null)
        {
            _feedbackAudioSource = gameObject.AddComponent<AudioSource>();
        }

        _feedbackAudioSource.playOnAwake = false;
        _feedbackAudioSource.loop = false;
        _feedbackAudioSource.spatialBlend = 0f;
        _feedbackAudioSource.dopplerLevel = 0f;
    }

    private void EnsureAudioSourcesCached()
    {
        if (_audioSourcesCached)
        {
            return;
        }

        ResolveAudioSources();

        _cachedVolumes = new float[controlledAudioSources.Length];
        for (int i = 0; i < controlledAudioSources.Length; i++)
        {
            _cachedVolumes[i] = controlledAudioSources[i] != null ? controlledAudioSources[i].volume : 0f;
        }

        _audioSourcesCached = true;
    }

    private void LoadResources()
    {
        if (_fullVolumeTexture == null)
        {
            _fullVolumeTexture = Resources.Load<Texture>(FullVolumeTextureResourcePath);
        }

        if (_muteTexture == null)
        {
            _muteTexture = Resources.Load<Texture>(MuteTextureResourcePath);
        }

        if (_callTexture == null)
        {
            _callTexture = Resources.Load<Texture>(CallTextureResourcePath);
        }

        if (_ringClip == null)
        {
            _ringClip = Resources.Load<AudioClip>(PhoneRingClipResourcePath);
        }

        if (_muteClip == null)
        {
            _muteClip = Resources.Load<AudioClip>(MuteClipResourcePath);
        }

        if (_unmuteClip == null)
        {
            _unmuteClip = Resources.Load<AudioClip>(UnmuteClipResourcePath);
        }

        if (_endCallClip == null)
        {
            _endCallClip = Resources.Load<AudioClip>(EndCallClipResourcePath);
        }
    }

    private void ApplyMuteState()
    {
        EnsureAudioSourcesCached();

        for (int i = 0; i < controlledAudioSources.Length; i++)
        {
            AudioSource source = controlledAudioSources[i];
            if (source == null)
            {
                continue;
            }

            if (ReferenceEquals(source, _feedbackAudioSource) || ReferenceEquals(source, _ringAudioSource))
            {
                continue;
            }

            source.mute = _isMuted;
            source.volume = _isMuted ? 0f : _cachedVolumes[i];
        }
    }

    private void UpdateRingingPlayback()
    {
        ResolveAudioSources();
        LoadResources();

        if (_ringAudioSource == null || _ringClip == null)
        {
            return;
        }

        if (_incomingCallActive && !_isMuted)
        {
            _ringAudioSource.volume = ringVolume;
            if (_ringAudioSource.clip != _ringClip)
            {
                _ringAudioSource.clip = _ringClip;
            }

            if (!_ringAudioSource.isPlaying)
            {
                _ringAudioSource.Play();
            }
        }
        else
        {
            _ringAudioSource.volume = 0f;
            StopRinging();
        }
    }

    private void StopRinging()
    {
        if (_ringAudioSource != null && _ringAudioSource.isPlaying)
        {
            _ringAudioSource.Stop();
        }
    }

    private void TickAudibleRingDanger()
    {
        if (!_incomingCallActive || _isMuted)
        {
            _audibleRingElapsed = 0f;
            return;
        }

        _audibleRingElapsed += Time.deltaTime;
        if (_audibleRingElapsed < 1f)
        {
            return;
        }

        Vector3 heardPosition = _playerTransform != null ? _playerTransform.position : transform.position;

        while (_audibleRingElapsed >= 1f)
        {
            _audibleRingElapsed -= 1f;
            Shooter.NotifyPhoneRingHeard(heardPosition);
        }
    }

    private void ResolvePlayerTransform()
    {
        if (_playerTransform != null)
        {
            return;
        }

        GameObject player = GameObject.FindGameObjectWithTag("Player");
        if (player != null)
        {
            _playerTransform = player.transform;
        }
    }

    private void PlayFeedbackClip(AudioClip clip, float volumeScale = 1f)
    {
        if (clip == null)
        {
            return;
        }

        ResolveAudioSources();
        if (_feedbackAudioSource == null)
        {
            return;
        }

        _feedbackAudioSource.PlayOneShot(clip, volumeScale);
    }

    private void ApplyScreenTexture()
    {
        if (_screenMaterialInstance == null)
        {
            ResolveReferences();
        }

        if (_screenMaterialInstance == null)
        {
            return;
        }

        LoadResources();

        Texture screenTexture = _fullVolumeTexture;
        if (_isMuted)
        {
            screenTexture = _muteTexture;
        }
        else if (_incomingCallActive && _callTexture != null)
        {
            screenTexture = _callTexture;
        }

        if (screenTexture == null)
        {
            return;
        }

        if (_screenMaterialInstance.HasProperty(BaseMapId))
        {
            _screenMaterialInstance.SetTexture(BaseMapId, screenTexture);
        }

        if (_screenMaterialInstance.HasProperty(EmissionMapId))
        {
            _screenMaterialInstance.SetTexture(EmissionMapId, screenTexture);
            _screenMaterialInstance.EnableKeyword("_EMISSION");
        }
    }
}
