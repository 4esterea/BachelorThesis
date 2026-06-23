using System;
using System.Collections.Generic;
using UnityEngine;

public enum ScoreProtocol
{
    None,
    Hide,
    Run,
    Fight
}

// Builds an after-action debrief for the active Run / Hide / Fight branch.
public class ScoreManager : MonoBehaviour
{
    public static ScoreManager Instance { get; private set; }

    public static event Action<ScoreData> OnScoreFinalized;

    private static readonly string[] HideTaskIds =
    {
        "take_key",
        "lock_door",
        "barricade_door",
        "find_weapon",
        "mute_phone",
        "stay_quiet_and_survive",
    };

    private static readonly string[] HidePreparationTaskIds =
    {
        "take_key",
        "lock_door",
        "barricade_door",
        "find_weapon",
        "mute_phone",
    };

    [Header("Hide Debrief")]
    [SerializeField] private float hideFastPreparationTime = 25f;
    [SerializeField] private float hideAcceptablePreparationTime = 45f;
    [SerializeField] private int hideDetectionsBeforeDowngrade = 0;
    [SerializeField] private int hideWindowsBeforeDowngrade = 0;

    [Header("Run Debrief")]
    [SerializeField] private float runFastEscapeTime = 20f;
    [SerializeField] private float runAcceptableEscapeTime = 35f;
    [SerializeField] private int runDetectionsBeforeDowngrade = 0;
    [SerializeField] private int runWindowsBeforeDowngrade = 0;

    [Header("Fight Debrief")]
    [SerializeField] private float fightFastNeutralizeTime = 0.4f;
    [SerializeField] private float fightAcceptableNeutralizeTime = 0.7f;
    [SerializeField] private int fightDetectionsBeforeDowngrade = 0;
    [SerializeField] private int fightWindowsBeforeDowngrade = 0;

    private float _elapsedTime;
    private int _timesDetected;
    private bool _survived = true;
    private bool _timerRunning;
    private int _windowPenalties;

    private float _firstGunshotTime = -1f;
    private float _firstVisualContactTime = -1f;
    private float _lastVisualContactTime = -1f;
    private float _escapeTime = -1f;
    private float _neutralizeTime = -1f;
    private float _survivalWinTime = -1f;

    private int _tasksCompleted;
    private int _totalTasks;
    private readonly Dictionary<string, float> _taskCompletionTimes = new Dictionary<string, float>();

    public float ElapsedTime => _elapsedTime;
    public int TimesDetected => _timesDetected;
    public bool Survived => _survived;
    public int WindowPenalties => _windowPenalties;

    private void Awake()
    {
        if (Instance == null) Instance = this;
        else { Destroy(gameObject); return; }
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
        OnScoreFinalized = null;
    }

    public static void ResetStaticEvents()
    {
        OnScoreFinalized = null;
    }

    private void OnEnable()
    {
        Shooter.OnPlayerSighted += HandlePlayerSighted;
        Shooter.OnGunshotFired += HandleGunshotFired;
        GameManager.OnPhaseChanged += HandlePhaseChanged;
    }

    private void OnDisable()
    {
        Shooter.OnPlayerSighted -= HandlePlayerSighted;
        Shooter.OnGunshotFired -= HandleGunshotFired;
        GameManager.OnPhaseChanged -= HandlePhaseChanged;
    }

    private void Update()
    {
        if (_timerRunning)
            _elapsedTime += Time.deltaTime;
    }

    private void HandlePlayerSighted(Vector3 _)
    {
        _timesDetected++;
        float now = Time.time;
        if (_firstVisualContactTime < 0f)
            _firstVisualContactTime = now;
        _lastVisualContactTime = now;
    }

    private void HandleGunshotFired(Vector3 _)
    {
        if (_firstGunshotTime < 0f)
            _firstGunshotTime = Time.time;
    }

    private void HandlePhaseChanged(GamePhase phase)
    {
        switch (phase)
        {
            case GamePhase.Active:
                _timerRunning = true;
                break;

            case GamePhase.GameOver:
                _timerRunning = false;
                break;
        }
    }

    public void RegisterTaskCompleted(string taskId)
    {
        if (string.IsNullOrEmpty(taskId) || _taskCompletionTimes.ContainsKey(taskId))
            return;

        _taskCompletionTimes[taskId] = Time.time;
    }

    public void MarkPlayerDead()
    {
        _survived = false;
    }

