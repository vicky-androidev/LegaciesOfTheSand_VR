using System.Linq;
using Legacies.Core;
using Legacies.Player;
using Legacies.Puzzle;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using Object = UnityEngine.Object;

namespace Legacies.EditorSetup
{
    /// <summary>
    /// Grab comfort (playtest 04.11: items hard to hit with the ray, no visible highlight):
    ///  • Near-Far hands: far cone cast 6° → 12°, near grab sphere 10 → 15 cm.
    ///  • Amulets 2× larger (22 cm × 4 cm), altar sockets catch them from 16 cm (was 12) and sit 7 mm higher.
    ///  • Emission that survives URP: a material with black emission + "EmissiveIsBlack" loses its _EMISSION keyword
    ///    whenever URP validates it, and then the MaterialPropertyBlock glow (AmuletGlow, LoreScroll) draws nothing.
    ///    <see cref="PrepareEmission"/> keeps a near-black, non-zero emission so the keyword (and the shader variant in
    ///    builds) stays.
    ///  • Rysunek Pośrednika: <see cref="HoverHighlight"/> – the engraved blue lines flare when a hand points at it
    ///    (09.11: it had no hover feedback at all).
    ///  • <see cref="KeyboardGrabDistance"/> on the XR Origin: = / − (Page Up / Page Down) push / pull an object held
    ///    from a distance, like the thumbstick.
    /// Idempotent. Called by SanctuaryGrayboxBuilder after every rebuild; menu: Legacies → Interaction → Apply Grab Comfort.
    /// </summary>
    public static class SanctuaryInteraction
    {
        public const float FarConeAngle = 12f;      // degrees (XRI default 6)
        public const float NearCastRadius = 0.15f;  // metres (XRI default 0.1)
        public static readonly Vector3 AmuletScale = new Vector3(0.22f, 0.02f, 0.22f); // Unity cylinder: height = 2 × scale.y
        public const float SocketRadius = 0.16f;
        public const float SocketHeight = 1.152f;   // local Y on the pedestal: plate top 1.13 + half the amulet + 2 mm

        public static readonly Color AmuletHoverColor = new Color(1.00f, 0.78f, 0.42f, 1f);
        public const float AmuletHoverIntensity = 2.4f;

        /// <summary>Lowest emission URP still treats as "emissive" (≥ 1/255) – invisible in the dim tomb.</summary>
        static readonly Color k_MinEmission = new Color(0.005f, 0.005f, 0.005f, 1f);

        [MenuItem("Legacies/Interaction/Apply Grab Comfort (bigger amulets, wider rays, glow fix)", priority = 420)]
        static void ApplyMenu()
        {
            if (!SanctuaryLighting.OpenSanctuaryScene()) return;
            Apply();
            SanctuaryLighting.SaveActiveScene();
        }

        public static void Apply()
        {
            int casters = ConfigureHands();
            int amulets = 0, sockets = 0;

            foreach (var amulet in Object.FindObjectsByType<Amulet>(FindObjectsInactive.Include))
            {
                ConfigureAmulet(amulet);
                amulets++;
            }
            foreach (var socket in Object.FindObjectsByType<AmuletSocket>(FindObjectsInactive.Include))
            {
                var t = socket.transform;
                t.localPosition = new Vector3(t.localPosition.x, SocketHeight, t.localPosition.z);
                var trigger = socket.GetComponent<SphereCollider>();
                if (trigger != null) { trigger.radius = SocketRadius; EditorUtility.SetDirty(trigger); }
                EditorUtility.SetDirty(t);
                sockets++;
            }

            bool artifact = ConfigureArtifact();
            bool keys = AddKeyboardGrabDistance();

            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            AssetDatabase.SaveAssets();
            SetupState.Log($"Grab comfort: artifact hover highlight {(artifact ? "on" : "NOT FOUND")}, keyboard push/pull (= / −) {(keys ? "on" : "NOT FOUND")}; " +
                           $" {casters} caster(s) widened (far cone {FarConeAngle}°, near radius {NearCastRadius} m); " +
                           $"{amulets} amulets scaled to {AmuletScale.x * 100f:0} cm with working glow; {sockets} sockets (radius {SocketRadius} m).");
        }

        /// <summary>Keeps _EMISSION on: near-black emission + realtime-emissive flag (Realtime GI is off, so no lighting cost).</summary>
        public static void PrepareEmission(Material m)
        {
            if (m == null) return;
            m.EnableKeyword("_EMISSION");
            if (m.HasProperty("_EmissionColor") && m.GetColor("_EmissionColor").maxColorComponent < k_MinEmission.r)
                m.SetColor("_EmissionColor", k_MinEmission);
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            EditorUtility.SetDirty(m);
        }

