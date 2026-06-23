using System.Collections.Generic;
using UnityEngine;

public class AudioManager : MonoBehaviour
{
    public enum SoundType
    {
        DoorOpen,
        DoorClose,
        DoorLock,
        DoorUnlock,
        DoorClosed,
        Gunshot,
        ShooterHurt,
        ShooterMetalHit,
        ShooterStab,
        Footstep,
        FootstepRun,
        FootstepCrouch,
        FootstepShooter,
        Jump,
    }

    public static AudioManager Instance { get; private set; }

    [Header("Settings")]
    [SerializeField] private float globalVolume = 1f;

    [Header("Doors")]
    [SerializeField] private float doorVolume = 1f;

    [Header("Weapons")]
    [SerializeField] private float gunshotVolume;
    [SerializeField]
    private float gunshotMinDistance = 30f;
    [SerializeField]
    private float gunshotMaxDistance = 80f;
    [SerializeField]
    private bool gunshotUseLinearRolloff = true;

    [Header("Shooter Hit Sounds")]
    [SerializeField] private float shooterHurtVolume = 1f;
    [SerializeField] private float shooterMetalHitVolume = 1f;
    [SerializeField] private float shooterStabVolume = 1f;

    [Header("Footsteps")]
    [SerializeField] private AudioClip[] footstepClips;
    [SerializeField] private float footstepsVolume = 1f;
    [SerializeField] private float shooterFootstepsVolume = 1f;
    [SerializeField] private AudioClip jumpClip;
    [SerializeField] private float jumpVolume = 1f;

    [Header("Self Sounds (Player)")]
    [SerializeField] private bool selfSoundsUseListenerPosition = true;
    [SerializeField] private float selfSoundForwardOffset = 0.1f;

    [Header("Ambient (Inside/Outside)")]
    [SerializeField] private AudioClip ambientInsideClip;
    [SerializeField] private AudioClip ambientOutsideClip;
    [SerializeField] private float ambientRoofCheckDistance = 8f;
    [SerializeField] private LayerMask ambientRoofLayerMask = ~0;
    [SerializeField] private float ambientCheckInterval = 0.25f;
    [SerializeField] private float ambientCrossfadeTime = 0.6f;

    [Header("Voice Settings")]
    [SerializeField] private float voiceVolume = 1f;

    [Header("Tinnitus (From Screen FX)")]
    [SerializeField] private bool enableTinnitus = true;
    [SerializeField] private AudioClip tinnitusClip;
    [SerializeField] private float tinnitusBaseVolume = 0.05f;
    [SerializeField] private float tinnitusMaxVolume = 0.6f;
    [SerializeField] private float tinnitusFadeInTime = 0.2f;
    [SerializeField] private float tinnitusFadeOutTime = 1.2f;
    [SerializeField] private float tinnitusSilenceBeforeFade = 2f;
    [SerializeField] private float tinnitusHearDistance = 40f;
    [SerializeField] private float tinnitusStressSmoothing = 0.35f;
    [SerializeField] private float tinnitusMinAudibleFloor = 0.04f;
    [SerializeField] private float tinnitusStopDelay = 1.25f;
    [SerializeField] private bool tinnitusKeepAlive = true;
    [SerializeField] private float tinnitusCrossfadeTime = 0.25f;
    [SerializeField] private float tinnitusOverlayGain = 1.15f;
    [Range(0f, 1f)]
    [SerializeField] private float tinnitusDuckOthers = 0.35f;

    [Header("Threat Layers")]
    [SerializeField] private AudioClip crowdPanicClip;
    [SerializeField] private float crowdPanicMaxVolume = 0.45f;
    [SerializeField] private float crowdPanicFadeInTime = 0.35f;
    [SerializeField] private float crowdPanicFadeOutTime = 2.5f;
    [SerializeField] private float crowdPanicHoldAfterShot = 7f;
    [SerializeField] private AudioClip heartbeatClip;
    [SerializeField] private float heartbeatStartDistance = 22f;
    [SerializeField] private float heartbeatMinDistance = 3.5f;
    [SerializeField] private float heartbeatMaxVolume = 0.45f;
    [SerializeField] private float heartbeatFadeInTime = 0.2f;
    [SerializeField] private float heartbeatFadeOutTime = 0.5f;
    [SerializeField] private float heartbeatFarPitch = 0.9f;
    [SerializeField] private float heartbeatNearPitch = 1.7f;

