using System;
using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

// Manages the gameplay loop: MainMenu -> Calm -> Active -> GameOver.
public class GameManager : MonoBehaviour
{
    private enum VictoryType
    {
        Survive,
        Escape,
        NeutralizeShooter
    }

    public static GameManager Instance { get; private set; }

    // Fired when game phase changes.
    public static event Action<GamePhase> OnPhaseChanged;

    [Header("References")]
    [SerializeField] private GameObject shooterObject;
    [SerializeField] private Transform playerTransform;

    [Header("Escape End Condition")]
    [SerializeField] private string escapeTag = "Escape";
    [SerializeField] private float playerEscapeDistance = 8f;

    [Header("Player Death")]
    [SerializeField] private float playerDeathGameOverDelay = 1.2f;

    [Header("Victory")]
    [SerializeField] private float surviveDurationToWin = 180f;

    private const GamePhase UNINITIALISED = (GamePhase)(-1);

    public GamePhase CurrentPhase { get; private set; } = UNINITIALISED;
    public DifficultyLevel SelectedDifficulty => GameSessionState.SelectedDifficulty;

    private float _phaseTimer;
    private Vector3[] _escapePositions = Array.Empty<Vector3>();
    private float _playerEscapeDistanceSqr;
    private Coroutine _playerDeathSequenceCoroutine;
    private TutorialUIHandler _tutorialUIHandler;
    private bool _policeSirenStarted;
    private bool _firstShotFired;
    private float _timeSinceFirstShot;

    public bool IsPaused { get; private set; }

    private void Awake()
    {
        if (Instance == null)
        {
            Instance = this;
        }
        else
        {
            Destroy(gameObject);
            return;
        }

        InputHandler.Initialize();
        _playerEscapeDistanceSqr = playerEscapeDistance * playerEscapeDistance;
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
        OnPhaseChanged = null;
    }

    private void Start()
    {
        ResolveSceneShooterObjectIfNeeded();
        if (shooterObject != null)
            shooterObject.SetActive(false);

        CacheEscapeLocations();
        ResolvePlayerTransform();
        ResolveTutorialHandler();

        if (GameSessionState.AutoStartOnSceneLoad)
        {
            StartCoroutine(AutoStartRunNextFrame());
        }
        else
        {
            EnterMainMenuState();
        }
    }

    private void OnEnable()
    {
        Shooter.OnPlayerKilled += HandlePlayerKilled;
        Shooter.OnShooterNeutralized += HandleShooterNeutralized;
        Shooter.OnGunshotFired += HandleFirstGunshot;
        InputHandler.OnPauseToggled += HandlePauseToggled;
    }

    private void OnDisable()
    {
        Shooter.OnPlayerKilled -= HandlePlayerKilled;
        Shooter.OnShooterNeutralized -= HandleShooterNeutralized;
        Shooter.OnGunshotFired -= HandleFirstGunshot;
        InputHandler.OnPauseToggled -= HandlePauseToggled;
    }

    private void Update()
    {
        _phaseTimer += Time.deltaTime;

        if (_firstShotFired)
            _timeSinceFirstShot += Time.deltaTime;

        switch (CurrentPhase)
        {
            case GamePhase.MainMenu:
            case GamePhase.Calm:
                break;

            case GamePhase.Active:
                CheckPlayerEscapeCondition();
                CheckSurvivalVictoryCondition();
                CheckPoliceSirenStart();
                break;
        }
    }

    private void CacheEscapeLocations()
    {
        if (string.IsNullOrEmpty(escapeTag))
        {
            _escapePositions = Array.Empty<Vector3>();
            return;
        }

        GameObject[] escapes;
        try
        {
            escapes = GameObject.FindGameObjectsWithTag(escapeTag);
        }
        catch (UnityException)
        {
            DLog.LogWarning($"[GameManager] Escape tag '{escapeTag}' not found.");
            _escapePositions = Array.Empty<Vector3>();
            return;
        }

        _escapePositions = new Vector3[escapes.Length];
        for (int i = 0; i < escapes.Length; i++)
            _escapePositions[i] = escapes[i].transform.position;
    }

    private void ResolvePlayerTransform()
    {
        if (playerTransform != null)
            return;

        GameObject playerGo = GameObject.FindGameObjectWithTag("Player");
        if (playerGo != null)
            playerTransform = playerGo.transform;
    }

    private void CheckPlayerEscapeCondition()
    {
        if (CurrentPhase != GamePhase.Active)
            return;
        if (_escapePositions == null || _escapePositions.Length == 0)
            return;

        ResolvePlayerTransform();
        if (playerTransform == null)
            return;

        Vector3 playerPos = playerTransform.position;
        for (int i = 0; i < _escapePositions.Length; i++)
        {
            if ((playerPos - _escapePositions[i]).sqrMagnitude <= _playerEscapeDistanceSqr)
            {
                TriggerVictory(VictoryType.Escape, "[GameManager] Player escaped via Escape point.");
                return;
            }
        }
    }

