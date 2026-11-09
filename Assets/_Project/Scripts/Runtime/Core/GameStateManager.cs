using System;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Readers;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Movement;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace Legacies.Core
{
    public enum GameState
    {
        MainMenu,
        Playing,
        PuzzleSolved,
        Completed
    }

    /// <summary>
    /// Sprint 5 – central game state: MainMenu → Playing → PuzzleSolved → Completed.
    /// While the start menu is open the player cannot walk or teleport (they stand in front of the menu stele);
    /// looking around and snap turning stay available. <see cref="StartGame"/> unlocks everything.
    ///
    /// Walking is locked by feeding zero into the move providers' input (bypass) instead of disabling them:
    /// the <see cref="Legacies.Player.KeyboardMoveProvider"/> must stay enabled, otherwise the XR Device Simulator
    /// takes WASD back and slides the simulated head through the menu.
    /// One instance on the "GameState" object (created by Legacies → Sprint 5 → Build Menu &amp; HUD).
    /// </summary>
    [DisallowMultipleComponent]
    public class GameStateManager : MonoBehaviour
    {
        public static GameStateManager Instance { get; private set; }

        [Tooltip("MainMenu = normal start. Playing = skip the menu (quick tests).")]
        public GameState initialState = GameState.MainMenu;

        [Header("Menu lock")]
        [Tooltip("Move providers (left stick, WASD) that get zero input while the menu is open. Empty = every ContinuousMoveProvider in the scene.")]
        public ContinuousMoveProvider[] movesLockedInMenu;

        [Tooltip("Components disabled while the menu is open (Teleportation Provider).")]
        public Behaviour[] disabledInMenu;

        [Tooltip("Objects hidden while the menu is open (wrist HUD, objective scroll).")]
        public GameObject[] hiddenInMenu;

        [Header("Events")]
        public UnityEvent onGameStarted = new UnityEvent();
        public UnityEvent onPuzzleSolved = new UnityEvent();
        public UnityEvent onGameCompleted = new UnityEvent();

        public event Action<GameState> StateChanged;

        public GameState State { get; private set; }
        public bool MovementLocked { get; private set; }

        sealed class ZeroInput : IXRInputValueReader<Vector2>
        {
            public static readonly ZeroInput Instance = new ZeroInput();
            public Vector2 ReadValue() => Vector2.zero;
            public bool TryReadValue(out Vector2 value) { value = Vector2.zero; return true; }
        }

        void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Debug.LogWarning("[GameState] A second GameStateManager was removed.", this);
                Destroy(this);
                return;
            }
            Instance = this;

            if (movesLockedInMenu == null || movesLockedInMenu.Length == 0)
                movesLockedInMenu = FindObjectsByType<ContinuousMoveProvider>(FindObjectsInactive.Include, FindObjectsSortMode.None);

            ApplyState(initialState);
        }

        void Start()
        {
            if (initialState != GameState.MainMenu) onGameStarted?.Invoke();
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        /// <summary>Called by the menu ("Begin the Rite") once the stele has sunk.</summary>
        public void StartGame()
        {
            if (State != GameState.MainMenu) return;
            ApplyState(GameState.Playing);
            Debug.Log("[GameState] The rite begins – player unlocked.");
            onGameStarted?.Invoke();
        }

        /// <summary>PuzzleController.onSolved → here.</summary>
        public void MarkPuzzleSolved()
        {
            if (State != GameState.Playing) return;
            ApplyState(GameState.PuzzleSolved);
            onPuzzleSolved?.Invoke();
        }

        /// <summary>Rysunek Pośrednika picked up (XRGrabInteractable.selectEntered) → here.</summary>
        public void CompleteGame()
        {
            if (State == GameState.Completed || State == GameState.MainMenu) return;
            ApplyState(GameState.Completed);
            Debug.Log("[GameState] The Intermediary's Drawing is taken – the end of the sanctuary.");
            onGameCompleted?.Invoke();
        }

        /// <summary>
        /// Locks / unlocks the player exactly like the start menu does (no walking, no teleport, HUD hidden).
        /// Used by the ending (EndingSequence) while the screen fades to the title.
        /// </summary>
        public void SetPlayerLocked(bool locked) => SetMenuLock(locked);

        public void QuitGame()
        {
#if UNITY_EDITOR
            EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        void ApplyState(GameState state)
        {
            State = state;
            SetMenuLock(state == GameState.MainMenu);
            StateChanged?.Invoke(state);
        }

        void SetMenuLock(bool locked)
        {
            MovementLocked = locked;

            foreach (var move in movesLockedInMenu)
            {
                if (move == null) continue;
                Lock(move.leftHandMoveInput, locked);
                Lock(move.rightHandMoveInput, locked);
            }

            foreach (var b in disabledInMenu)
                if (b != null) b.enabled = !locked;

            foreach (var go in hiddenInMenu)
                if (go != null) go.SetActive(!locked);
        }

        static void Lock(XRInputValueReader<Vector2> reader, bool locked)
        {
            if (reader == null) return;
            if (locked) reader.bypass = ZeroInput.Instance;
            else if (ReferenceEquals(reader.bypass, ZeroInput.Instance)) reader.bypass = null;
        }

        [ContextMenu("Debug/Start Game")] void DebugStart() => StartGame();
    }
}
