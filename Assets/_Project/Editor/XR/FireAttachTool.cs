using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Legacies.EditorSetup
{
    /// <summary>
    /// Fire particle prefabs (Fire_Torch, FX_Fire_Brazier) must hang from the torch / brazier itself, NOT from its
    /// Flame_Placeholder: the placeholder is a tiny, non-uniformly scaled sphere (0.14 × 0.105 × 0.14) that FireFlicker
    /// (AC_Fire) stretches, tilts and shifts every frame – everything parented to it is dragged along in Play Mode.
    ///
    /// Legacies → Fire → Attach Fire Prefabs to Torches and Braziers:
    ///  every fire prefab instance found under a Flame_Placeholder is moved to the placeholder's parent (the torch or
    ///  brazier), placed where the placeholder is (the tip of the stick / the bowl), rotated −90° on X (emits up),
    ///  scale 1; the placeholder's Mesh Renderer is switched off (the object stays – FireFlicker uses it).
    /// Undo works (Ctrl+Z). Remember to save the scene.
    /// </summary>
    public static class FireAttachTool
    {
        [MenuItem("Legacies/Fire/Attach Fire Prefabs to Torches and Braziers")]
        static void Attach()
        {
            int moved = 0;
            var roots = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include)
                .Where(t => PrefabUtility.IsAnyPrefabInstanceRoot(t.gameObject) && IsFirePrefab(t.gameObject))
                .ToArray();

            foreach (var fire in roots)
            {
                var placeholder = FindPlaceholderAbove(fire);
                if (placeholder == null || placeholder.parent == null) continue;
                var holder = placeholder.parent; // Torch_W, Brazier_Entrance_E, …

                Undo.SetTransformParent(fire, holder, "Attach fire to torch");
                Undo.RecordObject(fire, "Attach fire to torch");
                fire.localPosition = placeholder.localPosition;
                fire.localRotation = Quaternion.Euler(-90f, 0f, 0f);
                fire.localScale = Vector3.one;

                var r = placeholder.GetComponent<Renderer>();
                if (r != null && r.enabled)
                {
                    Undo.RecordObject(r, "Hide flame placeholder");
                    r.enabled = false;
                }
                Debug.Log($"[Fire] {fire.name} → {holder.name} (local {placeholder.localPosition})", fire);
                moved++;
            }

            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            EditorUtility.DisplayDialog("Legacies – Fire",
                moved > 0
                    ? $"{moved} fire(s) moved from Flame_Placeholder onto their torch / brazier.\n\nSave the scene (Ctrl+S)."
                    : "No fire prefab was found inside a Flame_Placeholder – nothing to fix.",
                "OK");
        }

        static bool IsFirePrefab(GameObject go)
        {
            var source = PrefabUtility.GetCorrespondingObjectFromSource(go);
            string path = source != null ? AssetDatabase.GetAssetPath(source) : "";
            return path.Contains("Fire") && go.GetComponentInChildren<ParticleSystem>(true) != null;
        }

        static Transform FindPlaceholderAbove(Transform t)
        {
            for (var p = t.parent; p != null; p = p.parent)
                if (p.name == "Flame_Placeholder") return p;
            return null;
        }
    }
}