        /// <summary>Size, resting height, glow material and hover look of one amulet.</summary>
        public static void ConfigureAmulet(Amulet amulet)
        {
            var t = amulet.transform;
            float oldHalf = t.localScale.y;
            if (!Mathf.Approximately(oldHalf, AmuletScale.y))
                t.position += Vector3.up * (AmuletScale.y - oldHalf); // keep it lying on its table
            t.localScale = AmuletScale;
            EditorUtility.SetDirty(t);

            var r = amulet.GetComponent<Renderer>();
            if (r != null) PrepareEmission(r.sharedMaterial);

            var glow = amulet.GetComponent<AmuletGlow>();
            if (glow != null)
            {
                glow.hoverColor = AmuletHoverColor;
                glow.hoverIntensity = AmuletHoverIntensity;
                EditorUtility.SetDirty(glow);
            }
        }

        /// <summary>The Rysunek Pośrednika: grabbable (set up by SanctuaryUI) + hover highlight on its engraved lines.</summary>
        static bool ConfigureArtifact()
        {
            var artifact = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include)
                .Select(t => t.gameObject).FirstOrDefault(g => g.name == "Artifact_RysunekPosrednika");
            if (artifact == null) return false;
            if (artifact.GetComponent<Collider>() == null) artifact.AddComponent<SphereCollider>();
            var grab = artifact.GetComponent<XRGrabInteractable>();
            if (grab == null) { SetupState.Log("Grab comfort: the Rysunek has no XRGrabInteractable – run Legacies → Sprint 5 → Build Menu and HUD.", true); return false; }
            var r = artifact.GetComponent<Renderer>();
            if (r != null) PrepareEmission(r.sharedMaterial); // already emissive; keeps the keyword in any case
            var hl = artifact.GetComponent<HoverHighlight>();
            if (hl == null) hl = artifact.AddComponent<HoverHighlight>(); // no ?? – Unity fake-null in the editor
            hl.renderers = r != null ? new[] { r } : new Renderer[0];
            hl.emissionBoost = 2.2f;
            hl.addColor = new Color(0.35f, 0.60f, 1.00f, 1f);
            hl.addIntensity = 1.2f;
            EditorUtility.SetDirty(hl);
            return true;
        }

        static bool AddKeyboardGrabDistance()
        {
            var origin = Object.FindFirstObjectByType<XROrigin>(FindObjectsInactive.Include);
            if (origin == null) return false;
            if (origin.GetComponent<KeyboardGrabDistance>() == null) origin.gameObject.AddComponent<KeyboardGrabDistance>();
            EditorUtility.SetDirty(origin.gameObject);
            return true;
        }

        /// <summary>Wider far cone and near sphere on both Near-Far interactors (serialized fields of the XRI casters).</summary>
        static int ConfigureHands()
        {
            var origin = Object.FindFirstObjectByType<XROrigin>(FindObjectsInactive.Include);
            if (origin == null) { SetupState.Log("Grab comfort: XR Origin not found.", true); return 0; }
            int n = 0;
            foreach (var nf in origin.GetComponentsInChildren<NearFarInteractor>(true))
                foreach (var mb in nf.GetComponentsInChildren<MonoBehaviour>(true).Where(m => m != null))
                {
                    string type = mb.GetType().Name;
                    if (type == "CurveInteractionCaster")
                    {
                        var so = new SerializedObject(mb);
                        Set(so, "m_ConeCastAngle", FarConeAngle);
                        var hit = so.FindProperty("m_HitDetectionType");
                        if (hit != null) hit.enumValueIndex = 2; // ConeCast
                        so.ApplyModifiedPropertiesWithoutUndo();
                        Record(mb);
                        n++;
                    }
                    else if (type == "SphereInteractionCaster")
                    {
                        var so = new SerializedObject(mb);
                        Set(so, "m_CastRadius", NearCastRadius);
                        so.ApplyModifiedPropertiesWithoutUndo();
                        Record(mb);
                        n++;
                    }
                }
            return n;
        }

        static void Set(SerializedObject so, string field, float value)
        {
            var p = so.FindProperty(field);
            if (p != null) p.floatValue = value;
            else SetupState.Log($"Grab comfort: field {field} not found on {so.targetObject.GetType().Name}.", true);
        }

        static void Record(Object o)
        {
            EditorUtility.SetDirty(o);
            if (PrefabUtility.IsPartOfPrefabInstance(o)) PrefabUtility.RecordPrefabInstancePropertyModifications(o);
        }
    }
}
