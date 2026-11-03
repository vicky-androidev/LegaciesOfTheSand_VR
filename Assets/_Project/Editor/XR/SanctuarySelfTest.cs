using System;
using System.Linq;
using Legacies.Doors;
using Legacies.Player;
using Legacies.Puzzle;
using Legacies.Traps;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using Object = UnityEngine.Object;

namespace Legacies.EditorSetup
{
    /// <summary>
    /// End-to-end check of the puzzle chain, run automatically during the Play Mode verification:
    ///  1. player is moved to the altar,
    ///  2. the Pharaoh's seal (wrong amulet) goes into socket 1 → dart trap → hit → vignette + respawn, puzzle reset,
    ///  3. the four correct amulets go into their sockets → puzzle solved → monolith door sinks into the floor.
    /// Uses the real XRI interaction manager, exactly as a hand placing the amulets would.
    /// </summary>
    public static class SanctuarySelfTest
    {
        public const double Duration = 17.5;
        static int s_Step;

        public static void Reset() => s_Step = 0;

        public static void Tick(double t, Action<string> log)
        {
            try
            {
                switch (s_Step)
                {
                    case 0 when t > 1.0:
                        s_Step = 1;
                        var player = Object.FindFirstObjectByType<PlayerTrapResponse>();
                        if (player == null) { log("#INFO SELFTEST ✖ PlayerTrapResponse not found on the XR Origin"); s_Step = 99; return; }
                        player.transform.SetPositionAndRotation(new Vector3(0f, 0f, 11.2f), Quaternion.identity);
                        log("#INFO SELFTEST step 1: player moved to the Altar of the Covenant (z = 11.2)");
                        break;

                    case 1 when t > 2.0:
                        s_Step = 2;
                        var socket0 = Sockets().FirstOrDefault();
                        var seal = Amulets().FirstOrDefault(a => a.symbol == GodSymbol.PharaohSeal);
                        Place(socket0, seal);
                        log($"#INFO SELFTEST step 2: wrong amulet (Pharaoh's seal) placed into socket expecting {socket0?.expected}");
                        break;

                    case 2 when t > 7.5:
                        s_Step = 3;
                        var puzzle = Object.FindFirstObjectByType<PuzzleController>();
                        var trap = Object.FindFirstObjectByType<DartTrap>();
                        var resp = Object.FindFirstObjectByType<PlayerTrapResponse>();
                        bool socketsEmpty = Sockets().All(s => s.Current == null);
                        log($"#INFO SELFTEST {(puzzle.MistakeCount == 1 ? "✔" : "✖")} mistake registered (count {puzzle.MistakeCount})");
                        log($"#INFO SELFTEST {(trap.DartsFired > 0 ? "✔" : "✖")} dart trap fired {trap.DartsFired} darts");
                        log($"#INFO SELFTEST {(resp.HitCount > 0 ? "✔" : "✖")} player hit by darts {resp.HitCount}× ; player now at z = {resp.transform.position.z:0.00} (respawn point z = 1.5)");
                        log($"#INFO SELFTEST {(socketsEmpty ? "✔" : "✖")} sockets emptied and amulets returned after the mistake");

                        foreach (var s in Sockets())
                            Place(s, Amulets().FirstOrDefault(a => a.symbol == s.expected));
                        log("#INFO SELFTEST step 3: correct amulets placed (" + string.Join(", ", Sockets().Select(s => s.expected)) + ")");
                        break;

                    case 3 when t > Duration - 0.5:
                        s_Step = 4;
                        var p = Object.FindFirstObjectByType<PuzzleController>();
                        var door = Object.FindFirstObjectByType<MonolithDoor>();
                        log($"#INFO SELFTEST {(p.IsSolved ? "✔" : "✖")} puzzle solved");
                        log($"#INFO SELFTEST {(door.IsOpen ? "✔" : "✖")} monolith door open (progress {door.Progress:P0}, slab y = {door.slab.localPosition.y:0.00})");
                        break;
                }
            }
            catch (Exception e)
            {
                log("#INFO SELFTEST ✖ exception: " + e.Message);
                s_Step = 99;
            }
        }

        static AmuletSocket[] Sockets()
        {
            var p = Object.FindFirstObjectByType<PuzzleController>();
            return p != null && p.sockets != null ? p.sockets : new AmuletSocket[0];
        }

        static Amulet[] Amulets() => Object.FindObjectsByType<Amulet>(FindObjectsSortMode.None);

        static void Place(AmuletSocket socket, Amulet amulet)
        {
            if (socket == null || amulet == null) return;
            var mgr = socket.Socket.interactionManager;
            mgr.SelectEnter((IXRSelectInteractor)socket.Socket, (IXRSelectInteractable)amulet.Grab);
        }
    }
}
