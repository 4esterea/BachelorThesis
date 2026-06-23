using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

// Quiz system for testing Run-Hide-Fight protocol knowledge after gameplay.
public class QuizManager : MonoBehaviour
{
    public static QuizManager Instance { get; private set; }

    [Header("References")]
    [SerializeField] private UIDocument uiDocument;

    // Quiz Data

    [Serializable]
    private struct QuizQuestion
    {
        public string question;
        public string[] answers;
        public int correctIndex;
        public string explanation;
    }

    private QuizQuestion[] _questions;
    private int _currentQuestionIndex;
    private int _correctCount;
    private bool _isActive;

    // UI Elements

    private VisualElement _overlay;
    private VisualElement _panel;
    private Label _questionLabel;
    private Label _progressLabel;
    private Label _explanationLabel;
    private Button[] _answerButtons = new Button[4];
    private Button _nextButton;
    private VisualElement _resultsContainer;
    private Label _resultsLabel;
    private Button _closeButton;

    private void Awake()
    {
        if (Instance == null) Instance = this;
        else { Destroy(gameObject); return; }

        InitializeQuestions();
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
        if (_isActive)
        {
            Time.timeScale = 1f;
        }
    }

    private void Start()
    {
        if (uiDocument == null)
            uiDocument = GetComponent<UIDocument>();

        if (uiDocument == null && UIManager.Instance != null)
            uiDocument = UIManager.Instance.Root;

        BindUI();
        Hide();
    }

    private void InitializeQuestions()
    {
        _questions = new QuizQuestion[]
        {
            new QuizQuestion
            {
                question = "What is the first step of the Run-Hide-Fight protocol?",
                answers = new[] { "Call the police", "Run", "Hide", "Fight" },
                correctIndex = 1,
                explanation = "If an exit is safe, your first priority is to run out of the building."
            },
            new QuizQuestion
            {
                question = "What should you do after locking the door?",
                answers = new[] { "Open a window", "Barricade the door with furniture", "Call friends", "Stay by the door" },
                correctIndex = 1,
                explanation = "After locking the door, secure it further with furniture."
            },
            new QuizQuestion
            {
                question = "When is it acceptable to use FIGHT?",
                answers = new[] { "Always as the first option", "When you have a weapon", "Only as a last resort", "Never" },
                correctIndex = 2,
                explanation = "FIGHT is only a last resort when you cannot run or hide."
            },
            new QuizQuestion
            {
                question = "Should you take personal belongings during evacuation?",
                answers = new[] { "Yes, always", "Only your phone", "No, leave everything and run", "Only valuables" },
                correctIndex = 2,
                explanation = "During evacuation, leave all belongings behind. Your life is the priority."
            },
            new QuizQuestion
            {
                question = "What should you do if you hear gunshots?",
                answers = new[] { "Run toward the sound", "Ignore it and continue", "Run in the opposite direction", "Stay where you are and wait" },
                correctIndex = 2,
                explanation = "Always run in the opposite direction from gunshots."
            },
            new QuizQuestion
            {
                question = "When hiding in a room, what is important?",
                answers = new[] { "Keep the lights on", "Stay as quiet as possible and out of sight", "Stand by the window", "Open the door for others" },
                correctIndex = 1,
                explanation = "Stay as quiet as possible, out of sight, and away from doors and windows."
            },
            new QuizQuestion
            {
                question = "What should you do first after reaching safety?",
                answers = new[] { "Go back for friends", "Call emergency services", "Post on social media", "Go home" },
                correctIndex = 1,
                explanation = "Call emergency services and report your location."
            }
        };
    }

    private void BindUI()
    {
        if (uiDocument == null) return;
        var root = uiDocument.rootVisualElement;
        _overlay = root.Q<VisualElement>("quiz-overlay");
        _panel = root.Q<VisualElement>("quiz-panel");
        _progressLabel = root.Q<Label>("quiz-progress");
        _questionLabel = root.Q<Label>("quiz-question");
        _explanationLabel = root.Q<Label>("quiz-explanation");
        _nextButton = root.Q<Button>("quiz-next");
        _resultsContainer = root.Q<VisualElement>("quiz-results");
        _resultsLabel = root.Q<Label>("quiz-results-label");
        _closeButton = root.Q<Button>("quiz-close");

        for (int i = 0; i < _answerButtons.Length; i++)
        {
            int index = i;
            _answerButtons[i] = root.Q<Button>($"quiz-answer-{i}");
            if (_answerButtons[i] != null)
                _answerButtons[i].clicked += () => OnAnswerClicked(index);
        }

        if (_nextButton != null)
            _nextButton.clicked += OnNextClicked;

        if (_closeButton != null)
            _closeButton.clicked += OnCloseClicked;
    }


    public void StartQuiz()
    {
        if (_overlay == null || _resultsContainer == null)
            return;

        _currentQuestionIndex = 0;
        _correctCount = 0;
        _isActive = true;

        UnityEngine.Cursor.lockState = CursorLockMode.None;
        UnityEngine.Cursor.visible = true;
        Time.timeScale = 0f;

        // Block player look/movement while quiz is up
        InputHandler.DisableInput();
        InputHandler.ResetLookInput();

        _resultsContainer.style.display = DisplayStyle.None;
        _overlay.style.display = DisplayStyle.Flex;

        ShowQuestion(_currentQuestionIndex);
        StartCoroutine(AnimateQuizEntrance());
    }

