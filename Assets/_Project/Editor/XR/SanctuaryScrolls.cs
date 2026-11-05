using System;
using System.Collections.Generic;
using System.Linq;
using Legacies.Lore;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Transformers;
using Object = UnityEngine.Object;

namespace Legacies.EditorSetup
{
    /// <summary>
    /// Lore scrolls scattered around SanctuaryScene – the player can pick them up, unroll and read them (<see cref="LoreScroll"/>).
    ///
    ///  • 8 prefabs in Prefabs/Scrolls: plain papyrus (fresh / aged / burnt / linen; 3 sizes; horizontal and vertical) and
    ///    two "hint" scrolls (reinforced stitched edges, wooden rods with bronze caps, a faintly glowing blue cord).
    ///  • Sheets use the procedural textures in Art/Scrolls/Textures (UI sprites; the hint sheet is 9-sliced so its
    ///    border keeps the same width on every size). The rolled papyrus uses lit materials made from the same textures.
    ///  • 10 lore scrolls (Environment/LoreScrolls) + 3 hint scrolls (PuzzleArea/PriestNotes, replacing the placeholders).
    ///  • Interaction layer 29 "LoreScroll": hands take the scrolls, the altar sockets (Default) and the shoulder
    ///    holster (TaskScroll) can not – a scroll can never trigger the dart trap.
    /// The sheets are empty for now (Title / Body TMP labels are ready).
    /// Idempotent. Called by SanctuaryGrayboxBuilder after every rebuild; menu: Legacies → Lore → Build Lore Scrolls.
    /// </summary>
    public static class SanctuaryScrolls
    {
        const string k_TexFolder = "Assets/_Project/Art/Scrolls/Textures";
        const string k_MatFolder = "Assets/_Project/Art/Scrolls/Materials";
        const string k_PrefabFolder = "Assets/_Project/Prefabs/Scrolls";
        const string k_FontFolder = "Assets/_Project/Art/Fonts";

        const string k_Layer = "LoreScroll";
        const int k_LayerIndex = 29;
        const string k_LoreRoot = "LoreScrolls";
        const string k_HintRoot = "PriestNotes";

        /// <summary>Canvas scale: 1 unit = 0.5 mm (2000 units per metre).</summary>
        const float k_CanvasScale = 0.0005f;
        const int k_HintBorderPx = 96;

        /// <summary>
        /// Size factors (playtest 04.11: scrolls too small to hit). Rolls are 2× thicker; the sheet is 1.5× larger –
        /// 2× would make the long sheets (~1 m) wider than the field of view at reading distance.
        /// </summary>
        const float k_Thick = 2f, k_Sheet = 1.5f;

        static readonly Color Ink = new Color(0.17f, 0.10f, 0.04f, 1f);
        static readonly Color InkFaded = new Color(0.36f, 0.20f, 0.06f, 1f);

        // ------------------------------------------------------------------ variants

        sealed class Variant
        {
            public string Name, Texture;
            public ScrollKind Kind;
            public ScrollOrientation Orientation;
            public float Length, Breadth, WoundDiameter;   // m
            public Color Tint = Color.white;                // sheet + rolled papyrus
        }

