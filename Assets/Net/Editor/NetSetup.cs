using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using FishNet.Component.Spawning;
using FishNet.Component.Transforming;
using FishNet.Managing;
using FishNet.Managing.Object;
using FishNet.Managing.Transporting;
using FishNet.Object;
using FishNet.Transporting.Tugboat;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace Net
{
    // Generates the network test scene and player prefab, builds the test player.
    // Batch: Unity.exe -batchmode -projectPath . -executeMethod Net.NetSetup.BuildPlayer -logFile net-build.log
    public static class NetSetup
    {
        public const string ScenePath = "Assets/Net/NetTest.unity";
        public const string PlayerPath = "Assets/Net/NetPlayer.prefab";
        const string MaterialFolder = "Assets/Net/Materials";
        public const string BuildPath = "Builds/NetTest/NetTest.exe";

        static readonly Vector3[] SpawnPoints = {new(-3, .05f, -8), new(-1, .05f, -8), new(1, .05f, -8), new(3, .05f, -8)};

        public static Material Paint(string name, string hex, bool unlit = false)
        {
            string path = MaterialFolder + "/" + name + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!material)
            {
                material = new Material(Shader.Find(unlit ? "Universal Render Pipeline/Unlit" : "Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(material, path);
            }
            ColorUtility.TryParseHtmlString("#" + hex, out var color);
            material.SetColor("_BaseColor", color);
            EditorUtility.SetDirty(material);
            return material;
        }

        public static GameObject Block(string name, Transform parent, Vector3 at, Vector3 scale, Material material, bool collider = true)
        {
            var obj = GameObject.CreatePrimitive(PrimitiveType.Cube);
            obj.name = name;
            obj.transform.SetParent(parent, false);
            obj.transform.localPosition = at;
            obj.transform.localScale = scale;
            obj.GetComponent<Renderer>().sharedMaterial = material;
            if (!collider) Object.DestroyImmediate(obj.GetComponent<Collider>());
            return obj;
        }

        public static GameObject CreatePlayerPrefab()
        {
            var root = new GameObject("NetPlayer");
            var body = root.AddComponent<CharacterController>();
            body.height = 1.78f;
            body.center = Vector3.up * .89f;
            body.radius = .3f;
            body.stepOffset = .35f;
            body.slopeLimit = 50;
            body.skinWidth = .03f;
            root.AddComponent<NetworkObject>();
            var nt = root.AddComponent<NetworkTransform>();
            nt.SetSynchronizeScale(false);
            var player = root.AddComponent<PlayerNet>();
            player.controls = AssetDatabase.LoadAssetAtPath<InputActionAsset>("Assets/InputSystem_Actions.inputactions");
            var so = new SerializedObject(player);
            so.FindProperty("bodyShader").objectReferenceValue = Shader.Find("Route/Night");
            so.ApplyModifiedPropertiesWithoutUndo();
            root.AddComponent<Interactor>();
            root.AddComponent<Carrier>();
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, PlayerPath);
            Object.DestroyImmediate(root);
            return prefab;
        }

        public struct PropSpec
        {
            public string Name, Label, Material;
            public PrimitiveType Shape;
            public Vector3 Size;
            public float Mass;
            public bool Soft;
        }

        public static readonly PropSpec[] Props =
        {
            new() {Name = "Pillow", Label = "подушку", Material = "Pillow", Shape = PrimitiveType.Cube, Size = new(.6f, .16f, .4f), Mass = .8f, Soft = true},
            new() {Name = "Bottle", Label = "бутылку", Material = "Glass", Shape = PrimitiveType.Cylinder, Size = new(.08f, .13f, .08f), Mass = .4f},
            new() {Name = "Crate", Label = "ящик", Material = "Wood", Shape = PrimitiveType.Cube, Size = new(.55f, .45f, .55f), Mass = 9},
            new() {Name = "Jerrycan", Label = "канистру", Material = "Red", Shape = PrimitiveType.Cube, Size = new(.36f, .45f, .18f), Mass = 5},
            new() {Name = "Television", Label = "телевизор", Material = "Dark", Shape = PrimitiveType.Cube, Size = new(.7f, .5f, .45f), Mass = 22},
            new() {Name = "Safe", Label = "сейф", Material = "Steel", Shape = PrimitiveType.Cube, Size = new(.6f, .7f, .6f), Mass = 80},
            new() {Name = "Can", Label = "банку", Material = "Red", Shape = PrimitiveType.Cylinder, Size = new(.066f, .06f, .066f), Mass = .35f},
            new() {Name = "Sandwich", Label = "бутерброд", Material = "Bread", Shape = PrimitiveType.Cube, Size = new(.14f, .05f, .1f), Mass = .25f},
            // Spawned by the prologue director, never placed in the scene.
            new() {Name = "Suitcase", Label = "чемодан", Material = "Steel", Shape = PrimitiveType.Cube, Size = new(.5f, .14f, .36f), Mass = 7},
        };

        static readonly Vector3 FridgeAt = new(12, 0, -4);
        const float FridgeYaw = -90;

        static readonly (string prop, Vector3 at, float yaw)[] PropPlacement =
        {
            ("Bottle", new(5.2f, .94f, -2), 0), ("Pillow", new(3.5f, .1f, -4), 0), ("Pillow", new(5.9f, .89f, -2), 15),
            ("Crate", new(4.5f, .25f, 1), 0), ("Crate", new(-8, .25f, -3), 0), ("Jerrycan", new(6.5f, .25f, 1), 0),
            ("Television", new(5, .27f, 3.5f), 0), ("Safe", new(7.2f, .37f, 3.5f), 0),
            ("Can", FridgeAt + new Vector3(0, 1.08f, -.1f), 0), ("Sandwich", FridgeAt + new Vector3(0, .55f, 0), 0),
        };

        public static NetDoor CreateDoor(string name, Transform parent, Vector3 hingeAt, float yaw, Vector3 leafSize, int leafSide,
            Material material, string label, float openAngle, int oneWay, bool locked)
        {
            var root = new GameObject(name);
            root.transform.SetParent(parent, false);
            root.transform.localPosition = hingeAt;
            root.transform.localRotation = Quaternion.Euler(0, yaw, 0);
            root.AddComponent<NetworkObject>();
            var pivot = new GameObject("Hinge");
            pivot.transform.SetParent(root.transform, false);
            var body = pivot.AddComponent<Rigidbody>();
            body.isKinematic = true;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            var leaf = Block("Leaf", pivot.transform, new Vector3(leafSide * leafSize.x * .5f, leafSize.y * .5f, 0), leafSize, material);
            var knob = Block("Knob", pivot.transform, new Vector3(leafSide * (leafSize.x - .08f), leafSize.y * .48f, 0),
                new Vector3(.03f, .12f, leafSize.z + .06f), Paint("Steel", "6B7178"), false);
            knob.name = "Handle";
            var door = root.AddComponent<NetDoor>();
            door.hinge = body;
            door.leaf = leaf.GetComponent<BoxCollider>();
            door.label = label;
            door.openAngle = openAngle;
            door.oneWay = oneWay;
            door.startLocked = locked;
            return door;
        }

        // Hollow fridge: shell, two shelves, interior light, one-way door hinged on its right edge; the door side faces local +Z.
        public static NetDoor CreateFridge(Transform parent, Vector3 at, float yaw)
        {
            var white = Paint("Enamel", "E4E6E2");
            var fridge = new GameObject("Fridge").transform;
            fridge.SetParent(parent, false);
            fridge.SetPositionAndRotation(at, Quaternion.Euler(0, yaw, 0));
            Block("Back", fridge, new Vector3(0, .9f, -.33f), new Vector3(.7f, 1.8f, .04f), white);
            Block("Side", fridge, new Vector3(-.33f, .9f, 0), new Vector3(.04f, 1.8f, .7f), white);
            Block("Side", fridge, new Vector3(.33f, .9f, 0), new Vector3(.04f, 1.8f, .7f), white);
            Block("Top", fridge, new Vector3(0, 1.78f, 0), new Vector3(.7f, .04f, .7f), white);
            Block("Bottom", fridge, new Vector3(0, .03f, 0), new Vector3(.7f, .06f, .7f), white);
            Block("Shelf", fridge, new Vector3(0, .5f, -.02f), new Vector3(.62f, .02f, .62f), Paint("Glass", "4E7A55"));
            Block("Shelf", fridge, new Vector3(0, 1f, -.02f), new Vector3(.62f, .02f, .62f), Paint("Glass", "4E7A55"));
            var inside = new GameObject("FridgeLight").AddComponent<Light>();
            inside.transform.SetParent(fridge, false);
            inside.transform.localPosition = new Vector3(0, 1.55f, 0);
            inside.type = LightType.Point;
            inside.range = 1.8f;
            inside.intensity = 1.6f;
            inside.color = new Color(.85f, .93f, 1f);
            inside.enabled = false;
            var door = CreateDoor("FridgeDoor", fridge, new Vector3(.35f, .01f, .375f), 0, new Vector3(.7f, 1.78f, .05f), -1, white,
                "холодильник", 110, 1, false);
            door.openLight = inside;
            return door;
        }

        // Can and sandwich on the fridge shelves, offsets in the fridge's own frame.
        public static readonly (string prop, Vector3 local)[] FridgeFood = {("Can", new(-.1f, 1.08f, 0)), ("Sandwich", new(0, .55f, 0))};

        // NetworkManager with Tugboat, player spawner and session menu.
        public static NetSession CreateNetwork(GameObject playerPrefab, IEnumerable<(Vector3 at, float yaw)> spawnPoints, Camera lobby, bool builtInMenu)
        {
            var spawns = new List<Transform>();
            int i = 0;
            foreach (var (at, yaw) in spawnPoints)
            {
                var point = new GameObject("Spawn " + ++i).transform;
                point.SetPositionAndRotation(at, Quaternion.Euler(0, yaw, 0));
                spawns.Add(point);
            }
            var net = new GameObject("NetworkManager");
            var manager = net.AddComponent<NetworkManager>();
            manager.SpawnablePrefabs = AssetDatabase.LoadAssetAtPath<DefaultPrefabObjects>("Assets/DefaultPrefabObjects.asset");
            net.AddComponent<TransportManager>().Transport = net.AddComponent<Tugboat>();
            var spawner = net.AddComponent<PlayerSpawner>();
            spawner.SetPlayerPrefab(playerPrefab.GetComponent<NetworkObject>());
            spawner.Spawns = spawns.ToArray();
            var session = net.AddComponent<NetSession>();
            session.manager = manager;
            session.lobbyCamera = lobby;
            session.builtInMenu = builtInMenu;
            return session;
        }

        static GameObject CreatePropPrefab(PropSpec spec, Material material)
        {
            var root = GameObject.CreatePrimitive(spec.Shape);
            root.name = spec.Name;
            if (spec.Shape == PrimitiveType.Cylinder)
            {
                // A capsule collider makes upright cans and bottles roll off shelves.
                Object.DestroyImmediate(root.GetComponent<Collider>());
                root.AddComponent<BoxCollider>().size = new Vector3(1, 2, 1);
            }
            root.transform.localScale = spec.Size;
            root.GetComponent<Renderer>().sharedMaterial = material;
            if (spec.Soft)
            {
                const string path = MaterialFolder + "/Soft.physicMaterial";
                var soft = AssetDatabase.LoadAssetAtPath<PhysicsMaterial>(path);
                if (!soft)
                {
                    soft = new PhysicsMaterial("Soft") {dynamicFriction = .9f, staticFriction = .9f, bounciness = 0,
                        frictionCombine = PhysicsMaterialCombine.Maximum, bounceCombine = PhysicsMaterialCombine.Minimum};
                    AssetDatabase.CreateAsset(soft, path);
                }
                root.GetComponent<Collider>().sharedMaterial = soft;
            }
            var body = root.AddComponent<Rigidbody>();
            body.mass = spec.Mass;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = spec.Mass < 6 ? CollisionDetectionMode.ContinuousDynamic : CollisionDetectionMode.Continuous;
            var nob = root.AddComponent<NetworkObject>();
            var nobSettings = new SerializedObject(nob);
            nobSettings.FindProperty("_preventDespawnOnDisconnect").boolValue = true;
            nobSettings.ApplyModifiedPropertiesWithoutUndo();
            var nt = root.AddComponent<NetworkTransform>();
            nt.SetSynchronizeScale(false);
            var ntSettings = new SerializedObject(nt);
            ntSettings.FindProperty("_componentConfiguration").enumValueIndex = (int)NetworkTransform.ComponentConfigurationType.Rigidbody;
            ntSettings.ApplyModifiedPropertiesWithoutUndo();
            root.AddComponent<Grabbable>().label = spec.Label;
            Directory.CreateDirectory("Assets/Net/Props");
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, "Assets/Net/Props/" + spec.Name + ".prefab");
            Object.DestroyImmediate(root);
            return prefab;
        }

        // FishNet's own full rebuild of DefaultPrefabObjects (same as its Rebuild Default Prefabs menu).
        public static void RebuildPrefabCollection()
        {
            var generator = typeof(NetworkObject).Assembly.GetType("FishNet.Editing.PrefabCollectionGenerator.Generator");
            var method = generator?.GetMethod("GenerateFull", BindingFlags.Public | BindingFlags.Static);
            if (method == null) throw new System.Exception("FishNet Generator.GenerateFull not found");
            method.Invoke(null, new object[] {null, true, true});
        }

        // Overwriting a prefab resets its serialized AssetPathHash, so generated prefabs are recreated from scratch.
        static void DeleteGenerated()
        {
            AssetDatabase.DeleteAsset(PlayerPath);
            AssetDatabase.DeleteAsset("Assets/Net/Props");
        }

        public static void AssignSceneIds(Scene scene)
        {
            var method = typeof(NetworkObject).GetMethod("CreateSceneId", BindingFlags.NonPublic | BindingFlags.Static, null,
                new[] {typeof(Scene), typeof(bool), typeof(int).MakeByRefType()}, null);
            if (method == null) throw new System.Exception("FishNet NetworkObject.CreateSceneId(Scene,bool,out int) not found");
            method.Invoke(null, new object[] {scene, true, 0});
        }

        [MenuItem("Game/Net/Rebuild Net Test")]
        public static void Create()
        {
            Directory.CreateDirectory(MaterialFolder);
            AssetDatabase.Refresh();
            DeleteGenerated();
            var prefab = CreatePlayerPrefab();

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(.22f, .24f, .3f);

            var sun = new GameObject("Dusk").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(1f, .72f, .52f);
            sun.intensity = .9f;
            sun.shadows = LightShadows.Soft;
            sun.transform.rotation = Quaternion.Euler(28, -35, 0);

            var lobby = new GameObject("LobbyCamera").AddComponent<Camera>();
            lobby.transform.SetPositionAndRotation(new Vector3(0, 7, -20), Quaternion.Euler(22, 0, 0));
            lobby.fieldOfView = 60;
            lobby.clearFlags = CameraClearFlags.SolidColor;
            lobby.backgroundColor = new Color32(14, 18, 28, 255);

            var world = new GameObject("World").transform;
            var ground = Paint("Ground", "3B4A3A");
            var wood = Paint("Wood", "8A6A4A");
            var plaster = Paint("Plaster", "C9C2B4");
            Block("Floor", world, new Vector3(0, -.25f, 0), new Vector3(40, .5f, 40), ground);
            foreach (int s in new[] {-1, 1})
            {
                Block("Fence", world, new Vector3(20.1f * s, .6f, 0), new Vector3(.2f, 1.2f, 40), wood);
                Block("Fence", world, new Vector3(0, .6f, 20.1f * s), new Vector3(40, 1.2f, .2f), wood);
            }
            Block("Crate", world, new Vector3(-10, .5f, 2), Vector3.one, wood);
            Block("Crate", world, new Vector3(-11.2f, .5f, 2.3f), Vector3.one, wood);
            Block("Crate", world, new Vector3(-10.6f, 1.5f, 2.1f), Vector3.one, wood);
            var ramp = Block("Ramp", world, new Vector3(-12, .9f, 10), new Vector3(3, .2f, 6), wood);
            ramp.transform.localRotation = Quaternion.Euler(-18, 0, 0);
            Block("Deck", world, new Vector3(-12, 1.75f, 15), new Vector3(3, .2f, 4), wood);
            Block("Beam", world, new Vector3(-12, 1.4f, 4), new Vector3(3, .2f, .4f), wood);
            Block("Wall", world, new Vector3(8.15f, 1.25f, -12), new Vector3(.1f, 2.5f, 4), plaster);

            var switchRoot = new GameObject("LampSwitch");
            switchRoot.transform.SetPositionAndRotation(new Vector3(8.05f, 0, -12), Quaternion.Euler(0, -90, 0));
            switchRoot.AddComponent<NetworkObject>();
            var control = switchRoot.AddComponent<NetSwitch>();
            Block("Plate", switchRoot.transform, new Vector3(0, 1.3f, 0), new Vector3(.3f, .4f, .08f), Paint("Switch", "E8E2D0"));
            var lamp = new GameObject("Lamp").AddComponent<Light>();
            lamp.transform.SetParent(switchRoot.transform, false);
            lamp.transform.localPosition = new Vector3(0, 2.9f, 3);
            lamp.type = LightType.Point;
            lamp.range = 9;
            lamp.intensity = 4;
            lamp.color = new Color(1f, .85f, .6f);
            lamp.shadows = LightShadows.Soft;
            var bulb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            bulb.name = "Bulb";
            Object.DestroyImmediate(bulb.GetComponent<Collider>());
            bulb.transform.SetParent(lamp.transform, false);
            bulb.transform.localScale = Vector3.one * .25f;
            control.lamp = lamp;
            control.bulb = bulb.GetComponent<Renderer>();
            control.litMaterial = Paint("BulbLit", "FFE2A8", true);
            control.darkMaterial = Paint("BulbDark", "3A3833", true);
            bulb.GetComponent<Renderer>().sharedMaterial = control.darkMaterial;
            lamp.enabled = false;

            Block("Table", world, new Vector3(5.5f, .4f, -2), new Vector3(1.6f, .8f, .8f), wood);

            // Doorway wall at z = 12 with a free door (x 9.5..10.5) and a locked one (x 13.5..14.5).
            var doorPaint = Paint("Door", "6E5640");
            Block("Wall", world, new Vector3(6.75f, 1.2f, 12), new Vector3(5.5f, 2.4f, .15f), plaster);
            Block("Wall", world, new Vector3(12, 1.2f, 12), new Vector3(3, 2.4f, .15f), plaster);
            Block("Wall", world, new Vector3(15.25f, 1.2f, 12), new Vector3(1.5f, 2.4f, .15f), plaster);
            Block("Lintel", world, new Vector3(10, 2.225f, 12), new Vector3(1, .35f, .15f), plaster);
            Block("Lintel", world, new Vector3(14, 2.225f, 12), new Vector3(1, .35f, .15f), plaster);
            var doors = new GameObject("Doors").transform;
            CreateDoor("Door", doors, new Vector3(9.51f, 0, 12), 0, new Vector3(.97f, 2.04f, .05f), 1, doorPaint, "дверь", 100, 0, false);
            CreateDoor("LockedDoor", doors, new Vector3(13.51f, 0, 12), 0, new Vector3(.97f, 2.04f, .05f), 1, doorPaint, "дверь", 100, 0, true);

            CreateFridge(null, FridgeAt, FridgeYaw);
            var paints = new Dictionary<string, Material>
            {
                ["Pillow"] = Paint("Pillow", "B9C4D8"), ["Glass"] = Paint("Glass", "4E7A55"), ["Wood"] = wood,
                ["Red"] = Paint("Red", "A3322A"), ["Bread"] = Paint("Bread", "D9B27A"), ["Dark"] = Paint("Dark", "26272B"), ["Steel"] = Paint("Steel", "6B7178"),
            };
            var propPrefabs = Props.ToDictionary(p => p.Name, p => CreatePropPrefab(p, paints[p.Material]));
            var props = new GameObject("Props").transform;
            foreach (var (prop, at, yaw) in PropPlacement)
            {
                var instance = (GameObject)PrefabUtility.InstantiatePrefab(propPrefabs[prop], scene);
                instance.transform.SetParent(props, true);
                instance.transform.SetPositionAndRotation(at, Quaternion.Euler(0, yaw, 0));
            }

            Prologue.PrologueSetup.Build(Prologue.PrologueSite.TestScene(null), propPrefabs["Suitcase"].GetComponent<NetworkObject>(), paints["Dark"],
                Paint("IndicatorLit", "FF6A3D", true), control.darkMaterial);

            CreateNetwork(prefab, SpawnPoints.Select(p => (p, 0f)), lobby, true);

            RebuildPrefabCollection();
            EditorSceneManager.SaveScene(scene, ScenePath);
            AssignSceneIds(scene);
            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.SaveAssets();
            Verify();
        }

        [MenuItem("Game/Net/Verify Net Test")]
        public static void Verify()
        {
            var scene = SceneManager.GetActiveScene().path == ScenePath ? SceneManager.GetActiveScene() : EditorSceneManager.OpenScene(ScenePath);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPath);
            var problems = new List<string>();
            if (!prefab || !prefab.GetComponent<NetworkObject>() || !prefab.GetComponent<PlayerNet>() || !prefab.GetComponent<NetworkTransform>())
                problems.Add("player prefab incomplete");
            else if (!Shader.Find("Route/Night")) problems.Add("Route/Night shader missing");
            var collection = AssetDatabase.LoadAssetAtPath<DefaultPrefabObjects>("Assets/DefaultPrefabObjects.asset");
            bool registered = false;
            for (int i = 0; collection && i < collection.GetObjectCount(); i++)
                registered |= collection.GetObject(true, i) == prefab?.GetComponent<NetworkObject>();
            if (!registered) problems.Add("player prefab not in DefaultPrefabObjects");
            var hashes = new HashSet<ulong>();
            for (int i = 0; collection && i < collection.GetObjectCount(); i++)
            {
                var nob = collection.GetObject(true, i);
                if (!nob || nob.AssetPathHash == 0 || !hashes.Add(nob.AssetPathHash)) problems.Add($"prefab collection entry {i} hash");
            }
            var sceneObjects = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<NetworkObject>(true)).ToList();
            foreach (var nob in sceneObjects)
                if (!nob.IsSceneObject) problems.Add(nob.name + " has no SceneId");
            var spawner = Object.FindAnyObjectByType<PlayerSpawner>();
            if (!spawner || spawner.Spawns.Length != 4) problems.Add("spawner incomplete");
            var grabbables = sceneObjects.Select(n => n.GetComponent<Grabbable>()).Where(g => g).ToList();
            if (grabbables.Count != PropPlacement.Length) problems.Add($"grabbables {grabbables.Count}");
            foreach (var g in grabbables)
            {
                var nt = new SerializedObject(g.GetComponent<NetworkTransform>());
                if (nt.FindProperty("_componentConfiguration").enumValueIndex != (int)NetworkTransform.ComponentConfigurationType.Rigidbody
                    || !nt.FindProperty("_clientAuthoritative").boolValue) problems.Add(g.name + " transform config");
                if (!new SerializedObject(g.GetComponent<NetworkObject>()).FindProperty("_preventDespawnOnDisconnect").boolValue)
                    problems.Add(g.name + " despawns with owner");
            }
            if (!prefab.GetComponent<Carrier>()) problems.Add("player has no Carrier");
            var doors = sceneObjects.Select(n => n.GetComponent<NetDoor>()).Where(d => d).ToList();
            if (doors.Count != 3) problems.Add($"doors {doors.Count}");
            foreach (var d in doors)
                if (!d.hinge || !d.hinge.isKinematic || !d.leaf || d.leaf.transform.parent != d.hinge.transform) problems.Add(d.name + " hinge setup");
            var registeredPrefabs = new List<NetworkObject>();
            for (int i = 0; collection && i < collection.GetObjectCount(); i++) registeredPrefabs.Add(collection.GetObject(true, i));
            Prologue.PrologueSetup.Verify(sceneObjects, registeredPrefabs, problems);
            if (problems.Count > 0) throw new System.Exception("NET SETUP FAILED: " + string.Join("; ", problems));
            Debug.Log($"NET SETUP VERIFIED scene objects {sceneObjects.Count}, prefabs {collection.GetObjectCount()}");
        }

        [MenuItem("Game/Net/Open Net Test")]
        static void Open()
        {
            if (!EditorApplication.isPlaying && EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                EditorSceneManager.OpenScene(ScenePath);
        }

        public static void BuildPlayer()
        {
            int code = 1, logged = 0;
            void Count(string message, string stack, LogType type)
            {
                if (type == LogType.Error || type == LogType.Exception) logged++;
            }
            Application.logMessageReceived += Count;
            try
            {
                Create();
                Homestead.HomesteadBuilder.Create();
                var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
                {
                    scenes = new[] {ScenePath},
                    locationPathName = BuildPath,
                    target = BuildTarget.StandaloneWindows64,
                    options = BuildOptions.None
                });
                Debug.Log($"NET BUILD {report.summary.result} errors {report.summary.totalErrors} size {report.summary.totalSize}");
                // A BuildReport is destroyed by the next BuildPlayer call: keep the result, not the report.
                var netResult = report.summary.result;
                var game = BuildPipeline.BuildPlayer(new BuildPlayerOptions
                {
                    scenes = new[] {Homestead.HomesteadBuilder.ScenePath},
                    locationPathName = Homestead.HomesteadBuilder.BuildPath,
                    target = BuildTarget.StandaloneWindows64,
                    options = BuildOptions.None
                });
                Debug.Log($"GAME BUILD {game.summary.result} errors {game.summary.totalErrors} size {game.summary.totalSize}");
                Debug.Log($"NET LOGGED ERRORS {logged}");
                if (netResult == BuildResult.Succeeded && game.summary.result == BuildResult.Succeeded && logged == 0) code = 0;
            }
            catch (System.Exception e) {Debug.LogException(e);}
            EditorApplication.Exit(code);
        }
    }
}
