using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.Localization.Settings;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public class DialogueManager : MonoBehaviour
{
    public RuntimeDialogueGraph CurrentRuntimeGraph;

    [Header("UI Components")]
    [SerializeField] private GameObject dialoguePanel;
    [SerializeField] private Button continueButton;
    [SerializeField] private Image backgroundImage;
    [SerializeField] private TextMeshProUGUI SpeakerNameText;
    [SerializeField] private TextMeshProUGUI ChooseOptionText;
    [SerializeField] private TextMeshProUGUI DialogueText;

    [Header("Choice Buttons")]
    [SerializeField] private RectTransform choiceButtonContainer;
    [SerializeField] private List<Button> choiceButtons = new List<Button>();

    [Header("Delay")]
    [SerializeField] private Slider delayProgressBar;

    [Header("Visual Novel Controls")]
    [SerializeField] private Button previousNodeButton;
    [SerializeField] private Button nextNodeButton;
    [SerializeField] private Button pauseNodeButton;
    [SerializeField] private Button quickSaveButton;

    private readonly List<string> navigationHistory = new List<string>();
    private int historyCursor = -1;
    private int decisionBarrierIndex = -1;
    private bool manualMode;
    private bool isShowingChoices;

    [Header("Localization")]
    [SerializeField] private string localizationTable = "LocalizationTableBARUNNER";
    [SerializeField] private string dialogueAudioTable = "DialogueAudio";


    private readonly Dictionary<string, RuntimeDialogueNode> nodeLookup =
        new Dictionary<string, RuntimeDialogueNode>();

    private RuntimeDialogueNode currentNode;

    private Coroutine autoAdvanceCoroutine;
    private Coroutine choiceLayoutRoutine;
    private Coroutine continueTransitionCoroutine;
    private Coroutine nodeSoundCoroutine;
    private int nodeSoundRequestVersion;

    private bool isOutro;
    private bool dialogueEnded;
    private bool isTransitioning;

    private int inputBlockedUntilFrame = -1;

    private float activeDelayRemaining;
    private float checkpointSaveTimer;
    private string lastDisplayedNodeID = string.Empty;

    private void Start()
    {
        dialogueEnded = false;
        isTransitioning = false;

        continueButton.gameObject.SetActive(false);
        continueButton.interactable = false;
        continueButton.onClick.RemoveListener(HandleContinueButton);
        continueButton.onClick.AddListener(HandleContinueButton);

        if (delayProgressBar != null)
        {
            delayProgressBar.gameObject.SetActive(false);
        }

        ClearChoiceButtons();
        ResolveNavigationButtons();
        ConfigureNavigationButtons();
        EnterCinematics();
    }
    private void ResolveNavigationButtons()
    {
        Button[] allButtons = FindObjectsOfType<Button>(true);
        foreach (Button candidate in allButtons)
        {
            if (candidate == null) continue;
            switch (candidate.gameObject.name)
            {
                case "PreviousNode": previousNodeButton = candidate; break;
                case "nextNode": nextNodeButton = candidate; break;
                case "pauseNode": pauseNodeButton = candidate; break;
                case "QuickSave": quickSaveButton = candidate; break;
            }
        }
    }

    private void ConfigureNavigationButtons()
    {
        BindButton(previousNodeButton, HandlePreviousNode);
        BindButton(nextNodeButton, HandleNextNode);
        BindButton(pauseNodeButton, HandlePauseNode);
        BindButton(quickSaveButton, HandleQuickSave);
        RefreshNavigationButtons();
    }

    private void BindButton(Button button, UnityEngine.Events.UnityAction callback)
    {
        if (button == null)
        {
            Debug.LogWarning("[Dialogue UI] No se encontró uno de los botones de navegación.");
            return;
        }
        button.onClick.RemoveListener(callback);
        button.onClick.AddListener(callback);
    }

    private void RefreshNavigationButtons()
    {
        bool canGoBack = historyCursor > decisionBarrierIndex + 1 && historyCursor > 0;
        if (previousNodeButton != null)
        {
            previousNodeButton.gameObject.SetActive(canGoBack);
            previousNodeButton.interactable = canGoBack && !isTransitioning;
        }
        if (nextNodeButton != null)
        {
            bool canAdvance = currentNode != null && !dialogueEnded && !isShowingChoices;
            nextNodeButton.gameObject.SetActive(canAdvance);
            nextNodeButton.interactable = canAdvance && !isTransitioning;
        }
        if (pauseNodeButton != null)
        {
            pauseNodeButton.gameObject.SetActive(currentNode != null && !dialogueEnded);
        }
        if (quickSaveButton != null)
        {
            quickSaveButton.gameObject.SetActive(currentNode != null);
            quickSaveButton.interactable = currentNode != null && !isTransitioning;
        }
    }

    private void HandlePreviousNode()
    {
        if (isTransitioning || historyCursor <= decisionBarrierIndex + 1 || historyCursor <= 0) return;
        historyCursor--;
        ShowDialogue(navigationHistory[historyCursor], -1f, false, false);
        RefreshNavigationButtons();
    }

    private void HandleNextNode()
    {
        if (isTransitioning || dialogueEnded || currentNode == null || isShowingChoices) return;
        BlockDialogueInputForCurrentFrame();
        AdvanceNode();
    }

    private void HandlePauseNode()
    {
        // El toque que activa/desactiva el modo manual no debe avanzar el diálogo.
        BlockDialogueInputForCurrentFrame();
        manualMode = !manualMode;
        if (manualMode)
        {
            if (autoAdvanceCoroutine != null) StopAutoAdvance();
        }
        else if (currentNode != null && !dialogueEnded && !isShowingChoices && currentNode.Delay > 0f)
        {
            autoAdvanceCoroutine = StartCoroutine(AutoAdvanceCoroutine(activeDelayRemaining));
        }
        RefreshNavigationButtons();
    }

    private void HandleQuickSave()
    {
        if (isTransitioning || currentNode == null || ProgressionManager.Instance == null)
            return;

        string nodeID = currentNode.NodeID;
        if (string.IsNullOrWhiteSpace(nodeID))
        {
            Debug.LogWarning("[Dialogue] QuickSave canceled: current node has no valid NodeID.", this);
            return;
        }

        StoryCheckpointStage stage = isOutro
            ? StoryCheckpointStage.Outro
            : StoryCheckpointStage.Intro;

        // SaveQuickSave now also synchronizes ProgressionManager's live campaign
        // checkpoint, so the same node can be restored without restarting the app.
        ProgressionManager.Instance.SaveQuickSave(
            stage,
            nodeID,
            activeDelayRemaining,
            dialogueEnded
        );

        RefreshNavigationButtons();
    }

    private bool IsChoiceAvailable(
       ChoiceData choice
   )
    {
        if (choice == null)
            return false;

        if (choice.MinStarsRequired <= 0)
            return true;

        if (ProgressionManager.Instance == null)
            return false;

        int stars =
            ProgressionManager.Instance
                .GetCurrentLevelResultStars();

        bool available =
            stars >= choice.MinStarsRequired;

        Debug.Log(
            $"[Choice Requirement] " +
            $"{choice.ChoiceText} | " +
            $"Stars: {stars} | " +
            $"Required: {choice.MinStarsRequired} | " +
            $"Available: {available}"
        );

        return available;
    }
    private List<ChoiceData> GetAvailableChoices(
    List<ChoiceData> choices
)
    {
        List<ChoiceData> availableChoices =
            new List<ChoiceData>();

        if (choices == null)
            return availableChoices;

        foreach (ChoiceData choice in choices)
        {
            if (IsChoiceAvailable(choice))
            {
                availableChoices.Add(choice);
            }
        }

        return availableChoices;
    }
    private string GetLocalizedText(string key)
    {
        if (string.IsNullOrWhiteSpace(key))
            return string.Empty;

        string cleanKey = key.Trim();

        string localizedText =
            LocalizationSettings.StringDatabase.GetLocalizedString(
                localizationTable,
                cleanKey
            );

        if (string.IsNullOrWhiteSpace(localizedText))
        {
            Debug.LogWarning(
                $"[Localization] No se encontró traducción para " +
                $"'{cleanKey}' en la tabla '{localizationTable}'."
            );

            return $"[{cleanKey}]";
        }

        return localizedText;
    }
    private void EnterCinematics()
    {
        if (GameManager.Instance == null)
        {

            return;
        }

        isOutro = GameManager.Instance.IsOutro;

        if (ProgressionManager.Instance != null)
        {
            StoryCheckpointStage expectedStage =
                isOutro ? StoryCheckpointStage.Outro : StoryCheckpointStage.Intro;

            // Do not overwrite a valid checkpoint when entering Cinematics to continue.
            // A new level/brand-new story already has an empty checkpoint for its stage.
            if (!ProgressionManager.Instance.HasCheckpointForStage(expectedStage))
            {
                ProgressionManager.Instance.SaveStoryCheckpoint(
                    expectedStage,
                    string.Empty,
                    0f,
                    false
                );
                ProgressionManager.Instance.SaveAutoSave(
                    expectedStage,
                    string.Empty,
                    0f,
                    false
                );
            }
        }

        SetRuntimeGraphFromLevel();
        PlayCinematicMusic();

        if (CurrentRuntimeGraph == null)
        {
            if (isOutro)
            {
                if (ProgressionManager.Instance == null)
                {
                    return;
                }

                ProgressionManager.Instance.AdvanceLevel();
            }
            else
            {
                LoadGameplay();
            }

            return;
        }

        InitializeNode();
    }

    private void SetRuntimeGraphFromLevel()
    {
        if (ProgressionManager.Instance == null)
        {
            Debug.LogError(
                "[Dialogue] ProgressionManager.Instance es null."
            );

            CurrentRuntimeGraph = null;
            return;
        }

        Level_Scriptable currentLevel =
            ProgressionManager.Instance.CurrentLevel;

        if (currentLevel == null)
        {
            CurrentRuntimeGraph = null;
            return;
        }

        LevelModeDefinition modeDefinition = ProgressionManager.Instance.CurrentModeDefinition;

        CurrentRuntimeGraph = modeDefinition != null
            ? (isOutro ? modeDefinition.outroDialogueGraph : modeDefinition.introDialogueGraph)
            : (isOutro ? currentLevel.outroDialogueGraph : currentLevel.introDialogueGraph);
    }

    private void InitializeNode()
    {
        if (CurrentRuntimeGraph == null)
        {
            EndDialogue();
            return;
        }

        dialogueEnded = false;
        isTransitioning = false;

        nodeLookup.Clear();

        foreach (RuntimeDialogueNode node in CurrentRuntimeGraph.AllNodes)
        {
            if (node == null)
                continue;

            if (string.IsNullOrWhiteSpace(node.NodeID))
            {
                Debug.LogWarning(
                    "[Dialogue] Se encontró un nodo sin NodeID."
                );

                continue;
            }

            string nodeID = node.NodeID.Trim();

            nodeLookup[nodeID] = node;
        }

        ValidateGraphConnections();

        StoryCheckpointStage expectedStage =
            isOutro ? StoryCheckpointStage.Outro : StoryCheckpointStage.Intro;

        ProgressionManager progression = ProgressionManager.Instance;
        bool canRestoreCheckpoint =
            progression != null &&
            progression.HasCheckpointForStage(expectedStage) &&
            !string.IsNullOrWhiteSpace(progression.StoryCheckpointNodeID) &&
            nodeLookup.ContainsKey(progression.StoryCheckpointNodeID);

        if (canRestoreCheckpoint)
        {
            Debug.Log(
                $"[Dialogue] Restoring checkpoint | Campaign={progression.ActiveCampaignMode} | " +
                $"Level={progression.CurrentLevel?.LevelID ?? "NULL"} | " +
                $"Stage={expectedStage} | Node={progression.StoryCheckpointNodeID} | " +
                $"Delay={progression.StoryCheckpointRemainingDelay:F2}s | " +
                $"DialogueEnded={progression.StoryCheckpointDialogueEnded}", this);

            ShowDialogue(
                progression.StoryCheckpointNodeID,
                progression.StoryCheckpointRemainingDelay,
                progression.StoryCheckpointDialogueEnded
            );
            return;
        }

        if (progression != null &&
            progression.HasCheckpointForStage(expectedStage) &&
            !string.IsNullOrWhiteSpace(progression.StoryCheckpointNodeID) &&
            !nodeLookup.ContainsKey(progression.StoryCheckpointNodeID))
        {
            Debug.LogError(
                $"[Dialogue] Saved checkpoint node '{progression.StoryCheckpointNodeID}' " +
                $"does not exist in the active {progression.ActiveCampaignMode} graph for " +
                $"{progression.CurrentLevel?.LevelID ?? "unknown level"}. Falling back to EntryNode '{CurrentRuntimeGraph.EntryNodeID}'.",
                this);
        }

        if (!string.IsNullOrWhiteSpace(CurrentRuntimeGraph.EntryNodeID))
        {
            ShowDialogue(CurrentRuntimeGraph.EntryNodeID.Trim());
        }
        else
        {
            EndDialogue();
        }
    }

    private void ValidateGraphConnections()
    {
        if (CurrentRuntimeGraph == null)
            return;

        foreach (RuntimeDialogueNode node in CurrentRuntimeGraph.AllNodes)
        {
            if (node == null)
                continue;

            if (!string.IsNullOrWhiteSpace(node.NextNodeID))
            {
                string nextNodeID =
                    node.NextNodeID.Trim();
            }

            if (node.Choices == null)
                continue;

            foreach (ChoiceData choice in node.Choices)
            {
                if (choice == null ||
                    string.IsNullOrWhiteSpace(choice.DestinationNodeID))
                {
                    continue;
                }

                string destination =
                    choice.DestinationNodeID.Trim();

                if (!nodeLookup.ContainsKey(destination))
                {
                    Debug.LogError(
                        $"[Dialogue Validation] La elección " +
                        $"'{choice.ChoiceText}' del nodo '{node.NodeID}' " +
                        $"apunta al nodo inexistente '{destination}'."
                    );
                }
            }
        }
    }

    private void ShowDialogue(string nodeID, float restoreRemainingDelay = -1f, bool resumeAsDialogueEnded = false, bool recordHistory = true)
    {


        if (string.IsNullOrWhiteSpace(nodeID))
        {
            Debug.LogWarning(
                "[Dialogue] Se intentó mostrar un NodeID vacío."
            );

            EndDialogue();
            return;
        }

        nodeID = nodeID.Trim();

        if (!nodeLookup.TryGetValue(
                nodeID,
                out RuntimeDialogueNode node
            ))
        {
            Debug.LogError(
                $"[Dialogue] No se encontró el nodo '{nodeID}'."
            );

            EndDialogue();
            return;
        }
        StopAutoAdvance();
        StopPendingNodeSound();
        StopCurrentNodeSFX();
        currentNode = node;
        lastDisplayedNodeID = currentNode.NodeID;
        if (recordHistory)
        {
            if (historyCursor < navigationHistory.Count - 1)
                navigationHistory.RemoveRange(historyCursor + 1, navigationHistory.Count - historyCursor - 1);
            if (navigationHistory.Count == 0 || navigationHistory[navigationHistory.Count - 1] != currentNode.NodeID)
            {
                navigationHistory.Add(currentNode.NodeID);
                historyCursor = navigationHistory.Count - 1;
            }
        }
        isShowingChoices = false;
        dialogueEnded = false;
        activeDelayRemaining = currentNode.Delay;
        checkpointSaveTimer = 0f;

        if (dialoguePanel != null)
        {
            dialoguePanel.SetActive(true);
        }

        continueButton.gameObject.SetActive(false);
        continueButton.interactable = false;

        if (backgroundImage != null)
        {
            backgroundImage.sprite = currentNode.Image;

            backgroundImage.gameObject.SetActive(
                currentNode.Image != null
            );
        }

        if (SpeakerNameText != null)
        {
            SpeakerNameText.text =
                currentNode.SpeakerName;
        }

        if (DialogueText != null)
        {
            DialogueText.text =
                GetLocalizedText(currentNode.DialogueText);
        }

        if (!resumeAsDialogueEnded)
            PlayNodeAudio(currentNode);


        ClearChoiceButtons();
        if (ChooseOptionText != null)
            ChooseOptionText.gameObject.SetActive(false);

        if (resumeAsDialogueEnded)
        {
            EndDialogue();
            RefreshNavigationButtons();
            return;
        }

        List<ChoiceData> availableChoices =
            GetAvailableChoices(
                currentNode.Choices
            );

        if (availableChoices.Count > 0)
        {
            isShowingChoices = true;
            SetupChoiceButtons(availableChoices);
            RefreshNavigationButtons();
            return;
        }


        if (currentNode.Delay > 0f)
        {
            float delayToUse = restoreRemainingDelay >= 0f
                ? Mathf.Clamp(restoreRemainingDelay, 0f, currentNode.Delay)
                : currentNode.Delay;

            activeDelayRemaining = delayToUse;
            if (!manualMode)
                autoAdvanceCoroutine = StartCoroutine(AutoAdvanceCoroutine(delayToUse));
        }
        RefreshNavigationButtons();
    }

    private void SetupChoiceButtons(
        List<ChoiceData> choices
    )
    {
        ChooseOptionText.gameObject.SetActive(true);
        ClearChoiceButtons();

        if (choices == null || choices.Count == 0)
        {
            EndDialogue();
            return;
        }

        bool choicesAreExclusive =
            currentNode != null &&
            currentNode.ChoicesAreExclusive;

        int activeButtonCount =
            Mathf.Min(
                choices.Count,
                choiceButtons.Count
            );

        for (int i = 0; i < activeButtonCount; i++)
        {
            ChoiceData capturedChoice = choices[i];
            Button button = choiceButtons[i];


            button.gameObject.SetActive(true);
            button.interactable = true;
            button.onClick.RemoveAllListeners();

            TextMeshProUGUI buttonText =
                button.GetComponentInChildren<TextMeshProUGUI>();

            if (buttonText != null &&
                capturedChoice != null)
            {
                buttonText.text =
                    GetLocalizedText(capturedChoice.ChoiceText);
            }

            button.onClick.AddListener(() =>
            {
                BlockDialogueInputForCurrentFrame();

                if (capturedChoice == null)
                {
                    Debug.LogError(
                        "[Dialogue] La ChoiceData seleccionada es null."
                    );

                    EndDialogue();
                    return;
                }

                Debug.Log(
                    $"[Choice] Elegida: '{capturedChoice.ChoiceText}'"
                );

                ClearChoiceButtons();
                isShowingChoices = false;
                decisionBarrierIndex = historyCursor;
                ChooseOptionText.gameObject.SetActive(false);
                RefreshNavigationButtons();

                if (ProgressionManager.Instance == null)
                {
                    Debug.LogError(
                        "[Dialogue] ProgressionManager.Instance es null."
                    );

                    EndDialogue();
                    return;
                }

                ProgressionManager.Instance.ApplyChoice(
                    capturedChoice,
                    choices,
                    choicesAreExclusive
                );

                // Persist the choice flags into the current AutoSave immediately.
                // Without this, a quit before Continue could reload an older slot
                // and overwrite the newly selected global flags.
                SaveCurrentStoryCheckpoint();

                if (capturedChoice.FlagsToSet != null &&
                    capturedChoice.FlagsToSet.Count > 0)
                {
                    string firstFlag =
                        capturedChoice.FlagsToSet[0];

                    Debug.Log(
                        $"[Flags] HasFlag {firstFlag}: " +
                        $"{ProgressionManager.Instance.HasFlag(firstFlag)}"
                    );
                }

                if (capturedChoice.EndsCinematic)
                {
                    FinishAfterChoice(
                        capturedChoice
                    );

                    return;
                }

                AdvanceNodeByChoice(capturedChoice);
            });
        }

        SetupExplicitNavigation(activeButtonCount);

        if (activeButtonCount > 0)
        {
            Button firstButton =
                choiceButtons[0];

            if (firstButton != null &&
                firstButton != continueButton &&
                firstButton.gameObject.activeInHierarchy)
            {
                RefreshChoiceLayoutAfterLayout(
                    firstButton.gameObject
                );
            }
        }
    }

    private void SetupExplicitNavigation(
        int activeButtonCount
    )
    {
        if (activeButtonCount <= 0)
            return;

        for (int i = 0; i < activeButtonCount; i++)
        {
            Button current = choiceButtons[i];

            if (current == null ||
                current == continueButton)
            {
                continue;
            }

            Button previous =
                choiceButtons[
                    (i - 1 + activeButtonCount) %
                    activeButtonCount
                ];

            Button next =
                choiceButtons[
                    (i + 1) %
                    activeButtonCount
                ];

            Navigation navigation =
                new Navigation
                {
                    mode = Navigation.Mode.Explicit,
                    selectOnUp = previous,
                    selectOnLeft = previous,
                    selectOnDown = next,
                    selectOnRight = next
                };

            current.navigation = navigation;
        }
    }

    private void ClearChoiceButtons()
    {
        StopChoiceLayoutRefresh();

        foreach (Button button in choiceButtons)
        {
            if (button == null ||
                button == continueButton)
            {
                continue;
            }

            button.onClick.RemoveAllListeners();
            button.interactable = false;
            button.gameObject.SetActive(false);
        }
    }

    private void EndDialogue()
    {
        StopAutoAdvance();
        StopPendingNodeSound();
        StopCurrentNodeSFX();
        ClearChoiceButtons();
        if (ChooseOptionText != null)
            ChooseOptionText.gameObject.SetActive(false);

        if (ProgressionManager.Instance != null &&
            !string.IsNullOrWhiteSpace(lastDisplayedNodeID))
        {
            StoryCheckpointStage stage =
                isOutro ? StoryCheckpointStage.Outro : StoryCheckpointStage.Intro;

            ProgressionManager.Instance.SaveStoryCheckpoint(
                stage,
                lastDisplayedNodeID,
                0f,
                true
            );

            ProgressionManager.Instance.SaveAutoSave(
                stage,
                lastDisplayedNodeID,
                0f,
                true
            );
        }

        currentNode = null;
        activeDelayRemaining = 0f;
        dialogueEnded = true;
        isTransitioning = false;

        /*
         * Solo impide que el input usado para cerrar el último
         * nodo active Continue durante este mismo frame.
         */
        BlockDialogueInputForCurrentFrame();

        if (continueButton == null)
        {
            Debug.LogError(
                "[Dialogue] Continue Button no está asignado."
            );

            return;
        }

        continueButton.gameObject.SetActive(true);
        continueButton.interactable = true;
        RefreshNavigationButtons();

        Debug.Log(
            $"[Dialogue] Diálogo finalizado. " +
            $"Continue disponible. IsOutro: {isOutro}"
        );

        RefreshChoiceLayoutAfterLayout(
            continueButton.gameObject
        );
    }

    private void AdvanceNodeByChoice(
        ChoiceData choice
    )
    {
        StopAutoAdvance();

        if (choice == null)
        {
            Debug.LogError(
                "[Dialogue] AdvanceNodeByChoice recibió una ChoiceData null."
            );

            EndDialogue();
            return;
        }

        string destination = null;

        if (!string.IsNullOrWhiteSpace(
                choice.DestinationNodeID
            ))
        {
            destination =
                choice.DestinationNodeID.Trim();
        }
        else if (
            currentNode != null &&
            !string.IsNullOrWhiteSpace(
                currentNode.NextNodeID
            )
        )
        {
            destination =
                currentNode.NextNodeID.Trim();
        }

        if (string.IsNullOrWhiteSpace(destination))
        {
            Debug.Log(
                $"[Dialogue] La elección '{choice.ChoiceText}' " +
                "termina la cinemática."
            );

            EndDialogue();
            return;
        }

        if (!nodeLookup.ContainsKey(destination))
        {
            Debug.LogError(
                $"[Dialogue] La elección '{choice.ChoiceText}' apunta al nodo " +
                $"inexistente '{destination}'. Se finalizará la cinemática."
            );

            EndDialogue();
            return;
        }

        Debug.Log(
            $"[Dialogue] La elección '{choice.ChoiceText}' continúa hacia " +
            $"el nodo '{destination}'."
        );

        ShowDialogue(destination);
        if (ProgressionManager.Instance != null)
            ProgressionManager.Instance.SaveAutoSave(
                isOutro ? StoryCheckpointStage.Outro : StoryCheckpointStage.Intro,
                currentNode != null ? currentNode.NodeID : destination,
                activeDelayRemaining, false
            );
    }

    private void AdvanceNode()
    {
        StopAutoAdvance();

        if (currentNode == null)
            return;

        if (!string.IsNullOrWhiteSpace(
                currentNode.NextNodeID
            ))
        {
            ShowDialogue(
                currentNode.NextNodeID.Trim()
            );
        }
        else
        {
            EndDialogue();
        }
    }

    private IEnumerator AutoAdvanceCoroutine(
        float delay
    )
    {
        float elapsed = 0f;
        float safeDelay = Mathf.Max(0f, delay);
        activeDelayRemaining = safeDelay;

        float originalDelay = currentNode != null
            ? Mathf.Max(0f, currentNode.Delay)
            : safeDelay;
        float elapsedBeforeRestore = Mathf.Max(0f, originalDelay - safeDelay);

        if (delayProgressBar != null)
        {
            delayProgressBar.gameObject.SetActive(true);
            delayProgressBar.value = originalDelay <= 0f
                ? 1f
                : Mathf.Clamp01(elapsedBeforeRestore / originalDelay);
        }

        while (elapsed < safeDelay)
        {
            float delta = Time.deltaTime;
            elapsed += delta;
            activeDelayRemaining = Mathf.Max(0f, safeDelay - elapsed);

            if (delayProgressBar != null)
            {
                delayProgressBar.value = originalDelay <= 0f
                    ? 1f
                    : Mathf.Clamp01((elapsedBeforeRestore + elapsed) / originalDelay);
            }

            yield return null;
        }

        activeDelayRemaining = 0f;
        if (delayProgressBar != null)
            delayProgressBar.gameObject.SetActive(false);

        autoAdvanceCoroutine = null;
        AdvanceNode();
    }

    private void StopAutoAdvance()
    {
        if (autoAdvanceCoroutine != null)
        {
            StopCoroutine(autoAdvanceCoroutine);
            autoAdvanceCoroutine = null;
        }

        if (delayProgressBar != null)
        {
            delayProgressBar.gameObject.SetActive(false);
        }
    }

    private void RefreshChoiceLayoutAfterLayout(GameObject target)
    {
        if (target == null)
            return;

        if (choiceLayoutRoutine != null)
        {
            StopCoroutine(choiceLayoutRoutine);
            choiceLayoutRoutine = null;
        }

        choiceLayoutRoutine = StartCoroutine(RefreshChoiceLayoutRoutine());
    }

    private IEnumerator RefreshChoiceLayoutRoutine()
    {
        yield return null;
        Canvas.ForceUpdateCanvases();

        if (choiceButtonContainer != null &&
            choiceButtonContainer.gameObject.activeInHierarchy)
        {
            LayoutRebuilder.ForceRebuildLayoutImmediate(choiceButtonContainer);
        }

        yield return new WaitForEndOfFrame();
        Canvas.ForceUpdateCanvases();
        choiceLayoutRoutine = null;
    }

    private void PlayCinematicMusic()
    {
        if (ProgressionManager.Instance == null)
            return;

        Level_Scriptable level =
            ProgressionManager.Instance.CurrentLevel;

        if (level == null)
            return;

        LevelModeDefinition modeDefinition = ProgressionManager.Instance.CurrentModeDefinition;
        AudioClip clip = modeDefinition != null
            ? (isOutro ? modeDefinition.outroMusic : modeDefinition.introMusic)
            : (isOutro ? level.outroMusic : level.introMusic);

        if (AudioManager.Instance != null)
        {
            AudioManager.Instance.PlayMusic(clip);
        }
    }

    private void PlayNodeAudio(
    RuntimeDialogueNode node
)
    {
        if (node == null)
            return;


        AudioManager audioManager =
            AudioManager.Instance;

        if (audioManager == null)
            return;


        // =====================================================
        // MUSIC
        // =====================================================

        /*
         * Igual que antes:
         *
         * Music != null
         * → cambia la música.
         *
         * Music == null
         * → conserva la música actual.
         */

        if (node.Music != null)
        {
            audioManager.PlayMusic(
                node.Music
            );
        }


        // =====================================================
        // PREPARE SFX / VOICE
        // =====================================================

        float safeDelay =
            Mathf.Max(
                0f,
                node.SoundEffectDelay
            );

        float safeVolume =
            Mathf.Clamp01(
                node.SoundEffectVolume
            );


        /*
         * Cada nueva petición recibe una versión.
         *
         * Si avanzamos de nodo mientras el audio
         * localizado está cargando, esa petición
         * deja de ser válida.
         */
        int requestVersion =
            nodeSoundRequestVersion;

        string sourceNodeID =
            node.NodeID;


        // =====================================================
        // LOCALIZED AUDIO
        // =====================================================

        /*
         * La KEY tiene prioridad sobre el AudioClip
         * directo.
         *
         * Esto permite:
         *
         * SoundEffectKey = "voice_driver_01"
         * SoundEffect = null
         *
         * y funcionará perfectamente.
         */

        if (
            !string.IsNullOrWhiteSpace(
                node.SoundEffectKey
            )
        )
        {
            nodeSoundCoroutine =
                StartCoroutine(
                    PlayLocalizedNodeSound(
                        sourceNodeID,
                        node.SoundEffectKey.Trim(),
                        safeDelay,
                        safeVolume,
                        requestVersion
                    )
                );

            return;
        }


        // =====================================================
        // DIRECT AUDIO FALLBACK
        // =====================================================

        /*
         * Si no hay key localizada usamos el
         * sistema antiguo.
         */

        if (node.SoundEffect == null)
            return;


        if (safeDelay <= 0f)
        {
            audioManager.PlayDialogueSFX(
                node.SoundEffect,
                safeVolume
            );

            return;
        }


        nodeSoundCoroutine =
            StartCoroutine(
                PlayDirectNodeSoundAfterDelay(
                    sourceNodeID,
                    node.SoundEffect,
                    safeDelay,
                    safeVolume,
                    requestVersion
                )
            );
    }


    // =========================================================
    // LOCALIZED NODE AUDIO
    // =========================================================

    private IEnumerator PlayLocalizedNodeSound(
        string sourceNodeID,
        string key,
        float delay,
        float volume,
        int requestVersion
    )
    {
        // =====================================================
        // DELAY
        // =====================================================

        if (delay > 0f)
        {
            yield return new WaitForSeconds(
                delay
            );
        }


        // =====================================================
        // VALIDATE NODE
        // =====================================================

        if (
            !IsNodeSoundRequestValid(
                sourceNodeID,
                requestVersion
            )
        )
        {
            yield break;
        }


        // =====================================================
        // LOAD LOCALIZED AUDIO
        // =====================================================

        var operation =
            LocalizationSettings
                .AssetDatabase
                .GetLocalizedAssetAsync<AudioClip>(
                    dialogueAudioTable,
                    key
                );


        yield return operation;


        // =====================================================
        // VALIDATE AGAIN AFTER ASYNC LOAD
        // =====================================================

        /*
         * Es posible que el jugador haya avanzado
         * de nodo mientras Unity cargaba el AudioClip.
         */

        if (
            !IsNodeSoundRequestValid(
                sourceNodeID,
                requestVersion
            )
        )
        {
            yield break;
        }


        AudioClip localizedClip =
            operation.Result;


        // =====================================================
        // FAILED
        // =====================================================

        if (localizedClip == null)
        {
            Debug.LogWarning(
                $"[Dialogue Audio Localization] " +
                $"No se encontró AudioClip para " +
                $"Key '{key}' en tabla " +
                $"'{dialogueAudioTable}'."
            );

            nodeSoundCoroutine = null;

            yield break;
        }


        // =====================================================
        // PLAY
        // =====================================================

        if (AudioManager.Instance != null)
        {
            AudioManager.Instance
                .PlayDialogueSFX(
                    localizedClip,
                    volume
                );
        }


        Debug.Log(
            $"[Dialogue Audio] " +
            $"Node: {sourceNodeID} | " +
            $"Key: {key} | " +
            $"Locale: " +
            $"{LocalizationSettings.SelectedLocale?.Identifier.Code} | " +
            $"Clip: {localizedClip.name}"
        );


        nodeSoundCoroutine = null;
    }


    // =========================================================
    // DIRECT NODE AUDIO
    // =========================================================

    private IEnumerator PlayDirectNodeSoundAfterDelay(
        string sourceNodeID,
        AudioClip clip,
        float delay,
        float volume,
        int requestVersion
    )
    {
        yield return new WaitForSeconds(
            delay
        );


        if (
            !IsNodeSoundRequestValid(
                sourceNodeID,
                requestVersion
            )
        )
        {
            yield break;
        }


        if (clip == null)
        {
            nodeSoundCoroutine = null;
            yield break;
        }


        if (AudioManager.Instance == null)
        {
            nodeSoundCoroutine = null;
            yield break;
        }


        AudioManager.Instance
            .PlayDialogueSFX(
                clip,
                volume
            );


        nodeSoundCoroutine = null;
    }


    // =========================================================
    // VALIDATE SOUND REQUEST
    // =========================================================

    private bool IsNodeSoundRequestValid(
        string sourceNodeID,
        int requestVersion
    )
    {
        /*
         * Se canceló/reemplazó esta petición.
         */
        if (
            requestVersion !=
            nodeSoundRequestVersion
        )
        {
            return false;
        }


        /*
         * Ya no hay nodo actual.
         */
        if (currentNode == null)
            return false;


        /*
         * Cambiamos de nodo.
         */
        if (
            currentNode.NodeID !=
            sourceNodeID
        )
        {
            return false;
        }


        return true;
    }


    // =========================================================
    // STOP CURRENT SFX
    // =========================================================

    private void StopCurrentNodeSFX()
    {
        if (AudioManager.Instance == null)
            return;


        AudioManager.Instance
            .StopDialogueSFX();
    }


    // =========================================================
    // STOP PENDING NODE SOUND
    // =========================================================

    private void StopPendingNodeSound()
    {
        /*
         * Invalida cualquier petición de audio
         * que estuviera esperando delay o cargándose
         * desde Localization.
         */
        nodeSoundRequestVersion++;


        if (nodeSoundCoroutine != null)
        {
            StopCoroutine(
                nodeSoundCoroutine
            );

            nodeSoundCoroutine = null;
        }
    }


    private void HandleContinueButton()
    {


        if (IsDialogueInputBlocked())
        {

            return;
        }

        if (!dialogueEnded)
        {

            return;
        }

        if (isTransitioning)
        {
            return;
        }

        if (continueTransitionCoroutine != null)
        {
            StopCoroutine(continueTransitionCoroutine);
        }

        continueTransitionCoroutine = StartCoroutine(
            ContinueTransitionRoutine()
        );
    }

    /*
     * Se conserva como método público por si algún otro objeto
     * ya lo invoca, pero redirige al mismo flujo seguro.
     */
    public void OnContinuePressed()
    {
        HandleContinueButton();
    }

    private IEnumerator ContinueTransitionRoutine()
    {
        isTransitioning = true;

        if (continueButton != null)
        {
            continueButton.interactable = false;
        }

        StopChoiceLayoutRefresh();

        /*
         * Dejamos terminar por completo el evento de UI antes
         * de cambiar de estado o cargar otra escena.
         */
        yield return null;

        continueTransitionCoroutine = null;


        try
        {
            if (isOutro)
            {
                if (ProgressionManager.Instance == null)
                {
                    RestoreContinueButton();
                    yield break;
                }

                ProgressionManager.Instance.AdvanceLevel();
            }
            else
            {
                LoadGameplay();
            }
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
            RestoreContinueButton();
        }
    }

    private void RestoreContinueButton()
    {
        isTransitioning = false;

        if (continueButton != null)
        {
            continueButton.gameObject.SetActive(true);
            continueButton.interactable = true;
        }

        RefreshChoiceLayoutAfterLayout(
            continueButton != null
                ? continueButton.gameObject
                : null
        );
    }

    private void LoadGameplay()
    {
        if (GameManager.Instance == null)
        {
            Debug.LogError(
                "[Dialogue] GameManager.Instance es null."
            );

            RestoreContinueButton();
            return;
        }

        if (ProgressionManager.Instance != null)
        {
            ProgressionManager.Instance.SaveStoryCheckpoint(StoryCheckpointStage.Gameplay, string.Empty, 0f, false);
            ProgressionManager.Instance.SaveAutoSave(StoryCheckpointStage.Gameplay, string.Empty, 0f, false);
        }

        GameManager.Instance.IsOutro = false;
        GameManager.Instance.ChangeState(GameState.Playing);
        SceneManager.LoadScene("SampleScene");
    }

    private void Update()
    {
        if (isTransitioning || IsDialogueInputBlocked() || dialogueEnded || currentNode == null)
            return;

        if (GameManager.Instance != null &&
            GameManager.Instance.CurrentState == GameState.Pause)
            return;

        // El toque global sigue avanzando tanto en modo automático como manual.
        // En modo manual no existe avance por temporizador, pero el jugador puede
        // avanzar tocando la pantalla o usando el botón Siguiente.
        if (HasVisibleChoiceButtons())
            return;

        if (Touchscreen.current == null ||
            !Touchscreen.current.primaryTouch.press.wasPressedThisFrame)
            return;

        Vector2 touchPosition =
            Touchscreen.current.primaryTouch.position.ReadValue();

        // Evita que un toque sobre cualquier botón de UI también active el avance
        // global del diálogo (Previous, Next, Pause, QuickSave, Continue o choices).
        if (IsTouchOverUIButton(touchPosition))
            return;

        if (string.IsNullOrWhiteSpace(currentNode.NextNodeID))
            EndDialogue();
        else
            AdvanceNode();
    }

    private bool HasVisibleChoiceButtons()
    {
        if (choiceButtons == null)
            return false;

        foreach (Button button in choiceButtons)
        {
            if (button != null &&
                button.gameObject.activeInHierarchy &&
                button.interactable)
                return true;
        }

        return false;
    }

    private bool IsTouchOverUIButton(Vector2 screenPosition)
    {
        if (EventSystem.current == null)
            return false;

        // Con Input System + InputSystemUIInputModule, comprobar el pointerId
        // del dedo evita depender únicamente del RaycastAll, que puede no
        // detectar el botón en el mismo frame en que se procesa el toque.
        if (Touchscreen.current != null)
        {
            int touchId = Touchscreen.current.primaryTouch.touchId.ReadValue();
            if (EventSystem.current.IsPointerOverGameObject(touchId))
                return true;
        }

        PointerEventData pointerData =
            new PointerEventData(EventSystem.current)
            {
                position = screenPosition
            };

        List<RaycastResult> raycastResults =
            new List<RaycastResult>();

        EventSystem.current.RaycastAll(pointerData, raycastResults);

        foreach (RaycastResult result in raycastResults)
        {
            // No avanzar si el toque ocurrió sobre un Button de Unity UI.
            // También se reconocen componentes que gestionan el puntero directamente,
            // como MobilePauseButton (IPointerClickHandler), aunque no tengan un
            // listener asignado en Button.onClick.
            Button hitButton = result.gameObject.GetComponentInParent<Button>();
            if (hitButton != null &&
                hitButton.gameObject.activeInHierarchy &&
                hitButton.IsInteractable())
                return true;

            MonoBehaviour[] pointerHandlers =
                result.gameObject.GetComponentsInParent<MonoBehaviour>(true);

            foreach (MonoBehaviour pointerHandler in pointerHandlers)
            {
                if (pointerHandler != null &&
                    pointerHandler.isActiveAndEnabled &&
                    pointerHandler is IPointerClickHandler)
                    return true;
            }
        }

        return false;
    }

    public void SaveCurrentStoryCheckpoint()
    {
        if (ProgressionManager.Instance == null || currentNode == null)
            return;

        ProgressionManager.Instance.SaveAutoSave(
            isOutro ? StoryCheckpointStage.Outro : StoryCheckpointStage.Intro,
            currentNode.NodeID, activeDelayRemaining, false
        );
    }

    private void OnApplicationPause(bool pauseStatus)
    {
        // No se sobrescribe Auto Save al pausar la aplicación.
    }

    private void OnApplicationQuit()
    {
        // Los guardados narrativos solo cambian en decisiones/transiciones o Quick Save.
    }

    private void BlockDialogueInputForCurrentFrame()
    {
        inputBlockedUntilFrame =
            Time.frameCount;
    }

    private bool IsDialogueInputBlocked()
    {
        return Time.frameCount <=
               inputBlockedUntilFrame;
    }

    private void StopChoiceLayoutRefresh()
    {
        if (choiceLayoutRoutine != null)
        {
            StopCoroutine(choiceLayoutRoutine);
            choiceLayoutRoutine = null;
        }
    }

    private void FinishAfterChoice(
    ChoiceData choice
)
    {
        Debug.Log(
            $"[Choice] '{choice.ChoiceText}' " +
            "termina la cinemática y avanza al siguiente nivel."
        );

        StopAutoAdvance();
        StopPendingNodeSound();
        StopCurrentNodeSFX();

        ClearChoiceButtons();

        ChooseOptionText.gameObject.SetActive(false);

        currentNode = null;
        dialogueEnded = true;

        /*
         * No mostramos Continue.
         */
        continueButton.gameObject.SetActive(false);
        continueButton.interactable = false;

        /*
         * Permitimos que la transición ocurra.
         */
        isTransitioning = true;

        /*
         * Esta cinemática es un OUTRO.
         *
         * AdvanceLevel():
         * 1. evalúa flags
         * 2. cambia CurrentLevel
         * 3. carga Cinematics del siguiente nivel
         * 4. IsOutro = false
         */
        if (isOutro)
        {
            if (ProgressionManager.Instance == null)
            {
                Debug.LogError(
                    "[Dialogue] ProgressionManager.Instance es null."
                );

                isTransitioning = false;
                return;
            }

            ProgressionManager.Instance.AdvanceLevel();
            return;
        }

        /*
         * Si alguna vez usamos una Choice que termina
         * una intro, simplemente vamos a Gameplay.
         */
        LoadGameplay();
    }

    private void OnDestroy()
    {
        StopAutoAdvance();
        StopPendingNodeSound();
        StopCurrentNodeSFX();

        StopChoiceLayoutRefresh();

        if (continueTransitionCoroutine != null)
        {
            StopCoroutine(continueTransitionCoroutine);
            continueTransitionCoroutine = null;
        }

        if (continueButton != null) continueButton.onClick.RemoveListener(HandleContinueButton);
        if (previousNodeButton != null) previousNodeButton.onClick.RemoveListener(HandlePreviousNode);
        if (nextNodeButton != null) nextNodeButton.onClick.RemoveListener(HandleNextNode);
        if (pauseNodeButton != null) pauseNodeButton.onClick.RemoveListener(HandlePauseNode);
        if (quickSaveButton != null) quickSaveButton.onClick.RemoveListener(HandleQuickSave);
    }
}