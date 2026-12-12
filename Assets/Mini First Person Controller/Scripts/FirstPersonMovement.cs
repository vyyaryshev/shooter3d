using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(Rigidbody))]
public class FirstPersonMovement : MonoBehaviour
{
    public float speed = 5f;

    [Header("Running")]
    public bool canRun = true;
    public bool IsRunning { get; private set; }
    public float runSpeed = 9f;
    public Key runningKey = Key.LeftShift;

    [Header("Jump")]
    [Tooltip("Full jump height in metres, independent of Rigidbody mass.")]
    [SerializeField, Min(0.1f)] private float jumpHeight = 1.8f;
    public Key jumpKey = Key.Space;
    [SerializeField, Min(0f)] private float coyoteTime = 0.12f;
    [SerializeField, Min(0f)] private float jumpBufferTime = 0.12f;
    [SerializeField, Min(1f)] private float fallingGravityMultiplier = 1.8f;
    [SerializeField, Min(1f)] private float releasedJumpGravityMultiplier = 2f;

    [Header("Dodge")]
    [SerializeField] private Key dodgeKey = Key.LeftCtrl;
    [SerializeField, Min(0.1f)] private float dodgeDistance = 3f;
    [SerializeField, Min(0.05f)] private float dodgeDuration = 0.2f;
    [SerializeField, Min(0f)] private float dodgeCooldown = 1f;
    [SerializeField] private bool dodgeOnlyOnGround = true;
    public bool IsDodging => dodgeTimeRemaining > 0f;

    [Header("Wall Run")]
    [SerializeField] private bool canWallRun = true;
    [SerializeField] private LayerMask wallMask = ~0;
    [SerializeField, Min(0.1f)] private float wallCheckDistance = 1.1f;
    [SerializeField, Min(0.1f)] private float wallRunSpeed = 8f;
    [SerializeField, Min(0.1f)] private float wallRunDuration = 1.5f;
    [SerializeField, Range(0f, 1f)] private float wallGravityScale = 0.2f;
    [SerializeField, Min(0f)] private float wallMaxFallSpeed = 2f;
    [SerializeField, Min(0f)] private float wallStickSpeed = 1.5f;
    [SerializeField, Min(0f)] private float wallRunCooldown = 0.4f;
    [SerializeField, Min(0f)] private float wallJumpAwaySpeed = 6f;
    [SerializeField, Min(0f)] private float wallJumpUpSpeed = 7f;
    public bool IsWallRunning { get; private set; }

    [Header("Ground Check")]
    public float groundCheckDistance = 1.2f;
    public float maxGroundAngle = 45f;
    public LayerMask groundMask = ~0;

    private Rigidbody rigidbody;
    private bool isGrounded;
    private bool dodgeRequested;
    private Vector3 dodgeDirection;
    private float dodgeTimeRemaining;
    private float nextDodgeTime;
    private Collider movementCollider;
    private readonly RaycastHit[] wallHits = new RaycastHit[16];
    private readonly RaycastHit[] groundHits = new RaycastHit[16];
    private float jumpBufferRemaining, coyoteRemaining;
    private bool jumpRequested;
    private bool wallRunNeedsRelease;
    private float wallRunRemaining;
    private float nextWallRunTime;
    private float wallJumpControlUntil;
    private Vector3 wallJumpHorizontalVelocity;
    private Vector3 lastWallNormal;
    private Vector3 lastWallDirection;
    private float wallJumpAllowedUntil = -1f;
    private bool wallJumpAvailable;

    public List<Func<float>> speedOverrides = new List<Func<float>>();

    private void Awake()
    {
        rigidbody = GetComponent<Rigidbody>();
        movementCollider = GetComponent<Collider>();
    }

