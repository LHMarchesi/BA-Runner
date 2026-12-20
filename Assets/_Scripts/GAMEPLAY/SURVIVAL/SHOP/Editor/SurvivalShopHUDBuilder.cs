#if UNITY_EDITOR
using System.Collections.Generic;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Installs/rebuilds the independent BA RUNNER Survival Shop HUD in the open
/// Menu scene. MainMenu_UiHandler and the existing Survival menu flow are not edited.
/// </summary>
public static class SurvivalShopHUDBuilder
{
    private const string SurvivalCanvasName = "SurvivalCanvas";
    private const string ShopScreenName = "SurvivalShopScreen";
    private const string JerseyFontGuid = "67a01a8273410b34f9d1e2be081c14a5";
    private const string FeedbackProfilePath = "Assets/_Data/SURVIVAL/SHOP/SurvivalShopFeedbackProfile.asset";
    private const string FeedbackAudioFolder = "Assets/_Audio/BA_RUNNER/SHOP/";

    [MenuItem("BA Runner/Survival Shop/Install or Rebuild Shop HUD (BUNKER 26 Style)")]
    public static void InstallShopHUD()
    {
        Scene activeScene = SceneManager.GetActiveScene();
        if (!activeScene.IsValid() || !activeScene.isLoaded)
        {
            EditorUtility.DisplayDialog("Survival Shop", "Open the Menu scene before installing the Shop HUD.", "OK");
            return;
        }

        GameObject survivalCanvasObject = FindSceneObject(SurvivalCanvasName, activeScene);
        if (survivalCanvasObject == null || survivalCanvasObject.GetComponent<Canvas>() == null)
        {
            EditorUtility.DisplayDialog("Survival Shop", "Could not find a Canvas named 'SurvivalCanvas' in the active scene.", "OK");
            return;
        }

        Button shopButton = FindShopButton(survivalCanvasObject.transform);
        if (shopButton == null)
        {
            EditorUtility.DisplayDialog("Survival Shop", "Could not find the existing ShopButton under SurvivalCanvas.", "OK");
            return;
        }

        GameObject screenRoot = FindDirectChild(survivalCanvasObject.transform, ShopScreenName);
        bool createdRoot = screenRoot == null;
        if (createdRoot)
        {
            screenRoot = new GameObject(ShopScreenName, typeof(RectTransform));
            screenRoot.layer = survivalCanvasObject.layer;
            Undo.RegisterCreatedObjectUndo(screenRoot, "Create Survival Shop Screen");
            screenRoot.transform.SetParent(survivalCanvasObject.transform, false);
        }

        screenRoot.layer = survivalCanvasObject.layer;
        RectTransform rootRect = screenRoot.GetComponent<RectTransform>();
        rootRect.anchorMin = Vector2.zero;
        rootRect.anchorMax = Vector2.one;
        rootRect.offsetMin = Vector2.zero;
        rootRect.offsetMax = Vector2.zero;
        rootRect.localScale = Vector3.one;
        screenRoot.transform.SetAsLastSibling();

        SurvivalShopUIController uiController = screenRoot.GetComponent<SurvivalShopUIController>();
        if (uiController == null)
            uiController = Undo.AddComponent<SurvivalShopUIController>(screenRoot);

        SurvivalShopInteractionFeedback interactionFeedback = screenRoot.GetComponent<SurvivalShopInteractionFeedback>();
        if (interactionFeedback == null)
            interactionFeedback = Undo.AddComponent<SurvivalShopInteractionFeedback>(screenRoot);

        CanvasGroup screenCanvasGroup = screenRoot.GetComponent<CanvasGroup>();
        if (screenCanvasGroup == null)
            screenCanvasGroup = Undo.AddComponent<CanvasGroup>(screenRoot);
        screenCanvasGroup.alpha = 0f;
        screenCanvasGroup.interactable = false;
        screenCanvasGroup.blocksRaycasts = false;

        SurvivalShopFeedbackProfile feedbackProfile = LoadOrCreateFeedbackProfile();
        GameObject fallbackSfxObject = FindDirectChild(survivalCanvasObject.transform, "SurvivalShopSFXFallback");
        if (fallbackSfxObject == null)
        {
            fallbackSfxObject = new GameObject("SurvivalShopSFXFallback");
            Undo.RegisterCreatedObjectUndo(fallbackSfxObject, "Create Survival Shop SFX Fallback");
            fallbackSfxObject.transform.SetParent(survivalCanvasObject.transform, false);
        }
        fallbackSfxObject.SetActive(true);
        AudioSource fallbackSfxSource = fallbackSfxObject.GetComponent<AudioSource>();
        if (fallbackSfxSource == null)
            fallbackSfxSource = Undo.AddComponent<AudioSource>(fallbackSfxObject);
        fallbackSfxSource.playOnAwake = false;
        fallbackSfxSource.loop = false;
        fallbackSfxSource.spatialBlend = 0f;
        fallbackSfxSource.volume = 0.75f;
        fallbackSfxSource.mute = false;
        EditorUtility.SetDirty(fallbackSfxSource);
        EditorUtility.SetDirty(fallbackSfxObject);
        interactionFeedback.ConfigureProfile(feedbackProfile, fallbackSfxSource);

        SurvivalShopScreenController flowController = survivalCanvasObject.GetComponent<SurvivalShopScreenController>();
        if (flowController == null)
            flowController = Undo.AddComponent<SurvivalShopScreenController>(survivalCanvasObject);

        // The visual layout is generated and serialized into the scene. Rebuilding
        // deliberately replaces only the generated ShopScreen children.
        for (int i = screenRoot.transform.childCount - 1; i >= 0; i--)
            Undo.DestroyObjectImmediate(screenRoot.transform.GetChild(i).gameObject);

        TMP_FontAsset jerseyFont = LoadJerseyFont();
        SerializedObject serializedUI = new SerializedObject(uiController);
        SerializedProperty jerseyProperty = serializedUI.FindProperty("jerseyFontAsset");
        if (jerseyProperty != null && jerseyFont != null)
            jerseyProperty.objectReferenceValue = jerseyFont;
        serializedUI.ApplyModifiedPropertiesWithoutUndo();

        uiController.BuildEditorLayout();
        ConfigureAllShopButtonFeedback(screenRoot, interactionFeedback);
        if (screenRoot.transform.Find("ShopFrame") == null)
        {
            screenRoot.SetActive(false);
            EditorUtility.DisplayDialog(
                "Survival Shop",
                "The visual hierarchy could not be generated. Check that TextMeshPro Essential Resources are imported and a TMP font asset is available.",
                "OK");
            return;
        }

        List<GameObject> menuElementsToHide = new List<GameObject>();
        string[] namesToHide =
        {
            "SurvivalMenu",
            "CurrencyHud",
            "PlayButton",
            "ShopButton",
            "Indicator",
            "BackButton"
        };

        for (int i = 0; i < namesToHide.Length; i++)
        {
            GameObject child = FindDirectChild(survivalCanvasObject.transform, namesToHide[i]);
            if (child != null && !menuElementsToHide.Contains(child))
                menuElementsToHide.Add(child);
        }

        SerializedObject serializedFlow = new SerializedObject(flowController);
        serializedFlow.FindProperty("shopButton").objectReferenceValue = shopButton;
        serializedFlow.FindProperty("shopScreenRoot").objectReferenceValue = screenRoot;
        serializedFlow.FindProperty("shopUI").objectReferenceValue = uiController;

        SerializedProperty hideArray = serializedFlow.FindProperty("menuElementsToHide");
        hideArray.arraySize = menuElementsToHide.Count;
        for (int i = 0; i < menuElementsToHide.Count; i++)
            hideArray.GetArrayElementAtIndex(i).objectReferenceValue = menuElementsToHide[i];
        serializedFlow.ApplyModifiedProperties();

        SurvivalShopButtonFeedback shopButtonFeedback = shopButton.GetComponent<SurvivalShopButtonFeedback>();
        if (shopButtonFeedback == null)
            shopButtonFeedback = Undo.AddComponent<SurvivalShopButtonFeedback>(shopButton.gameObject);
        shopButtonFeedback.Configure(
            interactionFeedback,
            SurvivalShopButtonRole.Navigation,
            shopButton.GetComponent<UIButtonFeedback>() == null,
            false);
        EditorUtility.SetDirty(shopButtonFeedback);

        screenRoot.SetActive(false);
        EditorUtility.SetDirty(flowController);
        EditorUtility.SetDirty(uiController);
        EditorUtility.SetDirty(interactionFeedback);
        EditorUtility.SetDirty(shopButtonFeedback);
        if (feedbackProfile != null)
            EditorUtility.SetDirty(feedbackProfile);
        EditorUtility.SetDirty(survivalCanvasObject);
        EditorSceneManager.MarkSceneDirty(activeScene);

        string message = createdRoot
            ? "BUNKER 26 Survival Shop HUD installed."
            : "BUNKER 26 Survival Shop HUD rebuilt. Existing generated Shop HUD visuals were replaced.";
        if (jerseyFont == null)
            message += "\n\nJersey10 SDF was not found by GUID; the controller will use the TMP default font until it is assigned.";

        Debug.Log("[Survival Shop UI] " + message, survivalCanvasObject);
        EditorUtility.DisplayDialog("Survival Shop", message + "\n\nMainMenu_UiHandler was not modified. Save the Menu scene, then enter Play Mode and click SHOP.", "OK");
    }

