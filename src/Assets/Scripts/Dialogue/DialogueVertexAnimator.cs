using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

public class DialogueVertexAnimator {
    public bool textAnimating = false;
    private bool stopAnimating = false;

    private readonly TMP_Text textBox;
    private readonly TMP_Text characterNameTextBox;
    private readonly float textAnimationScale;
    public DialogueVertexAnimator(TMP_Text _textBox, TMP_Text _characterNameTextBox) {
        textBox = _textBox;
        characterNameTextBox = _characterNameTextBox;
        textAnimationScale = textBox.fontSize;
    }

    private static readonly Color32 clear = new Color32(0, 0, 0, 0);
    private const float CHAR_ANIM_TIME = 0.05f;
    private const float SHAKE_MAGNITUDE = 50f; // How much the letter shakes
    private const float SHAKE_DAMPING = 5f; // How quickly the shake settles
    private static readonly Vector3 vecZero = Vector3.zero;
    public IEnumerator AnimateTextIn(List<DialogueCommand> commands, string processedMessage, Action onFinish) {
        Reset();
        textAnimating = true;
        stopAnimating = false;

        float secondsPerCharacter = 1f / 30f;
        float skipSpeedSecondsPerCharacter = 1f / 100f;
        float timeOfLastCharacter = 0;
        bool playedSoundForCurrentWord = false; // Track if we've played sound for current word
        
        TextAnimInfo[] textAnimInfo = SeparateOutTextAnimInfo(commands);
        TMP_TextInfo textInfo = textBox.textInfo;

        // Clear the mesh completely
        textBox.text = "";
        textBox.ForceMeshUpdate();

        // Now set the actual text
        textBox.text = processedMessage;
        textBox.ForceMeshUpdate();

        TMP_MeshInfo[] cachedMeshInfo = textInfo.CopyMeshInfoVertexData();
        Color32[][] originalColors = new Color32[textInfo.meshInfo.Length][];
        for (int i = 0; i < originalColors.Length; i++) {
            Color32[] theColors = textInfo.meshInfo[i].colors32;
            originalColors[i] = new Color32[theColors.Length];
            Array.Copy(theColors, originalColors[i], theColors.Length);
        }

        int charCount = textInfo.characterCount;
        float[] charAnimStartTimes = new float[charCount];
        for (int i = 0; i < charCount; i++) {
            charAnimStartTimes[i] = -1; // Reset all character animation times
        }

        int visableCharacterIndex = 0;
        while (true) {
            // Check DialogueManager state to determine typing speed
            float currentSecondsPerCharacter = DialogueManager.IsMessageInProgress ?
                secondsPerCharacter : skipSpeedSecondsPerCharacter;

            if (stopAnimating) {
                for (int i = visableCharacterIndex; i < charCount; i++) {
                    charAnimStartTimes[i] = Time.unscaledTime;
                }
                visableCharacterIndex = charCount;
                FinishAnimating(onFinish);
            }
            if (ShouldShowNextCharacter(currentSecondsPerCharacter, timeOfLastCharacter)) {
                if (visableCharacterIndex <= charCount) {
                    ExecuteCommandsForCurrentIndex(commands, visableCharacterIndex, ref secondsPerCharacter, ref timeOfLastCharacter);
                    if (visableCharacterIndex < charCount && ShouldShowNextCharacter(currentSecondsPerCharacter, timeOfLastCharacter)) {
                        charAnimStartTimes[visableCharacterIndex] = Time.unscaledTime;
                        
                        // Play sound at start of word or after punctuation
                        if (DialogueManager.IsMessageInProgress) {
                            char currentChar = processedMessage[visableCharacterIndex];
                            bool isFirstCharacter = visableCharacterIndex == 0;
                            bool isStartOfWord = isFirstCharacter || 
                                               (visableCharacterIndex > 0 && 
                                                (char.IsWhiteSpace(processedMessage[visableCharacterIndex - 1]) || 
                                                 IsPunctuation(processedMessage[visableCharacterIndex - 1])));
                            
                            if (isStartOfWord && !playedSoundForCurrentWord) {
                                if (IsCharacterAnimated(textAnimInfo, visableCharacterIndex, TextAnimationType.shake))
                                {
                                    DialogueManager.SayAngryLetter();
                                }
                                else
                                {
                                    DialogueManager.SayWord();
                                }
                                playedSoundForCurrentWord = true;
                            }
                            else if (char.IsWhiteSpace(currentChar) || IsPunctuation(currentChar)) {
                                // Reset for next word
                                playedSoundForCurrentWord = false;
                            }
                        }
                        
                        visableCharacterIndex++;
                        timeOfLastCharacter = Time.unscaledTime;
                        if (visableCharacterIndex == charCount) {
                            FinishAnimating(onFinish);
                        }
                    }
                }
            }
            for (int j = 0; j < charCount; j++) {
                TMP_CharacterInfo charInfo = textInfo.characterInfo[j];
                if (charInfo.isVisible) //Invisible characters have a vertexIndex of 0 because they have no vertices and so they should be ignored to avoid messing up the first character in the string whic also has a vertexIndex of 0
                {
                    int vertexIndex = charInfo.vertexIndex;
                    int materialIndex = charInfo.materialReferenceIndex;
                    Color32[] destinationColors = textInfo.meshInfo[materialIndex].colors32;
                    Color32 theColor = j < visableCharacterIndex ? originalColors[materialIndex][vertexIndex] : clear;
                    destinationColors[vertexIndex + 0] = theColor;
                    destinationColors[vertexIndex + 1] = theColor;
                    destinationColors[vertexIndex + 2] = theColor;
                    destinationColors[vertexIndex + 3] = theColor;

                    Vector3[] sourceVertices = cachedMeshInfo[materialIndex].vertices;
                    Vector3[] destinationVertices = textInfo.meshInfo[materialIndex].vertices;


// In AnimateTextIn method, replace the current animation code with:
                    float charSize = 0;
                    float shakeAmount = 0;
                    float charAnimStartTime = charAnimStartTimes[j];
                    if (charAnimStartTime >= 0) {
                        float timeSinceAnimStart = Time.unscaledTime - charAnimStartTime;
                        charSize = Mathf.Min(1, timeSinceAnimStart / CHAR_ANIM_TIME);
    
                        // Shake that decreases over time
                        if (timeSinceAnimStart < CHAR_ANIM_TIME * 2) {
                            shakeAmount = SHAKE_MAGNITUDE * (1 - timeSinceAnimStart / (CHAR_ANIM_TIME * 2));
                        }
                    }

                    Vector3 animPosAdjustment = GetAnimPosAdjustment(textAnimInfo, j, textBox.fontSize, Time.unscaledTime);
                    Vector3 offset = (sourceVertices[vertexIndex + 0] + sourceVertices[vertexIndex + 2]) / 2;

// Add random shake offset that decreases over time
                    Vector3 shakeOffset = Vector3.zero;
                    if (shakeAmount > 0) {
                        shakeOffset = new Vector3(
                            (Mathf.PerlinNoise(j * 0.1f, Time.unscaledTime * 10) - 0.5f) * shakeAmount,
                            (Mathf.PerlinNoise(j * 0.1f + 100, Time.unscaledTime * 10) - 0.5f) * shakeAmount,
                            0
                        );
                    }

// Apply both scaling and shaking in the same animation
                    destinationVertices[vertexIndex + 0] = ((sourceVertices[vertexIndex + 0] - offset) * charSize) + offset + animPosAdjustment + shakeOffset;
                    destinationVertices[vertexIndex + 1] = ((sourceVertices[vertexIndex + 1] - offset) * charSize) + offset + animPosAdjustment + shakeOffset;
                    destinationVertices[vertexIndex + 2] = ((sourceVertices[vertexIndex + 2] - offset) * charSize) + offset + animPosAdjustment + shakeOffset;
                    destinationVertices[vertexIndex + 3] = ((sourceVertices[vertexIndex + 3] - offset) * charSize) + offset + animPosAdjustment + shakeOffset;
                }
            }
            textBox.UpdateVertexData(TMP_VertexDataUpdateFlags.Colors32);
            for (int i = 0; i < textInfo.meshInfo.Length; i++) {
                TMP_MeshInfo theInfo = textInfo.meshInfo[i];
                theInfo.mesh.vertices = theInfo.vertices;
                textBox.UpdateGeometry(theInfo.mesh, i);
            }
            yield return null;
        }
    }
    
