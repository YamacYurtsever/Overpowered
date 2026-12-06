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
        private const float PlayerMaxHealth = 150f; // dummies keep the default 100
        private static Texture2D pixelFont;
        private const string PixelPath = "Assets/_Project/Art/Pixel.png";

        [MenuItem("Overpowered/Build M1 Playground")]
        public static void Build()
        {
            AssetDatabase.Refresh();
            EnsurePixel();
            pixelFont = LoadPixelFont();
            var floorTile = LoadTile("Floor.png", 16f);
            var wallTile = LoadTile("Wall.png", 16f);

            EnsureSilhouetteMaterial();
            var idle1 = Load(Art + "Idle/Mr. Monopoly-Idle-1.png");
            var weaponSprite = Load(Art + "Mr. Monopoly Weapon.png");
            var pixel = Load(PixelPath);
            var controller = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(Art + "Mr_ Monopoly.controller");

            var cardSet = BuildCardSet();
            var thrown = BuildCards(cardSet.Get(5), out var ground);
            var special = BuildSpecialAssets(weaponSprite);
            var player = BuildPlayer(idle1, weaponSprite, controller, thrown, ground, cardSet, special, pixel);
            var dummy = BuildDummy(LoadPixelSprite("Assets/_Project/Art/Dummy/Training Dummy.png", 16f), pixel);

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // Camera
            var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
            var cam = camGo.AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = 6f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.08f, 0.09f, 0.12f);
            camGo.transform.position = new Vector3(0, 0, -10f);
            camGo.AddComponent<AudioListener>();
            camGo.AddComponent<CameraRig>();

            var environment = new GameObject("Environment").transform;
            environment.gameObject.AddComponent<Arena>(); // walkable area (default matches the border walls)
            var characters = new GameObject("Characters").transform;
            var dummies = new GameObject("Dummies").transform;
            dummies.SetParent(characters);

            // Floor: tiled slate flagstones
            var floor = new GameObject("Floor");
            floor.transform.SetParent(environment);
            var fr = floor.AddComponent<SpriteRenderer>();
            fr.sprite = floorTile;
            fr.drawMode = SpriteDrawMode.Tiled;
            fr.size = new Vector2(32f, 22f);
            fr.sortingOrder = -10;

            // Walls
            var walls = new GameObject("Walls");
            walls.transform.SetParent(environment);
            MakeWall(walls.transform, pixel, wallTile, new Vector2(0, 10.5f), new Vector2(32f, 1f));
            MakeWall(walls.transform, pixel, wallTile, new Vector2(0, -10.5f), new Vector2(32f, 1f));
            MakeWall(walls.transform, pixel, wallTile, new Vector2(-15.5f, 0), new Vector2(1f, 22f));
            MakeWall(walls.transform, pixel, wallTile, new Vector2(15.5f, 0), new Vector2(1f, 22f));
            MakeWall(walls.transform, pixel, wallTile, new Vector2(4f, 2f), new Vector2(1.5f, 4f));
            MakeWall(walls.transform, pixel, wallTile, new Vector2(-6f, -3f), new Vector2(4f, 1.5f));

            // Networking: the player is spawned by the NetworkManager when someone hosts or joins
            var nmGo = new GameObject("Network Manager");
            var nm = nmGo.AddComponent<Unity.Netcode.NetworkManager>();
            var utp = nmGo.AddComponent<Unity.Netcode.Transports.UTP.UnityTransport>();
            nm.NetworkConfig = new Unity.Netcode.NetworkConfig { NetworkTransport = utp, PlayerPrefab = player };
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
            var bar = hud.AddComponent<SkillBar>();
            var barSo = new SerializedObject(bar);
            barSo.FindProperty("whitePixel").objectReferenceValue = pixel;
            barSo.FindProperty("pixelFont").objectReferenceValue = pixelFont;
            var slotsProp = barSo.FindProperty("slots");
            slotsProp.arraySize = 3;
            string[] keys = { "LMB", "RMB", "SPACE" };
            Sprite[] icons = { LoadIcon("Primary"), LoadIcon("Secondary"), LoadIcon("Special") };
            for (int i = 0; i < 3; i++)
            {
                var slot = slotsProp.GetArrayElementAtIndex(i);
                slot.FindPropertyRelative("key").stringValue = keys[i];
                slot.FindPropertyRelative("icon").objectReferenceValue = icons[i];
            }
            barSo.ApplyModifiedPropertiesWithoutUndo();

            Vector2[] dummyPos = { new Vector2(6, 3), new Vector2(-4, 5), new Vector2(8, -4), new Vector2(-8, -1) };
            foreach (var pos in dummyPos)
            {
                var d = (GameObject)PrefabUtility.InstantiatePrefab(dummy);
                d.transform.SetParent(dummies);
                d.transform.position = pos;
            }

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

        private static void MakeWall(Transform parent, Sprite pixel, Sprite brick, Vector2 pos, Vector2 size)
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
            er.sprite = pixel; er.color = new Color(0.07f, 0.08f, 0.11f); er.sortingOrder = -6;

            var shadow = new GameObject("Shadow", typeof(SpriteRenderer));
            shadow.transform.SetParent(w.transform, false);
            shadow.transform.localPosition = new Vector3(0.14f, -0.16f, 0f);
            shadow.transform.localScale = new Vector3(size.x + 0.125f, size.y + 0.125f, 1f);
            var shr = shadow.GetComponent<SpriteRenderer>();
            shr.sprite = pixel; shr.color = new Color(0f, 0f, 0f, 0.35f); shr.sortingOrder = -7;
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
            a.Thrown = PrefabUtility.SaveAsPrefabAsset(tb, Prefabs + "Thrown Bag.prefab").GetComponent<ThrownBag>();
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
            a.Dropped = PrefabUtility.SaveAsPrefabAsset(db, Prefabs + "Dropped Bag.prefab").GetComponent<DroppedBag>();
            Object.DestroyImmediate(db);
            return a;
        }

        private static Sprite LoadIcon(string skill)
        {
            string path = $"Assets/_Project/Art/Icons/Skill-{skill}.png";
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
            ground = PrefabUtility.SaveAsPrefabAsset(g, Prefabs + "Ground Card.prefab").GetComponent<GroundCard>();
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
            var thrown = PrefabUtility.SaveAsPrefabAsset(go, Prefabs + "Thrown Card.prefab").GetComponent<ThrownCard>();
            Object.DestroyImmediate(go);
            return thrown;
        }

        private static GameObject BuildPlayer(Sprite idle, Sprite weaponSprite, RuntimeAnimatorController controller, ThrownCard thrown, GroundCard ground, CardSet cardSet, SpecialAssets special, Sprite pixel)
        {
            var root = new GameObject("Player");
            var rb = root.AddComponent<Rigidbody2D>();
            rb.gravityScale = 0f;
            rb.freezeRotation = true;
            rb.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
            rb.interpolation = RigidbodyInterpolation2D.Interpolate;
            var col = root.AddComponent<CircleCollider2D>();
            col.radius = 0.35f;

            var body = new GameObject("Body");
            body.transform.SetParent(root.transform, false);
            var bodySr = body.AddComponent<SpriteRenderer>();
            bodySr.sprite = idle;
            bodySr.sortingOrder = 10;
            var anim = body.AddComponent<Animator>();
            anim.runtimeAnimatorController = controller;

            var weapon = new GameObject("Weapon");
            weapon.transform.SetParent(root.transform, false);
            var weaponSr = weapon.AddComponent<SpriteRenderer>();
            weaponSr.sprite = weaponSprite;
            weaponSr.sortingOrder = 11;

            var health = root.AddComponent<Health>();
            SetFloat(health, "maxHealth", PlayerMaxHealth);
            var pc = root.AddComponent<PlayerController>();
            var aim = root.AddComponent<PlayerAim>();
            root.AddComponent<Bag>();
            var thrower = root.AddComponent<BagThrower>();
            root.AddComponent<BagScaling>();
            var recall = root.AddComponent<BagRecall>();
            var bagSpecial = root.AddComponent<BagSpecial>();
            root.AddComponent<BagThreshold>();
            var stun = root.AddComponent<StunVisual>();
            Set(stun, "target", bodySr);
            var flash = root.AddComponent<HitFlash>();
            root.AddComponent<ShakeOnHit>();

            Set(pc, "animator", anim);
            Set(aim, "body", bodySr);
            Set(aim, "weapon", weapon.transform);
            Set(aim, "weaponRenderer", weaponSr);
            Set(bagSpecial, "thrownBagPrefab", special.Thrown);
            Set(bagSpecial, "droppedBagPrefab", special.Dropped);
            Set(bagSpecial, "cardSet", cardSet);
            Set(bagSpecial, "circle", special.Circle);
            Set(bagSpecial, "ring", special.Ring);
            Set(thrower, "thrownPrefab", thrown);
            Set(thrower, "cardSet", cardSet);
            Set(flash, "target", bodySr);

            var bar = root.AddComponent<HealthBar>();
            Set(bar, "pixel", pixel);
            var death = root.AddComponent<DeathEffect>();
            SetArray(death, "disableOnDeath", pc, aim, thrower, recall, bagSpecial);
            SetArray(death, "collidersToDisable", col);
            SetArray(death, "visuals", bodySr, weaponSr);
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
            SetArray(net, "ownerOnly", pc, thrower, recall, bagSpecial);
            Set(net, "animator", anim);

            var prefab = PrefabUtility.SaveAsPrefabAsset(root, Prefabs + "Player.prefab");
            Object.DestroyImmediate(root);
            return prefab;
        }

        private static GameObject BuildDummy(Sprite idle, Sprite pixel)
        {
            var root = new GameObject("Training Dummy");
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

            root.AddComponent<Health>();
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
            SetArray(death, "visuals", sr);
            Set(death, "visualRoot", body.transform);
            root.AddComponent<Respawner>();

            // Server-owned: the host simulates it and everyone else sees it move
            root.AddComponent<Unity.Netcode.NetworkObject>();
            var dnt = root.AddComponent<Unity.Netcode.Components.NetworkTransform>();
            dnt.SyncScaleX = dnt.SyncScaleY = dnt.SyncScaleZ = false;
            dnt.SyncRotAngleX = dnt.SyncRotAngleY = dnt.SyncRotAngleZ = false;
            dnt.SyncPositionZ = false;

            var prefab = PrefabUtility.SaveAsPrefabAsset(root, Prefabs + "Training Dummy.prefab");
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