        static readonly Variant[] k_Variants =
        {
            new Variant { Name = "Scroll_Paper_H_Small",  Texture = "T_Scroll_Papyrus_Fresh", Kind = ScrollKind.Lore, Orientation = ScrollOrientation.Horizontal, Length = 0.26f * k_Sheet, Breadth = 0.15f * k_Sheet, WoundDiameter = 0.026f * k_Thick },
            new Variant { Name = "Scroll_Paper_H_Medium", Texture = "T_Scroll_Papyrus_Aged",  Kind = ScrollKind.Lore, Orientation = ScrollOrientation.Horizontal, Length = 0.38f * k_Sheet, Breadth = 0.20f * k_Sheet, WoundDiameter = 0.032f * k_Thick },
            new Variant { Name = "Scroll_Paper_H_Large",  Texture = "T_Scroll_Papyrus_Burnt", Kind = ScrollKind.Lore, Orientation = ScrollOrientation.Horizontal, Length = 0.50f * k_Sheet, Breadth = 0.24f * k_Sheet, WoundDiameter = 0.036f * k_Thick },
            new Variant { Name = "Scroll_Paper_V_Small",  Texture = "T_Scroll_Linen",         Kind = ScrollKind.Lore, Orientation = ScrollOrientation.Vertical,   Length = 0.24f * k_Sheet, Breadth = 0.15f * k_Sheet, WoundDiameter = 0.024f * k_Thick },
            new Variant { Name = "Scroll_Paper_V_Medium", Texture = "T_Scroll_Papyrus_Aged",  Kind = ScrollKind.Lore, Orientation = ScrollOrientation.Vertical,   Length = 0.34f * k_Sheet, Breadth = 0.22f * k_Sheet, WoundDiameter = 0.030f * k_Thick, Tint = new Color(0.86f, 0.80f, 0.72f) },
            new Variant { Name = "Scroll_Paper_V_Long",   Texture = "T_Scroll_Papyrus_Fresh", Kind = ScrollKind.Lore, Orientation = ScrollOrientation.Vertical,   Length = 0.48f * k_Sheet, Breadth = 0.24f * k_Sheet, WoundDiameter = 0.034f * k_Thick, Tint = new Color(0.95f, 0.92f, 0.86f) },
            new Variant { Name = "Scroll_Hint_H",         Texture = "T_Scroll_Hint",          Kind = ScrollKind.Hint, Orientation = ScrollOrientation.Horizontal, Length = 0.36f * k_Sheet, Breadth = 0.22f * k_Sheet, WoundDiameter = 0.030f * k_Thick },
            new Variant { Name = "Scroll_Hint_V",         Texture = "T_Scroll_Hint",          Kind = ScrollKind.Hint, Orientation = ScrollOrientation.Vertical,   Length = 0.36f * k_Sheet, Breadth = 0.24f * k_Sheet, WoundDiameter = 0.030f * k_Thick },
        };

        // ------------------------------------------------------------------ placements

        struct Spot
        {
            public string Id, Variant;
            public Vector3 Surface;   // point on the surface the scroll lies on (world)
            public float Yaw;
            public Spot(string id, string variant, Vector3 surface, float yaw) { Id = id; Variant = variant; Surface = surface; Yaw = yaw; }
        }

        // Lying scrolls: Euler(90, yaw, 0). Horizontal variants then lie along world Z at yaw 0, vertical ones along X.
        static readonly Spot[] k_Spots =
        {
            // --- hints (puzzle) – where the placeholder priest notes were + one on the altar dais
            new Spot("hint_01", "Scroll_Hint_H", new Vector3(-4.70f, 0.85f, 4.30f), 88f),    // W front table, next to Sobek
            new Spot("hint_02", "Scroll_Hint_V", new Vector3( 4.70f, 0.85f, 7.30f), -2f),   // E back table, next to Sekhmet
            new Spot("hint_03", "Scroll_Hint_H", new Vector3(-2.42f, 0.15f, 12.85f), 8f),    // altar dais, left of the first pedestal

            // --- lore (atmosphere)
            new Spot("lore_01", "Scroll_Paper_H_Small",  new Vector3( 0.85f, 0f, -5.40f), 30f),    // corridor floor, past the stele
            new Spot("lore_02", "Scroll_Paper_V_Medium", new Vector3(-0.80f, 0f, -2.20f), 70f),    // corridor floor before the hall
            new Spot("lore_03", "Scroll_Paper_H_Large",  new Vector3( 2.05f, 0f,  0.50f), 120f),   // by the E entrance brazier (burnt)
            new Spot("lore_04", "Scroll_Paper_V_Small",  new Vector3(-2.90f, 0.2f, 5.50f), 90f),   // plinth of the broken column W2
            new Spot("lore_05", "Scroll_Paper_H_Medium", new Vector3(-4.70f, 0.85f, 7.32f), 85f),  // W back table, next to Anubis
            new Spot("lore_06", "Scroll_Paper_V_Long",   new Vector3( 4.70f, 0.85f, 3.70f), 4f),   // E front table, next to Set
            new Spot("lore_07", "Scroll_Paper_H_Small",  new Vector3(-3.90f, 0f,  9.90f), -40f),   // hall floor, west
            new Spot("lore_08", "Scroll_Paper_V_Medium", new Vector3( 2.85f, 0f,  9.30f), 20f),    // by the broken column E3
            new Spot("lore_09", "Scroll_Paper_V_Small",  new Vector3( 0.42f, 0.5f, 23.28f), 0f),   // vault: base of the Osiris statue
            new Spot("lore_10", "Scroll_Paper_H_Large",  new Vector3(-2.60f, 0f, 19.60f), 60f),    // vault floor, west
        };

