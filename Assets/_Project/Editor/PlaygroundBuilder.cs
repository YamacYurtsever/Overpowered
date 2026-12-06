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
        private const string PixelPath = "Assets/_Project/Art/Pixel.png";

        [MenuItem("Overpowered/Build M1 Playground")]
        public static void Build()
        {
            AssetDatabase.Refresh();
            EnsurePixel();

            var idle1 = Load(Art + "Idle/Mr. Monopoly-Idle-1.png");
            var weaponSprite = Load(Art + "Mr. Monopoly Weapon.png");
            var projSprite = Load(Art + "Mr. Monopoly Projectile.png");
            var pixel = Load(PixelPath);
            var controller = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(Art + "Mr_ Monopoly.controller");

            var projectile = BuildProjectile(projSprite);
            var player = BuildPlayer(idle1, weaponSprite, controller, projectile, pixel);
            var dummy = BuildDummy(idle1, pixel);

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // Camera
            var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
            var cam = camGo.AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = 6f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.12f, 0.14f, 0.18f);
            camGo.transform.position = new Vector3(0, 0, -10f);
            camGo.AddComponent<AudioListener>();
            var rig = camGo.AddComponent<CameraRig>();

            // Floor
            var floor = new GameObject("Floor");
            var fr = floor.AddComponent<SpriteRenderer>();
            fr.sprite = pixel;
            fr.color = new Color(0.2f, 0.24f, 0.2f);
            fr.sortingOrder = -10;
            floor.transform.localScale = new Vector3(30f, 20f, 1f);

            // Walls
            var walls = new GameObject("Walls");
            MakeWall(walls.transform, pixel, new Vector2(0, 10.5f), new Vector2(32f, 1f));
            MakeWall(walls.transform, pixel, new Vector2(0, -10.5f), new Vector2(32f, 1f));
            MakeWall(walls.transform, pixel, new Vector2(-15.5f, 0), new Vector2(1f, 22f));
            MakeWall(walls.transform, pixel, new Vector2(15.5f, 0), new Vector2(1f, 22f));
            MakeWall(walls.transform, pixel, new Vector2(4f, 2f), new Vector2(1.5f, 4f));
            MakeWall(walls.transform, pixel, new Vector2(-6f, -3f), new Vector2(4f, 1.5f));

            // Player + dummies
            var p = (GameObject)PrefabUtility.InstantiatePrefab(player);
            p.transform.position = Vector3.zero;
            rig.SetTarget(p.transform);
            // serialized target so it survives edit-time
            var so = new SerializedObject(rig);
            so.FindProperty("target").objectReferenceValue = p.transform;
            so.ApplyModifiedPropertiesWithoutUndo();

            Vector2[] dummyPos = { new Vector2(6, 3), new Vector2(-4, 5), new Vector2(8, -4), new Vector2(-8, -1) };
            foreach (var pos in dummyPos)
            {
                var d = (GameObject)PrefabUtility.InstantiatePrefab(dummy);
                d.transform.position = pos;
            }

            EditorSceneManager.SaveScene(scene, ScenePath);

            var settings = EditorBuildSettings.scenes;
            var list = new System.Collections.Generic.List<EditorBuildSettingsScene>(settings);
            if (!list.Exists(s => s.path == ScenePath))
                list.Insert(0, new EditorBuildSettingsScene(ScenePath, true));
            EditorBuildSettings.scenes = list.ToArray();

            AssetDatabase.SaveAssets();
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

        private static void MakeWall(Transform parent, Sprite pixel, Vector2 pos, Vector2 size)
        {
            var w = new GameObject("Wall");
            w.transform.SetParent(parent);
            w.transform.position = pos;
            w.transform.localScale = new Vector3(size.x, size.y, 1f);
            var sr = w.AddComponent<SpriteRenderer>();
            sr.sprite = pixel;
            sr.color = new Color(0.35f, 0.38f, 0.45f);
            sr.sortingOrder = -5;
            w.AddComponent<BoxCollider2D>(); // sprite is 1x1 unit, scale gives size
        }

        private static TestProjectile BuildProjectile(Sprite sprite)
        {
            var go = new GameObject("Test Projectile");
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
            var tp = go.AddComponent<TestProjectile>();
            var prefab = PrefabUtility.SaveAsPrefabAsset(go, Prefabs + "Test Projectile.prefab");
            Object.DestroyImmediate(go);
            return prefab.GetComponent<TestProjectile>();
        }

        private static GameObject BuildPlayer(Sprite idle, Sprite weaponSprite, RuntimeAnimatorController controller, TestProjectile projectile, Sprite pixel)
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

            root.AddComponent<Health>();
            var pc = root.AddComponent<PlayerController>();
            var aim = root.AddComponent<PlayerAim>();
            var shooter = root.AddComponent<TestShooter>();
            var flash = root.AddComponent<HitFlash>();
            root.AddComponent<ShakeOnHit>();

            Set(pc, "animator", anim);
            Set(aim, "body", bodySr);
            Set(aim, "weapon", weapon.transform);
            Set(aim, "weaponRenderer", weaponSr);
            Set(shooter, "projectilePrefab", projectile);
            Set(flash, "target", bodySr);

            var bar = root.AddComponent<HealthBar>();
            Set(bar, "pixel", pixel);
            var death = root.AddComponent<DeathEffect>();
            SetArray(death, "disableOnDeath", pc, aim, shooter);
            SetArray(death, "collidersToDisable", col);
            SetArray(death, "visuals", bodySr, weaponSr);
            Set(death, "visualRoot", root.transform);
            var rs = root.AddComponent<Respawner>();
            SetFloat(rs, "delay", 2f);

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
            sr.color = new Color(1f, 0.6f, 0.6f);
            sr.sortingOrder = 9;

            root.AddComponent<Health>();
            var flash = root.AddComponent<HitFlash>();
            root.AddComponent<Knockback>();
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