    private void SetPhase(GamePhase newPhase)
    {
        if (CurrentPhase == newPhase) return;

        CurrentPhase = newPhase;
        _phaseTimer = 0f;

        if (newPhase == GamePhase.Calm)
        {
            ResolveSceneShooterObjectIfNeeded();
        }

        switch (newPhase)
        {
            case GamePhase.MainMenu:
                _tutorialUIHandler?.StopTutorial();
                if (shooterObject != null)
                    shooterObject.SetActive(false);
                DLog.Log("[GameManager] Phase: MAIN MENU");
                break;

            case GamePhase.Calm:
                if (shooterObject != null)
                    shooterObject.SetActive(true);
                DLog.Log("[GameManager] Phase: CALM - shooter spawned, moving to shooting point");
                break;

            case GamePhase.Active:
                DLog.Log("[GameManager] Phase: ACTIVE - first shot fired");
                break;

            case GamePhase.GameOver:
                _tutorialUIHandler?.StopTutorial();
                AudioManager.Instance?.StopPoliceSiren();
                DLog.Log("[GameManager] Phase: GAME OVER");
                if (ScoreManager.Instance != null)
                    ScoreManager.Instance.CalculateFinalScore();
                break;
        }

        OnPhaseChanged?.Invoke(newPhase);
    }

    private void HandleFirstGunshot(Vector3 _)
    {
        if (_firstShotFired)
            return;

        _firstShotFired = true;
        _timeSinceFirstShot = 0f;
        DLog.Log("[GameManager] First gunshot detected - survival timer started.");

        if (CurrentPhase == GamePhase.Calm)
        {
            SetPhase(GamePhase.Active);
        }
    }

    private void CheckPoliceSirenStart()
    {
        if (_policeSirenStarted || !_firstShotFired)
            return;

        const float sirenLeadTime = 20f;
        if (_timeSinceFirstShot >= Mathf.Max(0f, surviveDurationToWin - sirenLeadTime))
        {
            _policeSirenStarted = true;
            AudioManager.Instance?.StartPoliceSiren();
        }
    }

    private void CheckSurvivalVictoryCondition()
    {
        if (CurrentPhase != GamePhase.Active)
            return;

        if (!_firstShotFired)
            return;

        if (_timeSinceFirstShot >= Mathf.Max(0f, surviveDurationToWin))
        {
            TriggerVictory(VictoryType.Survive, $"[GameManager] Player survived for {surviveDurationToWin:F1} seconds since first shot.");
        }
    }

    private void HandlePlayerKilled()
    {
        if (CurrentPhase == GamePhase.GameOver || _playerDeathSequenceCoroutine != null)
        {
            return;
        }

        if (ScoreManager.Instance != null)
            ScoreManager.Instance.MarkPlayerDead();

        _playerDeathSequenceCoroutine = StartCoroutine(PlayerDeathSequence());
    }

    private void HandleShooterNeutralized()
    {
        if (CurrentPhase == GamePhase.GameOver)
            return;

        if (_playerDeathSequenceCoroutine != null)
        {
            StopCoroutine(_playerDeathSequenceCoroutine);
            _playerDeathSequenceCoroutine = null;
        }

        TriggerVictory(VictoryType.NeutralizeShooter, "[GameManager] Shooter neutralized - victory triggered.");
    }

    private void TriggerVictory(VictoryType victoryType, string logMessage)
    {
        switch (victoryType)
        {
            case VictoryType.Survive:
                TaskManager.Instance?.CompleteTask("stay_quiet_and_survive");
                ScoreManager.Instance?.RegisterSurvivalVictory();
                break;

            case VictoryType.Escape:
                TaskManager.Instance?.CompleteTask("escape");
                ScoreManager.Instance?.RegisterEscapeVictory();
                break;

            case VictoryType.NeutralizeShooter:
                TaskManager.Instance?.CompleteTask("neutralize_shooter");
                ScoreManager.Instance?.RegisterNeutralizeVictory();
                break;
        }

        DLog.Log(logMessage);
        SetPhase(GamePhase.GameOver);
    }

    private IEnumerator PlayerDeathSequence()
    {
        yield return new WaitForSeconds(Mathf.Max(0f, playerDeathGameOverDelay));
        _playerDeathSequenceCoroutine = null;
        SetPhase(GamePhase.GameOver);
    }

    public void RegisterShooterObject(GameObject shooterInstance)
    {
        shooterObject = shooterInstance;
    }

