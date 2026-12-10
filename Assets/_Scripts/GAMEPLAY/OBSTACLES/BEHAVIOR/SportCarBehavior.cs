using TMPro;
using UnityEngine;

/// <summary>
/// Controls the Sport Car warning indicator and charging movement.
/// The warning uses a SpriteRenderer with the BA Runner Sprite Lit Scrolling shader.
/// UV offset is driven through MaterialPropertyBlock, so pooled instances do not
/// modify a shared material and no MeshFilter or Canvas is required.
/// </summary>
public class SportCarBehavior : MonoBehaviour, IObstacleBehavior
{
    private enum State
    {
        Warning,
        Charging
    }

    private static readonly int SpriteUvOffsetId = Shader.PropertyToID("_SpriteUVOffset");

    private State state;
    private SportCarObstacleConfig config;

    [Header("SpriteRenderer Warning")]
    [Tooltip("Optional extra child visual to toggle. Leave empty when the SpriteRenderer on Deportivo is the warning graphic.")]
    [SerializeField] private GameObject indicator;

    [Tooltip("Assign the SpriteRenderer on Deportivo. It can be on this GameObject.")]
    [SerializeField] private SpriteRenderer indicatorRenderer;

    [Tooltip("UV repeats per second. Start with 1.5; values around 20 will scroll extremely fast.")]
    [SerializeField, Min(0f)] private float indicatorScrollSpeed = 1.5f;

    [Tooltip("Assign the countdown TMP object. TMP_Text supports both TextMeshPro and TextMeshProUGUI.")]
    [SerializeField] private TMP_Text indicatorText;

    [Tooltip("Set the sprite texture to Repeat at runtime when it is not packed in a Sprite Atlas.")]
    [SerializeField] private bool forceTextureRepeat = true;

    [Header("Debug")]
    [SerializeField] private bool logLifecycle;

    private float timer;
    private float currentUvOffsetX;
    private MaterialPropertyBlock propertyBlock;
    private bool shaderSupportsUvOffset;
    private bool warnedAboutPackedSprite;

    private void Awake()
    {
        ResolveReferences();
        propertyBlock = new MaterialPropertyBlock();
        ValidateSpriteSetup();
        SetWarningVisible(false);
    }

    private void ResolveReferences()
    {
        if (indicatorRenderer == null)
            indicatorRenderer = GetComponent<SpriteRenderer>();

        if (indicatorRenderer == null)
            indicatorRenderer = GetComponentInChildren<SpriteRenderer>(true);

        if (indicatorText == null)
            indicatorText = GetComponentInChildren<TMP_Text>(true);
    }

    private void ValidateSpriteSetup()
    {
        if (indicatorRenderer == null)
        {
            Debug.LogError(
                $"[{nameof(SportCarBehavior)}] No SpriteRenderer is assigned or found on '{name}'.",
                this);
            return;
        }

        Material material = indicatorRenderer.sharedMaterial;
        if (material == null)
        {
            Debug.LogError(
                $"[{nameof(SportCarBehavior)}] SpriteRenderer '{indicatorRenderer.name}' has no material assigned.",
                this);
            return;
        }

        shaderSupportsUvOffset = material.HasProperty(SpriteUvOffsetId);
        if (!shaderSupportsUvOffset)
        {
            Debug.LogError(
                $"[{nameof(SportCarBehavior)}] Material '{material.name}' uses shader '{material.shader.name}', " +
                "which does not expose _SpriteUVOffset. Assign MAT_SportCarWarningLitScroll to the SpriteRenderer.",
                this);
            return;
        }

        ValidateSpriteTexture();
        currentUvOffsetX = 0f;
        ApplyUvOffset();
    }

    private void ValidateSpriteTexture()
    {
        if (indicatorRenderer == null || indicatorRenderer.sprite == null)
            return;

        Sprite sprite = indicatorRenderer.sprite;
        if (sprite.packed)
        {
            if (!warnedAboutPackedSprite)
            {
                Debug.LogWarning(
                    $"[{nameof(SportCarBehavior)}] Sprite '{sprite.name}' is packed in a Sprite Atlas. " +
                    "This scrolling shader expects a standalone sprite texture so Repeat does not sample neighbouring atlas sprites. " +
                    "Exclude this sprite from the atlas or use a standalone copy.",
                    this);
                warnedAboutPackedSprite = true;
            }

            shaderSupportsUvOffset = false;
            return;
        }

        if (forceTextureRepeat && sprite.texture != null)
            sprite.texture.wrapMode = TextureWrapMode.Repeat;
    }

