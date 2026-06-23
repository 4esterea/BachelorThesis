using UnityEngine;

public class FurnitureGrabber : MonoBehaviour
{
    [Header("Grab Settings")]
    [SerializeField] private float maxGrabDistance = 5f;
    [SerializeField] private float holdDistance = 2f; // default hold distance after grab
    [SerializeField] private float minHoldDistance = 0.5f; // minimum hold distance allowed
    [SerializeField] private float scrollSensitivity = 1.0f; // how much distance changes per scroll tick
    [SerializeField] private float stiffness = 150f; // spring force coefficient
    [SerializeField] private float damping = 40f; // damping applied to reduce oscillation
    [SerializeField] private float maxForce = 2000f; // clamp force
    [SerializeField] private float grabAngularDamping = 5f; // torque to stabilize rotation
    [SerializeField] private LayerMask furnitureLayerMask;

    private ServiceLocator _serviceLocator;
    private Eyes _eyes;
    
    public static event System.Action<bool, Vector3, Vector3> OnGrabUpdate;
    public float MaxGrabDistance => maxGrabDistance;

    private Rigidbody grabbedRb;
    private Vector3 grabbedLocalPoint; // local point on rb where we grabbed
    private Vector3 grabbedWorldPoint; // initial world point
    private float grabbedDistance;
    private bool isGrabbing;

    private void Awake()
    {
        _serviceLocator = GetComponentInParent<ServiceLocator>();
        _serviceLocator.OnServiceLocatorInitialized += Initialize;
    }

    private void Initialize()
    {
        _eyes = _serviceLocator.GetEyes();
        if (_eyes == null)
        {
        }
        if (furnitureLayerMask == 0)
        {
            // Set default to layer named "Furniture" if exists
            int layer = LayerMask.NameToLayer("Furniture");
            if (layer >= 0) furnitureLayerMask = 1 << layer;
        }
    }

    private void Update()
    {
        
        // Allow mouse wheel to adjust hold distance while grabbing
        if (isGrabbing)
        {
            float scroll = InputHandler.GetMouseScrollDelta();
            if (Mathf.Abs(scroll) > 0.0001f)
            {
                float old = holdDistance;
                // Map scroll delta to distance change, positive scroll increases distance
                holdDistance = Mathf.Clamp(holdDistance + scroll * scrollSensitivity, minHoldDistance, maxGrabDistance);
            }
        }

        // detect release
        if (isGrabbing && !InputHandler.IsLeftMouseButtonHeld())
        {
            Release();
        }
    }
    
    private void FixedUpdate()
    {
        // use FixedUpdate for physics
        if (isGrabbing && grabbedRb != null && _eyes != null)
        {
            MoveGrabbedObject();
        }
    }

    public bool IsGrabbing => isGrabbing;

    public void StartGrab(Rigidbody rb, Vector3 hitPoint)
    {
        grabbedRb = rb;
        // point relative to rb
        grabbedLocalPoint = rb.transform.InverseTransformPoint(hitPoint);
        grabbedWorldPoint = hitPoint;
        grabbedDistance = Vector3.Distance(_eyes.transform.position, hitPoint);
        // clamp hold distance
        holdDistance = Mathf.Clamp(grabbedDistance, minHoldDistance, maxGrabDistance);
        isGrabbing = true;

        // make sure rigidbody is dynamic but with interpolation
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        rb.maxAngularVelocity = 1000f;
        rb.angularDamping = 5f;
        // optional: freeze some rotation axis by constraints, user may want to rotate furniture though.

    }

    private void MoveGrabbedObject()
    {
        if (grabbedRb == null || _eyes == null) return;

        // compute target point along eye forward
        Vector3 target = _eyes.transform.position + _eyes.transform.forward * holdDistance;

        // compute world point where we grabbed relative to rb
        Vector3 worldGrabPoint = grabbedRb.transform.TransformPoint(grabbedLocalPoint);

        // compute spring force to move to target
        Vector3 toTarget = target - worldGrabPoint;
        Vector3 velocityAtPoint = grabbedRb.GetPointVelocity(worldGrabPoint);

        Vector3 force = toTarget * stiffness - velocityAtPoint * damping;
        // clamp
        if (force.magnitude > maxForce) force = force.normalized * maxForce;

        grabbedRb.AddForceAtPosition(force, worldGrabPoint, ForceMode.Force);

        // small torque to stabilize rotation alignment with camera forward 
        Quaternion targetRot = Quaternion.LookRotation(_eyes.transform.forward, Vector3.up);
        Quaternion deltaRot = targetRot * Quaternion.Inverse(grabbedRb.rotation);
        Vector3 torque = new Vector3(deltaRot.x, deltaRot.y, deltaRot.z) * grabAngularDamping * 10f;
        grabbedRb.AddTorque(torque, ForceMode.Force);
        
        // Update grab line
        Vector3 eyeCenter = _eyes.transform.position + _eyes.transform.forward * 0.5f;
        OnGrabUpdate?.Invoke(true, worldGrabPoint, eyeCenter);
    }

    private void Release()
    {
        if (!isGrabbing) return;
        if (grabbedRb != null)
        {
            // restore default physics params if necessary
            grabbedRb.angularDamping = 0.05f;
        }
        grabbedRb = null;
        isGrabbing = false;
        OnGrabUpdate?.Invoke(false, Vector3.zero, Vector3.zero);
    }

    private void OnDisable()
    {
        Release();
        OnGrabUpdate?.Invoke(false, Vector3.zero, Vector3.zero);
        OnGrabUpdate = null;
    }

    // Clears all static events
    public static void ResetStaticEvents()
    {
        OnGrabUpdate = null;
    }

    private void OnDrawGizmos()
    {
        if (isGrabbing && grabbedRb != null)
        {
            Gizmos.color = Color.yellow;
            Vector3 worldPoint = grabbedRb.transform.TransformPoint(grabbedLocalPoint);
            Gizmos.DrawSphere(worldPoint, 0.05f);
            Gizmos.DrawLine(_eyes.transform.position, worldPoint);
        }
    }
}