    public void RegisterWindowPenalty()
    {
        _windowPenalties++;
    }

    public void RegisterEscapeVictory()
    {
        if (_escapeTime < 0f)
            _escapeTime = Time.time;
    }

    public void RegisterNeutralizeVictory()
    {
        if (_neutralizeTime < 0f)
            _neutralizeTime = Time.time;
    }

    public void RegisterSurvivalVictory()
    {
        if (_survivalWinTime < 0f)
            _survivalWinTime = Time.time;
    }

    public ScoreData CalculateFinalScore()
    {
        _timerRunning = false;

        _tasksCompleted = 0;
        _totalTasks = 0;
        if (TaskManager.Instance != null)
        {
            var tasks = TaskManager.Instance.Tasks;
            _totalTasks = tasks.Count;
            for (int i = 0; i < tasks.Count; i++)
            {
                if (tasks[i].completed)
                    _tasksCompleted++;
            }
        }

        ScoreProtocol activeProtocol = ResolveActiveProtocol();
        bool hidePrepared = IsHidePrepared();
        float hidePreparationDuration = CalculateHidePreparationDuration();
        float runEscapeDuration = CalculateRunEscapeDuration();
        float fightNeutralizeDuration = CalculateFightNeutralizeDuration();
        bool roomLocked = IsTaskCompleted("lock_door");
        bool roomBarricaded = IsTaskCompleted("barricade_door");
        bool roomSecured = roomLocked && roomBarricaded;
        bool foundSelfDefense = IsTaskCompleted("find_weapon");
        bool phoneMuted = IsTaskCompleted("mute_phone");

        string verdict = BuildVerdict(activeProtocol, hidePrepared, hidePreparationDuration, runEscapeDuration, fightNeutralizeDuration);
        string primaryDetail = BuildPrimaryDetail(activeProtocol, hidePrepared, hidePreparationDuration, runEscapeDuration, fightNeutralizeDuration);
        string secondaryDetail = BuildSecondaryDetail(activeProtocol, roomSecured, foundSelfDefense, phoneMuted);

        var data = new ScoreData
        {
            elapsedTime = _elapsedTime,
            tasksCompleted = _tasksCompleted,
            totalTasks = _totalTasks,
            timesDetected = _timesDetected,
            survived = _survived,
            windowPenalties = _windowPenalties,
            activeProtocol = activeProtocol,
            verdict = verdict,
            primaryDetail = primaryDetail,
            secondaryDetail = secondaryDetail,
            hidePrepared = hidePrepared,
            hidePreparationDuration = hidePreparationDuration,
            runEscapeDuration = runEscapeDuration,
            fightNeutralizeDuration = fightNeutralizeDuration,
            roomSecured = roomSecured,
            foundSelfDefense = foundSelfDefense,
            phoneMuted = phoneMuted
        };

        OnScoreFinalized?.Invoke(data);
        return data;
    }

    private ScoreProtocol ResolveActiveProtocol()
    {
        if (!_survived)
            return ScoreProtocol.None;

        if (_escapeTime >= 0f)
            return ScoreProtocol.Run;

        if (_neutralizeTime >= 0f)
            return ScoreProtocol.Fight;

        if (_survivalWinTime >= 0f)
            return ScoreProtocol.Hide;

        return ScoreProtocol.None;
    }

    private bool IsHidePrepared()
    {
        for (int i = 0; i < HidePreparationTaskIds.Length; i++)
        {
            if (!IsTaskCompleted(HidePreparationTaskIds[i]))
                return false;
        }

        return true;
    }

    private float CalculateHidePreparationDuration()
    {
        if (!IsHidePrepared())
            return -1f;

        float lastCompletionTime = -1f;

        for (int i = 0; i < HidePreparationTaskIds.Length; i++)
        {
            if (!_taskCompletionTimes.TryGetValue(HidePreparationTaskIds[i], out float completionTime))
                return -1f;

            if (completionTime > lastCompletionTime)
                lastCompletionTime = completionTime;
        }

        if (lastCompletionTime < 0f)
            return -1f;

        float startTime = _firstGunshotTime >= 0f ? _firstGunshotTime : lastCompletionTime;
        return Mathf.Max(0f, lastCompletionTime - startTime);
    }

    private float CalculateRunEscapeDuration()
    {
        if (_escapeTime < 0f)
            return -1f;

        float startTime = _firstGunshotTime >= 0f ? _firstGunshotTime : _escapeTime;
        return Mathf.Max(0f, _escapeTime - startTime);
    }

