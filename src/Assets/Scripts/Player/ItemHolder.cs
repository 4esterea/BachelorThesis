using System;
using System.Collections;
using UnityEngine;

[DisallowMultipleComponent]
public class ItemHolder : MonoBehaviour
{
    [Header("Follow target")]
    public Transform followTarget; 

    [Header("Offsets")]
    public Vector3 positionOffset = new Vector3(0f, -0.2f, 0.5f);
    public Vector3 rotationOffset = Vector3.zero;

    [Header("Smoothing")]
    public float positionSmoothTime = 0.06f; 
    public float rotationSmoothTime = 0.08f; 

    [Header("Swing (based on angular velocity)")]
    public float swingMultiplier = 1.0f;
    public float swingSmoothTime = 0.1f;

    [Header("Action Swing")]
    [SerializeField] private float swingDuration = 0.3f;
    [SerializeField, Range(0f, 1f)] private float swingPeakTime = 0.4f;
    [SerializeField] private Vector3 swingPositionAmplitude = Vector3.zero;
    [SerializeField] private Vector3 swingRotationAmplitude = new Vector3(60f, 0f, 0f);
    [SerializeField] private AnimationCurve swingPositionX = new AnimationCurve(
        new Keyframe(0f, 0f),
        new Keyframe(0.4f, 1f),
        new Keyframe(1f, 0f));
    [SerializeField] private AnimationCurve swingPositionY = new AnimationCurve(
        new Keyframe(0f, 0f),
        new Keyframe(0.4f, 1f),
        new Keyframe(1f, 0f));
    [SerializeField] private AnimationCurve swingPositionZ = new AnimationCurve(
        new Keyframe(0f, 0f),
        new Keyframe(0.4f, 1f),
        new Keyframe(1f, 0f));
    [SerializeField] private AnimationCurve swingRotationX = new AnimationCurve(
        new Keyframe(0f, 0f),
        new Keyframe(0.4f, 1f),
        new Keyframe(1f, 0f));
    [SerializeField] private AnimationCurve swingRotationY = new AnimationCurve(
        new Keyframe(0f, 0f),
        new Keyframe(0.4f, 1f),
        new Keyframe(1f, 0f));
    [SerializeField] private AnimationCurve swingRotationZ = new AnimationCurve(
        new Keyframe(0f, 0f),
        new Keyframe(0.4f, 1f),
        new Keyframe(1f, 0f));

    public event Action OnSwingPeak;
    public bool IsSwinging => isSwinging;

    private Quaternion prevFollowRot;
    private Vector3 prevFollowForward;
    private Vector3 prevFollowPos;
    private Vector3 motionSwingOffset;
    private Vector3 actionPositionOffset;
    private Vector3 actionRotationOffset;
    private bool isSwinging;

    private void Reset()
    {
        if (followTarget == null && Camera.main != null)
        {
            followTarget = Camera.main.transform;
        }
    }

    private void Start()
    {
        if (followTarget == null)
        {
            // Prefer the camera exposed by the player's ServiceLocator so we
            // share a single camera reference across player-scoped systems.
            ServiceLocator locator = GetComponentInParent<ServiceLocator>();
            Camera cam = locator != null ? locator.GetCamera() : null;
            if (cam == null) cam = Camera.main;
            if (cam != null) followTarget = cam.transform;
        }

        prevFollowForward = followTarget != null ? followTarget.forward : Vector3.forward;
        prevFollowPos = followTarget != null ? followTarget.position : Vector3.zero;
        prevFollowRot = followTarget != null ? followTarget.rotation : Quaternion.identity;
    }

    private void OnDisable()
    {
        StopAllCoroutines();
        actionPositionOffset = Vector3.zero;
        actionRotationOffset = Vector3.zero;
        isSwinging = false;
    }

    public void PlaySwing()
    {
        if (isSwinging)
        {
            return;
        }

        StartCoroutine(SwingCoroutine());
    }

    private void LateUpdate()
    {
        if (followTarget == null)
        {
            return;
        }

        float dt = Time.deltaTime;

        Vector3 desiredPos = followTarget.position + followTarget.TransformDirection(positionOffset + actionPositionOffset);
        float posT = 1f - Mathf.Exp(-positionSmoothTime * dt * 60f);
        transform.position = Vector3.Lerp(transform.position, desiredPos, posT);

        Vector3 currentForward = followTarget.forward;
        float deltaAngle = Quaternion.Angle(prevFollowRot, followTarget.rotation);
        Vector3 velocity = (followTarget.position - prevFollowPos) / Mathf.Max(dt, 0.0001f);
        Vector3 localVelocity = followTarget.InverseTransformDirection(velocity);

        Vector3 targetSwing = new Vector3(-localVelocity.x * 0.01f, -localVelocity.y * 0.01f, 0f);
        targetSwing.x += -Mathf.Sign(Vector3.Dot(prevFollowForward, followTarget.right)) * deltaAngle * 0.005f;
        motionSwingOffset = Vector3.Lerp(
            motionSwingOffset,
            targetSwing * swingMultiplier,
            1f - Mathf.Exp(-swingSmoothTime * dt * 60f));

        Vector3 totalRotationOffset = rotationOffset + motionSwingOffset + actionRotationOffset;
        Quaternion desiredRot = followTarget.rotation * Quaternion.Euler(totalRotationOffset);
        float rotT = 1f - Mathf.Exp(-rotationSmoothTime * dt * 60f);
        transform.rotation = Quaternion.Slerp(transform.rotation, desiredRot, rotT);

        prevFollowForward = currentForward;
        prevFollowPos = followTarget.position;
        prevFollowRot = followTarget.rotation;
    }

    private IEnumerator SwingCoroutine()
    {
        isSwinging = true;
        bool peakTriggered = false;

        float elapsed = 0f;
        float duration = Mathf.Max(0.01f, swingDuration);
        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            actionPositionOffset = EvaluatePositionOffset(t);
            actionRotationOffset = EvaluateRotationOffset(t);

            if (!peakTriggered && t >= swingPeakTime)
            {
                peakTriggered = true;
                OnSwingPeak?.Invoke();
            }

            yield return null;
        }

        if (!peakTriggered)
        {
            OnSwingPeak?.Invoke();
        }

        actionPositionOffset = Vector3.zero;
        actionRotationOffset = Vector3.zero;
        isSwinging = false;
    }

    private Vector3 EvaluatePositionOffset(float normalizedTime)
    {
        return new Vector3(
            swingPositionAmplitude.x * swingPositionX.Evaluate(normalizedTime),
            swingPositionAmplitude.y * swingPositionY.Evaluate(normalizedTime),
            swingPositionAmplitude.z * swingPositionZ.Evaluate(normalizedTime));
    }

    private Vector3 EvaluateRotationOffset(float normalizedTime)
    {
        return new Vector3(
            swingRotationAmplitude.x * swingRotationX.Evaluate(normalizedTime),
            swingRotationAmplitude.y * swingRotationY.Evaluate(normalizedTime),
            swingRotationAmplitude.z * swingRotationZ.Evaluate(normalizedTime));
    }
}
