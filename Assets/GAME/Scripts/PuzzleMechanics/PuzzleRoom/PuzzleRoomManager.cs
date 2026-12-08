
using BehaviourAPI.Core;
using BehaviourAPI.Core.Actions;
using BehaviourAPI.Core.Perceptions;
using BehaviourAPI.StateMachines;
using BehaviourAPI.UnityToolkit;
using System;
using System.Collections.Generic;
using UnityEngine;

public enum PuzzleFailureType
{
    WrongOrb,
    WrongHitCount
}

[Serializable]
public class PuzzleOrbData
{
    public PuzzleOrb orb;
    public int requiredHits = 1;
    public AudioClip orbTrack;
}

public class PuzzleRoomManager : MonoBehaviour
{
    [SerializeField] private PuzzleRoomTrigger roomTrigger;
    [SerializeField] private List<PuzzleOrbData> orbs = new List<PuzzleOrbData>();
    [SerializeField] private float timeBetweenHits = 3f;
    [SerializeField] private float penaltyDuration = 3f;

    // FSM de nivel 1
    private FSM roomFSM;

    // FSM de nivel 2
    private FSM puzzleFSM;

    // Estados de nivel 1
    private State inactiveState;
    private State activeState;
    private State penaltyState;
    private State completedState;

    // Estados de nivel 2
    private State selectOrbState;
    private State waitHitsState;
    private State checkSequenceState;
    private State puzzleCompletedState;

    // Percepciones Push
    private PushPerception playerEnteredPerception;
    private PushPerception failurePerception;
    private PushPerception hitsTimeoutPerception;

    // Progreso del puzle
    private int currentOrbIndex;
    private int orbHits;

    // Temporizador de impactos
    private float orbHitsTimer;
    private bool orbTimerStarted;
    private bool timeoutAlreadyFired;

    // Penalización
    private float penaltyTimer;

    // Estado del fallo
    private PuzzleFailureType currentFailure;

    private bool isInitialized;

    private void Start()
    {
        SubscribeToEvents();
        CreateStateMachines();
    }

    private void Update()
    {
        if (!isInitialized)
            return;

        if (orbTimerStarted && !timeoutAlreadyFired)
        {
            orbHitsTimer += Time.deltaTime;

            if (orbHitsTimer >= timeBetweenHits)
            {
                timeoutAlreadyFired = true;

                //Debug.Log("[PUZZLE ROOM] Han pasado 3 segundos. Lanzando evento.");

                hitsTimeoutPerception?.Fire();
            }
        }

        roomFSM.Update();
    }

    private void OnDestroy()
    {
        UnsubscribeFromEvents();
    }

    // EVENTOS
    private void SubscribeToEvents()
    {
        if (roomTrigger != null)
            roomTrigger.OnPlayerEntered += ActivatePuzzle;

        foreach (PuzzleOrbData orbData in orbs)
        {
            if (orbData.orb != null)
                orbData.orb.OnHit += OnOrbHit;
        }
    }

    private void UnsubscribeFromEvents()
    {
        if (roomTrigger != null)
            roomTrigger.OnPlayerEntered -= ActivatePuzzle;

        foreach (PuzzleOrbData orbData in orbs)
        {
            if (orbData.orb != null)
                orbData.orb.OnHit -= OnOrbHit;
        }
    }

    private void ActivatePuzzle()
    {
        if (!isInitialized)
            return;

        playerEnteredPerception?.Fire();
    }


    private void OnOrbHit(PuzzleOrb hitOrb)
    {
        if (currentOrbIndex >= orbs.Count)
            return;

        // Si el temporizador ya ha terminado y estamos esperando a que la FSM compruebe el resultado, ignoramos nuevos impactos
        if (timeoutAlreadyFired)
            return;

        PuzzleOrbData currentData = orbs[currentOrbIndex];

        if (hitOrb != currentData.orb)
        {
            TriggerFailure(PuzzleFailureType.WrongOrb);
            return;
        }
        orbHits++;

        // Reiniciamos el temporizador
        orbHitsTimer = 0f;
        orbTimerStarted = true;
        timeoutAlreadyFired = false;

        //Debug.Log("[PUZLE] Impacto recibido. Golpes: " + orbHits);
    }

    private void TriggerFailure(PuzzleFailureType failure)
    {
        currentFailure = failure;

        orbTimerStarted = false;
        timeoutAlreadyFired = true;

        failurePerception?.Fire();
    }

    // LAS FSM
    private void CreateStateMachines()
    {
        if (orbs.Count == 0)
        {
            Debug.LogError("[PUZZLE ROOM] no hay orbes configurados.");
            return;
        }

        foreach (PuzzleOrbData orbData in orbs)
        {
            if (orbData.orb == null || orbData.requiredHits < 1)
            {
                Debug.LogError("[PUZZLE ROOM] se te ha olvidado poner golpes a uno");
                return;
            }
        }

        CreatePuzzleFSM();
        CreateRoomFSM();

        roomFSM.Start();
        isInitialized = true;
    }