    private void Update()
    {
        if (Keyboard.current == null || Time.timeScale <= 0f || Cursor.lockState != CursorLockMode.Locked)
            return;
        jumpRequested |= Keyboard.current[jumpKey].wasPressedThisFrame;
        if (!Keyboard.current[jumpKey].isPressed)
            wallRunNeedsRelease = false;
        if (dodgeRequested || IsDodging || Time.time < nextDodgeTime)
            return;
        if (Keyboard.current[dodgeKey].wasPressedThisFrame
            || (dodgeKey == Key.LeftCtrl && Keyboard.current.rightCtrlKey.wasPressedThisFrame))
        {
            Vector2 input = ReadMoveInput();
            Vector3 direction = transform.TransformDirection(new Vector3(input.x, 0f, input.y));
            direction = Vector3.ProjectOnPlane(direction, Vector3.up);
            dodgeDirection = direction.sqrMagnitude > 0.001f ? direction.normalized
                : Vector3.ProjectOnPlane(-transform.forward, Vector3.up).normalized;
            dodgeRequested = true;
        }
    }

    private void FixedUpdate()
    {
        if (Keyboard.current == null)
            return;

        CheckGround();
        bool jumpPressed = jumpRequested;
        jumpRequested = false;
        jumpBufferRemaining = jumpPressed ? jumpBufferTime : Mathf.Max(0f, jumpBufferRemaining - Time.fixedDeltaTime);
        coyoteRemaining = isGrounded ? coyoteTime : Mathf.Max(0f, coyoteRemaining - Time.fixedDeltaTime);
        if (isGrounded)
        {
            wallRunNeedsRelease = false;
            wallJumpAllowedUntil = -1f;
            wallJumpAvailable = false;
        }

        if (dodgeRequested)
        {
            dodgeRequested = false;
            if (!IsDodging && Time.time >= nextDodgeTime && (!dodgeOnlyOnGround || isGrounded))
            {
                dodgeTimeRemaining = dodgeDuration;
                nextDodgeTime = Time.time + dodgeCooldown;
            }
        }
        if (IsDodging)
        {
            EndWallRun();
            IsRunning = false;
            float stepTime = Mathf.Min(dodgeTimeRemaining, Time.fixedDeltaTime);
            float distance = dodgeDistance / dodgeDuration * stepTime;
            // Check the Rigidbody's shape before each step to avoid dashing through a wall.
            if (rigidbody.SweepTest(dodgeDirection, out RaycastHit obstacle, distance + 0.05f, QueryTriggerInteraction.Ignore))
            {
                distance = Mathf.Max(0f, obstacle.distance - 0.05f);
                dodgeTimeRemaining = 0f;
            }
            else
                dodgeTimeRemaining = Mathf.Max(0f, dodgeTimeRemaining - Time.fixedDeltaTime);
            Vector3 velocity = dodgeDirection * (distance / Time.fixedDeltaTime);
            velocity.y = rigidbody.linearVelocity.y;
            rigidbody.linearVelocity = velocity;
            return;
        }

        // Preserve the push away from the wall briefly instead of replacing it with walking input.
        if (Time.time < wallJumpControlUntil && (!isGrounded || rigidbody.linearVelocity.y > 0f))
        {
            IsRunning = false;
            rigidbody.linearVelocity = new Vector3(wallJumpHorizontalVelocity.x,
                rigidbody.linearVelocity.y, wallJumpHorizontalVelocity.z);
            return;
        }
        if (TryWallRun(jumpPressed))
            return;

        // Бег
        IsRunning = canRun && Keyboard.current[runningKey].isPressed;

        float targetMovingSpeed = IsRunning ? runSpeed : speed;

        if (speedOverrides.Count > 0)
            targetMovingSpeed = speedOverrides[speedOverrides.Count - 1]();

        // Ввод движения
        Vector2 targetVelocity = ReadMoveInput() * targetMovingSpeed;

        Vector3 worldVelocity = transform.rotation * new Vector3(
            targetVelocity.x,
            rigidbody.linearVelocity.y,
            targetVelocity.y
        );

        rigidbody.linearVelocity = worldVelocity;

        // Прыжок
        TryGroundJump();
        if (!isGrounded && rigidbody.useGravity)
        {
            float multiplier = rigidbody.linearVelocity.y < 0f ? fallingGravityMultiplier
                : !Keyboard.current[jumpKey].isPressed ? releasedJumpGravityMultiplier : 1f;
            rigidbody.AddForce(Physics.gravity * (multiplier - 1f), ForceMode.Acceleration);
        }
    }

