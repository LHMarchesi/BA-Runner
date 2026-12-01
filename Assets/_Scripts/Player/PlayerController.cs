using System;
using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

public class PlayerController : MonoBehaviour
{
    [Header("Lane Setup")]
    [SerializeField] private Transform startPosition;
    [SerializeField] private Transform[] lanes;

    [Header("Movement")]
    [SerializeField] private float maxDistance;
    [SerializeField] private float boostForce;
    [SerializeField] private float springStrength;
    [SerializeField] private float maxReturnForce;
    [SerializeField] private float damping;
    [SerializeField] private float brakingForce;

    [Header("Audio")]
    [SerializeField] private AudioClip crashSound;
    [SerializeField] private AudioClip startSound;
    [SerializeField] private AudioClip moveLaneSound;
    [SerializeField] private AudioClip boostSound;

    [Header("References")]
    [SerializeField] private WorldSpeed WorldSpeed;
    [SerializeField] private UnityEngine.UI.Image playerImage;
    [SerializeField] private LaneSortingController laneSortingController;

    [Header("Mobile Screen Adaptation")]
    [Tooltip("When enabled, the player's starting X is anchored to a normalized camera viewport position instead of the fixed world X of StartPosition.")]
    [SerializeField] private bool anchorStartXToViewport = true;
    [Tooltip("Horizontal viewport position for the player at run start. 0 = left edge, 1 = right edge. 0.18 is a recommended starting point for BA RUNNER.")]
    [SerializeField, Range(0.05f, 0.5f)] private float normalizedStartViewportX = 0.18f;
    [Tooltip("Camera used to calculate the responsive player start position. If empty, Camera.main is used.")]
    [SerializeField] private Camera gameplayCamera;
    [Tooltip("Recalculate the responsive start anchor when the camera aspect or transform changes at runtime.")]
    [SerializeField] private bool updateAnchorWhenCameraChanges = true;

    [Header("Sprites")]
    [SerializeField] private Sprite normalCar;
    [SerializeField] private Sprite damagedCar;

    [Header("Mode")]
    [SerializeField] private bool survivalMode;

    private Vector3 targetPosition;
    private Transform gameplayRoot;
    private int currentCarPosition;
    private bool canChangeLane = true;
    private bool isAlive = true;
    public bool canCollide = true;
    private float inputX;
    private float currentVelocityX;
    private SpeedData SpeedData;
    private bool wasBoosting;
    private bool gameIsPaused;
    private float baseX;
    private float lastCameraAspect = -1f;
    private Vector3 lastCameraPosition;
    private Quaternion lastCameraRotation;

    private EventBinding<OnLevelCompletedEvent> levelResultBinding;
    private EventBinding<OnLevelStartEvent> levelStartBinding;
    private EventBinding<OnPauseEvent> pauseEventBinding;

    public event Action<PlayerController> Died;
    public bool IsAlive => isAlive;

    public void SetHorizontalInput(float value)
    {
        // A release must always be accepted, including while paused or dead.
        // Otherwise a touch held during a pause/death can leave boost input stuck.
        if (value <= 0f)
        {
            inputX = 0f;
            wasBoosting = false;
            return;
        }

        if (!isAlive || gameIsPaused)
            return;

        inputX = Mathf.Clamp(value, -1f, 1f);
    }

    public void TryChangeLane(int direction)
    {
        if (!isAlive ||
            gameIsPaused ||
            !canChangeLane ||
            direction == 0 ||
            lanes == null ||
            lanes.Length == 0)
        {
            return;
        }

        int nextLaneIndex = FindAdjacentLaneIndex(direction);
        if (nextLaneIndex < 0)
            return;

        currentCarPosition = nextLaneIndex;

        if (laneSortingController != null)
            laneSortingController.SetPlayerLane(currentCarPosition);

        Move();
    }

    private void Awake()
    {
        if (gameplayCamera == null)
            gameplayCamera = Camera.main;

        // Cache the original GameplayRoot parent so a revive can restore the player
        // after a non-Survival collision temporarily reparents it to the obstacle.
        gameplayRoot = transform.parent;

        if (laneSortingController == null)
            laneSortingController = GetComponent<LaneSortingController>();

        if (laneSortingController != null)
            laneSortingController.Initialize(lanes);
        else
            Debug.LogWarning(
                "[PlayerController] LaneSortingController is not assigned. Lane sorting will not change with player movement.",
                this);
    }

