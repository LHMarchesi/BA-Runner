using System.Collections;
using UnityEngine;
using UnityEngine.UI;

public class LevelBackgroundController : MonoBehaviour
{
    [Header("Background Images")]
    [SerializeField] private Image backgroundA;
    [SerializeField] private Image backgroundB;

    [Header("Transition")]
    [SerializeField, Min(0f)]
    private float fadeDuration = 0.4f;

    [Tooltip(
        "Muestra inmediatamente el primer fondo seleccionado " +
        "sin realizar una transición desde transparente."
    )]
    [SerializeField]
    private bool showFirstBackgroundImmediately = true;

    private Image currentBackground;
    private Image nextBackground;

    private Coroutine fadeRoutine;

    private bool hasShownFirstBackground;

    private void Awake()
    {
        currentBackground = backgroundA != null ? backgroundA : backgroundB;
        nextBackground = currentBackground == backgroundA ? backgroundB : backgroundA;

        PrepareImage(backgroundA);
        PrepareImage(backgroundB);

        SetAlpha(backgroundA, 0f);
        SetAlpha(backgroundB, 0f);

        if (backgroundA != null)
            backgroundA.enabled = false;

        if (backgroundB != null)
            backgroundB.enabled = false;
    }

    // Background preview is requested directly from LevelNodeUI after a touch click.
    private void Update() { }

    public void ShowPreview(Sprite previewSprite)
    {
        if (previewSprite == null)
            return;

        if (currentBackground == null)
        {
            currentBackground = backgroundA != null ? backgroundA : backgroundB;
            nextBackground = currentBackground == backgroundA ? backgroundB : backgroundA;
        }

        if (currentBackground == null)
        {
            Debug.LogWarning("[LevelBackgroundController] Assign at least one background Image.", this);
            return;
        }

        ShowBackground(previewSprite);
    }

    private void ShowBackground(Sprite newSprite)
    {
        if (newSprite == null)
            return;

        if (currentBackground == null)
            return;

        if (
            currentBackground.sprite == newSprite &&
            currentBackground.enabled
        )
        {
            return;
        }

        if (nextBackground == null)
        {
            currentBackground.sprite = newSprite;
            currentBackground.enabled = true;
            SetAlpha(currentBackground, 1f);
            hasShownFirstBackground = true;
            return;
        }

        if (
            !hasShownFirstBackground &&
            showFirstBackgroundImmediately
        )
        {
            ShowImmediately(newSprite);
            return;
        }

        if (fadeRoutine != null)
        {
            StopCoroutine(fadeRoutine);
            fadeRoutine = null;
        }

        fadeRoutine =
            StartCoroutine(FadeBackgroundRoutine(newSprite));
    }

    private void ShowImmediately(Sprite sprite)
    {
        if (fadeRoutine != null)
        {
            StopCoroutine(fadeRoutine);
            fadeRoutine = null;
        }

        if (currentBackground == null)
            return;

        currentBackground.sprite = sprite;
        currentBackground.enabled = true;
        SetAlpha(currentBackground, 1f);

        if (nextBackground != null)
        {
            SetAlpha(nextBackground, 0f);
            nextBackground.enabled = false;
        }

        hasShownFirstBackground = true;
    }

    private IEnumerator FadeBackgroundRoutine(
        Sprite newSprite
    )
    {
        nextBackground.sprite = newSprite;
        nextBackground.enabled = true;

        SetAlpha(nextBackground, 0f);

        float currentStartAlpha =
            currentBackground.enabled
                ? currentBackground.color.a
                : 0f;

        currentBackground.enabled = true;

        if (fadeDuration <= 0f)
        {
            SetAlpha(currentBackground, 0f);
            SetAlpha(nextBackground, 1f);

            CompleteTransition();
            yield break;
        }

        float elapsedTime = 0f;

        while (elapsedTime < fadeDuration)
        {
            elapsedTime += Time.unscaledDeltaTime;

            float normalizedTime =
                Mathf.Clamp01(
                    elapsedTime / fadeDuration
                );

            float smoothTime =
                Mathf.SmoothStep(
                    0f,
                    1f,
                    normalizedTime
                );

            SetAlpha(
                currentBackground,
                Mathf.Lerp(
                    currentStartAlpha,
                    0f,
                    smoothTime
                )
            );

            SetAlpha(
                nextBackground,
                Mathf.Lerp(
                    0f,
                    1f,
                    smoothTime
                )
            );

            yield return null;
        }

        SetAlpha(currentBackground, 0f);
        SetAlpha(nextBackground, 1f);

        CompleteTransition();
    }

    private void CompleteTransition()
    {
        currentBackground.enabled = false;

        Image previousBackground =
            currentBackground;

        currentBackground =
            nextBackground;

        nextBackground =
            previousBackground;

        hasShownFirstBackground = true;
        fadeRoutine = null;
    }

    private void PrepareImage(Image image)
    {
        if (image == null)
            return;

        // Evita que el fondo bloquee clicks o navegación.
        image.raycastTarget = false;
    }

    private void SetAlpha(
        Image image,
        float alpha
    )
    {
        if (image == null)
            return;

        Color color = image.color;
        color.a = alpha;
        image.color = color;
    }

    private void OnDisable()
    {
        if (fadeRoutine != null)
        {
            StopCoroutine(fadeRoutine);
            fadeRoutine = null;
        }

    }
}