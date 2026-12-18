using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Game
{
    public static class StarterScene
    {
        const string ScenePath = "Assets/Scenes/SampleScene.unity";
        const string PlayerPath = "Assets/Game/Player.prefab";

        static Material Paint(string name, string hex)
        {
            var material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            ColorUtility.TryParseHtmlString("#" + hex, out var color);
            material.color = color;
            AssetDatabase.CreateAsset(material, "Assets/Game/" + name + ".mat");
            return material;
        }

        static GameObject Shape(PrimitiveType type, string name, Vector3 at, Vector3 scale, Material material)
        {
            var obj = GameObject.CreatePrimitive(type);
            obj.name = name;
            obj.transform.position = at;
            obj.transform.localScale = scale;
            obj.GetComponent<Renderer>().sharedMaterial = material;
            return obj;
        }

        public static void Create()
        {
            if (AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPath)) return;
            var scene = EditorSceneManager.OpenScene(ScenePath);
            PlayerSettings.productName = "UnityGame";
            var camera = Camera.main;
            camera.transform.position = new Vector3(0, 14, -10);
            camera.transform.LookAt(Vector3.zero);
            camera.orthographic = true;
            camera.orthographicSize = 7;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color32(11, 19, 34, 255);

            var trim = Paint("Trim", "4DBDB4");
            Shape(PrimitiveType.Cube, "Arena", Vector3.down * .25f, new Vector3(12,.5f,12), Paint("Slate","34455D"));
            foreach (int side in new[] { -1, 1 })
            {
                Shape(PrimitiveType.Cube, "Boundary", Vector3.right * (5.95f * side), new Vector3(.1f,.05f,12), trim);
                Shape(PrimitiveType.Cube, "Boundary", Vector3.forward * (5.95f * side), new Vector3(12,.05f,.1f), trim);
            }
            var config = ScriptableObject.CreateInstance<MovementSettings>();
            AssetDatabase.CreateAsset(config, "Assets/Game/Movement.asset");
            var player = Shape(PrimitiveType.Capsule, "Player", Vector3.up, Vector3.one, Paint("Amber","FF982D"));
            player.AddComponent<MovementMotor>().settings = config;
            player.AddComponent<LocalMovement>().controls =
                AssetDatabase.LoadAssetAtPath<InputActionAsset>("Assets/InputSystem_Actions.inputactions");
            var disc = Shape(PrimitiveType.Cylinder, "Moving", Vector3.up * .025f, new Vector3(1.45f,.02f,1.45f), trim);
            Object.DestroyImmediate(disc.GetComponent<Collider>());
            disc.transform.SetParent(player.transform);
            disc.SetActive(false);
            player.AddComponent<MotionIndicator>().indicator = disc;
            PrefabUtility.SaveAsPrefabAssetAndConnect(player, PlayerPath, InteractionMode.AutomatedAction);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            Verify();
        }

        [MenuItem("Game/Verify Starter")]
        public static void Verify()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPath);
            var action = prefab.GetComponent<LocalMovement>().controls.FindAction("Player/Move", true);
            if (action.bindings.Count == 0 || !(GraphicsSettings.defaultRenderPipeline is UniversalRenderPipelineAsset))
                throw new System.Exception("Input or URP setup incomplete");
            var instance = Object.Instantiate(prefab);
            try
            {
                var motor = instance.GetComponent<MovementMotor>();
                int changes = 0;
                motor.MotionChanged += _ => changes++;
                motor.Step(Vector2.one, 0.1f);
                if (!Mathf.Approximately((instance.transform.position - Vector3.up).magnitude, motor.settings.speed * .1f))
                    throw new System.Exception("Diagonal speed");
                motor.Step(Vector2.right, 100);
                motor.Step(Vector2.zero, .1f);
                if (changes != 2 || instance.transform.position.x != motor.settings.arenaLimit)
                    throw new System.Exception("Motion events or boundary");
                Debug.Log("STARTER VERIFIED");
            }
            finally { Object.DestroyImmediate(instance); }
        }
    }
}