    private void OnEnable()
    {
        levelResultBinding = new EventBinding<OnLevelCompletedEvent>(OnLevelCompleted);
        EventBus<OnLevelCompletedEvent>.Register(levelResultBinding);

        levelStartBinding = new EventBinding<OnLevelStartEvent>(OnLevelStart);
        EventBus<OnLevelStartEvent>.Register(levelStartBinding);

        pauseEventBinding = new EventBinding<OnPauseEvent>(OnPauseEventTriggered);
        EventBus<OnPauseEvent>.Register(pauseEventBinding);
    }

    private void OnDisable()
    {
        EventBus<OnLevelCompletedEvent>.Deregister(levelResultBinding);
        EventBus<OnPauseEvent>.Deregister(pauseEventBinding);
        EventBus<OnLevelStartEvent>.Deregister(levelStartBinding);
    }

    private void OnLevelStart(OnLevelStartEvent e)
    {
        SpeedData = e.levelSpeedData;
    }

    private void OnLevelCompleted(OnLevelCompletedEvent e)
    {
        canCollide = false;
        inputX = 0f;
        currentVelocityX = 0f;
        wasBoosting = false;
        isAlive = false;
    }

    private void OnPauseEventTriggered(OnPauseEvent e)
    {
        gameIsPaused = e.isPaused;

        if (gameIsPaused)
        {
            inputX = 0f;
            wasBoosting = false;

            if (WorldSpeed != null)
                WorldSpeed.PlayerBoostMultiplier = 1f;
        }
    }

    public void OnPause(InputAction.CallbackContext context)
    {
        if (!context.started || !isAlive || GameManager.Instance == null)
            return;

        if (GameManager.Instance.CurrentState == GameState.Pause)
            GameManager.Instance.ResumeGame();
        else
            GameManager.Instance.PauseGame();
    }

    private void Start()
    {
        if (!ValidateLaneSetup())
        {
            enabled = false;
            return;
        }

        if (playerImage != null && normalCar != null)
            playerImage.sprite = normalCar;

        // The start marker selects the closest configured world-space lane.
        currentCarPosition = FindClosestLaneIndex(startPosition.position.y);

        Vector3 initialPosition = startPosition.position;
        initialPosition.y = lanes[currentCarPosition].position.y;
        initialPosition = ApplyViewportStartAnchor(initialPosition);

        targetPosition = initialPosition;
        transform.position = initialPosition;
        baseX = initialPosition.x;
        CaptureCameraAnchorState();

        if (laneSortingController != null)
            laneSortingController.SetPlayerLane(currentCarPosition);

        if (startSound != null && AudioManager.Instance != null)
            AudioManager.Instance.PlaySFX(startSound);
    }

    public void OnMove(InputAction.CallbackContext context)
    {
        Vector2 input = context.ReadValue<Vector2>();
        SetHorizontalInput(input.x);

        if (!context.started)
            return;

        if (input.y > 0f)
            TryChangeLane(1);
        else if (input.y < 0f)
            TryChangeLane(-1);
    }

    private void Move()
    {
        if (moveLaneSound != null && AudioManager.Instance != null)
            AudioManager.Instance.PlaySFX(moveLaneSound);

        canChangeLane = false;
        UpdatePosition();
        Invoke(nameof(ResetLaneChange), 0.1f);
    }

    private void ResetLaneChange()
    {
        canChangeLane = true;
    }

    private void Update()
    {
        if (!isAlive || gameIsPaused)
            return;

        UpdateResponsiveStartAnchor();
        HandleBoost();

        transform.position += Vector3.right * currentVelocityX * Time.deltaTime;

        float minX = baseX - maxDistance;
        float maxX = baseX + maxDistance;

        if (transform.position.x < minX)
        {
            transform.position = new Vector3(minX, transform.position.y, transform.position.z);
            currentVelocityX = 0f;
        }
        else if (transform.position.x > maxX)
        {
            transform.position = new Vector3(maxX, transform.position.y, transform.position.z);
            currentVelocityX = 0f;
        }

        // Smoothly move vertically to the selected lane's world-space Y coordinate.
        transform.position = new Vector3(
            transform.position.x,
            Mathf.Lerp(transform.position.y, targetPosition.y, 10f * Time.deltaTime),
            transform.position.z
        );
    }