        // ------------------------------------------------------------------ menu

        [MenuItem("Legacies/Lore/Build Lore Scrolls", priority = 400)]
        static void BuildMenu()
        {
            if (!SanctuaryLighting.OpenSanctuaryScene()) return;
            Apply();
            SanctuaryLighting.SaveActiveScene();
            var sv = SceneView.lastActiveSceneView;
            if (sv != null) sv.LookAt(new Vector3(-4.7f, 0.9f, 4.3f), Quaternion.Euler(35f, 90f, 0f), 1.2f);
        }

        // ------------------------------------------------------------------ apply

        public static void Apply()
        {
            XRProjectConfigurator.EnsureFolder(k_TexFolder);
            XRProjectConfigurator.EnsureFolder(k_MatFolder);
            XRProjectConfigurator.EnsureFolder(k_PrefabFolder);

            int mask = SanctuaryUI.EnsureInteractionLayer(k_LayerIndex, k_Layer);
            var prefabs = BuildPrefabs(mask);

            var scene = EditorSceneManager.GetActiveScene();
            var roots = scene.GetRootGameObjects();
            var env = roots.FirstOrDefault(g => g.name == "Environment")?.transform;
            var puzzle = roots.FirstOrDefault(g => g.name == "PuzzleArea")?.transform;
            if (env == null) env = new GameObject("Environment").transform;
            if (puzzle == null) puzzle = new GameObject("PuzzleArea").transform;

            // Clean up: previous build + the old placeholder cylinders
            var old = env.Find(k_LoreRoot);
            if (old != null) Object.DestroyImmediate(old.gameObject);
            var hintRoot = puzzle.Find(k_HintRoot);
            if (hintRoot == null) { hintRoot = new GameObject(k_HintRoot).transform; hintRoot.SetParent(puzzle, false); }
            foreach (Transform t in hintRoot.Cast<Transform>().ToArray()) Object.DestroyImmediate(t.gameObject);
            var loreRoot = new GameObject(k_LoreRoot).transform;
            loreRoot.SetParent(env, false);

            var cam = Camera.main;
            int lore = 0, hints = 0;
            foreach (var spot in k_Spots)
            {
                var v = k_Variants.First(x => x.Name == spot.Variant);
                var parent = v.Kind == ScrollKind.Hint ? hintRoot : loreRoot;
                var go = (GameObject)PrefabUtility.InstantiatePrefab(prefabs[v.Name], parent);
                go.name = $"{v.Name}_{spot.Id}";
                // Lies flat on the surface, resting on the thickest roll (its collider is 8 mm fatter than the mesh)
                go.transform.SetPositionAndRotation(spot.Surface + Vector3.up * (v.WoundDiameter * 0.5f + 0.010f),
                                                    Quaternion.Euler(90f, spot.Yaw, 0f));
                var scroll = go.GetComponent<LoreScroll>();
                scroll.scrollId = spot.Id;
                if (scroll.sheetCanvas != null) scroll.sheetCanvas.worldCamera = cam;
                PrefabUtility.RecordPrefabInstancePropertyModifications(scroll);
                if (scroll.sheetCanvas != null) PrefabUtility.RecordPrefabInstancePropertyModifications(scroll.sheetCanvas);
                if (v.Kind == ScrollKind.Hint) hints++; else lore++;
            }

            // Hands (Near-Far) can take scrolls
            int hands = 0;
            foreach (var nf in Object.FindObjectsByType<NearFarInteractor>(FindObjectsInactive.Include))
            {
                nf.interactionLayers = nf.interactionLayers.value | mask;
                EditorUtility.SetDirty(nf);
                if (PrefabUtility.IsPartOfPrefabInstance(nf)) PrefabUtility.RecordPrefabInstancePropertyModifications(nf);
                hands++;
            }

            EditorSceneManager.MarkSceneDirty(scene);
            AssetDatabase.SaveAssets();
            SetupState.Log($"Lore scrolls: {lore} lore + {hints} hint scrolls placed ({prefabs.Count} prefabs in {k_PrefabFolder}); " +
                           $"interaction layer '{k_Layer}' = {mask} added to {hands} hand interactor(s).");
        }