    [MenuItem("BA Runner/Survival Shop/Validate Shop HUD Setup")]
    public static void ValidateShopHUDSetup()
    {
        Scene activeScene = SceneManager.GetActiveScene();
        List<string> failures = new List<string>();
        GameObject canvas = activeScene.IsValid() && activeScene.isLoaded
            ? FindSceneObject(SurvivalCanvasName, activeScene)
            : null;

        if (canvas == null)
        {
            failures.Add("Missing scene object 'SurvivalCanvas' in the active scene.");
        }
        else
        {
            if (canvas.GetComponent<Canvas>() == null)
                failures.Add("'SurvivalCanvas' has no Canvas component.");

            if (canvas.GetComponent<SurvivalShopScreenController>() == null)
                failures.Add("SurvivalShopScreenController is missing from SurvivalCanvas. Run Install/Rebuild.");

            Transform root = canvas.transform.Find(ShopScreenName);
            if (root == null)
            {
                failures.Add("'SurvivalShopScreen' is missing under SurvivalCanvas. Run Install/Rebuild.");
            }
            else
            {
                if (root.GetComponent<SurvivalShopUIController>() == null)
                    failures.Add("SurvivalShopUIController is missing on SurvivalShopScreen.");
                if (root.GetComponent<SurvivalShopInteractionFeedback>() == null)
                    failures.Add("SurvivalShopInteractionFeedback is missing on SurvivalShopScreen.");
                else
                {
                    SurvivalShopInteractionFeedback feedback = root.GetComponent<SurvivalShopInteractionFeedback>();
                    if (feedback.Profile == null)
                        failures.Add("Shop Feedback Profile is not assigned.");
                    if (!feedback.HasAudioFallback)
                        failures.Add("SurvivalShopSFXFallback AudioSource is not assigned to InteractionFeedback.");
                }

                if (root.GetComponent<CanvasGroup>() == null)
                    failures.Add("SurvivalShopScreen is missing its CanvasGroup.");
                if (root.Find("ShopFrame/ProductListPanel/ProductViewport/ProductContent") == null)
                    failures.Add("ProductContent is missing at ShopFrame/ProductListPanel/ProductViewport/ProductContent.");
                if (root.Find("ShopFrame/ProductDetailsPanel") == null)
                    failures.Add("ProductDetailsPanel is missing under ShopFrame.");

                Button[] buttons = root.GetComponentsInChildren<Button>(true);
                for (int i = 0; i < buttons.Length; i++)
                {
                    Button button = buttons[i];
                    if (button == null)
                        continue;

                    SurvivalShopButtonFeedback buttonFeedback = button.GetComponent<SurvivalShopButtonFeedback>();
                    if (buttonFeedback == null)
                        failures.Add("Shop button '" + GetHierarchyPath(button.transform, root) + "' is missing SurvivalShopButtonFeedback.");
                    else if (!buttonFeedback.HasFeedbackReference)
                        failures.Add("Shop button '" + GetHierarchyPath(button.transform, root) + "' has no InteractionFeedback reference.");
                }
            }

            Button shopButton = FindShopButton(canvas.transform);
            if (shopButton == null)
            {
                failures.Add("Existing ShopButton was not found under SurvivalCanvas.");
            }
            else
            {
                SurvivalShopButtonFeedback entryFeedback = shopButton.GetComponent<SurvivalShopButtonFeedback>();
                if (entryFeedback == null)
                    failures.Add("Existing ShopButton is missing SurvivalShopButtonFeedback.");
                else if (!entryFeedback.HasFeedbackReference)
                    failures.Add("Existing ShopButton feedback has no InteractionFeedback reference.");
            }

            GameObject fallback = FindDirectChild(canvas.transform, "SurvivalShopSFXFallback");
            if (fallback == null || fallback.GetComponent<AudioSource>() == null)
                failures.Add("SurvivalShopSFXFallback AudioSource is missing under SurvivalCanvas.");
        }

        if (failures.Count == 0)
        {
            int buttonCount = 0;
            Transform root = canvas.transform.Find(ShopScreenName);
            if (root != null)
                buttonCount = root.GetComponentsInChildren<Button>(true).Length;

            Debug.Log("[Survival Shop UI] BUNKER 26 HUD and Interaction Feedback setup are valid. Buttons: " + buttonCount + ".", canvas);
            EditorUtility.DisplayDialog("Survival Shop", "HUD setup is valid.", "OK");

        }
        else
        {
            string report = "HUD setup is incomplete. The following checks failed: - \" + string.Join(\" - \", failures.ToArray());\n";

            Debug.LogError("[Survival Shop UI] " + report, canvas);
            EditorUtility.DisplayDialog("Survival Shop", report, "OK");
        }
    }

