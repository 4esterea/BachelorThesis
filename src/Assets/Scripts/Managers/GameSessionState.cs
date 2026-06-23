using UnityEngine;

public static class GameSessionState
{
    public static DifficultyLevel SelectedDifficulty { get; private set; } = DifficultyLevel.Medium;
    public static bool AutoStartOnSceneLoad { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForFreshPlaySession()
    {
        SelectedDifficulty = DifficultyLevel.Medium;
        AutoStartOnSceneLoad = false;
    }

    public static void PrepareForRun(DifficultyLevel difficulty)
    {
        SelectedDifficulty = difficulty;
        AutoStartOnSceneLoad = true;
    }

    public static void PrepareForMainMenu()
    {
        AutoStartOnSceneLoad = false;
    }
}
