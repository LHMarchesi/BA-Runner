using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Attach this component to a menu-side object and bind OpenGallery() to the
/// Gallery button. It deliberately does not modify MainMenu_UiHandler.
/// </summary>
public class GallerySceneLauncher : MonoBehaviour
{
    [SerializeField] private string gallerySceneName = "Gallery";

    public void OpenGallery()
    {
        if (string.IsNullOrWhiteSpace(gallerySceneName))
        {
            Debug.LogError("[Gallery] Gallery scene name is empty.", this);
            return;
        }

        if (!Application.CanStreamedLevelBeLoaded(gallerySceneName))
        {
            Debug.LogError(
                $"[Gallery] Scene '{gallerySceneName}' is not in Build Settings. " +
                "Run BA Runner > Gallery > Create or Rebuild Gallery Prototype Scene.",
                this);
            return;
        }

        SceneManager.LoadScene(gallerySceneName);
    }
}