    private static void ConfigureAllShopButtonFeedback(
        GameObject screenRoot,
        SurvivalShopInteractionFeedback interactionFeedback)
    {
        if (screenRoot == null || interactionFeedback == null)
            return;

        Button[] buttons = screenRoot.GetComponentsInChildren<Button>(true);
        for (int i = 0; i < buttons.Length; i++)
        {
            Button button = buttons[i];
            if (button == null)
                continue;

            SurvivalShopButtonFeedback component = button.GetComponent<SurvivalShopButtonFeedback>();
            if (component == null)
                component = Undo.AddComponent<SurvivalShopButtonFeedback>(button.gameObject);

            SurvivalShopButtonRole role = ResolveButtonRole(button.gameObject.name);
            bool allowScale = button.GetComponent<UIButtonFeedback>() == null;
            component.Configure(interactionFeedback, role, allowScale, true);
            EditorUtility.SetDirty(component);
        }
    }

    private static SurvivalShopButtonRole ResolveButtonRole(string objectName)
    {
        string name = string.IsNullOrEmpty(objectName) ? string.Empty : objectName.Trim();
        if (name.StartsWith("Category_", System.StringComparison.Ordinal))
            return SurvivalShopButtonRole.Category;
        if (name.IndexOf("Back", System.StringComparison.OrdinalIgnoreCase) >= 0)
            return SurvivalShopButtonRole.Navigation;
        if (name.IndexOf("Purchase", System.StringComparison.OrdinalIgnoreCase) >= 0)
            return SurvivalShopButtonRole.PrimaryAction;
        if (name.IndexOf("Equip", System.StringComparison.OrdinalIgnoreCase) >= 0)
            return SurvivalShopButtonRole.EquipAction;
        if (name.IndexOf("EquipmentCard_", System.StringComparison.Ordinal) >= 0 ||
            name.IndexOf("GarageCard_", System.StringComparison.Ordinal) >= 0)
            return SurvivalShopButtonRole.Product;
        return SurvivalShopButtonRole.Standard;
    }