    private bool TryGroundJump()
    {
        if (jumpBufferRemaining <= 0f || coyoteRemaining <= 0f) return false;
        Vector3 velocity = rigidbody.linearVelocity;
        velocity.y = Mathf.Sqrt(2f * Mathf.Abs(Physics.gravity.y) * jumpHeight);
        rigidbody.linearVelocity = velocity;
        jumpBufferRemaining = coyoteRemaining = 0f; isGrounded = false;
        return true;
    }

    private bool TryWallRun(bool jumpPressed)
    {
        // Releasing Space ends the run, but the jump remains available beside the wall.
        bool canJumpFromWall = false;
        if (canWallRun && !isGrounded && jumpPressed && wallJumpAvailable && !wallRunNeedsRelease)
        {
            if (FindWall(out RaycastHit jumpWall))
            {
                lastWallNormal = jumpWall.normal;
                canJumpFromWall = true;
            }
            else
                canJumpFromWall = Time.time <= wallJumpAllowedUntil;
        }
        if (canJumpFromWall)
        {
            Vector3 alongWall = Vector3.ProjectOnPlane(lastWallDirection, lastWallNormal).normalized;
            wallJumpHorizontalVelocity = lastWallNormal * wallJumpAwaySpeed + alongWall * (wallRunSpeed * 0.5f);
            wallJumpHorizontalVelocity.y = 0f;
            rigidbody.linearVelocity = wallJumpHorizontalVelocity + Vector3.up * wallJumpUpSpeed;
            wallJumpControlUntil = Time.time + 0.2f;
            wallRunNeedsRelease = true;
            wallJumpAllowedUntil = -1f;
            wallJumpAvailable = false;
            EndWallRun();
            IsRunning = false;
            return true;
        }
        if (!canWallRun || isGrounded || wallRunNeedsRelease || Time.time < nextWallRunTime
            || Cursor.lockState != CursorLockMode.Locked || !Keyboard.current[jumpKey].isPressed
            || ReadMoveInput().y <= 0f || !FindWall(out RaycastHit wall))
        {
            EndWallRun();
            return false;
        }

        Vector3 along = Vector3.ProjectOnPlane(transform.forward, wall.normal);
        along.y = 0f;
        // Facing straight into a wall is not running along it.
        if (along.sqrMagnitude < 0.1f)
        {
            EndWallRun();
            return false;
        }
        along.Normalize();

        if (!IsWallRunning)
        {
            IsWallRunning = true;
            wallRunRemaining = wallRunDuration;
        }
        wallRunRemaining -= Time.fixedDeltaTime;
        if (wallRunRemaining <= 0f)
        {
            wallRunNeedsRelease = true;
            EndWallRun();
            return false;
        }

        Vector3 velocity = along * wallRunSpeed - wall.normal * wallStickSpeed;
        lastWallNormal = wall.normal;
        wallJumpAvailable = true;
        lastWallDirection = along;
        wallJumpAllowedUntil = Time.time + 0.15f;
        velocity.y = Mathf.Max(rigidbody.linearVelocity.y, -wallMaxFallSpeed);
        rigidbody.linearVelocity = velocity;
        // Keep normal Rigidbody gravity enabled so ending the run needs no gravity reset.
        if (rigidbody.useGravity)
            rigidbody.AddForce(-Physics.gravity * (1f - wallGravityScale), ForceMode.Acceleration);
        IsRunning = true;
        return true;
    }

