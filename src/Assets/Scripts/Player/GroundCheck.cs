using System;
using UnityEngine;

public class GroundCheck : MonoBehaviour
{
    [Header("Settings")]
    [SerializeField] private float radius = 10f;
    [SerializeField] private float maxDistance = 0.1f;
    [SerializeField] private float origin;
    [SerializeField] private float distanceToGround = 0.1f;
    
    [Space(10)]
    [Header("References")]
    [SerializeField] private CharacterController controller;
    
    public bool IsGrounded;
    public bool IsOnStairs;

    // Cached offset vector (avoids per-frame allocation of new Vector3)
    private Vector3 _originOffset;

    private void Awake()
    {
        _originOffset = new Vector3(0f, origin, 0f);
    }

    public bool CheckGround()
    {
        IsGrounded = false;
        
        if (Physics.SphereCast(transform.position - _originOffset, radius, Vector3.down, out RaycastHit hit, maxDistance))
        {
            IsGrounded = true;
            return IsGrounded;
        }

        return IsGrounded;
    }

    public bool CheckStairs()
    {
        if (!IsGrounded)
            return false;
        IsOnStairs = false;
        
        if (Physics.Raycast(transform.position - _originOffset, Vector3.down, out RaycastHit hit, distanceToGround))
        {
            if (hit.collider.gameObject.CompareTag("Stairs"))
            {
                IsOnStairs = true;
                return IsOnStairs;
            }
        }

        
        return IsOnStairs;
    }
    

    private void OnDrawGizmos()
    {
        Vector3 castOrigin = transform.position - _originOffset;
        // Change color based on grounded state
        Gizmos.color = IsGrounded ? Color.green : Color.red;
        Gizmos.DrawWireSphere(castOrigin, radius);

        Gizmos.color = Color.green;
        Gizmos.DrawLine(castOrigin, castOrigin + Vector3.down * distanceToGround);
    }
    
}