    private static string GetHierarchyPath(Transform target, Transform root)
    {
        if (target == null)
            return "<missing>";

        List<string> names = new List<string>();
        Transform current = target;
        while (current != null && current != root)
        {
            names.Add(current.name);
            current = current.parent;
        }
        names.Reverse();
        return string.Join("/", names.ToArray());
    }

    private static SurvivalShopFeedbackProfile LoadOrCreateFeedbackProfile()
    {
        string folder = "Assets/_Data/SURVIVAL/SHOP";
        EnsureAssetFolder(folder);

        SurvivalShopFeedbackProfile profile = AssetDatabase.LoadAssetAtPath<SurvivalShopFeedbackProfile>(FeedbackProfilePath);
        if (profile == null)
        {
            profile = ScriptableObject.CreateInstance<SurvivalShopFeedbackProfile>();
            AssetDatabase.CreateAsset(profile, FeedbackProfilePath);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[Survival Shop UI] Created presentation profile: " + FeedbackProfilePath, profile);
        }

        // Temporary BUNKER 26 prototype SFX are assigned only to empty fields.
        // Any clips customized by the developer are preserved on rebuild.
        bool changed = false;
        changed |= AssignClipIfEmpty(profile.hoverClip, "Shop_Hover.wav", clip => profile.hoverClip = clip);
        changed |= AssignClipIfEmpty(profile.selectClip, "Shop_Select.wav", clip => profile.selectClip = clip);
        changed |= AssignClipIfEmpty(profile.clickClip, "Shop_Click.wav", clip => profile.clickClip = clip);
        changed |= AssignClipIfEmpty(profile.navigationClip, "Shop_Navigation.wav", clip => profile.navigationClip = clip);
        changed |= AssignClipIfEmpty(profile.unlockSuccessClip, "Shop_Unlock.wav", clip => profile.unlockSuccessClip = clip);
        changed |= AssignClipIfEmpty(profile.upgradeSuccessClip, "Shop_Upgrade.wav", clip => profile.upgradeSuccessClip = clip);
        changed |= AssignClipIfEmpty(profile.equipSuccessClip, "Shop_Equip.wav", clip => profile.equipSuccessClip = clip);
        changed |= AssignClipIfEmpty(profile.insufficientStarsClip, "Shop_InsufficientStars.wav", clip => profile.insufficientStarsClip = clip);
        changed |= AssignClipIfEmpty(profile.lockedClip, "Shop_Locked.wav", clip => profile.lockedClip = clip);
        changed |= AssignClipIfEmpty(profile.maxLevelClip, "Shop_MaxLevel.wav", clip => profile.maxLevelClip = clip);
        changed |= AssignClipIfEmpty(profile.alreadyEquippedClip, "Shop_AlreadyEquipped.wav", clip => profile.alreadyEquippedClip = clip);
        changed |= AssignClipIfEmpty(profile.invalidActionClip, "Shop_InvalidAction.wav", clip => profile.invalidActionClip = clip);

        if (changed)
        {
            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();
        }
        return profile;
    }