    public IEnumerator AnimateTextStatic(string text, TextAnimationType animationType = TextAnimationType.none) 
    {
        characterNameTextBox.text = text;
        characterNameTextBox.ForceMeshUpdate();
        
        TMP_TextInfo textInfo = characterNameTextBox.textInfo;
        TMP_MeshInfo[] cachedMeshInfo = textInfo.CopyMeshInfoVertexData();
        int charCount = textInfo.characterCount;
        
        // Create a simple animation info that applies to all characters
        TextAnimInfo[] textAnimInfo = new TextAnimInfo[] {
            new TextAnimInfo {
                startIndex = 0,
                endIndex = charCount,
                type = animationType
            }
        };
        
        // Animation loop
        while (true) {
            for (int j = 0; j < charCount; j++) {
                TMP_CharacterInfo charInfo = textInfo.characterInfo[j];
                if (charInfo.isVisible) {
                    int vertexIndex = charInfo.vertexIndex;
                    int materialIndex = charInfo.materialReferenceIndex;
                    
                    Vector3[] sourceVertices = cachedMeshInfo[materialIndex].vertices;
                    Vector3[] destinationVertices = textInfo.meshInfo[materialIndex].vertices;
                    
                    // Only apply position adjustment based on animation type
                    Vector3 animPosAdjustment = GetAnimPosAdjustment(textAnimInfo, j, characterNameTextBox.fontSize, Time.unscaledTime);
                    
                    destinationVertices[vertexIndex + 0] = sourceVertices[vertexIndex + 0] + animPosAdjustment;
                    destinationVertices[vertexIndex + 1] = sourceVertices[vertexIndex + 1] + animPosAdjustment;
                    destinationVertices[vertexIndex + 2] = sourceVertices[vertexIndex + 2] + animPosAdjustment;
                    destinationVertices[vertexIndex + 3] = sourceVertices[vertexIndex + 3] + animPosAdjustment;
                }
            }
            
            // Update the mesh vertices
            for (int i = 0; i < textInfo.meshInfo.Length; i++) {
                TMP_MeshInfo theInfo = textInfo.meshInfo[i];
                theInfo.mesh.vertices = theInfo.vertices;
                characterNameTextBox.UpdateGeometry(theInfo.mesh, i);
            }
            
            yield return null;
        }
    }

