// Centralized cleanup for all static events, delegates, and cached state.

public static class StaticEventCleaner
{
    // Resets all known static state across the project.
    // Called by GameManager.ReloadCurrentScene() before LoadScene().
    public static void ResetAll()
    {
        DialogueManager.ResetAll();
        ScoreManager.ResetStaticEvents();

        Shooter.ResetStaticState();

        Door.ResetStaticEvents();
        DoorDetector.ResetStaticEvents();

        FurnitureGrabber.ResetStaticEvents();

        InputHandler.ResetStaticEvents();

        AudioEmitter.OnAudioEmit = null;
        TutorialUIHandler.GlobalEvent = null;
    }
}