    private static bool AssignClipIfEmpty(AudioClip current, string fileName, System.Action<AudioClip> assign)
    {
        if (current != null)
            return false;

        AudioClip clip = AssetDatabase.LoadAssetAtPath<AudioClip>(FeedbackAudioFolder + fileName);
        if (clip == null)
            return false;

        assign?.Invoke(clip);
        return true;
    }

    private static void EnsureAssetFolder(string folderPath)
    {
        if (AssetDatabase.IsValidFolder(folderPath))
            return;

        int separator = folderPath.LastIndexOf('/');
        if (separator <= 0)
            return;

        string parent = folderPath.Substring(0, separator);
        string folderName = folderPath.Substring(separator + 1);
        EnsureAssetFolder(parent);
        if (!AssetDatabase.IsValidFolder(folderPath))
            AssetDatabase.CreateFolder(parent, folderName);
    }

    private static TMP_FontAsset LoadJerseyFont()
    {
        string path = AssetDatabase.GUIDToAssetPath(JerseyFontGuid);
        if (string.IsNullOrEmpty(path))
            return null;
        return AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(path);
    }

    private static GameObject FindSceneObject(string objectName, Scene scene)
    {
        GameObject[] allObjects = Resources.FindObjectsOfTypeAll<GameObject>();
        for (int i = 0; i < allObjects.Length; i++)
        {
            GameObject candidate = allObjects[i];
            if (candidate != null && candidate.scene == scene && candidate.name == objectName)
                return candidate;
        }
        return null;
    }

    private static GameObject FindDirectChild(Transform parent, string expectedName)
    {
        if (parent == null)
            return null;
        for (int i = 0; i < parent.childCount; i++)
        {
            Transform child = parent.GetChild(i);
            if (child != null && child.name.Trim() == expectedName)
                return child.gameObject;
        }
        return null;
    }

    private static Button FindShopButton(Transform parent)
    {
        if (parent == null)
            return null;
        Button[] buttons = parent.GetComponentsInChildren<Button>(true);
        for (int i = 0; i < buttons.Length; i++)
        {
            if (buttons[i] != null && buttons[i].gameObject.name.Trim() == "ShopButton")
                return buttons[i];
        }
        return null;
    }
}
#endif
