#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Alpha-contour extractor and manual polygon cleanup tool for BA Runner parallax textures.
/// Menu: Tools / BA Runner / Shadow Profile Generator.
/// </summary>
public sealed class BAShadowProfileGeneratorWindow : EditorWindow
{
    private Material sourceMaterial;
    private Texture2D sourceTextureOverride;
    private string textureProperty = "_MainTex";
    private BackgroundShadowProfile targetProfile;
    private EnvironmentProfile environmentProfile;
    private string levelId = "Level01";
    private string layerId = "Layer1";
    private const string Layer1ReceiverSortingLayerPreset = "Road,Lane_Back,Lane_MiddleBack,Lane_MiddleFront,Lane_Front";
    private string receiverSortingLayers = Layer1ReceiverSortingLayerPreset;
    private static readonly string[] LayerOptions = { "Background", "Layer1", "Layer2", "Layer3" };

    // Source provenance prevents saving UV contours generated from a previous texture/material.
    private Material lastGeneratedMaterial;
    private Texture2D lastGeneratedTexture;
    private string lastGeneratedTexturePath;
    private bool contoursGeneratedFromAlpha;

    private int alphaThreshold = 48;
    private int minimumComponentArea = 120;
    private int maximumContours = 48;
    private int maximumVertices = 48;
    private float simplificationPixels = 2f;
    private bool temporarilyEnableReadWrite = true;

    private readonly List<WorkingContour> contours = new List<WorkingContour>();
    private int selectedContour = -1;
    private int selectedVertex = -1;
    private Rect previewRect;
    private int dragControlId;
    private bool isDragging;
    private Vector2 scroll;
    private string status = "Select a material with an alpha texture, then generate contours.";
    private MessageType statusType = MessageType.Info;

    private Texture2D SourceTexture
    {
        get
        {
            if (sourceTextureOverride != null)
                return sourceTextureOverride;
            if (sourceMaterial == null || !sourceMaterial.HasProperty(textureProperty))
                return null;
            return sourceMaterial.GetTexture(textureProperty) as Texture2D;
        }
    }

    [MenuItem("Tools/BA Runner/Shadow Profile Generator")]
    public static void Open()
    {
        BAShadowProfileGeneratorWindow window = GetWindow<BAShadowProfileGeneratorWindow>("BA Shadow Generator");
        window.minSize = new Vector2(560f, 650f);
        window.Show();
    }

    private void OnEnable()
    {
        dragControlId = GUIUtility.GetControlID(FocusType.Passive);
    }

    private void OnGUI()
    {
        scroll = EditorGUILayout.BeginScrollView(scroll);
        EditorGUILayout.LabelField("BA Shadow Profile Generator", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox(
            "Create one BackgroundShadowProfile per EnvironmentProfile layer (Level + Background/Layer1/Layer2/Layer3). " +
            "The tool reads the source texture alpha in the Editor, extracts building contours and stores normalized polygons. " +
            "No texture scanning occurs in gameplay.", MessageType.Info);

        DrawSourceSection();
        DrawDetectionSection();
        DrawProfileSection();
        DrawContourControls();
        DrawPreview();
        DrawStatus();

        EditorGUILayout.EndScrollView();
    }

    private void DrawSourceSection()
    {
        EditorGUILayout.Space(6f);
        EditorGUILayout.LabelField("1. Source", EditorStyles.boldLabel);

        EditorGUI.BeginChangeCheck();
        Material nextMaterial = (Material)EditorGUILayout.ObjectField("Material", sourceMaterial, typeof(Material), false);
        bool materialChanged = EditorGUI.EndChangeCheck();
        if (materialChanged)
        {
            sourceMaterial = nextMaterial;
            // A texture override belongs to the previous source until explicitly reassigned.
            sourceTextureOverride = null;
            ClearWorkingContoursForSourceChange("Source material changed. Texture override and previous contours were cleared.");
        }

        EditorGUI.BeginChangeCheck();
        string nextTextureProperty = EditorGUILayout.TextField("Texture Property", textureProperty);
        bool propertyChanged = EditorGUI.EndChangeCheck();
        if (propertyChanged)
        {
            textureProperty = nextTextureProperty;
            ClearWorkingContoursForSourceChange("Texture property changed. Regenerate contours for the new texture.");
        }

        EditorGUI.BeginChangeCheck();
        Texture2D nextOverride = (Texture2D)EditorGUILayout.ObjectField("Texture Override", sourceTextureOverride, typeof(Texture2D), false);
        bool overrideChanged = EditorGUI.EndChangeCheck();
        if (overrideChanged)
        {
            sourceTextureOverride = nextOverride;
            ClearWorkingContoursForSourceChange("Texture override changed. Regenerate contours before saving.");
        }

        Texture2D texture = SourceTexture;
        using (new EditorGUI.DisabledScope(true))
            EditorGUILayout.ObjectField("Resolved Texture", texture, typeof(Texture2D), false);

        temporarilyEnableReadWrite = EditorGUILayout.ToggleLeft(
            "Temporarily enable Read/Write while scanning (restore afterwards)",
            temporarilyEnableReadWrite);

        if (texture != null)
        {
            EditorGUILayout.LabelField("Resolution", $"{texture.width} × {texture.height}");
            string path = AssetDatabase.GetAssetPath(texture);
            TextureImporter importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer != null && !importer.isReadable && !temporarilyEnableReadWrite)
                EditorGUILayout.HelpBox("This texture is not Read/Write enabled. Enable the temporary option or turn on Read/Write in the texture importer.", MessageType.Warning);
        }

        EditorGUILayout.BeginHorizontal();
        if (GUILayout.Button("Generate From Alpha", GUILayout.Height(28f)))
            GenerateFromAlpha();
        if (GUILayout.Button("Clear Contours", GUILayout.Height(28f)))
        {
            contours.Clear();
            selectedContour = -1;
            selectedVertex = -1;
            contoursGeneratedFromAlpha = false;
            lastGeneratedMaterial = null;
            lastGeneratedTexture = null;
            lastGeneratedTexturePath = null;
            SetStatus("Contour list cleared.", MessageType.Info);
        }
        EditorGUILayout.EndHorizontal();

        if (contoursGeneratedFromAlpha && lastGeneratedMaterial == sourceMaterial && IsSameTextureAsset(lastGeneratedTexture, texture))
            EditorGUILayout.HelpBox("Contours match the currently selected material and texture.", MessageType.Info);
        else if (contours.Count > 0 && contoursGeneratedFromAlpha)
            EditorGUILayout.HelpBox("The current contours were generated from a different material/texture. Regenerate before saving to avoid incorrect normalized UV coordinates.", MessageType.Error);
    }

    private void DrawDetectionSection()
    {
        EditorGUILayout.Space(8f);
        EditorGUILayout.LabelField("2. Detection Settings", EditorStyles.boldLabel);
        alphaThreshold = EditorGUILayout.IntSlider("Alpha Threshold", alphaThreshold, 1, 254);
        minimumComponentArea = EditorGUILayout.IntField("Minimum Area (pixels)", minimumComponentArea);
        maximumContours = EditorGUILayout.IntSlider("Maximum Contours", maximumContours, 1, 128);
        maximumVertices = EditorGUILayout.IntSlider("Maximum Vertices / Contour", maximumVertices, 6, 128);
        simplificationPixels = EditorGUILayout.Slider("Simplification (pixels)", simplificationPixels, 0f, 12f);

        EditorGUILayout.HelpBox(
            "Tip: increase Alpha Threshold to ignore soft transparent fog/fades. Increase Minimum Area to remove tiny isolated pixels. " +
            "The tool keeps the largest outer contour of each connected opaque region; interior holes are intentionally ignored in this first version.",
            MessageType.None);
    }