        // ------------------------------------------------------------------ prefabs

        static Dictionary<string, GameObject> BuildPrefabs(int mask)
        {
            var fonts = (title: LoadFont("Cinzel SemiBold SDF"), body: LoadFont("Cormorant Garamond Medium SDF"));
            var wood = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Art/Materials/M_Scroll_Wood.mat") ??
                       LitMaterial("M_Scroll_Wood_Lore", null, new Color(0.30f, 0.18f, 0.09f), 0.3f, 0f);
            var bronze = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Art/Materials/M_Bronze_Aged.mat") ??
                         LitMaterial("M_Scroll_Bronze", null, new Color(0.45f, 0.31f, 0.17f), 0.45f, 0.85f);
            var cord = LitMaterial("M_Scroll_Cord_Blue", null, new Color(0.10f, 0.18f, 0.38f), 0.15f, 0f);

            var result = new Dictionary<string, GameObject>();
            foreach (var v in k_Variants)
            {
                var sprite = SheetSprite(v.Texture, v.Kind == ScrollKind.Hint ? k_HintBorderPx : 0);
                var paper = LitMaterial($"M_ScrollRoll_{v.Texture.Replace("T_Scroll_", "")}{(v.Tint == Color.white ? "" : "_Tinted")}",
                                        sprite.texture, v.Tint, 0.12f, 0f);
                var go = BuildScroll(v, sprite, paper, wood, bronze, cord, mask, fonts.title, fonts.body);
                string path = $"{k_PrefabFolder}/{v.Name}.prefab";
                var prefab = PrefabUtility.SaveAsPrefabAsset(go, path);
                Object.DestroyImmediate(go);
                if (prefab == null) throw new Exception("Could not save prefab " + path);
                result[v.Name] = prefab;
            }
            return result;
        }

