using UnityEngine;
using UnityEngine.AI;

[RequireComponent(typeof(NavMeshAgent))]
[RequireComponent(typeof(Rigidbody))]
[RequireComponent(typeof(CapsuleCollider))]
[RequireComponent(typeof(AudioSource))]
public class NPC : MonoBehaviour
{
    // Cached animation hashes
    private static readonly int HashLinearVelocity = Animator.StringToHash("LinearVelocity");
    [Header("Movement")]
    [SerializeField] private float rotationSpeed = 10f;

    [Header("Physics")]
    [SerializeField] private float drag = 0f;
    [SerializeField] private float angularDrag = 0.05f;

    [Header("Interaction")]
    public DialogueParameters dialogue;
    [SerializeField] private Transform head;
    [SerializeField] private float lookAtPlayerDrag = 2f;

    [Header("Animation")]
    [SerializeField] private Animator animator;
    [SerializeField] private float linearVelocityDamp = 0.08f;
    [SerializeField] private float maxLinearVelocity = 3.5f;
        
    protected NavMeshAgent _agent;
    protected Rigidbody _rb;
    protected Transform _playerTransform;
    private bool _wasInteracting = false;
    public Transform Head => head;
    public bool IsInteracting { get; set; }
    public AudioSource AudioSource { get; private set; }
    protected Animator VisualAnimator => animator;

    private static readonly bool[] _layerFurnitureRuleApplied = new bool[32];

    private void Awake()
    {
        ApplyFurnitureCollisionRule();

        _agent = GetComponent<NavMeshAgent>();
        _rb = GetComponent<Rigidbody>();
        AudioSource = GetComponent<AudioSource>();
        
        if (animator == null) animator = GetComponent<Animator>();
        // NavMesh is used only for pathfinding
        _agent.updatePosition = false;
        _agent.updateRotation = false;
        _agent.baseOffset = 0;
        
        // Physics controls movement
        _rb.constraints = RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ;
        _rb.linearDamping = drag;
        _rb.angularDamping = angularDrag;
        _rb.useGravity = true;
        _rb.mass = 1f;

        // Snap to NavMesh if spawned in the air
        if (!_agent.isOnNavMesh && NavMesh.SamplePosition(transform.position, out NavMeshHit hit, 5f, NavMesh.AllAreas))
        {
            transform.position = hit.position;
            _agent.Warp(hit.position);
        }
    }

    private void ApplyFurnitureCollisionRule()
    {
        int furnitureLayer = LayerMask.NameToLayer("Furniture");
        if (furnitureLayer < 0)
            return;

        int npcLayer = gameObject.layer;
        if (npcLayer < 0 || npcLayer >= 32)
            return;

        // Do not globally disable collisions for Default layer.
        if (npcLayer == 0)
            return;

        if (_layerFurnitureRuleApplied[npcLayer])
            return;

        Physics.IgnoreLayerCollision(npcLayer, furnitureLayer, true);
        _layerFurnitureRuleApplied[npcLayer] = true;
    }

    private void Start()
    {
        GameObject player = GameObject.FindGameObjectWithTag("Player");
        if (player != null)
        {
            _playerTransform = player.transform;
        }
    }

    protected virtual void Update()
    {
        // Sync position with agent
        if (_agent.isOnNavMesh)
        {
            _agent.nextPosition = _rb.position;
        }

        // Only set isStopped when state actually changes
        if (IsInteracting != _wasInteracting)
        {
            _wasInteracting = IsInteracting;
            _agent.isStopped = IsInteracting;
        }

        if (IsInteracting)
        {
            _rb.linearVelocity = new Vector3(0, _rb.linearVelocity.y, 0);
        }
        else
        {
            UpdateDestination();
        }

        HandleMovement();
        HandleRotation();
        UpdateAnimator();
    }

    protected virtual void UpdateDestination()
    {
        if (_playerTransform != null && _agent.isOnNavMesh)
        {
            _agent.SetDestination(_playerTransform.position);
        }
    }

    protected virtual void HandleMovement()
    {
        // Take velocity from the agent and apply it to the Rigidbody
        Vector3 agentVelocity = _agent.desiredVelocity;
        
        // Preserve Y velocity (gravity)
        _rb.linearVelocity = new Vector3(
            agentVelocity.x,
            _rb.linearVelocity.y,
            agentVelocity.z
        );
    }

    protected virtual void HandleRotation()
    {
        Vector3 targetDirection = _rb.linearVelocity;
        targetDirection.y = 0;

        if (targetDirection.sqrMagnitude > 0.01f)
        {
            Quaternion targetRotation = Quaternion.LookRotation(targetDirection.normalized);
            _rb.rotation = Quaternion.Slerp(
                _rb.rotation,
                targetRotation,
                Time.deltaTime * rotationSpeed
            );
        }
    }

    protected virtual void UpdateAnimator()
    {
        if (animator == null) return;

        float speed = new Vector3(_rb.linearVelocity.x, 0f, _rb.linearVelocity.z).magnitude;
        float normalized = maxLinearVelocity > 0f ? Mathf.Clamp01(speed / maxLinearVelocity) : 0f;
        animator.SetFloat(HashLinearVelocity, normalized, linearVelocityDamp, Time.deltaTime);
    }

    private void OnCollisionEnter(Collision collision)
    {
        if (collision.gameObject.CompareTag("Door"))
        {
            Door door = collision.gameObject.GetComponent<Door>();
            if (door != null && !door.IsOpen)
            {
                door.Toggle(gameObject);
            }
        }
    }

    protected void OverrideVisualReferences(Animator animatorOverride, Transform headOverride)
    {
        if (animatorOverride != null)
        {
            animator = animatorOverride;
        }

        if (headOverride != null)
        {
            head = headOverride;
        }
    }
}







