using System.IO;
using System.Linq;
using Unity.Netcode;
using Unity.Netcode.Components;
using Unity.Netcode.Transports.UTP;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace Bonedead.EditorTools
{
    /// Generates the prototype assets and test scene, installs the runtime (network, HUD, hands) into the main map,
    /// and builds the Windows player from the main map.
    /// Menu: Bonedead/Rebuild Prototype Scene, Bonedead/Build Windows x64. Also callable with -executeMethod.
    public static class PrototypeBuilder
    {
        const string Root = "Assets/Bonedead";
        const string ScenePath = "Assets/Scenes/Prototype.unity";
        // The team's main map (Max's level). The builder only swaps our runtime objects in it; the map is untouched.
        const string MainScenePath = "Assets/Scenes/MapBuidTest.unity";
        const string MenuScenePath = "Assets/Scenes/MainMenu.unity";
        const string BuildPath = "Builds/Windows/Bonedead.exe";
        const string HandsFolder = "Assets/Bonedead/Art/Hands";
        const string ItemsFolder = "Assets/Bonedead/Items";
        const string ItemArtFolder = "Assets/Bonedead/Art/Items";
        const string InventoryConfigPath = ItemsFolder + "/InventoryConfig.asset";
        const string UiArtFolder = "Assets/Bonedead/Art/UI";
        const string ZombieArtFolder = "Assets/Bonedead/Art/Zombie";
        const string EnemiesFolder = "Assets/Bonedead/Enemies";
        // Zombie PNGs: 1080x1920 canvases, feet 20 px above the bottom edge. 1000 px = 1 m -> 1.92 m tall canvas.
        const float ZombiePixelsPerUnit = 1000f;
        static readonly Vector2 ZombiePivot = new Vector2(0.5f, 20f / 1920f);

        [MenuItem("Bonedead/Rebuild Prototype Scene")]
        public static void BuildAll()
        {
            // The scene is regenerated from scratch: let the user save whatever is open first.
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Directory.CreateDirectory($"{Root}/Generated");
            var config = LoadOrCreate<MovementConfig>($"{Root}/MovementConfig.asset");
            var mats = new Materials();
            var inventoryConfig = CreateItems();
            var worldItemPrefab = CreateWorldItemPrefab(inventoryConfig);
            var fireballPrefab = CreateFireballPrefab();
            var bodyPrefab = CreateBodyPrefab(config, inventoryConfig, worldItemPrefab, fireballPrefab);
            var zombiePrefab = CreateZombiePrefab(CreateZombieConfig(config));
            var harpyPrefab = CreateHarpyPrefab(CreateHarpyConfig());
            var witchPrefab = CreateWitchPrefab(CreateWitchConfig());
            var bossPrefab = CreateBossPrefab(CreateBossConfig());
            CreateFogWallPrefab();
            CreateCheckpointPrefab();
            CreateKillZonePrefab();
            CreateScene(bodyPrefab, zombiePrefab, harpyPrefab, witchPrefab, mats);
            InstallIntoMainScene(bodyPrefab, witchPrefab);
            CreateMainMenuOnce();
            SetBuildScenes();
            ConfigurePlayer();
            AssetDatabase.SaveAssets();
            Debug.Log($"[Bonedead] Prototype rebuilt. Body prefab hash {bodyPrefab.GetComponent<NetworkObject>().PrefabIdHash}");
        }

        [MenuItem("Bonedead/Build Windows x64")]
        public static void BuildWindows()
        {
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = File.Exists(MenuScenePath) ? new[] { MenuScenePath, MainScenePath } : new[] { MainScenePath },
                locationPathName = BuildPath,
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None,
            });
            Debug.Log($"[Bonedead] Build {report.summary.result}: {Path.GetFullPath(BuildPath)}, errors {report.summary.totalErrors}");
            if (Application.isBatchMode && report.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded)
                EditorApplication.Exit(1);
        }

        // ---- Items: definitions, behaviour params, placeholder art. Existing assets/PNGs are kept as edited. ----

        static InventoryConfig CreateItems()
        {
            Directory.CreateDirectory(ItemsFolder);
            Directory.CreateDirectory(ItemArtFolder);
            var sword = Definition("Sword", 1, ItemKind.Sword, LoadOrCreate<ItemBehaviourConfig>($"{ItemsFolder}/SwordBehaviour.asset"), DrawSword);
            var shieldBehaviour = LoadOrCreate<ItemBehaviourConfig>($"{ItemsFolder}/ShieldBehaviour.asset", out bool newShield);
            if (newShield) { shieldBehaviour.RecoveryTime = 0.25f; EditorUtility.SetDirty(shieldBehaviour); }
            var shield = Definition("Shield", 2, ItemKind.Shield, shieldBehaviour, DrawShield);
            // Holding the shield swaps the whole hand picture for a hand gripping it (Art/Hands/*HandShield.png).
            if (shield.HeldHandLeft == null) shield.HeldHandLeft = HandSprite("LeftHandShield");
            if (shield.HeldHandRight == null) shield.HeldHandRight = HandSprite("RightHandShield");
            EditorUtility.SetDirty(shield);
            var book = Definition("Spellbook", 3, ItemKind.Spellbook, CreateSpellbookBehaviour(), DrawBook);
            var healthPotion = Potion("HealthPotion", 4, ItemKind.HealthPotion, 50f, new Color(0.8f, 0.1f, 0.12f));
            var manaPotion = Potion("ManaPotion", 5, ItemKind.ManaPotion, 60f, new Color(0.15f, 0.35f, 0.95f));
            // Holding a potion swaps the hand picture for a hand gripping that bottle (Art/Hands/*Potion.png, cropped).
            var left = CroppedHands("LeftHandRedPotion", "LeftHandBluePotion", "LefthandEmpty");
            var right = CroppedHands("RighthandRedPotion", "RightHandBluePotion", "RightHandEmpty");
            healthPotion.HeldHandLeft = KeepOwn(healthPotion.HeldHandLeft, left[0]);
            healthPotion.HeldHandRight = KeepOwn(healthPotion.HeldHandRight, right[0]);
            manaPotion.HeldHandLeft = KeepOwn(manaPotion.HeldHandLeft, left[1]);
            manaPotion.HeldHandRight = KeepOwn(manaPotion.HeldHandRight, right[1]);
            EditorUtility.SetDirty(healthPotion);
            EditorUtility.SetDirty(manaPotion);
            // Casting from the book: the hand holds it open (Art/Hands/*BookOpen.png, cropped like the potions).
            book.CastHandLeft = KeepOwn(book.CastHandLeft, CroppedHands(1, "LeftHandBookOpen", "LefthandEmpty")[0]);
            book.CastHandRight = KeepOwn(book.CastHandRight, CroppedHands(1, "RightHandBookOpen", "RightHandEmpty")[0]);
            EditorUtility.SetDirty(book);

            var inventory = LoadOrCreate<InventoryConfig>(InventoryConfigPath);
            var items = new System.Collections.Generic.List<ItemDefinition>(inventory.Items ?? new ItemDefinition[0]);
            foreach (var def in new[] { sword, shield, book, healthPotion, manaPotion })
                if (!items.Contains(def)) items.Add(def); // new kinds join an existing list, edits are kept
            if (items.Count != (inventory.Items?.Length ?? 0))
            {
                inventory.Items = items.ToArray();
                EditorUtility.SetDirty(inventory);
            }
            return inventory;
        }

        /// A potion item: drunk by itself once put in a hand. Values only on first creation.
        static ItemDefinition Potion(string name, ushort id, ItemKind kind, float restore, Color liquid)
        {
            var behaviour = LoadOrCreate<ItemBehaviourConfig>($"{ItemsFolder}/{name}Behaviour.asset", out bool created);
            if (created)
            {
                behaviour.RestoreAmount = restore;
                behaviour.DrinkTime = 0.9f;
                behaviour.StrikeTime = 0.1f;
                behaviour.RecoveryTime = 0.2f;
                EditorUtility.SetDirty(behaviour);
            }
            bool fresh = !File.Exists($"{ItemsFolder}/{name}.asset");
            var def = Definition(name, id, kind, behaviour, (u, v, m) =>
            {
                float d = new Vector2(u - 0.5f, v - 0.4f).magnitude;
                if (d < 0.3f) return v < 0.45f ? liquid : new Color(0.85f, 0.88f, 0.9f, 0.8f);
                if (Mathf.Abs(u - 0.5f) < 0.08f && v >= 0.6f && v < 0.85f) return new Color(0.85f, 0.88f, 0.9f, 0.8f);
                if (Mathf.Abs(u - 0.5f) < 0.09f && v >= 0.85f && v < 0.95f) return new Color(0.5f, 0.3f, 0.15f);
                return Color.clear;
            });
            if (fresh) { def.HandScale = 0.55f; EditorUtility.SetDirty(def); }
            return def;
        }

        /// The book's three spells (GDD: Fireball, Arcane Barrier, Heal). Values only on first creation.
        static ItemBehaviourConfig CreateSpellbookBehaviour()
        {
            Directory.CreateDirectory($"{ItemsFolder}/Spells");
            SpellConfig Spell(string name, SpellKind kind, float cost, float castTime, Color color, string combo)
            {
                var spell = LoadOrCreate<SpellConfig>($"{ItemsFolder}/Spells/{name}.asset", out bool created);
                if (string.IsNullOrEmpty(spell.Combo)) { spell.Combo = combo; EditorUtility.SetDirty(spell); } // older assets had none
                if (spell.Icon == null && CroppedIcon(name) is Sprite icon) { spell.Icon = icon; EditorUtility.SetDirty(spell); }
                if (!created) return spell;
                spell.Kind = kind;
                spell.DisplayName = ObjectNames.NicifyVariableName(name);
                spell.ManaCost = cost;
                spell.CastTime = castTime;
                spell.Color = color;
                EditorUtility.SetDirty(spell);
                return spell;
            }
            var behaviour = LoadOrCreate<ItemBehaviourConfig>($"{ItemsFolder}/SpellbookBehaviour.asset", out bool newBook);
            if (newBook) behaviour.RecoveryTime = 0.5f;
            var spells = new[]
            {
                Spell("Fireball", SpellKind.Fireball, 40f, 0.6f, new Color(1f, 0.5f, 0.1f), "DRRU"),
                Spell("ArcaneBarrier", SpellKind.ArcaneBarrier, 50f, 0.8f, new Color(0.65f, 0.35f, 1f), "ULRU"),
                Spell("Heal", SpellKind.Heal, 60f, 0.5f, new Color(0.3f, 1f, 0.4f), "DUDU"),
            };
            if (behaviour.Spells == null || behaviour.Spells.Length == 0) behaviour.Spells = spells;
            EditorUtility.SetDirty(behaviour);
            return behaviour;
        }

        /// Server-flown fireball: NetworkTransform (position), an orb billboard, a trail and a burst.
        /// Colours: hot core / edge of the orb, then the two ends of the trail and burst colour ranges.
        static Fireball CreateFireballPrefab() => CreateFireballPrefab("Fireball", $"{ItemsFolder}/Fireball.prefab",
            new Color(1f, 0.95f, 0.6f), new Color(1f, 0.35f, 0f), new Color(1f, 0.8f, 0.3f), new Color(1f, 0.35f, 0.05f));

        static Fireball CreateFireballPrefab(string name, string path, Color hot, Color edge, Color light, Color dark)
        {
            var go = new GameObject(name) { layer = 2 }; // Ignore Raycast: never blocks a sight line
            go.AddComponent<NetworkObject>();
            var nt = go.AddComponent<NetworkTransform>();
            nt.AuthorityMode = NetworkTransform.AuthorityModes.Server;
            nt.SyncRotAngleX = nt.SyncRotAngleY = nt.SyncRotAngleZ = false;
            nt.SyncScaleX = nt.SyncScaleY = nt.SyncScaleZ = false;
            nt.Interpolate = true;

            var orb = new GameObject("Orb") { layer = 2 }.AddComponent<SpriteRenderer>();
            orb.transform.SetParent(go.transform, false);
            orb.transform.localScale = Vector3.one * 0.5f;
            orb.sharedMaterial = SpriteUnlitMaterial();
            orb.sprite = PlaceholderSprite($"{name}_Orb", 64, 64, (u, v) =>
            {
                float d = new Vector2(u - 0.5f, v - 0.5f).magnitude * 2f;
                var c = Color.Lerp(hot, edge, d);
                c.a = Mathf.Clamp01(1.4f - d * 1.4f);
                return d > 1f ? Color.clear : c;
            });

            var trail = Particles(go.transform, "Trail");
            var main = trail.main;
            main.loop = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.25f, 0.5f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.1f, 0.4f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.06f, 0.16f);
            main.startColor = new ParticleSystem.MinMaxGradient(light, dark);
            var emission = trail.emission;
            emission.rateOverTime = 0f;
            emission.rateOverDistance = 30f;

            var burst = Particles(go.transform, "Burst");
            main = burst.main;
            main.loop = false;
            main.duration = 0.5f;
            main.playOnAwake = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.8f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1f, 4f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.12f, 0.35f);
            main.startColor = new ParticleSystem.MinMaxGradient(Color.Lerp(light, Color.white, 0.4f), dark);
            main.gravityModifier = -0.15f; // embers drift up
            emission = burst.emission;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 70) });

            var ball = go.AddComponent<Fireball>();
            SetRefs(ball, ("orb", orb), ("trail", trail), ("burst", burst));
            var prefab = PrefabUtility.SaveAsPrefabAsset(go, path);
            Object.DestroyImmediate(go);
            RegisterNetworkPrefab(prefab);
            return prefab.GetComponent<Fireball>();
        }

        // Soft glowing dots in world space that shrink and fade.
        static ParticleSystem Particles(Transform parent, string name)
        {
            var ps = new GameObject(name) { layer = 2 }.AddComponent<ParticleSystem>();
            ps.transform.SetParent(parent, false);
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 150;
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.12f;
            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.2f));
            var color = ps.colorOverLifetime;
            color.enabled = true;
            var fade = new Gradient();
            fade.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(0.5f, 0.2f, 0.1f), 1f) },
                         new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
            color.color = fade;
            ps.GetComponent<ParticleSystemRenderer>().sharedMaterial = AshMaterial();
            return ps;
        }

        static ItemDefinition Definition(string name, ushort id, ItemKind kind, ItemBehaviourConfig behaviour, System.Func<float, float, bool, Color> draw)
        {
            var def = LoadOrCreate<ItemDefinition>($"{ItemsFolder}/{name}.asset", out bool created);
            if (created)
            {
                def.Id = id;
                def.DisplayName = name;
                def.Kind = kind;
                def.Behaviour = behaviour;
            }
            int w = kind == ItemKind.Sword ? 128 : 256; // a book is square like the shield
            int h = kind == ItemKind.Sword ? 512 : 256;
            if (def.Icon == null) def.Icon = PlaceholderSprite($"{name}_Icon", w / 2, h / 2, (u, v) => draw(u, v, false));
            if (def.LeftHandSprite == null) def.LeftHandSprite = PlaceholderSprite($"{name}_LeftHand", w, h, (u, v) => draw(u, v, false));
            if (def.RightHandSprite == null) def.RightHandSprite = PlaceholderSprite($"{name}_RightHand", w, h, (u, v) => draw(1f - u, v, true));
            // Real art (Art/Items/<name>_Art.png, mirrored copy for the right hand) replaces the placeholders.
            string art = $"{ItemArtFolder}/{name}_Art.png", mirror = $"{ItemArtFolder}/{name}_Art_Mirror.png";
            if (File.Exists(art))
            {
                def.Icon = def.LeftHandSprite = ImportArt(art);
                def.RightHandSprite = File.Exists(mirror) ? ImportArt(mirror) : def.LeftHandSprite;
            }
            EditorUtility.SetDirty(def);
            return def;
        }

        // Placeholder pictures (u, v in 0..1). Replace the PNGs in Art/Items with real art any time.
        static Color DrawSword(float u, float v, bool mirrored)
        {
            float x = Mathf.Abs(u - 0.5f);
            if (v > 0.3f && v < 0.92f && x < 0.07f) return u < 0.5f ? new Color(0.9f, 0.92f, 0.95f) : new Color(0.65f, 0.68f, 0.72f);
            if (v >= 0.92f && x < 0.07f * (1f - (v - 0.92f) / 0.08f)) return new Color(0.8f, 0.82f, 0.86f);
            if (v > 0.25f && v <= 0.3f && x < 0.42f) return new Color(0.75f, 0.6f, 0.2f);
            if (v > 0.06f && v <= 0.25f && x < 0.06f) return new Color(0.35f, 0.2f, 0.1f);
            if (new Vector2(x, (v - 0.04f) * 4f).magnitude < 0.12f) return new Color(0.75f, 0.6f, 0.2f);
            return Color.clear;
        }

        static Color DrawBook(float u, float v, bool mirrored)
        {
            if (u < 0.12f || u > 0.88f || v < 0.08f || v > 0.92f) return Color.clear;
            if (u > 0.82f) return new Color(0.92f, 0.88f, 0.75f);                      // page edges
            if (u < 0.17f || v < 0.13f || v > 0.87f || u > 0.77f) return new Color(0.75f, 0.6f, 0.2f); // gold trim
            float d = new Vector2(u - 0.47f, v - 0.5f).magnitude;
            if (d > 0.17f && d < 0.21f) return new Color(0.6f, 0.4f, 1f);              // rune ring
            if (d < 0.05f) return new Color(0.8f, 0.6f, 1f);
            return new Color(0.35f, 0.08f, 0.12f);                                       // leather
        }

        static Color DrawShield(float u, float v, bool mirrored)
        {
            float d = new Vector2(u - 0.5f, v - 0.5f).magnitude;
            if (d > 0.48f) return Color.clear;
            if (d > 0.42f || d < 0.09f) return new Color(0.6f, 0.62f, 0.66f);
            bool plankLine = Mathf.Repeat(u * 6f, 1f) < 0.06f;
            return plankLine ? new Color(0.3f, 0.18f, 0.08f) : u < 0.5f ? new Color(0.55f, 0.33f, 0.15f) : new Color(0.48f, 0.28f, 0.12f);
        }

        static Sprite PlaceholderSprite(string name, int w, int h, System.Func<float, float, Color> draw)
        {
            string path = $"{ItemArtFolder}/{name}.png";
            if (!File.Exists(path))
            {
                var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                        tex.SetPixel(x, y, draw((x + 0.5f) / w, (y + 0.5f) / h));
                File.WriteAllBytes(path, tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
                AssetDatabase.ImportAsset(path);
            }
            return ImportSprite(path);
        }

        /// World pickup: a server-simulated physics sphere (NetworkTransform + NetworkRigidbody, clients kinematic),
        /// WorldItem and a billboard sprite of the item's icon. On Ignore Raycast: sight lines and drop checks pass through items.
        static WorldItem CreateWorldItemPrefab(InventoryConfig inventoryConfig)
        {
            var go = new GameObject("WorldItem") { layer = 2 }; // built-in "Ignore Raycast"
            go.AddComponent<NetworkObject>();
            var shape = go.AddComponent<SphereCollider>();
            shape.radius = 0.15f;
            var rb = go.AddComponent<Rigidbody>();
            rb.mass = 1f;
            rb.constraints = RigidbodyConstraints.FreezeRotation; // the billboard faces the camera on its own
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            var nt = go.AddComponent<NetworkTransform>();
            nt.AuthorityMode = NetworkTransform.AuthorityModes.Server;
            nt.SyncRotAngleX = nt.SyncRotAngleY = nt.SyncRotAngleZ = false;
            nt.SyncScaleX = nt.SyncScaleY = nt.SyncScaleZ = false;
            nt.Interpolate = true;
            go.AddComponent<NetworkRigidbody>();
            var item = go.AddComponent<WorldItem>();
            var icon = new GameObject("Icon") { layer = 2 }.AddComponent<SpriteRenderer>();
            icon.transform.SetParent(go.transform, false);
            icon.sharedMaterial = SpriteUnlitMaterial();
            SetRefs(item, ("config", inventoryConfig), ("icon", icon), ("shape", shape), ("body", rb));
            var prefab = PrefabUtility.SaveAsPrefabAsset(go, $"{ItemsFolder}/WorldItem.prefab");
            Object.DestroyImmediate(go);
            RegisterNetworkPrefab(prefab);
            return prefab.GetComponent<WorldItem>();
        }

        // The 2D renderer lights sprites only with 2D lights; the 3D test level has none.
        static Material SpriteUnlitMaterial()
        {
            string path = $"{Root}/Generated/SpriteUnlit.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat != null) return mat;
            AssetDatabase.CreateAsset(new Material(Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default") ?? Shader.Find("Sprites/Default")), path);
            return AssetDatabase.LoadAssetAtPath<Material>(path);
        }

        static SharedBody CreateBodyPrefab(MovementConfig config, InventoryConfig inventoryConfig, WorldItem worldItemPrefab, Fireball fireballPrefab)
        {
            var go = new GameObject("SharedBody");
            var cc = go.AddComponent<CharacterController>();
            cc.height = 1.8f;
            cc.radius = 0.35f;
            cc.center = new Vector3(0f, 0.9f, 0f);
            cc.skinWidth = 0.05f;
            cc.minMoveDistance = 0f;

            go.AddComponent<NetworkObject>();
            var nt = go.AddComponent<NetworkTransform>();
            nt.AuthorityMode = NetworkTransform.AuthorityModes.Server;
            nt.SyncRotAngleX = false;
            nt.SyncRotAngleZ = false;
            nt.SyncScaleX = nt.SyncScaleY = nt.SyncScaleZ = false;
            nt.Interpolate = true;

            var head = new GameObject("Head").transform;
            head.SetParent(go.transform, false);
            head.localPosition = new Vector3(0f, config.CameraHeight, 0f);
            // Drops come from just below and ahead of the shared view; move it in the prefab to retune.
            var dropOrigin = new GameObject("DropOrigin").transform;
            dropOrigin.SetParent(head, false);
            dropOrigin.localPosition = new Vector3(0f, -0.3f, 0.1f);

            var body = go.AddComponent<SharedBody>();
            go.AddComponent<HandsNetwork>();
            go.AddComponent<ChimeraHealth>();
            SetRefs(go.AddComponent<FeelNetwork>(), ("config", CreateFeelConfig()));
            SetRefs(go.AddComponent<InventoryNetwork>(), ("config", inventoryConfig), ("worldItemPrefab", worldItemPrefab), ("dropOrigin", dropOrigin),
                ("fireballPrefab", fireballPrefab));
            var so = new SerializedObject(body);
            so.FindProperty("config").objectReferenceValue = config;
            so.FindProperty("head").objectReferenceValue = head;
            so.ApplyModifiedPropertiesWithoutUndo();

            var prefab = PrefabUtility.SaveAsPrefabAsset(go, $"{Root}/SharedBody.prefab");
            Object.DestroyImmediate(go);
            RegisterNetworkPrefab(prefab);
            return prefab.GetComponent<SharedBody>();
        }

        // The NetworkManager uses NGO's DefaultNetworkPrefabs list; the body must be in it exactly once.
        static void RegisterNetworkPrefab(GameObject prefab)
        {
            const string listPath = "Assets/DefaultNetworkPrefabs.asset";
            var list = AssetDatabase.LoadAssetAtPath<NetworkPrefabsList>(listPath);
            if (list == null)
            {
                AssetDatabase.CreateAsset(ScriptableObject.CreateInstance<NetworkPrefabsList>(), listPath);
                list = AssetDatabase.LoadAssetAtPath<NetworkPrefabsList>(listPath);
            }
            if (list.Contains(prefab)) return;
            list.Add(new NetworkPrefab { Prefab = prefab });
            EditorUtility.SetDirty(list);
        }

        // ---- Zombie: config (tuning + art), network prefab. Existing config values are kept as edited. ----

        static ZombieConfig CreateZombieConfig(MovementConfig movement)
        {
            Directory.CreateDirectory(EnemiesFolder);
            var c = LoadOrCreate<ZombieConfig>($"{EnemiesFolder}/ZombieConfig.asset");
            Sprite Art(string name) => ImportSprite($"{ZombieArtFolder}/{name}.png", ZombiePixelsPerUnit, ZombiePivot);
            if (c.IdleFrames == null || c.IdleFrames.Length == 0) c.IdleFrames = new[] { Art("ENEMY1"), Art("ENEMY2"), Art("ENEMY3") };
            if (c.AttackUpper == null) c.AttackUpper = Art("ENEMY_ATTACK_UP");
            if (c.AttackMiddle == null) c.AttackMiddle = Art("ENEMY_ATTACK_Middle");
            if (c.AttackLower == null) c.AttackLower = Art("ENEMY_ATTACK_DOWN");
            if (c.Hurt == null) c.Hurt = Art("ENEMY_HURT");
            if (c.Death == null) c.Death = Art("ENEMY_DEATH");
            if (c.Physics == null) c.Physics = movement;
            EditorUtility.SetDirty(c);
            return c;
        }

        /// Server-simulated zombie: CharacterController + ZombieAI, NetworkTransform (position only; the picture
        /// turns to the viewer by itself), a billboard picture and a death ash ParticleSystem.
        static ZombieAI CreateZombiePrefab(ZombieConfig config)
        {
            var go = new GameObject("Zombie");
            var cc = go.AddComponent<CharacterController>(); // same size every frame, whatever picture is shown
            cc.height = 1.7f;
            cc.radius = 0.3f;
            cc.center = new Vector3(0f, 0.85f, 0f);
            cc.skinWidth = 0.04f;
            cc.minMoveDistance = 0f;
            cc.excludeLayers = 1 << 2; // walks through dropped items (Ignore Raycast) like the chimera does, never stuck behind a sword
            go.AddComponent<NetworkObject>();
            var nt = go.AddComponent<NetworkTransform>();
            nt.AuthorityMode = NetworkTransform.AuthorityModes.Server;
            nt.SyncRotAngleX = nt.SyncRotAngleY = nt.SyncRotAngleZ = false;
            nt.SyncScaleX = nt.SyncScaleY = nt.SyncScaleZ = false;
            nt.Interpolate = true;

            var hitPoint = new GameObject("HitPoint").transform;
            hitPoint.SetParent(go.transform, false);
            hitPoint.localPosition = new Vector3(0f, 1.2f, 0f);

            var picture = new GameObject("Picture").AddComponent<SpriteRenderer>();
            picture.transform.SetParent(go.transform, false);
            picture.sharedMaterial = SpriteUnlitMaterial();
            picture.sprite = config.IdleFrames.Length > 0 ? config.IdleFrames[0] : null;

            var ash = new GameObject("DeathAsh").AddComponent<ParticleSystem>();
            ash.transform.SetParent(go.transform, false);
            ash.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ash.main;
            main.playOnAwake = false;
            ash.GetComponent<ParticleSystemRenderer>().sharedMaterial = AshMaterial();

            var ai = go.AddComponent<ZombieAI>();
            SetRefs(ai, ("config", config), ("hitPoint", hitPoint));
            SetRefs(go.AddComponent<ZombieView>(), ("ai", ai), ("picture", picture), ("deathParticles", ash));
            var prefab = PrefabUtility.SaveAsPrefabAsset(go, $"{EnemiesFolder}/Zombie.prefab");
            Object.DestroyImmediate(go);
            RegisterNetworkPrefab(prefab);
            return prefab.GetComponent<ZombieAI>();
        }

        const string HarpyArtFolder = "Assets/Bonedead/Art/Harpy";

        static HarpyConfig CreateHarpyConfig()
        {
            Directory.CreateDirectory(EnemiesFolder);
            var c = LoadOrCreate<HarpyConfig>($"{EnemiesFolder}/HarpyConfig.asset");
            // About 1.7 m tall in the world, pivot at the feet.
            if (c.Picture == null) c.Picture = ImportSprite($"{HarpyArtFolder}/Harpy_Idle1.png", 1400f / 1.7f, new Vector2(0.5f, 0f));
            // The team's animations (Assets/Animation/Harpy, frames in Assets/Sprites/Harpy): used as they are.
            if (c.Animations == null) c.Animations = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>("Assets/Animation/Harpy/harpy.controller");
            EditorUtility.SetDirty(c);
            return c;
        }

        /// Server-simulated flyer: CharacterController (no gravity, walls still stop it) + HarpyAI,
        /// NetworkTransform (position only), a billboard picture.
        static HarpyAI CreateHarpyPrefab(HarpyConfig config)
        {
            var go = new GameObject("Harpy");
            var cc = go.AddComponent<CharacterController>();
            cc.height = 1.3f;
            cc.radius = 0.4f;
            cc.center = new Vector3(0f, 0.75f, 0f);
            cc.skinWidth = 0.04f;
            cc.minMoveDistance = 0f;
            cc.excludeLayers = 1 << 2; // flies through dropped items
            go.AddComponent<NetworkObject>();
            var nt = go.AddComponent<NetworkTransform>();
            nt.AuthorityMode = NetworkTransform.AuthorityModes.Server;
            nt.SyncRotAngleX = nt.SyncRotAngleY = nt.SyncRotAngleZ = false;
            nt.SyncScaleX = nt.SyncScaleY = nt.SyncScaleZ = false;
            nt.Interpolate = true;

            var hitPoint = new GameObject("HitPoint").transform;
            hitPoint.SetParent(go.transform, false);
            hitPoint.localPosition = new Vector3(0f, 0.95f, 0f);

            var picture = new GameObject("Picture").AddComponent<SpriteRenderer>();
            picture.transform.SetParent(go.transform, false);
            picture.sharedMaterial = SpriteUnlitMaterial();
            picture.sprite = config.Picture;

            Animator animator = null;
            if (config.Animations != null)
            {
                animator = picture.gameObject.AddComponent<Animator>(); // clips animate the SpriteRenderer next to it
                animator.runtimeAnimatorController = config.Animations;
            }

            var ash = new GameObject("DeathAsh").AddComponent<ParticleSystem>();
            ash.transform.SetParent(hitPoint, false); // centred on the body like the animated frames
            ash.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ash.main;
            main.playOnAwake = false;
            ash.GetComponent<ParticleSystemRenderer>().sharedMaterial = AshMaterial();

            var ai = go.AddComponent<HarpyAI>();
            SetRefs(ai, ("config", config), ("hitPoint", hitPoint));
            SetRefs(go.AddComponent<HarpyView>(), ("ai", ai), ("picture", picture), ("animator", animator), ("deathParticles", ash));
            var prefab = PrefabUtility.SaveAsPrefabAsset(go, $"{EnemiesFolder}/Harpy.prefab");
            Object.DestroyImmediate(go);
            RegisterNetworkPrefab(prefab);
            return prefab.GetComponent<HarpyAI>();
        }

        const string WitchArtFolder = "Assets/Bonedead/Art/Witch";

        /// Witch values on first creation; her purple fireball is a Spell asset (only its Fireball part is used).
        static WitchConfig CreateWitchConfig()
        {
            Directory.CreateDirectory(EnemiesFolder);
            var c = LoadOrCreate<WitchConfig>($"{EnemiesFolder}/WitchConfig.asset");
            var bolt = LoadOrCreate<SpellConfig>($"{EnemiesFolder}/WitchBolt.asset", out bool newBolt);
            if (newBolt)
            {
                bolt.DisplayName = "Witch Bolt";
                bolt.Color = new Color(0.7f, 0.3f, 1f);
                bolt.ProjectileSpeed = 3.5f; // slow: time to cast Arcane Barrier, the only thing that stops it
                bolt.ProjectileRange = 25f;
                bolt.ProjectileRadius = 0.18f;
                bolt.BlastRadius = 0.8f;
                bolt.BlastDamage = 12f;
                bolt.HomingTurnRate = 60f;   // follows the head (deg/s)
                EditorUtility.SetDirty(bolt);
            }
            if (c.Bolt == null) c.Bolt = bolt;
            // Same canvas as the zombie art (1080x1920, feet at the bottom): about 1.9 m tall.
            if (c.Picture == null) c.Picture = ImportSprite($"{WitchArtFolder}/Witch_Idle.png", ZombiePixelsPerUnit, ZombiePivot);
            // The team's animations (Assets/Animation/Whitch, frames in Assets/Sprites/Witch): used as they are.
            if (c.Animations == null) c.Animations = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>("Assets/Animation/Whitch/Wiich.controller");
            EditorUtility.SetDirty(c);
            return c;
        }

        const string BossArtFolder = "Assets/Bonedead/Art/Boss";
        const float BossPixelsPerUnit = 500f;
        static readonly Vector2 BossPivot = new Vector2(0.5f, 50f / 2500f); // the paws on the 4000x2500 canvas
        // Phase 2 stands upright on a 1980x2920 canvas, feet 60 px above the bottom (its size: BossConfig.Phase2PictureScale).
        static readonly Vector2 Boss2Pivot = new Vector2(0.5f, 60f / 2920f);

        /// Boss values on first creation; its frames from Art/Boss/Phase1 and Phase2 (names: *Attack*ARM = the
        /// casting arm, *Attack* = casting frames, the rest = idle loop). Lists already filled are kept.
        static BossConfig CreateBossConfig()
        {
            var c = LoadOrCreate<BossConfig>($"{EnemiesFolder}/BossConfig.asset");
            for (int phase = 1; phase <= 2; phase++)
            {
                string folder = $"{BossArtFolder}/Phase{phase}";
                if (!Directory.Exists(folder)) continue;
                var files = Directory.GetFiles(folder, "*.png").Select(f => f.Replace('\\', '/')).OrderBy(f => f).ToArray();
                if (files.Length == 0) continue;
                // Empty, or a re-added PNG got a new GUID and the old references point nowhere.
                static bool Missing(Sprite[] frames) => frames == null || frames.Length == 0 || frames.Any(f => f == null);
                Sprite Import(string f) => phase == 1 ? ImportSprite(f, BossPixelsPerUnit, BossPivot) : ImportSprite(f, BossPixelsPerUnit, Boss2Pivot);
                string Named(string part) => files.FirstOrDefault(f => Path.GetFileName(f).ToUpperInvariant().Contains(part));
                var arm = Named("ARM");
                var hurt = Named("HURT");
                var death = Named("DEATH");
                var attack = files.Where(f => f != arm && Path.GetFileName(f).ToUpperInvariant().Contains("ATTACK")).Select(Import).ToArray();
                var idle = files.Where(f => f != arm && f != hurt && f != death && !Path.GetFileName(f).ToUpperInvariant().Contains("ATTACK")).Select(Import).ToArray();
                if (phase == 1)
                {
                    if (Missing(c.Phase1Idle)) c.Phase1Idle = idle;
                    if (Missing(c.Phase1Attack)) c.Phase1Attack = attack;
                    if (c.Phase1Arm == null && arm != null) c.Phase1Arm = Import(arm);
                    if (c.Phase1Hurt == null && hurt != null) c.Phase1Hurt = Import(hurt);
                    if (c.Phase1Death == null && death != null) c.Phase1Death = Import(death);
                }
                else
                {
                    if (Missing(c.Phase2Idle)) c.Phase2Idle = idle;
                    if (Missing(c.Phase2Attack)) c.Phase2Attack = attack;
                    if (c.Phase2Arm == null && arm != null) c.Phase2Arm = Import(arm);
                    if (c.Phase2Hurt == null && hurt != null) c.Phase2Hurt = Import(hurt);
                    if (c.Phase2Death == null && death != null) c.Phase2Death = Import(death);
                }
            }
            if (c.NameFont == null) c.NameFont = AssetDatabase.LoadAssetAtPath<Font>("Assets/Fonts/Nemo Nightmares.ttf");
            // Her voice: Audio/Boss/*.mp3 sorted by name (chuckles for attacks, ara-ara, gasp, shhh, sigh).
            string voiceFolder = $"{Root}/Audio/Boss";
            if (Directory.Exists(voiceFolder))
            {
                var voices = Directory.GetFiles(voiceFolder, "*.mp3").Select(f => f.Replace('\\', '/'))
                    .Select(AssetDatabase.LoadAssetAtPath<AudioClip>).Where(a => a != null).ToArray();
                AudioClip Voice(string part) => voices.FirstOrDefault(a => a.name.ToUpperInvariant().Contains(part));
                if (c.FightStartVoice == null) c.FightStartVoice = Voice("ARA");
                if (c.HurtVoice == null) c.HurtVoice = Voice("GASP");
                if (c.Phase2Voice == null) c.Phase2Voice = Voice("SHHH");
                if (c.DeathVoice == null) c.DeathVoice = Voice("SIGH");
                if (c.AttackVoices == null || c.AttackVoices.Length == 0 || c.AttackVoices.Any(a => a == null))
                    c.AttackVoices = voices.Where(a => a.name.ToUpperInvariant().Contains("CHUCK") || a.name.ToUpperInvariant().Contains("CHUKL")).ToArray();
            }
            EditorUtility.SetDirty(c);
            return c;
        }

        /// The final boss, never moves: a capsule (hit by swords and fireballs), BossAI, the billboard picture
        /// with the casting arm on top, ash for its death. Drop Boss.prefab into the map where its arena is.
        static BossAI CreateBossPrefab(BossConfig config)
        {
            var go = new GameObject("Boss");
            var capsule = go.AddComponent<CapsuleCollider>();
            capsule.height = 4.4f; // the creature at PictureScale 1.8: about 7 m long, 4.5 m tall
            capsule.radius = 1.6f;
            capsule.center = new Vector3(0f, 2.2f, 0f);
            go.AddComponent<NetworkObject>();
            var hitPoint = new GameObject("HitPoint").transform;
            hitPoint.SetParent(go.transform, false);
            hitPoint.localPosition = new Vector3(0f, 2.6f, 0f);

            var picture = new GameObject("Picture").AddComponent<SpriteRenderer>();
            picture.transform.SetParent(go.transform, false);
            picture.sharedMaterial = SpriteUnlitMaterial();
            picture.sprite = config.Phase1Idle != null && config.Phase1Idle.Length > 0 ? config.Phase1Idle[0] : null;
            var arm = new GameObject("Arm").AddComponent<SpriteRenderer>();
            arm.transform.SetParent(picture.transform, false);
            arm.sharedMaterial = SpriteUnlitMaterial();
            arm.sortingOrder = 1;
            arm.enabled = false;
            var silhouette = new GameObject("Silhouette").AddComponent<SpriteRenderer>(); // dying: darkens into it
            silhouette.transform.SetParent(picture.transform, false);
            silhouette.sharedMaterial = SpriteUnlitMaterial();
            silhouette.sortingOrder = 2;
            silhouette.enabled = false;

            var ash = new GameObject("DeathAsh").AddComponent<ParticleSystem>();
            ash.transform.SetParent(go.transform, false);
            ash.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ash.main;
            main.playOnAwake = false;
            ash.GetComponent<ParticleSystemRenderer>().sharedMaterial = AshMaterial();

            var ai = go.AddComponent<BossAI>();
            SetRefs(ai, ("config", config), ("hitPoint", hitPoint));
            SetRefs(go.AddComponent<BossView>(), ("ai", ai), ("picture", picture), ("arm", arm), ("silhouette", silhouette), ("deathParticles", ash),
                ("markMaterial", MarkMaterial()), ("particleMaterial", AshMaterial()));
            var prefab = PrefabUtility.SaveAsPrefabAsset(go, $"{EnemiesFolder}/Boss.prefab");
            Object.DestroyImmediate(go);
            RegisterNetworkPrefab(prefab);
            return prefab.GetComponent<BossAI>();
        }

        /// Fog wall for boss arena doorways (not networked: every instance has it from the scene and reads the
        /// boss's state). Drop it into each doorway, turn and size it (Size) to close the opening.
        static BossFogWall CreateFogWallPrefab()
        {
            var go = new GameObject("BossFogWall") { layer = 2 }; // Ignore Raycast: blocks the body, not swords, sight or fireballs
            var box = go.AddComponent<BoxCollider>();
            box.enabled = false;
            var fog = new GameObject("Fog") { layer = 2 }.AddComponent<ParticleSystem>();
            fog.transform.SetParent(go.transform, false);
            fog.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = fog.main;
            main.playOnAwake = false;
            main.loop = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(2f, 3.5f);
            main.startSpeed = 0f;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            var fade = fog.colorOverLifetime;
            fade.enabled = true;
            fade.color = new ParticleSystem.MinMaxGradient(new Gradient
            {
                colorKeys = new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                alphaKeys = new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.3f), new GradientAlphaKey(1f, 0.7f), new GradientAlphaKey(0f, 1f) },
            });
            fog.GetComponent<ParticleSystemRenderer>().sharedMaterial = AshMaterial();
            var wall = go.AddComponent<BossFogWall>();
            SetRefs(wall, ("fog", fog));
            var prefab = PrefabUtility.SaveAsPrefabAsset(go, $"{EnemiesFolder}/BossFogWall.prefab");
            Object.DestroyImmediate(go);
            return prefab.GetComponent<BossFogWall>();
        }

        /// Server-run witch that never moves: a capsule collider (hit by swords and fireballs, blocks sight),
        /// WitchAI, a billboard picture. No NetworkTransform: she stays where she was spawned.
        static WitchAI CreateWitchPrefab(WitchConfig config)
        {
            var bolt = CreateFireballPrefab("WitchBolt", $"{EnemiesFolder}/WitchBolt.prefab",
                new Color(1f, 0.85f, 1f), new Color(0.55f, 0.1f, 0.95f), new Color(0.85f, 0.5f, 1f), new Color(0.45f, 0.1f, 0.85f));
            var go = new GameObject("Witch");
            var capsule = go.AddComponent<CapsuleCollider>();
            capsule.height = 1.8f;
            capsule.radius = 0.35f;
            capsule.center = new Vector3(0f, 0.9f, 0f);
            go.AddComponent<NetworkObject>();

            var hitPoint = new GameObject("HitPoint").transform; // chest / hands: where she is hit and shoots from
            hitPoint.SetParent(go.transform, false);
            hitPoint.localPosition = new Vector3(0f, 1.25f, 0f);

            var picture = new GameObject("Picture").AddComponent<SpriteRenderer>();
            picture.transform.SetParent(go.transform, false);
            picture.sharedMaterial = SpriteUnlitMaterial();
            picture.sprite = config.Picture;

            Animator animator = null;
            if (config.Animations != null)
            {
                animator = picture.gameObject.AddComponent<Animator>(); // clips animate the SpriteRenderer next to it
                animator.runtimeAnimatorController = config.Animations;
            }

            var ash = new GameObject("DeathAsh").AddComponent<ParticleSystem>();
            ash.transform.SetParent(go.transform, false); // WitchView places the emitting box over her picture
            ash.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ash.main;
            main.playOnAwake = false;
            ash.GetComponent<ParticleSystemRenderer>().sharedMaterial = AshMaterial();

            var ai = go.AddComponent<WitchAI>();
            SetRefs(ai, ("config", config), ("hitPoint", hitPoint), ("boltPrefab", bolt));
            SetRefs(go.AddComponent<WitchView>(), ("ai", ai), ("picture", picture), ("animator", animator), ("deathParticles", ash));
            var prefab = PrefabUtility.SaveAsPrefabAsset(go, $"{EnemiesFolder}/Witch.prefab");
            Object.DestroyImmediate(go);
            RegisterNetworkPrefab(prefab);
            return prefab.GetComponent<WitchAI>();
        }

        /// Assets/Bonedead/Checkpoint.prefab to drop into the map: a 6 x 3 x 6 m trigger box standing on the floor.
        /// Made once; after that its size and look are the team's.
        static void CreateCheckpointPrefab()
        {
            const string path = Root + "/Checkpoint.prefab";
            if (AssetDatabase.LoadAssetAtPath<GameObject>(path) != null) return;
            var go = new GameObject("Checkpoint") { layer = 2 }; // Ignore Raycast
            var box = go.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.size = new Vector3(6f, 3f, 6f);
            box.center = new Vector3(0f, 1.5f, 0f);
            go.AddComponent<Checkpoint>();
            PrefabUtility.SaveAsPrefabAsset(go, path);
            Object.DestroyImmediate(go);
        }

        /// Assets/Bonedead/KillZone.prefab to drop under holes in the floor: a 6 x 2 x 6 m trigger box.
        /// Made once; after that its size is the team's.
        static void CreateKillZonePrefab()
        {
            const string path = Root + "/KillZone.prefab";
            if (AssetDatabase.LoadAssetAtPath<GameObject>(path) != null) return;
            var go = new GameObject("KillZone") { layer = 2 }; // Ignore Raycast
            var box = go.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.size = new Vector3(6f, 2f, 6f);
            go.AddComponent<KillZone>();
            PrefabUtility.SaveAsPrefabAsset(go, path);
            Object.DestroyImmediate(go);
        }

        // The boss's floor marks: LineRenderers need a texture on the sprite shader (without one they draw black).
        static Material MarkMaterial()
        {
            string texPath = $"{Root}/Generated/White.png";
            if (!File.Exists(texPath))
            {
                var tex = new Texture2D(4, 4, TextureFormat.RGBA32, false);
                tex.SetPixels(Enumerable.Repeat(Color.white, 16).ToArray());
                File.WriteAllBytes(texPath, tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
                AssetDatabase.ImportAsset(texPath);
                var importer = (TextureImporter)AssetImporter.GetAtPath(texPath);
                importer.textureType = TextureImporterType.Default;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.SaveAndReimport();
            }
            string path = $"{Root}/Generated/BossMark.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(SpriteUnlitMaterial().shader);
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.mainTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        // Soft round dot for the ash, drawn with the unlit sprite shader (alpha blended, vertex colour).
        static Material AshMaterial()
        {
            string texPath = $"{Root}/Generated/AshDot.png";
            if (!File.Exists(texPath))
            {
                var tex = new Texture2D(32, 32, TextureFormat.RGBA32, false);
                for (int y = 0; y < 32; y++)
                    for (int x = 0; x < 32; x++)
                    {
                        float d = new Vector2(x - 15.5f, y - 15.5f).magnitude / 16f;
                        tex.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(1f - d) * Mathf.Clamp01(1f - d)));
                    }
                File.WriteAllBytes(texPath, tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
                AssetDatabase.ImportAsset(texPath);
                var importer = (TextureImporter)AssetImporter.GetAtPath(texPath);
                importer.textureType = TextureImporterType.Default;
                importer.alphaIsTransparency = true;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.SaveAndReimport();
            }
            string path = $"{Root}/Generated/DeathAsh.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(SpriteUnlitMaterial().shader);
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.mainTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        /// Inventory frame PNGs as plain textures for IMGUI: full size (no power-of-two squeeze), mipmapped
        /// so the 1254 px frames stay smooth when drawn ~100 px wide.
        static Texture2D UiFrame(string name)
        {
            string path = $"{UiArtFolder}/{name}.png";
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null)
            {
                Debug.LogWarning($"[Bonedead] {path} not found: inventory slots fall back to plain squares.");
                return null;
            }
            if (importer.textureType != TextureImporterType.Default || importer.npotScale != TextureImporterNPOTScale.None ||
                !importer.alphaIsTransparency || !importer.mipmapEnabled || importer.wrapMode != TextureWrapMode.Clamp)
            {
                importer.textureType = TextureImporterType.Default;
                importer.npotScale = TextureImporterNPOTScale.None;
                importer.alphaIsTransparency = true;
                importer.mipmapEnabled = true;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.maxTextureSize = 2048;
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        static void CreateScene(SharedBody bodyPrefab, ZombieAI zombiePrefab, HarpyAI harpyPrefab, WitchAI witchPrefab, Materials mats)
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            // Load after NewScene: it unloads unreferenced assets, which would leave a dead reference.
            var handConfig = LoadOrCreate<HandControlConfig>($"{Root}/HandControlConfig.asset");

            BuildLevel(mats);
            PlaceItems();
            PlaceZombies(zombiePrefab, harpyPrefab, witchPrefab);
            var spawn = new GameObject("SpawnPoint").transform;
            spawn.SetPositionAndRotation(new Vector3(0f, 0.05f, -2f), Quaternion.identity);
            CreateRuntime(bodyPrefab, spawn, handConfig, null);
            CreateTuning();

            EditorSceneManager.SaveScene(scene, ScenePath);
            // Teammates own the build scene list (order/enabled); only register Prototype if it is missing.
            var scenes = new System.Collections.Generic.List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            if (!scenes.Exists(s => s.path == ScenePath))
            {
                scenes.Add(new EditorBuildSettingsScene(ScenePath, scenes.Count == 0));
                EditorBuildSettings.scenes = scenes.ToArray();
            }
        }

        /// Main map: replaces our runtime objects (Network, HandsCanvas) with fresh ones and keeps everything
        /// else as the team placed it - the map, lights, minimap, SpawnPoint, item and enemy spawn points, the
        /// camera (its URP settings) and GameTuning (its slider values).
        static void InstallIntoMainScene(SharedBody bodyPrefab, WitchAI witchPrefab)
        {
            if (!File.Exists(MainScenePath)) { Debug.LogWarning($"[Bonedead] {MainScenePath} not found: runtime not installed."); return; }
            var scene = EditorSceneManager.OpenScene(MainScenePath, OpenSceneMode.Single);
            var handConfig = LoadOrCreate<HandControlConfig>($"{Root}/HandControlConfig.asset");
            GameObject camera = null;
            Transform spawn = null;
            foreach (var root in scene.GetRootGameObjects())
            {
                if (root.name == "Network" || root.name == "HandsCanvas") Object.DestroyImmediate(root);
                else if (root.name == "Main Camera") camera = root;
                else if (root.name == "SpawnPoint") spawn = root.transform;
            }
            if (spawn == null) spawn = new GameObject("SpawnPoint").transform;
            CreateRuntime(bodyPrefab, spawn, handConfig, camera);
            var tuning = Object.FindAnyObjectByType<GameTuning>();
            if (tuning == null) CreateTuning();
            else ConnectTuning(tuning, fresh: false);
            PlaceWitchOnce(witchPrefab);
            ReplacePlacedEnemies();
            EditorSceneManager.SaveScene(scene);

            SetBuildScenes();
            Debug.Log($"[Bonedead] Runtime installed into {MainScenePath}");
        }

        // Build list: the main menu first (if made), then the main map; other scenes stay after them.
        static void SetBuildScenes()
        {
            var scenes = new System.Collections.Generic.List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            scenes.RemoveAll(s => s.path == MainScenePath || s.path == MenuScenePath);
            scenes.Insert(0, new EditorBuildSettingsScene(MainScenePath, true));
            if (File.Exists(MenuScenePath)) scenes.Insert(0, new EditorBuildSettingsScene(MenuScenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }

        // ---- Main menu: made once, then it is yours to edit (delete Assets/Scenes/MainMenu.unity to get a fresh one) ----

        static readonly Color MenuText = new Color(0.93f, 0.86f, 0.8f), MenuTitle = new Color(0.72f, 0.06f, 0.08f);

        static void CreateMainMenuOnce()
        {
            if (File.Exists(MenuScenePath)) return;
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var camera = new GameObject("Main Camera", typeof(Camera), typeof(AudioListener)).GetComponent<Camera>();
            camera.tag = "MainCamera";
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.03f, 0.02f, 0.025f); // background: empty for now

            var canvasGo = new GameObject("MenuCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasGo.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 1f;
            var canvas = canvasGo.transform;

            var up = UiFrame("butt1");   // bright: button up
            var down = UiFrame("butt");  // dim: pressed / disabled, and the panels
            var titleFont = AssetDatabase.LoadAssetAtPath<Font>("Assets/Fonts/Nemo Nightmares.ttf");
            var font = AssetDatabase.LoadAssetAtPath<Font>("Assets/Fonts/Mercha/Mercha.ttf");

            MenuLabel(canvas, "Title", "BONEDEAD", titleFont, 190, MenuTitle, new Vector2(0f, 330f), new Vector2(1700f, 300f));
            var status = MenuLabel(canvas, "Status", "", font, 34, new Color(0.9f, 0.5f, 0.45f), new Vector2(0f, -490f), new Vector2(1600f, 60f));

            var main = MenuGroup(canvas, "MainPanel", Vector2.zero, new Vector2(700f, 640f), null);
            var play = MenuButton(main, "Play", "PLAY", font, new Vector2(0f, 150f), up, down);
            var hard = MenuButton(main, "Hardmode", "HARDMODE", font, new Vector2(0f, 20f), up, down);
            var settings = MenuButton(main, "Settings", "SETTINGS", font, new Vector2(0f, -110f), up, down);
            var exit = MenuButton(main, "Exit", "EXIT", font, new Vector2(0f, -240f), up, down);
            hard.interactable = false;

            var playPanel = MenuGroup(canvas, "PlayPanel", new Vector2(0f, -60f), new Vector2(1000f, 820f), down);
            MenuLabel(playPanel, "Header", "PLAY", font, 64, MenuText, new Vector2(0f, 215f), new Vector2(800f, 90f));
            MenuLabel(playPanel, "AddressLabel", "HOST IP", font, 40, MenuText, new Vector2(-200f, 125f), new Vector2(300f, 60f));
            var address = MenuInput(playPanel, "Address", font, new Vector2(110f, 125f), InputField.ContentType.Standard);
            MenuLabel(playPanel, "PortLabel", "PORT", font, 40, MenuText, new Vector2(-200f, 35f), new Vector2(300f, 60f));
            var port = MenuInput(playPanel, "Port", font, new Vector2(110f, 35f), InputField.ContentType.IntegerNumber);
            var host = MenuButton(playPanel, "Host", "HOST", font, new Vector2(-190f, -70f), up, down, 360f);
            var join = MenuButton(playPanel, "Join", "JOIN", font, new Vector2(190f, -70f), up, down, 360f);
            var playBack = MenuButton(playPanel, "Back", "BACK", font, new Vector2(0f, -190f), up, down, 360f);

            var settingsPanel = MenuGroup(canvas, "SettingsPanel", new Vector2(0f, -60f), new Vector2(1000f, 820f), down);
            MenuLabel(settingsPanel, "Header", "SETTINGS", font, 64, MenuText, new Vector2(0f, 215f), new Vector2(800f, 90f));
            MenuLabel(settingsPanel, "MasterLabel", "MASTER VOLUME", font, 40, MenuText, new Vector2(0f, 130f), new Vector2(700f, 60f));
            var master = MenuSlider(settingsPanel, "Master", new Vector2(0f, 75f));
            MenuLabel(settingsPanel, "EffectsLabel", "EFFECTS VOLUME", font, 40, MenuText, new Vector2(0f, -10f), new Vector2(700f, 60f));
            var effects = MenuSlider(settingsPanel, "Effects", new Vector2(0f, -65f));
            var settingsBack = MenuButton(settingsPanel, "Back", "BACK", font, new Vector2(0f, -190f), up, down, 360f);

            var menu = new GameObject("MainMenu").AddComponent<MainMenu>();
            SetRefs(menu, ("mainPanel", main.gameObject), ("playPanel", playPanel.gameObject), ("settingsPanel", settingsPanel.gameObject),
                ("play", play), ("hardmode", hard), ("settings", settings), ("exit", exit), ("host", host), ("join", join),
                ("playBack", playBack), ("settingsBack", settingsBack), ("address", address), ("port", port),
                ("master", master), ("effects", effects), ("status", status));
            playPanel.gameObject.SetActive(false);
            settingsPanel.gameObject.SetActive(false);
            EditorSceneManager.SaveScene(scene, MenuScenePath);
            Debug.Log($"[Bonedead] Main menu created: {MenuScenePath}");
        }

        /// Resources/UiStyle.asset: button art, font, click and ambient sounds. Fields already set are kept.
        static void CreateUiStyle()
        {
            Directory.CreateDirectory($"{Root}/Resources");
            var style = LoadOrCreate<UiStyle>($"{Root}/Resources/UiStyle.asset");
            if (style.ButtonUp == null) style.ButtonUp = UiFrame("butt1");
            if (style.ButtonDown == null) style.ButtonDown = UiFrame("butt");
            if (style.Font == null) style.Font = AssetDatabase.LoadAssetAtPath<Font>("Assets/Fonts/Mercha/Mercha.ttf");
            if (style.Clicks == null || style.Clicks.Length == 0)
                style.Clicks = new[] { 1, 2, 3 }.Select(i => AssetDatabase.LoadAssetAtPath<AudioClip>($"{Root}/Audio/SFX/click_soft_0{i}.wav")).Where(c => c != null).ToArray();
            const string ambient = Root + "/Audio/SFX/AMBIENT.mp3";
            if (style.Ambient == null) style.Ambient = AssetDatabase.LoadAssetAtPath<AudioClip>(ambient);
            // A long loop: streamed from disk instead of decompressed whole into memory.
            if (AssetImporter.GetAtPath(ambient) is AudioImporter importer && importer.defaultSampleSettings.loadType != AudioClipLoadType.Streaming)
            {
                var settings = importer.defaultSampleSettings;
                settings.loadType = AudioClipLoadType.Streaming;
                importer.defaultSampleSettings = settings;
                importer.SaveAndReimport();
            }
            EditorUtility.SetDirty(style);
        }

        static RectTransform MenuRect(Transform parent, string name, Vector2 position, Vector2 size)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            return rect;
        }

        /// A group of menu items; with art, framed like the buttons (the dim frame).
        static Transform MenuGroup(Transform parent, string name, Vector2 position, Vector2 size, Texture2D frameArt)
        {
            var rect = MenuRect(parent, name, position, size);
            if (frameArt != null) SetRefs(rect.gameObject.AddComponent<OrnateFrame>(), ("source", frameArt));
            return rect;
        }

        static Text MenuLabel(Transform parent, string name, string text, Font font, int size, Color color, Vector2 position, Vector2 box)
        {
            var label = MenuRect(parent, name, position, box).gameObject.AddComponent<Text>();
            label.text = text;
            label.font = font;
            label.fontSize = size;
            label.color = color;
            label.alignment = TextAnchor.MiddleCenter;
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            label.raycastTarget = false;
            return label;
        }

        static OrnateButton MenuButton(Transform parent, string name, string text, Font font, Vector2 position, Texture2D up, Texture2D down, float width = 560f)
        {
            var rect = MenuRect(parent, name, position, new Vector2(width, 150f));
            var frame = rect.gameObject.AddComponent<OrnateFrame>();
            SetRefs(frame, ("source", up));
            var label = MenuLabel(rect, "Label", text, font, 54, MenuText, new Vector2(0f, 4f), new Vector2(width, 100f));
            var button = rect.gameObject.AddComponent<OrnateButton>();
            button.transition = Selectable.Transition.None;
            SetRefs(button, ("frame", frame), ("upArt", up), ("downArt", down), ("label", label));
            return button;
        }

        static InputField MenuInput(Transform parent, string name, Font font, Vector2 position, InputField.ContentType type)
        {
            var go = DefaultControls.CreateInputField(new DefaultControls.Resources());
            go.name = name;
            var rect = go.GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchoredPosition = position;
            rect.sizeDelta = new Vector2(420f, 64f);
            go.GetComponent<Image>().color = new Color(0.07f, 0.03f, 0.04f, 0.95f);
            var field = go.GetComponent<InputField>();
            field.contentType = type;
            field.characterLimit = 15;
            foreach (var text in go.GetComponentsInChildren<Text>(true))
            {
                text.font = font;
                text.fontSize = 38;
                text.alignment = TextAnchor.MiddleLeft;
                text.color = text == field.textComponent ? MenuText : new Color(0.5f, 0.45f, 0.45f);
            }
            ((Text)field.placeholder).text = type == InputField.ContentType.IntegerNumber ? "7777" : "127.0.0.1";
            return field;
        }

        static Slider MenuSlider(Transform parent, string name, Vector2 position)
        {
            var go = DefaultControls.CreateSlider(new DefaultControls.Resources());
            go.name = name;
            var rect = go.GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchoredPosition = position;
            rect.sizeDelta = new Vector2(620f, 34f);
            foreach (var image in go.GetComponentsInChildren<Image>(true))
                image.color = image.name == "Background" ? new Color(0.07f, 0.03f, 0.04f, 0.95f)
                    : image.name == "Fill" ? new Color(0.62f, 0.05f, 0.08f)
                    : MenuText;
            var handle = go.transform.Find("Handle Slide Area/Handle") as RectTransform;
            if (handle != null) handle.sizeDelta = new Vector2(26f, 0f);
            var slider = go.GetComponent<Slider>();
            slider.value = 1f;
            return slider;
        }

        /// Enemies dropped straight into the scene (prefab instances) are network objects the session cannot
        /// respawn: each becomes a spawn point of its prefab on the floor right below it, same name.
        static void ReplacePlacedEnemies()
        {
            foreach (var enemy in Object.FindObjectsByType<Enemy>())
            {
                var source = PrefabUtility.GetCorrespondingObjectFromOriginalSource(enemy);
                if (source == null || source == enemy) continue;
                Vector3 at = enemy.transform.position;
                if (Physics.Raycast(at + Vector3.up * 0.5f, Vector3.down, out var hit, 10f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                    at = hit.point + Vector3.up * 0.05f;
                var point = new GameObject($"{enemy.gameObject.name}Spawn").AddComponent<ZombieSpawnPoint>();
                point.transform.SetParent(enemy.transform.parent, true);
                point.transform.position = at;
                point.Prefab = source;
                Debug.Log($"[Bonedead] Placed {enemy.gameObject.name} at {enemy.transform.position} -> spawn point {point.name} at {at}");
                Object.DestroyImmediate(PrefabUtility.GetOutermostPrefabInstanceRoot(enemy.gameObject));
            }
        }

        /// One witch spawn point in the main map, only if it has none yet (after that it is the team's to move):
        /// beside the first enemy spawn point there, on a spot where her body fits.
        static void PlaceWitchOnce(WitchAI witch)
        {
            var points = Object.FindObjectsByType<ZombieSpawnPoint>();
            foreach (var p in points) if (p.Prefab is WitchAI) return;
            var root = GameObject.Find("Enemies") ?? new GameObject("Enemies");
            Vector3 near = points.Length > 0 ? points[0].transform.position : GameObject.Find("SpawnPoint").transform.position + Vector3.forward * 6f;
            Physics.SyncTransforms();
            Vector3 at = near;
            foreach (var offset in new[] { new Vector3(2f, 0f, 2f), new Vector3(-2f, 0f, 2f), new Vector3(2f, 0f, -2f), new Vector3(-2f, 0f, -2f), new Vector3(0f, 0f, 3f), Vector3.zero })
            {
                Vector3 feet = near + offset;
                if (Physics.CheckCapsule(feet + Vector3.up * 0.45f, feet + Vector3.up * 1.45f, 0.35f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) continue;
                at = feet;
                break;
            }
            var point = new GameObject("WitchSpawn").AddComponent<ZombieSpawnPoint>();
            point.transform.SetParent(root.transform, true);
            point.transform.position = at;
            point.Prefab = witch;
            Debug.Log($"[Bonedead] Witch spawn point placed at {at} in the main map (move it where she should stand)");
        }

        /// The "GameTuning" scene object: sliders for enemy damage / detection and sword / fireball damage,
        /// starting from the current config values.
        static void CreateTuning()
        {
            ConnectTuning(new GameObject("GameTuning").AddComponent<GameTuning>(), fresh: true);
        }

        /// Links the tuning object to the config assets (also an existing one, for sliders added later);
        /// a fresh one starts from the current config values, an existing one keeps its slider values.
        static void ConnectTuning(GameTuning tuning, bool fresh)
        {
            var zombie = AssetDatabase.LoadAssetAtPath<ZombieConfig>($"{EnemiesFolder}/ZombieConfig.asset");
            var harpy = AssetDatabase.LoadAssetAtPath<HarpyConfig>($"{EnemiesFolder}/HarpyConfig.asset");
            var witch = AssetDatabase.LoadAssetAtPath<WitchConfig>($"{EnemiesFolder}/WitchConfig.asset");
            var sword = AssetDatabase.LoadAssetAtPath<ItemBehaviourConfig>($"{ItemsFolder}/SwordBehaviour.asset");
            var fireball = AssetDatabase.LoadAssetAtPath<SpellConfig>($"{ItemsFolder}/Spells/Fireball.asset");
            if (fresh)
            {
                tuning.ZombieDamage = zombie.AttackDamage;
                tuning.ZombieDetection = zombie.DetectionRadius;
                tuning.HarpyDamage = harpy.AttackDamage;
                tuning.HarpyDetection = harpy.DetectionRadius;
                tuning.SwordDamage = sword.MaxDamage;
                tuning.FireballDamage = fireball.BlastDamage;
            }
            var so = new SerializedObject(tuning);
            if (so.FindProperty("witch").objectReferenceValue == null) // the witch sliders are new: start from her config
            {
                tuning.WitchDamage = witch.Bolt.BlastDamage;
                tuning.WitchDetection = witch.DetectionRadius;
            }
            SetRefs(tuning, ("zombie", zombie), ("harpy", harpy), ("sword", sword), ("fireball", fireball), ("witch", witch));
            EditorUtility.SetDirty(tuning);
        }

        /// Network + session + input + HUD + hands canvas; the camera is created unless one is given.
        static void CreateRuntime(SharedBody bodyPrefab, Transform spawn, HandControlConfig handConfig, GameObject camGo)
        {
            // Networking + session + input + HUD
            var net = new GameObject("Network");
            var nm = net.AddComponent<NetworkManager>();
            var utp = net.AddComponent<UnityTransport>();
            utp.MaxConnectAttempts = 10;      // ~10 s before "Could not connect" for a wrong IP
            utp.DisconnectTimeoutMS = 10000;  // a crashed/frozen partner is dropped after ~10 s (default 30 s)
            nm.NetworkConfig.NetworkTransport = utp;
            nm.NetworkConfig.TickRate = 30;
            nm.NetworkConfig.ConnectionApproval = true;
            nm.NetworkConfig.EnableSceneManagement = false; // single fixed scene; the body is the only spawned object
            nm.NetworkConfig.PlayerPrefab = null;
            var prefabList = AssetDatabase.LoadAssetAtPath<NetworkPrefabsList>("Assets/DefaultNetworkPrefabs.asset");
            if (!nm.NetworkConfig.Prefabs.NetworkPrefabsLists.Contains(prefabList))
                nm.NetworkConfig.Prefabs.NetworkPrefabsLists.Add(prefabList);

            var session = net.AddComponent<SessionController>();
            var input = net.AddComponent<LocalInputReader>();
            var handInput = net.AddComponent<HandInputReader>();
            SetRefs(handInput, ("config", handConfig), ("movementInput", input));
            var hud = net.AddComponent<PrototypeHUD>();
            SetRefs(session, ("networkManager", nm), ("bodyPrefab", bodyPrefab), ("spawnPoint", spawn),
                ("bossPrefab", AssetDatabase.LoadAssetAtPath<BossAI>($"{EnemiesFolder}/Boss.prefab")),
                ("fogWallPrefab", AssetDatabase.LoadAssetAtPath<BossFogWall>($"{EnemiesFolder}/BossFogWall.prefab")));
            SetRefs(hud, ("session", session), ("input", input));
            // Arcane Barrier frame: the team's art in Assets/Sprites (read only here, never re-imported).
            SetRefs(net.AddComponent<BarrierVignette>(), ("frame", AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Sprites/MagicSheild.png")));
            SetRefs(net.AddComponent<InventoryUI>(), ("input", input), ("pocketFrame", UiFrame("butt")), ("weaponFrame", UiFrame("butt1")));
            net.AddComponent<DeathScreen>();
            net.AddComponent<LevelAmbient>();
            net.AddComponent<BossHealthBar>();
            CreateUiStyle();

            // The one camera + audio listener.
            if (camGo == null)
            {
                camGo = new GameObject("Main Camera") { tag = "MainCamera" };
                camGo.transform.SetPositionAndRotation(new Vector3(0f, 8f, -12f), Quaternion.Euler(30f, 20f, 0f));
                var cam = camGo.AddComponent<Camera>();
                cam.fieldOfView = 75f;
                cam.nearClipPlane = 0.05f;
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(0.05f, 0.05f, 0.08f);
            }
            if (camGo.GetComponent<AudioListener>() == null) camGo.AddComponent<AudioListener>();
            if (camGo.GetComponent<SharedCameraRig>() == null) camGo.AddComponent<SharedCameraRig>();
            CreateHandsCanvas(handInput);
        }

        /// Local Screen Space Overlay canvas with the two hand images (see HandsOverlay).
        static void CreateHandsCanvas(HandInputReader handInput)
        {
            var go = new GameObject("HandsCanvas");
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 1f; // hands scale with screen height; anchors keep them in the corners

            var root = new GameObject("Hands", typeof(RectTransform));
            root.transform.SetParent(go.transform, false);
            var rootRect = (RectTransform)root.transform;
            rootRect.anchorMin = Vector2.zero;
            rootRect.anchorMax = Vector2.one;
            rootRect.offsetMin = rootRect.offsetMax = Vector2.zero;

            var left = new GameObject("LeftHand", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            left.transform.SetParent(root.transform, false);
            var right = new GameObject("RightHand", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            right.transform.SetParent(root.transform, false);

            var leftItem = new GameObject("LeftItem", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            leftItem.transform.SetParent(left.transform, false);
            var rightItem = new GameObject("RightItem", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            rightItem.transform.SetParent(right.transform, false);

            var overlay = go.AddComponent<HandsOverlay>();
            overlay.LeftHandSprite = HandSprite("LeftHandSprite");
            overlay.LeftEmptyHand = CroppedHands("LeftHandRedPotion", "LeftHandBluePotion", "LefthandEmpty")[2];
            overlay.RightEmptyHand = CroppedHands("RighthandRedPotion", "RightHandBluePotion", "RightHandEmpty")[2];
            overlay.RightHandSprite = HandSprite("RightHandSprite");
            SetRefs(overlay, ("handsRoot", root), ("leftImage", left), ("rightImage", right), ("input", handInput),
                ("leftItemImage", leftItem), ("rightItemImage", rightItem));
            overlay.ApplyLayout();
            // Our thorn ring around the team's minimap (laid over it at run time; their objects stay as they are).
            go.AddComponent<MinimapRing>().Ring = ImportSprite("Assets/Bonedead/Art/UI/MinimapRing.png");

            // Teammate's HUD frame (Assets/Sprites, added by hand to the scene before): a vignette and an
            // ornate border, full screen, over the hands. Rebuilt here so regenerating the scene keeps it.
            foreach (var (name, path) in new[] { ("Botom", "Assets/Sprites/HUD_Down.png"), ("Front", "Assets/Sprites/HUD_UP.png") })
            {
                var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(path);
                if (sprite == null) continue;
                var frame = new GameObject(name, typeof(RectTransform), typeof(Image)).GetComponent<Image>();
                frame.transform.SetParent(go.transform, false);
                var rect = frame.rectTransform;
                rect.anchorMin = Vector2.zero;
                rect.anchorMax = Vector2.one;
                rect.offsetMin = rect.offsetMax = Vector2.zero;
                frame.sprite = sprite;
                frame.raycastTarget = false;
            }

            // HP / mana ring with the hero's face (team art in Assets/Sprites, read only), over the frame.
            var ring = new GameObject("HealthRing", typeof(RectTransform)).AddComponent<HealthRingHud>();
            ring.transform.SetParent(go.transform, false);
            Sprite Art(string path) => AssetDatabase.LoadAllAssetsAtPath(path).OfType<Sprite>().FirstOrDefault();
            SetRefs(ring, ("ring", Art("Assets/Bonedead/Art/UI/HPMANABAR_NEW.PNG")), ("faceFull", Art("Assets/Sprites/Faces/face_Full.png")),
                ("faceHalf", Art("Assets/Sprites/Faces/face_Half.png")), ("faceLow", Art("Assets/Sprites/Faces/face_SMALLHP.png")),
                ("faceHit", Art("Assets/Sprites/Faces/face_Hit.png")));
        }

        /// Imports Art/Hands/<name>.png as a transparent single sprite; null if the PNG is not there yet.
        static Sprite HandSprite(string name)
        {
            string path = $"{HandsFolder}/{name}.png";
            if (AssetImporter.GetAtPath(path) == null)
            {
                Debug.LogWarning($"[Bonedead] {path} not found: assign the hand sprite on HandsCanvas > HandsOverlay.");
                return null;
            }
            return ImportSprite(path);
        }

        // A sprite set in the asset by hand stays; an empty one or a whole-canvas picture of ours becomes the crop.
        static Sprite KeepOwn(Sprite current, Sprite crop) =>
            current == null || (current.name == crop.name && current != crop) ? crop : current;

        /// The potion and empty hand pictures are big canvases with the hand in the middle: sprites of just the hand
        /// (Art/Hands/Cropped/*.asset, the PNGs stay as they are). One crop for all pictures of a side, so swapping them does not move the hand.
        static Sprite[] CroppedHands(params string[] names) => CroppedHands(names.Length, names);

        /// Only the first `save` pictures get a cropped sprite; the rest just widen the crop (to line the hand up with them).
        static Sprite[] CroppedHands(int save, params string[] names)
        {
            var full = names.Select(HandSprite).ToArray();
            if (full.Any(f => f == null)) return full;
            Rect crop = default;
            for (int i = 0; i < names.Length; i++)
            {
                var r = OpaqueRect($"{HandsFolder}/{names[i]}.png", full[i].texture.width);
                crop = i == 0 ? r : Rect.MinMaxRect(Mathf.Min(crop.xMin, r.xMin), Mathf.Min(crop.yMin, r.yMin), Mathf.Max(crop.xMax, r.xMax), Mathf.Max(crop.yMax, r.yMax));
            }
            Directory.CreateDirectory($"{HandsFolder}/Cropped");
            var result = new Sprite[save];
            for (int i = 0; i < save; i++)
            {
                string path = $"{HandsFolder}/Cropped/{names[i]}.asset";
                result[i] = SaveSprite(Sprite.Create(full[i].texture, crop, new Vector2(0.5f, 0.5f), full[i].pixelsPerUnit), names[i], path);
            }
            return result;
        }

        // A sprite made in code, as an asset (updated in place, so references to it keep working).
        static Sprite SaveSprite(Sprite sprite, string name, string path)
        {
            sprite.name = name;
            var existing = AssetDatabase.LoadAssetAtPath<Sprite>(path);
            if (existing == null) { AssetDatabase.CreateAsset(sprite, path); return sprite; }
            EditorUtility.CopySerialized(sprite, existing);
            EditorUtility.SetDirty(existing);
            return existing;
        }

        /// A spell icon (Art/UI/Spells/<spell>.png) cut to its opaque part, so all icons line up by size.
        static Sprite CroppedIcon(string name)
        {
            string png = $"{Root}/Art/UI/Spells/{name}.png";
            if (!File.Exists(png)) return null;
            var full = ImportArt(png);
            Directory.CreateDirectory($"{Root}/Art/UI/Spells/Cropped");
            return SaveSprite(Sprite.Create(full.texture, OpaqueRect(png, full.texture.width), new Vector2(0.5f, 0.5f), full.pixelsPerUnit),
                name, $"{Root}/Art/UI/Spells/Cropped/{name}.asset");
        }

        /// The opaque part of a PNG, in the pixels of its imported texture (which may be scaled down to the max size).
        static Rect OpaqueRect(string path, int importedWidth)
        {
            var tex = new Texture2D(2, 2);
            tex.LoadImage(File.ReadAllBytes(path));
            var px = tex.GetPixels32();
            int w = tex.width, h = tex.height, x0 = w, x1 = 0, y0 = h, y1 = 0;
            for (int y = 0; y < h; y += 2)
            for (int x = 0; x < w; x += 2)
                if (px[y * w + x].a > 20) { x0 = Mathf.Min(x0, x); x1 = Mathf.Max(x1, x); y0 = Mathf.Min(y0, y); y1 = Mathf.Max(y1, y); }
            Object.DestroyImmediate(tex);
            float k = (float)importedWidth / w, pad = 6f;
            return Rect.MinMaxRect(Mathf.Max(0f, (x0 - pad) * k), Mathf.Max(0f, (y0 - pad) * k), Mathf.Min(w, x1 + 2 + pad) * k, Mathf.Min(h, y1 + 2 + pad) * k);
        }

        static Sprite ImportSprite(string path)
        {
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            if (importer.textureType != TextureImporterType.Sprite || importer.spriteImportMode != SpriteImportMode.Single ||
                !importer.alphaIsTransparency || importer.mipmapEnabled)
            {
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.alphaIsTransparency = true;
                importer.mipmapEnabled = false;
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }

        /// Hand-drawn item art: big source, shown small (slot icon, hand), so mipmapped and capped at 1024.
        static Sprite ImportArt(string path)
        {
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            if (importer.textureType != TextureImporterType.Sprite || importer.spriteImportMode != SpriteImportMode.Single ||
                !importer.alphaIsTransparency || !importer.mipmapEnabled || importer.maxTextureSize != 1024)
            {
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.alphaIsTransparency = true;
                importer.mipmapEnabled = true;
                importer.maxTextureSize = 1024;
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }

        /// World sprite with a fixed scale and pivot, so every frame of a set stands on the same spot.
        static Sprite ImportSprite(string path, float pixelsPerUnit, Vector2 pivot)
        {
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            var settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            if (importer.textureType != TextureImporterType.Sprite || importer.spriteImportMode != SpriteImportMode.Single ||
                !importer.alphaIsTransparency || importer.spritePixelsPerUnit != pixelsPerUnit ||
                settings.spriteAlignment != (int)SpriteAlignment.Custom || importer.spritePivot != pivot || importer.maxTextureSize != 2048)
            {
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.alphaIsTransparency = true;
                importer.mipmapEnabled = true; // seen from metres away: no shimmering
                importer.spritePixelsPerUnit = pixelsPerUnit;
                importer.maxTextureSize = 2048;
                importer.ReadTextureSettings(settings);
                settings.spriteAlignment = (int)SpriteAlignment.Custom;
                settings.spritePivot = pivot;
                settings.spriteMeshType = SpriteMeshType.FullRect;
                importer.SetTextureSettings(settings);
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }

        /// Test enemies: a zombie in the corridor (walk forward and it comes, over the stairs), one in the end room,
        /// and a harpy in the end room - harpies only go in big rooms, where they have room to circle and dive.
        static void PlaceZombies(ZombieAI prefab, HarpyAI harpy, WitchAI witch)
        {
            var root = new GameObject("Enemies").transform;
            foreach (var (name, pos, enemy) in new (string, Vector3, Enemy)[] {
                         ("ZombieSpawn_Corridor", new Vector3(0f, 0.05f, 11.5f), prefab),
                         ("ZombieSpawn_EndRoom", new Vector3(20f, 0.05f, 24f), prefab),
                         ("HarpySpawn_EndRoom", new Vector3(18f, 0.05f, 25f), harpy),
                         ("WitchSpawn_EndRoom", new Vector3(23f, 0.05f, 25f), witch) })
            {
                var point = new GameObject(name).AddComponent<ZombieSpawnPoint>();
                point.transform.SetParent(root, false);
                point.transform.position = pos;
                point.Prefab = enemy;
            }
        }

        /// Test items (spawned fresh by the server every session). Two straight ahead of the spawn point.
        static void PlaceItems()
        {
            var sword = AssetDatabase.LoadAssetAtPath<ItemDefinition>($"{ItemsFolder}/Sword.asset");
            var shield = AssetDatabase.LoadAssetAtPath<ItemDefinition>($"{ItemsFolder}/Shield.asset");
            var book = AssetDatabase.LoadAssetAtPath<ItemDefinition>($"{ItemsFolder}/Spellbook.asset");
            var healthPotion = AssetDatabase.LoadAssetAtPath<ItemDefinition>($"{ItemsFolder}/HealthPotion.asset");
            var manaPotion = AssetDatabase.LoadAssetAtPath<ItemDefinition>($"{ItemsFolder}/ManaPotion.asset");
            var root = new GameObject("Items").transform;
            void Put(ItemDefinition def, float x, float z)
            {
                var point = new GameObject($"ItemSpawn_{def.DisplayName}").AddComponent<ItemSpawnPoint>();
                point.transform.SetParent(root, false);
                point.transform.position = new Vector3(x, 1.1f, z);
                point.Item = def;
            }
            Put(sword, 0f, -0.7f); Put(shield, 0f, 0f);           // in view at spawn
            Put(book, 0.5f, -0.4f);                               // in view too, picked up third
            Put(healthPotion, -1.4f, -1.6f); Put(manaPotion, 1.4f, -1.6f); // beside the spawn: turn to pick them up
            Put(healthPotion, 0f, 6f); Put(manaPotion, 0.6f, 8f);          // on the way to the corridor
            Put(sword, 3f, -3f); Put(shield, -3f, -3f);          // start room corners
            Put(sword, -3f, 3f); Put(shield, 3f, 3f);
            Put(sword, 0f, 10f); Put(shield, 0f, 14f);           // corridor
        }

        static void BuildLevel(Materials m)
        {
            var level = new GameObject("TestLevel").transform;
            // Floor x[-20,40] z[-20,40] with a pit across the corridor at z[13,15].
            Slab(level, m.Floor, -20f, 40f, -20f, 13f, 0f);
            Slab(level, m.Floor, -20f, 40f, 15f, 40f, 0f);
            Slab(level, m.Floor, -20f, -1.5f, 13f, 15f, 0f);
            Slab(level, m.Floor, 1.5f, 40f, 13f, 15f, 0f);
            // Gravity / stairs test along the corridor (x[-1.5,1.5]): 4 steps up of 0.15 m, a platform, 4 steps down,
            // then a 2 m long, 0.5 m deep pit (wider than the body, so it really falls) with a 0.25 m step at its far side to climb out.
            for (int i = 0; i < 4; i++)
            {
                float top = 0.15f * (i + 1);
                Slab(level, m.Pillar, -1.5f, 1.5f, 6f + 0.4f * i, 6.4f + 0.4f * i, top);   // up
                Slab(level, m.Pillar, -1.5f, 1.5f, 10.2f - 0.4f * i, 10.6f - 0.4f * i, top); // down
            }
            Slab(level, m.Pillar, -1.5f, 1.5f, 7.6f, 9f, 0.6f);
            Slab(level, m.Floor, -1.5f, 1.5f, 13f, 14.6f, -0.5f);
            Slab(level, m.Floor, -1.5f, 1.5f, 14.6f, 15f, -0.25f);

            // Start room x[-4,4] z[-4,4] with an exit north
            WallX(level, m, -4f, 4f, -4f); WallZ(level, m, -4f, 4f, -4f); WallZ(level, m, -4f, 4f, 4f);
            WallX(level, m, -4f, -1.5f, 4f); WallX(level, m, 1.5f, 4f, 4f);
            // Straight corridor north, then a 90 degree turn east
            WallZ(level, m, 4f, 23f, -1.5f); WallZ(level, m, 4f, 20f, 1.5f);
            WallX(level, m, -1.5f, 16f, 23f); WallX(level, m, 1.5f, 16f, 20f);
            // End room x[16,24] z[17,26]
            WallZ(level, m, 17f, 20f, 16f); WallZ(level, m, 23f, 26f, 16f);
            WallX(level, m, 16f, 24f, 17f); WallX(level, m, 16f, 24f, 26f); WallZ(level, m, 17f, 26f, 24f);

            foreach (var p in new[] { new Vector2(-2.5f, -1.5f), new Vector2(2.5f, -1.5f), new Vector2(-2.5f, 2f), new Vector2(2.5f, 2f),
                                      new Vector2(19f, 19.5f), new Vector2(21f, 23.5f), new Vector2(22f, 20f) })
                Box("Pillar", level, new Vector3(p.x, 1.5f, p.y), new Vector3(0.6f, 3f, 0.6f), m.Pillar, true);

            // Orientation marks (no colliders)
            for (float z = 12f; z <= 16f; z += 4f)
                Box("Mark", level, new Vector3(0f, 0.01f, z), new Vector3(2.4f, 0.02f, 0.15f), m.Mark, false);
            Box("TurnMark", level, new Vector3(4f, 0.01f, 21.5f), new Vector3(4f, 0.02f, 0.3f), m.Turn, false);
            Box("Goal", level, new Vector3(21f, 0.01f, 21.5f), new Vector3(1.5f, 0.02f, 1.5f), m.Goal, false);
        }

        static void WallX(Transform parent, Materials m, float x1, float x2, float z) =>
            Box("Wall", parent, new Vector3((x1 + x2) / 2f, 1.5f, z), new Vector3(x2 - x1 + 0.3f, 3f, 0.3f), m.Wall, true);

        static void WallZ(Transform parent, Materials m, float z1, float z2, float x) =>
            Box("Wall", parent, new Vector3(x, 1.5f, (z1 + z2) / 2f), new Vector3(0.3f, 3f, z2 - z1 + 0.3f), m.Wall, true);

        /// A 1 m thick floor piece covering x[x1,x2] z[z1,z2] whose top is at `top`.
        static void Slab(Transform parent, Material mat, float x1, float x2, float z1, float z2, float top) =>
            Box("Floor", parent, new Vector3((x1 + x2) / 2f, top - 0.5f, (z1 + z2) / 2f), new Vector3(x2 - x1, 1f, z2 - z1), mat, true);

        static void Box(string name, Transform parent, Vector3 pos, Vector3 size, Material mat, bool collider)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = size;
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
            if (!collider) Object.DestroyImmediate(go.GetComponent<Collider>());
        }

        static void SetRefs(Object target, params (string name, Object value)[] refs)
        {
            var so = new SerializedObject(target);
            foreach (var (name, value) in refs) so.FindProperty(name).objectReferenceValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        static void ConfigurePlayer()
        {
            PlayerSettings.runInBackground = true;
            PlayerSettings.visibleInBackground = true;
            PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
            PlayerSettings.defaultScreenWidth = 1280;
            PlayerSettings.defaultScreenHeight = 720;
            PlayerSettings.resizableWindow = true;
            PlayerSettings.forceSingleInstance = false;
        }

        /// Game feel values; on creation one empty sound slot per cue, ready for clips.
        static FeelConfig CreateFeelConfig()
        {
            var feel = LoadOrCreate<FeelConfig>("Assets/Bonedead/FeelConfig.asset");
            if (feel.DeathTitleFont == null) feel.DeathTitleFont = AssetDatabase.LoadAssetAtPath<Font>("Assets/Fonts/Nemo Nightmares.ttf");
            if (feel.DeathTextFont == null) feel.DeathTextFont = AssetDatabase.LoadAssetAtPath<Font>("Assets/Fonts/Mercha/Mercha.ttf");
            // One slot per cue (new cues are appended), and empty slots get the clips named for them in Audio/SFX.
            var sounds = new System.Collections.Generic.List<SfxEntry>(feel.Sounds ?? new SfxEntry[0]);
            foreach (FeelCue cue in System.Enum.GetValues(typeof(FeelCue)))
            {
                var entry = sounds.Find(e => e.Cue == cue);
                if (entry == null)
                {
                    entry = new SfxEntry { Cue = cue };
                    entry.AtListener = cue == FeelCue.ComboKey || cue == FeelCue.ComboFail || cue == FeelCue.ComboDone ||
                                       cue == FeelCue.SwordSwing || cue == FeelCue.PlayerHurt || cue == FeelCue.PotionDrink || cue == FeelCue.Pickup;
                    sounds.Add(entry);
                }
                if (entry.Clips == null || entry.Clips.Length == 0) entry.Clips = SfxFor(cue);
            }
            feel.Sounds = sounds.ToArray();
            EditorUtility.SetDirty(feel);
            return feel;
        }

        const string SfxFolder = "Assets/Bonedead/Audio/SFX";

        // Which files (by name start) a cue plays; one of them at random each time.
        static AudioClip[] SfxFor(FeelCue cue)
        {
            string prefix = cue switch
            {
                FeelCue.Footstep => "Footstep",
                FeelCue.SwordSwing => "sword_swing",
                FeelCue.SwordHit => "punch",
                FeelCue.PlayerHurt => "GGDamage",
                FeelCue.FireballBurst => "FireExplosion",
                FeelCue.ShieldBlock => "sword_hit_shield",
                FeelCue.FireballCast => "fireball",
                FeelCue.HealCast => "heal",
                FeelCue.BarrierCast => "ice_spell",
                FeelCue.PotionDrink => "potion_drink",
                FeelCue.ComboKey => "click_soft",
                FeelCue.Pickup => "click_soft",
                FeelCue.ComboFail => "error",
                FeelCue.ComboDone => "confirm",
                FeelCue.ZombieWindup => "",  // growls: matched below
                FeelCue.HarpyIdle => "harpy", // harpy1..3, not HarpyDive (excluded below)
                FeelCue.HarpyDive => "HarpyDive",
                _ => null,
            };
            if (prefix == null || !Directory.Exists(SfxFolder)) return new AudioClip[0];
            var clips = new System.Collections.Generic.List<AudioClip>();
            foreach (var file in Directory.GetFiles(SfxFolder))
            {
                string name = Path.GetFileName(file);
                if (name.EndsWith(".meta")) continue;
                bool match = prefix.Length > 0 ? name.StartsWith(prefix, System.StringComparison.OrdinalIgnoreCase) : name.Contains("zombie-growl");
                if (cue == FeelCue.HarpyIdle && name.Contains("Dive")) match = false;
                var clip = match ? AssetDatabase.LoadAssetAtPath<AudioClip>($"{SfxFolder}/{name}") : null;
                if (clip != null) clips.Add(clip);
            }
            return clips.ToArray();
        }

        static T LoadOrCreate<T>(string path) where T : ScriptableObject => LoadOrCreate<T>(path, out _);

        static T LoadOrCreate<T>(string path, out bool created) where T : ScriptableObject
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            created = asset == null;
            if (asset != null) return asset;
            AssetDatabase.CreateAsset(ScriptableObject.CreateInstance<T>(), path);
            return AssetDatabase.LoadAssetAtPath<T>(path); // reload: the in-memory instance can go stale after later imports
        }

        /// Unlit materials: the project uses the URP 2D Renderer, which does not light 3D Lit meshes.
        class Materials
        {
            public readonly Material Floor, Wall, Pillar, Mark, Turn, Goal;

            public Materials()
            {
                var checker = CheckerTexture();
                Floor = Mat("Floor", new Color(0.45f, 0.42f, 0.38f), checker, new Vector2(30f, 30f));
                Wall = Mat("Wall", new Color(0.35f, 0.38f, 0.45f), checker, new Vector2(4f, 2f));
                Pillar = Mat("Pillar", new Color(0.55f, 0.3f, 0.25f));
                Mark = Mat("Mark", new Color(0.9f, 0.9f, 0.9f));
                Turn = Mat("Turn", new Color(0.95f, 0.8f, 0.2f));
                Goal = Mat("Goal", new Color(0.2f, 0.85f, 0.35f));
            }

            static Material Mat(string name, Color color, Texture2D tex = null, Vector2 tiling = default)
            {
                string path = $"{Root}/Generated/{name}.mat";
                var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (mat == null)
                {
                    mat = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
                    AssetDatabase.CreateAsset(mat, path);
                }
                mat.SetColor("_BaseColor", color);
                if (tex != null)
                {
                    mat.mainTexture = tex;
                    mat.mainTextureScale = tiling;
                }
                EditorUtility.SetDirty(mat);
                return mat;
            }

            static Texture2D CheckerTexture()
            {
                string path = $"{Root}/Generated/Checker.png";
                if (!File.Exists(path))
                {
                    var tex = new Texture2D(64, 64);
                    for (int y = 0; y < 64; y++)
                        for (int x = 0; x < 64; x++)
                            tex.SetPixel(x, y, ((x / 32) + (y / 32)) % 2 == 0 ? Color.white : new Color(0.75f, 0.75f, 0.75f));
                    File.WriteAllBytes(path, tex.EncodeToPNG());
                    Object.DestroyImmediate(tex);
                    AssetDatabase.ImportAsset(path);
                    var importer = (TextureImporter)AssetImporter.GetAtPath(path);
                    importer.textureType = TextureImporterType.Default; // 2D template defaults to Sprite
                    importer.filterMode = FilterMode.Point;
                    importer.wrapMode = TextureWrapMode.Repeat;
                    importer.SaveAndReimport();
                }
                return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            }
        }
    }
}
