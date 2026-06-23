using UnityEngine;

public class CameraSpring : MonoBehaviour
{
    [Min(0.01f)]
    [SerializeField] private float halfLife = 0.075f;
    [SerializeField] private float frequency = 18.0f;
    [SerializeField] private float angularDisplacement = 2f;
    [SerializeField] private float linearDisplacement = 0.05f;
    
    private Vector3 _springPosition;
    private Vector3 _springVelocity;
    private ServiceLocator _serviceLocator;
    private Vector3 _cameraUp;

    private void Awake()
    {
        _serviceLocator = GetComponentInParent<ServiceLocator>();

        if (_serviceLocator != null)
            _serviceLocator.OnServiceLocatorInitialized += Initialize;
    }
    
    private void Initialize()
    {
        _springPosition = transform.position;
        _springVelocity = Vector3.zero;

        Camera resolvedCamera = _serviceLocator != null ? _serviceLocator.GetCamera() : null;
        if (resolvedCamera == null)
            resolvedCamera = GetComponentInChildren<Camera>(true);
        if (resolvedCamera == null)
            resolvedCamera = Camera.main;

        _cameraUp = resolvedCamera != null ? resolvedCamera.transform.up : transform.up;
    }
    
    public void UpdateSpring(float deltaTime)
    {
        if (_cameraUp.sqrMagnitude <= Mathf.Epsilon)
        {
            _cameraUp = transform.up;
        }

        // Store the original Y position from PlayerMovement
        float originalY = transform.localPosition.y;

        // Update spring physics (using transform.position for spring target)
        Spring(ref _springPosition, ref _springVelocity, transform.position, halfLife, frequency, deltaTime);

        // Calculate spring displacement
        var relativeSpringPosition = _springPosition - transform.position;
        var springHeight = Vector3.Dot(relativeSpringPosition, _cameraUp);
    
        // Apply angular spring effect
        transform.localEulerAngles = new Vector3(-springHeight * angularDisplacement, 0f, 0f);
    
        // Apply positional spring effect but preserve Y from PlayerMovement
        Vector3 springEffect = relativeSpringPosition * linearDisplacement;
        transform.localPosition = new Vector3(springEffect.x, originalY, springEffect.z);
    }

    // void OnDrawGizmos()
    // {
    //     Gizmos.color = Color.green;
    //     Gizmos.DrawLine(transform.position, _springPosition);
    //     Gizmos.DrawWireSphere(_springPosition, 0.1f);
    // }

    private static void Spring(ref Vector3 current, ref Vector3 velocity, Vector3 target, float halfLife,
        float frequency, float timeStep)
    {
        var dampingRatio = -Mathf.Log(0.5f) / (frequency * halfLife);
        var f = 1.0f + 2.0f * timeStep * dampingRatio * frequency;
        var oo = frequency * frequency;
        var hoo = timeStep * oo;
        var hhoo = hoo * timeStep;
        var detInv = 1.0f / (f + hhoo);
        var detX = f * current + timeStep * velocity + hhoo * target;
        var detV = velocity + hoo * (target - current);
        current = detInv * detX;
        velocity = detInv * detV;
    }
}
