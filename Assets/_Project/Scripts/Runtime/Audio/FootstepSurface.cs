using UnityEngine;

namespace Legacies.Audio
{
    /// <summary>What the floor is made of – decides which footsteps the player hears.</summary>
    public enum FloorKind
    {
        /// <summary>Starting corridor: sand blown in through the collapse, grit and rubble.</summary>
        Sand,
        /// <summary>Main hall: stone slabs.</summary>
        Stone,
        /// <summary>The vault (tomb): bare stone, hollow and echoing.</summary>
        Tomb,
    }

    /// <summary>
    /// Sprint 8 – put on a floor (any object with a collider, or its parent). <see cref="FootstepAudio"/> casts a ray
    /// down under the player's head and plays the <see cref="steps"/> of the surface it hits.
    /// Floor_Corridor = Sand, Floor_Hall_0…3 = Stone, Floor_Vault = Tomb (set by Legacies → Sprint 8 → Build Audio).
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Legacies/Audio/Footstep Surface")]
    public class FootstepSurface : MonoBehaviour
    {
        public FloorKind kind = FloorKind.Stone;
        public SoundSet steps;
        [Tooltip("Extra pitch for this floor (e.g. 0.92 makes the tomb sound heavier when it borrows the stone steps).")]
        [Range(0.5f, 1.5f)] public float pitchScale = 1f;
        [Range(0f, 1.5f)] public float volumeScale = 1f;
    }
}