    public void StartRun(DifficultyLevel difficulty)
    {
        GameSessionState.PrepareForRun(difficulty);

        if (_playerDeathSequenceCoroutine != null)
        {
            StopCoroutine(_playerDeathSequenceCoroutine);
            _playerDeathSequenceCoroutine = null;
        }

        _policeSirenStarted = false;
        _firstShotFired = false;
        _timeSinceFirstShot = 0f;

        Time.timeScale = 1f;
        UIManager.Instance?.SetHotbarVisible(true);
        AudioManager.Instance?.SetAmbientEnabled(true);
        AudioManager.Instance?.StopPoliceSiren();
        ResolveSceneShooterObjectIfNeeded();
        ResolvePlayerTransform();
        ResolveTutorialHandler();

        ApplyDifficultySettings(difficulty);

        if (SpawnManager.Instance != null)
        {
            SpawnManager.Instance.RandomizeAll();
        }

        MainMenuController.Instance?.HideImmediate();

        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
        InputHandler.EnableInput();

        SetPhase(GamePhase.Calm);

        if (difficulty == DifficultyLevel.Easy && _tutorialUIHandler != null)
        {
            _tutorialUIHandler.StartTutorial();
        }
    }

    private void HandlePauseToggled()
    {
        if (IsPaused)
        {
            ResumeGame();
            return;
        }

        if (CurrentPhase == GamePhase.MainMenu || CurrentPhase == GamePhase.GameOver)
            return;

        PauseGame();
    }

    public void PauseGame()
    {
        if (IsPaused) return;

        IsPaused = true;
        Time.timeScale = 0f;
        InputHandler.DisableInput();
        InputHandler.EnableEscape();
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        UIManager.Instance?.ShowPauseMenu(true);
        DLog.Log("[GameManager] Game paused");
    }

    public void ResumeGame()
    {
        if (!IsPaused) return;

        IsPaused = false;
        Time.timeScale = 1f;
        UIManager.Instance?.ShowPauseMenu(false);
        InputHandler.EnableInput();
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
        DLog.Log("[GameManager] Game resumed");
    }

    public void ReturnToMainMenu()
    {
        GameSessionState.PrepareForMainMenu();
        ReloadCurrentScene();
    }

    public void ResetGame()
    {
        if (SpawnManager.Instance != null)
        {
            SpawnManager.Instance.RandomizeAll();
        }
    }

    public void RestartGame()
    {
        DLog.Log("GameManager: Restarting game...");
        GameSessionState.PrepareForRun(SelectedDifficulty);
        ReloadCurrentScene();
    }

    public void QuitGame()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    private IEnumerator AutoStartRunNextFrame()
    {
        yield return null;
        StartRun(GameSessionState.SelectedDifficulty);
    }

    private void EnterMainMenuState()
    {
        Time.timeScale = 1f;
        UIManager.Instance?.SetHotbarVisible(false);
        AudioManager.Instance?.SetAmbientEnabled(false);
        InputHandler.DisableInput();
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        if (TaskManager.Instance != null)
        {
            TaskManager.Instance.ConfigureVisibility(false, false);
        }

        SetPhase(GamePhase.MainMenu);
    }

    private void ApplyDifficultySettings(DifficultyLevel difficulty)
    {
        if (TaskManager.Instance != null)
        {
            switch (difficulty)
            {
                case DifficultyLevel.Easy:
                    TaskManager.Instance.ConfigureVisibility(true, true);
                    break;

                case DifficultyLevel.Medium:
                    TaskManager.Instance.ConfigureVisibility(true, true, true);
                    break;

                case DifficultyLevel.Hard:
                    TaskManager.Instance.ConfigureVisibility(false, false);
                    break;
            }
        }

        if (_tutorialUIHandler == null)
            return;

        _tutorialUIHandler.StopTutorial();
    }

    private void ResolveSceneShooterObjectIfNeeded()
    {
        if (shooterObject != null && shooterObject.scene.IsValid() && shooterObject.scene.isLoaded)
        {
            return;
        }

        Shooter shooter = Shooter.CachedInstance != null ? Shooter.CachedInstance : FindFirstObjectByType<Shooter>();
        if (shooter != null)
        {
            shooterObject = shooter.gameObject;
        }
    }

    private void ResolveTutorialHandler()
    {
        if (_tutorialUIHandler == null)
        {
            _tutorialUIHandler = FindFirstObjectByType<TutorialUIHandler>();
        }
    }

    private void ReloadCurrentScene()
    {
        Time.timeScale = 1f;
        InputHandler.Uninitialize();
        StaticEventCleaner.ResetAll();

        if (UIManager.Instance != null)
        {
            UIManager.Instance.FadeOutAndExecute(() =>
                SceneManager.LoadScene(SceneManager.GetActiveScene().name));
        }
        else
        {
            SceneManager.LoadScene(SceneManager.GetActiveScene().name);
        }
    }
}

public enum GamePhase
{
    MainMenu,
    Calm,
    Active,
    GameOver
}
