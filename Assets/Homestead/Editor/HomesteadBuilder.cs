using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FishNet.Component.Spawning;
using FishNet.Object;
using Game.UI;
using Net;
using Prologue;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;
using Random = System.Random;

namespace Homestead
{
    // Generates the starting location of the game: a wooden one-storey house in a fenced lot by a forest road at dusk.
    // Everything (meshes, textures, materials) is procedural; reruns produce the same scene.
    // Batch preview: Unity.exe -batchmode -projectPath . -executeMethod Homestead.HomesteadBuilder.BatchPreview -logFile preview.log
    public static class HomesteadBuilder
    {
        public const string ScenePath = Folder + "/Homestead.unity";
        public const string BuildPath = "Builds/Game/BadDecisions.exe";
        const string Folder = "Assets/Homestead";
        const string MaterialFolder = Folder + "/Materials";
        const string MeshPath = Folder + "/HomesteadMeshes.asset";
        const string ProfilePath = Folder + "/Dusk.asset";
        const string PhotoFolder = "Builds/Photos";

        // Layout, metres, Y up. The road runs along X south of the lot; the house faces the road (-Z).
        public const float Floor = HomesteadLayout.Floor, Storey = 2.9f, Ceiling = Floor + Storey, Outer = .2f, Inner = .12f;
        public const float HouseW = -12, HouseE = 6, HouseS = 2, HouseN = 14, Partition = 9;
        public const float RoadZ = HomesteadLayout.RoadZ, RoadHalf = 3.5f;
        public const float LotW = HomesteadLayout.LotW, LotE = HomesteadLayout.LotE, LotS = HomesteadLayout.LotS, LotN = HomesteadLayout.LotN, GateW = 8.5f, GateE = 13;
        const float Pitch = .62f, Ridge = 8, RidgeY = Ceiling + (Ridge - HouseS) * Pitch;
        static readonly Vector3 GeneratorAt = new(8.2f, 0, 6), VanAt = new(10.75f, 0, -4.5f);
        static readonly Vector3 HillTop = new(-78, 0, 112);

        static List<Mesh> meshes;
        static Transform colliders;
        static readonly Dictionary<string, Material> mats = new();
        static readonly List<Light> mains = new();
        static readonly List<(string name, Vector3 at, Quaternion facing)> anchors = new();
        static readonly List<(Vector3 center, Vector3 outward)> windows = new();

        // ---------- terrain ----------

        static float Smooth(float a, float b, float x) => Mathf.SmoothStep(0, 1, Mathf.InverseLerp(a, b, x));

        // Flat for the lot (with margin) and the road corridor, rolling hills beyond, one tall hill with the lookout tower.
        public static float Height(float x, float z)
        {
            float dx = Mathf.Max(0, Mathf.Max(LotW - 9 - x, x - (LotE + 9)));
            float dz = Mathf.Max(0, Mathf.Max(LotS - 6 - z, z - (LotN + 10)));
            float lot = Mathf.Sqrt(dx * dx + dz * dz);
            float road = Mathf.Max(0, Mathf.Abs(z - RoadZ) - 7);
            float mask = Smooth(0, 45, Mathf.Min(lot, road));
            float rolling = (Mathf.PerlinNoise(x * .012f + 3.1f, z * .012f + 7.7f) * 16 + Mathf.PerlinNoise(x * .04f, z * .04f) * 3 - 5) * mask;
            float hill = 30 * Mathf.Exp(-((x - HillTop.x) * (x - HillTop.x) + (z - HillTop.z) * (z - HillTop.z)) / (2 * 34f * 34f));
            return Mathf.Max(0, rolling) + hill * Smooth(0, 25, Mathf.Min(lot, road));
        }

        // ---------- helpers ----------

        static Material Mat(string name, Color color, (Texture2D color, Texture2D normal) tex = default, float metres = 1, float smooth = .2f,
            float bump = 1, float metallic = 0, Color? emission = null, bool transparent = false, string shader = "Universal Render Pipeline/Lit")
        {
            string path = $"{MaterialFolder}/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!m)
            {
                m = new Material(Shader.Find(shader));
                AssetDatabase.CreateAsset(m, path);
            }
            m.shader = Shader.Find(shader);
            m.SetColor("_BaseColor", color);
            m.SetTexture("_BaseMap", tex.color);
            m.SetTextureScale("_BaseMap", Vector2.one / metres);
            if (m.HasProperty("_BumpMap"))
            {
                m.SetTexture("_BumpMap", tex.normal);
                m.SetFloat("_BumpScale", bump);
            }
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metallic);
            m.SetFloat("_Surface", transparent ? 1 : 0);
            m.SetFloat("_Blend", 0);
            m.SetColor("_EmissionColor", emission ?? Color.black);
            m.globalIlluminationFlags = emission.HasValue ? MaterialGlobalIlluminationFlags.RealtimeEmissive : MaterialGlobalIlluminationFlags.EmissiveIsBlack;
            BaseShaderGUI.SetMaterialKeywords(m);
            EditorUtility.SetDirty(m);
            mats[name] = m;
            return m;
        }

        static Material M(string name) => mats[name];