    private float CalculateFightNeutralizeDuration()
    {
        if (_neutralizeTime < 0f)
            return -1f;

        // Window between the shooter's last sighting of the player and the neutralization -
        // i.e. how quickly the player put the shooter down once he entered the room.
        float startTime = _lastVisualContactTime >= 0f ? _lastVisualContactTime : _neutralizeTime;
        return Mathf.Max(0f, _neutralizeTime - startTime);
    }

    // Detections that precede the final engagement sighting do not count as a penalty
    // (the last detection is the shooter entering the room to be neutralized).
    private int GetFightPenalizedDetections()
    {
        return Mathf.Max(0, _timesDetected - 1);
    }

    private bool IsTaskCompleted(string taskId)
    {
        if (TaskManager.Instance != null)
            return TaskManager.Instance.IsTaskComplete(taskId);

        return _taskCompletionTimes.ContainsKey(taskId);
    }

    private string BuildVerdict(
        ScoreProtocol activeProtocol,
        bool hidePrepared,
        float hidePreparationDuration,
        float runEscapeDuration,
        float fightNeutralizeDuration)
    {
        switch (activeProtocol)
        {
            case ScoreProtocol.Hide:
                return BuildHideVerdict(hidePrepared, hidePreparationDuration);

            case ScoreProtocol.Run:
                return BuildRunVerdict(runEscapeDuration);

            case ScoreProtocol.Fight:
                return BuildFightVerdict(fightNeutralizeDuration);
        }

        return string.Empty;
    }

    private string BuildPrimaryDetail(ScoreProtocol activeProtocol, bool hidePrepared, float hidePreparationDuration, float runEscapeDuration, float fightNeutralizeDuration)
    {
        switch (activeProtocol)
        {
            case ScoreProtocol.Hide:
                if (!hidePrepared)
                    return "Preparation: incomplete";

                return hidePreparationDuration >= 0f
                    ? $"Preparation time: {hidePreparationDuration:F1}s"
                    : "Preparation: complete";

            case ScoreProtocol.Run:
                return runEscapeDuration >= 0f
                    ? $"Escape reaction: {runEscapeDuration:F1}s from first gunshot"
                    : "Escape reaction: not available";

            case ScoreProtocol.Fight:
                return fightNeutralizeDuration >= 0f
                    ? $"Neutralization reaction: {fightNeutralizeDuration:F1}s from shooter entering the room"
                    : "Neutralization reaction: not available";
        }

        return string.Empty;
    }

    private string BuildHideVerdict(bool hidePrepared, float hidePreparationDuration)
    {
        HideDebriefTier tier;

        if (!hidePrepared || hidePreparationDuration < 0f)
        {
            tier = HideDebriefTier.RiskyHide;
        }
        else if (hidePreparationDuration <= hideFastPreparationTime)
        {
            tier = HideDebriefTier.CleanHide;
        }
        else if (hidePreparationDuration <= hideAcceptablePreparationTime)
        {
            tier = HideDebriefTier.ControlledHide;
        }
        else
        {
            tier = HideDebriefTier.RiskyHide;
        }

        if (_timesDetected > hideDetectionsBeforeDowngrade)
            tier = DowngradeHideTier(tier);

        if (_windowPenalties > hideWindowsBeforeDowngrade)
            tier = DowngradeHideTier(tier);

        switch (tier)
        {
            case HideDebriefTier.CleanHide:
                return "Clean Hide";
            case HideDebriefTier.ControlledHide:
                return "Controlled Hide";
            default:
                return "Risky Hide";
        }
    }

    private static HideDebriefTier DowngradeHideTier(HideDebriefTier tier)
    {
        switch (tier)
        {
            case HideDebriefTier.CleanHide:
                return HideDebriefTier.ControlledHide;
            case HideDebriefTier.ControlledHide:
                return HideDebriefTier.RiskyHide;
            default:
                return HideDebriefTier.RiskyHide;
        }
    }

