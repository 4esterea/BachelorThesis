using UnityEngine;

// ScriptableObject defining personality traits for crowd NPCs.
[CreateAssetMenu(fileName = "CrowdPersonality", menuName = "Scriptable Objects/CrowdPersonality")]
public class CrowdPersonality : ScriptableObject
{
    [Header("Movement")]
    [Range(0.5f, 3f)]
    public float walkSpeed = 1.5f;

    [Range(2f, 7f)]
    public float runSpeed = 4.5f;

    [Header("Wandering")]
    [Range(3f, 25f)]
    public float wanderRadius = 8f;

    [Range(0f, 5f)]
    public float wanderIdleTime = 1.5f;

    [Header("Panic Response")]
    [Range(0f, 1f)]
    public float cowerChance = 0.25f;
}
