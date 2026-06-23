using UnityEngine;

[CreateAssetMenu(fileName = "DialogueParameters", menuName = "Scriptable Objects/DialogueParameters")]
public class DialogueParameters : ScriptableObject
{
    public string characterName;
    public Color color;
    public AudioClip[] voice;
    [TextArea] public string[] line;
}
