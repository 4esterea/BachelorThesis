using System;
using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;
using System.Collections.Generic;

public class ResultsScreen : MonoBehaviour
{
    public static ResultsScreen Instance { get; private set; }

    [Header("References")]
    [SerializeField] private UIDocument uiDocument;

    private VisualElement _overlay;
    private Label _titleLabel;
    private Label _scoreLabel;
    private Label _hideScoreLabel;
    private Label _runScoreLabel;
    private Label _fightScoreLabel;
    private Label _timeLabel;
    private Label _detectionsLabel;
    private Label _windowPenaltiesLabel;
    private Label _reactionLabel;
    private VisualElement _tasksList;
    private readonly Dictionary<string, VisualElement> _taskRows = new Dictionary<string, VisualElement>();
    private readonly Dictionary<string, Label> _taskStatusLabels = new Dictionary<string, Label>();
    private readonly Dictionary<string, Label> _taskNameLabels = new Dictionary<string, Label>();

    private bool _uiBound;
    private bool _isVisible;

    private void Awake()
    {
        if (Instance == null) Instance = this;
        else { Destroy(gameObject); return; }
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    private void OnEnable()
    {
        ScoreManager.OnScoreFinalized += ShowResults;
    }

    private void OnDisable()
    {
        ScoreManager.OnScoreFinalized -= ShowResults;
    }

    private void Start()
    {
        if (uiDocument == null)
            uiDocument = GetComponent<UIDocument>();
        if (uiDocument == null && UIManager.Instance != null)
            uiDocument = UIManager.Instance.Root;

        BindUI();
        Hide(false);
    }

    private void BindUI()
    {
        if (_uiBound || uiDocument == null) return;

        var root = uiDocument.rootVisualElement;
        _overlay = root.Q("results-overlay");
        if (_overlay == null) return;

        _titleLabel = _overlay.Q<Label>("results-title");
        _scoreLabel = _overlay.Q<Label>("results-score");
        _hideScoreLabel = _overlay.Q<Label>("results-hide-score");
        _runScoreLabel = _overlay.Q<Label>("results-run-score");
        _fightScoreLabel = _overlay.Q<Label>("results-fight-score");
        _timeLabel = _overlay.Q<Label>("results-time");
        _detectionsLabel = _overlay.Q<Label>("results-detections");
        _windowPenaltiesLabel = _overlay.Q<Label>("results-windows");
        _reactionLabel = _overlay.Q<Label>("results-reaction");
        _tasksList = _overlay.Q("results-tasks");
        BindTaskRows();

        _overlay.Q<Button>("btn-quiz")?.RegisterCallback<ClickEvent>(_ => OnQuizClicked());
        _overlay.Q<Button>("btn-retry")?.RegisterCallback<ClickEvent>(_ => OnRetryClicked());
        _overlay.Q<Button>("btn-main-menu")?.RegisterCallback<ClickEvent>(_ => OnMainMenuClicked());

        _overlay.style.display = DisplayStyle.None;
        _uiBound = true;
    }

    public void ShowResults(ScoreData data)
    {
        if (_overlay == null) return;

        _isVisible = true;
        InputHandler.ResetLookInput();

        UnityEngine.Cursor.lockState = CursorLockMode.None;
        UnityEngine.Cursor.visible = true;

        ApplyOutcomeTitle(data);

        _scoreLabel.style.display = DisplayStyle.None;
        ApplyProtocolDebriefVisibility(data);
        _timeLabel.text = $"Time: {data.elapsedTime:F1}s";
        _timeLabel.style.display = DisplayStyle.None;

        _detectionsLabel.text = $"Shooter detections: {data.timesDetected}x";
        _detectionsLabel.style.display = DisplayStyle.Flex;

        _windowPenaltiesLabel.text = data.windowPenalties > 0
            ? $"Window exposure: {data.windowPenalties}x"
            : "Window exposure: None";
        _windowPenaltiesLabel.style.display = DisplayStyle.Flex;

        // Populate tasks
        foreach (var pair in _taskRows)
        {
            pair.Value.style.display = DisplayStyle.None;
        }

        if (TaskManager.Instance != null)
        {
            var tasks = TaskManager.Instance.Tasks;
            for (int i = 0; i < tasks.Count; i++)
            {
                if (!ShouldShowTaskForResult(tasks[i].id, data))
                    continue;

                bool done = tasks[i].completed;
                if (!_taskRows.TryGetValue(tasks[i].id, out var row))
                    continue;

                row.EnableInClassList("results-task-done", done);
                row.EnableInClassList("results-task-missed", !done);
                row.style.display = DisplayStyle.Flex;

                if (_taskStatusLabels.TryGetValue(tasks[i].id, out var status))
                    status.text = done ? "Done" : "Missed";

                if (_taskNameLabels.TryGetValue(tasks[i].id, out var name))
                    name.text = tasks[i].description;
            }
        }

        _overlay.style.display = DisplayStyle.Flex;
        Time.timeScale = 0f;

        StartCoroutine(AnimateEntrance());
    }

    private IEnumerator AnimateEntrance()
    {
        yield return null;
        _overlay.AddToClassList("overlay-active");
    }

    public void Hide(bool restoreTimeScale = true)
    {
        if (_overlay == null) return;

        _isVisible = false;
        _overlay.RemoveFromClassList("overlay-active");
        _overlay.style.display = DisplayStyle.None;
        if (restoreTimeScale)
            Time.timeScale = 1f;
    }

    private void OnRetryClicked()
    {
        Hide();
        Time.timeScale = 1f;
        UnityEngine.Cursor.lockState = CursorLockMode.Locked;
        UnityEngine.Cursor.visible = false;

        if (GameManager.Instance != null)
            GameManager.Instance.RestartGame();
        else
        {
            GameSessionState.PrepareForRun(GameSessionState.SelectedDifficulty);
            SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
        }
    }

    private void OnMainMenuClicked()
    {
        Time.timeScale = 1f;

        if (GameManager.Instance != null)
            GameManager.Instance.ReturnToMainMenu();
        else
        {
            GameSessionState.PrepareForMainMenu();
            SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
        }
    }

    private void OnQuizClicked()
    {
        Hide(false);
        if (QuizManager.Instance != null)
            QuizManager.Instance.StartQuiz();
    }

    private void ApplyProtocolDebriefVisibility(ScoreData data)
    {
        if (_hideScoreLabel == null || _runScoreLabel == null || _fightScoreLabel == null)
            return;

        _hideScoreLabel.style.display = DisplayStyle.None;
        _runScoreLabel.style.display = DisplayStyle.None;
        _fightScoreLabel.style.display = DisplayStyle.None;
        _reactionLabel.style.display = DisplayStyle.None;

        if (!data.survived || data.activeProtocol == ScoreProtocol.None)
            return;

        _hideScoreLabel.text = $"Protocol: {data.activeProtocol.ToString().ToUpperInvariant()}";
        _hideScoreLabel.style.display = DisplayStyle.Flex;

        _runScoreLabel.text = $"Verdict: {data.verdict}";
        _runScoreLabel.style.display = DisplayStyle.Flex;

        _fightScoreLabel.text = data.primaryDetail;
        _fightScoreLabel.style.display = string.IsNullOrEmpty(data.primaryDetail)
            ? DisplayStyle.None
            : DisplayStyle.Flex;
    }

    private void ApplyOutcomeTitle(ScoreData data)
    {
        if (_titleLabel == null)
            return;

        if (!data.survived)
        {
            _titleLabel.text = "YOU DID NOT SURVIVE";
            _titleLabel.style.color = new Color(1f, 0.4f, 0.4f);
            return;
        }

        switch (data.activeProtocol)
        {
            case ScoreProtocol.Run:
                _titleLabel.text = "YOU ESCAPED";
                break;

            case ScoreProtocol.Fight:
                _titleLabel.text = "SHOOTER NEUTRALIZED";
                break;

            default:
                _titleLabel.text = "YOU SURVIVED";
                break;
        }

        _titleLabel.style.color = new Color(0.38f, 0.89f, 0.37f);
    }

    private void BindTaskRows()
    {
        _taskRows.Clear();
        _taskStatusLabels.Clear();
        _taskNameLabels.Clear();

        if (_tasksList == null)
            return;

        string[] taskIds =
        {
            "take_key",
            "lock_door",
            "barricade_door",
            "find_weapon",
            "mute_phone",
            "stay_quiet_and_survive",
            "escape",
            "neutralize_shooter",
        };

        for (int i = 0; i < taskIds.Length; i++)
        {
            string id = taskIds[i];
            var row = _tasksList.Q<VisualElement>($"results-task-{id}");
            if (row == null)
                continue;

            _taskRows[id] = row;
            _taskStatusLabels[id] = row.Q<Label>($"results-task-{id}-status");
            _taskNameLabels[id] = row.Q<Label>($"results-task-{id}-name");
        }
    }

    private static bool ShouldShowTaskForResult(string taskId, ScoreData data)
    {
        if (!data.survived || data.activeProtocol == ScoreProtocol.None)
            return true;

        switch (data.activeProtocol)
        {
            case ScoreProtocol.Hide:
                return taskId == "take_key"
                    || taskId == "lock_door"
                    || taskId == "barricade_door"
                    || taskId == "find_weapon"
                    || taskId == "mute_phone"
                    || taskId == "stay_quiet_and_survive";

            case ScoreProtocol.Run:
                return taskId == "escape";

            case ScoreProtocol.Fight:
                return taskId == "neutralize_shooter";
        }

        return true;
    }

    public bool IsVisible => _isVisible;
}