    private IEnumerator AnimateQuizEntrance()
    {
        yield return null;
        _overlay.AddToClassList("overlay-active");
        yield return new WaitForSecondsRealtime(0.1f);
        if (_panel != null)
            _panel.AddToClassList("panel-active");
    }


    private void ShowQuestion(int index)
    {
        if (index >= _questions.Length)
        {
            ShowQuizResults();
            return;
        }

        var q = _questions[index];
        _progressLabel.text = $"{index + 1} / {_questions.Length}";
        _questionLabel.text = q.question;

        for (int i = 0; i < 4; i++)
        {
            if (_answerButtons[i] == null) continue;
            if (i < q.answers.Length)
            {
                _answerButtons[i].text = q.answers[i];
                _answerButtons[i].style.display = DisplayStyle.Flex;
                _answerButtons[i].style.backgroundColor = new Color(0.15f, 0.15f, 0.2f);
                _answerButtons[i].SetEnabled(true);
                _answerButtons[i].RemoveFromClassList("answer-correct");
                _answerButtons[i].RemoveFromClassList("answer-wrong");
                _answerButtons[i].RemoveFromClassList("answer-dimmed");
            }
            else
            {
                _answerButtons[i].style.display = DisplayStyle.None;
            }
        }

        _explanationLabel.style.display = DisplayStyle.None;
        _nextButton.style.display = DisplayStyle.None;
    }

    private void OnAnswerClicked(int answerIndex)
    {
        if (_currentQuestionIndex >= _questions.Length) return;

        var q = _questions[_currentQuestionIndex];
        bool correct = answerIndex == q.correctIndex;

        if (correct)
            _correctCount++;
        for (int i = 0; i < 4; i++)
        {
            if (_answerButtons[i] == null) continue;
            if (i < q.answers.Length)
            {
                _answerButtons[i].SetEnabled(false);

                if (i == q.correctIndex)
                    _answerButtons[i].AddToClassList("answer-correct");
                else if (i == answerIndex && !correct)
                    _answerButtons[i].AddToClassList("answer-wrong");
                else
                    _answerButtons[i].AddToClassList("answer-dimmed");
            }
        }

        // Show explanation with dynamic prefix based on correctness
        string prefix = correct ? "Correct! " : "Incorrect. ";
        _explanationLabel.text = prefix + q.explanation;
        _explanationLabel.RemoveFromClassList("explanation-correct");
        _explanationLabel.RemoveFromClassList("explanation-wrong");
        _explanationLabel.AddToClassList(correct ? "explanation-correct" : "explanation-wrong");
        _explanationLabel.style.display = DisplayStyle.Flex;

        // Show next button
        _nextButton.text = _currentQuestionIndex < _questions.Length - 1 ? "Next Question ->" : "Results ->";
        _nextButton.style.display = DisplayStyle.Flex;
    }

    private void OnNextClicked()
    {
        _currentQuestionIndex++;
        StartCoroutine(TransitionToNextQuestion());
    }

    private IEnumerator TransitionToNextQuestion()
    {
        if (_panel != null) _panel.RemoveFromClassList("panel-active");
        yield return new WaitForSecondsRealtime(0.2f);
        ShowQuestion(_currentQuestionIndex);
        yield return null;
        if (_panel != null) _panel.AddToClassList("panel-active");
    }

    private void ShowQuizResults()
    {
        _questionLabel.style.display = DisplayStyle.None;
        _progressLabel.style.display = DisplayStyle.None;
        _explanationLabel.style.display = DisplayStyle.None;
        _nextButton.style.display = DisplayStyle.None;

        for (int i = 0; i < 4; i++)
            _answerButtons[i].style.display = DisplayStyle.None;

        int pct = _questions.Length > 0 ? Mathf.RoundToInt((_correctCount * 100f) / _questions.Length) : 0;

        _resultsLabel.text = $"Quiz Complete!\n\nCorrect Answers: {_correctCount} / {_questions.Length}\nScore: {pct}%";
        _resultsLabel.style.color = pct >= 70 ? new Color(0.4f, 1f, 0.4f) : new Color(1f, 0.8f, 0.3f);
        _resultsContainer.style.display = DisplayStyle.Flex;
    }

    private void OnCloseClicked()
    {
        Hide();

        // Show results screen again
        if (ResultsScreen.Instance != null && !ResultsScreen.Instance.IsVisible)
        {
            if (ScoreManager.Instance != null)
                ResultsScreen.Instance.ShowResults(ScoreManager.Instance.CalculateFinalScore());
        }
    }

    private void Hide()
    {
        _isActive = false;
        if (_overlay != null)
        {
            _overlay.RemoveFromClassList("overlay-active");
            _overlay.style.display = DisplayStyle.None;
        }
        if (_panel != null)
            _panel.RemoveFromClassList("panel-active");

        // Restore question elements for next quiz
        if (_questionLabel != null)
            _questionLabel.style.display = DisplayStyle.Flex;
        if (_progressLabel != null)
            _progressLabel.style.display = DisplayStyle.Flex;
    }

    public bool IsActive => _isActive;
}
