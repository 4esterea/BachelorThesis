using UnityEngine;

public static class DialogueManager
{
    private static NPC _interactionNpc;
    private static Interaction _playerInteraction;
    private static Eyes _playerEyes;

    private static int _index = 0;
    
    private static bool _isMessageInProgress = false;
    private static bool _canSkip = true;

    public static bool IsMessageInProgress
    {
        get => _isMessageInProgress;
        set => _isMessageInProgress = value;
    }

    public static bool IsDialogueActive => _interactionNpc != null || _isInfoBoardActive;
    
    public static NPC InteractionNpc => _interactionNpc;

    // Reset all static state. Must be called before scene reload to prevent
    // stale references from the previous session.
    public static void ResetAll()
    {
        _interactionNpc    = null;
        _playerInteraction = null;
        _playerEyes        = null;
        _index             = 0;
        _isMessageInProgress = false;
        _canSkip           = true;
        _isInfoBoardActive = false;

        if (_infoBoardDialogue != null)
        {
            Object.Destroy(_infoBoardDialogue);
            _infoBoardDialogue = null;
        }
    }

    // Start the dialogue with NPC
    // npc - NPC class that you are talking with
    // interaction - Player's interaction script
    // eyes - Player's eyes script
    public static void StartDialogue(NPC npc, Interaction interaction, Eyes eyes)
    {
        InputHandler.DisableInput();
        InputHandler.EnableInteraction();
        InputHandler.EnableJump();
        
        UIManager.Instance.HideInteractionUI(true);
        DLog.Log("Starting dialogue with " + npc.dialogue.characterName);
        UIManager.Instance.SetDialogueName(npc.dialogue.characterName);
        UIManager.Instance.SetDialogueColor(npc.dialogue.color);
        UIManager.Instance.ShowDialoguePanel(true);

        _playerInteraction = interaction;
        _interactionNpc = npc;
        _playerEyes = eyes;
        _index = 0;
        
        UIManager.Instance.StartDialogue(npc.dialogue, _index);
    }
    
    // Stop the dialogue with NPC
    private static void StopDialogue()
    {
        UIManager.Instance.HideInteractionUI(false);
        UIManager.Instance.ShowDialoguePanel(false);
        
        _index = 0;
        
        _interactionNpc.IsInteracting = false;
        _interactionNpc = null;
        _playerEyes = null;
        
        InputHandler.EnableInput();
    }
    
    // If the player presses the skip button, try to skip the dialogue.
    // Or show the next message.
    // Or stop the interaction.
    public static void TryToSkip()
    {
        if (!_canSkip)
        {
            return;
        }
        
        if (_isMessageInProgress)
        {
            _isMessageInProgress = false;
            _canSkip = false;
        }
        else if (!_isMessageInProgress && _index < _interactionNpc.dialogue.line.Length)
        { 
            UIManager.Instance.DisplayCurrentLine();
        }
        else
        {
            StopDialogue();
        }
    }
    
    // When message is finished typing out, reset the skip and message progress. Iterate the index.
    public static void EndMessage(out int newIndex)
    {
        _canSkip = true;
        _isMessageInProgress = false;
        _index++;

    
        newIndex = _index;
    }

    public static void HandleDialogueInput()
    {
        // Escape always force-closes InfoBoard (uses legacy Input because the
        // new Input System action map is disabled during dialogue)
        if (_isInfoBoardActive && Input.GetKeyDown(KeyCode.Escape))
        {
            StopInfoBoardDialogue();
            return;
        }

        if (InputHandler.IsTryingToSkip())
        {
            if (_isInfoBoardActive)
                TryToSkipInfoBoard();
            else
                TryToSkip();
        }
    }

    public static void UpdateDialogueCamera()
    {
        if (_playerEyes != null)
        {
            _playerEyes.MoveEyesTowardsInteraction();
        }
    }
    
    // Play the talk sound of the NPC. No-op when no NPC is active (e.g. InfoBoard).
    public static void SayWord()
    {
        if (_interactionNpc == null) return;
        AudioManager.Instance.PlayVoiceSound(_interactionNpc.dialogue.voice, _interactionNpc.AudioSource);
    }
    
    public static void SayAngryLetter()
    {
        if (_interactionNpc == null) return;
        AudioManager.Instance.PlayDistortedSound(_interactionNpc.dialogue.voice, _interactionNpc.AudioSource);
    }

    // InfoBoard dialogue (non-NPC)

    private static DialogueParameters _infoBoardDialogue;
    private static bool _isInfoBoardActive;

    // Start a dialogue from an InfoBoard (no NPC required).
    public static void StartInfoBoardDialogue(string title, Color color, string[] lines)
    {
        if (_isInfoBoardActive || _interactionNpc != null) return;

        InputHandler.DisableInput();
        InputHandler.ResetLookInput();
        InputHandler.EnableInteraction();
        InputHandler.EnableJump();

        UIManager.Instance.HideInteractionUI(true);

        // Create temp SO
        _infoBoardDialogue = ScriptableObject.CreateInstance<DialogueParameters>();
        _infoBoardDialogue.characterName = title;
        _infoBoardDialogue.color = color;
        _infoBoardDialogue.line = lines;

        UIManager.Instance.SetDialogueName(title);
        UIManager.Instance.SetDialogueColor(color);
        UIManager.Instance.ShowDialoguePanel(true);

        _isInfoBoardActive = true;
        _isMessageInProgress = false;
        _canSkip = true;
        _index = 0;

        UIManager.Instance.StartDialogue(_infoBoardDialogue, _index);
    }

    // Whether an info board dialogue is active.
    public static bool IsInfoBoardDialogueActive => _isInfoBoardActive;

    // Handle skip/next for info board dialogues. More permissive than NPC dialogue to avoid softlocks.
    private static void TryToSkipInfoBoard()
    {
        // Safety: if data got lost, bail out immediately
        if (_infoBoardDialogue == null || _infoBoardDialogue.line == null)
        {
            StopInfoBoardDialogue();
            return;
        }

        // Past last line -> always close
        if (_index >= _infoBoardDialogue.line.Length)
        {
            StopInfoBoardDialogue();
            return;
        }

        if (_isMessageInProgress)
        {
            // Fast-forward current line
            _isMessageInProgress = false;
        }
        else
        {
            // Show next line
            UIManager.Instance.DisplayCurrentLine();
        }
    }

    private static void StopInfoBoardDialogue()
    {
        UIManager.Instance.HideInteractionUI(false);
        UIManager.Instance.ShowDialoguePanel(false);

        _index = 0;
        _isInfoBoardActive = false;
        _canSkip = true;

        if (_infoBoardDialogue != null)
        {
            Object.Destroy(_infoBoardDialogue);
            _infoBoardDialogue = null;
        }

        InputHandler.EnableInput();
    }
}
