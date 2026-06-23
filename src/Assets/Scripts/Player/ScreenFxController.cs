using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

public class ScreenFxController : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private Transform listenerTransform;
    [SerializeField] private Volume targetVolume;
    [SerializeField] private bool autoFindVolume = true;

    [Header("Gunshot Stimulus")]
    [SerializeField] private float reactionRadius = 60f;
    [SerializeField] private float distanceFalloffPower = 1.25f;
    [SerializeField] private float minTriggerInterval = 0.03f;
    [SerializeField] private float stackGain = 1f;

    [Header("Chromatic Aberration")]
    [SerializeField] private float chromaticMaxBoost = 0.35f;

    [Header("Vignette")]
    [SerializeField] private float vignetteIntensityMaxBoost = 0.28f;
    [SerializeField] private float vignetteSmoothnessMaxBoost = 0.2f;

    [Header("Death FX")]
    [SerializeField] private float deathChromaticIntensity = 1f;
    [SerializeField] private float deathVignetteIntensity = 1f;
    [SerializeField] private float deathVignetteSmoothness = 1f;
    [SerializeField] private Color deathVignetteColor = Color.red;
    [SerializeField] private float deathFadeInTime = 0.35f;

    [Header("Envelope")]
    [SerializeField] private float attackTime = 0.05f;
    [SerializeField] private float decayTime = 0.45f;

    [Header("Dynamics")]
    [SerializeField] private bool pulseEnabled = true;
    [SerializeField] private float pulseSpeed = 7f;
    [Range(0f, 1f)]
    [SerializeField] private float pulseDepth = 0.35f;

    [Header("Debug")]
    [SerializeField] private bool debugLog = false;

    private ChromaticAberration _chromatic;
    private Vignette _vignette;

    private float _baseChromatic;
    private float _baseVignetteIntensity;
    private float _baseVignetteSmoothness;
    private Color _baseVignetteColor;

    private float _targetAmplitude;
    private float _currentAmplitude;
    private float _lastTriggerTime = -999f;
    private bool _deathFxLocked;
    private float _deathBlend;
    private float _deathStartChromatic;
    private float _deathStartVignetteIntensity;
    private float _deathStartVignetteSmoothness;
    private Color _deathStartVignetteColor;

    private void Awake()
    {
        ResolveListener();
        ResolvePostFxComponents();
    }

    private void Start()
    {
        ResolveListener();
    }

    private void OnEnable()
    {
        ResolveListener();
        Shooter.OnGunshotFired += HandleGunshot;
        Shooter.OnPlayerKilled += HandlePlayerKilled;
    }

    private void OnDisable()
    {
        Shooter.OnGunshotFired -= HandleGunshot;
        Shooter.OnPlayerKilled -= HandlePlayerKilled;
        ResetToBaseValues();
        if (AudioManager.Instance != null)
            AudioManager.Instance.SetScreenFxStress(0f);
    }

    private void Update()
    {
        float finalAmplitude = 0f;

        if (_chromatic != null && _vignette != null)
        {
            if (_deathFxLocked)
            {
                _deathBlend = Mathf.MoveTowards(_deathBlend, 1f, Time.deltaTime / Mathf.Max(0.001f, deathFadeInTime));

                float deathAmplitude = _deathBlend;
                if (pulseEnabled && deathAmplitude > 0.001f)
                {
                    deathAmplitude *= GetPulseModulation();
                }

                ApplyDeathFx(deathAmplitude);
                finalAmplitude = deathAmplitude;
            }
            else
            {
                _targetAmplitude = Mathf.MoveTowards(_targetAmplitude, 0f, Time.deltaTime / Mathf.Max(0.001f, decayTime));

                float blendTime = _currentAmplitude < _targetAmplitude ? attackTime : decayTime;
                _currentAmplitude = Mathf.MoveTowards(_currentAmplitude, _targetAmplitude, Time.deltaTime / Mathf.Max(0.001f, blendTime));

                finalAmplitude = _currentAmplitude;
                if (pulseEnabled && finalAmplitude > 0.001f)
                {
                    finalAmplitude *= GetPulseModulation();
                }

                ApplyAmplitude(finalAmplitude);
            }
        }

        if (AudioManager.Instance != null)
            AudioManager.Instance.SetScreenFxStress(finalAmplitude);
    }

    private void HandleGunshot(Vector3 gunshotPosition)
    {
        if (_deathFxLocked)
            return;

        if (Time.time - _lastTriggerTime < minTriggerInterval)
            return;

        if (listenerTransform == null)
            return;

        float distance = Vector3.Distance(listenerTransform.position, gunshotPosition);
        if (distance > reactionRadius)
            return;

        float t = 1f - Mathf.Clamp01(distance / Mathf.Max(0.001f, reactionRadius));
        float amplitude = Mathf.Pow(t, distanceFalloffPower);

        // Additive stacking so bursts of shots build stronger screen stress.
        _targetAmplitude = Mathf.Clamp01(_targetAmplitude + amplitude * Mathf.Max(0f, stackGain));
        _lastTriggerTime = Time.time;
        if (AudioManager.Instance != null)
            AudioManager.Instance.NotifyGunshotHeardForTinnitus(gunshotPosition);

        if (debugLog)
            DLog.Log($"[ScreenFxController] gunshotDist={distance:F1}, amp={amplitude:F2}");
    }

    private void HandlePlayerKilled()
    {
        _deathFxLocked = true;
        _deathBlend = 0f;
        CacheCurrentFxAsDeathStart();
    }

    private void ResolveListener()
    {
        if (listenerTransform != null)
            return;
        ServiceLocator locator = GetComponentInParent<ServiceLocator>();
        Camera cam = locator != null ? locator.GetCamera() : null;
        if (cam == null) cam = Camera.main;

        if (cam != null)
        {
            listenerTransform = cam.transform;
            return;
        }

        var listener = FindFirstObjectByType<AudioListener>();
        if (listener != null)
            listenerTransform = listener.transform;
    }

    private void ResolvePostFxComponents()
    {
        if (targetVolume == null && autoFindVolume)
            targetVolume = FindBestVolume();

        if (targetVolume == null)
            return;

        if (targetVolume.profile == null)
        {
            if (targetVolume.sharedProfile != null)
                targetVolume.profile = Instantiate(targetVolume.sharedProfile);
            else
                return;
        }

        targetVolume.profile.TryGet(out _chromatic);
        targetVolume.profile.TryGet(out _vignette);

        if (_chromatic == null || _vignette == null)
        {
            if (debugLog)
                DLog.LogWarning("[ScreenFxController] Missing ChromaticAberration or Vignette in active Volume profile.");
            return;
        }

        _baseChromatic = _chromatic.intensity.value;
        _baseVignetteIntensity = _vignette.intensity.value;
        _baseVignetteSmoothness = _vignette.smoothness.value;
        _baseVignetteColor = _vignette.color.value;

        _chromatic.intensity.overrideState = true;
        _vignette.intensity.overrideState = true;
        _vignette.smoothness.overrideState = true;
        _vignette.color.overrideState = true;
    }

    private Volume FindBestVolume()
    {
        var volumes = FindObjectsByType<Volume>(FindObjectsSortMode.None);
        if (volumes == null || volumes.Length == 0)
            return null;

        Volume bestGlobal = null;
        for (int i = 0; i < volumes.Length; i++)
        {
            var v = volumes[i];
            if (v == null || !v.enabled)
                continue;

            if (v.isGlobal)
            {
                if (bestGlobal == null || v.priority > bestGlobal.priority)
                    bestGlobal = v;
            }
        }

        return bestGlobal != null ? bestGlobal : volumes[0];
    }

    private void ApplyAmplitude(float amplitude)
    {
        float chroma = _baseChromatic + amplitude * chromaticMaxBoost;
        float vignetteIntensity = _baseVignetteIntensity + amplitude * vignetteIntensityMaxBoost;
        float vignetteSmoothness = _baseVignetteSmoothness + amplitude * vignetteSmoothnessMaxBoost;

        _chromatic.intensity.value = chroma;
        _vignette.intensity.value = vignetteIntensity;
        _vignette.smoothness.value = vignetteSmoothness;
        _vignette.color.value = _baseVignetteColor;
    }

    private float GetPulseModulation()
    {
        float wave01 = 0.5f + 0.5f * Mathf.Sin(Time.time * pulseSpeed);
        return Mathf.Lerp(1f - pulseDepth, 1f, wave01);
    }

    private void CacheCurrentFxAsDeathStart()
    {
        if (_chromatic == null || _vignette == null)
        {
            _deathStartChromatic = _baseChromatic;
            _deathStartVignetteIntensity = _baseVignetteIntensity;
            _deathStartVignetteSmoothness = _baseVignetteSmoothness;
            _deathStartVignetteColor = _baseVignetteColor;
            return;
        }

        _deathStartChromatic = _chromatic.intensity.value;
        _deathStartVignetteIntensity = _vignette.intensity.value;
        _deathStartVignetteSmoothness = _vignette.smoothness.value;
        _deathStartVignetteColor = _vignette.color.value;
    }

    private void ApplyDeathFx(float blend)
    {
        if (_chromatic == null || _vignette == null)
        {
            return;
        }

        float clampedBlend = Mathf.Max(0f, blend);
        _chromatic.intensity.value = Mathf.Lerp(_deathStartChromatic, deathChromaticIntensity, clampedBlend);
        _vignette.intensity.value = Mathf.Lerp(_deathStartVignetteIntensity, deathVignetteIntensity, clampedBlend);
        _vignette.smoothness.value = Mathf.Lerp(_deathStartVignetteSmoothness, deathVignetteSmoothness, clampedBlend);
        _vignette.color.value = Color.Lerp(_deathStartVignetteColor, deathVignetteColor, clampedBlend);
    }

    private void ResetToBaseValues()
    {
        if (_chromatic != null)
            _chromatic.intensity.value = _baseChromatic;

        if (_vignette != null)
        {
            _vignette.intensity.value = _baseVignetteIntensity;
            _vignette.smoothness.value = _baseVignetteSmoothness;
            _vignette.color.value = _baseVignetteColor;
        }

        _targetAmplitude = 0f;
        _currentAmplitude = 0f;
        _deathFxLocked = false;
        _deathBlend = 0f;
        _deathStartChromatic = _baseChromatic;
        _deathStartVignetteIntensity = _baseVignetteIntensity;
        _deathStartVignetteSmoothness = _baseVignetteSmoothness;
        _deathStartVignetteColor = _baseVignetteColor;
    }
}