    private void DrawProfileSection()
    {
        EditorGUILayout.Space(8f);
        EditorGUILayout.LabelField("3. Level / Layer Profile", EditorStyles.boldLabel);

        EditorGUI.BeginChangeCheck();
        EnvironmentProfile nextEnvironment = (EnvironmentProfile)EditorGUILayout.ObjectField(
            "Environment Profile", environmentProfile, typeof(EnvironmentProfile), false);
        bool environmentChanged = EditorGUI.EndChangeCheck();
        if (environmentChanged)
        {
            environmentProfile = nextEnvironment;
            if (environmentProfile != null)
            {
                levelId = environmentProfile.name;
                ResolveProfileForCurrentLayer();
            }
            else
            {
                targetProfile = null;
            }
        }

        EditorGUI.BeginChangeCheck();
        string nextLevelId = EditorGUILayout.TextField("Level ID", levelId);
        bool levelChanged = EditorGUI.EndChangeCheck();
        if (levelChanged)
        {
            levelId = nextLevelId;
            ResolveProfileForCurrentLayer();
        }

        int selectedLayerIndex = GetLayerOptionIndex(layerId);
        EditorGUI.BeginChangeCheck();
        selectedLayerIndex = EditorGUILayout.Popup("Parallax Layer", selectedLayerIndex, LayerOptions);
        bool layerChanged = EditorGUI.EndChangeCheck();
        if (layerChanged)
        {
            layerId = LayerOptions[Mathf.Clamp(selectedLayerIndex, 0, LayerOptions.Length - 1)];
            ResolveProfileForCurrentLayer();
        }

        EditorGUI.BeginChangeCheck();
        BackgroundShadowProfile selectedProfile = (BackgroundShadowProfile)EditorGUILayout.ObjectField(
            "Shadow Profile", targetProfile, typeof(BackgroundShadowProfile), false);
        bool profileChanged = EditorGUI.EndChangeCheck();
        if (profileChanged)
        {
            targetProfile = selectedProfile;
            if (targetProfile != null)
                LoadProfileMetadata(targetProfile);
        }

        receiverSortingLayers = EditorGUILayout.TextField("Receiver Sorting Layers", receiverSortingLayers);

        EditorGUILayout.BeginHorizontal();
        using (new EditorGUI.DisabledScope(!IsLayer1Selection()))
        {
            if (GUILayout.Button("Apply Layer 1 receiver preset"))
            {
                receiverSortingLayers = Layer1ReceiverSortingLayerPreset;
                SetStatus("Layer 1 receiver preset applied. Save or rebuild the profile to write it into caster prefabs.", MessageType.Info);
            }
        }

        using (new EditorGUI.DisabledScope(targetProfile == null || !IsLayer1Profile()))
        {
            if (GUILayout.Button("Apply preset + rebuild all casters"))
                ApplyLayer1PresetAndRebuildAllCasters();
        }
        EditorGUILayout.EndHorizontal();

        EditorGUILayout.HelpBox(
            "Create one profile per EnvironmentProfile + Parallax Layer. Each profile stores its own material entries and UV-normalized contours. " +
            "Do not duplicate a Layer 1 profile to make Layer 2; create a fresh empty profile instead.",
            MessageType.Info);

        if (environmentProfile != null)
        {
            EnvironmentLayerConfig currentConfig = GetLayerConfig(environmentProfile, layerId);
            BackgroundShadowProfile assigned = currentConfig != null ? currentConfig.shadowProfile : null;
            if (assigned != null)
            {
                bool assignedMatches = ProfileMatchesIdentity(assigned, levelId, layerId);
                EditorGUILayout.HelpBox(
                    assignedMatches
                        ? $"EnvironmentProfile link: {assigned.name} is assigned to {levelId}/{layerId}."
                        : $"WARNING: EnvironmentProfile.{layerId}.shadowProfile references '{assigned.name}', whose metadata is {assigned.levelId}/{assigned.layerId}. Use Create / Assign or Create Fresh Profile to correct the link.",
                    assignedMatches ? MessageType.Info : MessageType.Warning);
            }
            else
            {
                EditorGUILayout.HelpBox($"No Shadow Profile is assigned to {environmentProfile.name} → {layerId} yet.", MessageType.Warning);
            }
        }

        EditorGUILayout.BeginHorizontal();
        if (GUILayout.Button("Create / Assign Profile", GUILayout.Height(27f)))
            CreateOrAssignProfileForCurrentSelection(false);
        if (GUILayout.Button("Create Fresh Empty Profile", GUILayout.Height(27f)))
            CreateOrAssignProfileForCurrentSelection(true);
        EditorGUILayout.EndHorizontal();

        if (targetProfile == null)
        {
            EditorGUILayout.HelpBox("No profile selected for this level/layer. Create or assign the correct profile before saving contours.", MessageType.Warning);
        }
        else
        {
            bool identityMatches = ProfileMatchesIdentity(targetProfile, levelId, layerId);
            if (!identityMatches)
            {
                EditorGUILayout.HelpBox(
                    $"PROFILE MISMATCH: selected asset is {targetProfile.levelId}/{targetProfile.layerId}, but the current selection is {levelId}/{layerId}. Saving is blocked to prevent Layer 1 contours from entering Layer 2 (or vice versa).",
                    MessageType.Error);
            }

            if (GUILayout.Button("Use Profile Metadata"))
                LoadProfileMetadata(targetProfile);

            EditorGUI.BeginChangeCheck();
            bool runtimeEnabled = EditorGUILayout.Toggle("Runtime Shadows Enabled", targetProfile.runtimeShadowsEnabled);
            int maxCasters = EditorGUILayout.IntSlider("Max Casters / Segment", targetProfile.maxCastersPerSegment, 0, 24);
            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(targetProfile, "Change BA Shadow Runtime Settings");
                targetProfile.runtimeShadowsEnabled = runtimeEnabled;
                targetProfile.maxCastersPerSegment = maxCasters;
                EditorUtility.SetDirty(targetProfile);
            }

            int legacyEntries = CountEntriesWithUnknownLayer(targetProfile);
            EditorGUILayout.HelpBox(
                $"Profile: {targetProfile.levelId}/{targetProfile.layerId} · {targetProfile.materialEntries.Count} material entry/entries. " +
                (legacyEntries > 0
                    ? $"{legacyEntries} existing entry/entries have no source-layer provenance (created with an older toolkit). If this asset was duplicated from another layer, use Create Fresh Empty Profile."
                    : "Entries include level/layer provenance."),
                legacyEntries > 0 ? MessageType.Warning : MessageType.Info);
        }

