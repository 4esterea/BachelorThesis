using UnityEngine;
using UnityEngine.UIElements;

public class MainMenuController : MonoBehaviour
{
    public static MainMenuController Instance { get; private set; }
    private const string MenuCameraName = "MenuCamera";
    private const string MainMenuCameraName = "MainMenuCamera";

    [Header("References")]
    [SerializeField] private UIDocument uiDocument;
    [SerializeField] private Camera gameplayCamera;
    [SerializeField] private Camera menuBackgroundCamera;

    private VisualElement _overlay;
    private VisualElement _mainMenuView;
    private VisualElement _difficultyView;
    private Label _gameTitle;

    private bool _uiBuilt;
    private void Awake()
    {
        if (Instance == null) Instance = this;
        else
        {
            Destroy(this);
            return;
        }

        // Disable menu camera immediately so it does not render even one frame
        // before Start() runs when we are about to auto-start a run.
        if (GameSessionState.AutoStartOnSceneLoad)
        {
            DisableMenuCameraImmediate();
        }
    }
    
    private void DisableMenuCameraImmediate()
    {
        if (menuBackgroundCamera != null)
        {
            menuBackgroundCamera.gameObject.SetActive(false);
            return;
        }

        // Fall back to name-based search for cameras placed in the scene.
        Camera[] all = FindObjectsByType<Camera>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        foreach (Camera cam in all)
        {
            if (cam.name == MenuCameraName || cam.name == MainMenuCameraName)
            {
                menuBackgroundCamera = cam;
                cam.gameObject.SetActive(false);
                return;
            }
        }
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    private void OnEnable()
    {
        GameManager.OnPhaseChanged += HandlePhaseChanged;
    }

    private void OnDisable()
    {
        GameManager.OnPhaseChanged -= HandlePhaseChanged;
    }

    private void Start()
    {
        if (uiDocument == null)
            uiDocument = GetComponent<UIDocument>();

        if (uiDocument == null && UIManager.Instance != null)
            uiDocument = UIManager.Instance.Root;

        BindUI();
        SyncInitialState();
    }

    public void ShowMainMenu()
    {
        EnsureUIBound();
        if (!_uiBuilt) return;
        if (_overlay == null || _mainMenuView == null || _difficultyView == null) return;

        _overlay.style.display = DisplayStyle.Flex;
        _mainMenuView.style.display = DisplayStyle.Flex;
        _difficultyView.style.display = DisplayStyle.None;
        if (_gameTitle != null) _gameTitle.text = "RUN. HIDE. FIGHT.";
        SetMenuCameraActive(true);
    }

    public void ShowDifficultySelect()
    {
        EnsureUIBound();
        if (!_uiBuilt) return;
        if (_overlay == null || _mainMenuView == null || _difficultyView == null) return;

        _overlay.style.display = DisplayStyle.Flex;
        _mainMenuView.style.display = DisplayStyle.None;
        _difficultyView.style.display = DisplayStyle.Flex;
        if (_gameTitle != null) _gameTitle.text = "CHOOSE DIFFICULTY";
        SetMenuCameraActive(true);
    }

    public void HideImmediate()
    {
        EnsureUIBound();
        if (!_uiBuilt) return;

        _overlay.style.display = DisplayStyle.None;
        SetMenuCameraActive(false);
    }

    private void BindUI()
    {
        if (_uiBuilt || uiDocument == null) return;

        VisualElement root = uiDocument.rootVisualElement;

        _overlay = root.Q("main-menu-overlay");
        if (_overlay == null) return;

        _mainMenuView = _overlay.Q("main-menu-view");
        _difficultyView = _overlay.Q("difficulty-view");
        _gameTitle = _overlay.Q<Label>("gametitle");

        if (_mainMenuView == null || _difficultyView == null)
        {
            DLog.LogWarning("[MainMenuController] Main menu UI is missing required views.");
            return;
        }

        // Wire button clicks
        _overlay.Q<Button>("btn-play")?.RegisterCallback<ClickEvent>(_ => ShowDifficultySelect());
        _overlay.Q<Button>("btn-exit")?.RegisterCallback<ClickEvent>(_ => HandleExitPressed());

        _overlay.Q<Button>("btn-easy")?.RegisterCallback<ClickEvent>(_ => StartRun(DifficultyLevel.Easy));
        _overlay.Q<Button>("btn-medium")?.RegisterCallback<ClickEvent>(_ => StartRun(DifficultyLevel.Medium));
        _overlay.Q<Button>("btn-hard")?.RegisterCallback<ClickEvent>(_ => StartRun(DifficultyLevel.Hard));
        _overlay.Q<Button>("btn-back")?.RegisterCallback<ClickEvent>(_ => ShowMainMenu());

        _overlay.style.display = DisplayStyle.None;
        _difficultyView.style.display = DisplayStyle.None;

        _uiBuilt = true;
    }

    private void EnsureUIBound()
    {
        if (_uiBuilt)
            return;

        if (uiDocument == null)
            uiDocument = GetComponent<UIDocument>();

        if (uiDocument == null && UIManager.Instance != null)
            uiDocument = UIManager.Instance.Root;

        BindUI();
    }

    private void HandlePhaseChanged(GamePhase phase)
    {
        if (!_uiBuilt) return;

        if (phase == GamePhase.MainMenu && !GameSessionState.AutoStartOnSceneLoad)
        {
            ShowMainMenu();
            return;
        }

        HideImmediate();
    }

    private void SyncInitialState()
    {
        if (!_uiBuilt) return;

        if (GameManager.Instance != null
            && GameManager.Instance.CurrentPhase == GamePhase.MainMenu
            && !GameSessionState.AutoStartOnSceneLoad)
        {
            ShowMainMenu();
            return;
        }

        HideImmediate();
    }

    private void StartRun(DifficultyLevel difficulty)
    {
        if (GameManager.Instance != null)
        {
            GameManager.Instance.StartRun(difficulty);
        }
    }

    private void HandleExitPressed()
    {
        if (GameManager.Instance != null)
        {
            GameManager.Instance.QuitGame();
            return;
        }

#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    private Camera ResolveGameplayCamera()
    {
        if (gameplayCamera != null && gameplayCamera != menuBackgroundCamera)
        {
            return gameplayCamera;
        }

        gameplayCamera = Camera.main;
        if (gameplayCamera != null && gameplayCamera != menuBackgroundCamera)
        {
            return gameplayCamera;
        }

        Camera[] cameras = FindObjectsByType<Camera>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < cameras.Length; i++)
        {
            if (cameras[i] != null && cameras[i] != menuBackgroundCamera)
            {
                gameplayCamera = cameras[i];
                return gameplayCamera;
            }
        }

        return null;
    }

    private void EnsureMenuBackgroundCamera(Camera sourceCamera)
    {
        if (ResolveExistingMenuBackgroundCamera(sourceCamera))
        {
            PrepareExistingMenuBackgroundCamera();
            return;
        }

        if (menuBackgroundCamera == null)
        {
            GameObject cameraObject = new GameObject("MainMenuBackgroundCamera");
            menuBackgroundCamera = cameraObject.AddComponent<Camera>();
            cameraObject.SetActive(false);
        }

        CopyBackgroundCameraSettings(sourceCamera);
    }

    private bool ResolveExistingMenuBackgroundCamera(Camera sourceCamera)
    {
        if (menuBackgroundCamera != null && menuBackgroundCamera != sourceCamera)
        {
            return true;
        }

        Camera[] cameras = FindObjectsByType<Camera>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < cameras.Length; i++)
        {
            Camera candidate = cameras[i];
            if (candidate == null || candidate == sourceCamera)
            {
                continue;
            }

            if (candidate.name == MenuCameraName || candidate.name == MainMenuCameraName)
            {
                menuBackgroundCamera = candidate;
                return true;
            }
        }

        return false;
    }