    private bool IsCharacterAnimated(TextAnimInfo[] animInfo, int charIndex, TextAnimationType type)
    {
        foreach (var info in animInfo)
        {
            if (charIndex >= info.startIndex && charIndex < info.endIndex && info.type == type)
            {
                return true;
            }
        }
        return false;
    }

    private void ExecuteCommandsForCurrentIndex(List<DialogueCommand> commands, int visableCharacterIndex, ref float secondsPerCharacter, ref float timeOfLastCharacter) {
        for (int i = 0; i < commands.Count; i++) {
            DialogueCommand command = commands[i];
            if (command.position == visableCharacterIndex) {
                switch (command.type) {
                    case DialogueCommandType.Pause:
                        timeOfLastCharacter = Time.unscaledTime + command.floatValue;
                        break;
                    case DialogueCommandType.TextSpeedChange:
                        secondsPerCharacter = 1f / command.floatValue;
                        break;
                }
                commands.RemoveAt(i);
                i--;
            }
        }
    }

    private void FinishAnimating(Action onFinish) {
        textAnimating = false;
        stopAnimating = false;
        onFinish?.Invoke();
    }

    private const float NOISE_MAGNITUDE_ADJUSTMENT = 0.08f;
    private const float NOISE_FREQUENCY_ADJUSTMENT = 15f;
    private const float WAVE_MAGNITUDE_ADJUSTMENT = 0.06f;
    private Vector3 GetAnimPosAdjustment(TextAnimInfo[] textAnimInfo, int charIndex, float fontSize, float time) {
        float x = 0;
        float y = 0;
        for (int i = 0; i < textAnimInfo.Length; i++) {
            TextAnimInfo info = textAnimInfo[i];
            if (charIndex >= info.startIndex && charIndex < info.endIndex) {
                if (info.type == TextAnimationType.shake) {
                    float scaleAdjust = fontSize * NOISE_MAGNITUDE_ADJUSTMENT;
                    x += (Mathf.PerlinNoise((charIndex + time) * NOISE_FREQUENCY_ADJUSTMENT, 0) - 0.5f) * scaleAdjust;
                    y += (Mathf.PerlinNoise((charIndex + time) * NOISE_FREQUENCY_ADJUSTMENT, 1000) - 0.5f) * scaleAdjust;
                } else if (info.type == TextAnimationType.wave) {
                    y += Mathf.Sin((charIndex * 1.5f) + (time * 6)) * fontSize * WAVE_MAGNITUDE_ADJUSTMENT;
                }
            }
        }
        return new Vector3(x, y, 0);
    }