        EditorGUILayout.BeginHorizontal();
        using (new EditorGUI.DisabledScope(targetProfile == null || !ProfileMatchesIdentity(targetProfile, levelId, layerId)))
        {
            if (GUILayout.Button("Save Contours To Profile", GUILayout.Height(30f)))
                SaveToProfile();
        }
        using (new EditorGUI.DisabledScope(targetProfile == null))
        {
            if (GUILayout.Button("Select Profile Asset", GUILayout.Height(30f)))
                Selection.activeObject = targetProfile;
        }
        EditorGUILayout.EndHorizontal();
    }

    private void DrawContourControls()
    {
        EditorGUILayout.Space(8f);
        EditorGUILayout.LabelField("4. Contour Cleanup", EditorStyles.boldLabel);

        if (contours.Count == 0)
        {
            EditorGUILayout.HelpBox("No contours yet. Run Generate From Alpha or add a manual rectangle.", MessageType.Info);
        }
        else
        {
            string[] labels = new string[contours.Count];
            for (int i = 0; i < contours.Count; i++)
                labels[i] = $"{i:00}  {contours[i].name}  |  {contours[i].pixelArea:N0}px  |  {contours[i].points.Count} vertices";
            selectedContour = Mathf.Clamp(selectedContour, 0, contours.Count - 1);
            selectedContour = EditorGUILayout.Popup("Selected Contour", selectedContour, labels);
        }

        EditorGUILayout.BeginHorizontal();
        if (GUILayout.Button("Add Manual Rectangle"))
            AddManualRectangle();
        using (new EditorGUI.DisabledScope(selectedContour < 0 || selectedContour >= contours.Count))
        {
            if (GUILayout.Button("Simplify Selected"))
                SimplifySelected();
            if (GUILayout.Button("Remove Selected"))
                RemoveSelected();
        }
        EditorGUILayout.EndHorizontal();

        EditorGUILayout.HelpBox(
            "Preview editing: drag a vertex to move it. Shift + click near an edge to insert a vertex. Right-click near a vertex to delete it. " +
            "Keep each contour simple; high vertex counts increase shadow rendering cost.",
            MessageType.None);
    }

    private void DrawPreview()
    {
        EditorGUILayout.Space(8f);
        EditorGUILayout.LabelField("5. Preview / Manual Polygon Editing", EditorStyles.boldLabel);
        Rect controlRect = GUILayoutUtility.GetRect(100f, 360f, GUILayout.ExpandWidth(true));
        EditorGUI.DrawRect(controlRect, new Color(0.075f, 0.085f, 0.10f));

        Texture2D texture = SourceTexture;
        if (texture == null)
        {
            GUI.Label(controlRect, "Assign a Material or Texture2D", EditorStyles.centeredGreyMiniLabel);
            previewRect = controlRect;
            return;
        }

        float aspect = (float)texture.width / Mathf.Max(1, texture.height);
        float width = controlRect.width;
        float height = width / aspect;
        if (height > controlRect.height)
        {
            height = controlRect.height;
            width = height * aspect;
        }

        previewRect = new Rect(
            controlRect.x + (controlRect.width - width) * 0.5f,
            controlRect.y + (controlRect.height - height) * 0.5f,
            width,
            height);

        GUI.DrawTexture(previewRect, texture, ScaleMode.StretchToFill, true);
        DrawContourOverlay();
        HandlePreviewInput();
    }

    private void DrawContourOverlay()
    {
        if (contours.Count == 0)
            return;

        Handles.BeginGUI();
        for (int contourIndex = 0; contourIndex < contours.Count; contourIndex++)
        {
            WorkingContour contour = contours[contourIndex];
            if (contour.points == null || contour.points.Count < 2)
                continue;

            bool selected = contourIndex == selectedContour;
            Handles.color = selected ? new Color(1f, 0.78f, 0.2f, 1f) : new Color(0.15f, 0.95f, 0.75f, 0.9f);
            Vector3[] line = new Vector3[contour.points.Count + 1];
            for (int i = 0; i < contour.points.Count; i++)
                line[i] = UvToGui(contour.points[i]);
            line[line.Length - 1] = line[0];
            Handles.DrawAAPolyLine(selected ? 3f : 2f, line);

            for (int vertexIndex = 0; vertexIndex < contour.points.Count; vertexIndex++)
            {
                Vector2 point = UvToGui(contour.points[vertexIndex]);
                bool active = selected && vertexIndex == selectedVertex;
                Handles.color = active ? Color.white : selected ? new Color(1f, 0.72f, 0.1f) : new Color(0.2f, 1f, 0.8f);
                Handles.DrawSolidDisc(point, Vector3.forward, active ? 4.5f : 3f);
            }
        }
        Handles.EndGUI();
    }

    private void HandlePreviewInput()
    {
        Event e = Event.current;
        if (e == null)
            return;
        bool isDragEvent = isDragging && (e.type == EventType.MouseDrag || e.type == EventType.MouseUp);
        if (!previewRect.Contains(e.mousePosition) && !isDragEvent)
            return;

        if (e.type == EventType.MouseDown && e.button == 0)
        {
            if (e.shift)
            {
                if (TryInsertVertex(e.mousePosition))
                {
                    e.Use();
                    Repaint();
                }
                return;
            }

            if (TryFindNearestVertex(e.mousePosition, 10f, out int contourIndex, out int vertexIndex))
            {
                selectedContour = contourIndex;
                selectedVertex = vertexIndex;
                isDragging = true;
                GUIUtility.hotControl = dragControlId;
                e.Use();
                Repaint();
            }
            else if (TryFindNearestContour(e.mousePosition, 12f, out int hitContour))
            {
                selectedContour = hitContour;
                selectedVertex = -1;
                Repaint();
            }
        }
        else if (e.type == EventType.MouseDown && e.button == 1)
        {
            if (TryFindNearestVertex(e.mousePosition, 10f, out int contourIndex, out int vertexIndex))
            {
                selectedContour = contourIndex;
                selectedVertex = vertexIndex;
                RemoveSelectedVertex();
                e.Use();
                Repaint();
            }
        }
        else if (e.type == EventType.MouseDrag && isDragging && GUIUtility.hotControl == dragControlId)
        {
            if (IsValidSelectedVertex())
            {
                contours[selectedContour].points[selectedVertex] = GuiToUv(e.mousePosition);
                e.Use();
                Repaint();
            }
        }
        else if (e.type == EventType.MouseUp && e.button == 0 && isDragging)
        {
            isDragging = false;
            GUIUtility.hotControl = 0;
            e.Use();
        }
    }

    private void GenerateFromAlpha()
    {
        Texture2D texture = SourceTexture;
        contours.Clear();
        selectedContour = -1;
        selectedVertex = -1;
        contoursGeneratedFromAlpha = false;
        lastGeneratedMaterial = null;
        lastGeneratedTexture = null;
        lastGeneratedTexturePath = null;

        if (sourceMaterial == null)
        {
            SetStatus("Assign the source material before generating contours.", MessageType.Error);
            return;
        }
        if (texture == null)
        {
            SetStatus("No Texture2D found. Assign a material with a texture in its Texture Property, or use Texture Override.", MessageType.Error);
            return;
        }

        try
        {
            Color32[] pixels = ReadTexturePixels(texture, out Texture2D reloadedTexture);
            if (reloadedTexture != null)
            {
                if (sourceTextureOverride == texture)
                    sourceTextureOverride = reloadedTexture;
                texture = reloadedTexture;
            }

            bool hasTransparentPixels = false;
            for (int i = 0; i < pixels.Length; i++)
            {
                if (pixels[i].a < 250)
                {
                    hasTransparentPixels = true;
                    break;
                }
            }

            if (!hasTransparentPixels)
            {
                SetStatus("The texture appears fully opaque. Alpha contour extraction cannot separate buildings. Use a texture with transparent background or prepare a dedicated alpha/shadow mask.", MessageType.Warning);
                return;
            }

            List<WorkingContour> generated = AlphaContourGenerator.Generate(
                pixels,
                texture.width,
                texture.height,
                alphaThreshold,
                Mathf.Max(1, minimumComponentArea),
                Mathf.Max(1, maximumContours),
                Mathf.Max(3, maximumVertices),
                Mathf.Max(0f, simplificationPixels));

            contours.Clear();
            contours.AddRange(generated);
            selectedContour = contours.Count > 0 ? 0 : -1;
            selectedVertex = -1;
            contoursGeneratedFromAlpha = contours.Count > 0;
            lastGeneratedMaterial = sourceMaterial;
            lastGeneratedTexture = texture;
            lastGeneratedTexturePath = AssetDatabase.GetAssetPath(texture);
            SetStatus($"Detected {contours.Count} contour(s) from {texture.width}×{texture.height} alpha mask for material '{sourceMaterial.name}'. Inspect and clean the result before saving.", contours.Count > 0 ? MessageType.Info : MessageType.Warning);
        }
        catch (Exception exception)
        {
            SetStatus("Contour extraction failed: " + exception.GetBaseException().Message, MessageType.Error);
        }
    }

    private Color32[] ReadTexturePixels(Texture2D texture, out Texture2D reloadedTexture)
    {
        reloadedTexture = texture;
        string path = AssetDatabase.GetAssetPath(texture);
        TextureImporter importer = string.IsNullOrEmpty(path) ? null : AssetImporter.GetAtPath(path) as TextureImporter;

        if (!texture.isReadable && importer == null)
            throw new InvalidOperationException("Texture is not readable and is not an imported Texture2D asset. Enable Read/Write on it first.");

        bool changedImporter = false;
        bool originalReadable = importer != null && importer.isReadable;
        Color32[] pixels = null;
        try
        {
            if (!texture.isReadable && importer != null)
            {
                if (!temporarilyEnableReadWrite)
                    throw new InvalidOperationException("Texture Read/Write is disabled. Enable the temporary Read/Write option or change the texture importer.");

                importer.isReadable = true;
                importer.SaveAndReimport();
                changedImporter = true;
                texture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            }

            pixels = texture.GetPixels32();
        }
        finally
        {
            if (changedImporter)
            {
                TextureImporter currentImporter = AssetImporter.GetAtPath(path) as TextureImporter;
                if (currentImporter != null)
                {
                    currentImporter.isReadable = originalReadable;
                    currentImporter.SaveAndReimport();
                }
            }
        }

        // Re-fetch after restoring importer settings because SaveAndReimport can
        // replace the in-memory Texture2D object in the AssetDatabase.
        if (!string.IsNullOrEmpty(path))
            reloadedTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        return pixels;
    }

    private void CreateProfileAsset()
    {
        CreateOrAssignProfileForCurrentSelection(false);
    }

    private void SaveToProfile()
    {
        if (targetProfile == null)
        {
            SetStatus("Create or assign a BackgroundShadowProfile for the selected level/layer first.", MessageType.Warning);
            return;
        }
        if (!ProfileMatchesIdentity(targetProfile, levelId, layerId))
        {
            SetStatus($"Profile mismatch: '{targetProfile.name}' is {targetProfile.levelId}/{targetProfile.layerId}, but the current selection is {levelId}/{layerId}. Create or assign the correct profile; no data was saved.", MessageType.Error);
            return;
        }
        if (sourceMaterial == null)
        {
            SetStatus("Assign the source Material so runtime can match this profile entry to the sequence material.", MessageType.Warning);
            return;
        }
        Texture2D texture = SourceTexture;
        if (texture == null)
        {
            SetStatus("No source Texture2D found.", MessageType.Warning);
            return;
        }
        if (contours.Count == 0)
        {
            SetStatus("There are no contours to save.", MessageType.Warning);
            return;
        }
        if (contoursGeneratedFromAlpha &&
            (lastGeneratedMaterial != sourceMaterial || !IsSameTextureAsset(lastGeneratedTexture, texture)))
        {
            SetStatus("The contours were generated from a different material/texture. Run Generate From Alpha again; saving has been blocked to protect normalized UV coordinates.", MessageType.Error);
            return;
        }

        string profileAssetPath = AssetDatabase.GetAssetPath(targetProfile);
        if (string.IsNullOrEmpty(profileAssetPath) || !profileAssetPath.EndsWith(".asset", StringComparison.OrdinalIgnoreCase))
        {
            SetStatus("The selected BackgroundShadowProfile must be saved as an asset inside the Assets folder.", MessageType.Error);
            return;
        }

        if (!TryGetValidatedReceiverSortingLayers(out List<string> parsedReceiverLayers, out string receiverError))
        {
            SetStatus(receiverError, MessageType.Error);
            return;
        }

        BackgroundShadowMaterialEntry entry = new BackgroundShadowMaterialEntry
        {
            sourceMaterial = sourceMaterial,
            sourceTexture = texture,
            sourceLevelId = levelId,
            sourceLayerId = layerId,
            contours = new List<BackgroundShadowContour>(contours.Count)
        };

        List<WorkingContour> ordered = new List<WorkingContour>(contours);
        ordered.Sort((a, b) => b.pixelArea.CompareTo(a.pixelArea));

        string profileFolder = Path.GetDirectoryName(profileAssetPath)?.Replace('\\', '/');
        string safeMaterialName = MakeSafeFileName(sourceMaterial.name);
        string casterFolder = $"{profileFolder}/GeneratedShadowCasters/{safeMaterialName}";
        BAShadowCasterPrefabFactory.EnsureAssetFolder(casterFolder);

        for (int i = 0; i < ordered.Count; i++)
        {
            WorkingContour contour = ordered[i];
            BackgroundShadowContour saved = new BackgroundShadowContour
            {
                contourName = contour.name,
                sourcePixelArea = contour.pixelArea,
                normalizedPoints = new List<Vector2>(contour.points)
            };

            string prefabPath = $"{casterFolder}/{safeMaterialName}_Shadow_{i:00}.prefab";
            if (!BAShadowCasterPrefabFactory.TryCreateOrUpdatePrefab(
                    saved,
                    prefabPath,
                    parsedReceiverLayers,
                    out GameObject casterPrefab,
                    out string factoryError))
            {
                SetStatus($"Could not generate caster prefab for '{contour.name}': {factoryError}", MessageType.Error);
                return;
            }

            saved.shadowCasterPrefab = casterPrefab;
            entry.contours.Add(saved);
        }

        Undo.RecordObject(targetProfile, "Save BA Shadow Contours");
        targetProfile.levelId = levelId;
        targetProfile.layerId = layerId;
        targetProfile.targetSortingLayers = parsedReceiverLayers;
        targetProfile.maxCastersPerSegment = Mathf.Clamp(targetProfile.maxCastersPerSegment, 0, 24);
        targetProfile.UpsertEntry(entry);
        EditorUtility.SetDirty(targetProfile);

        // Keep EnvironmentProfile's per-layer reference in sync with the profile being edited.
        EnvironmentLayerConfig environmentLayer = GetLayerConfig(environmentProfile, layerId);
        if (environmentProfile != null && environmentLayer != null && environmentLayer.shadowProfile != targetProfile)
        {
            Undo.RecordObject(environmentProfile, "Assign BA Shadow Profile To Environment Layer");
            environmentLayer.shadowProfile = targetProfile;
            EditorUtility.SetDirty(environmentProfile);
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        SetStatus($"Saved {entry.contours.Count} contour(s) for {levelId}/{layerId}, material '{sourceMaterial.name}', into profile '{targetProfile.name}'. Profile now contains {targetProfile.materialEntries.Count} material entry/entries.", MessageType.Info);
    }

    private void ClearWorkingContoursForSourceChange(string message)
    {
        contours.Clear();
        selectedContour = -1;
        selectedVertex = -1;
        contoursGeneratedFromAlpha = false;
        lastGeneratedMaterial = null;
        lastGeneratedTexture = null;
        lastGeneratedTexturePath = null;
        if (!string.IsNullOrEmpty(message))
            SetStatus(message, MessageType.Info);
    }

    private static bool IsSameTextureAsset(Texture2D a, Texture2D b)
    {
        if (a == b)
            return true;
        if (a == null || b == null)
            return false;
        string pathA = AssetDatabase.GetAssetPath(a);
        string pathB = AssetDatabase.GetAssetPath(b);
        return !string.IsNullOrEmpty(pathA) && pathA == pathB;
    }

    private int GetLayerOptionIndex(string value)
    {
        for (int i = 0; i < LayerOptions.Length; i++)
        {
            if (NormalizeIdentity(LayerOptions[i]) == NormalizeIdentity(value))
                return i;
        }
        return 1;
    }

    private bool IsLayer1Selection() => NormalizeIdentity(layerId) == NormalizeIdentity("Layer1");

    private static string NormalizeIdentity(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return string.Empty;
        return value.Replace(" ", string.Empty)
                    .Replace("_", string.Empty)
                    .Replace("-", string.Empty)
                    .ToLowerInvariant();
    }

    private static bool ProfileMatchesIdentity(BackgroundShadowProfile profile, string expectedLevel, string expectedLayer)
    {
        return profile != null &&
               NormalizeIdentity(profile.levelId) == NormalizeIdentity(expectedLevel) &&
               NormalizeIdentity(profile.layerId) == NormalizeIdentity(expectedLayer);
    }

    private void LoadProfileMetadata(BackgroundShadowProfile profile)
    {
        if (profile == null)
            return;
        levelId = profile.levelId;
        layerId = profile.layerId;
        receiverSortingLayers = profile.targetSortingLayers != null
            ? string.Join(",", profile.targetSortingLayers)
            : string.Empty;
        Repaint();
    }

    private void ResolveProfileForCurrentLayer()
    {
        if (environmentProfile != null)
        {
            EnvironmentLayerConfig config = GetLayerConfig(environmentProfile, layerId);
            if (config != null && config.shadowProfile != null)
            {
                if (ProfileMatchesIdentity(config.shadowProfile, levelId, layerId))
                {
                    targetProfile = config.shadowProfile;
                    receiverSortingLayers = targetProfile.targetSortingLayers != null
                        ? string.Join(",", targetProfile.targetSortingLayers)
                        : string.Empty;
                    SetStatus($"Loaded profile '{targetProfile.name}' for {levelId}/{layerId} from EnvironmentProfile.", MessageType.Info);
                }
                else
                {
                    targetProfile = null;
                    SetStatus($"The EnvironmentProfile reference for {layerId} points to a profile with mismatched metadata ({config.shadowProfile.levelId}/{config.shadowProfile.layerId}). Create a fresh profile or correct the reference.", MessageType.Warning);
                }
                return;
            }
        }

        if (targetProfile != null && !ProfileMatchesIdentity(targetProfile, levelId, layerId))
            targetProfile = null;
    }

    private void CreateOrAssignProfileForCurrentSelection(bool createFresh)
    {
        if (string.IsNullOrWhiteSpace(levelId) || string.IsNullOrWhiteSpace(layerId))
        {
            SetStatus("Level ID and Parallax Layer are required.", MessageType.Error);
            return;
        }

        EnvironmentLayerConfig layerConfig = GetLayerConfig(environmentProfile, layerId);
        if (!createFresh && layerConfig != null && layerConfig.shadowProfile != null &&
            ProfileMatchesIdentity(layerConfig.shadowProfile, levelId, layerId))
        {
            targetProfile = layerConfig.shadowProfile;
            receiverSortingLayers = targetProfile.targetSortingLayers != null
                ? string.Join(",", targetProfile.targetSortingLayers)
                : receiverSortingLayers;
            SetStatus($"Existing profile '{targetProfile.name}' loaded for {levelId}/{layerId}.", MessageType.Info);
            return;
        }

        if (!createFresh && targetProfile != null && ProfileMatchesIdentity(targetProfile, levelId, layerId))
        {
            if (layerConfig != null && layerConfig.shadowProfile != targetProfile)
            {
                Undo.RecordObject(environmentProfile, "Assign BA Shadow Profile To Environment Layer");
                layerConfig.shadowProfile = targetProfile;
                EditorUtility.SetDirty(environmentProfile);
                AssetDatabase.SaveAssets();
            }
            SetStatus($"Using selected profile '{targetProfile.name}' for {levelId}/{layerId}.", MessageType.Info);
            return;
        }

        if (createFresh && !EditorUtility.DisplayDialog(
                "Create Fresh Shadow Profile",
                $"Create a new EMPTY profile for {levelId}/{layerId}?\n\nExisting profile assets and their contours will not be deleted. The selected EnvironmentProfile layer will be linked to the new profile.",
                "Create Fresh",
                "Cancel"))
            return;

        string rootFolder = "Assets/BA_ShadowProfiles";
        if (environmentProfile != null)
        {
            string environmentPath = AssetDatabase.GetAssetPath(environmentProfile);
            string environmentFolder = Path.GetDirectoryName(environmentPath)?.Replace('\\', '/');
            if (!string.IsNullOrEmpty(environmentFolder))
                rootFolder = environmentFolder + "/ShadowProfiles";
        }

        string levelFolder = rootFolder + "/" + MakeSafeFileName(levelId);
        EnsureAssetFolderPath(levelFolder);
        string basePath = $"{levelFolder}/{MakeSafeFileName(levelId)}_{MakeSafeFileName(layerId)}_ShadowProfile.asset";
        string assetPath = createFresh ? AssetDatabase.GenerateUniqueAssetPath(basePath) : basePath;

        if (!createFresh && AssetDatabase.LoadAssetAtPath<BackgroundShadowProfile>(assetPath) != null)
        {
            BackgroundShadowProfile existing = AssetDatabase.LoadAssetAtPath<BackgroundShadowProfile>(assetPath);
            if (ProfileMatchesIdentity(existing, levelId, layerId))
            {
                targetProfile = existing;
                if (layerConfig != null)
                {
                    Undo.RecordObject(environmentProfile, "Assign BA Shadow Profile To Environment Layer");
                    layerConfig.shadowProfile = existing;
                    EditorUtility.SetDirty(environmentProfile);
                }
                receiverSortingLayers = existing.targetSortingLayers != null
                    ? string.Join(",", existing.targetSortingLayers)
                    : receiverSortingLayers;
                AssetDatabase.SaveAssets();
                SetStatus($"Loaded existing asset '{assetPath}' for {levelId}/{layerId}.", MessageType.Info);
                return;
            }

            assetPath = AssetDatabase.GenerateUniqueAssetPath(basePath);
        }

        if (!TryGetValidatedReceiverSortingLayers(out List<string> receivers, out string receiverError))
        {
            SetStatus(receiverError, MessageType.Error);
            return;
        }

        BackgroundShadowProfile newProfile = CreateInstance<BackgroundShadowProfile>();
        newProfile.levelId = levelId;
        newProfile.layerId = layerId;
        newProfile.targetSortingLayers = receivers;
        newProfile.maxCastersPerSegment = 8;
        newProfile.runtimeShadowsEnabled = true;
        newProfile.materialEntries = new List<BackgroundShadowMaterialEntry>();
        AssetDatabase.CreateAsset(newProfile, assetPath);
        targetProfile = newProfile;

        if (environmentProfile != null && layerConfig != null)
        {
            Undo.RecordObject(environmentProfile, "Assign BA Shadow Profile To Environment Layer");
            layerConfig.shadowProfile = newProfile;
            EditorUtility.SetDirty(environmentProfile);
        }

        EditorUtility.SetDirty(newProfile);
        AssetDatabase.SaveAssets();
        Selection.activeObject = newProfile;
        SetStatus($"Created clean profile '{newProfile.name}' for {levelId}/{layerId} at '{assetPath}'. The profile starts with zero material entries.", MessageType.Info);
    }

    private static EnvironmentLayerConfig GetLayerConfig(EnvironmentProfile profile, string selectedLayer)
    {
        if (profile == null)
            return null;
        switch (NormalizeIdentity(selectedLayer))
        {
            case "background": return profile.background;
            case "layer1": return profile.layer1;
            case "layer2": return profile.layer2;
            case "layer3": return profile.layer3;
            default: return null;
        }
    }

    private static int CountEntriesWithUnknownLayer(BackgroundShadowProfile profile)
    {
        if (profile == null || profile.materialEntries == null)
            return 0;
        int count = 0;
        for (int i = 0; i < profile.materialEntries.Count; i++)
        {
            BackgroundShadowMaterialEntry entry = profile.materialEntries[i];
            if (entry != null && string.IsNullOrWhiteSpace(entry.sourceLayerId))
                count++;
        }
        return count;
    }

    private static void EnsureAssetFolderPath(string assetFolder)
    {
        string normalized = assetFolder.Replace('\\', '/').TrimEnd('/');
        if (AssetDatabase.IsValidFolder(normalized))
            return;
        string[] parts = normalized.Split('/');
        if (parts.Length == 0 || parts[0] != "Assets")
            throw new InvalidOperationException("BA Shadow profiles must be created inside the Assets folder.");
        string current = "Assets";
        for (int i = 1; i < parts.Length; i++)
        {
            string next = current + "/" + parts[i];
            if (!AssetDatabase.IsValidFolder(next))
                AssetDatabase.CreateFolder(current, parts[i]);
            current = next;
        }
    }

    private bool IsLayer1Profile()
    {
        string candidate = targetProfile != null && !string.IsNullOrWhiteSpace(targetProfile.layerId)
            ? targetProfile.layerId
            : layerId;

        string normalized = (candidate ?? string.Empty)
            .Replace(" ", string.Empty)
            .Replace("_", string.Empty)
            .ToLowerInvariant();

        return normalized.Contains("layer1") || normalized.Contains("layer01");
    }

    private bool TryGetValidatedReceiverSortingLayers(out List<string> names, out string error)
    {
        names = ParseSortingLayers(receiverSortingLayers);
        return TryValidateSortingLayerNames(names, out error);
    }

    private static bool TryValidateSortingLayerNames(IList<string> names, out string error)
    {
        error = null;
        if (names == null || names.Count == 0)
        {
            error = "Receiver Sorting Layers is empty. Set at least one valid receiver layer; empty lists are not allowed because they could fall back to all Sorting Layers.";
            return false;
        }

        HashSet<string> available = new HashSet<string>(StringComparer.Ordinal);
        SortingLayer[] layers = SortingLayer.layers;
        for (int i = 0; i < layers.Length; i++)
            available.Add(layers[i].name);

        List<string> missing = new List<string>();
        for (int i = 0; i < names.Count; i++)
        {
            if (!available.Contains(names[i]))
                missing.Add(names[i]);
        }

        if (missing.Count > 0)
        {
            error = "These receiver Sorting Layers do not exist in Project Settings > Tags and Layers > Sorting Layers: " +
                    string.Join(", ", missing) + ". Check spelling/capitalization before generating casters.";
            return false;
        }

        return true;
    }

    private void ApplyLayer1PresetAndRebuildAllCasters()
    {
        if (targetProfile == null)
        {
            SetStatus("Assign a Layer 1 BackgroundShadowProfile first.", MessageType.Warning);
            return;
        }

        if (!IsLayer1Profile())
        {
            EditorUtility.DisplayDialog(
                "BA Shadow Generator",
                "The Layer 1 receiver preset is intended for a profile whose Parallax Layer is Layer1.",
                "OK");
            return;
        }

        receiverSortingLayers = Layer1ReceiverSortingLayerPreset;
        List<string> receivers = ParseSortingLayers(receiverSortingLayers);
        if (!TryValidateSortingLayerNames(receivers, out string validationError))
        {
            SetStatus(validationError, MessageType.Error);
            return;
        }

        if (targetProfile.materialEntries == null || targetProfile.materialEntries.Count == 0)
        {
            SetStatus("The selected profile has no saved material entries to rebuild.", MessageType.Warning);
            return;
        }

        string profileAssetPath = AssetDatabase.GetAssetPath(targetProfile);
        if (string.IsNullOrEmpty(profileAssetPath) || !profileAssetPath.EndsWith(".asset", StringComparison.OrdinalIgnoreCase))
        {
            SetStatus("The selected BackgroundShadowProfile must be an asset saved inside the Assets folder.", MessageType.Error);
            return;
        }

        int totalCasters = 0;
        for (int i = 0; i < targetProfile.materialEntries.Count; i++)
        {
            BackgroundShadowMaterialEntry entry = targetProfile.materialEntries[i];
            if (entry != null && entry.contours != null)
                totalCasters += entry.contours.Count;
        }

        if (totalCasters == 0)
        {
            SetStatus("The selected profile contains no saved contours to rebuild.", MessageType.Warning);
            return;
        }

        bool confirmed = EditorUtility.DisplayDialog(
            "Rebuild Layer 1 Shadow Casters",
            "This will regenerate every ShadowCaster prefab in this profile using these receiver Sorting Layers:\n\n" +
            Layer1ReceiverSortingLayerPreset.Replace(",", "\n") +
            "\n\nExisting generated prefabs for this profile will be updated. Continue?",
            "Rebuild All",
            "Cancel");

        if (!confirmed)
            return;

        string profileFolder = Path.GetDirectoryName(profileAssetPath)?.Replace('\\', '/');
        int rebuilt = 0;
        int failed = 0;

        for (int entryIndex = 0; entryIndex < targetProfile.materialEntries.Count; entryIndex++)
        {
            BackgroundShadowMaterialEntry entry = targetProfile.materialEntries[entryIndex];
            if (entry == null || entry.contours == null || entry.contours.Count == 0)
                continue;

            string materialName = entry.sourceMaterial != null
                ? entry.sourceMaterial.name
                : entry.sourceTexture != null ? entry.sourceTexture.name : null;

            if (string.IsNullOrWhiteSpace(materialName))
            {
                failed += entry.contours.Count;
                Debug.LogError($"[BA Shadow] Profile entry {entryIndex} has neither a source material nor a source texture. Its casters were not rebuilt.", targetProfile);
                continue;
            }

            string safeMaterialName = MakeSafeFileName(materialName);
            string casterFolder = $"{profileFolder}/GeneratedShadowCasters/{safeMaterialName}";
            BAShadowCasterPrefabFactory.EnsureAssetFolder(casterFolder);

            for (int contourIndex = 0; contourIndex < entry.contours.Count; contourIndex++)
            {
                BackgroundShadowContour contour = entry.contours[contourIndex];
                if (contour == null || contour.normalizedPoints == null || contour.normalizedPoints.Count < 3)
                {
                    failed++;
                    continue;
                }

                string prefabPath = $"{casterFolder}/{safeMaterialName}_Shadow_{contourIndex:00}.prefab";
                if (!BAShadowCasterPrefabFactory.TryCreateOrUpdatePrefab(
                        contour,
                        prefabPath,
                        receivers,
                        out GameObject casterPrefab,
                        out string factoryError))
                {
                    failed++;
                    Debug.LogError($"[BA Shadow] Could not rebuild '{materialName}' contour {contourIndex}: {factoryError}", targetProfile);
                    continue;
                }

                contour.shadowCasterPrefab = casterPrefab;
                rebuilt++;
            }
        }

        if (failed == 0)
        {
            Undo.RecordObject(targetProfile, "Apply Layer 1 Shadow Receiver Preset");
            targetProfile.targetSortingLayers = receivers;
            EditorUtility.SetDirty(targetProfile);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            SetStatus($"Layer 1 preset applied. Rebuilt {rebuilt} ShadowCaster prefab(s) across all material entries. Receivers: {string.Join(", ", receivers)}.", MessageType.Info);
        }
        else
        {
            // Prefabs that succeeded have already been updated. Keep the profile list
            // unchanged until the user resolves errors and runs the rebuild again.
            AssetDatabase.SaveAssets();
            SetStatus($"Rebuilt {rebuilt} caster(s), but {failed} failed. Check Console; profile receiver metadata was not changed yet. Run the rebuild again after fixing the errors.", MessageType.Error);
        }
    }

    private void AddManualRectangle()
    {
        WorkingContour contour = new WorkingContour
        {
            name = "Manual Building",
            pixelArea = 0,
            points = new List<Vector2>
            {
                new Vector2(0.35f, 0.2f),
                new Vector2(0.35f, 0.8f),
                new Vector2(0.65f, 0.8f),
                new Vector2(0.65f, 0.2f)
            }
        };
        contours.Add(contour);
        selectedContour = contours.Count - 1;
        selectedVertex = -1;
        Repaint();
    }

    private void SimplifySelected()
    {
        if (!IsValidSelectedContour()) return;
        WorkingContour contour = contours[selectedContour];
        float sourceWidth = SourceTexture != null ? SourceTexture.width : 1024f;
        float sourceHeight = SourceTexture != null ? SourceTexture.height : 1024f;
        float epsilon = simplificationPixels / Mathf.Max(sourceWidth, sourceHeight);
        contour.points = AlphaContourGenerator.SimplifyNormalized(contour.points, epsilon);
        if (contour.points.Count > maximumVertices)
            contour.points = AlphaContourGenerator.SimplifyToVertexLimit(contour.points, maximumVertices, epsilon);
        selectedVertex = -1;
        Repaint();
    }

    private void RemoveSelected()
    {
        if (!IsValidSelectedContour()) return;
        contours.RemoveAt(selectedContour);
        selectedContour = contours.Count == 0 ? -1 : Mathf.Clamp(selectedContour, 0, contours.Count - 1);
        selectedVertex = -1;
        Repaint();
    }

    private void RemoveSelectedVertex()
    {
        if (!IsValidSelectedVertex()) return;
        WorkingContour contour = contours[selectedContour];
        if (contour.points.Count <= 3)
        {
            SetStatus("A contour must retain at least three vertices.", MessageType.Warning);
            return;
        }
        contour.points.RemoveAt(selectedVertex);
        selectedVertex = -1;
    }

    private bool TryInsertVertex(Vector2 mouse)
    {
        if (contours.Count == 0)
            return false;

        float bestDistance = 11f;
        int bestContour = -1;
        int bestEdge = -1;
        Vector2 bestPoint = Vector2.zero;

        for (int c = 0; c < contours.Count; c++)
        {
            List<Vector2> points = contours[c].points;
            for (int i = 0; i < points.Count; i++)
            {
                Vector2 a = UvToGui(points[i]);
                Vector2 b = UvToGui(points[(i + 1) % points.Count]);
                Vector2 nearest = ClosestPointOnSegment(mouse, a, b);
                float distance = Vector2.Distance(mouse, nearest);
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    bestContour = c;
                    bestEdge = i;
                    bestPoint = GuiToUv(nearest);
                }
            }
        }

        if (bestContour < 0)
            return false;

        contours[bestContour].points.Insert(bestEdge + 1, bestPoint);
        selectedContour = bestContour;
        selectedVertex = bestEdge + 1;
        return true;
    }

    private bool TryFindNearestVertex(Vector2 mouse, float maxDistance, out int contourIndex, out int vertexIndex)
    {
        contourIndex = -1;
        vertexIndex = -1;
        float best = maxDistance;
        for (int c = 0; c < contours.Count; c++)
        {
            for (int v = 0; v < contours[c].points.Count; v++)
            {
                float distance = Vector2.Distance(mouse, UvToGui(contours[c].points[v]));
                if (distance < best)
                {
                    best = distance;
                    contourIndex = c;
                    vertexIndex = v;
                }
            }
        }
        return contourIndex >= 0;
    }

    private bool TryFindNearestContour(Vector2 mouse, float maxDistance, out int contourIndex)
    {
        contourIndex = -1;
        float best = maxDistance;
        for (int c = 0; c < contours.Count; c++)
        {
            List<Vector2> points = contours[c].points;
            for (int i = 0; i < points.Count; i++)
            {
                Vector2 a = UvToGui(points[i]);
                Vector2 b = UvToGui(points[(i + 1) % points.Count]);
                float distance = Vector2.Distance(mouse, ClosestPointOnSegment(mouse, a, b));
                if (distance < best)
                {
                    best = distance;
                    contourIndex = c;
                }
            }
        }
        return contourIndex >= 0;
    }

    private static Vector2 ClosestPointOnSegment(Vector2 point, Vector2 a, Vector2 b)
    {
        Vector2 ab = b - a;
        float denominator = Vector2.Dot(ab, ab);
        if (denominator < 0.00001f) return a;
        float t = Mathf.Clamp01(Vector2.Dot(point - a, ab) / denominator);
        return a + ab * t;
    }

    private Vector2 UvToGui(Vector2 uv)
    {
        return new Vector2(previewRect.x + uv.x * previewRect.width, previewRect.yMax - uv.y * previewRect.height);
    }

    private Vector2 GuiToUv(Vector2 gui)
    {
        float x = Mathf.InverseLerp(previewRect.x, previewRect.xMax, gui.x);
        float y = Mathf.InverseLerp(previewRect.yMax, previewRect.y, gui.y);
        return new Vector2(Mathf.Clamp01(x), Mathf.Clamp01(y));
    }

    private bool IsValidSelectedContour() => selectedContour >= 0 && selectedContour < contours.Count;
    private bool IsValidSelectedVertex() => IsValidSelectedContour() && selectedVertex >= 0 && selectedVertex < contours[selectedContour].points.Count;

    private void DrawStatus()
    {
        EditorGUILayout.Space(8f);
        EditorGUILayout.HelpBox(status, statusType);
    }

    private void SetStatus(string message, MessageType type)
    {
        status = message;
        statusType = type;
        Repaint();
    }

    private static List<string> ParseSortingLayers(string value)
    {
        List<string> result = new List<string>();
        if (string.IsNullOrWhiteSpace(value))
            return result;
        string[] parts = value.Split(',');
        for (int i = 0; i < parts.Length; i++)
        {
            string name = parts[i].Trim();
            if (!string.IsNullOrEmpty(name) && !result.Contains(name))
                result.Add(name);
        }
        return result;
    }

    private static string MakeSafeFileName(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return "Unnamed";
        string result = value.Trim();
        foreach (char invalid in Path.GetInvalidFileNameChars())
            result = result.Replace(invalid, '_');
        result = result.Replace(' ', '_');
        return result;
    }

    private sealed class WorkingContour
    {
        public string name;
        public int pixelArea;
        public List<Vector2> points;
    }

    private static class AlphaContourGenerator
    {
        private struct Edge
        {
            public Vector2Int a;
            public Vector2Int b;
            public Edge(Vector2Int from, Vector2Int to) { a = from; b = to; }
        }

        public static List<WorkingContour> Generate(
            Color32[] pixels,
            int width,
            int height,
            int alphaCutoff,
            int minArea,
            int maxContours,
            int maxVertices,
            float simplifyPixels)
        {
            int count = width * height;
            if (pixels == null || pixels.Length != count)
                throw new ArgumentException("Pixel buffer dimensions do not match the texture.");

            int[] labels = new int[count];
            int[] queue = new int[count];
            int label = 0;
            List<WorkingContour> result = new List<WorkingContour>();

            // Four-connected components keep diagonal-only pixels from joining two buildings.
            for (int start = 0; start < count; start++)
            {
                if (labels[start] != 0 || pixels[start].a < alphaCutoff)
                    continue;

                label++;
                int head = 0;
                int tail = 0;
                queue[tail++] = start;
                labels[start] = label;
                List<int> componentPixels = new List<int>(256);

                while (head < tail)
                {
                    int current = queue[head++];
                    componentPixels.Add(current);
                    int x = current % width;
                    int y = current / width;

                    TryEnqueue(current - 1, x > 0, pixels, labels, queue, ref tail, label, alphaCutoff);
                    TryEnqueue(current + 1, x < width - 1, pixels, labels, queue, ref tail, label, alphaCutoff);
                    TryEnqueue(current - width, y > 0, pixels, labels, queue, ref tail, label, alphaCutoff);
                    TryEnqueue(current + width, y < height - 1, pixels, labels, queue, ref tail, label, alphaCutoff);
                }

                if (componentPixels.Count < minArea)
                    continue;

                List<Vector2Int> outer = ExtractLargestBoundary(componentPixels, labels, label, width, height);
                if (outer == null || outer.Count < 3)
                    continue;

                List<Vector2> normalized = new List<Vector2>(outer.Count);
                for (int i = 0; i < outer.Count; i++)
                    normalized.Add(new Vector2(outer[i].x / (float)width, outer[i].y / (float)height));

                float epsilon = simplifyPixels / Mathf.Max(width, height);
                List<Vector2> simplified = SimplifyNormalized(normalized, epsilon);
                if (simplified.Count > maxVertices)
                    simplified = SimplifyToVertexLimit(simplified, maxVertices, Mathf.Max(epsilon, 0.0001f));

                if (simplified.Count >= 3)
                {
                    result.Add(new WorkingContour
                    {
                        name = "Building_" + result.Count.ToString("00"),
                        pixelArea = componentPixels.Count,
                        points = simplified
                    });
                }
            }

            result.Sort((a, b) => b.pixelArea.CompareTo(a.pixelArea));
            if (result.Count > maxContours)
                result.RemoveRange(maxContours, result.Count - maxContours);

            for (int i = 0; i < result.Count; i++)
                result[i].name = "Building_" + i.ToString("00");
            return result;
        }

        private static void TryEnqueue(
            int index,
            bool inBounds,
            Color32[] pixels,
            int[] labels,
            int[] queue,
            ref int tail,
            int label,
            int alphaCutoff)
        {
            if (!inBounds || labels[index] != 0 || pixels[index].a < alphaCutoff)
                return;
            labels[index] = label;
            queue[tail++] = index;
        }

        private static List<Vector2Int> ExtractLargestBoundary(
            List<int> componentPixels,
            int[] labels,
            int componentLabel,
            int width,
            int height)
        {
            List<Edge> edges = new List<Edge>(componentPixels.Count * 2);
            Dictionary<Vector2Int, List<int>> outgoing = new Dictionary<Vector2Int, List<int>>();

            for (int i = 0; i < componentPixels.Count; i++)
            {
                int index = componentPixels[i];
                int x = index % width;
                int y = index / width;

                if (y == 0 || labels[index - width] != componentLabel) AddEdge(new Vector2Int(x, y), new Vector2Int(x + 1, y), edges, outgoing);
                if (x == width - 1 || labels[index + 1] != componentLabel) AddEdge(new Vector2Int(x + 1, y), new Vector2Int(x + 1, y + 1), edges, outgoing);
                if (y == height - 1 || labels[index + width] != componentLabel) AddEdge(new Vector2Int(x + 1, y + 1), new Vector2Int(x, y + 1), edges, outgoing);
                if (x == 0 || labels[index - 1] != componentLabel) AddEdge(new Vector2Int(x, y + 1), new Vector2Int(x, y), edges, outgoing);
            }

            bool[] used = new bool[edges.Count];
            List<Vector2Int> largest = null;
            float largestArea = 0f;

            for (int edgeIndex = 0; edgeIndex < edges.Count; edgeIndex++)
            {
                if (used[edgeIndex]) continue;

                List<Vector2Int> loop = new List<Vector2Int>();
                Edge first = edges[edgeIndex];
                Vector2Int start = first.a;
                Vector2Int current = start;
                int currentEdge = edgeIndex;
                int safety = 0;

                while (safety++ <= edges.Count + 4)
                {
                    if (used[currentEdge]) break;
                    used[currentEdge] = true;
                    Edge edge = edges[currentEdge];
                    if (loop.Count == 0) loop.Add(edge.a);
                    current = edge.b;
                    if (current == start) break;
                    loop.Add(current);

                    if (!outgoing.TryGetValue(current, out List<int> candidates))
                        break;

                    int next = ChooseNextEdge(edge, candidates, edges, used);
                    if (next < 0) break;
                    currentEdge = next;
                }

                if (loop.Count >= 3 && current == start)
                {
                    float area = Mathf.Abs(SignedArea(loop));
                    if (area > largestArea)
                    {
                        largestArea = area;
                        largest = loop;
                    }
                }
            }

            return largest;
        }

        private static void AddEdge(
            Vector2Int a,
            Vector2Int b,
            List<Edge> edges,
            Dictionary<Vector2Int, List<int>> outgoing)
        {
            int index = edges.Count;
            edges.Add(new Edge(a, b));
            if (!outgoing.TryGetValue(a, out List<int> list))
            {
                list = new List<int>(2);
                outgoing.Add(a, list);
            }
            list.Add(index);
        }

        private static int ChooseNextEdge(Edge previous, List<int> candidates, List<Edge> edges, bool[] used)
        {
            Vector2Int incoming = previous.b - previous.a;
            int incomingDirection = DirectionIndex(incoming);
            int selected = -1;
            int bestRank = int.MaxValue;

            for (int i = 0; i < candidates.Count; i++)
            {
                int candidateIndex = candidates[i];
                if (used[candidateIndex]) continue;
                Vector2Int outgoing = edges[candidateIndex].b - edges[candidateIndex].a;
                int direction = DirectionIndex(outgoing);
                int turn = (direction - incomingDirection + 4) % 4;
                // Keep the filled pixels on the left: left, straight, right, reverse.
                int rank = turn == 1 ? 0 : turn == 0 ? 1 : turn == 3 ? 2 : 3;
                if (rank < bestRank)
                {
                    bestRank = rank;
                    selected = candidateIndex;
                }
            }

            return selected;
        }

        private static int DirectionIndex(Vector2Int direction)
        {
            if (direction.x > 0) return 0; // right
            if (direction.y > 0) return 1; // up
            if (direction.x < 0) return 2; // left
            return 3; // down
        }

        private static float SignedArea(List<Vector2Int> points)
        {
            double area = 0;
            for (int i = 0; i < points.Count; i++)
            {
                Vector2Int a = points[i];
                Vector2Int b = points[(i + 1) % points.Count];
                area += (double)a.x * b.y - (double)b.x * a.y;
            }
            return (float)(area * 0.5);
        }

        public static List<Vector2> SimplifyNormalized(List<Vector2> points, float epsilon)
        {
            if (points == null || points.Count <= 3 || epsilon <= 0f)
                return points == null ? new List<Vector2>() : new List<Vector2>(points);

            int farthest = 1;
            float farthestDistance = 0f;
            for (int i = 1; i < points.Count; i++)
            {
                float distance = (points[i] - points[0]).sqrMagnitude;
                if (distance > farthestDistance)
                {
                    farthestDistance = distance;
                    farthest = i;
                }
            }

            List<Vector2> firstChain = new List<Vector2>();
            for (int i = 0; i <= farthest; i++) firstChain.Add(points[i]);

            List<Vector2> secondChain = new List<Vector2>();
            for (int i = farthest; i < points.Count; i++) secondChain.Add(points[i]);
            secondChain.Add(points[0]);

            List<Vector2> first = Rdp(firstChain, epsilon);
            List<Vector2> second = Rdp(secondChain, epsilon);

            List<Vector2> result = new List<Vector2>(first.Count + second.Count - 2);
            for (int i = 0; i < first.Count; i++) result.Add(first[i]);
            for (int i = 1; i < second.Count - 1; i++) result.Add(second[i]);
            return result;
        }

        public static List<Vector2> SimplifyToVertexLimit(List<Vector2> points, int maxVertices, float startEpsilon)
        {
            List<Vector2> result = new List<Vector2>(points);
            float epsilon = Mathf.Max(0.0001f, startEpsilon);
            int iterations = 0;
            while (result.Count > maxVertices && iterations++ < 24)
            {
                epsilon *= 1.45f;
                result = SimplifyNormalized(points, epsilon);
            }

            if (result.Count > maxVertices)
            {
                List<Vector2> reduced = new List<Vector2>(maxVertices);
                for (int i = 0; i < maxVertices; i++)
                {
                    int index = Mathf.FloorToInt(i * (result.Count / (float)maxVertices));
                    reduced.Add(result[Mathf.Clamp(index, 0, result.Count - 1)]);
                }
                result = reduced;
            }

            return result;
        }

        private static List<Vector2> Rdp(List<Vector2> points, float epsilon)
        {
            if (points.Count <= 2) return new List<Vector2>(points);
            bool[] keep = new bool[points.Count];
            keep[0] = true;
            keep[points.Count - 1] = true;
            Stack<(int start, int end)> stack = new Stack<(int, int)>();
            stack.Push((0, points.Count - 1));
            float epsilonSquared = epsilon * epsilon;

            while (stack.Count > 0)
            {
                var range = stack.Pop();
                float maximum = epsilonSquared;
                int index = -1;
                for (int i = range.start + 1; i < range.end; i++)
                {
                    float distance = DistanceToSegmentSquared(points[i], points[range.start], points[range.end]);
                    if (distance > maximum)
                    {
                        maximum = distance;
                        index = i;
                    }
                }
                if (index >= 0)
                {
                    keep[index] = true;
                    stack.Push((range.start, index));
                    stack.Push((index, range.end));
                }
            }

            List<Vector2> result = new List<Vector2>();
            for (int i = 0; i < points.Count; i++)
                if (keep[i]) result.Add(points[i]);
            return result;
        }

        private static float DistanceToSegmentSquared(Vector2 point, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float lengthSquared = Vector2.Dot(ab, ab);
            if (lengthSquared < 0.0000001f) return (point - a).sqrMagnitude;
            float t = Mathf.Clamp01(Vector2.Dot(point - a, ab) / lengthSquared);
            return (point - (a + ab * t)).sqrMagnitude;
        }
    }
}
#endif