        static Transform Group(string name, Transform parent = null)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            return t;
        }

        static void Solid(Vector3 center, Vector3 size, Quaternion rotation)
        {
            var go = new GameObject("Solid");
            go.transform.SetParent(colliders, false);
            go.transform.SetPositionAndRotation(center, rotation);
            go.AddComponent<BoxCollider>().size = size;
            go.isStatic = true;
        }

        static void Solid(Vector3 center, Vector3 size) => Solid(center, size, Quaternion.identity);

        // Box drawn and collidable.
        static void Block(Batch b, Material m, Vector3 center, Vector3 size, Quaternion? rotation = null, bool solid = true)
        {
            var r = rotation ?? Quaternion.identity;
            b[m].Box(center, size, r);
            if (solid) Solid(center, size, r);
        }

        static Quaternion Along(Vector3 dir) => Quaternion.LookRotation(Vector3.Cross(dir.normalized, Vector3.up), Vector3.up);

        static Light PointLight(string name, Transform parent, Vector3 at, Color color, float intensity, float range, bool shadows = false)
        {
            var l = new GameObject(name).AddComponent<Light>();
            l.transform.SetParent(parent, false);
            l.transform.position = at;
            l.type = LightType.Point;
            l.color = color;
            l.intensity = intensity;
            l.range = range;
            l.shadows = shadows ? LightShadows.Soft : LightShadows.None;
            l.shadowNearPlane = .1f;
            return l;
        }

        static void Anchor(string name, Vector3 at, Vector3 forward) => anchors.Add((name, at, Quaternion.LookRotation(forward, Vector3.up)));

        static GameObject Emit(Batch b, string name, Transform parent, ShadowCastingMode shadows = ShadowCastingMode.On, bool tangents = true)
        {
            var group = Group(name, parent);
            b.Emit(name, group, meshes, shadows, tangents);
            return group.gameObject;
        }

        // ---------- walls ----------

        public struct Gap
        {
            public float From, To, Bottom, Top;
            public Gap(float from, float to, float bottom, float top) {From = from; To = to; Bottom = bottom; Top = top;}
        }

        // Straight wall from `start` to `end` (horizontal), base height `baseY`, with rectangular openings given in world
        // coordinates along the wall's dominant axis (x for walls along X, z for walls along Z) and heights above the base.
        static void WallRun(Batch b, Material m, Vector3 start, Vector3 end, float baseY, float height, float thick, params Gap[] gaps)
        {
            Vector3 d = end - start;
            float length = d.magnitude;
            d /= length;
            bool alongX = Mathf.Abs(d.x) > Mathf.Abs(d.z);
            float origin = alongX ? start.x : start.z, sign = alongX ? Mathf.Sign(d.x) : Mathf.Sign(d.z);
            var rot = Along(d);
            void Piece(float a0, float a1, float y0, float y1)
            {
                if (a1 - a0 < .005f || y1 - y0 < .005f) return;
                Vector3 c = start + d * ((a0 + a1) * .5f) + Vector3.up * (baseY + (y0 + y1) * .5f);
                Block(b, m, c, new Vector3(a1 - a0, y1 - y0, thick), rot);
            }
            float cursor = 0;
            foreach (var g in gaps.Select(g => new Gap((g.From - origin) * sign, (g.To - origin) * sign, g.Bottom, g.Top))
                         .Select(g => g.From > g.To ? new Gap(g.To, g.From, g.Bottom, g.Top) : g).OrderBy(g => g.From))
            {
                Piece(cursor, g.From, 0, height);
                Piece(g.From, g.To, 0, g.Bottom);
                Piece(g.From, g.To, g.Top, height);
                cursor = g.To;
            }
            Piece(cursor, length, 0, height);
        }

        // Frame, cross mullion, sill and glass for an opening in a wall along `dir`; `outward` points outside the house.
        static void Window(Batch b, Batch glass, Vector3 wallPoint, Vector3 dir, Vector3 outward, float from, float to, float bottom, float top,
            float thick, bool anchor = true)
        {
            dir = dir.normalized;
            var rot = Along(dir);
            float width = to - from, height = top - bottom;
            Vector3 mid = wallPoint + dir * ((from + to) * .5f) + Vector3.up * ((bottom + top) * .5f);
            Material trim = M("Trim");
            float depth = thick + .06f;
            b[trim].Box(mid - dir * (width * .5f - .04f), new Vector3(.08f, height, depth), rot);
            b[trim].Box(mid + dir * (width * .5f - .04f), new Vector3(.08f, height, depth), rot);
            b[trim].Box(mid + Vector3.up * (height * .5f - .04f), new Vector3(width, .08f, depth), rot);
            b[trim].Box(mid - Vector3.up * (height * .5f - .04f), new Vector3(width, .08f, depth), rot);
            b[trim].Box(mid - Vector3.up * (height * .5f + .02f) + outward * (thick * .5f + .05f), new Vector3(width + .16f, .05f, .14f), rot);
            b[trim].Box(mid, new Vector3(.045f, height, .06f), rot);
            b[trim].Box(mid + Vector3.up * (height * .08f), new Vector3(width, .045f, .06f), rot);
            glass[M("Glass")].Box(mid, new Vector3(width - .1f, height - .1f, .012f), rot);
            Solid(mid, new Vector3(width, height, .05f), rot);
            if (anchor) windows.Add((new Vector3(mid.x, 0, mid.z), outward));
        }

        // Trim around a door opening, both faces.
        static void DoorFrame(Batch b, Vector3 wallPoint, Vector3 dir, float from, float to, float bottom, float top, float thick)
        {
            dir = dir.normalized;
            var rot = Along(dir);
            float width = to - from;
            Vector3 mid = wallPoint + dir * ((from + to) * .5f);
            float depth = thick + .05f;
            b[M("Trim")].Box(mid - dir * (width * .5f + .03f) + Vector3.up * ((bottom + top) * .5f), new Vector3(.07f, top - bottom, depth), rot);
            b[M("Trim")].Box(mid + dir * (width * .5f + .03f) + Vector3.up * ((bottom + top) * .5f), new Vector3(.07f, top - bottom, depth), rot);
            b[M("Trim")].Box(mid + Vector3.up * (top + .035f), new Vector3(width + .2f, .07f, depth), rot);
        }

        static NetDoor Door(string name, Transform parent, Vector3 hinge, Vector3 dir, float width, Material leaf, bool locked = false, bool burstable = true,
            float height = 2.04f, float thick = .05f, string label = "дверь")
        {
            float yaw = -Mathf.Atan2(dir.z, dir.x) * Mathf.Rad2Deg;
            var door = NetSetup.CreateDoor(name, parent, hinge, yaw, new Vector3(width, height, thick), 1, leaf, label, 100, 0, locked);
            door.burstable = burstable;
            return door;
        }

        // ---------- entry points ----------

        [MenuItem("Game/Homestead/Rebuild Homestead")]
        public static void Create()
        {
            if (!AssetDatabase.LoadAssetAtPath<GameObject>(NetSetup.PlayerPath)) NetSetup.Create();
            Directory.CreateDirectory(MaterialFolder);
            Directory.CreateDirectory(TextureKit.Folder);
            AssetDatabase.DeleteAsset(MeshPath);
            AssetDatabase.Refresh();
            meshes = new List<Mesh>();
            mats.Clear();
            mains.Clear();
            anchors.Clear();
            windows.Clear();

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            colliders = Group("Colliders");
            colliders.gameObject.isStatic = true;
            Materials();
            var sun = Lighting();

            var world = Group("World");
            Ground(world);
            Road(world);
            Fence(world);
            var doors = Group("Doors");
            var houseLights = Group("HouseLights");
            House(world, doors, houseLights);
            Porch(world, houseLights);
            Yard(world, houseLights);
            Shed(world, houseLights);
            Van(world);
            Forest(world);
            Tower(world);
            var fridge = NetSetup.CreateFridge(doors, new Vector3(5.45f, Floor, 8.45f), -90);

            var props = Group("Props");
            var prefabs = NetSetup.Props.ToDictionary(p => p.Name, p => AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Net/Props/{p.Name}.prefab"));
            void Place(string prop, Vector3 at, float yaw = 0)
            {
                var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefabs[prop], scene);
                instance.transform.SetParent(props, true);
                instance.transform.SetPositionAndRotation(at, Quaternion.Euler(0, yaw, 0));
            }
            foreach (var (prop, local) in NetSetup.FridgeFood) Place(prop, fridge.transform.parent.TransformPoint(local), -90);
            Place("Bottle", new Vector3(1.2f, Floor + .76f + .13f, 5.4f));
            Place("Bottle", new Vector3(.4f, .76f + .13f, -6.6f));
            Place("Pillow", new Vector3(-8.3f, Floor + .5f, 4.0f), 8);
            Place("Pillow", new Vector3(-6.6f, Floor + .5f, 4.0f), -10);
            Place("Crate", new Vector3(4.6f, Floor + .23f, 13.2f), 12);
            Place("Crate", new Vector3(15.3f, .23f, 13.1f), -20);
            Place("Jerrycan", GeneratorAt + new Vector3(.2f, .25f, -.9f), 30);
            Place("Safe", new Vector3(.25f, Floor + .36f, 13.4f));

            var site = new PrologueSite
            {
                houseCenter = new(-3, Floor, 8), strangerStop = new(10.75f, 0, RoadZ), frontDoor = new(-3, Floor, 1.2f),
                suitcaseDrop = new(-1.8f, Floor + .1f, .4f), creatureSpawn = new(-15, Height(-15, 40), 40),
                rescueAt = new(10.75f, .05f, -19.5f), rescueYaw = 180, generatorAt = GeneratorAt, generatorYaw = -90,
                returnAt = new Vector3[] {new(-20, .05f, -8), new(18, .05f, -9), new(-20, .05f, 20), new(16, .05f, 24)},
                leashRadius = 44,
                house = (new(-3, 2.6f, 8), new(18, 5, 12)), front = (new(-3, 1.5f, -1.5f), new(16, 4, 7)), escape = (new(10.75f, 1.5f, -19.5f), new(9, 4, 6)),
                lights = mains.ToArray(),
            };
            var director = PrologueSetup.Build(site, prefabs["Suitcase"].GetComponent<NetworkObject>(), NetSetup.Paint("Dark", "26272B"),
                NetSetup.Paint("IndicatorLit", "FF6A3D", true), NetSetup.Paint("BulbDark", "3A3833", true));
            Anchor("Anchor_Generator", GeneratorAt, Vector3.right);

            var anchorRoot = Group("Anchors");
            for (int i = 0; i < Mathf.Min(8, windows.Count); i++)
                Anchor("Anchor_Window_" + (i + 1), windows[i].center + windows[i].outward * 1.6f, -windows[i].outward);
            var forestSpots = new[] {new Vector2(-37, 2), new Vector2(-35, 36), new Vector2(0, 42), new Vector2(35, 38), new Vector2(37, 4), new Vector2(-8, -32)};
            for (int i = 0; i < forestSpots.Length; i++)
            {
                var p = forestSpots[i];
                Anchor("Anchor_Forest_" + (i + 1), new Vector3(p.x, Height(p.x, p.y), p.y), new Vector3(-3 - p.x, 0, 8 - p.y));
            }
            foreach (var (name, at, facing) in anchors)
            {
                var t = Group(name, anchorRoot);
                t.SetPositionAndRotation(at, facing);
            }

            var lobby = LobbyCamera();
            var spawns = new[] {new Vector3(-5, .05f, -4), new Vector3(-3.5f, .05f, -4.6f), new Vector3(-2, .05f, -4), new Vector3(-.5f, .05f, -4.6f)};
            var session = NetSetup.CreateNetwork(AssetDatabase.LoadAssetAtPath<GameObject>(NetSetup.PlayerPath), spawns.Select(s => (s, 0f)), lobby, false);
            var menu = new GameObject("GameMenu").AddComponent<GameMenu>();
            menu.session = session;

            SaveMeshes();
            EditorSceneManager.SaveScene(scene, ScenePath);
            NetSetup.AssignSceneIds(scene);
            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.SaveAssets();
            Debug.Log($"HOMESTEAD built: meshes {meshes.Count}, vertices {meshes.Sum(m => m.vertexCount)}, colliders {colliders.childCount}, " +
                      $"house lights {mains.Count}, director {(director ? "yes" : "no")}, sun {sun.transform.eulerAngles}");
            Verify();
        }

        static void SaveMeshes()
        {
            AssetDatabase.CreateAsset(meshes[0], MeshPath);
            foreach (var mesh in meshes.Skip(1)) AssetDatabase.AddObjectToAsset(mesh, MeshPath);
            AssetDatabase.ImportAsset(MeshPath);
        }

        static readonly string[] AnchorNames = new[] {"Anchor_TvScreen", "Anchor_LivingCam", "Anchor_WallClock", "Anchor_Music", "Anchor_Fireplace",
            "Anchor_Generator", "Anchor_Porch", "Anchor_Road"}.Concat(Enumerable.Range(1, 8).Select(i => "Anchor_Window_" + i))
            .Concat(Enumerable.Range(1, 6).Select(i => "Anchor_Forest_" + i)).ToArray();

        [MenuItem("Game/Homestead/Verify Homestead")]
        public static void Verify()
        {
            var scene = SceneManager.GetActiveScene().path == ScenePath ? SceneManager.GetActiveScene() : EditorSceneManager.OpenScene(ScenePath);
            var problems = new List<string>();
            var roots = scene.GetRootGameObjects();
            var sceneObjects = roots.SelectMany(g => g.GetComponentsInChildren<NetworkObject>(true)).ToList();
            foreach (var nob in sceneObjects)
                if (!nob.IsSceneObject) problems.Add(nob.name + " has no SceneId");
            var collection = AssetDatabase.LoadAssetAtPath<FishNet.Managing.Object.DefaultPrefabObjects>("Assets/DefaultPrefabObjects.asset");
            var registered = new List<NetworkObject>();
            for (int i = 0; collection && i < collection.GetObjectCount(); i++) registered.Add(collection.GetObject(true, i));
            var session = Object.FindAnyObjectByType<NetSession>();
            if (!session || session.builtInMenu || !session.lobbyCamera) problems.Add("session setup");
            var menu = Object.FindAnyObjectByType<GameMenu>();
            if (!menu || menu.session != session) problems.Add("game menu");
            var spawner = Object.FindAnyObjectByType<PlayerSpawner>();
            var playerNob = AssetDatabase.LoadAssetAtPath<GameObject>(NetSetup.PlayerPath)?.GetComponent<NetworkObject>();
            if (!spawner || spawner.Spawns.Length != 4 || !playerNob || !registered.Contains(playerNob)) problems.Add("spawner or player prefab registration");
            var doors = sceneObjects.Select(n => n.GetComponent<NetDoor>()).Where(d => d).ToList();
            if (doors.Count != 7) problems.Add($"doors {doors.Count}");
            if (doors.Count(d => !d.burstable) != 1) problems.Add("exactly one gate expected");
            foreach (var d in doors)
                if (!d.hinge || !d.hinge.isKinematic || !d.leaf) problems.Add(d.name + " hinge setup");
            var grabbables = sceneObjects.Select(n => n.GetComponent<Grabbable>()).Where(g => g).ToList();
            if (grabbables.Count < 8) problems.Add($"grabbables {grabbables.Count}");
            foreach (var g in grabbables)
                if (!registered.Contains(PrefabUtility.GetCorrespondingObjectFromSource(g.GetComponent<NetworkObject>()))) problems.Add(g.name + " prefab not registered");
            var anchorRoot = roots.FirstOrDefault(r => r.name == "Anchors");
            foreach (var name in AnchorNames)
                if (!anchorRoot || !anchorRoot.transform.Find(name)) problems.Add("missing " + name);
            Physics.SyncTransforms();
            foreach (var spawn in spawner ? spawner.Spawns : Array.Empty<Transform>())
                if (!Physics.Raycast(spawn.position + Vector3.up, Vector3.down, out var hit, 3) || hit.point.y > spawn.position.y + .01f) problems.Add(spawn.name + " not on ground");
            if (!RenderSettings.skybox || !RenderSettings.fog) problems.Add("sky or fog");
            if (!Object.FindAnyObjectByType<Volume>()) problems.Add("no post volume");
            PrologueSetup.Verify(sceneObjects, registered, problems);
            // A MonoBehaviour without a file of its own name gets an embedded MonoScript the player cannot load ("level0 is corrupted").
            if (File.ReadLines(ScenePath).Any(l => l.StartsWith("--- !u!115 "))) problems.Add("scene embeds a MonoScript: a component class is not in a file of its own name");
            if (problems.Count > 0) throw new Exception("HOMESTEAD VERIFY FAILED: " + string.Join("; ", problems));
            Debug.Log($"HOMESTEAD VERIFIED network objects {sceneObjects.Count}, doors {doors.Count}, grabbables {grabbables.Count}, anchors {AnchorNames.Length}");
        }

        [MenuItem("Game/Homestead/Open Homestead")]
        static void Open()
        {
            if (!EditorApplication.isPlaying && EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                EditorSceneManager.OpenScene(ScenePath);
        }

        // ---------- materials ----------

        static void Materials()
        {
            Mat("Grass", new Color(.82f, .8f, .72f), TextureKit.Grass(), 5, .12f, .8f);
            Mat("Dirt", new Color(.9f, .85f, .8f), TextureKit.Dirt(), 3, .18f);
            Mat("Gravel", new Color(.7f, .68f, .66f), TextureKit.Dirt(), 2, .2f);
            Mat("Asphalt", new Color(.85f, .85f, .88f), TextureKit.Asphalt(), 4, .62f, .5f);
            Mat("Paint", new Color(.78f, .74f, .62f), default, 1, .45f);
            Mat("Puddle", new Color(.07f, .055f, .05f), default, 1, .82f);
            var planks = TextureKit.Planks();
            Mat("Siding", new Color(.95f, .76f, .62f), planks, 2, .18f, 1.2f);
            Mat("Panel", new Color(1.35f, 1.2f, 1.08f), planks, 2, .25f, .8f);
            Mat("FloorBoards", new Color(1.15f, .86f, .64f), planks, 2, .38f, .8f);
            Mat("CeilingBoards", new Color(1.5f, 1.28f, 1.02f), planks, 2, .15f, .6f);
            Mat("Trim", new Color(.36f, .26f, .2f), planks, 2, .25f, .5f);
            Mat("Deck", new Color(.62f, .5f, .42f), planks, 2, .2f, 1);
            Mat("FenceWood", new Color(.55f, .46f, .4f), planks, 2, .15f, 1);
            Mat("DoorWood", new Color(.5f, .34f, .24f), planks, 2, .3f, .7f);
            Mat("Shingles", new Color(.75f, .72f, .76f), TextureKit.Shingles(), 3, .25f, 1.2f);
            Mat("Stone", new Color(.85f, .8f, .76f), TextureKit.Stone(), 2, .15f, 1.2f);
            Mat("Glass", new Color(.75f, .62f, .5f, .22f), default, 1, .95f, transparent: true);
            Mat("GlassLit", new Color(.9f, .7f, .5f, .3f), default, 1, .95f, emission: new Color(1f, .55f, .25f) * .55f, transparent: true);
            Mat("DarkGlass", new Color(.04f, .05f, .06f), default, 1, .92f);
            Mat("Iron", new Color(.08f, .08f, .085f), default, 1, .35f, metallic: .6f);
            Mat("Steel", new Color(.42f, .44f, .46f), default, 1, .5f, metallic: .8f);
            Mat("Rubber", new Color(.05f, .05f, .05f), default, 1, .2f);
            Mat("VanPaint", new Color(.8f, .72f, .56f), default, 1, .45f);
            Mat("VanStripe", new Color(.55f, .1f, .07f), default, 1, .45f);
            Mat("Rust", new Color(.36f, .17f, .08f), TextureKit.Dirt(), 1, .1f);
            Mat("Fabric", new Color(.48f, .2f, .14f), default, 1, .08f);
            Mat("Rug", new Color(.45f, .24f, .18f), default, 1, .05f);
            Mat("Linen", new Color(.72f, .68f, .6f), default, 1, .06f);
            Mat("Wool", new Color(.24f, .3f, .36f), default, 1, .05f);
            Mat("Tarp", new Color(.12f, .22f, .38f), default, 1, .35f);
            Mat("Cooler", new Color(.16f, .38f, .55f), default, 1, .4f);
            Mat("White", new Color(.82f, .82f, .8f), default, 1, .55f);
            Mat("Screen", new Color(.02f, .025f, .03f), default, 1, .9f);
            Mat("Bark", new Color(.85f, .8f, .78f), TextureKit.Bark(), 1.5f, .1f);
            Mat("Needles", new Color(.85f, .85f, .8f), TextureKit.Needles(), 2, .08f, 0);
            Mat("Leaves", new Color(.85f, .85f, .8f), TextureKit.Leaves(), 2, .08f, 0);
            Mat("Firewood", new Color(.5f, .36f, .26f), TextureKit.Bark(), 1, .1f);
            Mat("BulbLit", new Color(1f, .8f, .55f), default, 1, .5f, emission: new Color(1f, .55f, .22f) * 5);
            Mat("BulbDark", new Color(.25f, .22f, .2f), default, 1, .6f);
            Mat("LanternGlow", new Color(1f, .75f, .5f), default, 1, .5f, emission: new Color(1f, .5f, .18f) * 3.5f);
            Mat("Fire", new Color(1f, .5f, .2f), default, 1, 0, emission: new Color(1f, .38f, .08f) * 7);
            Mat("Embers", new Color(.3f, .08f, .02f), default, 1, 0, emission: new Color(1f, .22f, .04f) * 2.5f);
            Mat("RedLit", new Color(1f, .1f, .08f), default, 1, .5f, emission: new Color(1f, .05f, .03f) * 9);
            Mat("RedDark", new Color(.25f, .04f, .03f), default, 1, .5f);
            Mat("WarmWindow", new Color(1f, .78f, .5f), default, 1, .2f, emission: new Color(1f, .62f, .3f) * 1.6f);
            var smoke = Mat("Smoke", new Color(.42f, .36f, .38f, .35f), (TextureKit.Puff(), null), 1, 0, transparent: true,
                shader: "Universal Render Pipeline/Particles/Unlit");
            smoke.SetTextureScale("_BaseMap", Vector2.one);
        }

        // ---------- lighting ----------

        static Light Lighting()
        {
            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(1f, .5f, .24f);
            sun.intensity = 1.5f;
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = .85f;
            sun.transform.rotation = Quaternion.Euler(9, 112, 0);
            RenderSettings.sun = sun;

            var skyShader = AssetDatabase.LoadAssetAtPath<Shader>(Folder + "/DuskSky.shader");
            var skyPath = MaterialFolder + "/DuskSky.mat";
            var sky = AssetDatabase.LoadAssetAtPath<Material>(skyPath);
            if (!sky)
            {
                sky = new Material(skyShader);
                AssetDatabase.CreateAsset(sky, skyPath);
            }
            sky.shader = skyShader;
            sky.SetVector("_SunDir", -sun.transform.forward);
            sky.SetFloat("_Exposure", 1);
            EditorUtility.SetDirty(sky);
            RenderSettings.skybox = sky;

            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Exponential;
            RenderSettings.fogDensity = .0105f;
            RenderSettings.fogColor = new Color(.4f, .23f, .22f);
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(.46f, .37f, .56f);
            RenderSettings.ambientEquatorColor = new Color(.56f, .34f, .24f);
            RenderSettings.ambientGroundColor = new Color(.15f, .11f, .1f);
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Skybox;
            RenderSettings.reflectionIntensity = .6f;

            AssetDatabase.DeleteAsset(ProfilePath);
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, ProfilePath);
            T Add<T>() where T : VolumeComponent
            {
                var c = profile.Add<T>(true);
                c.name = typeof(T).Name;
                AssetDatabase.AddObjectToAsset(c, profile);
                return c;
            }
            Add<Tonemapping>().mode.Override(TonemappingMode.ACES);
            var bloom = Add<Bloom>();
            bloom.threshold.Override(.95f);
            bloom.intensity.Override(.75f);
            bloom.scatter.Override(.68f);
            bloom.tint.Override(new Color(1f, .82f, .66f));
            var grade = Add<ColorAdjustments>();
            grade.postExposure.Override(.55f);
            grade.contrast.Override(14);
            grade.saturation.Override(6);
            grade.colorFilter.Override(new Color(1f, .95f, .88f));
            Add<WhiteBalance>().temperature.Override(12);
            var split = Add<SplitToning>();
            split.shadows.Override(new Color(.47f, .43f, .58f));
            split.highlights.Override(new Color(.78f, .52f, .32f));
            var vignette = Add<Vignette>();
            vignette.intensity.Override(.3f);
            vignette.smoothness.Override(.5f);
            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();
            var volume = new GameObject("Dusk Volume").AddComponent<Volume>();
            volume.isGlobal = true;
            volume.sharedProfile = profile;
            return sun;
        }

        static Camera LobbyCamera()
        {
            var cam = new GameObject("LobbyCamera").AddComponent<Camera>();
            cam.fieldOfView = 50;
            cam.nearClipPlane = .1f;
            cam.farClipPlane = 600;
            cam.clearFlags = CameraClearFlags.Skybox;
            var data = cam.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = true;
            data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            var orbit = cam.gameObject.AddComponent<LobbyOrbit>();
            orbit.target = new Vector3(-4, 2.4f, 6);
            orbit.from = new Vector3(4.5f, 3, -16);
            orbit.to = new Vector3(-19, 3.6f, -12);
            cam.transform.position = orbit.from;
            cam.transform.rotation = Quaternion.LookRotation(orbit.target - orbit.from);
            return cam;
        }

        // ---------- ground, road, fence ----------

        static void Ground(Transform world)
        {
            const float x0 = -160, z0 = -140, size = 330, cell = 2.5f;
            int n = Mathf.RoundToInt(size / cell);
            var vertices = new Vector3[(n + 1) * (n + 1)];
            var uvs = new Vector2[vertices.Length];
            for (int j = 0; j <= n; j++)
            for (int i = 0; i <= n; i++)
            {
                float x = x0 + i * cell, z = z0 + j * cell;
                vertices[j * (n + 1) + i] = new Vector3(x, Height(x, z), z);
                uvs[j * (n + 1) + i] = new Vector2(x, z);
            }
            var triangles = new int[n * n * 6];
            int t = 0;
            for (int j = 0; j < n; j++)
            for (int i = 0; i < n; i++)
            {
                int a = j * (n + 1) + i, b = a + 1, c = a + n + 1, d = c + 1;
                triangles[t++] = a; triangles[t++] = c; triangles[t++] = b;
                triangles[t++] = b; triangles[t++] = c; triangles[t++] = d;
            }
            var mesh = new Mesh {name = "Ground", indexFormat = IndexFormat.UInt32, vertices = vertices, uv = uvs, triangles = triangles};
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            meshes.Add(mesh);
            var go = new GameObject("Ground");
            go.transform.SetParent(world, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = M("Grass");
            go.AddComponent<MeshCollider>().sharedMesh = mesh;
        }

        static void Strip(MeshBuilder b, float xa, float xb, float za, float zb, float y)
        {
            b.Quad(new Vector3(xa, y, za), new Vector3(xb, y, za), new Vector3(xb, y, zb), new Vector3(xa, y, zb));
        }

        static void Road(Transform world)
        {
            var b = new Batch();
            const float x0 = -160, x1 = 170;
            Strip(b[M("Asphalt")], x0, x1, RoadZ - RoadHalf, RoadZ + RoadHalf, .03f);
            Strip(b[M("Gravel")], x0, x1, RoadZ - RoadHalf - 1.3f, RoadZ - RoadHalf, .018f);
            Strip(b[M("Gravel")], x0, x1, RoadZ + RoadHalf, RoadZ + RoadHalf + 1.3f, .018f);
            for (float x = x0; x < x1; x += 7) Strip(b[M("Paint")], x, x + 3, RoadZ - .06f, RoadZ + .06f, .036f);
            foreach (float s in new[] {-1f, 1f}) Strip(b[M("Paint")], x0, x1, RoadZ + s * (RoadHalf - .25f) - .05f, RoadZ + s * (RoadHalf - .25f) + .05f, .036f);
            // Driveway from the road through the gate to the side of the house, a path to the porch steps.
            float mid = (GateW + GateE) * .5f;
            Strip(b[M("Dirt")], mid - 1.9f, mid + 1.9f, RoadZ + RoadHalf, 3, .015f);
            Strip(b[M("Dirt")], -3.9f, -2.1f, -9, -2.2f, .015f);
            Strip(b[M("Dirt")], -3.9f, mid - 1.9f, -10.2f, -8.4f, .016f);
            var rng = new Random(7);
            for (int i = 0; i < 4; i++)
            {
                float x = mid + (float)(rng.NextDouble() * 2.2 - 1.1), z = (float)(rng.NextDouble() * 14 - 15), r = .4f + (float)rng.NextDouble() * .6f;
                b[M("Puddle")].Blob(new Vector3(x, .016f, z), new Vector3(r, .001f, r * (.6f + (float)rng.NextDouble() * .5f)), 10, 2);
            }
            Emit(b, "Road", world, ShadowCastingMode.Off);
            Anchor("Anchor_Road", new Vector3(mid, 0, RoadZ), Vector3.right);
        }

        static void Fence(Transform world)
        {
            var b = new Batch();
            var wood = M("FenceWood");
            void Run(Vector3 a, Vector3 c)
            {
                Vector3 d = c - a;
                float length = d.magnitude;
                int spans = Mathf.Max(1, Mathf.RoundToInt(length / 2.4f));
                var rot = Along(d);
                for (int i = 0; i <= spans; i++)
                {
                    Vector3 p = Vector3.Lerp(a, c, i / (float)spans);
                    b[wood].Box(p + Vector3.up * .58f, new Vector3(.13f, 1.16f, .13f), rot * Quaternion.Euler(0, (i * 37) % 7 - 3, 0));
                }
                foreach (float y in new[] {.5f, .98f})
                    b[wood].Box((a + c) * .5f + Vector3.up * y, new Vector3(length, .09f, .05f), rot);
                Solid((a + c) * .5f + Vector3.up * .7f, new Vector3(length, 1.4f, .15f), rot);
            }
            Run(new Vector3(LotW, 0, LotS), new Vector3(GateW, 0, LotS));
            Run(new Vector3(GateE, 0, LotS), new Vector3(LotE, 0, LotS));
            Run(new Vector3(LotE, 0, LotS), new Vector3(LotE, 0, LotN));
            Run(new Vector3(LotE, 0, LotN), new Vector3(LotW, 0, LotN));
            Run(new Vector3(LotW, 0, LotN), new Vector3(LotW, 0, LotS));
            foreach (float x in new[] {GateW, GateE}) Block(b, wood, new Vector3(x, .7f, LotS), new Vector3(.2f, 1.4f, .2f));
            Emit(b, "Fence", world);

            var gate = Door("Gate", world, new Vector3(GateW + .12f, .08f, LotS), Vector3.right, GateE - GateW - .24f, wood, locked: true, burstable: false,
                height: 1.08f, thick: .06f, label: "ворота");
            var leaf = gate.leaf.transform;
            var brace = NetSetup.Block("Brace", leaf.parent, leaf.localPosition, new Vector3(4.25f, .1f, .07f), wood, false);
            brace.transform.localRotation = Quaternion.Euler(0, 0, 12);
            var mailbox = new Batch();
            mailbox[M("Iron")].Box(new Vector3(GateW - 1.1f, 1.05f, LotS - .25f), new Vector3(.25f, .22f, .45f), Quaternion.identity);
            Block(mailbox, wood, new Vector3(GateW - 1.1f, .48f, LotS - .25f), new Vector3(.09f, .96f, .09f));
            Emit(mailbox, "Mailbox", world);
        }

        // ---------- house ----------

        static void House(Transform world, Transform doors, Transform lights)
        {
            var shell = new Batch();
            var glass = new Batch();
            var root = Group("House", world);
            float h = Storey;

            // Foundation and floor.
            Block(shell, M("Stone"), new Vector3((HouseW + HouseE) * .5f, (Floor - .05f) * .5f, (HouseS + HouseN) * .5f),
                new Vector3(HouseE - HouseW + .16f, Floor - .05f, HouseN - HouseS + .16f));
            Block(shell, M("FloorBoards"), new Vector3((HouseW + HouseE) * .5f, Floor - .025f, (HouseS + HouseN) * .5f),
                new Vector3(HouseE - HouseW, .05f, HouseN - HouseS));
            Block(shell, M("CeilingBoards"), new Vector3((HouseW + HouseE) * .5f, Ceiling + .05f, (HouseS + HouseN) * .5f),
                new Vector3(HouseE - HouseW, .1f, HouseN - HouseS), solid: false);

            float sill = .95f, head = 2.2f, doorTop = 2.1f;
            // Exterior walls, openings in world x (walls along X) or z (walls along Z).
            var front = new[] {new Gap(-10.4f, -8.8f, sill, head), new Gap(-7.6f, -6f, sill, head), new Gap(-3.5f, -2.5f, 0, doorTop), new Gap(.8f, 2.4f, sill, head)};
            var west = new[] {new Gap(3f, 4.4f, sill, head), new Gap(10.8f, 12.4f, sill, head)};
            var east = new[] {new Gap(4.2f, 5.6f, 1.05f, head), new Gap(11.2f, 12.1f, 0, doorTop)};
            var back = new[] {new Gap(-10.2f, -8.6f, sill, head), new Gap(-5f, -4.2f, 1.45f, 2.05f), new Gap(-2.2f, -.6f, sill, head), new Gap(3.2f, 4.4f, sill, head)};
            var siding = M("Siding");
            WallRun(shell, siding, new Vector3(HouseW - .1f, 0, HouseS), new Vector3(HouseE + .1f, 0, HouseS), Floor, h, Outer, front);
            WallRun(shell, siding, new Vector3(HouseW - .1f, 0, HouseN), new Vector3(HouseE + .1f, 0, HouseN), Floor, h, Outer, back);
            WallRun(shell, siding, new Vector3(HouseW, 0, HouseS + .1f), new Vector3(HouseW, 0, HouseN - .1f), Floor, h, Outer, west);
            WallRun(shell, siding, new Vector3(HouseE, 0, HouseS + .1f), new Vector3(HouseE, 0, HouseN - .1f), Floor, h, Outer, east);
            // Inner lining so rooms read as warm panelling instead of the weathered outside boards.
            var panel = M("Panel");
            float lin = .02f;
            WallRun(shell, panel, new Vector3(HouseW, 0, HouseS + Outer * .5f + lin * .5f), new Vector3(HouseE, 0, HouseS + Outer * .5f + lin * .5f), Floor, h, lin, front);
            WallRun(shell, panel, new Vector3(HouseW, 0, HouseN - Outer * .5f - lin * .5f), new Vector3(HouseE, 0, HouseN - Outer * .5f - lin * .5f), Floor, h, lin, back);
            WallRun(shell, panel, new Vector3(HouseW + Outer * .5f + lin * .5f, 0, HouseS), new Vector3(HouseW + Outer * .5f + lin * .5f, 0, HouseN), Floor, h, lin, west);
            WallRun(shell, panel, new Vector3(HouseE - Outer * .5f - lin * .5f, 0, HouseS), new Vector3(HouseE - Outer * .5f - lin * .5f, 0, HouseN), Floor, h, lin, east);

            void Windows(Gap[] gaps, Vector3 wallPoint, Vector3 dir, Vector3 outward, bool alongX)
            {
                foreach (var g in gaps.Where(g => g.Bottom > 0))
                {
                    float origin = alongX ? wallPoint.x : wallPoint.z;
                    Window(shell, glass, wallPoint + Vector3.up * Floor, dir, outward, g.From - origin, g.To - origin, g.Bottom, g.Top, Outer + lin * 2);
                }
            }
            Windows(front, new Vector3(0, 0, HouseS), Vector3.right, Vector3.back, true);
            Windows(west, new Vector3(HouseW, 0, 0), Vector3.forward, Vector3.left, false);
            Windows(east, new Vector3(HouseE, 0, 0), Vector3.forward, Vector3.right, false);
            Windows(back, new Vector3(0, 0, HouseN), Vector3.right, Vector3.forward, true);
            DoorFrame(shell, new Vector3(0, Floor, HouseS), Vector3.right, -3.5f, -2.5f, 0, doorTop, Outer + .04f);
            DoorFrame(shell, new Vector3(HouseE, Floor, 0), Vector3.forward, 11.2f, 12.1f, 0, doorTop, Outer + .04f);
            Door("FrontDoor", doors, new Vector3(-3.5f + .02f, Floor + .01f, HouseS), Vector3.right, .96f, M("DoorWood"), height: 2.07f);
            Door("BackDoor", doors, new Vector3(HouseE, Floor + .01f, 11.2f + .02f), Vector3.forward, .86f, M("DoorWood"), height: 2.07f);
            // Back steps.
            for (int i = 0; i < 3; i++)
                Block(shell, M("Deck"), new Vector3(HouseE + .25f + i * .3f, Floor - .1f - i * .2f, 11.65f), new Vector3(.3f, .2f, 1.4f));

            // Partitions: back row of rooms behind z = 9, living | kitchen at x = -2.
            var rooms = new[] {new Gap(-11f, -10.1f, 0, doorTop), new Gap(-4.6f, -3.7f, 0, doorTop), new Gap(-1.6f, -.7f, 0, doorTop), new Gap(2.6f, 3.8f, 0, doorTop)};
            WallRun(shell, panel, new Vector3(HouseW + .1f, 0, Partition), new Vector3(HouseE - .1f, 0, Partition), Floor, h, Inner, rooms);
            foreach (float x in new[] {-6f, -3f, 1f})
                WallRun(shell, panel, new Vector3(x, 0, Partition + .06f), new Vector3(x, 0, HouseN - .1f), Floor, h, Inner);
            WallRun(shell, panel, new Vector3(-2, 0, HouseS + .1f), new Vector3(-2, 0, Partition - .06f), Floor, h, Inner, new Gap(3.4f, 7.4f, 0, 2.35f));
            foreach (var g in rooms) DoorFrame(shell, new Vector3(0, Floor, Partition), Vector3.right, g.From, g.To, 0, doorTop, Inner + .03f);
            Door("Bedroom1Door", doors, new Vector3(-11f + .02f, Floor + .01f, Partition), Vector3.right, .86f, M("DoorWood"));
            Door("BathroomDoor", doors, new Vector3(-4.6f + .02f, Floor + .01f, Partition), Vector3.right, .86f, M("DoorWood"));
            Door("Bedroom2Door", doors, new Vector3(-1.6f + .02f, Floor + .01f, Partition), Vector3.right, .86f, M("DoorWood"));

            Roof(shell, glass);
            Interior(shell, lights);
            Emit(shell, "Shell", root);
            foreach (var r in Emit(glass, "Glass", root, ShadowCastingMode.Off).GetComponentsInChildren<MeshRenderer>())
            {
                var p = r.gameObject.AddComponent<PoweredMaterial>();
                p.litMaterial = M("GlassLit");
                p.darkMaterial = M("Glass");
                r.sharedMaterial = p.litMaterial;
            }

            // House mains: every room light is a PowerGrid light.
            Color warm = new(1f, .84f, .66f);
            float y = Ceiling - .25f;
            mains.Add(PointLight("Living", lights, new Vector3(-8.8f, y, 5.2f), warm, 12, 11, true));
            mains.Add(PointLight("LivingCorner", lights, new Vector3(-4, y, 7.2f), warm, 7, 8));
            mains.Add(PointLight("Kitchen", lights, new Vector3(3.2f, y, 6.5f), warm, 13, 10));
            mains.Add(PointLight("Dining", lights, new Vector3(1.2f, Floor + 1.75f, 5.4f), new Color(1f, .64f, .36f), 4, 6));
            mains.Add(PointLight("Bedroom1", lights, new Vector3(-9, y, 11.5f), warm, 9, 8));
            mains.Add(PointLight("Bathroom", lights, new Vector3(-4.5f, y, 11.5f), new Color(1f, .86f, .7f), 6, 6));
            mains.Add(PointLight("Bedroom2", lights, new Vector3(-1, y, 11.5f), warm, 9, 8));
            mains.Add(PointLight("Utility", lights, new Vector3(3.5f, y, 11.5f), new Color(1f, .82f, .62f), 8, 8));
            var bulbs = new Batch();
            foreach (var l in mains.Where(l => l.name != "Dining"))
                bulbs[M("BulbLit")].Blob(l.transform.position + Vector3.up * .12f, Vector3.one * .07f, 8, 5);
            var pendant = mains.First(l => l.name == "Dining").transform.position;
            shell = new Batch();
            shell[M("Iron")].Cylinder(pendant + Vector3.up * .05f, .28f, .08f, .22f, 10);
            shell[M("Iron")].Cylinder(pendant + Vector3.up * .27f, .008f, .008f, Ceiling - pendant.y - .27f, 4, caps: false);
            bulbs[M("BulbLit")].Blob(pendant, Vector3.one * .07f, 8, 5);
            Emit(shell, "Pendant", root);
            PoweredBulbs(Emit(bulbs, "Bulbs", root, ShadowCastingMode.Off));
        }

        static void PoweredBulbs(GameObject group)
        {
            foreach (var r in group.GetComponentsInChildren<MeshRenderer>())
            {
                var p = r.gameObject.AddComponent<PoweredMaterial>();
                p.litMaterial = M("BulbLit");
                p.darkMaterial = M("BulbDark");
            }
        }

        static void Roof(Batch b, Batch glass)
        {
            float x0 = HouseW - .55f, x1 = HouseE + .55f, zs = HouseS - .7f, zn = HouseN + .7f, lift = .2f;
            float Y(float z) => Ceiling + lift + (Ridge - Mathf.Abs(z - Ridge) - HouseS) * Pitch;
            Vector3 P(float x, float z) => new(x, Y(z), z);
            var shingles = M("Shingles");
            b[shingles].Slab(P(x0, zs), P(x1, zs), P(x1, Ridge), P(x0, Ridge), .16f);
            b[shingles].Slab(P(x0, Ridge), P(x1, Ridge), P(x1, zn), P(x0, zn), .16f);
            b[M("Trim")].Box(new Vector3((x0 + x1) * .5f, Y(Ridge) + .04f, Ridge), new Vector3(x1 - x0, .14f, .28f), Quaternion.identity);
            // Gable ends, outside and inside faces, from the wall top up to the roof underside.
            var siding = M("Siding");
            foreach (var (x, outward) in new[] {(HouseW, -1f), (HouseE, 1f)})
            {
                float xo = x + outward * Outer * .5f, xi = x - outward * Outer * .5f;
                Vector3 s = new(0, Ceiling, HouseS - .1f), n = new(0, Ceiling, HouseN + .1f), apex = new(0, Y(Ridge) - .02f, Ridge);
                Vector3 At(Vector3 v, float px) => new(px, v.y, v.z);
                if (outward < 0) {b[siding].Triangle(At(s, xo), At(apex, xo), At(n, xo)); b[siding].Triangle(At(n, xi), At(apex, xi), At(s, xi));}
                else {b[siding].Triangle(At(n, xo), At(apex, xo), At(s, xo)); b[siding].Triangle(At(s, xi), At(apex, xi), At(n, xi));}
                // Fascia boards along the roof edges.
                foreach (float z in new[] {zs, zn})
                {
                    Vector3 from = new(x + outward * .55f, Y(z) - .05f, z), to = new(x + outward * .55f, Y(Ridge) - .05f, Ridge);
                    Vector3 mid = (from + to) * .5f;
                    b[M("Trim")].Box(mid, new Vector3(.06f, .22f, (to - from).magnitude), Quaternion.LookRotation(to - from));
                }
                // Small attic vent window in each gable.
                b[M("DarkGlass")].Box(new Vector3(xo + outward * .01f, Ceiling + 1.7f, Ridge), new Vector3(.02f, .5f, .7f), Quaternion.identity);
                b[M("Trim")].Box(new Vector3(xo + outward * .02f, Ceiling + 1.7f, Ridge), new Vector3(.03f, .62f, .82f), Quaternion.identity);
            }
            foreach (float z in new[] {zs, zn})
                b[M("Trim")].Box(new Vector3((x0 + x1) * .5f, Y(z) - .1f, z), new Vector3(x1 - x0, .2f, .05f), Quaternion.identity);

            // Stone chimney on the west gable, above the living room fireplace.
            var stone = M("Stone");
            Block(b, stone, new Vector3(HouseW - .55f, (RidgeY + 1.6f) * .5f, 6.8f), new Vector3(.9f, RidgeY + 1.6f, 1.5f));
            b[stone].Box(new Vector3(HouseW - .55f, RidgeY + 1.65f, 6.8f), new Vector3(1.05f, .14f, 1.65f), Quaternion.identity);
            // Satellite dish on the south slope.
            Vector3 dish = P(3.6f, 4.2f);
            b[M("Iron")].Box(dish + Vector3.up * .3f, new Vector3(.05f, .6f, .05f), Quaternion.identity);
            b[M("White")].Blob(dish + new Vector3(0, .7f, -.12f), new Vector3(.38f, .38f, .07f), 10, 4);
            b[M("Iron")].Box(dish + new Vector3(0, .7f, -.4f), new Vector3(.04f, .04f, .5f), Quaternion.Euler(-12, 0, 0));
        }

        static void Interior(Batch b, Transform lights)
        {
            float f = Floor;
            // Living room: fireplace on the west wall, sofa facing the TV on the partition, armchair, rug, sideboard with radio.
            var stone = M("Stone");
            float fx = HouseW + Outer * .5f + .02f;
            Block(b, stone, new Vector3(fx + .35f, f + .7f, 5.95f), new Vector3(.7f, 1.4f, .3f));
            Block(b, stone, new Vector3(fx + .35f, f + .7f, 7.65f), new Vector3(.7f, 1.4f, .3f));
            Block(b, stone, new Vector3(fx + .35f, f + 1.2f, 6.8f), new Vector3(.7f, .4f, 1.4f));
            Block(b, stone, new Vector3(fx + .25f, f + 2.1f, 6.8f), new Vector3(.5f, 1.4f, 2f));
            Block(b, stone, new Vector3(fx + .45f, f + .06f, 6.8f), new Vector3(.9f, .12f, 2.1f));
            b[M("Trim")].Box(new Vector3(fx + .52f, f + 1.44f, 6.8f), new Vector3(.24f, .08f, 2.2f), Quaternion.identity);
            b[M("Iron")].Box(new Vector3(fx + .05f, f + .5f, 6.8f), new Vector3(.04f, 1f, 1.4f), Quaternion.identity);
            var fire = new Batch();
            for (int i = 0; i < 4; i++)
                fire[M("Firewood")].Cylinder(new Vector3(fx + .25f + i % 2 * .1f, f + .16f + i / 2 * .1f, 6.25f), .06f, .06f, 1.1f, 6,
                    Quaternion.Euler(90 + (i - 1.5f) * 6, 0, 0));
            fire[M("Embers")].Box(new Vector3(fx + .32f, f + .13f, 6.8f), new Vector3(.4f, .04f, 1f), Quaternion.identity);
            fire[M("Fire")].Blob(new Vector3(fx + .32f, f + .38f, 6.7f), new Vector3(.12f, .22f, .2f), 6, 4);
            fire[M("Fire")].Blob(new Vector3(fx + .3f, f + .32f, 6.98f), new Vector3(.1f, .16f, .14f), 6, 4);
            var fireGo = Emit(fire, "Fire", lights.parent, ShadowCastingMode.Off);
            var hearth = PointLight("FireLight", lights.parent, new Vector3(fx + .75f, f + .55f, 6.8f), new Color(1f, .45f, .15f), 9, 9, true);
            var flicker = hearth.gameObject.AddComponent<Flicker>();
            flicker.glow = fireGo.GetComponentsInChildren<MeshRenderer>().FirstOrDefault(r => r.sharedMaterial == M("Fire"));
            flicker.amount = .3f;
            Anchor("Anchor_Fireplace", new Vector3(fx + .35f, f + .45f, 6.8f), Vector3.right);

            var fabric = M("Fabric");
            Block(b, fabric, new Vector3(-7.5f, f + .22f, 3.95f), new Vector3(2.3f, .44f, .95f));
            Block(b, fabric, new Vector3(-7.5f, f + .6f, 3.55f), new Vector3(2.3f, .55f, .22f));
            Block(b, fabric, new Vector3(-8.75f, f + .35f, 3.95f), new Vector3(.22f, .7f, .95f));
            Block(b, fabric, new Vector3(-6.25f, f + .35f, 3.95f), new Vector3(.22f, .7f, .95f));
            Block(b, fabric, new Vector3(-10.2f, f + .25f, 6.2f), new Vector3(.85f, .5f, .85f), Quaternion.Euler(0, 55, 0));
            Block(b, fabric, new Vector3(-10.45f, f + .6f, 6.0f), new Vector3(.85f, .5f, .2f), Quaternion.Euler(0, 55, 0));
            b[M("Rug")].Box(new Vector3(-7.6f, f + .008f, 6f), new Vector3(3.4f, .016f, 2.6f), Quaternion.identity);
            Block(b, M("Trim"), new Vector3(-7.5f, f + .22f, 5.6f), new Vector3(1.2f, .06f, .6f));
            foreach (var (dx, dz) in new[] {(-.55f, -.25f), (.55f, -.25f), (-.55f, .25f), (.55f, .25f)})
                b[M("Trim")].Box(new Vector3(-7.5f + dx, f + .1f, 5.6f + dz), new Vector3(.05f, .2f, .05f), Quaternion.identity);
            // TV on a low stand against the partition; the screen surface sits just behind Anchor_TvScreen.
            float wallFace = Partition - Inner * .5f;
            Block(b, M("Trim"), new Vector3(-7.5f, f + .25f, wallFace - .25f), new Vector3(1.6f, .5f, .45f));
            b[M("Iron")].Box(new Vector3(-7.5f, f + .86f, wallFace - .3f), new Vector3(1.1f, .68f, .14f), Quaternion.identity);
            b[M("Screen")].Box(new Vector3(-7.5f, f + .86f, wallFace - .372f), new Vector3(.98f, .56f, .006f), Quaternion.identity);
            Anchor("Anchor_TvScreen", new Vector3(-7.5f, f + .86f, wallFace - .38f), Vector3.back);
            Anchor("Anchor_WallClock", new Vector3(-9.9f, f + 2.15f, wallFace - .01f), Vector3.back);
            var livingCam = new Vector3(-2.35f, f + 2.6f, HouseS + .35f);
            Anchor("Anchor_LivingCam", livingCam, new Vector3(-7.5f, f + .8f, 6.6f) - livingCam);
            // Sideboard with a radio in the front-west corner.
            Block(b, M("Trim"), new Vector3(-11.2f, f + .4f, HouseS + .38f), new Vector3(1.1f, .8f, .45f));
            b[M("DoorWood")].Box(new Vector3(-11.25f, f + .92f, HouseS + .38f), new Vector3(.42f, .24f, .2f), Quaternion.identity);
            b[M("Iron")].Box(new Vector3(-11.25f, f + .92f, HouseS + .49f), new Vector3(.3f, .14f, .01f), Quaternion.identity);
            Anchor("Anchor_Music", new Vector3(-11.25f, f + .92f, HouseS + .5f), Vector3.forward);
            // Bookshelf on the living side of the x = -2 partition.
            Block(b, M("Trim"), new Vector3(-2.25f, f + .95f, 8.1f), new Vector3(.3f, 1.9f, 1.2f));
            var rng = new Random(3);
            for (int shelf = 0; shelf < 4; shelf++)
            for (float z = 7.6f; z < 8.6f; z += .09f)
            {
                float hgt = .18f + (float)rng.NextDouble() * .1f;
                var c = new[] {"Fabric", "Wool", "Linen", "Rust", "Tarp"}[rng.Next(5)];
                b[M(c)].Box(new Vector3(-2.47f, f + .1f + shelf * .46f + hgt * .5f, z), new Vector3(.16f, hgt, .07f), Quaternion.identity);
            }

            // Kitchen and dining.
            float ex = HouseE - Outer * .5f - .02f;
            Block(b, M("Trim"), new Vector3(ex - .32f, f + .44f, 5.425f), new Vector3(.62f, .88f, 4.75f));
            b[M("Stone")].Box(new Vector3(ex - .32f, f + .9f, 5.425f), new Vector3(.66f, .05f, 4.8f), Quaternion.identity);
            b[M("Steel")].Box(new Vector3(ex - .32f, f + .9f, 4.9f), new Vector3(.4f, .06f, .6f), Quaternion.identity);
            Block(b, M("Trim"), new Vector3(ex - .2f, f + 2.05f, 3.2f), new Vector3(.38f, .7f, 2f));
            Block(b, M("Trim"), new Vector3(ex - .2f, f + 2.05f, 6.9f), new Vector3(.38f, .7f, 1.6f));
            Block(b, M("Iron"), new Vector3(ex - .35f, f + .45f, 2.7f), new Vector3(.66f, .9f, .66f));
            Block(b, M("Trim"), new Vector3(1.2f, f + .74f, 5.4f), new Vector3(1.9f, .05f, .95f));
            foreach (var (dx, dz) in new[] {(-.85f, -.4f), (.85f, -.4f), (-.85f, .4f), (.85f, .4f)})
                b[M("Trim")].Box(new Vector3(1.2f + dx, f + .36f, 5.4f + dz), new Vector3(.06f, .72f, .06f), Quaternion.identity);
            foreach (var (dx, dz, yaw) in new[] {(-.5f, -.75f, 0f), (.5f, -.75f, 0f), (-.5f, .75f, 180f), (.5f, .75f, 180f)})
            {
                var r = Quaternion.Euler(0, yaw, 0);
                Vector3 c = new(1.2f + dx, f, 5.4f + dz);
                Block(b, M("DoorWood"), c + Vector3.up * .45f, new Vector3(.42f, .05f, .42f), r);
                b[M("DoorWood")].Box(c + Vector3.up * .7f + r * new Vector3(0, 0, -.19f), new Vector3(.42f, .5f, .04f), r);
            }

            // Back rooms.
            void Bed(float x, float z, float width)
            {
                Block(b, M("Trim"), new Vector3(x, f + .22f, z), new Vector3(width, .3f, 2.05f));
                b[M("Linen")].Box(new Vector3(x, f + .45f, z - .1f), new Vector3(width - .06f, .16f, 1.85f), Quaternion.identity);
                b[M("Wool")].Box(new Vector3(x, f + .55f, z - .35f), new Vector3(width - .02f, .05f, 1.3f), Quaternion.identity);
                b[M("Trim")].Box(new Vector3(x, f + .45f, HouseN - Outer * .5f - .06f), new Vector3(width + .1f, .8f, .08f), Quaternion.identity);
            }
            float bedZ = HouseN - Outer * .5f - 1.1f;
            Bed(-9.3f, bedZ, 1.5f);
            Block(b, M("Trim"), new Vector3(-10.5f, f + .28f, HouseN - .45f), new Vector3(.45f, .56f, .4f));
            Bed(-1.6f, bedZ, 1.4f);
            Block(b, M("Trim"), new Vector3(-2.5f, f + 1f, 9.7f), new Vector3(.9f, 2f, .55f));
            Block(b, M("White"), new Vector3(-4.5f, f + .28f, 13.3f), new Vector3(1.6f, .56f, .75f));
            Block(b, M("White"), new Vector3(-5.6f, f + .42f, 10f), new Vector3(.45f, .84f, .4f));
            Block(b, M("White"), new Vector3(-3.45f, f + .22f, 9.75f), new Vector3(.4f, .44f, .6f));
            Block(b, M("White"), new Vector3(5.3f, f + .43f, 13.4f), new Vector3(.62f, .86f, .62f));
            Block(b, M("Trim"), new Vector3(1.4f, f + .9f, 11.8f), new Vector3(.4f, 1.8f, 2.4f));
        }

        // ---------- porch ----------

        static void Porch(Transform world, Transform lights)
        {
            var b = new Batch();
            const float x0 = -10, x1 = 2, zf = -1.1f;
            var deck = M("Deck");
            Block(b, deck, new Vector3((x0 + x1) * .5f, Floor - .06f, (zf + HouseS) * .5f), new Vector3(x1 - x0, .12f, HouseS - zf));
            b[M("Stone")].Box(new Vector3((x0 + x1) * .5f, (Floor - .12f) * .5f, (zf + HouseS) * .5f), new Vector3(x1 - x0 - .2f, Floor - .12f, HouseS - zf - .2f), Quaternion.identity);
            for (int i = 0; i < 3; i++)
                Block(b, deck, new Vector3(-3, Floor - .2f - i * .2f, zf - .17f - i * .32f), new Vector3(2.2f, .2f, .34f));
            float roofLow = 2.62f, roofHigh = 3.15f;
            float[] posts = {x0 + .12f, -6.2f, -4.2f, -1.8f, x1 - .12f};
            foreach (float x in posts)
                Block(b, M("Trim"), new Vector3(x, (Floor + roofLow) * .5f, zf + .12f), new Vector3(.16f, roofLow - Floor, .16f));
            b[M("Trim")].Box(new Vector3((x0 + x1) * .5f, roofLow - .1f, zf + .12f), new Vector3(x1 - x0, .2f, .18f), Quaternion.identity);
            b[M("Shingles")].Slab(new Vector3(x0 - .2f, roofLow + .02f, zf - .3f), new Vector3(x1 + .2f, roofLow + .02f, zf - .3f),
                new Vector3(x1 + .2f, roofHigh, HouseS - .1f), new Vector3(x0 - .2f, roofHigh, HouseS - .1f), .1f);
            // Railings, open at the steps.
            void Rail(Vector3 a, Vector3 c)
            {
                var rot = Along(c - a);
                b[M("Trim")].Box((a + c) * .5f + Vector3.up * .92f, new Vector3((c - a).magnitude, .07f, .09f), rot);
                b[M("Trim")].Box((a + c) * .5f + Vector3.up * .15f, new Vector3((c - a).magnitude, .05f, .05f), rot);
                int n = Mathf.RoundToInt((c - a).magnitude / .14f);
                for (int i = 1; i < n; i++) b[M("Trim")].Box(Vector3.Lerp(a, c, i / (float)n) + Vector3.up * .53f, new Vector3(.035f, .76f, .035f), rot);
                Solid((a + c) * .5f + Vector3.up * .55f, new Vector3((c - a).magnitude, 1.1f, .1f), rot);
            }
            float ry = Floor, rz = zf + .12f;
            Rail(new Vector3(x0 + .12f, ry, rz), new Vector3(-4.2f, ry, rz));
            Rail(new Vector3(-1.8f, ry, rz), new Vector3(x1 - .12f, ry, rz));
            Rail(new Vector3(x0 + .12f, ry, rz), new Vector3(x0 + .12f, ry, HouseS - .1f));
            Rail(new Vector3(x1 - .12f, ry, rz), new Vector3(x1 - .12f, ry, HouseS - .1f));
            // Two chairs and a crate table.
            foreach (var (x, yaw) in new[] {(-8.4f, 20f), (-6.9f, -15f)})
            {
                var r = Quaternion.Euler(0, yaw, 0);
                Vector3 c = new(x, Floor, .6f);
                Block(b, M("DoorWood"), c + Vector3.up * .42f, new Vector3(.55f, .06f, .55f), r);
                b[M("DoorWood")].Box(c + Vector3.up * .75f + r * new Vector3(0, 0, .25f), new Vector3(.55f, .6f, .05f), r * Quaternion.Euler(-10, 0, 0));
                foreach (var (dx, dz) in new[] {(-.24f, -.24f), (.24f, -.24f), (-.24f, .24f), (.24f, .24f)})
                    b[M("DoorWood")].Box(c + r * new Vector3(dx, .2f, dz), new Vector3(.05f, .4f, .05f), r);
            }
            Block(b, M("FenceWood"), new Vector3(-7.65f, Floor + .22f, .5f), new Vector3(.5f, .44f, .5f));
            Emit(b, "Porch", world);
            Anchor("Anchor_Porch", new Vector3(-3, Floor, .2f), Vector3.back);

            // Porch lamp by the door and a sagging string of bulbs under the porch roof edge.
            var lamp = PointLight("PorchLamp", lights, new Vector3(-1.95f, Floor + 2.05f, HouseS - .32f), new Color(1f, .62f, .3f), 9, 10, true);
            mains.Add(lamp);
            var fixture = new Batch();
            fixture[M("Iron")].Box(new Vector3(-1.95f, Floor + 2.05f, HouseS - .2f), new Vector3(.18f, .3f, .18f), Quaternion.identity);
            var bulbs = new Batch();
            bulbs[M("BulbLit")].Blob(new Vector3(-1.95f, Floor + 2.02f, HouseS - .32f), new Vector3(.06f, .09f, .06f), 8, 5);
            float wireY = roofLow - .26f;
            Vector3 prev = Vector3.zero;
            for (int seg = 0; seg < posts.Length - 1; seg++)
            {
                Vector3 a = new(posts[seg], wireY, zf + .02f), c = new(posts[seg + 1], wireY, zf + .02f);
                int n = Mathf.RoundToInt((c.x - a.x) / .32f);
                for (int i = 0; i <= n; i++)
                {
                    float t = i / (float)n;
                    Vector3 p = Vector3.Lerp(a, c, t) + Vector3.down * (Mathf.Sin(t * Mathf.PI) * .28f);
                    if (i > 0 || seg > 0) fixture[M("Iron")].Box((prev + p) * .5f, new Vector3((p - prev).magnitude, .012f, .012f), Quaternion.FromToRotation(Vector3.right, p - prev));
                    if (i > 0 && i < n) bulbs[M("BulbLit")].Blob(p + Vector3.down * .06f, new Vector3(.04f, .055f, .04f), 6, 4);
                    prev = p;
                }
            }
            mains.Add(PointLight("StringLights", lights, new Vector3(-7.2f, wireY - .25f, zf - .1f), new Color(1f, .6f, .28f), 4.5f, 8));
            mains.Add(PointLight("StringLights", lights, new Vector3(.2f, wireY - .25f, zf - .1f), new Color(1f, .6f, .28f), 4.5f, 8));
            Emit(fixture, "PorchFixtures", world);
            PoweredBulbs(Emit(bulbs, "PorchBulbs", world, ShadowCastingMode.Off));
        }

        // ---------- yard ----------

        static void Lantern(Batch b, Batch glow, Transform parent, Vector3 at)
        {
            Block(b, M("FenceWood"), at + Vector3.up * .8f, new Vector3(.1f, 1.6f, .1f));
            b[M("Iron")].Box(at + new Vector3(0, 1.62f, .18f), new Vector3(.04f, .04f, .4f), Quaternion.identity);
            b[M("Iron")].Box(at + new Vector3(0, 1.55f, .34f), new Vector3(.17f, .03f, .17f), Quaternion.identity);
            b[M("Iron")].Box(at + new Vector3(0, 1.3f, .34f), new Vector3(.15f, .03f, .15f), Quaternion.identity);
            glow[M("LanternGlow")].Box(at + new Vector3(0, 1.42f, .34f), new Vector3(.11f, .2f, .11f), Quaternion.identity);
            var l = PointLight("Lantern", parent, at + new Vector3(0, 1.4f, .34f), new Color(1f, .55f, .2f), 5, 9);
            l.gameObject.AddComponent<Flicker>().amount = .12f;
        }

        static void Yard(Transform world, Transform lights)
        {
            var b = new Batch();
            var glow = new Batch();
            var yard = Group("Yard", world);
            // Picnic table with a bottle, two benches; kettle grill with embers; a cooler.
            Vector3 table = new(.4f, 0, -6.6f);
            Block(b, M("FenceWood"), table + Vector3.up * .74f, new Vector3(1.9f, .05f, .8f));
            foreach (float dx in new[] {-.75f, .75f})
            {
                b[M("FenceWood")].Box(table + new Vector3(dx, .37f, 0), new Vector3(.07f, .74f, .07f), Quaternion.identity);
                foreach (float dz in new[] {-.65f, .65f}) b[M("FenceWood")].Box(table + new Vector3(dx, .22f, dz), new Vector3(.06f, .44f, .06f), Quaternion.identity);
            }
            foreach (float dz in new[] {-.65f, .65f}) Block(b, M("FenceWood"), table + new Vector3(0, .45f, dz), new Vector3(1.9f, .05f, .3f));
            Vector3 grill = new(3.4f, 0, -6.2f);
            b[M("Iron")].Blob(grill + Vector3.up * .82f, new Vector3(.32f, .26f, .32f), 10, 6);
            foreach (int i in new[] {0, 1, 2})
            {
                float a = i * Mathf.PI * 2 / 3;
                Vector3 foot = grill + new Vector3(Mathf.Cos(a) * .3f, 0, Mathf.Sin(a) * .3f);
                b[M("Iron")].Box((foot + grill + Vector3.up * .7f) * .5f, new Vector3(.03f, .72f, .03f), Quaternion.FromToRotation(Vector3.up, grill + Vector3.up * .7f - foot));
            }
            glow[M("Embers")].Box(grill + Vector3.up * .82f + Vector3.back * .27f, new Vector3(.3f, .05f, .04f), Quaternion.identity);
            var ember = PointLight("Grill", yard, grill + new Vector3(0, .85f, -.45f), new Color(1f, .32f, .08f), 2.5f, 4);
            ember.gameObject.AddComponent<Flicker>().amount = .35f;
            Solid(grill + Vector3.up * .5f, new Vector3(.6f, 1, .6f));
            Block(b, M("Cooler"), new Vector3(2.3f, .22f, -4.9f), new Vector3(.62f, .44f, .4f), Quaternion.Euler(0, 18, 0));
            b[M("White")].Box(new Vector3(2.3f, .46f, -4.9f), new Vector3(.64f, .06f, .42f), Quaternion.Euler(0, 18, 0));
            // Firewood stack under a tarp against the west wall.
            var rng = new Random(11);
            for (int row = 0; row < 4; row++)
            for (int i = 0; i < 9; i++)
                b[M("Firewood")].Cylinder(new Vector3(HouseW - 1.2f + (row % 2) * .06f, .1f + row * .19f, 2.6f + i * .3f), .09f + (float)rng.NextDouble() * .02f, .09f, .7f, 6,
                    Quaternion.Euler(0, 0, 90));
            Solid(new Vector3(HouseW - 1.15f, .45f, 3.8f), new Vector3(.8f, .9f, 2.8f));
            b[M("Tarp")].Slab(new Vector3(HouseW - 1.75f, .95f, 2.3f), new Vector3(HouseW - .3f, 1.2f, 2.3f), new Vector3(HouseW - .3f, 1.2f, 5.2f),
                new Vector3(HouseW - 1.75f, .95f, 5.2f), .02f);
            b[M("Tarp")].Quad(new Vector3(HouseW - 1.76f, .95f, 2.3f), new Vector3(HouseW - 1.76f, .95f, 5.2f), new Vector3(HouseW - 1.78f, .4f, 5.1f), new Vector3(HouseW - 1.78f, .35f, 2.4f));
            // Generator pad.
            b[M("Stone")].Box(GeneratorAt + Vector3.up * .03f, new Vector3(1.6f, .06f, 1.2f), Quaternion.identity);
            // Lanterns along the driveway and by the path.
            float mid = (GateW + GateE) * .5f;
            foreach (var p in new[] {new Vector3(mid - 2.4f, 0, -13), new Vector3(mid + 2.4f, 0, -1.5f), new Vector3(-4.4f, 0, -8)})
                Lantern(b, glow, yard, p);
            // Power pole by the road with a wire to the east gable.
            Vector3 pole = new(GateE + 4, 0, LotS - .9f);
            b[M("Firewood")].Cylinder(pole, .14f, .11f, 9, 8);
            Solid(pole + Vector3.up * 4.5f, new Vector3(.3f, 9, .3f));
            b[M("Trim")].Box(pole + Vector3.up * 8.4f, new Vector3(1.6f, .12f, .12f), Quaternion.identity);
            Vector3 from = pole + new Vector3(-.6f, 8.5f, 0), to = new(HouseE + .15f, Ceiling + 1.2f, 4);
            Vector3 last = from;
            for (int i = 1; i <= 16; i++)
            {
                float t = i / 16f;
                Vector3 p = Vector3.Lerp(from, to, t) + Vector3.down * (Mathf.Sin(t * Mathf.PI) * .9f);
                b[M("Rubber")].Box((last + p) * .5f, new Vector3((p - last).magnitude, .025f, .025f), Quaternion.FromToRotation(Vector3.right, p - last));
                last = p;
            }
            // A big broadleaf tree in the west yard and a few pines inside the fence.
            Broadleaf(b, new Vector3(-20, 0, -7), 1.3f, rng);
            Pine(b, new Vector3(-23, 0, 24), 15, rng, true);
            Pine(b, new Vector3(23, 0, 26), 13, rng, true);
            Pine(b, new Vector3(-25, 0, 10), 16, rng, true);
            Emit(b, "Yard", yard);
            Emit(glow, "YardGlow", yard, ShadowCastingMode.Off);
        }

        static void Shed(Transform world, Transform lights)
        {
            var b = new Batch();
            const float x0 = 14, x1 = 20, z0 = 14, z1 = 19, hgt = 2.4f;
            var siding = M("Siding");
            Block(b, M("FloorBoards"), new Vector3((x0 + x1) * .5f, .06f, (z0 + z1) * .5f), new Vector3(x1 - x0, .12f, z1 - z0));
            WallRun(b, siding, new Vector3(x0 - .08f, 0, z0), new Vector3(x1 + .08f, 0, z0), .12f, hgt, .16f);
            WallRun(b, siding, new Vector3(x0 - .08f, 0, z1), new Vector3(x1 + .08f, 0, z1), .12f, hgt + .5f, .16f);
            WallRun(b, siding, new Vector3(x1, 0, z0 + .08f), new Vector3(x1, 0, z1 - .08f), .12f, hgt, .16f);
            WallRun(b, siding, new Vector3(x0, 0, z0 + .08f), new Vector3(x0, 0, z1 - .08f), .12f, hgt, .16f, new Gap(15.8f, 17.3f, 0, 2.05f));
            b[M("Shingles")].Slab(new Vector3(x0 - .4f, hgt + .14f, z0 - .4f), new Vector3(x1 + .4f, hgt + .14f, z0 - .4f),
                new Vector3(x1 + .4f, hgt + .7f, z1 + .4f), new Vector3(x0 - .4f, hgt + .7f, z1 + .4f), .1f);
            DoorFrame(b, new Vector3(x0, .12f, 0), Vector3.forward, 15.8f, 17.3f, 0, 2.05f, .2f);
            // Open door leaf leaning outward, workbench, shelves.
            b[M("DoorWood")].Box(new Vector3(x0 - .65f, 1.15f, 15.65f), new Vector3(1.3f, 2f, .05f), Quaternion.Euler(0, 10, 0));
            Block(b, M("Trim"), new Vector3(18.6f, .55f, z1 - .5f), new Vector3(2.2f, .9f, .7f));
            Block(b, M("Trim"), new Vector3(x1 - .3f, 1.1f, 15.6f), new Vector3(.4f, 2f, 1.6f));
            var bulbs = new Batch();
            bulbs[M("BulbLit")].Blob(new Vector3(16.8f, hgt - .15f, 16.5f), Vector3.one * .07f, 8, 5);
            b[M("Rubber")].Box(new Vector3(16.8f, hgt + .05f, 16.5f), new Vector3(.01f, .3f, .01f), Quaternion.identity);
            mains.Add(PointLight("ShedBulb", lights, new Vector3(16.8f, hgt - .3f, 16.5f), new Color(1f, .66f, .34f), 9, 9, true));
            Emit(b, "Shed", world);
            PoweredBulbs(Emit(bulbs, "ShedBulb", world, ShadowCastingMode.Off));
        }

        static void Van(Transform world)
        {
            var b = new Batch();
            var root = Group("Van", world);
            root.SetPositionAndRotation(VanAt, Quaternion.Euler(0, 172, 0));
            Vector3 L(float x, float y, float z) => new(x, y, z);
            var paint = M("VanPaint");
            b[paint].Box(L(0, 1.25f, -.35f), new Vector3(1.9f, 1.55f, 3.9f), Quaternion.identity);
            b[paint].Box(L(0, .85f, 1.95f), new Vector3(1.88f, .85f, .75f), Quaternion.identity);
            b[paint].Box(L(0, 1.55f, 1.55f), new Vector3(1.86f, .75f, .5f), Quaternion.Euler(28, 0, 0));
            b[M("VanStripe")].Box(L(0, 1.05f, .05f), new Vector3(1.92f, .16f, 4.6f), Quaternion.identity);
            b[M("DarkGlass")].Box(L(0, 1.62f, 1.66f), new Vector3(1.7f, .5f, .3f), Quaternion.Euler(28, 0, 0));
            b[M("DarkGlass")].Box(L(0, 1.62f, -.6f), new Vector3(1.92f, .48f, 3f), Quaternion.identity);
            b[M("DarkGlass")].Box(L(0, 1.55f, -2.31f), new Vector3(1.5f, .5f, .02f), Quaternion.identity);
            b[M("Steel")].Box(L(0, .5f, 2.36f), new Vector3(1.95f, .16f, .12f), Quaternion.identity);
            b[M("Steel")].Box(L(0, .5f, -2.33f), new Vector3(1.95f, .16f, .12f), Quaternion.identity);
            b[M("Rubber")].Box(L(0, .45f, 0), new Vector3(1.7f, .3f, 4.4f), Quaternion.identity);
            b[M("White")].Blob(L(-.62f, .9f, 2.33f), new Vector3(.13f, .13f, .03f), 8, 4);
            b[M("White")].Blob(L(.62f, .9f, 2.33f), new Vector3(.13f, .13f, .03f), 8, 4);
            b[M("Rust")].Box(L(.96f, .62f, -1.4f), new Vector3(.01f, .2f, .6f), Quaternion.identity);
            b[M("Rust")].Box(L(-.96f, .7f, 1.2f), new Vector3(.01f, .25f, .4f), Quaternion.identity);
            b[M("Iron")].Box(L(0, 2.08f, -.4f), new Vector3(1.5f, .05f, 2.6f), Quaternion.identity);
            foreach (float x in new[] {-.86f, .86f})
            foreach (float z in new[] {1.55f, -1.5f})
            {
                b[M("Rubber")].Cylinder(L(x - .13f, .36f, z), .36f, .36f, .26f, 14, Quaternion.Euler(0, 0, -90));
                b[M("Steel")].Cylinder(L(x + (x > 0 ? .14f : -.14f) - .01f, .36f, z), .17f, .17f, .02f, 10, Quaternion.Euler(0, 0, x > 0 ? -90 : 90));
            }
            Emit(b, "Body", root);
            Solid(root.TransformPoint(L(0, 1.1f, 0)), new Vector3(1.95f, 1.9f, 4.75f), root.rotation);
            // Mesh vertices above are in the van's local frame; Emit put them under root, so they follow its transform.
        }

        // ---------- trees and forest ----------

        static void Pine(Batch b, Vector3 at, float height, Random rng, bool caps = false, int tiers = 5)
        {
            float trunkR = .12f + height * .012f;
            b[M("Bark")].Cylinder(at + Vector3.down * .3f, trunkR, trunkR * .45f, height * .75f, 6, null, false);
            float baseY = height * (.18f + (float)rng.NextDouble() * .1f);
            float crown = height - baseY;
            for (int t = 0; t < tiers; t++)
            {
                float k = t / (float)tiers;
                float r = (1 - k) * (height * .19f + (float)rng.NextDouble() * .5f) + .35f;
                float y = baseY + crown * k * .82f;
                float hgt = crown * (.42f - k * .12f);
                Vector3 off = new((float)rng.NextDouble() * .3f - .15f, 0, (float)rng.NextDouble() * .3f - .15f);
                b[M("Needles")].Cone(at + Vector3.up * y + off, r, hgt, 7, (float)rng.NextDouble() * 6, caps || t == 0);
            }
            if (caps) Solid(at + Vector3.up * 1.5f, new Vector3(trunkR * 2, 3, trunkR * 2));
        }

        static void Broadleaf(Batch b, Vector3 at, float scale, Random rng)
        {
            b[M("Bark")].Cylinder(at, .32f * scale, .2f * scale, 4.2f * scale, 8, null, false);
            for (int i = 0; i < 4; i++)
            {
                float a = i * 1.7f;
                var dir = new Vector3(Mathf.Cos(a), 1.3f, Mathf.Sin(a)).normalized;
                b[M("Bark")].Cylinder(at + Vector3.up * 3.4f * scale, .14f * scale, .06f * scale, 2.6f * scale, 6, Quaternion.FromToRotation(Vector3.up, dir), false);
            }
            for (int i = 0; i < 9; i++)
            {
                float a = i * 2.4f, d = i == 0 ? 0 : 1.6f + (float)rng.NextDouble();
                var c = at + new Vector3(Mathf.Cos(a) * d, 5.4f + (float)rng.NextDouble() * 1.8f, Mathf.Sin(a) * d) * scale;
                float r = (1.8f + (float)rng.NextDouble() * .7f) * scale;
                b[M("Leaves")].Blob(c, new Vector3(r, r * .75f, r), 9, 6);
            }
            Solid(at + Vector3.up * 2, new Vector3(.6f * scale, 4, .6f * scale));
        }

        static void Forest(Transform world)
        {
            var root = Group("Forest", world);
            var rng = new Random(1234);
            var chunks = new Dictionary<(int, int), Batch>();
            const float step = 5.2f;
            int count = 0, solid = 0;
            for (float x = -150; x <= 160; x += step)
            for (float z = -130; z <= 165; z += step)
            {
                float px = x + (float)(rng.NextDouble() - .5) * step * .9f, pz = z + (float)(rng.NextDouble() - .5) * step * .9f;
                if (Mathf.Abs(pz - RoadZ) < RoadHalf + 4.2f) continue;
                if (px > LotW - 3.5f && px < LotE + 3.5f && pz > LotS - 3.5f && pz < LotN + 3.5f) continue;
                float edge = Mathf.Max(Mathf.Max(LotW - px, px - LotE), Mathf.Max(LotS - pz, pz - LotN));
                if (rng.NextDouble() > (edge < 45 ? .9 : .62)) continue;
                if (new Vector2(px - HillTop.x, pz - HillTop.z).magnitude < 7) continue;
                float height = 9 + (float)rng.NextDouble() * 9 + (edge > 20 ? 2 : 0);
                var key = (Mathf.FloorToInt(px / 45), Mathf.FloorToInt(pz / 45));
                if (!chunks.TryGetValue(key, out var batch)) chunks[key] = batch = new Batch();
                var at = new Vector3(px, Height(px, pz), pz);
                Pine(batch, at, height, rng, false, edge < 60 ? 5 : 3);
                count++;
                if (new Vector2(px + 3, pz - 8).magnitude < 62)
                {
                    float r = .12f + height * .012f;
                    var go = new GameObject("Trunk");
                    go.transform.SetParent(colliders, false);
                    go.transform.position = at + Vector3.up * 2;
                    var capsule = go.AddComponent<CapsuleCollider>();
                    capsule.radius = r + .05f;
                    capsule.height = 4;
                    solid++;
                }
            }
            foreach (var (key, batch) in chunks) Emit(batch, $"Chunk {key.Item1},{key.Item2}", root, ShadowCastingMode.On, false);
            Debug.Log($"HOMESTEAD forest {count} trees in {chunks.Count} chunks, {solid} trunk colliders");
        }

        static void Tower(Transform world)
        {
            var b = new Batch();
            var root = Group("Lookout", world);
            float baseY = Height(HillTop.x, HillTop.z) - .3f, top = 15;
            Vector3 c = new(HillTop.x, baseY, HillTop.z);
            foreach (var (sx, sz) in new[] {(-1, -1), (1, -1), (1, 1), (-1, 1)})
            {
                Vector3 foot = c + new Vector3(sx * 2.6f, 0, sz * 2.6f), head = c + new Vector3(sx * 1.5f, top, sz * 1.5f);
                b[M("Iron")].Box((foot + head) * .5f, new Vector3(.18f, (head - foot).magnitude, .18f), Quaternion.FromToRotation(Vector3.up, head - foot));
            }
            for (int level = 1; level < 5; level++)
            {
                float y = top * level / 5f, half = Mathf.Lerp(2.6f, 1.5f, level / 5f);
                foreach (var (dx, dz, yaw) in new[] {(0f, -1f, 0f), (0f, 1f, 0f), (-1f, 0f, 90f), (1f, 0f, 90f)})
                    b[M("Iron")].Box(c + new Vector3(dx * half, y, dz * half), new Vector3(half * 2, .1f, .1f), Quaternion.Euler(0, yaw, 0));
            }
            b[M("Siding")].Box(c + Vector3.up * (top + 1.2f), new Vector3(3.6f, 2.4f, 3.6f), Quaternion.identity);
            b[M("WarmWindow")].Box(c + Vector3.up * (top + 1.45f), new Vector3(3.64f, .7f, 3.64f), Quaternion.identity);
            b[M("Shingles")].Cone(c + Vector3.up * (top + 2.4f), 3.1f, 1.6f, 4, Mathf.PI / 4);
            Emit(b, "Tower", root);
            var lightAt = c + Vector3.up * (top + 4.15f);
            var bulb = new Batch();
            bulb[M("RedLit")].Blob(lightAt, Vector3.one * .25f, 8, 5);
            var bulbGo = Emit(bulb, "Beacon", root, ShadowCastingMode.Off);
            var beacon = PointLight("Beacon", root, lightAt, new Color(1f, .08f, .05f), 40, 18);
            var blink = beacon.gameObject.AddComponent<Blink>();
            blink.bulb = bulbGo.GetComponentInChildren<MeshRenderer>();
            blink.litMaterial = M("RedLit");
            blink.darkMaterial = M("RedDark");

            // Chimney smoke above the living room.
            var smoke = new GameObject("ChimneySmoke");
            smoke.transform.SetParent(world, false);
            smoke.transform.SetPositionAndRotation(new Vector3(HouseW - .55f, RidgeY + 1.8f, 6.8f), Quaternion.Euler(-90, 0, 0));
            var ps = smoke.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.startLifetime = 9;
            main.startSpeed = .7f;
            main.startSize = new ParticleSystem.MinMaxCurve(.8f, 1.4f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0, Mathf.PI * 2);
            main.startColor = new Color(.5f, .44f, .46f, .45f);
            main.maxParticles = 80;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.prewarm = true;
            var emission = ps.emission;
            emission.rateOverTime = 4;
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 8;
            shape.radius = .25f;
            var velocity = ps.velocityOverLifetime;
            velocity.enabled = true;
            velocity.space = ParticleSystemSimulationSpace.World;
            velocity.x = new ParticleSystem.MinMaxCurve(.35f, .6f);
            velocity.y = new ParticleSystem.MinMaxCurve(0, 0);
            velocity.z = new ParticleSystem.MinMaxCurve(.1f, .2f);
            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1, AnimationCurve.Linear(0, .6f, 1, 4f));
            var color = ps.colorOverLifetime;
            color.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(new[] {new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1)},
                new[] {new GradientAlphaKey(0, 0), new GradientAlphaKey(1, .15f), new GradientAlphaKey(.6f, .6f), new GradientAlphaKey(0, 1)});
            color.color = gradient;
            var renderer = smoke.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = M("Smoke");
            renderer.shadowCastingMode = ShadowCastingMode.Off;
        }

        // Batch: builds only the game player from the saved scene.
        public static void BuildGame()
        {
            int code = 1;
            try
            {
                var report = UnityEditor.BuildPipeline.BuildPlayer(new BuildPlayerOptions
                {
                    scenes = new[] {ScenePath}, locationPathName = BuildPath, target = BuildTarget.StandaloneWindows64, options = BuildOptions.None
                });
                Debug.Log($"GAME BUILD {report.summary.result} errors {report.summary.totalErrors} size {report.summary.totalSize}");
                if (report.summary.result == UnityEditor.Build.Reporting.BuildResult.Succeeded) code = 0;
            }
            catch (Exception e) {Debug.LogException(e);}
            EditorApplication.Exit(code);
        }

        // ---------- preview ----------

        public static void BatchPreview()
        {
            int code = 1;
            try
            {
                Create();
                Photos();
                code = 0;
            }
            catch (Exception e) {Debug.LogException(e);}
            EditorApplication.Exit(code);
        }

        [MenuItem("Game/Homestead/Take Preview Photos")]
        public static void Photos()
        {
            ShaderUtil.allowAsyncCompilation = false;
            var scene = SceneManager.GetActiveScene().path == ScenePath ? SceneManager.GetActiveScene() : EditorSceneManager.OpenScene(ScenePath);
            Directory.CreateDirectory(PhotoFolder);
            var shots = new (string name, Vector3 at, Vector3 look, float fov)[]
            {
                ("lobby", new Vector3(4.5f, 3, -16), new Vector3(-4, 2.4f, 6), 50),
                ("front", new Vector3(-3, 1.7f, -11), new Vector3(-3, 2.6f, 4), 70),
                ("road", new Vector3(26, 1.6f, -23.5f), new Vector3(-10, 2, -20), 65),
                ("living", new Vector3(-3, Floor + 1.65f, 3), new Vector3(-9, Floor + 1, 7), 74),
                ("kitchen", new Vector3(-1.2f, Floor + 1.65f, 3), new Vector3(5, Floor + .9f, 8), 74),
                ("porch", new Vector3(-8.5f, Floor + 1.6f, .2f), new Vector3(2, Floor + 1.2f, -1), 74),
                ("yard", new Vector3(-9, 1.7f, -12), new Vector3(10, 1.5f, -2), 70),
                ("back", new Vector3(14, 1.7f, 26), new Vector3(-2, 2, 8), 70),
                ("aerial", new Vector3(30, 28, -40), new Vector3(-3, 0, 6), 55),
            };
            var cam = new GameObject("PhotoCamera").AddComponent<Camera>();
            cam.nearClipPlane = .05f;
            cam.farClipPlane = 600;
            var data = cam.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = true;
            data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            const int w = 1280, h = 720;
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            foreach (var (name, at, look, fov) in shots)
            {
                cam.transform.SetPositionAndRotation(at, Quaternion.LookRotation(look - at));
                cam.fieldOfView = fov;
                cam.targetTexture = rt;
                cam.Render();
                cam.Render();
                RenderTexture.active = rt;
                tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                RenderTexture.active = null;
                TextureKit.WriteTga($"{PhotoFolder}/{name}.tga", tex.GetPixels(), w);
            }
            cam.targetTexture = null;
            Object.DestroyImmediate(cam.gameObject);
            Object.DestroyImmediate(rt);
            Object.DestroyImmediate(tex);
            Debug.Log($"HOMESTEAD photos {shots.Length} in {PhotoFolder} (scene {scene.name})");
        }
    }
}