    private static bool ShouldShowNextCharacter(float secondsPerCharacter, float timeOfLastCharacter) {
        return (Time.unscaledTime - timeOfLastCharacter) > secondsPerCharacter;
    }
    public void SkipToEndOfCurrentMessage() {
        if (textAnimating) {
            stopAnimating = true;
        }
    }

    private float timeUntilNextDialogueSound = 0;
    private float lastDialogueSound = 0;
    private void PlayDialogueSound(AudioClip voice_sound) {
        if (Time.unscaledTime - lastDialogueSound > timeUntilNextDialogueSound) {
            timeUntilNextDialogueSound = UnityEngine.Random.Range(0.02f, 0.08f);
            lastDialogueSound = Time.unscaledTime;
            // audioSourceGroup.PlayFromNextSource(voice_sound); //Use Multiple Audio Sources to allow playing multiple sounds at once
        }
    }

    private TextAnimInfo[] SeparateOutTextAnimInfo(List<DialogueCommand> commands) {
        List<TextAnimInfo> tempResult = new List<TextAnimInfo>();
        List<DialogueCommand> animStartCommands = new List<DialogueCommand>();
        List<DialogueCommand> animEndCommands = new List<DialogueCommand>();
        for (int i = 0; i < commands.Count; i++) {
            DialogueCommand command = commands[i];
            if (command.type == DialogueCommandType.AnimStart) {
                animStartCommands.Add(command);
                commands.RemoveAt(i);
                i--;
            } else if (command.type == DialogueCommandType.AnimEnd) {
                animEndCommands.Add(command);
                commands.RemoveAt(i);
                i--;
            }
        }
        if (animStartCommands.Count != animEndCommands.Count) {
            DLog.LogError("Unequal number of start and end animation commands. Start Commands: " + animStartCommands.Count + " End Commands: " + animEndCommands.Count);
        } else {
            for (int i = 0; i < animStartCommands.Count; i++) {
                DialogueCommand startCommand = animStartCommands[i];
                DialogueCommand endCommand = animEndCommands[i];
                tempResult.Add(new TextAnimInfo {
                    startIndex = startCommand.position,
                    endIndex = endCommand.position,
                    type = startCommand.textAnimValue
                });
            }
        }
        return tempResult.ToArray();
    }
    
    public void Reset()
    {
        textAnimating = false;
        stopAnimating = false;

        // Force clear the text
        textBox.text = "";
        textBox.ForceMeshUpdate();
    
        // Reset all vertices to zero position
        TMP_TextInfo textInfo = textBox.textInfo;
        for (int i = 0; i < textInfo.meshInfo.Length; i++)
        {
            TMP_MeshInfo meshInfo = textInfo.meshInfo[i];
            if (meshInfo.vertices != null)
            {
                for (int j = 0; j < meshInfo.vertices.Length; j++)
                {
                    meshInfo.vertices[j] = vecZero;
                }
                textInfo.meshInfo[i].mesh.vertices = meshInfo.vertices;
                textBox.UpdateGeometry(meshInfo.mesh, i);
            }
        }
    
        // Reset colors to clear
        for (int i = 0; i < textInfo.characterCount; i++)
        {
            TMP_CharacterInfo charInfo = textInfo.characterInfo[i];
            if (charInfo.isVisible)
            {
                int vertexIndex = charInfo.vertexIndex;
                int materialIndex = charInfo.materialReferenceIndex;
                Color32[] colors = textInfo.meshInfo[materialIndex].colors32;
            
                if (colors != null && vertexIndex < colors.Length)
                {
                    colors[vertexIndex + 0] = clear;
                    colors[vertexIndex + 1] = clear;
                    colors[vertexIndex + 2] = clear;
                    colors[vertexIndex + 3] = clear;
                }
            }
        }
    
        textBox.UpdateVertexData(TMP_VertexDataUpdateFlags.All);
    }
    
    private bool IsPunctuation(char c)
    {
        // Common punctuation marks
        return c == '.' || c == ',' || c == '!' || c == '?' || 
               c == ':' || c == ';' || c == '-' || c == '(' || 
               c == ')' || c == '"' || c == '\'' || c == '/';
    }
}

public struct TextAnimInfo {
    public int startIndex;
    public int endIndex;
    public TextAnimationType type;
}