    private string BuildRunVerdict(float runEscapeDuration)
    {
        if (runEscapeDuration < 0f)
            return "Escape Debrief Unavailable";

        RunDebriefTier tier;
        if (runEscapeDuration <= runFastEscapeTime)
            tier = RunDebriefTier.CleanEscape;
        else if (runEscapeDuration <= runAcceptableEscapeTime)
            tier = RunDebriefTier.ManagedEscape;
        else
            tier = RunDebriefTier.RiskyEscape;

        if (_timesDetected > runDetectionsBeforeDowngrade)
            tier = DowngradeRunTier(tier);

        if (_windowPenalties > runWindowsBeforeDowngrade)
            tier = DowngradeRunTier(tier);

        switch (tier)
        {
            case RunDebriefTier.CleanEscape:
                return "Clean Escape";
            case RunDebriefTier.ManagedEscape:
                return "Managed Escape";
            default:
                return "Risky Escape";
        }
    }

    private static RunDebriefTier DowngradeRunTier(RunDebriefTier tier)
    {
        switch (tier)
        {
            case RunDebriefTier.CleanEscape:
                return RunDebriefTier.ManagedEscape;
            case RunDebriefTier.ManagedEscape:
                return RunDebriefTier.RiskyEscape;
            default:
                return RunDebriefTier.RiskyEscape;
        }
    }

    private string BuildFightVerdict(float fightNeutralizeDuration)
    {
        if (fightNeutralizeDuration < 0f)
            return "Fight Debrief Unavailable";

        FightDebriefTier tier;
        if (fightNeutralizeDuration <= fightFastNeutralizeTime)
            tier = FightDebriefTier.EffectiveFight;
        else if (fightNeutralizeDuration <= fightAcceptableNeutralizeTime)
            tier = FightDebriefTier.SuccessfulFight;
        else
            tier = FightDebriefTier.RiskyFight;

        if (GetFightPenalizedDetections() > fightDetectionsBeforeDowngrade)
            tier = DowngradeFightTier(tier);

        if (_windowPenalties > fightWindowsBeforeDowngrade)
            tier = DowngradeFightTier(tier);

        switch (tier)
        {
            case FightDebriefTier.EffectiveFight:
                return "Effective Last-Resort Fight";
            case FightDebriefTier.SuccessfulFight:
                return "Successful Last-Resort Fight";
            default:
                return "Risky Last-Resort Fight";
        }
    }

    private static FightDebriefTier DowngradeFightTier(FightDebriefTier tier)
    {
        switch (tier)
        {
            case FightDebriefTier.EffectiveFight:
                return FightDebriefTier.SuccessfulFight;
            case FightDebriefTier.SuccessfulFight:
                return FightDebriefTier.RiskyFight;
            default:
                return FightDebriefTier.RiskyFight;
        }
    }

    private string BuildSecondaryDetail(ScoreProtocol activeProtocol, bool roomSecured, bool foundSelfDefense, bool phoneMuted)
    {
        switch (activeProtocol)
        {
            case ScoreProtocol.Hide:
                return $"Room secured: {ToYesNo(roomSecured)}  |  Self-defense: {ToYesNo(foundSelfDefense)}  |  Phone muted: {ToYesNo(phoneMuted)}";

            case ScoreProtocol.Run:
                return $"Detected by shooter: {ToYesNo(_timesDetected > 0)}  |  Window exposure: {FormatWindowExposure()}";

            case ScoreProtocol.Fight:
                return $"Weapon ready: {ToYesNo(foundSelfDefense)}  |  Window exposure: {FormatWindowExposure()}";
        }

        return string.Empty;
    }

    private string FormatWindowExposure()
    {
        return _windowPenalties <= 0 ? "None" : $"{_windowPenalties}x";
    }

    private static string ToYesNo(bool value)
    {
        return value ? "Yes" : "No";
    }

    private enum RunDebriefTier
    {
        CleanEscape,
        ManagedEscape,
        RiskyEscape
    }

    private enum HideDebriefTier
    {
        CleanHide,
        ControlledHide,
        RiskyHide
    }

    private enum FightDebriefTier
    {
        EffectiveFight,
        SuccessfulFight,
        RiskyFight
    }
}

public struct ScoreData
{
    public float elapsedTime;
    public int tasksCompleted;
    public int totalTasks;
    public int timesDetected;
    public bool survived;
    public int windowPenalties;
    public ScoreProtocol activeProtocol;
    public string verdict;
    public string primaryDetail;
    public string secondaryDetail;
    public bool hidePrepared;
    public float hidePreparationDuration;
    public float runEscapeDuration;
    public float fightNeutralizeDuration;
    public bool roomSecured;
    public bool foundSelfDefense;
    public bool phoneMuted;
}