    private void PrepareExistingMenuBackgroundCamera()
    {
        if (menuBackgroundCamera == null)
        {
            return;
        }

        menuBackgroundCamera.tag = "Untagged";
        menuBackgroundCamera.enabled = false;
        AudioListener menuListener = menuBackgroundCamera.GetComponent<AudioListener>();
        if (menuListener != null)
        {
            menuListener.enabled = false;
        }

        menuBackgroundCamera.gameObject.SetActive(false);
    }

    private void CopyBackgroundCameraSettings(Camera sourceCamera)
    {
        if (menuBackgroundCamera == null || sourceCamera == null) return;

        menuBackgroundCamera.CopyFrom(sourceCamera);
        menuBackgroundCamera.transform.SetPositionAndRotation(sourceCamera.transform.position, sourceCamera.transform.rotation);
        menuBackgroundCamera.tag = "Untagged";
        menuBackgroundCamera.enabled = false;
    }

    private void SetMenuCameraActive(bool active)
    {
        Camera sourceCamera = ResolveGameplayCamera();

        if (active)
        {
            EnsureMenuBackgroundCamera(sourceCamera);

            if (sourceCamera != null)
            {
                sourceCamera.enabled = false;
            }

            if (menuBackgroundCamera != null)
            {
                if (menuBackgroundCamera.gameObject != null)
                    menuBackgroundCamera.gameObject.SetActive(true);
                menuBackgroundCamera.enabled = true;
            }

            return;
        }

        if (menuBackgroundCamera != null)
        {
            AudioListener menuListener = menuBackgroundCamera.GetComponent<AudioListener>();
            if (menuListener != null)
            {
                menuListener.enabled = false;
            }

            menuBackgroundCamera.enabled = false;
            if (menuBackgroundCamera.gameObject != null)
                menuBackgroundCamera.gameObject.SetActive(false);
        }

        if (sourceCamera != null)
        {
            sourceCamera.enabled = true;
        }

    }
}