    [Header("Police Siren (End-Game)")]
    [SerializeField] private AudioClip policeSirenClip;
    [SerializeField] private float policeSirenMaxVolume = 0.7f;
    [Tooltip("X = normalized time (0..1 over sirenDuration), Y = volume multiplier (0..1)")]
    [SerializeField] private AnimationCurve policeSirenVolumeCurve = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);
    [SerializeField] private float policeSirenDuration = 20f;

    [Header("Low-Pass By Obstacles")]
    [SerializeField] private bool enableLowPassObstacles = true;
    [SerializeField] private LayerMask occlusionLayerMask = ~0;
    [SerializeField] private float lowPassCutoffClear = 22000f;
    [SerializeField] private float lowPassCutoffMin = 1800f;
    [Range(0f, 1f)]
    [SerializeField] private float firstObstacleEffect = 0.35f;
    [Range(0f, 1f)]
    [SerializeField] private float effectIncreasePerStep = 0.2f;
    [SerializeField] private int obstacleEffectSteps = 3;
    [SerializeField] private float endpointIgnoreDistance = 0.2f;

    [Header("High-Pass By Distance")]
    [SerializeField] private bool enableHighPassDistance = true;
    [SerializeField] private float highPassNearDistance = 0f;
    [SerializeField] private float highPassFarDistance = 40f;
    [SerializeField] private float highPassCutoffNear = 10f;
    [SerializeField] private float highPassCutoffFar = 1200f;
    [SerializeField] private float highPassDistanceCurve = 1f;

    private AudioSource _ambientSrcA;
    private AudioSource _ambientSrcB;
    private int _activeAmbientIndex = 0;
    private bool _isCurrentlyIndoors = false;
    private float _ambientCheckTimer = 0f;
    private Coroutine _ambientFadeCoroutine;
    private int _lastFootstepIndex = -1;

    private Dictionary<SoundType, AudioClip> _cachedClips;
    private Transform _cachedListenerTransform;
    private readonly RaycastHit[] _occlusionHits = new RaycastHit[128];
    private AudioSource _tinnitusSrcA;
    private AudioSource _tinnitusSrcB;
    private int _activeTinnitusIndex = 0;
    private float _tinnitusCurrentVolume = 0f;
    private float _tinnitusTargetVolume = 0f;
    private float _tinnitusClipLength = 0f;
    private bool _tinnitusCrossfading = false;
    private float _lastTinnitusShotTime = -999f;
    private float _tinnitusSmoothedStress = 0f;
    private float _tinnitusSilentSince = -999f;
    private float _screenFxStress01 = 0f;
    private float _tinnitusMixDuck01 = 0f;
    private AudioSource _crowdPanicSrc;
    private float _crowdPanicCurrentVolume = 0f;
    private float _crowdPanicTargetVolume = 0f;
    private float _crowdPanicActiveUntil = -999f;
    private bool _crowdPanicTriggeredByFirstShot = false;
    private AudioSource _heartbeatSrc;
    private float _heartbeatCurrentVolume = 0f;
    private float _heartbeatTargetVolume = 0f;
    private Vector3 _lastShooterPos = Vector3.zero;
    private bool _hasShooterPosition = false;
    private bool _ambientEnabled = true;

    private AudioSource _policeSirenSrc;
    private bool _policeSirenActive = false;
    private float _policeSirenElapsed = 0f;

    private void Awake()
    {
        if (Instance == null)
        {
            Instance = this;
        }
        else if (Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        AudioEmitter.OnAudioEmit += PlaySoundAtPoint;
        Shooter.OnGunshotFired += HandleShooterGunshot;
        Shooter.OnShooterPositionUpdate += HandleShooterPositionUpdate;
        NormalizeRuntimeSettings();

        _cachedClips = new Dictionary<SoundType, AudioClip>(12);
        CacheClip(SoundType.DoorOpen, "Audio/Sounds/door_open");
        CacheClip(SoundType.DoorClose, "Audio/Sounds/door_close");
        CacheClip(SoundType.DoorLock, "Audio/Sounds/door_lock");
        CacheClip(SoundType.DoorUnlock, "Audio/Sounds/door_unlock");
        CacheClip(SoundType.DoorClosed, "Audio/Sounds/door_closed");
        CacheClip(SoundType.Gunshot, "Audio/Sounds/Gunshot");
        CacheClip(SoundType.ShooterHurt, "Audio/Sounds/hurt");
        CacheClip(SoundType.ShooterMetalHit, "Audio/Sounds/metalhit");
        CacheClip(SoundType.ShooterStab, "Audio/Sounds/stab");

        var goA = new GameObject("_AudioManager_AmbientA");
        goA.transform.SetParent(transform, false);
        _ambientSrcA = goA.AddComponent<AudioSource>();
        _ambientSrcA.loop = true;
        _ambientSrcA.playOnAwake = false;
        _ambientSrcA.spatialBlend = 0f;
        _ambientSrcA.dopplerLevel = 0f;

        var goB = new GameObject("_AudioManager_AmbientB");
        goB.transform.SetParent(transform, false);
        _ambientSrcB = goB.AddComponent<AudioSource>();
        _ambientSrcB.loop = true;
        _ambientSrcB.playOnAwake = false;
        _ambientSrcB.spatialBlend = 0f;
        _ambientSrcB.dopplerLevel = 0f;

        if (ambientOutsideClip != null)
        {
            _ambientSrcA.clip = ambientOutsideClip;
            _ambientSrcA.volume = 1f;
            _ambientSrcA.Play();
            _activeAmbientIndex = 0;
            _isCurrentlyIndoors = false;
        }

        EnsureTinnitusSources();
        EnsureThreatLayerSources();
    }

    private void NormalizeRuntimeSettings()
    {
        globalVolume = Mathf.Max(0f, globalVolume);
        doorVolume = Mathf.Max(0f, doorVolume);
        gunshotVolume = Mathf.Max(0f, gunshotVolume);
        shooterHurtVolume = Mathf.Max(0f, shooterHurtVolume);
        shooterMetalHitVolume = Mathf.Max(0f, shooterMetalHitVolume);
        shooterStabVolume = Mathf.Max(0f, shooterStabVolume);
        gunshotMinDistance = Mathf.Max(0.1f, gunshotMinDistance);
        gunshotMaxDistance = Mathf.Max(gunshotMinDistance + 0.1f, gunshotMaxDistance);
        footstepsVolume = Mathf.Max(0f, footstepsVolume);
        shooterFootstepsVolume = Mathf.Max(0f, shooterFootstepsVolume);
        jumpVolume = Mathf.Max(0f, jumpVolume);

        ambientCheckInterval = Mathf.Max(0.05f, ambientCheckInterval);
        ambientCrossfadeTime = Mathf.Max(0.05f, ambientCrossfadeTime);

        lowPassCutoffClear = Mathf.Clamp(lowPassCutoffClear, 100f, 22000f);
        lowPassCutoffMin = Mathf.Clamp(lowPassCutoffMin, 100f, lowPassCutoffClear);
        firstObstacleEffect = Mathf.Clamp01(firstObstacleEffect);
        effectIncreasePerStep = Mathf.Clamp01(effectIncreasePerStep);
        obstacleEffectSteps = Mathf.Max(1, obstacleEffectSteps);
        endpointIgnoreDistance = Mathf.Max(0f, endpointIgnoreDistance);

        highPassNearDistance = Mathf.Max(0f, highPassNearDistance);
        highPassFarDistance = Mathf.Max(highPassNearDistance + 0.01f, highPassFarDistance);
        highPassCutoffNear = Mathf.Clamp(highPassCutoffNear, 10f, 22000f);
        highPassCutoffFar = Mathf.Clamp(highPassCutoffFar, highPassCutoffNear, 22000f);
        highPassDistanceCurve = Mathf.Clamp(highPassDistanceCurve, 0.1f, 4f);

        tinnitusBaseVolume = Mathf.Clamp01(tinnitusBaseVolume);
        tinnitusMaxVolume = Mathf.Clamp(tinnitusMaxVolume, tinnitusBaseVolume, 1f);
        tinnitusFadeInTime = Mathf.Max(0.01f, tinnitusFadeInTime);
        tinnitusFadeOutTime = Mathf.Max(0.01f, tinnitusFadeOutTime);
        tinnitusSilenceBeforeFade = Mathf.Max(0f, tinnitusSilenceBeforeFade);
        tinnitusHearDistance = Mathf.Max(0f, tinnitusHearDistance);
        tinnitusStressSmoothing = Mathf.Max(0.01f, tinnitusStressSmoothing);
        tinnitusMinAudibleFloor = Mathf.Clamp01(tinnitusMinAudibleFloor);
        tinnitusStopDelay = Mathf.Max(0f, tinnitusStopDelay);
        tinnitusCrossfadeTime = Mathf.Clamp(tinnitusCrossfadeTime, 0.02f, 1f);
        tinnitusOverlayGain = Mathf.Clamp(tinnitusOverlayGain, 0.1f, 3f);
        tinnitusDuckOthers = Mathf.Clamp01(tinnitusDuckOthers);
        crowdPanicMaxVolume = Mathf.Clamp01(crowdPanicMaxVolume);
        crowdPanicFadeInTime = Mathf.Max(0.01f, crowdPanicFadeInTime);
        crowdPanicFadeOutTime = Mathf.Max(0.01f, crowdPanicFadeOutTime);
        crowdPanicHoldAfterShot = Mathf.Max(0f, crowdPanicHoldAfterShot);
        heartbeatStartDistance = Mathf.Max(0.1f, heartbeatStartDistance);
        heartbeatMinDistance = Mathf.Clamp(heartbeatMinDistance, 0f, heartbeatStartDistance - 0.01f);
        heartbeatMaxVolume = Mathf.Clamp01(heartbeatMaxVolume);
        heartbeatFadeInTime = Mathf.Max(0.01f, heartbeatFadeInTime);
        heartbeatFadeOutTime = Mathf.Max(0.01f, heartbeatFadeOutTime);
        heartbeatFarPitch = Mathf.Clamp(heartbeatFarPitch, 0.1f, 3f);
        heartbeatNearPitch = Mathf.Clamp(heartbeatNearPitch, heartbeatFarPitch, 3f);
    }

    private void Update()
    {
        UpdateTinnitus();
        UpdateTinnitusCrossfade();
        UpdateCrowdPanicLayer();
        UpdateHeartbeatLayer();
        UpdatePoliceSiren();
    }

    private void OnDestroy()
    {
        AudioEmitter.OnAudioEmit -= PlaySoundAtPoint;
        Shooter.OnGunshotFired -= HandleShooterGunshot;
        Shooter.OnShooterPositionUpdate -= HandleShooterPositionUpdate;
    }

    public void SetScreenFxStress(float stress01)
    {
        _screenFxStress01 = Mathf.Clamp01(stress01);
    }

    public void NotifyGunshotHeardForTinnitus(Vector3 gunshotPosition)
    {
        if (!enableTinnitus || tinnitusClip == null)
            return;

        Transform listener = ResolveListenerTransform();
        if (listener != null && tinnitusHearDistance > 0f)
        {
            float sqrDist = (listener.position - gunshotPosition).sqrMagnitude;
            float maxSqr = tinnitusHearDistance * tinnitusHearDistance;
            if (sqrDist > maxSqr)
                return;
        }

        EnsureTinnitusSources();
        if (_tinnitusSrcA == null || _tinnitusSrcB == null)
            return;

        if (_tinnitusSrcA.clip != tinnitusClip)
            _tinnitusSrcA.clip = tinnitusClip;
        if (_tinnitusSrcB.clip != tinnitusClip)
            _tinnitusSrcB.clip = tinnitusClip;

        // Start only if both sources are not playing
        if (!_tinnitusSrcA.isPlaying && !_tinnitusSrcB.isPlaying)
        {
            _activeTinnitusIndex = 0;
            _tinnitusSrcA.time = 0f;
            _tinnitusSrcA.Play();
        }

        _lastTinnitusShotTime = Time.time;
    }

    private void EnsureTinnitusSources()
    {
        if (_tinnitusSrcA != null && _tinnitusSrcB != null)
            return;

        var goA = new GameObject("_AudioManager_TinnitusA");
        goA.transform.SetParent(transform, false);
        _tinnitusSrcA = goA.AddComponent<AudioSource>();
        _tinnitusSrcA.playOnAwake = false;
        _tinnitusSrcA.loop = false;
        _tinnitusSrcA.spatialBlend = 0f;
        _tinnitusSrcA.dopplerLevel = 0f;
        _tinnitusSrcA.priority = 0;
        _tinnitusSrcA.bypassEffects = true;
        _tinnitusSrcA.bypassListenerEffects = true;
        _tinnitusSrcA.bypassReverbZones = true;
        _tinnitusSrcA.volume = 0f;

        var goB = new GameObject("_AudioManager_TinnitusB");
        goB.transform.SetParent(transform, false);
        _tinnitusSrcB = goB.AddComponent<AudioSource>();
        _tinnitusSrcB.playOnAwake = false;
        _tinnitusSrcB.loop = false;
        _tinnitusSrcB.spatialBlend = 0f;
        _tinnitusSrcB.dopplerLevel = 0f;
        _tinnitusSrcB.priority = 0;
        _tinnitusSrcB.bypassEffects = true;
        _tinnitusSrcB.bypassListenerEffects = true;
        _tinnitusSrcB.bypassReverbZones = true;
        _tinnitusSrcB.volume = 0f;
    }

    private void EnsureThreatLayerSources()
    {
        if (_crowdPanicSrc == null)
        {
            var go = new GameObject("_AudioManager_CrowdPanic");
            go.transform.SetParent(transform, false);
            _crowdPanicSrc = go.AddComponent<AudioSource>();
            _crowdPanicSrc.playOnAwake = false;
            _crowdPanicSrc.loop = true;
            _crowdPanicSrc.spatialBlend = 0f;
            _crowdPanicSrc.dopplerLevel = 0f;
            _crowdPanicSrc.priority = 64;
            _crowdPanicSrc.volume = 0f;
        }

        if (_heartbeatSrc == null)
        {
            var go = new GameObject("_AudioManager_Heartbeat");
            go.transform.SetParent(transform, false);
            _heartbeatSrc = go.AddComponent<AudioSource>();
            _heartbeatSrc.playOnAwake = false;
            _heartbeatSrc.loop = true;
            _heartbeatSrc.spatialBlend = 0f;
            _heartbeatSrc.dopplerLevel = 0f;
            _heartbeatSrc.priority = 48;
            _heartbeatSrc.volume = 0f;
            _heartbeatSrc.pitch = heartbeatFarPitch;
        }

        if (_policeSirenSrc == null)
        {
            var go = new GameObject("_AudioManager_PoliceSiren");
            go.transform.SetParent(transform, false);
            _policeSirenSrc = go.AddComponent<AudioSource>();
            _policeSirenSrc.playOnAwake = false;
            _policeSirenSrc.loop = true;
            _policeSirenSrc.spatialBlend = 0f;
            _policeSirenSrc.dopplerLevel = 0f;
            _policeSirenSrc.priority = 32;
            _policeSirenSrc.volume = 0f;
        }
    }

    private void UpdateTinnitus()
    {
        if (_tinnitusSrcA == null || _tinnitusSrcB == null)
            return;

        if (tinnitusKeepAlive && tinnitusClip != null)
        {
            _tinnitusClipLength = Mathf.Max(0.001f, tinnitusClip.length);

            if (_tinnitusSrcA.clip != tinnitusClip)
                _tinnitusSrcA.clip = tinnitusClip;
            if (_tinnitusSrcB.clip != tinnitusClip)
                _tinnitusSrcB.clip = tinnitusClip;

            if (!_tinnitusSrcA.isPlaying && !_tinnitusSrcB.isPlaying)
            {
                _activeTinnitusIndex = 0;
                _tinnitusSrcA.time = 0f;
                _tinnitusSrcA.Play();
                _tinnitusCrossfading = false;
            }
        }

        if (!enableTinnitus || tinnitusClip == null)
        {
            _tinnitusTargetVolume = 0f;
            _tinnitusSmoothedStress = Mathf.MoveTowards(_tinnitusSmoothedStress, 0f, Time.deltaTime / tinnitusStressSmoothing);
        }
        else
        {
            bool heardRecently = Time.time - _lastTinnitusShotTime <= tinnitusSilenceBeforeFade;
            if (heardRecently)
            {
                _tinnitusSmoothedStress = Mathf.MoveTowards(_tinnitusSmoothedStress, Mathf.Clamp01(_screenFxStress01), Time.deltaTime / tinnitusStressSmoothing);
                float stressMix = Mathf.Clamp01(_tinnitusSmoothedStress);
                _tinnitusTargetVolume = Mathf.Lerp(tinnitusBaseVolume, tinnitusMaxVolume, stressMix);
                _tinnitusTargetVolume = Mathf.Max(_tinnitusTargetVolume, Mathf.Min(tinnitusMinAudibleFloor, tinnitusMaxVolume));

                if (_tinnitusSrcA.clip != tinnitusClip)
                {
                    _tinnitusSrcA.clip = tinnitusClip;
                }
                if (_tinnitusSrcB.clip != tinnitusClip)
                    _tinnitusSrcB.clip = tinnitusClip;

                _tinnitusClipLength = Mathf.Max(0.001f, tinnitusClip.length);

                if (!_tinnitusSrcA.isPlaying && !_tinnitusSrcB.isPlaying)
                {
                    _activeTinnitusIndex = 0;
                    _tinnitusSrcA.time = 0f;
                    _tinnitusSrcA.Play();
                    _tinnitusCrossfading = false;
                }
            }
            else
            {
                _tinnitusTargetVolume = 0f;
                _tinnitusSmoothedStress = Mathf.MoveTowards(_tinnitusSmoothedStress, 0f, Time.deltaTime / tinnitusStressSmoothing);
            }
        }

        float fadeTime = _tinnitusCurrentVolume < _tinnitusTargetVolume ? tinnitusFadeInTime : tinnitusFadeOutTime;
        _tinnitusCurrentVolume = MoveLayerVolume(
            _tinnitusCurrentVolume,
            _tinnitusTargetVolume,
            fadeTime,
            tinnitusMaxVolume);

        float tinnitusEffectiveVolume = Mathf.Clamp01(_tinnitusCurrentVolume * tinnitusOverlayGain);
        _tinnitusMixDuck01 = Mathf.Clamp01((tinnitusEffectiveVolume / Mathf.Max(0.0001f, tinnitusMaxVolume)) * tinnitusDuckOthers);

        if (!_tinnitusCrossfading)
        {
            _tinnitusSrcA.volume = _activeTinnitusIndex == 0 ? tinnitusEffectiveVolume : 0f;
            _tinnitusSrcB.volume = _activeTinnitusIndex == 1 ? tinnitusEffectiveVolume : 0f;
        }

        bool almostSilent = _tinnitusCurrentVolume <= 0.0001f && _tinnitusTargetVolume <= 0.0001f;
        if (almostSilent)
        {
            if (_tinnitusSilentSince < 0f)
                _tinnitusSilentSince = Time.time;
        }
        else
        {
            _tinnitusSilentSince = -999f;
        }

        if (!tinnitusKeepAlive && (_tinnitusSrcA.isPlaying || _tinnitusSrcB.isPlaying) && _tinnitusSilentSince > 0f && Time.time - _tinnitusSilentSince >= tinnitusStopDelay)
        {
            _tinnitusSrcA.Stop();
            _tinnitusSrcB.Stop();
            _tinnitusSilentSince = -999f;
        }
    }

    private void UpdateTinnitusCrossfade()
    {
        if (tinnitusClip == null)
            return;

        if (!_tinnitusSrcA.isPlaying && !_tinnitusSrcB.isPlaying)
        {
            if (!tinnitusKeepAlive)
                return;

            _activeTinnitusIndex = 0;
            _tinnitusSrcA.time = 0f;
            _tinnitusSrcA.Play();
            _tinnitusCrossfading = false;
        }

        float playTime = _activeTinnitusIndex == 0 ? _tinnitusSrcA.time : _tinnitusSrcB.time;
        float clipLength = Mathf.Max(0.001f, _tinnitusClipLength);
        float safeCrossfade = Mathf.Clamp(tinnitusCrossfadeTime, 0.02f, clipLength * 0.45f);
        float timeToEnd = clipLength - playTime;
        if (!_tinnitusCrossfading && timeToEnd <= safeCrossfade)
        {
            // Start the second source slightly before the first one ends
            AudioSource nextSrc = _activeTinnitusIndex == 0 ? _tinnitusSrcB : _tinnitusSrcA;
            nextSrc.time = 0f;
            nextSrc.Play();
            _tinnitusCrossfading = true;
        }
        if (_tinnitusCrossfading)
        {
            float crossfadeProgress = 1f - (timeToEnd / safeCrossfade);
            crossfadeProgress = Mathf.Clamp01(crossfadeProgress);
            AudioSource activeSrc = _activeTinnitusIndex == 0 ? _tinnitusSrcA : _tinnitusSrcB;
            AudioSource nextSrc = _activeTinnitusIndex == 0 ? _tinnitusSrcB : _tinnitusSrcA;
            float tinnitusEffectiveVolume = Mathf.Clamp01(_tinnitusCurrentVolume * tinnitusOverlayGain);
            activeSrc.volume = tinnitusEffectiveVolume * (1f - crossfadeProgress);
            nextSrc.volume = tinnitusEffectiveVolume * crossfadeProgress;
            if (crossfadeProgress >= 1f)
            {
                // Switch the active source
                activeSrc.Stop();
                _activeTinnitusIndex = 1 - _activeTinnitusIndex;
                _tinnitusCrossfading = false;
            }
        }
    }

    private void HandleShooterGunshot(Vector3 shooterPosition)
    {
        _lastShooterPos = shooterPosition;
        _hasShooterPosition = true;
        if (!_crowdPanicTriggeredByFirstShot)
        {
            _crowdPanicTriggeredByFirstShot = true;
            _crowdPanicActiveUntil = Time.time + crowdPanicHoldAfterShot;
        }
    }

    private void HandleShooterPositionUpdate(Vector3 shooterPosition)
    {
        _lastShooterPos = shooterPosition;
        _hasShooterPosition = true;
    }

    private void UpdateCrowdPanicLayer()
    {
        if (_crowdPanicSrc == null)
            return;

        bool active = crowdPanicClip != null && Time.time <= _crowdPanicActiveUntil;
        _crowdPanicTargetVolume = active ? crowdPanicMaxVolume : 0f;

        if (active && _crowdPanicSrc.clip != crowdPanicClip)
            _crowdPanicSrc.clip = crowdPanicClip;

        if (active && !_crowdPanicSrc.isPlaying)
            _crowdPanicSrc.Play();

        float fade = _crowdPanicCurrentVolume < _crowdPanicTargetVolume ? crowdPanicFadeInTime : crowdPanicFadeOutTime;
        _crowdPanicCurrentVolume = MoveLayerVolume(
            _crowdPanicCurrentVolume,
            _crowdPanicTargetVolume,
            fade,
            crowdPanicMaxVolume);

        _crowdPanicSrc.volume = _crowdPanicCurrentVolume * (1f - _tinnitusMixDuck01);
        if (_crowdPanicSrc.isPlaying && _crowdPanicCurrentVolume <= 0.0001f && _crowdPanicTargetVolume <= 0.0001f)
            _crowdPanicSrc.Stop();
    }

    private void UpdateHeartbeatLayer()
    {
        if (_heartbeatSrc == null)
            return;

        Transform listener = ResolveListenerTransform();
        bool canRun = heartbeatClip != null && _hasShooterPosition && listener != null;

        float pitchTarget = heartbeatFarPitch;
        if (canRun)
        {
            float distance = Vector3.Distance(listener.position, _lastShooterPos);
            bool insideRange = distance <= heartbeatStartDistance;
            if (insideRange)
            {
                float proximity = 1f - Mathf.InverseLerp(heartbeatMinDistance, heartbeatStartDistance, distance);
                _heartbeatTargetVolume = heartbeatMaxVolume * proximity;
                pitchTarget = Mathf.Lerp(heartbeatFarPitch, heartbeatNearPitch, proximity);
            }
            else
            {
                _heartbeatTargetVolume = 0f;
            }
        }
        else
        {
            _heartbeatTargetVolume = 0f;
        }

        if (canRun && _heartbeatSrc.clip != heartbeatClip)
            _heartbeatSrc.clip = heartbeatClip;

        if (_heartbeatTargetVolume > 0.0001f && !_heartbeatSrc.isPlaying)
            _heartbeatSrc.Play();

        float fade = _heartbeatCurrentVolume < _heartbeatTargetVolume ? heartbeatFadeInTime : heartbeatFadeOutTime;
        _heartbeatCurrentVolume = MoveLayerVolume(
            _heartbeatCurrentVolume,
            _heartbeatTargetVolume,
            fade,
            heartbeatMaxVolume);

        _heartbeatSrc.volume = _heartbeatCurrentVolume * (1f - _tinnitusMixDuck01);
        _heartbeatSrc.pitch = Mathf.MoveTowards(_heartbeatSrc.pitch, pitchTarget, Time.deltaTime * 3f);

        if (_heartbeatSrc.isPlaying && _heartbeatCurrentVolume <= 0.0001f && _heartbeatTargetVolume <= 0.0001f)
            _heartbeatSrc.Stop();
    }

    private void CacheClip(SoundType type, string resourcePath)
    {
        var clip = Resources.Load<AudioClip>(resourcePath);
        if (clip != null) _cachedClips[type] = clip;
    }

    private float MoveLayerVolume(float current, float target, float fadeTime, float referenceMaxVolume)
    {
        float safeFade = Mathf.Max(0.01f, fadeTime);
        float safeRef = Mathf.Max(0.0001f, referenceMaxVolume);
        float maxDelta = (safeRef / safeFade) * Time.deltaTime;
        return Mathf.MoveTowards(current, target, maxDelta);
    }

    public void PlaySoundAtPoint(Vector3 position, SoundType soundType)
    {
        AudioClip clip = null;
        float volume = 1f;

        switch (soundType)
        {
            case SoundType.DoorOpen:
            case SoundType.DoorClose:
            case SoundType.DoorLock:
            case SoundType.DoorUnlock:
            case SoundType.DoorClosed:
                _cachedClips.TryGetValue(soundType, out clip);
                volume = doorVolume;
                break;

            case SoundType.Gunshot:
                _cachedClips.TryGetValue(soundType, out clip);
                volume = gunshotVolume;
                break;

            case SoundType.ShooterHurt:
                _cachedClips.TryGetValue(soundType, out clip);
                volume = shooterHurtVolume;
                break;

            case SoundType.ShooterMetalHit:
                _cachedClips.TryGetValue(soundType, out clip);
                volume = shooterMetalHitVolume;
                break;

            case SoundType.ShooterStab:
                _cachedClips.TryGetValue(soundType, out clip);
                volume = shooterStabVolume;
                break;

            case SoundType.Footstep:
            case SoundType.FootstepRun:
            case SoundType.FootstepCrouch:
                clip = GetFootstepClip();
                volume = footstepsVolume;
                break;

            case SoundType.FootstepShooter:
                clip = GetFootstepClip();
                volume = shooterFootstepsVolume;
                break;

            case SoundType.Jump:
                if (jumpClip != null)
                {
                    clip = jumpClip;
                    volume = jumpVolume;
                }
                else
                {
                    clip = GetFootstepClip();
                    volume = footstepsVolume;
                }
                break;
        }

        if (clip == null) return;

        bool isSelfSound = soundType == SoundType.Footstep ||
                           soundType == SoundType.FootstepRun ||
                           soundType == SoundType.FootstepCrouch ||
                           soundType == SoundType.Jump;

        Vector3 emitPos = position;
        if (isSelfSound && selfSoundsUseListenerPosition)
        {
            Transform listener = ResolveListenerTransform();
            if (listener != null)
                emitPos = listener.position + listener.forward * selfSoundForwardOffset;
        }

        PlayFilteredClipAtPoint(clip, emitPos, Mathf.Clamp01(volume * globalVolume), soundType);
    }

    private void PlayFilteredClipAtPoint(AudioClip clip, Vector3 position, float volume, SoundType soundType)
    {
        if (clip == null) return;

        Transform listener = ResolveListenerTransform();

        float lowPassCutoff = lowPassCutoffClear;
        if (listener != null && enableLowPassObstacles)
        {
            int obstacles = CountObstacles(position, listener.position);
            lowPassCutoff = ComputeLowPassCutoff(obstacles);
        }

        float highPassCutoff = highPassCutoffNear;
        if (listener != null && enableHighPassDistance)
        {
            float distance = Vector3.Distance(position, listener.position);
            highPassCutoff = ComputeHighPassCutoff(distance);
        }

        var go = new GameObject("_AudioOneShotFiltered");
        go.transform.position = position;

        var src = go.AddComponent<AudioSource>();
        src.playOnAwake = false;
        src.loop = false;
        src.spatialBlend = 1f;
        src.dopplerLevel = 0f;
        if (soundType == SoundType.Gunshot ||
            soundType == SoundType.ShooterHurt ||
            soundType == SoundType.ShooterMetalHit ||
            soundType == SoundType.ShooterStab)
        {
            src.rolloffMode = gunshotUseLinearRolloff ? AudioRolloffMode.Linear : AudioRolloffMode.Logarithmic;
            src.minDistance = gunshotMinDistance;
            src.maxDistance = gunshotMaxDistance;
        }
        src.clip = clip;
        src.volume = volume * (1f - _tinnitusMixDuck01);

        var lowPass = go.AddComponent<AudioLowPassFilter>();
        lowPass.cutoffFrequency = lowPassCutoff;

        var highPass = go.AddComponent<AudioHighPassFilter>();
        highPass.cutoffFrequency = highPassCutoff;

        src.Play();
        Destroy(go, Mathf.Max(0.05f, clip.length + 0.05f));
    }

    private float ComputeLowPassCutoff(int obstacleCount)
    {
        int steps = Mathf.Clamp(obstacleCount, 0, obstacleEffectSteps);
        if (steps <= 0)
            return lowPassCutoffClear;

        float effect = firstObstacleEffect + (steps - 1) * effectIncreasePerStep;
        effect = Mathf.Clamp01(effect);

        return Mathf.Lerp(lowPassCutoffClear, lowPassCutoffMin, effect);
    }

    private float ComputeHighPassCutoff(float distance)
    {
        float t = Mathf.InverseLerp(highPassNearDistance, highPassFarDistance, distance);
        t = Mathf.Pow(t, highPassDistanceCurve);
        return Mathf.Lerp(highPassCutoffNear, highPassCutoffFar, t);
    }

    private int CountObstacles(Vector3 from, Vector3 to)
    {
        Vector3 delta = to - from;
        float distance = delta.magnitude;
        if (distance <= 0.001f)
            return 0;

        Vector3 dir = delta / distance;
        int hitCount = Physics.RaycastNonAlloc(from, dir, _occlusionHits, distance, occlusionLayerMask, QueryTriggerInteraction.Ignore);
        if (hitCount <= 0)
            return 0;

        int obstacles = 0;
        for (int i = 0; i < hitCount; i++)
        {
            RaycastHit hit = _occlusionHits[i];
            if (hit.collider == null) continue;
            if (hit.distance <= endpointIgnoreDistance) continue;
            if ((distance - hit.distance) <= endpointIgnoreDistance) continue;

            obstacles++;
            if (obstacles >= obstacleEffectSteps)
                return obstacleEffectSteps;
        }

        return obstacles;
    }

    private AudioClip GetFootstepClip()
    {
        if (footstepClips == null || footstepClips.Length == 0) return null;

        int n = footstepClips.Length;
        int i;
        if (n == 1)
        {
            i = 0;
        }
        else if (_lastFootstepIndex < 0 || _lastFootstepIndex >= n)
        {
            i = Random.Range(0, n);
        }
        else
        {
            int r = Random.Range(0, n - 1);
            i = r >= _lastFootstepIndex ? r + 1 : r;
        }

        _lastFootstepIndex = i;
        return footstepClips[i];
    }

    private Transform ResolveListenerTransform()
    {
        if (_cachedListenerTransform != null) return _cachedListenerTransform;
#if UNITY_2023_1_OR_NEWER
        var listener = FindFirstObjectByType<AudioListener>();
#else
        var listener = FindObjectOfType<AudioListener>();
#endif
        if (listener != null)
            _cachedListenerTransform = listener.transform;
        return _cachedListenerTransform;
    }

    public void UpdateAmbient(Vector3 origin, float deltaTime)
    {
        if (!_ambientEnabled)
            return;

        if (ambientInsideClip == null && ambientOutsideClip == null)
            return;

        if (_ambientSrcA != null) _ambientSrcA.transform.position = origin;
        if (_ambientSrcB != null) _ambientSrcB.transform.position = origin;

        _ambientCheckTimer -= deltaTime;
        if (_ambientCheckTimer > 0f)
            return;
        _ambientCheckTimer = ambientCheckInterval;

        bool hitRoof = Physics.Raycast(origin, Vector3.up, ambientRoofCheckDistance, ambientRoofLayerMask);
        bool targetIndoor = hitRoof;
        AudioClip targetClip = targetIndoor ? ambientInsideClip : ambientOutsideClip;

        if ((_ambientSrcA != null && !_ambientSrcA.isPlaying) && (_ambientSrcB != null && !_ambientSrcB.isPlaying))
        {
            if (targetClip != null)
            {
                _ambientSrcA.clip = targetClip;
                _ambientSrcA.volume = 1f;
                _ambientSrcA.Play();
                _activeAmbientIndex = 0;
                _isCurrentlyIndoors = targetIndoor;
                return;
            }
        }

        if (targetIndoor == _isCurrentlyIndoors)
            return;

        _isCurrentlyIndoors = targetIndoor;

        targetClip = _isCurrentlyIndoors ? ambientInsideClip : ambientOutsideClip;
        if (targetClip == null)
        {
            if (_ambientFadeCoroutine != null)
            {
                StopCoroutine(_ambientFadeCoroutine);
                _ambientFadeCoroutine = null;
            }
            if (_ambientSrcA.isPlaying) _ambientSrcA.Stop();
            if (_ambientSrcB.isPlaying) _ambientSrcB.Stop();
            return;
        }

        var targetSource = _activeAmbientIndex == 0 ? _ambientSrcB : _ambientSrcA;
        var fromSource = _activeAmbientIndex == 0 ? _ambientSrcA : _ambientSrcB;

        if (targetSource.clip == targetClip && targetSource.isPlaying)
        {
            _activeAmbientIndex = 1 - _activeAmbientIndex;
            return;
        }

        if (_ambientFadeCoroutine != null)
            StopCoroutine(_ambientFadeCoroutine);
        _ambientFadeCoroutine = StartCoroutine(CrossfadeAmbient(fromSource, targetSource, targetClip, ambientCrossfadeTime));
    }

    public void SetAmbientEnabled(bool enabled)
    {
        if (_ambientEnabled == enabled)
            return;

        _ambientEnabled = enabled;

        if (!_ambientEnabled)
        {
            if (_ambientFadeCoroutine != null)
            {
                StopCoroutine(_ambientFadeCoroutine);
                _ambientFadeCoroutine = null;
            }

            if (_ambientSrcA != null && _ambientSrcA.isPlaying) _ambientSrcA.Stop();
            if (_ambientSrcB != null && _ambientSrcB.isPlaying) _ambientSrcB.Stop();
        }
    }

    private System.Collections.IEnumerator CrossfadeAmbient(AudioSource from, AudioSource to, AudioClip newClip, float time)
    {
        to.clip = newClip;
        to.volume = 0f;
        to.Play();

        float elapsed = 0f;
        float fromStart = from.isPlaying ? from.volume : 0f;
        float toStart = 0f;
        float toTarget = 1f;

        while (elapsed < time)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / Mathf.Max(0.0001f, time));
            if (from.isPlaying)
                from.volume = Mathf.Lerp(fromStart, 0f, t);
            to.volume = Mathf.Lerp(toStart, toTarget, t);
            yield return null;
        }

        if (from.isPlaying) from.Stop();
        to.volume = 1f;
        _activeAmbientIndex = (to == _ambientSrcA) ? 0 : 1;
        _ambientFadeCoroutine = null;
    }

    public void StartPoliceSiren()
    {
        if (policeSirenClip == null || _policeSirenSrc == null)
            return;

        if (_policeSirenActive)
            return;

        _policeSirenActive = true;
        _policeSirenElapsed = 0f;
        _policeSirenSrc.clip = policeSirenClip;
        _policeSirenSrc.volume = 0f;
        _policeSirenSrc.Play();
    }

    public void StopPoliceSiren()
    {
        _policeSirenActive = false;
        _policeSirenElapsed = 0f;
        if (_policeSirenSrc != null && _policeSirenSrc.isPlaying)
        {
            _policeSirenSrc.Stop();
            _policeSirenSrc.volume = 0f;
        }
    }

    private void UpdatePoliceSiren()
    {
        if (_policeSirenSrc == null || !_policeSirenActive)
            return;

        _policeSirenElapsed += Time.deltaTime;
        float safeDuration = Mathf.Max(0.01f, policeSirenDuration);
        float t = Mathf.Clamp01(_policeSirenElapsed / safeDuration);
        float curveValue = policeSirenVolumeCurve.Evaluate(t);
        _policeSirenSrc.volume = Mathf.Clamp01(curveValue * policeSirenMaxVolume);
    }

    public void PlayVoiceSound(AudioClip[] audioClips, AudioSource audioSource)
    {
        audioSource.volume = voiceVolume * (1f - _tinnitusMixDuck01);
        audioSource.pitch = Random.Range(0.85f, 0.95f);
        audioSource.PlayOneShot(audioClips[0]);
    }

    public void PlayDistortedSound(AudioClip[] audioClips, AudioSource audioSource)
    {
        audioSource.volume = voiceVolume * (1f - _tinnitusMixDuck01);
        audioSource.pitch = Random.Range(0.85f, 0.95f);
        audioSource.PlayOneShot(audioClips[1]);
    }
}
