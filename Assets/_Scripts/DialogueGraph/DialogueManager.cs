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

    [Header("Localization")]
    [SerializeField] private string localizationTable = "LocalizationTableBARUNNER";
    [SerializeField] private string dialogueAudioTable = "DialogueAudio";


    private readonly Dictionary<string, RuntimeDialogueNode> nodeLookup =
        new Dictionary<string, RuntimeDialogueNode>();

    private RuntimeDialogueNode currentNode;

    private Coroutine autoAdvanceCoroutine;
    private Coroutine selectRoutine;
    private Coroutine continueTransitionCoroutine;
    private Coroutine nodeSoundCoroutine;
    private int nodeSoundRequestVersion;

    private bool isOutro;
    private bool dialogueEnded;
    private bool isTransitioning;

    private int inputBlockedUntilFrame = -1;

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
        EnterCinematics();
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

        CurrentRuntimeGraph = isOutro
            ? currentLevel.outroDialogueGraph
            : currentLevel.introDialogueGraph;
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

        if (!string.IsNullOrWhiteSpace(CurrentRuntimeGraph.EntryNodeID))
        {
            ShowDialogue(
                CurrentRuntimeGraph.EntryNodeID.Trim()
            );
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

    private void ShowDialogue(string nodeID)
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
        dialogueEnded = false;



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

        PlayNodeAudio(currentNode);


        ClearChoiceButtons();

        List<ChoiceData> availableChoices =
            GetAvailableChoices(
                currentNode.Choices
            );

        if (availableChoices.Count > 0)
        {
            SetupChoiceButtons(
                availableChoices
            );

            return;
        }


        if (currentNode.Delay > 0f)
        {
            autoAdvanceCoroutine =
                StartCoroutine(
                    AutoAdvanceCoroutine(
                        currentNode.Delay
                    )
                );
        }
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
                if (IsGamePaused())
                    return;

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
                ChooseOptionText.gameObject.SetActive(false);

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
                SelectAfterLayout(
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
        ClearCurrentSelection();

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

        currentNode = null;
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

        Debug.Log(
            $"[Dialogue] Diálogo finalizado. " +
            $"Continue disponible. IsOutro: {isOutro}"
        );

        SelectAfterLayout(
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

        if (delayProgressBar != null)
        {
            delayProgressBar.gameObject.SetActive(true);
            delayProgressBar.value = 0f;
        }

        while (elapsed < delay)
        {
            elapsed += Time.deltaTime;

            if (delayProgressBar != null)
            {
                delayProgressBar.value =
                    Mathf.Clamp01(elapsed / delay);
            }

            yield return null;
        }

        if (delayProgressBar != null)
        {
            delayProgressBar.gameObject.SetActive(false);
        }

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

    private void SelectAfterLayout(
        GameObject target
    )
    {
        if (target == null)
            return;

        if (selectRoutine != null)
        {
            StopCoroutine(selectRoutine);
            selectRoutine = null;
        }

        selectRoutine = StartCoroutine(
            SelectAfterLayoutRoutine(target)
        );
    }

    private IEnumerator SelectAfterLayoutRoutine(
        GameObject target
    )
    {
        yield return null;

        if (target == null ||
            !target.activeInHierarchy)
        {
            selectRoutine = null;
            yield break;
        }

        Canvas.ForceUpdateCanvases();

        if (choiceButtonContainer != null &&
            choiceButtonContainer.gameObject.activeInHierarchy)
        {
            LayoutRebuilder.ForceRebuildLayoutImmediate(
                choiceButtonContainer
            );
        }

        yield return new WaitForEndOfFrame();

        if (target == null ||
            !target.activeInHierarchy)
        {
            selectRoutine = null;
            yield break;
        }

        Selectable selectable =
            target.GetComponent<Selectable>();

        if (selectable == null ||
            !selectable.IsActive() ||
            !selectable.IsInteractable() ||
            EventSystem.current == null)
        {
            selectRoutine = null;
            yield break;
        }

        EventSystem.current.SetSelectedGameObject(null);
        EventSystem.current.SetSelectedGameObject(target);
        selectable.Select();

        selectRoutine = null;
    }

    private void PlayCinematicMusic()
    {
        if (ProgressionManager.Instance == null)
            return;

        Level_Scriptable level =
            ProgressionManager.Instance.CurrentLevel;

        if (level == null)
            return;

        AudioClip clip = isOutro
            ? level.outroMusic
            : level.introMusic;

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
        if (IsGamePaused())
            return;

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

        ClearCurrentSelection();

        /*
         * Dejamos terminar por completo el evento de UI antes
         * de cambiar de estado o cargar otra escena.
         */
        yield return null;

        continueTransitionCoroutine = null;

        if (IsGamePaused())
        {
            RestoreContinueButton();
            yield break;
        }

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

        SelectAfterLayout(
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

        GameManager.Instance.ChangeState(
            GameState.Playing
        );

        SceneManager.LoadScene("SampleScene");
    }

    private void Update()
    {
        // The EventSystem remains active at Time.timeScale = 0, so block dialogue input explicitly.
        if (IsGamePaused())
            return;

        if (isTransitioning)
            return;

        if (IsDialogueInputBlocked())
            return;

        /*
         * Cuando aparece Continue, solamente su propio onClick
         * puede iniciar la transición. Esto evita reutilizar el
         * clic o Submit de la elección.
         */
        if (dialogueEnded)
            return;

        if (currentNode == null)
            return;

        bool hasChoices =
            currentNode.Choices != null &&
            currentNode.Choices.Count > 0;

        if (hasChoices)
            return;

        bool mousePressed =
            Mouse.current != null &&
            Mouse.current.leftButton.wasPressedThisFrame;

        bool keyboardPressed =
            Keyboard.current != null &&
            (
                Keyboard.current.enterKey.wasPressedThisFrame ||
                Keyboard.current.numpadEnterKey.wasPressedThisFrame ||
                Keyboard.current.spaceKey.wasPressedThisFrame
            );

        if (!mousePressed &&
            !keyboardPressed)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(
                currentNode.NextNodeID
            ))
        {
            EndDialogue();
        }
        else
        {
            AdvanceNode();
        }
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

    private bool IsGamePaused()
    {
        return GameManager.Instance != null &&
               GameManager.Instance.CurrentState == GameState.Pause;
    }

    private void ClearCurrentSelection()
    {
        if (selectRoutine != null)
        {
            StopCoroutine(selectRoutine);
            selectRoutine = null;
        }

        if (EventSystem.current != null)
        {
            EventSystem.current.SetSelectedGameObject(null);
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

        if (selectRoutine != null)
        {
            StopCoroutine(selectRoutine);
            selectRoutine = null;
        }

        if (continueTransitionCoroutine != null)
        {
            StopCoroutine(continueTransitionCoroutine);
            continueTransitionCoroutine = null;
        }

        if (continueButton != null)
        {
            continueButton.onClick.RemoveListener(
                HandleContinueButton
            );
        }
    }
}