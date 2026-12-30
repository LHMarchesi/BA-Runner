using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(Renderer))]
public class BackgroundTextureParallax : MonoBehaviour
{
    [Header("Scrolling")]
    [Tooltip("Velocidad de desplazamiento horizontal. Conserva la escala original Speed / 10.")]
    public float Speed = 0.8f;

    [Tooltip("Nombre de la propiedad de textura del Shader. Para Unlit/Transparent suele ser _MainTex.")]
    [SerializeField] private string textureProperty = "_MainTex";

    [Tooltip("Mantiene el offset X entre 0 y 1. Para un loop visual continuo, la textura también debe tener Wrap Mode = Repeat.")]
    [SerializeField] private bool loopOffset = true;

    [Tooltip("Usa tiempo sin escalar. Dejalo desactivado si el Parallax debe detenerse al pausar el juego.")]
    [SerializeField] private bool useUnscaledTime = false;

    private Renderer targetRenderer;
    private Material runtimeMaterial;
    private float currentOffsetX;
    private bool isReady;

    private void Awake()
    {
        targetRenderer = GetComponent<Renderer>();
    }

    private void Start()
    {
        if (targetRenderer == null)
        {
            Debug.LogError("[Parallax] No se encontró un Renderer.", this);
            enabled = false;
            return;
        }

        // material crea una instancia para este Renderer y evita modificar
        // accidentalmente el material compartido por otras capas.
        runtimeMaterial = targetRenderer.material;

        if (runtimeMaterial == null || !runtimeMaterial.HasProperty(textureProperty))
        {
            Debug.LogError(
                $"[Parallax] El material no tiene la propiedad '{textureProperty}'. " +
                "Revisá el nombre de la propiedad del Shader.",
                this);
            enabled = false;
            return;
        }

        currentOffsetX = runtimeMaterial.GetTextureOffset(textureProperty).x;

        Texture texture = runtimeMaterial.GetTexture(textureProperty);
        if (texture != null && texture.wrapMode != TextureWrapMode.Repeat)
        {
            Debug.LogWarning(
                $"[Parallax] La textura '{texture.name}' tiene Wrap Mode = {texture.wrapMode}. " +
                "Para que el offset X vuelva a mostrar la textura desde el principio, " +
                "cambiá Wrap Mode a Repeat en los Import Settings de la textura.",
                this);
        }

        isReady = true;
    }

    private void Update()
    {
        if (!isReady || runtimeMaterial == null)
            return;

        float deltaTime = useUnscaledTime ? Time.unscaledDeltaTime : Time.deltaTime;
        currentOffsetX += (deltaTime * Speed) / 10f;

        if (loopOffset)
            currentOffsetX = Mathf.Repeat(currentOffsetX, 1f);

        Vector2 textureOffset = runtimeMaterial.GetTextureOffset(textureProperty);
        textureOffset.x = currentOffsetX;
        runtimeMaterial.SetTextureOffset(textureProperty, textureOffset);
    }

    private void OnDestroy()
    {
        // Liberamos la instancia que se creó al acceder a Renderer.material.
        if (runtimeMaterial != null)
        {
            if (Application.isPlaying)
                Destroy(runtimeMaterial);
            else
                DestroyImmediate(runtimeMaterial);
        }
    }
}