    /// <summary>
    /// Called by Obstacle after its ObstacleConfig has been assigned.
    /// </summary>
    public void OnSpawned(ObstacleConfig obstacleConfig)
    {
        config = obstacleConfig as SportCarObstacleConfig;

        if (config == null)
        {
            string receivedType = obstacleConfig == null
                ? "null"
                : obstacleConfig.GetType().Name;

            Debug.LogError(
                $"[{nameof(SportCarBehavior)}] Expected {nameof(SportCarObstacleConfig)}, received {receivedType}. " +
                "Check the Sport Car SpawnPattern entry's ObstacleConfig.",
                this);

            SetWarningVisible(false);
            return;
        }

        // Resolve after the pool has selected a sprite variation and assigned the config.
        ResolveReferences();
        ValidateSpriteSetup();

        timer = 0f;
        currentUvOffsetX = 0f;
        state = State.Warning;
        ApplyUvOffset();

        SetWarningVisible(true);
        UpdateIndicatorText();

        if (logLifecycle)
        {
            Debug.Log(
                $"[{nameof(SportCarBehavior)}] OnSpawned accepted '{config.name}' on '{name}'. " +
                $"Warning: {config.warningDuration:0.00}s, charge speed: {config.chargeSpeed:0.00}.",
                this);
        }
    }

    public void Tick(float worldSpeed)
    {
        if (config == null)
            return;

        switch (state)
        {
            case State.Warning:
                timer += Time.deltaTime;
                ScrollSpriteTexture();
                UpdateIndicatorText();

                if (timer >= config.warningDuration)
                    BeginCharging();
                break;

            case State.Charging:
                // Preserve the original obstacle movement in local space.
                transform.localPosition +=
                    Vector3.right * config.chargeSpeed * Time.deltaTime;
                break;
        }
    }

    private void ScrollSpriteTexture()
    {
        if (!shaderSupportsUvOffset || indicatorRenderer == null || indicatorScrollSpeed <= 0f)
            return;

        currentUvOffsetX = Mathf.Repeat(
            currentUvOffsetX + indicatorScrollSpeed * Time.deltaTime,
            1f);

        ApplyUvOffset();
    }

    private void ApplyUvOffset()
    {
        if (!shaderSupportsUvOffset || indicatorRenderer == null)
            return;

        if (propertyBlock == null)
            propertyBlock = new MaterialPropertyBlock();

        // Preserve other renderer overrides, then update only this shader property.
        indicatorRenderer.GetPropertyBlock(propertyBlock);
        propertyBlock.SetVector(
            SpriteUvOffsetId,
            new Vector4(-currentUvOffsetX, 0f, 0f, 0f));
        indicatorRenderer.SetPropertyBlock(propertyBlock);
    }

    private void BeginCharging()
    {
        state = State.Charging;
        SetWarningVisible(false);
    }

    private void SetWarningVisible(bool visible)
    {
        // Never disable the obstacle root: Charging movement still runs on it.
        if (indicator != null && indicator != gameObject)
            indicator.SetActive(visible);

        if (indicatorRenderer != null)
            indicatorRenderer.enabled = visible;

        if (indicatorText != null)
            indicatorText.gameObject.SetActive(visible);
    }

    private void UpdateIndicatorText()
    {
        if (indicatorText == null || config == null)
            return;

        if (!indicatorText.gameObject.activeSelf)
            indicatorText.gameObject.SetActive(true);

        if (config.warningDuration <= 0f)
        {
            indicatorText.text = "1";
            return;
        }

        float normalizedTime = Mathf.Clamp01(timer / config.warningDuration);
        int countdownNumber = normalizedTime switch
        {
            < 1f / 3f => 3,
            < 2f / 3f => 2,
            _ => 1
        };

        indicatorText.text = countdownNumber.ToString();
    }

    public bool ShouldDespawn(float despawnXThreshold)
    {
        // Preserve the original local-space despawn threshold contract.
        return transform.localPosition.x > despawnXThreshold;
    }

    private void OnDisable()
    {
        // Reset runtime state when returned to the pool. OnSpawned restores visibility.
        config = null;
        timer = 0f;
        currentUvOffsetX = 0f;
        state = State.Warning;
        ApplyUvOffset();
        SetWarningVisible(false);
    }
}