    private bool FindWall(out RaycastHit nearest)
    {
        nearest = default;
        float distance = float.PositiveInfinity;
        Vector3 origin = movementCollider != null ? movementCollider.bounds.center : transform.position;
        for (int side = -1; side <= 1; side += 2)
        {
            int count = Physics.SphereCastNonAlloc(origin, 0.15f, transform.right * side,
                wallHits, wallCheckDistance, wallMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = wallHits[i];
                if (hit.transform.IsChildOf(transform) || hit.distance >= distance
                    || Mathf.Abs(Vector3.Dot(hit.normal, Vector3.up)) > 0.2f
                    || (hit.rigidbody != null && !hit.rigidbody.isKinematic)
                    || hit.collider.GetComponentInParent<Health>() != null)
                    continue;
                distance = hit.distance;
                nearest = hit;
            }
        }
        return distance < float.PositiveInfinity;
    }

    private void EndWallRun()
    {
        if (!IsWallRunning)
            return;
        IsWallRunning = false;
        nextWallRunTime = Time.time + wallRunCooldown;
    }

    private Vector2 ReadMoveInput()
    {
        float x = 0f;
        float y = 0f;
        if (Keyboard.current.aKey.isPressed || Keyboard.current.leftArrowKey.isPressed) x = -1f;
        if (Keyboard.current.dKey.isPressed || Keyboard.current.rightArrowKey.isPressed) x = 1f;
        if (Keyboard.current.wKey.isPressed || Keyboard.current.upArrowKey.isPressed) y = 1f;
        if (Keyboard.current.sKey.isPressed || Keyboard.current.downArrowKey.isPressed) y = -1f;
        return new Vector2(x, y);
    }

    private void OnDisable()
    {
        EndWallRun();
        jumpRequested = false;
        jumpBufferRemaining = coyoteRemaining = 0f;
        wallJumpControlUntil = 0f;
        wallJumpAllowedUntil = -1f;
        wallJumpAvailable = false;
        dodgeRequested = false;
        if (IsDodging && rigidbody != null)
            rigidbody.linearVelocity = Vector3.up * rigidbody.linearVelocity.y;
        dodgeTimeRemaining = 0f;
    }

    private void CheckGround()
    {
        isGrounded = false;
        if (rigidbody.linearVelocity.y > 0.5f) return;
        GroundProbe(out Vector3 origin, out float radius, out float distance);
        int count = Physics.SphereCastNonAlloc(origin, radius, Vector3.down, groundHits, distance,
            groundMask, QueryTriggerInteraction.Ignore);
        float minimumUp = Mathf.Cos(maxGroundAngle * Mathf.Deg2Rad);
        for (int i = 0; i < count; i++)
        {
            RaycastHit hit = groundHits[i];
            if (hit.transform.IsChildOf(transform) || hit.rigidbody == rigidbody || hit.normal.y < minimumUp) continue;
            isGrounded = true; return;
        }
    }

    private void GroundProbe(out Vector3 origin, out float radius, out float distance)
    {
        if (movementCollider == null) movementCollider = GetComponent<Collider>();
        Bounds bounds = movementCollider != null ? movementCollider.bounds : new Bounds(transform.position, Vector3.one);
        radius = Mathf.Clamp(Mathf.Min(bounds.extents.x, bounds.extents.z) * 0.4f, 0.05f, 0.25f);
        origin = new Vector3(bounds.center.x, bounds.min.y + radius + 0.1f, bounds.center.z);
        distance = 0.1f + Mathf.Clamp(groundCheckDistance, 0.02f, 0.18f);
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = isGrounded ? Color.green : Color.red;

        GroundProbe(out Vector3 origin, out float radius, out float distance);
        Gizmos.DrawWireSphere(origin, radius);
        Gizmos.DrawLine(origin, origin + Vector3.down * distance);
        Gizmos.DrawWireSphere(origin + Vector3.down * distance, radius);
    }
}