    public void SetSurvivalMode(bool enabled)
    {
        survivalMode = enabled;
        Debug.Log($"[PlayerController] Survival mode: {enabled}", this);
    }

    private void HandleBoost()
    {
        float currentX = transform.position.x;

        bool canAccelerate = (baseX - currentX) < maxDistance;
        bool isBoosting = inputX > 0f && canAccelerate;

        float targetBoost = isBoosting ? 2.5f : 1f;

        if (WorldSpeed != null)
        {
            WorldSpeed.PlayerBoostMultiplier = Mathf.Lerp(
                WorldSpeed.PlayerBoostMultiplier,
                targetBoost,
                10f * Time.deltaTime
            );
        }

        if (isBoosting)
        {
            if (!wasBoosting && boostSound != null && AudioManager.Instance != null)
                AudioManager.Instance.PlaySFX(boostSound);

            currentVelocityX = boostForce;
        }

        wasBoosting = isBoosting;

        float displacement = baseX - transform.position.x;
        float springForce = displacement * springStrength;
        float dampingForce = -currentVelocityX * damping;
        float force = springForce + dampingForce;

        currentVelocityX += force * Time.deltaTime;

        if (inputX < 0f)
            currentVelocityX -= brakingForce * Time.deltaTime;

        currentVelocityX *= damping;
    }

    /// <summary>
    /// Updates the vertical target using the selected lane Transform.
    /// The player remains under GameplayRoot and is not re-parented to a lane.
    /// </summary>
    private void UpdatePosition()
    {
        if (!IsValidLaneIndex(currentCarPosition))
            return;

        targetPosition = transform.position;
        targetPosition.y = lanes[currentCarPosition].position.y;
    }

    private int FindAdjacentLaneIndex(int direction)
    {
        if (!IsValidLaneIndex(currentCarPosition))
            return -1;

        float currentY = lanes[currentCarPosition].position.y;
        float closestDistance = Mathf.Infinity;
        int bestIndex = -1;

        for (int i = 0; i < lanes.Length; i++)
        {
            if (i == currentCarPosition || lanes[i] == null)
                continue;

            float difference = lanes[i].position.y - currentY;
            bool validDirection = direction > 0
                ? difference > 0.001f
                : difference < -0.001f;

            if (!validDirection)
                continue;

            float distance = Mathf.Abs(difference);
            if (distance < closestDistance)
            {
                closestDistance = distance;
                bestIndex = i;
            }
        }

        return bestIndex;
    }

    private int FindClosestLaneIndex(float worldY)
    {
        int bestIndex = -1;
        float closestDistance = Mathf.Infinity;

        for (int i = 0; i < lanes.Length; i++)
        {
            if (lanes[i] == null)
                continue;

            float distance = Mathf.Abs(lanes[i].position.y - worldY);
            if (distance < closestDistance)
            {
                closestDistance = distance;
                bestIndex = i;
            }
        }

        return bestIndex;
    }

    private bool ValidateLaneSetup()
    {
        if (startPosition == null)
        {
            Debug.LogError("[PlayerController] StartPosition is not assigned.", this);
            return false;
        }

        if (lanes == null || lanes.Length == 0)
        {
            Debug.LogError("[PlayerController] No lane Transforms are assigned.", this);
            return false;
        }

        for (int i = 0; i < lanes.Length; i++)
        {
            if (lanes[i] == null)
            {
                Debug.LogError($"[PlayerController] Lane element {i} is null.", this);
                return false;
            }
        }

        return true;
    }

    private bool IsValidLaneIndex(int index)
    {
        return lanes != null &&
               index >= 0 &&
               index < lanes.Length &&
               lanes[index] != null;
    }

    /// <summary>
    /// Converts the authored start marker into a camera-relative X position.
    /// The player's Y remains controlled by the lane Transforms.
    /// This keeps the player at the same screen fraction on 4:3 tablets and wide phones.
    /// </summary>
    private Vector3 ApplyViewportStartAnchor(Vector3 worldPosition)
    {
        if (!anchorStartXToViewport)
            return worldPosition;

        if (gameplayCamera == null)
            gameplayCamera = Camera.main;

        if (gameplayCamera == null)
        {
            Debug.LogWarning(
                "[PlayerController] Viewport anchoring is enabled but no gameplay Camera is assigned or tagged MainCamera. Using StartPosition world X.",
                this);
            return worldPosition;
        }

        Vector3 viewportPosition = gameplayCamera.WorldToViewportPoint(worldPosition);
        if (viewportPosition.z <= 0f)
        {
            Debug.LogWarning(
                "[PlayerController] StartPosition is behind the gameplay camera. Using its original world X.",
                this);
            return worldPosition;
        }

        viewportPosition.x = Mathf.Clamp01(normalizedStartViewportX);
        Vector3 anchoredWorldPosition = gameplayCamera.ViewportToWorldPoint(viewportPosition);

        // BA RUNNER gameplay is arranged on world X/Y. Keep the lane's world Y
        // and the authored gameplay depth while adapting only horizontal placement.
        worldPosition.x = anchoredWorldPosition.x;
        return worldPosition;
    }

