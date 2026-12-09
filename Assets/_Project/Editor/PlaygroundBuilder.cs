using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Overpowered.EditorTools
{
    /// <summary>Builds the M1 playground scene and its prefabs. Safe to re-run: it overwrites.</summary>
    public static class PlaygroundBuilder
    {
        private const string Art = "Assets/_Project/Art/Mr. Monopoly/";
        private const string Prefabs = "Assets/_Project/Prefabs/";
        private const string ScenePath = "Assets/_Project/Scenes/Playground.unity";
        private const float PlayerMaxHealth = 175f;
        private const float DummyHealth = 200f;
        private static Texture2D pixelFont;
        private const string PixelPath = "Assets/_Project/Art/Pixel.png";

        [MenuItem("Overpowered/Build M1 Playground")]
        public static void Build()
        {
            AssetDatabase.Refresh();
            EnsurePixel();
            pixelFont = LoadPixelFont();
            var floorTile = LoadTile("KaabaFloor.png", 16f);
            var wallTile = LoadTile("KaabaWall.png", 16f);

            EnsureSilhouetteMaterial();
            var idle1 = Load(Art + "Idle/Mr. Monopoly-Idle-1.png");
            var weaponSprite = Load(Art + "Mr. Monopoly Weapon.png");
            var pixel = Load(PixelPath);
            var controller = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(Art + "Mr_ Monopoly.controller");

            var cardSet = BuildCardSet();
            var thrown = BuildCards(cardSet.Get(5), out var ground);
            var special = BuildSpecialAssets(weaponSprite);
            var player = BuildPlayer(idle1, weaponSprite, controller, thrown, ground, cardSet, special, pixel);
            var miyako = BuildMiyako(pixel, controller);
            var memo = BuildMemo(pixel, controller);
            var arda = BuildArda(pixel, controller);
            var marx = BuildMarx(pixel, controller);
            var mcgregor = BuildMcGregor(pixel, controller);
            var golgeAnimator = BuildAnimator(controller, GolgeArt, "Golge", Frames(GolgeArt, "Idle", "Golge-Idle", 2), Frames(GolgeArt, "Running", "Golge-Running", 3)); // made once: both prefabs use it
            var golgeShade = BuildGolgeShade(pixel, golgeAnimator);
            var golge = BuildGolge(pixel, golgeAnimator, golgeShade);
            var ada = BuildAdaAll(pixel, controller, out var poodle, out var bigLab);
            BuildCatalog(player, miyako, memo, arda, marx, mcgregor, golge, ada);
            var agentList = BuildAgentPrefabList(miyako, memo, arda, marx, mcgregor, golge, golgeShade, ada, poodle, bigLab);
            var dummyKinds = BuildDummies(LoadPixelSprite("Assets/_Project/Art/Dummy/Training Dummy.png", 16f), pixel);

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // Camera
            var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
            var cam = camGo.AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = 6f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.1f, 0.075f, 0.06f);
            camGo.transform.position = new Vector3(0, 0, -10f);
            camGo.AddComponent<AudioListener>();
            camGo.AddComponent<CameraRig>();

            var environment = new GameObject("Environment").transform;
            environment.gameObject.AddComponent<Arena>(); // walkable area (default matches the border walls)
            var characters = new GameObject("Characters").transform;
            var dummies = new GameObject("Dummies").transform;
            dummies.SetParent(characters);

            // Floor: tiled slate flagstones, cut to a circle (the ring wall hides the rough edge)
            var floor = new GameObject("Floor");
            floor.transform.SetParent(environment);
            var fr = floor.AddComponent<SpriteRenderer>();
            fr.sprite = floorTile;
            fr.drawMode = SpriteDrawMode.Tiled;
            fr.size = new Vector2(2f * (ArenaRadius + 1f), 2f * (ArenaRadius + 1f));
            fr.sortingOrder = -10;
            fr.maskInteraction = SpriteMaskInteraction.VisibleInsideMask;
            var floorMask = new GameObject("Floor Mask");
            floorMask.transform.SetParent(environment);
            floorMask.transform.localScale = Vector3.one * (ArenaRadius * 2f + 1f);
            floorMask.AddComponent<SpriteMask>().sprite = LoadFx("Circle.png");

            // Walls
            var walls = new GameObject("Walls");
            walls.transform.SetParent(environment);
            // The border: a ring of short wall pieces just outside the arena radius (it cannot be broken)
            const int ringPieces = 64;
            float ringMid = ArenaRadius + 0.5f;
            float pieceLength = 2f * (ArenaRadius + 1f) * Mathf.Tan(Mathf.PI / ringPieces) + 0.2f; // a little overlap, so there are no gaps
            for (int i = 0; i < ringPieces; i++)
            {
                float angle = i * Mathf.PI * 2f / ringPieces;
                var piece = MakeWall(walls.transform, pixel, wallTile, new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * ringMid, new Vector2(pieceLength, 1f));
                piece.transform.rotation = Quaternion.Euler(0f, 0f, angle * Mathf.Rad2Deg + 90f);
                piece.name = "Border " + i;
            }
            BuildKaabaMap(walls.transform, environment, pixel, wallTile);

            // Networking: the player is spawned by the NetworkManager when someone hosts or joins
            var nmGo = new GameObject("Network Manager");
            var nm = nmGo.AddComponent<Unity.Netcode.NetworkManager>();
            var utp = nmGo.AddComponent<Unity.Netcode.Transports.UTP.UnityTransport>();
            nm.NetworkConfig = new Unity.Netcode.NetworkConfig { NetworkTransport = utp, PlayerPrefab = player, ConnectionApproval = true };
            nm.NetworkConfig.Prefabs.NetworkPrefabsLists.Add(agentList); // the other agents (Mr. Monopoly is the default player prefab)
            nmGo.AddComponent<NetBootstrap>();

            // The match loop (server-run)
            var matchGo = new GameObject("Match Manager");
            matchGo.AddComponent<Unity.Netcode.NetworkObject>();
            matchGo.AddComponent<MatchManager>();

            // The cards on the floor (server-owned list, drawn by everyone)
            var worldGo = new GameObject("Card World");
            worldGo.AddComponent<Unity.Netcode.NetworkObject>();
            var cw = worldGo.AddComponent<CardWorld>();
            Set(cw, "groundPrefab", AssetDatabase.LoadAssetAtPath<GroundCard>(Prefabs + "Ground Card.prefab")); // reload: the scene swap unloaded the old reference
            Set(cw, "cardSet", cardSet);

            // Which inner wall blocks are cracked or broken (server-owned list, applied by everyone)
            var wallsGo = new GameObject("Breakable Walls");
            wallsGo.AddComponent<Unity.Netcode.NetworkObject>();
            var breakable = wallsGo.AddComponent<BreakableWalls>();
            SetArray(breakable, "cracks", LoadPixelSprite("Assets/_Project/Art/Environment/Cracks-1.png", 16f), LoadPixelSprite("Assets/_Project/Art/Environment/Cracks-2.png", 16f));
            Set(breakable, "ring", LoadFx("Ring.png"));

            // Marx's fields and tracks (server-owned list, drawn by everyone)
            var tilesGo = new GameObject("Tile World");
            tilesGo.AddComponent<Unity.Netcode.NetworkObject>();
            BuildTileWorld(tilesGo.AddComponent<TileWorld>());

            // Skill bar (bottom of the screen)
            var hud = new GameObject("HUD");
            var canvas = hud.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = hud.AddComponent<UnityEngine.UI.CanvasScaler>();
            scaler.uiScaleMode = UnityEngine.UI.CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            var menu = hud.AddComponent<MenuScreen>();
            Set(menu, "pixelFont", pixelFont);
            var matchHud = hud.AddComponent<MatchHud>();
            Set(matchHud, "pixelFont", pixelFont);
            var select = hud.AddComponent<CharacterSelect>();
            Set(select, "pixelFont", pixelFont);
            var bar = hud.AddComponent<SkillBar>();
            var barSo = new SerializedObject(bar);
            barSo.FindProperty("whitePixel").objectReferenceValue = pixel;
            barSo.FindProperty("pixelFont").objectReferenceValue = pixelFont;
            var slotsProp = barSo.FindProperty("slots");
            slotsProp.arraySize = 3;
            string[] keys = { "LMB", "RMB", "SPACE" };
            Sprite[] icons = { LoadIcon("Skill-Primary"), LoadIcon("Skill-Secondary"), LoadIcon("Skill-Special") };
            for (int i = 0; i < 3; i++)
            {
                var slot = slotsProp.GetArrayElementAtIndex(i);
                slot.FindPropertyRelative("key").stringValue = keys[i];
                slot.FindPropertyRelative("icon").objectReferenceValue = icons[i];
            }
            barSo.ApplyModifiedPropertiesWithoutUndo();

            PlaceDummies(dummies, dummyKinds);

            EditorSceneManager.SaveScene(scene, ScenePath);

            var settings = EditorBuildSettings.scenes;
            var list = new System.Collections.Generic.List<EditorBuildSettingsScene>(settings);
            if (!list.Exists(s => s.path == ScenePath))
                list.Insert(0, new EditorBuildSettingsScene(ScenePath, true));
            EditorBuildSettings.scenes = list.ToArray();

            AssetDatabase.SaveAssets();
            // Reopen the saved scene so Netcode registers its scene objects cleanly (avoids errors on the first Play after a rebuild)
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            Debug.Log("Playground built at " + ScenePath);
        }

        private static Sprite Load(string path)
        {
            var s = AssetDatabase.LoadAssetAtPath<Sprite>(path);
            if (s == null) Debug.LogError("Missing sprite: " + path);
            return s;
        }

        private static void EnsurePixel()
        {
            if (File.Exists(PixelPath)) return;
            var tex = new Texture2D(4, 4, TextureFormat.RGBA32, false);
            var px = new Color[16];
            for (int i = 0; i < px.Length; i++) px[i] = Color.white;
            tex.SetPixels(px);
            File.WriteAllBytes(PixelPath, tex.EncodeToPNG());
            AssetDatabase.ImportAsset(PixelPath);
            var imp = (TextureImporter)AssetImporter.GetAtPath(PixelPath);
            imp.textureType = TextureImporterType.Sprite;
            imp.spritePixelsPerUnit = 4f; // 4px texture == 1 unit
            imp.filterMode = FilterMode.Point;
            imp.SaveAndReimport();
        }

        // ---------- the map: a round courtyard with a black block in the middle and a well in four corners ----------

        private const float ArenaRadius = 19f;
        // A fountain sits against the border wall, at the corners of the square whose corners touch the rim (45 degrees)
        private static readonly Vector2 FountainSpot = Vector2.one * (Mathf.Round((ArenaRadius - 1f) / Mathf.Sqrt(2f) * 16f) / 16f); // on the pixel grid
        private const float CenterHalf = 2f;  // the block is 4 by 4

        // The crescent in front of a well: an arc of blocks, `CrescentDistance` from the well and facing the middle
        private const float CrescentDistance = 5f;
        private const float CrescentHalfAngle = 55f;

        private static System.Collections.Generic.List<Vector2Int> CrescentCells()
        {
            // Every cell whose middle lies in a thin ring around the well, on the side facing the middle of the map
            var cells = new System.Collections.Generic.List<Vector2Int>();
            Vector2 well = FountainSpot;
            Vector2 toMiddle = -well.normalized;
            int wx = Mathf.FloorToInt(well.x), wy = Mathf.FloorToInt(well.y);
            for (int x = wx - 9; x <= wx + 9; x++)
                for (int y = wy - 9; y <= wy + 9; y++)
                {
                    Vector2 off = new Vector2(x + 0.5f, y + 0.5f) - well;
                    if (Mathf.Abs(off.magnitude - CrescentDistance) > 0.6f) continue; // a stepped arc, one block thick
                    if (Vector2.Angle(off, toMiddle) > CrescentHalfAngle) continue;
                    cells.Add(new Vector2Int(x, y));
                }
            return cells;
        }

        // A cell and its mirror images: the grid cell x maps to -x-1 when flipped
        private static Vector2Int Mirrored(Vector2Int c, bool flipX, bool flipY) =>
            new Vector2Int(flipX ? -c.x - 1 : c.x, flipY ? -c.y - 1 : c.y);

        private static void BuildKaabaMap(Transform walls, Transform environment, Sprite pixel, Sprite brick)
        {
            // The block in the middle: nothing breaks it, and shots bounce off it
            var center = new GameObject("Center");
            center.transform.SetParent(environment);
            var box = center.AddComponent<BoxCollider2D>();
            box.size = new Vector2(CenterHalf * 2f, CenterHalf * 2f);
            var mirror = center.AddComponent<CenterMirror>();
            Set(mirror, "flash", LoadFx("Ring.png"));
            Plate(center.transform, "Shadow", pixel, new Color(0f, 0f, 0f, 0.4f), CenterHalf * 2f + 0.2f, new Vector3(0.2f, -0.24f, 0f), -7);
            Plate(center.transform, "Outline", pixel, new Color(0.02f, 0.02f, 0.03f), CenterHalf * 2f + 0.2f, Vector3.zero, -6);
            Plate(center.transform, "Body", pixel, new Color(0.075f, 0.075f, 0.09f), CenterHalf * 2f, Vector3.zero, -5);
            Plate(center.transform, "Gold Edge", pixel, new Color(0.72f, 0.58f, 0.2f), CenterHalf * 2f - 0.5f, Vector3.zero, -4);
            Plate(center.transform, "Top", pixel, new Color(0.1f, 0.1f, 0.12f), CenterHalf * 2f - 0.8f, Vector3.zero, -3);

            // Wall blocks that break: eight pillars around the middle, and a crescent in front of each well
            var pillars = new System.Collections.Generic.List<Vector2Int>();
            for (int k = 0; k < 8; k++)
            {
                float a = (22.5f + 45f * k) * Mathf.Deg2Rad;
                pillars.Add(new Vector2Int(Mathf.FloorToInt(7.5f * Mathf.Cos(a)), Mathf.FloorToInt(7.5f * Mathf.Sin(a))));
            }
            MakeBlockCells(walls, "Pillars", pixel, brick, pillars);

            var shields = new System.Collections.Generic.List<Vector2Int>();
            foreach (var flipX in new[] { false, true })
                foreach (var flipY in new[] { false, true })
                    foreach (var c in CrescentCells()) shields.Add(Mirrored(c, flipX, flipY));
            MakeBlockCells(walls, "Well Crescents", pixel, brick, shields);

            // The fountains (heal, then rest). They are in the scene so every machine builds them
            var wellsGo = new GameObject("Wells");
            wellsGo.AddComponent<Unity.Netcode.NetworkObject>();
            var wells = wellsGo.AddComponent<ZamzamWells>();
            var positions = new System.Collections.Generic.List<Vector2>();
            foreach (var flipX in new[] { false, true })
                foreach (var flipY in new[] { false, true })
                {
                    positions.Add(new Vector2(flipX ? -FountainSpot.x : FountainSpot.x, flipY ? -FountainSpot.y : FountainSpot.y));
                }
            var so = new SerializedObject(wells);
            so.FindProperty("basinSprite").objectReferenceValue = LoadPixelSprite("Assets/_Project/Art/Environment/Fountain-Basin.png", 16f);
            so.FindProperty("waterSprite").objectReferenceValue = LoadPixelSprite("Assets/_Project/Art/Environment/Fountain-Water.png", 16f);
            so.FindProperty("waterLowSprite").objectReferenceValue = LoadPixelSprite("Assets/_Project/Art/Environment/Fountain-WaterLow.png", 16f);
            so.FindProperty("streamSpriteA").objectReferenceValue = LoadPixelSprite("Assets/_Project/Art/Environment/Fountain-Stream1.png", 16f);
            so.FindProperty("streamSpriteB").objectReferenceValue = LoadPixelSprite("Assets/_Project/Art/Environment/Fountain-Stream2.png", 16f);
            var prop = so.FindProperty("positions");
            prop.arraySize = positions.Count;
            for (int i = 0; i < positions.Count; i++) prop.GetArrayElementAtIndex(i).vector2Value = positions[i];
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void Plate(Transform parent, string name, Sprite pixel, Color color, float size, Vector3 offset, int order)
        {
            var go = new GameObject(name, typeof(SpriteRenderer));
            go.transform.SetParent(parent, false);
            go.transform.localPosition = offset;
            go.transform.localScale = new Vector3(size, size, 1f);
            var sr = go.GetComponent<SpriteRenderer>();
            sr.sprite = pixel; sr.color = color; sr.sortingOrder = order;
        }

        // Wall blocks (one per grid cell) that Marx's hammer can break
        private static void MakeBlockCells(Transform parent, string name, Sprite pixel, Sprite brick, System.Collections.Generic.IEnumerable<Vector2Int> cells)
        {
            var group = new GameObject(name).transform;
            group.SetParent(parent);
            foreach (var c in cells)
            {
                var block = MakeWall(group, pixel, brick, new Vector2(c.x + 0.5f, c.y + 0.5f), Vector2.one);
                block.name = $"Block {c.x},{c.y}";
                block.AddComponent<WallBlock>();
            }
        }

        private static GameObject MakeWall(Transform parent, Sprite pixel, Sprite brick, Vector2 pos, Vector2 size)
        {
            var w = new GameObject("Wall");
            w.transform.SetParent(parent);
            w.transform.position = pos;

            // Brick top, tiled to the wall's size (the collider follows it)
            var sr = w.AddComponent<SpriteRenderer>();
            sr.sprite = brick;
            sr.drawMode = SpriteDrawMode.Tiled;
            sr.size = size;
            sr.sortingOrder = -5;
            var col = w.AddComponent<BoxCollider2D>();
            col.size = size;

            // Dark outline and a soft drop shadow, as plain tinted pixels
            var edge = new GameObject("Outline", typeof(SpriteRenderer));
            edge.transform.SetParent(w.transform, false);
            edge.transform.localScale = new Vector3(size.x + 0.125f, size.y + 0.125f, 1f);
            var er = edge.GetComponent<SpriteRenderer>();
            er.sprite = pixel; er.color = new Color(0.1f, 0.07f, 0.05f); er.sortingOrder = -6;

            var shadow = new GameObject("Shadow", typeof(SpriteRenderer));
            shadow.transform.SetParent(w.transform, false);
            shadow.transform.localPosition = new Vector3(0.14f, -0.16f, 0f);
            shadow.transform.localScale = new Vector3(size.x + 0.125f, size.y + 0.125f, 1f);
            var shr = shadow.GetComponent<SpriteRenderer>();
            shr.sprite = pixel; shr.color = new Color(0f, 0f, 0f, 0.35f); shr.sortingOrder = -7;
            return w;
        }

        // The outline shader lives in a material under Resources so builds include it
        private static void EnsureSilhouetteMaterial()
        {
            const string path = "Assets/_Project/Resources/Silhouette.mat";
            if (AssetDatabase.LoadAssetAtPath<Material>(path) != null) return;
            var shader = Shader.Find("Overpowered/Silhouette");
            if (shader == null) { Debug.LogError("Silhouette shader not found"); return; }
            AssetDatabase.CreateAsset(new Material(shader), path);
        }

        // A plain pixel-art sprite: point filtering, no compression
        private static Sprite LoadPixelSprite(string path, float pixelsPerUnit)
        {
            AssetDatabase.ImportAsset(path);
            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            imp.textureType = TextureImporterType.Sprite;
            imp.spriteImportMode = SpriteImportMode.Single;
            imp.spritePixelsPerUnit = pixelsPerUnit;
            imp.filterMode = FilterMode.Point;
            imp.mipmapEnabled = false;
            imp.textureCompression = TextureImporterCompression.Uncompressed;
            imp.SaveAndReimport();
            return Load(path);
        }

        private static Sprite LoadTile(string file, float pixelsPerUnit)
        {
            string path = "Assets/_Project/Art/Environment/" + file;
            AssetDatabase.ImportAsset(path);
            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            imp.textureType = TextureImporterType.Sprite;
            imp.spriteImportMode = SpriteImportMode.Single;
            imp.spritePixelsPerUnit = pixelsPerUnit;
            imp.filterMode = FilterMode.Point;
            imp.wrapMode = TextureWrapMode.Repeat;
            imp.mipmapEnabled = false;
            imp.textureCompression = TextureImporterCompression.Uncompressed;
            var settings = new TextureImporterSettings();
            imp.ReadTextureSettings(settings);
            settings.spriteMeshType = SpriteMeshType.FullRect; // required for tiled drawing
            imp.SetTextureSettings(settings);
            imp.SaveAndReimport();
            return Load(path);
        }

        private static Texture2D LoadPixelFont()
        {
            const string path = "Assets/_Project/Art/Fonts/PixelFont.png";
            AssetDatabase.ImportAsset(path);
            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            imp.textureType = TextureImporterType.Default;
            imp.filterMode = FilterMode.Point;
            imp.mipmapEnabled = false;
            imp.alphaIsTransparency = true;
            imp.textureCompression = TextureImporterCompression.Uncompressed;
            imp.npotScale = TextureImporterNPOTScale.None;
            imp.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        private class SpecialAssets
        {
            public ThrownBag Thrown;
            public DroppedBag Dropped;
            public Sprite Circle, Ring;
        }

        // A rebuild keeps the numbers already tuned in the prefabs: every plain value (number, toggle, text, color,
        // vector) on a script that the old prefab also had is copied over, so the code defaults only fill in new
        // fields and new prefabs. To change a number that is already in a prefab, change it in the prefab.
        private static GameObject SavePrefab(GameObject root, string path)
        {
            KeepTuning(root, path);
            return PrefabUtility.SaveAsPrefabAsset(root, path);
        }

        private static void KeepTuning(GameObject root, string path)
        {
            var old = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (old == null) return;
            foreach (var comp in root.GetComponents<MonoBehaviour>())
            {
                if (comp == null || comp is Unity.Netcode.NetworkObject || comp is Unity.Netcode.Components.NetworkTransform) continue;
                var was = old.GetComponent(comp.GetType());
                if (was == null) continue;
                var src = new SerializedObject(was);
                var dst = new SerializedObject(comp);
                var it = src.GetIterator();
                bool enter = true;
                while (it.NextVisible(enter))
                {
                    enter = false; // top-level fields only
                    if (it.name == "m_Script" || it.name.StartsWith("m_") || it.name == "ShowTopMostFoldoutHeaderGroup") continue;
                    switch (it.propertyType)
                    {
                        case SerializedPropertyType.Float:
                        case SerializedPropertyType.Integer:
                        case SerializedPropertyType.Boolean:
                        case SerializedPropertyType.Enum:
                        case SerializedPropertyType.String:
                        case SerializedPropertyType.Color:
                        case SerializedPropertyType.Vector2:
                        case SerializedPropertyType.Vector3:
                        case SerializedPropertyType.Rect:
                            if (dst.FindProperty(it.propertyPath) != null) dst.CopyFromSerializedProperty(it);
                            break;
                    }
                }
                dst.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        private static Sprite LoadFx(string file)
        {
            string path = "Assets/_Project/Art/Fx/" + file;
            AssetDatabase.ImportAsset(path);
            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            imp.textureType = TextureImporterType.Sprite;
            imp.spriteImportMode = SpriteImportMode.Single;
            imp.spritePixelsPerUnit = 64f; // a 64px circle is exactly 1 world unit wide
            imp.filterMode = FilterMode.Point;
            imp.textureCompression = TextureImporterCompression.Uncompressed;
            imp.SaveAndReimport();
            return Load(path);
        }

        private static SpecialAssets BuildSpecialAssets(Sprite bagSprite)
        {
            var a = new SpecialAssets { Circle = LoadFx("Circle.png"), Ring = LoadFx("Ring.png") };

            // The bag in the air: a ground shadow plus a visual that is lifted along an arc
            var tb = new GameObject("Thrown Bag");
            var shadow = new GameObject("Shadow", typeof(SpriteRenderer));
            shadow.transform.SetParent(tb.transform, false);
            shadow.transform.localScale = new Vector3(0.55f, 0.22f, 1f);
            var ssr = shadow.GetComponent<SpriteRenderer>();
            ssr.sprite = a.Circle; ssr.color = new Color(0f, 0f, 0f, 0.35f); ssr.sortingOrder = 3;
            var vis = new GameObject("Visual", typeof(SpriteRenderer));
            vis.transform.SetParent(tb.transform, false);
            var vsr = vis.GetComponent<SpriteRenderer>();
            vsr.sprite = bagSprite; vsr.sortingOrder = 16;
            var thrownComp = tb.AddComponent<ThrownBag>();
            Set(thrownComp, "visual", vis.transform);
            a.Thrown = SavePrefab(tb, Prefabs + "Thrown Bag.prefab").GetComponent<ThrownBag>();
            Object.DestroyImmediate(tb);

            // The empty bag on the floor
            var db = new GameObject("Dropped Bag");
            var dsr = db.AddComponent<SpriteRenderer>();
            dsr.sprite = bagSprite; dsr.sortingOrder = 4;
            db.transform.localScale = Vector3.one * 0.8f;
            var col = db.AddComponent<CircleCollider2D>();
            col.isTrigger = true; col.radius = 0.6f; // x0.8 scale = about 0.5 world units, so it stays easy to walk over
            var droppedComp = db.AddComponent<DroppedBag>();
            Set(droppedComp, "sprite", dsr);
            a.Dropped = SavePrefab(db, Prefabs + "Dropped Bag.prefab").GetComponent<DroppedBag>();
            Object.DestroyImmediate(db);
            return a;
        }

        private static Sprite LoadIcon(string file)
        {
            string path = $"Assets/_Project/Art/Icons/{file}.png";
            AssetDatabase.ImportAsset(path);
            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            imp.textureType = TextureImporterType.Sprite;
            imp.spriteImportMode = SpriteImportMode.Single;
            imp.filterMode = FilterMode.Point;
            imp.textureCompression = TextureImporterCompression.Uncompressed;
            imp.SaveAndReimport();
            return Load(path);
        }

        private static CardSet BuildCardSet()
        {
            var sprites = new Sprite[CardValues.All.Length];
            for (int i = 0; i < sprites.Length; i++)
            {
                string path = $"Assets/_Project/Art/Cards/Card-{CardValues.All[i]}.png";
                AssetDatabase.ImportAsset(path);
                var imp = (TextureImporter)AssetImporter.GetAtPath(path);
                imp.textureType = TextureImporterType.Sprite;
                imp.spriteImportMode = SpriteImportMode.Single;
                imp.spritePixelsPerUnit = 48f;
                imp.filterMode = FilterMode.Point;
                imp.textureCompression = TextureImporterCompression.Uncompressed;
                imp.SaveAndReimport();
                sprites[i] = Load(path);
            }

            const string setPath = "Assets/_Project/Art/Cards/Card Set.asset";
            var set = AssetDatabase.LoadAssetAtPath<CardSet>(setPath);
            if (set == null)
            {
                set = ScriptableObject.CreateInstance<CardSet>();
                AssetDatabase.CreateAsset(set, setPath);
            }
            var so = new SerializedObject(set);
            var prop = so.FindProperty("sprites");
            prop.arraySize = sprites.Length;
            for (int i = 0; i < sprites.Length; i++) prop.GetArrayElementAtIndex(i).objectReferenceValue = sprites[i];
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(set);
            return set;
        }

        private static ThrownCard BuildCards(Sprite sprite, out GroundCard ground)
        {
            // Card lying on the floor (pickup trigger)
            var g = new GameObject("Ground Card");
            var gsr = g.AddComponent<SpriteRenderer>();
            gsr.sprite = sprite;
            gsr.sortingOrder = 2;
            g.transform.localScale = Vector3.one * 1.5f;
            var gcol = g.AddComponent<CircleCollider2D>();
            gcol.isTrigger = true;
            gcol.radius = 0.27f; // x1.5 scale = 0.4 world units
            var gc = g.AddComponent<GroundCard>();
            Set(gc, "sprite", gsr);
            ground = SavePrefab(g, Prefabs + "Ground Card.prefab").GetComponent<GroundCard>();
            Object.DestroyImmediate(g);

            // Card in flight
            var go = new GameObject("Thrown Card");
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sprite;
            sr.sortingOrder = 5;
            go.transform.localScale = Vector3.one * 2f;
            var rb = go.AddComponent<Rigidbody2D>();
            rb.gravityScale = 0f;
            rb.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
            var col = go.AddComponent<CircleCollider2D>();
            col.isTrigger = true;
            col.radius = 0.15f; // x2 scale = 0.3 world units
            var tc = go.AddComponent<ThrownCard>();
            Set(tc, "sprite", sr);
            var thrown = SavePrefab(go, Prefabs + "Thrown Card.prefab").GetComponent<ThrownCard>();
            Object.DestroyImmediate(go);
            return thrown;
        }

        private class Character
        {
            public GameObject Root;
            public CircleCollider2D Collider;
            public SpriteRenderer Body, Weapon;
            public Animator Animator;
            public PlayerController Move;
            public PlayerAim Aim;
        }

        // What every agent has: body, held item, physics, health, movement, aiming and hit feedback
        private static Character BuildCharacterBase(string name, Sprite idle, Sprite weaponSprite, RuntimeAnimatorController controller, float maxHealth, float speed)
        {
            var c = new Character { Root = new GameObject(name) };
            var root = c.Root;
            var rb = root.AddComponent<Rigidbody2D>();
            rb.gravityScale = 0f;
            rb.freezeRotation = true;
            rb.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
            rb.interpolation = RigidbodyInterpolation2D.Interpolate;
            c.Collider = root.AddComponent<CircleCollider2D>();
            c.Collider.radius = 0.35f;

            var body = new GameObject("Body");
            body.transform.SetParent(root.transform, false);
            c.Body = body.AddComponent<SpriteRenderer>();
            c.Body.sprite = idle;
            c.Body.sortingOrder = 10;
            c.Animator = body.AddComponent<Animator>();
            c.Animator.runtimeAnimatorController = controller;

            var weapon = new GameObject("Weapon");
            weapon.transform.SetParent(root.transform, false);
            c.Weapon = weapon.AddComponent<SpriteRenderer>();
            c.Weapon.sprite = weaponSprite;
            c.Weapon.sortingOrder = 11;

            var health = root.AddComponent<Health>();
            SetFloat(health, "maxHealth", maxHealth);
            c.Move = root.AddComponent<PlayerController>();
            SetFloat(c.Move, "baseSpeed", speed);
            c.Aim = root.AddComponent<PlayerAim>();
            Set(c.Move, "animator", c.Animator);
            Set(c.Aim, "body", c.Body);
            Set(c.Aim, "weapon", weapon.transform);
            Set(c.Aim, "weaponRenderer", c.Weapon);

            var stun = root.AddComponent<StunVisual>();
            Set(stun, "target", c.Body);
            var flash = root.AddComponent<HitFlash>();
            Set(flash, "target", c.Body);
            root.AddComponent<ShakeOnHit>();

            // What every agent can have done to them: hidden (vanish, bushes), pulled and pushed, riding Marx's carts
            root.AddComponent<Concealment>();
            root.AddComponent<Displacement>();
            var rider = root.AddComponent<CartRider>();
            Set(rider, "cartSprite", LoadPixelSprite(MarxArt + "Cart.png", 16f));
            return c;
        }

        // Health bar, death, respawn and networking, then save the prefab
        private static GameObject FinishCharacter(Character c, string agentId, Sprite pixel, Behaviour[] ownerOnly, Behaviour[] disableOnDeath, MonoBehaviour[] skills, string prefabName)
        {
            var root = c.Root;
            var bar = root.AddComponent<HealthBar>();
            Set(bar, "pixel", pixel);
            var death = root.AddComponent<DeathEffect>();
            SetArray(death, "disableOnDeath", disableOnDeath);
            SetArray(death, "collidersToDisable", c.Collider);
            SetArray(death, "visuals", c.Body, c.Weapon);
            Set(death, "visualRoot", root.transform);
            var rs = root.AddComponent<Respawner>();
            SetFloat(rs, "delay", 2f);

            // Networking: the owner moves its own player, everyone else sees an interpolated puppet
            root.AddComponent<Unity.Netcode.NetworkObject>();
            var nt = root.AddComponent<Unity.Netcode.Components.NetworkTransform>();
            nt.AuthorityMode = Unity.Netcode.Components.NetworkTransform.AuthorityModes.Owner;
            nt.SyncScaleX = nt.SyncScaleY = nt.SyncScaleZ = false;
            nt.SyncRotAngleX = nt.SyncRotAngleY = nt.SyncRotAngleZ = false;
            nt.SyncPositionZ = false;
            nt.Interpolate = true;
            var net = root.AddComponent<NetPlayer>();
            SetArray(net, "ownerOnly", ownerOnly);
            SetArray(net, "skills", skills);
            Set(net, "animator", c.Animator);
            var so = new SerializedObject(net);
            so.FindProperty("agentId").stringValue = agentId;
            so.ApplyModifiedPropertiesWithoutUndo();

            var prefab = SavePrefab(root, Prefabs + prefabName + ".prefab");
            Object.DestroyImmediate(root);
            return prefab;
        }

        private static GameObject BuildPlayer(Sprite idle, Sprite weaponSprite, RuntimeAnimatorController controller, ThrownCard thrown, GroundCard ground, CardSet cardSet, SpecialAssets special, Sprite pixel)
        {
            var c = BuildCharacterBase("MrMonopoly", idle, weaponSprite, controller, PlayerMaxHealth, 5f);
            var root = c.Root;
            root.AddComponent<Bag>();
            var thrower = root.AddComponent<BagThrower>();
            root.AddComponent<BagScaling>();
            var recall = root.AddComponent<BagRecall>();
            var bagSpecial = root.AddComponent<BagSpecial>();
            root.AddComponent<BagThreshold>();
            root.AddComponent<BagHud>();
            root.AddComponent<MonopolyStats>();

            Set(bagSpecial, "thrownBagPrefab", special.Thrown);
            Set(bagSpecial, "droppedBagPrefab", special.Dropped);
            Set(bagSpecial, "cardSet", cardSet);
            Set(bagSpecial, "circle", special.Circle);
            Set(bagSpecial, "ring", special.Ring);
            Set(thrower, "thrownPrefab", thrown);
            Set(thrower, "cardSet", cardSet);

            return FinishCharacter(c, "monopoly", pixel,
                new Behaviour[] { c.Move, thrower, recall, bagSpecial },
                new Behaviour[] { c.Move, c.Aim, thrower, recall, bagSpecial },
                new MonoBehaviour[] { thrower, recall, bagSpecial }, "MrMonopoly");
        }

        private const string MiyakoArt = "Assets/_Project/Art/Miyako/";
        private const float MiyakoHealth = 165f;
        private const float MiyakoSpeed = 5.5f;

        private static Sprite[] MiyakoFrames(string folder, string prefix, int count) => Frames(MiyakoArt, folder, prefix, count);

        private static Sprite[] Frames(string art, string folder, string prefix, int count)
        {
            var frames = new Sprite[count];
            for (int i = 0; i < count; i++) frames[i] = LoadPixelSprite($"{art}{folder}/{prefix}-{i + 1}.png", 16f);
            return frames;
        }

        private static GameObject BuildMiyako(Sprite pixel, RuntimeAnimatorController baseController)
        {
            var idle = MiyakoFrames("Idle", "Miyako-Idle", 2);
            var run = MiyakoFrames("Running", "Miyako-Running", 3);
            var wand = LoadPixelSprite(MiyakoArt + "Miyako Wand.png", 16f);
            var bubble = LoadPixelSprite(MiyakoArt + "Bubble.png", 16f);
            var pop = LoadPixelSprite(MiyakoArt + "Bubble Pop.png", 16f);
            var controller = BuildMiyakoAnimator(baseController, idle, run);

            // Her stats (health and speed) are set here; her skills' numbers are on the components
            var c = BuildCharacterBase("Miyako", idle[0], wand, controller, MiyakoHealth, MiyakoSpeed);
            var root = c.Root;
            var kit = root.AddComponent<BubbleKit>();
            Set(kit, "bubbleSprite", bubble);
            Set(kit, "popSprite", pop);
            Set(kit, "rimSprite", LoadPixelSprite(MiyakoArt + "Bubble Rim.png", 16f));
            var shooter = root.AddComponent<BubbleShooter>();
            var dash = root.AddComponent<BubbleDash>();
            var storm = root.AddComponent<BubbleStorm>();
            root.AddComponent<MiyakoStats>();

            // Her skills check ownership themselves (the server runs the dash and the bubble hits)
            return FinishCharacter(c, "miyako", pixel,
                new Behaviour[] { c.Move },
                new Behaviour[] { c.Move, c.Aim },
                new MonoBehaviour[] { shooter, dash, storm }, "Miyako");
        }

        private const string MemoArt = "Assets/_Project/Art/Memo/";
        private const float MemoHealth = 165f;
        private const float MemoSpeed = 5.5f;

        private static GameObject BuildMemo(Sprite pixel, RuntimeAnimatorController baseController)
        {
            var idle = Frames(MemoArt, "Idle", "Memo-Idle", 2);
            var run = Frames(MemoArt, "Running", "Memo-Running", 3);
            var book = LoadPixelSprite(MemoArt + "Memo Book.png", 16f);
            var verse = LoadPixelSprite(MemoArt + "Verse.png", 16f);
            var mountain = LoadPixelSprite(MemoArt + "Mountain.png", 16f);
            var controller = BuildAnimator(baseController, MemoArt, "Memo", idle, run);

            var c = BuildCharacterBase("Memo", idle[0], book, controller, MemoHealth, MemoSpeed);
            var root = c.Root;
            var kit = root.AddComponent<VerseKit>();
            Set(kit, "verseSprite", verse);
            Set(kit, "redVerseSprite", LoadPixelSprite(MemoArt + "Verse-Red.png", 16f));
            Set(kit, "ringSprite", LoadFx("Ring.png"));
            var shooter = root.AddComponent<VerseShooter>();
            var fervor = root.AddComponent<Fervor>();
            var caster = root.AddComponent<MountainCaster>();
            Set(caster, "mountainSprite", mountain);
            Set(caster, "circle", LoadFx("Circle.png"));
            SetArray(caster, "crackedSprites", LoadPixelSprite(MemoArt + "Mountain-Cracked-1.png", 16f), LoadPixelSprite(MemoArt + "Mountain-Cracked-2.png", 16f));
            root.AddComponent<MemoStats>();

            return FinishCharacter(c, "memo", pixel,
                new Behaviour[] { c.Move },
                new Behaviour[] { c.Move, c.Aim },
                new MonoBehaviour[] { shooter, fervor, caster }, "Memo");
        }

        private const string ArdaArt = "Assets/_Project/Art/Arda/";
        private const float ArdaHealth = 190f;
        private const float ArdaSpeed = 5.5f;

        private static GameObject BuildArda(Sprite pixel, RuntimeAnimatorController baseController)
        {
            var idle = Frames(ArdaArt, "Idle", "Arda-Idle", 2);
            var run = Frames(ArdaArt, "Running", "Arda-Running", 3);
            var club = LoadPixelSprite(ArdaArt + "Golf Club.png", 16f);
            var controller = BuildAnimator(baseController, ArdaArt, "Arda", idle, run);

            var c = BuildCharacterBase("Arda", idle[0], club, controller, ArdaHealth, ArdaSpeed);
            var root = c.Root;
            var dive = root.AddComponent<ScubaDive>();
            Set(dive, "maskSprite", LoadPixelSprite(ArdaArt + "Scuba Mask.png", 16f));
            Set(dive, "sharkOpen", LoadPixelSprite(ArdaArt + "Shark Open.png", 16f));
            Set(dive, "sharkBite", LoadPixelSprite(ArdaArt + "Shark Bite.png", 16f));
            Set(dive, "circle", LoadFx("Circle.png"));
            Set(dive, "ring", LoadFx("Ring.png"));
            var driver = root.AddComponent<DriverClub>();
            Set(driver, "clubSprite", club);
            Set(driver, "driverSprite", LoadPixelSprite(ArdaArt + "Driver.png", 16f));
            var swing = root.AddComponent<GolfSwing>();
            Set(swing, "swooshSprite", LoadPixelSprite(ArdaArt + "Swoosh.png", 16f));
            Set(swing, "ringSprite", LoadFx("Ring.png"));
            root.AddComponent<ArdaStats>();

            return FinishCharacter(c, "arda", pixel,
                new Behaviour[] { c.Move },
                new Behaviour[] { c.Move, c.Aim },
                new MonoBehaviour[] { swing, dive, driver }, "Arda");
        }

        private const string MarxArt = "Assets/_Project/Art/Marx/";
        private const float MarxHealth = 195f;
        private const float MarxSpeed = 5.5f;

        private static GameObject BuildMarx(Sprite pixel, RuntimeAnimatorController baseController)
        {
            var idle = Frames(MarxArt, "Idle", "Marx-Idle", 2);
            var run = Frames(MarxArt, "Running", "Marx-Running", 3);
            var sickle = LoadPixelSprite(MarxArt + "Sickle.png", 16f);
            var controller = BuildAnimator(baseController, MarxArt, "Marx", idle, run);

            var c = BuildCharacterBase("Marx", idle[0], sickle, controller, MarxHealth, MarxSpeed);
            var root = c.Root;
            var weapon = root.AddComponent<SickleHammer>();
            Set(weapon, "sickleSprite", sickle);
            Set(weapon, "hammerSprite", LoadPixelSprite(MarxArt + "Hammer.png", 16f));
            Set(weapon, "swooshSprite", LoadPixelSprite(ArdaArt + "Swoosh.png", 16f));
            var layer = root.AddComponent<TileLayer>();
            var revolution = root.AddComponent<Revolution>();
            root.AddComponent<MarxStats>();

            return FinishCharacter(c, "marx", pixel,
                new Behaviour[] { c.Move },
                new Behaviour[] { c.Move, c.Aim },
                new MonoBehaviour[] { weapon, layer, revolution }, "Marx");
        }

        private const string McGregorArt = "Assets/_Project/Art/McGregor/";
        private const float McGregorHealth = 185f;
        private const float McGregorSpeed = 5.5f;

        private static GameObject BuildMcGregor(Sprite pixel, RuntimeAnimatorController baseController)
        {
            var idle = Frames(McGregorArt, "Idle", "McGregor-Idle", 2);
            var run = Frames(McGregorArt, "Running", "McGregor-Running", 3);
            var fist = LoadPixelSprite(McGregorArt + "Fist.png", 16f);
            var controller = BuildAnimator(baseController, McGregorArt, "McGregor", idle, run);

            var c = BuildCharacterBase("McGregor", idle[0], fist, controller, McGregorHealth, McGregorSpeed);
            var root = c.Root;
            var punches = root.AddComponent<Punches>();
            Set(punches, "fistSprite", fist);
            Set(punches, "gloveSprite", LoadPixelSprite(McGregorArt + "Glove.png", 16f));
            var dolly = root.AddComponent<DollyThrow>();
            Set(dolly, "dollySprite", LoadPixelSprite(McGregorArt + "Dolly.png", 16f));
            Set(dolly, "wreckSprite", LoadPixelSprite(McGregorArt + "Dolly-Wreck.png", 16f));
            Set(dolly, "smokeSprite", LoadPixelSprite(McGregorArt + "Smoke.png", 16f));
            Set(dolly, "circle", LoadFx("Circle.png"));
            Set(dolly, "ring", LoadFx("Ring.png"));
            Set(punches, "pawSprite", LoadPixelSprite(McGregorArt + "Paw.png", 16f));
            Set(punches, "silverPawSprite", LoadPixelSprite(McGregorArt + "Paw-Silver.png", 16f));
            Set(punches, "gorillaFistSprite", LoadPixelSprite(McGregorArt + "Gorilla-Fist.png", 16f));
            Set(punches, "goldFistSprite", LoadPixelSprite(McGregorArt + "Gorilla-Fist-Gold.png", 16f));
            Set(punches, "ring", LoadFx("Ring.png"));
            Set(punches, "smokeSprite", LoadPixelSprite(McGregorArt + "Smoke.png", 16f));
            Set(punches, "crack", LoadPixelSprite(McGregorArt + "Crack.png", 16f));
            Set(punches, "goldShineSprite", LoadPixelSprite(McGregorArt + "Gorilla-Fist-Gold-Shine.png", 16f));
            var tattoos = root.AddComponent<Tattoos>();
            Set(tattoos, "manIdle", idle);
            Set(tattoos, "manRun", run);
            Set(tattoos, "tigerIdle", Frames(McGregorArt, "Idle", "Tiger-Idle", 2));
            Set(tattoos, "tigerRun", Frames(McGregorArt, "Running", "Tiger-Running", 3));
            Set(tattoos, "gorillaIdle", Frames(McGregorArt, "Idle", "Gorilla-Idle", 4));
            Set(tattoos, "gorillaRun", Frames(McGregorArt, "Running", "Gorilla-Running", 6));
            Set(tattoos, "smokeSprite", LoadPixelSprite(McGregorArt + "Smoke.png", 16f));
            Set(tattoos, "circle", LoadFx("Circle.png"));
            Set(tattoos, "ring", LoadFx("Ring.png"));
            Set(tattoos, "crack", LoadPixelSprite(McGregorArt + "Crack.png", 16f));
            Set(tattoos, "tigerIcons", new Object[] { LoadIcon("McGregor-Tiger-Primary"), LoadIcon("McGregor-Tiger-Secondary"), LoadIcon("McGregor-Gorilla-Special") });
            Set(tattoos, "gorillaIcons", new Object[] { LoadIcon("McGregor-Gorilla-Primary"), LoadIcon("McGregor-Gorilla-Secondary"), LoadIcon("McGregor-Gorilla-Special") });
            Set(punches, "clawSlashSprite", LoadPixelSprite(McGregorArt + "Claw-Slash.png", 16f));
            root.AddComponent<McGregorStats>();

            return FinishCharacter(c, "mcgregor", pixel,
                new Behaviour[] { c.Move },
                new Behaviour[] { c.Move, c.Aim },
                new MonoBehaviour[] { punches, dolly, tattoos }, "McGregor");
        }

        private const string GolgeArt = "Assets/_Project/Art/Golge/";
        private const float GolgeHealth = 180f;
        private const float GolgeSpeed = 5.5f;

        private static GameObject BuildGolge(Sprite pixel, RuntimeAnimatorController controller, GameObject shadePrefab)
        {
            var idle = Frames(GolgeArt, "Idle", "Golge-Idle", 2);
            var orb = LoadPixelSprite(GolgeArt + "Orb.png", 16f);

            var c = BuildCharacterBase("Golge", idle[0], orb, controller, GolgeHealth, GolgeSpeed);
            var root = c.Root;
            var burn = root.AddComponent<GolgeBurn>();
            SetArray(burn, "flameFrames", LoadPixelSprite(GolgeArt + "Flame-1.png", 16f), LoadPixelSprite(GolgeArt + "Flame-2.png", 16f));
            var fireballs = root.AddComponent<Fireballs>();
            Set(fireballs, "fireballSprite", LoadPixelSprite(GolgeArt + "Fireball.png", 16f));
            var zone = root.AddComponent<FireZone>();
            Set(zone, "circle", LoadFx("Circle.png"));
            Set(zone, "ring", LoadFx("Ring.png"));
            Set(zone, "runeSprite", LoadPixelSprite(GolgeArt + "Zone-Rune.png", 16f));
            var split = root.AddComponent<Split>();
            Set(split, "shadePrefab", shadePrefab);
            Set(split, "smokeSprite", LoadPixelSprite(McGregorArt + "Smoke.png", 16f));
            Set(split, "switchIcon", LoadIcon("Golge-Switch"));
            root.AddComponent<GolgeStats>();

            return FinishCharacter(c, "golge", pixel,
                new Behaviour[] { c.Move },
                new Behaviour[] { c.Move, c.Aim },
                new MonoBehaviour[] { fireballs, zone, split }, "Golge");
        }

        // The half of Gölge the player is not playing: his look, standing still; hit like a player, moved by the server
        private static GameObject BuildGolgeShade(Sprite pixel, RuntimeAnimatorController controller)
        {
            var idle = Frames(GolgeArt, "Idle", "Golge-Idle", 2);

            var root = new GameObject("Golge Shade");
            var rb = root.AddComponent<Rigidbody2D>();
            rb.gravityScale = 0f;
            rb.freezeRotation = true;
            rb.linearDamping = 8f;
            var col = root.AddComponent<CircleCollider2D>();
            col.radius = 0.35f;

            var body = new GameObject("Body");
            body.transform.SetParent(root.transform, false);
            var sr = body.AddComponent<SpriteRenderer>();
            sr.sprite = idle[0];
            sr.sortingOrder = 10;
            body.AddComponent<Animator>().runtimeAnimatorController = controller;
            var weapon = new GameObject("Weapon");
            weapon.transform.SetParent(root.transform, false);
            var wr = weapon.AddComponent<SpriteRenderer>();
            wr.sprite = LoadPixelSprite(GolgeArt + "Orb.png", 16f);
            wr.sortingOrder = 11;

            var health = root.AddComponent<Health>();
            SetFloat(health, "maxHealth", GolgeHealth * 0.5f);
            var flash = root.AddComponent<HitFlash>();
            Set(flash, "target", sr);
            root.AddComponent<Knockback>();
            var stun = root.AddComponent<StunVisual>();
            Set(stun, "target", sr);
            root.AddComponent<ShakeOnHit>();
            root.AddComponent<Displacement>();
            var bar = root.AddComponent<HealthBar>();
            Set(bar, "pixel", pixel);
            var death = root.AddComponent<DeathEffect>();
            SetArray(death, "disableOnDeath", new Behaviour[0]);
            SetArray(death, "collidersToDisable", col);
            SetArray(death, "visuals", sr, wr);
            Set(death, "visualRoot", body.transform);
            var shade = root.AddComponent<GolgeShade>();
            Set(shade, "body", sr);
            Set(shade, "weapon", wr);

            // Server-owned, like a training dummy
            root.AddComponent<Unity.Netcode.NetworkObject>();
            var nt = root.AddComponent<Unity.Netcode.Components.NetworkTransform>();
            nt.SyncScaleX = nt.SyncScaleY = nt.SyncScaleZ = false;
            nt.SyncRotAngleX = nt.SyncRotAngleY = nt.SyncRotAngleZ = false;
            nt.SyncPositionZ = false;
            nt.Interpolate = true;

            var prefab = SavePrefab(root, Prefabs + "Golge Shade.prefab");
            Object.DestroyImmediate(root);
            return prefab;
        }

        private static void BuildTileWorld(TileWorld world)
        {
            Set(world, "fieldSprite", LoadPixelSprite(MarxArt + "Field.png", 16f));
            Set(world, "fieldBurning", LoadPixelSprite(MarxArt + "Field Burning.png", 16f));
            Set(world, "fieldBurnt", LoadPixelSprite(MarxArt + "Field Burnt.png", 16f));
            SetArray(world, "flames", LoadPixelSprite(MarxArt + "Flame-1.png", 16f), LoadPixelSprite(MarxArt + "Flame-2.png", 16f));
            var tracks = new Object[16];
            for (int i = 0; i < 16; i++) tracks[i] = LoadPixelSprite(MarxArt + $"Tracks/Track-{i}.png", 16f);
            SetArray(world, "trackSprites", tracks);
            Set(world, "circle", LoadFx("Circle.png"));
            Set(world, "ring", LoadFx("Ring.png"));
        }

        // Her animations reuse Mr. Monopoly's controller (idle and run on a speed parameter) with her frames swapped in
        private static RuntimeAnimatorController BuildMiyakoAnimator(RuntimeAnimatorController baseController, Sprite[] idle, Sprite[] run)
            => BuildAnimator(baseController, MiyakoArt, "Miyako", idle, run);

        private static RuntimeAnimatorController BuildAnimator(RuntimeAnimatorController baseController, string art, string name, Sprite[] idle, Sprite[] run)
        {
            var idleClip = MakeClip(art + $"Idle/{name} Idle Animation.anim", idle, 4f);
            var runClip = MakeClip(art + $"Running/{name} Running Animation.anim", run, 6f);
            var baseIdle = AssetDatabase.LoadAssetAtPath<AnimationClip>(Art + "Idle/Mr. Monopoly Idle Animation.anim");
            var baseRun = AssetDatabase.LoadAssetAtPath<AnimationClip>(Art + "Running/Mr. Monopoly Running Animation.anim");

            string path = art + name + ".overrideController";
            AssetDatabase.DeleteAsset(path);
            var ov = new AnimatorOverrideController(baseController);
            ov[baseIdle] = idleClip;
            ov[baseRun] = runClip;
            AssetDatabase.CreateAsset(ov, path);
            return ov;
        }

        private static AnimationClip MakeClip(string path, Sprite[] frames, float fps)
        {
            AssetDatabase.DeleteAsset(path);
            var clip = new AnimationClip { frameRate = fps };
            var keys = new ObjectReferenceKeyframe[frames.Length + 1];
            for (int i = 0; i < frames.Length; i++) keys[i] = new ObjectReferenceKeyframe { time = i / fps, value = frames[i] };
            keys[frames.Length] = new ObjectReferenceKeyframe { time = frames.Length / fps, value = frames[frames.Length - 1] };
            AnimationUtility.SetObjectReferenceCurve(clip, EditorCurveBinding.PPtrCurve("", typeof(SpriteRenderer), "m_Sprite"), keys);
            var settings = AnimationUtility.GetAnimationClipSettings(clip);
            settings.loopTime = true;
            AnimationUtility.SetAnimationClipSettings(clip, settings);
            AssetDatabase.CreateAsset(clip, path);
            return clip;
        }

        // The data the character select and the server read: prefabs, art, skill text, stats
        private static void BuildCatalog(GameObject monopoly, GameObject miyako, GameObject memo, GameObject arda, GameObject marx, GameObject mcgregor, GameObject golge, GameObject ada)
        {
            const string path = "Assets/_Project/Resources/Agents.asset";
            var catalog = AssetDatabase.LoadAssetAtPath<AgentCatalog>(path);
            if (catalog == null)
            {
                catalog = ScriptableObject.CreateInstance<AgentCatalog>();
                AssetDatabase.CreateAsset(catalog, path);
            }

            catalog.agents = new[]
            {
                new AgentCatalog.Agent
                {
                    id = "monopoly", displayName = "MR. MONOPOLY", tagline = "MONEY IS POWER. AND WEIGHT.",
                    prefab = monopoly,
                    idle = new[] { Load(Art + "Idle/Mr. Monopoly-Idle-1.png"), Load(Art + "Idle/Mr. Monopoly-Idle-2.png") },
                    run = new[] { Load(Art + "Running/Mr. Monopoly-Running-1.png"), Load(Art + "Running/Mr. Monopoly-Running-2.png"), Load(Art + "Running/Mr. Monopoly-Running-3.png") },
                    icons = new[] { LoadIcon("Skill-Primary"), LoadIcon("Skill-Secondary"), LoadIcon("Skill-Special") },
                    skillNames = new[] { "THROW CARDS", "RECALL", "MONEY BOMB" },
                    skillText = new[] { "THROW CARDS FROM\nYOUR BAG", "PULL YOUR CARDS\nBACK AND STUN", "THROW THE BAG.\nBIG BAG, BIG BOOM" },
                    health = PlayerMaxHealth, speed = 5.5f, accent = new Color(0.45f, 0.82f, 0.45f),
                },
                new AgentCatalog.Agent
                {
                    id = "miyako", displayName = "MIYAKO", tagline = "FAST, FRAGILE AND BUBBLY",
                    prefab = miyako,
                    idle = MiyakoFrames("Idle", "Miyako-Idle", 2),
                    run = MiyakoFrames("Running", "Miyako-Running", 3),
                    icons = new[] { LoadIcon("Miyako-Primary"), LoadIcon("Miyako-Secondary"), LoadIcon("Miyako-Special") },
                    skillNames = new[] { "BUBBLES", "BUBBLE DASH", "BUBBLE STORM" },
                    skillText = new[] { "BUBBLES SLOW DOWN\nAND LINGER", "FLY THROUGH YOUR\nBUBBLES. UNTOUCHABLE", "BUBBLES EVERYWHERE.\nTHEN DASH!" },
                    health = MiyakoHealth, speed = MiyakoSpeed, accent = new Color(0.29f, 0.63f, 0.94f),
                },
                new AgentCatalog.Agent
                {
                    id = "memo", displayName = "MEMO", tagline = "FAITH MOVES MOUNTAINS",
                    prefab = memo,
                    idle = Frames(MemoArt, "Idle", "Memo-Idle", 2),
                    run = Frames(MemoArt, "Running", "Memo-Running", 3),
                    icons = new[] { LoadIcon("Memo-Primary"), LoadIcon("Memo-Secondary"), LoadIcon("Memo-Special") },
                    skillNames = new[] { "VERSES", "FERVOR", "MOUNTAIN" },
                    skillText = new[] { "9 HITS AND THEY\nCANNOT HURT YOU", "FASTER, HARDER RED\nVERSES FOR 2 S", "AREA DAMAGE. YOUR\nVERSES GO THROUGH" },
                    health = MemoHealth, speed = MemoSpeed, accent = new Color(0.95f, 0.89f, 0.63f),
                },
                new AgentCatalog.Agent
                {
                    id = "arda", displayName = "ARDA", tagline = "FORE!",
                    prefab = arda,
                    idle = Frames(ArdaArt, "Idle", "Arda-Idle", 2),
                    run = Frames(ArdaArt, "Running", "Arda-Running", 3),
                    icons = new[] { LoadIcon("Arda-Primary"), LoadIcon("Arda-Secondary"), LoadIcon("Arda-Special") },
                    skillNames = new[] { "GOLF SWING", "SCUBA DIVE", "THE DRIVER" },
                    skillText = new[] { "FAST SWINGS\nUP CLOSE", "UNTOUCHABLE, THEN\nUP AS A SHARK", "A HUGE CLUB THAT\nKNOCKS SHOTS BACK" },
                    health = ArdaHealth, speed = ArdaSpeed, accent = new Color(0.56f, 0.82f, 0.96f),
                },
                new AgentCatalog.Agent
                {
                    id = "marx", displayName = "MARX", tagline = "WHAT'S YOURS IS EVERYONE'S",
                    prefab = marx,
                    idle = Frames(MarxArt, "Idle", "Marx-Idle", 2),
                    run = Frames(MarxArt, "Running", "Marx-Running", 3),
                    icons = new[] { LoadIcon("Marx-Primary"), LoadIcon("Marx-Secondary"), LoadIcon("Marx-Special") },
                    skillNames = new[] { "SICKLE AND HAMMER", "FIELDS AND TRACKS", "THE REVOLUTION" },
                    skillText = new[] { "PULL, THEN PUSH.\nHITS SPEED YOU UP", "HIDE IN FIELDS.\nRIDE THE TRACKS", "TRACKS EXPLODE.\nFIELDS BURN" },
                    health = MarxHealth, speed = MarxSpeed, accent = new Color(0.88f, 0.35f, 0.29f),
                },
                new AgentCatalog.Agent
                {
                    id = "mcgregor", displayName = "MCGREGOR", tagline = "THE NOTORIOUS",
                    prefab = mcgregor,
                    idle = Frames(McGregorArt, "Idle", "McGregor-Idle", 2),
                    run = Frames(McGregorArt, "Running", "McGregor-Running", 3),
                    icons = new[] { LoadIcon("McGregor-Primary"), LoadIcon("McGregor-Secondary"), LoadIcon("McGregor-Special") },
                    skillNames = new[] { "PUNCHES", "THE DOLLY", "THE TATTOOS" },
                    skillText = new[] { "JAB, JAB, CROSS. 5 HITS\nAND THE GLOVES GO ON", "THROW IT, THEN SWAP\nPLACES WITH THE WRECK", "BECOME THE TIGER. A KILL\nUNLOCKS THE GORILLA" },
                    health = McGregorHealth, speed = McGregorSpeed, accent = new Color(0.37f, 0.7f, 0.49f),
                },
                new AgentCatalog.Agent
                {
                    id = "golge", displayName = "GOLGE", tagline = "TWO SHADOWS, ONE FIRE",
                    prefab = golge,
                    idle = Frames(GolgeArt, "Idle", "Golge-Idle", 2),
                    run = Frames(GolgeArt, "Running", "Golge-Running", 3),
                    icons = new[] { LoadIcon("Golge-Primary"), LoadIcon("Golge-Secondary"), LoadIcon("Golge-Special") },
                    skillNames = new[] { "FIREBALL", "FIRE ZONE", "SPLIT" },
                    skillText = new[] { "SETS THEM ON FIRE.\nBURNING? HITS HARDER", "A BLAST AFTER A MOMENT.\nBURNING? STUNNED", "TWO OF YOU. PRESS\nAGAIN TO SWITCH" },
                    health = GolgeHealth, speed = GolgeSpeed, accent = new Color(0.72f, 0.55f, 1f),
                },
                AdaEntry(ada),
            };
            // The select screen shows what the prefabs really have (numbers tuned by hand included)
            foreach (var entry in catalog.agents)
            {
                if (entry.prefab == null) continue;
                var h = entry.prefab.GetComponent<Health>();
                var m = entry.prefab.GetComponent<PlayerController>();
                if (h != null) entry.health = h.Max;
                if (m != null) entry.speed = m.BaseSpeed;
            }
            EditorUtility.SetDirty(catalog);
        }

        // Netcode only spawns prefabs it knows about
        private static Unity.Netcode.NetworkPrefabsList BuildAgentPrefabList(GameObject miyako, GameObject memo, GameObject arda, GameObject marx, GameObject mcgregor, GameObject golge, GameObject golgeShade, GameObject ada, GameObject poodle, GameObject bigLab)
        {
            const string path = Prefabs + "Agent Prefabs.asset";
            AssetDatabase.DeleteAsset(path);
            var list = ScriptableObject.CreateInstance<Unity.Netcode.NetworkPrefabsList>();
            list.Add(new Unity.Netcode.NetworkPrefab { Prefab = miyako });
            list.Add(new Unity.Netcode.NetworkPrefab { Prefab = memo });
            list.Add(new Unity.Netcode.NetworkPrefab { Prefab = arda });
            list.Add(new Unity.Netcode.NetworkPrefab { Prefab = marx });
            list.Add(new Unity.Netcode.NetworkPrefab { Prefab = mcgregor });
            list.Add(new Unity.Netcode.NetworkPrefab { Prefab = golge });
            list.Add(new Unity.Netcode.NetworkPrefab { Prefab = golgeShade }); // his other half, spawned by the server
            list.Add(new Unity.Netcode.NetworkPrefab { Prefab = ada });
            list.Add(new Unity.Netcode.NetworkPrefab { Prefab = poodle }); // her dogs, spawned by the server
            list.Add(new Unity.Netcode.NetworkPrefab { Prefab = bigLab });
            AssetDatabase.CreateAsset(list, path);
            return list;
        }

        // ---------- Ada (M15): tennis balls, poodles and a big labrador ----------

        private const string AdaArt = "Assets/_Project/Art/Ada/";
        private const float AdaHealth = 165f;
        private const float AdaSpeed = 5.5f;

        private static GameObject BuildAdaAll(Sprite pixel, RuntimeAnimatorController baseController, out GameObject poodle, out GameObject bigLab)
        {
            // the poodles' frames hold all four looks one after another: M, A, R and S on their collars
            var looks = new[] { DogFrames("Poodle-M"), DogFrames("Poodle-A"), DogFrames("Poodle-R"), DogFrames("Poodle-S") };
            var poodleAnims = new Sprite[3][];
            for (int k = 0; k < 3; k++)
            {
                var all = new System.Collections.Generic.List<Sprite>();
                foreach (var look in looks) all.AddRange(look[k]);
                poodleAnims[k] = all.ToArray();
            }
            var labAnims = DogFrames("Lab");        // the mount
            var bigAnims = DogFrames("BigLab");     // the Special: drawn with more pixels, shown at full size
            poodle = BuildAdaDog("Ada Poodle", poodleAnims, pixel, false);
            bigLab = BuildAdaDog("Ada Big Lab", bigAnims, pixel, true);
            return BuildAda(pixel, baseController, poodle, bigLab, labAnims, bigAnims);
        }

        // A dog's idle, walk and bite frames (Art/Ada/Dogs/<dog>-<kind>-<n>.png)
        private static Sprite[][] DogFrames(string dog) => new[]
        {
            Frames(AdaArt, "Dogs", dog + "-Idle", 4),
            Frames(AdaArt, "Dogs", dog + "-Walk", 4),
            Frames(AdaArt, "Dogs", dog + "-Bite", 3),
        };

        private static GameObject BuildAda(Sprite pixel, RuntimeAnimatorController baseController, GameObject poodle, GameObject bigLab, Sprite[][] labAnims, Sprite[][] bigAnims)
        {
            var idle = Frames(AdaArt, "Idle", "Ada-Idle", 2);
            var run = Frames(AdaArt, "Running", "Ada-Running", 3);
            var ball = LoadPixelSprite(AdaArt + "Ball.png", 16f);
            var controller = BuildAnimator(baseController, AdaArt, "Ada", idle, run);

            var c = BuildCharacterBase("Ada", idle[0], ball, controller, AdaHealth, AdaSpeed);
            var root = c.Root;

            // Her labrador mount, drawn under her while she rides it (AdaLab shows and hides it)
            var mountGo = new GameObject("Mount");
            mountGo.transform.SetParent(root.transform, false);
            mountGo.transform.localPosition = new Vector3(0f, -0.2f, 0f);
            var mountSr = mountGo.AddComponent<SpriteRenderer>();
            mountSr.sprite = labAnims[0][0];
            mountSr.sortingOrder = 9;
            mountSr.enabled = false;

            var balls = root.AddComponent<AdaBalls>();
            Set(balls, "ballSprite", ball);
            Set(balls, "redSprite", LoadPixelSprite(AdaArt + "Ball-Red.png", 16f));
            Set(balls, "circle", LoadFx("Circle.png"));
            Set(balls, "ring", LoadFx("Ring.png"));
            root.AddComponent<AdaMount>();
            var poodles = root.AddComponent<AdaPoodles>();
            Set(poodles, "poodlePrefab", poodle);
            Set(poodles, "ring", LoadFx("Ring.png"));
            SetArray(poodles, "callFrames", Frames(AdaArt, "Call", "Ada-Call", 4));
            Set(poodles, "note", LoadPixelSprite(AdaArt + "Note.png", 16f));
            var lab = root.AddComponent<AdaLab>();
            Set(lab, "labPrefab", bigLab);
            SetArray(lab, "labIdle", labAnims[0]);
            SetArray(lab, "labWalk", labAnims[1]);
            SetArray(lab, "labBite", labAnims[2]);
            SetArray(lab, "bigIdle", bigAnims[0]);
            SetArray(lab, "bigWalk", bigAnims[1]);
            SetArray(lab, "bigBite", bigAnims[2]);
            Set(lab, "mountRenderer", mountSr);
            Set(lab, "riderFrame", idle[1]); // her lower idle frame: the dress covers her shoes, as if sitting
            Set(lab, "circle", LoadFx("Circle.png"));
            Set(lab, "ring", LoadFx("Ring.png"));
            Set(lab, "lickIcon", LoadIcon("Ada-Lick"));
            Set(lab, "leapIcon", LoadIcon("Ada-Leap"));
            root.AddComponent<AdaStats>();

            return FinishCharacter(c, "ada", pixel,
                new Behaviour[] { c.Move },
                new Behaviour[] { c.Move, c.Aim },
                new MonoBehaviour[] { balls, poodles, lab }, "Ada");
        }

        // One of her dogs: a poodle, or the big labrador (bigger, tougher, bites harder); both chase her balls
        private static GameObject BuildAdaDog(string name, Sprite[][] anims, Sprite pixel, bool big)
        {
            var root = new GameObject(name);
            var rb = root.AddComponent<Rigidbody2D>();
            rb.gravityScale = 0f;
            rb.freezeRotation = true;
            rb.linearDamping = 8f;
            rb.mass = big ? 4f : 0.6f;
            var col = root.AddComponent<CircleCollider2D>();
            col.radius = big ? 0.5f : 0.26f;

            var body = new GameObject("Body");
            body.transform.SetParent(root.transform, false);
            var sr = body.AddComponent<SpriteRenderer>();
            sr.sprite = anims[0][0];
            sr.sortingOrder = 9;

            var health = root.AddComponent<Health>();
            SetFloat(health, "maxHealth", big ? 250f : 25f);
            var flash = root.AddComponent<HitFlash>();
            Set(flash, "target", sr);
            root.AddComponent<Knockback>();
            var stun = root.AddComponent<StunVisual>();
            Set(stun, "target", sr);
            root.AddComponent<ShakeOnHit>();
            root.AddComponent<Displacement>();
            var bar = root.AddComponent<HealthBar>();
            Set(bar, "pixel", pixel);
            var barSo = new SerializedObject(bar); // a small bar: a pack of poodles should not be a wall of bars
            barSo.FindProperty("size").vector2Value = big ? new Vector2(1.2f, 0.14f) : new Vector2(0.6f, 0.08f);
            barSo.FindProperty("height").floatValue = big ? 1f : 0.6f;
            barSo.ApplyModifiedPropertiesWithoutUndo();
            var death = root.AddComponent<DeathEffect>();
            SetArray(death, "disableOnDeath", new Behaviour[0]);
            SetArray(death, "collidersToDisable", col);
            SetArray(death, "visuals", sr);
            Set(death, "visualRoot", body.transform);

            var dog = root.AddComponent<AdaDog>();
            Set(dog, "body", sr);
            if (!big)
            {
                // the name tag: its own tiny sprite (48 pixels per unit) sitting on the collar, so the letter is small but detailed
                var tagGo = new GameObject("Name Tag");
                tagGo.transform.SetParent(root.transform, false);
                var tagSr = tagGo.AddComponent<SpriteRenderer>();
                tagSr.sortingOrder = 10;
                Set(dog, "tag", tagSr);
                var tags = new Sprite[4];
                for (int i = 0; i < 4; i++) tags[i] = LoadPixelSprite($"{AdaArt}Tags/Tag-{"MARS"[i]}.png", 48f);
                SetArray(dog, "tagSprites", tags);
                tagSr.sprite = tags[0];
            }
            SetArray(dog, "idleFrames", anims[0]);
            SetArray(dog, "walkFrames", anims[1]);
            SetArray(dog, "biteFrames", anims[2]);
            if (big)
            {
                var bigSo = new SerializedObject(dog);
                bigSo.FindProperty("big").boolValue = true;
                bigSo.ApplyModifiedPropertiesWithoutUndo();
            }
            if (!big)
            {
                var looksSo = new SerializedObject(dog);
                looksSo.FindProperty("variants").intValue = 4;
                looksSo.ApplyModifiedPropertiesWithoutUndo();
            }
            if (big)
            {
                SetFloat(dog, "speed", 4f);
                SetFloat(dog, "sightRange", 6f);
                SetFloat(dog, "loseRange", 8f);
                SetFloat(dog, "biteRange", 1.3f);
                SetFloat(dog, "biteDamage", 14f);
                SetFloat(dog, "biteCooldown", 0.8f);
            }

            // Server-owned, like a training dummy
            root.AddComponent<Unity.Netcode.NetworkObject>();
            var nt = root.AddComponent<Unity.Netcode.Components.NetworkTransform>();
            nt.SyncScaleX = nt.SyncScaleY = nt.SyncScaleZ = false;
            nt.SyncRotAngleX = nt.SyncRotAngleY = nt.SyncRotAngleZ = false;
            nt.SyncPositionZ = false;
            nt.Interpolate = true;

            var prefab = SavePrefab(root, Prefabs + name + ".prefab");
            Object.DestroyImmediate(root);
            return prefab;
        }

        private static AgentCatalog.Agent AdaEntry(GameObject ada) => new AgentCatalog.Agent
        {
            id = "ada", displayName = "ADA", tagline = "FETCH!",
            prefab = ada,
            idle = Frames(AdaArt, "Idle", "Ada-Idle", 2),
            run = Frames(AdaArt, "Running", "Ada-Running", 3),
            icons = new[] { LoadIcon("Ada-Primary"), LoadIcon("Ada-Secondary"), LoadIcon("Ada-Special") },
            skillNames = new[] { "TENNIS BALL", "POODLES", "BIG LAB" },
            skillText = new[] { "ROLLS AND BOUNCES OFF\nWALLS, THEN BOOM", "HOLD: CALL POODLES.\nTHEY CHASE YOUR BALLS", "A LAB FROM THE SKY.\nSPACE AGAIN: GO INSIDE" },
            health = AdaHealth, speed = AdaSpeed, accent = new Color(0.91f, 0.28f, 0.29f),
        };

        /// <summary>
        /// Builds Ada and her dogs and adds them to the agent list and the picker, without rebuilding the scene or the
        /// other agents (so scene tuning survives). Hand-tuned prefab numbers are kept, as in the full build.
        /// </summary>
        [MenuItem("Overpowered/Build Ada Only")]
        public static void BuildAdaOnly()
        {
            if (EditorApplication.isPlaying) { Debug.LogError("Leave Play mode first."); return; }
            AssetDatabase.Refresh();
            EnsurePixel();
            var controller = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(Art + "Mr_ Monopoly.controller");
            var ada = BuildAdaAll(Load(PixelPath), controller, out var poodle, out var bigLab);

            var catalog = AssetDatabase.LoadAssetAtPath<AgentCatalog>("Assets/_Project/Resources/Agents.asset");
            var entries = new System.Collections.Generic.List<AgentCatalog.Agent>(catalog.agents);
            entries.RemoveAll(e => e.id == "ada");
            var entry = AdaEntry(ada);
            entry.health = ada.GetComponent<Health>().Max;
            entry.speed = ada.GetComponent<PlayerController>().BaseSpeed;
            entries.Add(entry);
            catalog.agents = entries.ToArray();
            EditorUtility.SetDirty(catalog);

            // the same list asset the scene's NetworkManager points at, changed in place
            var list = AssetDatabase.LoadAssetAtPath<Unity.Netcode.NetworkPrefabsList>(Prefabs + "Agent Prefabs.asset");
            foreach (var p in new[] { ada, poodle, bigLab })
            {
                bool has = false;
                foreach (var np in list.PrefabList) if (np.Prefab == p) has = true;
                if (!has) list.Add(new Unity.Netcode.NetworkPrefab { Prefab = p });
            }
            EditorUtility.SetDirty(list);
            AssetDatabase.SaveAssets();
            Debug.Log("Built Ada.");
        }

        // ---------- the training dummies (M14: some walk, shoot or charge) ----------

        private enum DummyKind { Still, Strafer, Shooter, Turret, Charger, Brawler }

        private static System.Collections.Generic.Dictionary<DummyKind, GameObject> BuildDummies(Sprite idle, Sprite pixel)
        {
            return new System.Collections.Generic.Dictionary<DummyKind, GameObject>
            {
                { DummyKind.Still, BuildDummy(DummyKind.Still, "Training Dummy", idle, pixel) },
                { DummyKind.Strafer, BuildDummy(DummyKind.Strafer, "Strafer Dummy", idle, pixel) },
                { DummyKind.Shooter, BuildDummy(DummyKind.Shooter, "Shooter Dummy", idle, pixel) },
                { DummyKind.Turret, BuildDummy(DummyKind.Turret, "Turret Dummy", idle, pixel) },
                { DummyKind.Charger, BuildDummy(DummyKind.Charger, "Charger Dummy", idle, pixel) },
                { DummyKind.Brawler, BuildDummy(DummyKind.Brawler, "Brawler Dummy", idle, pixel) },
            };
        }

        // Where the dummies stand on the Kaaba map: one of each, spread out. Players spawn 14 from the middle on the four
        // axes, so the ones that attack stand on the diagonals (about 10 from every spawn, out of their reach); the two
        // harmless ones stand on the axes near a spawn.
        private static readonly (DummyKind kind, Vector2 at)[] DummySpots =
        {
            (DummyKind.Still, new Vector2(-10.5f, 0f)),   // west, by the first spawn: try combos on something that holds still
            (DummyKind.Strafer, new Vector2(10.5f, 0f)),  // east
            (DummyKind.Brawler, new Vector2(6.7f, 6.7f)), // northeast
            (DummyKind.Charger, new Vector2(-6.7f, 6.7f)), // northwest
            (DummyKind.Shooter, new Vector2(-6.7f, -6.7f)), // southwest, walking
            (DummyKind.Turret, new Vector2(6.7f, -6.7f)), // southeast, by the well's crescent wall
        };

        private static void PlaceDummies(Transform parent, System.Collections.Generic.Dictionary<DummyKind, GameObject> kinds)
        {
            for (int i = parent.childCount - 1; i >= 0; i--) Object.DestroyImmediate(parent.GetChild(i).gameObject);
            foreach (var (kind, at) in DummySpots)
            {
                var d = (GameObject)PrefabUtility.InstantiatePrefab(kinds[kind]);
                d.transform.SetParent(parent);
                d.transform.position = at;
            }
        }

        /// <summary>
        /// Rebuilds only the dummy prefabs and puts them in the open Playground scene, leaving the rest of the scene as
        /// it is (so scene tuning survives). Hand-tuned prefab numbers are kept, as in the full build.
        /// </summary>
        [MenuItem("Overpowered/Rebuild Dummies Only")]
        public static void RebuildDummiesOnly()
        {
            if (EditorApplication.isPlaying) { Debug.LogError("Leave Play mode first."); return; }
            AssetDatabase.Refresh();
            EnsurePixel();
            var kinds = BuildDummies(LoadPixelSprite("Assets/_Project/Art/Dummy/Training Dummy.png", 16f), Load(PixelPath));
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            Transform parent = null;
            foreach (var go in scene.GetRootGameObjects())
                if (go.name == "Characters") parent = go.transform.Find("Dummies");
            if (parent == null) { Debug.LogError("No Characters/Dummies in the scene: run the full build."); return; }
            PlaceDummies(parent, kinds);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single); // reopen so Netcode registers the new scene objects cleanly
            Debug.Log($"Placed {DummySpots.Length} dummies.");
        }

        private static GameObject BuildDummy(DummyKind kind, string name, Sprite idle, Sprite pixel)
        {
            var root = new GameObject(name);
            var rb = root.AddComponent<Rigidbody2D>();
            rb.gravityScale = 0f;
            rb.freezeRotation = true;
            rb.linearDamping = 8f;
            var col = root.AddComponent<CircleCollider2D>();
            col.radius = 0.35f;

            var body = new GameObject("Body");
            body.transform.SetParent(root.transform, false);
            var sr = body.AddComponent<SpriteRenderer>();
            sr.sprite = idle;
            sr.sortingOrder = 9;

            // Each kind wears its own hat (the still one wears none). The hat art sits half a unit above the body's,
            // on the Body, so it hops and shakes with it
            var visuals = new System.Collections.Generic.List<Object> { sr };
            if (kind != DummyKind.Still)
            {
                var hat = new GameObject("Hat");
                hat.transform.SetParent(body.transform, false);
                hat.transform.localPosition = new Vector3(0f, 0.5f, 0f);
                var hr = hat.AddComponent<SpriteRenderer>();
                hr.sprite = LoadPixelSprite($"Assets/_Project/Art/Dummy/Hats/Hat-{kind}.png", 16f);
                hr.sortingOrder = 10;
                visuals.Add(hr);
            }

            var dummyHealth = root.AddComponent<Health>();
            SetFloat(dummyHealth, "maxHealth", DummyHealth);
            var flash = root.AddComponent<HitFlash>();
            root.AddComponent<Knockback>();
            var dummyStun = root.AddComponent<StunVisual>();
            Set(dummyStun, "target", sr);
            root.AddComponent<ShakeOnHit>();
            Set(flash, "target", sr);
            var bar = root.AddComponent<HealthBar>();
            Set(bar, "pixel", pixel);
            var death = root.AddComponent<DeathEffect>();
            SetArray(death, "disableOnDeath", new Behaviour[0]);
            SetArray(death, "collidersToDisable", col);
            SetArray(death, "visuals", visuals.ToArray());
            Set(death, "visualRoot", body.transform);
            root.AddComponent<Respawner>();
            root.AddComponent<Displacement>(); // Marx can pull and push dummies too

            // Server-owned: the host simulates it and everyone else sees it move
            root.AddComponent<Unity.Netcode.NetworkObject>();
            var dnt = root.AddComponent<Unity.Netcode.Components.NetworkTransform>();
            dnt.SyncScaleX = dnt.SyncScaleY = dnt.SyncScaleZ = false;
            dnt.SyncRotAngleX = dnt.SyncRotAngleY = dnt.SyncRotAngleZ = false;
            dnt.SyncPositionZ = false;

            // What it does (the numbers are code defaults: tune them on the prefab)
            switch (kind)
            {
                case DummyKind.Strafer:
                    root.AddComponent<DummyMover>();
                    break;
                case DummyKind.Shooter:
                    var walker = root.AddComponent<DummyMover>();
                    SetFloat(walker, "speed", 1.8f);
                    SetFloat(walker, "patchRadius", 2f);
                    root.AddComponent<DummyShooter>();
                    break;
                case DummyKind.Turret: // a shooter that does not walk and shoots more often
                    var turret = root.AddComponent<DummyShooter>();
                    SetFloat(turret, "interval", 1.1f);
                    SetFloat(turret, "range", 7f);
                    break;
                case DummyKind.Brawler:
                    root.AddComponent<DummyBrawler>();
                    break;
                case DummyKind.Charger:
                    root.AddComponent<DummyCharger>();
                    rb.mass = 3f; // hard to shove aside mid-charge
                    break;
            }

            var prefab = SavePrefab(root, Prefabs + name + ".prefab");
            Object.DestroyImmediate(root);
            return prefab;
        }

        private static void SetArray(Object target, string field, params Object[] values)
        {
            var so = new SerializedObject(target);
            var prop = so.FindProperty(field);
            prop.arraySize = values.Length;
            for (int i = 0; i < values.Length; i++) prop.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetFloat(Object target, string field, float value)
        {
            var so = new SerializedObject(target);
            so.FindProperty(field).floatValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void Set(Object target, string field, Object[] values)
        {
            var so = new SerializedObject(target);
            var prop = so.FindProperty(field);
            if (prop == null || !prop.isArray) { Debug.LogError($"No array {field} on {target.GetType().Name}"); return; }
            prop.arraySize = values.Length;
            for (int i = 0; i < values.Length; i++) prop.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void Set(Object target, string field, Object value)
        {
            var so = new SerializedObject(target);
            var prop = so.FindProperty(field);
            if (prop == null) { Debug.LogError($"No field {field} on {target.GetType().Name}"); return; }
            prop.objectReferenceValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
