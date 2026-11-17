using UnityEngine;

namespace Legacies.Interface
{
    public class GameExitHandler : MonoBehaviour
    {
        /// <summary>
        /// Causes the game exit. Works both in the compiled build and in the Unity editor.
        /// </summary>
        public void QuitGame()
        {
            Debug.Log("[GameExitHandler] Exiting the game...");

            // If the game is running in the Unity editor, stop Play mode
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            // If this is a compiled build (including the VR version), close the application
            Application.Quit();
#endif
        }
    }
}