    private void UpdateResponsiveStartAnchor()
    {
        if (!anchorStartXToViewport || !updateAnchorWhenCameraChanges || gameplayCamera == null || startPosition == null)
            return;

        bool aspectChanged = Mathf.Abs(gameplayCamera.aspect - lastCameraAspect) > 0.0001f;
        bool cameraMoved = (gameplayCamera.transform.position - lastCameraPosition).sqrMagnitude > 0.000001f;
        bool cameraRotated = Quaternion.Angle(gameplayCamera.transform.rotation, lastCameraRotation) > 0.01f;

        if (!aspectChanged && !cameraMoved && !cameraRotated)
            return;

        // Preserve the player's current boost displacement relative to the base X.
        float currentOffsetFromBase = transform.position.x - baseX;
        Vector3 referencePosition = startPosition.position;
        if (IsValidLaneIndex(currentCarPosition))
            referencePosition.y = lanes[currentCarPosition].position.y;

        Vector3 anchoredStart = ApplyViewportStartAnchor(referencePosition);
        baseX = anchoredStart.x;

        Vector3 playerPosition = transform.position;
        playerPosition.x = baseX + currentOffsetFromBase;
        transform.position = playerPosition;

        CaptureCameraAnchorState();
    }

    private void CaptureCameraAnchorState()
    {
        if (gameplayCamera == null)
            return;

        lastCameraAspect = gameplayCamera.aspect;
        lastCameraPosition = gameplayCamera.transform.position;
        lastCameraRotation = gameplayCamera.transform.rotation;
    }

    private void OnTriggerEnter2D(Collider2D collision)
    {
        if (!canCollide || !isAlive)
            return;

        canCollide = false;
        canChangeLane = false;
        isAlive = false;

        inputX = 0f;
        currentVelocityX = 0f;

        if (playerImage != null && damagedCar != null)
            playerImage.sprite = damagedCar;

        if (survivalMode)
        {
            if (WorldSpeed != null)
                WorldSpeed.SetFrozen(true);

            Died?.Invoke(this);
        }
        else
        {
            transform.SetParent(collision.transform);
            EventBus<OnPlayerDeathEvent>.Raise(new OnPlayerDeathEvent());
        }

        if (crashSound != null && AudioManager.Instance != null)
            AudioManager.Instance.PlaySFX(crashSound);
    }

    public void Revive()
    {
        CancelInvoke();

        if (!ValidateLaneSetup())
            return;

        currentCarPosition = FindClosestLaneIndex(startPosition.position.y);
        if (!IsValidLaneIndex(currentCarPosition))
            return;

        if (laneSortingController != null)
            laneSortingController.SetPlayerLane(currentCarPosition);

        Vector3 revivePosition = startPosition.position;
        revivePosition.y = lanes[currentCarPosition].position.y;
        revivePosition = ApplyViewportStartAnchor(revivePosition);

        // Restore the original GameplayRoot parent, never a lane parent.
        transform.SetParent(gameplayRoot, true);
        transform.position = revivePosition;

        targetPosition = revivePosition;
        baseX = revivePosition.x;
        CaptureCameraAnchorState();

        currentVelocityX = 0f;
        inputX = 0f;
        wasBoosting = false;

        isAlive = true;
        canChangeLane = true;

        if (playerImage != null && normalCar != null)
            playerImage.sprite = normalCar;

        if (WorldSpeed != null)
            WorldSpeed.SetFrozen(false);

        StartCoroutine(ReviveInvulnerability());
    }

    private IEnumerator ReviveInvulnerability()
    {
        canCollide = false;
        yield return new WaitForSeconds(1.5f);
        canCollide = true;
    }
}