        static GameObject BuildScroll(Variant v, Sprite sprite, Material paper, Material wood, Material bronze, Material cord,
                                      int mask, TMP_FontAsset titleFont, TMP_FontAsset bodyFont)
        {
            bool vertical = v.Orientation == ScrollOrientation.Vertical;
            bool hint = v.Kind == ScrollKind.Hint;
            float heldD = (hint ? 0.018f : 0.016f) * k_Thick;              // the held roll stays thinner
            float gap = (heldD + v.WoundDiameter) * 0.5f + 0.001f;
            // Roll meshes: Unity's cylinder is along its local Y – lay it along X for vertical scrolls
            var rollRot = vertical ? Quaternion.Euler(0f, 0f, 90f) : Quaternion.identity;
            int rollAxis = vertical ? 0 : 1;                                // CapsuleCollider.direction

            var root = new GameObject(v.Name);
            var hover = new List<Renderer>();
            var glow = new List<Renderer>();

            Transform Roll(string name, float woundD, out Transform wound)
            {
                var r = new GameObject(name).transform;
                r.SetParent(root.transform, false);
                wound = Prop(PrimitiveType.Cylinder, "Wound", r, Vector3.zero, rollRot, new Vector3(woundD, v.Breadth / 2f, woundD), paper).transform;
                hover.Add(wound.GetComponent<Renderer>());
                if (hint)
                {
                    // Wooden rod through the roll, bronze caps and knobs at both ends (like the task scroll)
                    float rodLen = v.Breadth + 0.03f * k_Thick, end = v.Breadth / 2f + 0.012f * k_Thick;
                    Vector3 Along(float t) => vertical ? new Vector3(t, 0f, 0f) : new Vector3(0f, t, 0f);
                    Prop(PrimitiveType.Cylinder, "Rod", r, Vector3.zero, rollRot, new Vector3(0.011f * k_Thick, rodLen / 2f, 0.011f * k_Thick), wood);
                    foreach (var s in new[] { -1f, 1f })
                    {
                        var cap = Prop(PrimitiveType.Cylinder, s > 0 ? "Cap_A" : "Cap_B", r, Along(s * end), rollRot, new Vector3(0.034f * k_Thick, 0.004f * k_Thick, 0.034f * k_Thick), bronze);
                        var knob = Prop(PrimitiveType.Sphere, s > 0 ? "Knob_A" : "Knob_B", r, Along(s * (end + 0.012f * k_Thick)), Quaternion.identity, Vector3.one * 0.016f * k_Thick, bronze);
                        hover.Add(cap.GetComponent<Renderer>());
                        hover.Add(knob.GetComponent<Renderer>());
                    }
                }
                var col = r.gameObject.AddComponent<CapsuleCollider>();
                col.direction = rollAxis;
                col.radius = woundD * 0.5f + 0.008f;
                col.height = v.Breadth + (hint ? 0.07f * k_Thick : 0.01f);
                return r;
            }

            var held = Roll("Roll_Held", heldD, out _);
            var free = Roll("Roll_Free", v.WoundDiameter, out var freeWound);
            free.localPosition = vertical ? new Vector3(0f, -gap, 0f) : new Vector3(gap, 0f, 0f);

            // Cord around the closed bundle (hint only): a flattened ring around both rolls
            GameObject tie = null;
            if (hint)
            {
                float across = gap + v.WoundDiameter + 0.006f, depth = v.WoundDiameter + 0.006f;
                var center = vertical ? new Vector3(0f, -gap / 2f, 0f) : new Vector3(gap / 2f, 0f, 0f);
                // after rollRot (Z 90°) the ring's local X runs along the stacking axis (parent Y) – same numbers either way
                tie = Prop(PrimitiveType.Cylinder, "Cord", root.transform, center, rollRot, new Vector3(across, 0.004f * k_Thick, depth), cord);
                glow.Add(tie.GetComponent<Renderer>());
            }

            // Hand holds the held roll: lower part when it stands upright, the middle when it lies across
            var attach = new GameObject("Attach").transform;
            attach.SetParent(root.transform, false);
            attach.localPosition = vertical ? Vector3.zero : new Vector3(0f, -v.Breadth * 0.25f, 0f);

            // ---- the sheet: world-space canvas → RectMask2D window → fixed content
            float upm = 1f / k_CanvasScale;
            var canvasGo = new GameObject("Sheet", typeof(RectTransform), typeof(Canvas));
            var ct = (RectTransform)canvasGo.transform;
            ct.SetParent(root.transform, false);
            ct.localScale = Vector3.one * k_CanvasScale;
            ct.localPosition = new Vector3(0f, 0f, 0.0015f);
            float full = (gap + v.Length) * upm, breadth = v.Breadth * upm;
            ct.sizeDelta = vertical ? new Vector2(breadth, full) : new Vector2(full, breadth);
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.additionalShaderChannels = AdditionalCanvasShaderChannels.TexCoord1 | AdditionalCanvasShaderChannels.Normal | AdditionalCanvasShaderChannels.Tangent;
            canvas.sortingOrder = 0;
            canvas.enabled = false;                                          // closed; LoreScroll enables it while open

            var window = NewRect("Window", ct);
            var rm = window.gameObject.AddComponent<RectMask2D>();
            rm.softness = vertical ? new Vector2Int(0, 10) : new Vector2Int(10, 0);
            var content = NewRect("Content", window);

            var bg = Stretch(NewRect("Papyrus", content), 0f);
            var img = bg.gameObject.AddComponent<Image>();
            img.sprite = sprite;
            img.color = v.Tint * new Color(0.92f, 0.92f, 0.92f, 1f);      // unlit UI – a touch darker for the dim tomb
            img.raycastTarget = false;
            if (hint) { img.type = Image.Type.Sliced; img.pixelsPerUnitMultiplier = 2f; img.fillCenter = true; }

            // Text placeholders (empty): margins keep clear of the rolls and of the reinforced border
            float margin = (hint ? 70f : 50f);
            float lead = gap * upm + 30f;                                   // the held-roll side
            var title = Label("Title", content, titleFont, 30f, InkFaded, FontStyles.Normal, 6f, TextAlignmentOptions.Top);
            var body = Label("Body", content, bodyFont, 26f, Ink, FontStyles.Normal, 0f, TextAlignmentOptions.TopLeft);
            // Horizontal content is mirrored at runtime for the right hand (anchored to the other side), so keep both sides equal
            float sideX = vertical ? margin : Mathf.Max(margin, lead);
            float topY = vertical ? Mathf.Max(margin, lead) : margin;
            Stretch(title.rectTransform, 0f, sideX, sideX, topY, -1f, 52f);
            Stretch(body.rectTransform, 0f, sideX, sideX, topY + 64f, margin, -1f);

            // ---- physics + interaction
            var rb = root.AddComponent<Rigidbody>();
            rb.mass = 0.15f;
            rb.linearDamping = 0.2f;
            rb.angularDamping = 2.5f;                                     // a bumped scroll does not roll across the room
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;

            var grab = root.AddComponent<XRGrabInteractable>();
            grab.interactionLayers = mask;
            grab.selectMode = InteractableSelectMode.Multiple;               // the second hand takes the free roll
            grab.movementType = XRBaseInteractable.MovementType.Instantaneous; // steady sheet for reading
            grab.throwOnDetach = true;
            grab.useDynamicAttach = false;
            grab.attachTransform = attach;
            var transformer = root.AddComponent<XRGeneralGrabTransformer>();
            transformer.allowTwoHandedRotation = XRGeneralGrabTransformer.TwoHandedRotationMode.FirstHandOnly;

            var scroll = root.AddComponent<LoreScroll>();
            scroll.kind = v.Kind;
            scroll.orientation = v.Orientation;
            scroll.heldRoll = held;
            scroll.freeRoll = free;
            scroll.freeWound = freeWound;
            scroll.tie = tie;
            scroll.sheetCanvas = canvas;
            scroll.sheetWindow = window;
            scroll.sheetContent = content;
            scroll.titleText = title;
            scroll.bodyText = body;
            scroll.sheetLength = v.Length;
            scroll.sheetBreadth = v.Breadth;
            scroll.closedGap = gap;
            scroll.woundClosedDiameter = v.WoundDiameter;
            scroll.woundOpenDiameter = Mathf.Max(heldD * 0.8f, 0.012f);
            scroll.hoverRenderers = hover.ToArray();
            scroll.hoverIntensity = 0.9f;
            scroll.idleGlowRenderers = glow.ToArray();
            return root;
        }