    private void CreateRoomFSM()
    {
        roomFSM = new FSM();

        inactiveState = roomFSM.CreateState("Inactiva");

        activeState = roomFSM.CreateState(
            "Activa",
            new SubsystemAction(puzzleFSM)
        );

        penaltyState = roomFSM.CreateState(
            "Penalización",
            new FunctionalAction(
                PenaltyEnter,
                PenaltyUpdate,
                PenaltyExit
            )
        );

        completedState = roomFSM.CreateState(
            "Completada",
            new FunctionalAction(CompletePuzzle)
        );

        StateTransition enterTransition = roomFSM.CreateTransition(
            "Jugador entra",
            inactiveState,
            activeState,
            statusFlags: StatusFlags.None
        );

        playerEnteredPerception = new PushPerception(enterTransition);

        StateTransition failureTransition = roomFSM.CreateTransition(
            "Fallo del puzle",
            activeState,
            penaltyState,
            statusFlags: StatusFlags.None
        );

        failurePerception = new PushPerception(failureTransition);

        roomFSM.CreateTransition(
            "Fin de penalización",
            penaltyState,
            activeState,
            statusFlags: StatusFlags.Finished
        );

        roomFSM.CreateTransition(
            "Puzle resuelto",
            activeState,
            completedState,
            new ConditionPerception(AllOrbsCompleted)
        );
    }

    private void CreatePuzzleFSM()
    {
        puzzleFSM = new FSM();

        selectOrbState = puzzleFSM.CreateState(
            "Seleccionar orbe",
            new FunctionalAction(SelectOrbEnter)
        );

        waitHitsState = puzzleFSM.CreateState(
            "Esperar golpes",
            new FunctionalAction(WaitHitsEnter)
        );

        checkSequenceState = puzzleFSM.CreateState(
            "Comprobar secuencia",
            new FunctionalAction(CheckSequenceEnter)
        );

        puzzleCompletedState = puzzleFSM.CreateState(
            "Puzle completado"
        );

        puzzleFSM.CreateTransition(
            "Orbe seleccionado",
            selectOrbState,
            waitHitsState,
            new ConditionPerception(() => true)
        );

        StateTransition timeoutTransition = puzzleFSM.CreateTransition(
            "Tiempo entre golpes agotado",
            waitHitsState,
            checkSequenceState,
            statusFlags: StatusFlags.None
        );

        hitsTimeoutPerception = new PushPerception(timeoutTransition);

        puzzleFSM.CreateTransition(
            "Siguiente orbe",
            checkSequenceState,
            selectOrbState,
            new ConditionPerception(() => !AllOrbsCompleted())
        );

        puzzleFSM.CreateTransition(
            "Todos los orbes resueltos",
            checkSequenceState,
            puzzleCompletedState,
            new ConditionPerception(AllOrbsCompleted)
        );
    }

    // FSM NIVEL 2: PUZLE
    private void SelectOrbEnter()
    {
        if (currentOrbIndex >= orbs.Count)
            return;

        //Debug.Log("[PUZZLE ROOM] Entrando en Seleccionar orbe.");

        orbHits = 0;
        orbHitsTimer = 0f;
        orbTimerStarted = false;
        timeoutAlreadyFired = false;

        PuzzleOrb currentOrb = orbs[currentOrbIndex].orb;
        currentOrb.SetOrbActive(true);

        //Debug.Log("Orbe seleccionado: " + currentOrbIndex);
    }

    private void WaitHitsEnter()
    {
        //Debug.Log("[PUZZLE ROOM] Entrando en Esperar golpes.");
    }

    private void CheckSequenceEnter()
    {
        //Debug.Log("[PUZZLE ROOM] Entrando en Comprobar secuencia.");

        PuzzleOrbData currentData = orbs[currentOrbIndex];

        //Debug.Log("[PUZZLE ROOM] Golpes recibidos: " + orbHits + " / Golpes necesarios: " + currentData.requiredHits);

        if (orbHits != currentData.requiredHits)
        {
            TriggerFailure(PuzzleFailureType.WrongHitCount);
            return;
        }

        currentOrbIndex++;

        //Debug.Log("[PUZZLE ROOM] Orbe completado. Progreso: " + currentOrbIndex + "/" + orbs.Count);
    }

    private bool AllOrbsCompleted()
    {
        return currentOrbIndex >= orbs.Count;
    }

    // FSM NIVEL 1: PENALIZACIÓN

    private void PenaltyEnter()
    {
        penaltyTimer = 0f;

        orbHits = 0;
        orbHitsTimer = 0f;
        orbTimerStarted = false;
        timeoutAlreadyFired = false;

        //Debug.Log("[PUZZLE ROOM] Fallo del puzle: " + currentFailure);

        if (PlayerController.Instance != null)
            PlayerController.Instance.StopPlayer();
    }

    private Status PenaltyUpdate()
    {
        penaltyTimer += Time.deltaTime;

        if (penaltyTimer >= penaltyDuration)
            return Status.Success;

        return Status.Running;
    }

    private void PenaltyExit()
    {
        if (PlayerController.Instance != null)
            PlayerController.Instance.ResumePlayer();
    }

    // COMPLETAR PUZLE

    private void CompletePuzzle()
    {
        //Debug.Log("[PUZZLE ROOM] ¡Puzle completado!");

        foreach (PuzzleOrbData orbData in orbs)
            orbData.orb.SetOrbActive(false);
    }
}
