using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;

namespace Legacies.Performance
{
    /// <summary>
    /// Sprint 8 – foveated rendering: the headset renders the edges of each eye's image at a lower resolution, where the
    /// lens blurs them anyway. On Quest (Vulkan) it saves a good part of the GPU time for free; on PC headsets / Link the
    /// runtime may ignore it – nothing breaks. Needs the OpenXR feature "Foveated Rendering" (Android), which
    /// Legacies → Sprint 8 → Apply VR Optimizations switches on. Put on the XR Origin.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Legacies/Performance/XR Foveation")]
    public class XRFoveation : MonoBehaviour
    {
        [Tooltip("0 = off … 1 = strongest. 0.5–0.7 is hard to notice in the headset.")]
        [Range(0f, 1f)] public float level = 0.6f;
        [Tooltip("Let headsets with eye tracking move the sharp area with the gaze.")]
        public bool allowGaze = true;

        public bool Applied { get; private set; }

        IEnumerator Start()
        {
            var displays = new List<XRDisplaySubsystem>();
            for (int i = 0; i < 60 && !Applied; i++) // the display may start a few frames after the scene
            {
                SubsystemManager.GetSubsystems(displays);
                foreach (var d in displays)
                {
                    if (d == null || !d.running) continue;
                    d.foveatedRenderingLevel = level;
                    d.foveatedRenderingFlags = allowGaze
                        ? XRDisplaySubsystem.FoveatedRenderingFlags.GazeAllowed
                        : XRDisplaySubsystem.FoveatedRenderingFlags.None;
                    Applied = true;
                }
                yield return null;
            }
        }
    }
}