        // ------------------------------------------------------------------ assets

        static Sprite SheetSprite(string name, int border)
        {
            string path = $"{k_TexFolder}/{name}.png";
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var ti = AssetImporter.GetAtPath(path) as TextureImporter;
            if (ti == null) throw new Exception("Scroll texture missing: " + path + " (copy the PNGs into Art/Scrolls/Textures).");
            var b = new Vector4(border, border, border, border);
            if (ti.textureType != TextureImporterType.Sprite || ti.spriteBorder != b || !ti.mipmapEnabled || ti.maxTextureSize != 1024)
            {
                ti.textureType = TextureImporterType.Sprite;
                ti.spriteImportMode = SpriteImportMode.Single;
                ti.spriteBorder = b;
                ti.alphaIsTransparency = true;
                ti.mipmapEnabled = true;                   // world-space: no shimmering at a distance
                ti.mipmapFilter = TextureImporterMipFilter.KaiserFilter;
                ti.wrapMode = TextureWrapMode.Clamp;
                ti.filterMode = FilterMode.Trilinear;
                ti.anisoLevel = 2;
                ti.maxTextureSize = 1024;
                ti.textureCompression = TextureImporterCompression.CompressedHQ;
                ti.SaveAndReimport();
            }
            var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(path);
            if (sprite == null) throw new Exception("Could not load sprite " + path);
            return sprite;
        }

        /// <summary>URP/Lit (or Standard) with the _EMISSION keyword kept on – LoreScroll drives the emission per renderer.</summary>
        static Material LitMaterial(string name, Texture2D tex, Color color, float smoothness, float metallic)
        {
            string path = $"{k_MatFolder}/{name}.mat";
            var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            bool urp = shader.name.StartsWith("Universal");
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(shader) { name = name }; AssetDatabase.CreateAsset(m, path); }
            else m.shader = shader;
            m.SetColor(urp ? "_BaseColor" : "_Color", color);
            string baseMap = urp ? "_BaseMap" : "_MainTex";
            m.SetTexture(baseMap, tex);
            // Use the middle of the sheet texture on the roll (no torn edge, no border)
            m.SetTextureScale(baseMap, new Vector2(0.6f, 0.6f));
            m.SetTextureOffset(baseMap, new Vector2(0.2f, 0.2f));
            m.SetFloat(urp ? "_Smoothness" : "_Glossiness", smoothness);
            m.SetFloat("_Metallic", metallic);
            SanctuaryInteraction.PrepareEmission(m);
            m.enableInstancing = true;
            EditorUtility.SetDirty(m);
            return m;
        }

        static TMP_FontAsset LoadFont(string assetName) =>
            AssetDatabase.LoadAssetAtPath<TMP_FontAsset>($"{k_FontFolder}/{assetName}.asset") ?? TMP_Settings.defaultFontAsset;

        // ------------------------------------------------------------------ helpers

        static GameObject Prop(PrimitiveType type, string name, Transform parent, Vector3 pos, Quaternion rot, Vector3 scale, Material mat)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = rot;
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = mat;
            var mr = go.GetComponent<MeshRenderer>();
            mr.shadowCastingMode = ShadowCastingMode.Off;              // tiny props: no shadow cost
            Object.DestroyImmediate(go.GetComponent<Collider>());
            return go;
        }

        static RectTransform NewRect(string name, Transform parent)
        {
            var rt = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = Vector2.zero;
            return rt;
        }

        /// <summary>
        /// Stretches to the parent with margins. If <paramref name="height"/> &gt; 0 the rect is pinned to the top with that height;
        /// otherwise it fills down to <paramref name="bottom"/>.
        /// </summary>
        static RectTransform Stretch(RectTransform rt, float all, float left = -1f, float right = -1f, float top = -1f, float bottom = -1f, float height = -1f)
        {
            if (left < 0f) left = all; if (right < 0f) right = all; if (top < 0f) top = all; if (bottom < 0f) bottom = all;
            if (height > 0f)
            {
                rt.anchorMin = new Vector2(0f, 1f); rt.anchorMax = new Vector2(1f, 1f); rt.pivot = new Vector2(0.5f, 1f);
                rt.offsetMin = new Vector2(left, -top - height);
                rt.offsetMax = new Vector2(-right, -top);
            }
            else
            {
                rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.pivot = new Vector2(0.5f, 0.5f);
                rt.offsetMin = new Vector2(left, bottom);
                rt.offsetMax = new Vector2(-right, -top);
            }
            return rt;
        }

        static TextMeshProUGUI Label(string name, Transform parent, TMP_FontAsset font, float size, Color color, FontStyles style,
                                     float spacing, TextAlignmentOptions align)
        {
            var tmp = NewRect(name, parent).gameObject.AddComponent<TextMeshProUGUI>();
            if (font != null) tmp.font = font;
            tmp.text = string.Empty;
            tmp.fontSize = size;
            tmp.color = color;
            tmp.fontStyle = style;
            tmp.characterSpacing = spacing;
            tmp.alignment = align;
            tmp.textWrappingMode = TextWrappingModes.Normal;
            tmp.overflowMode = TextOverflowModes.Truncate;
            tmp.raycastTarget = false;
            return tmp;
        }
    }
}
