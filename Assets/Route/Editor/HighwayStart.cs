using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;
namespace Route
{
    [InitializeOnLoad]
    internal static class HighwayStart
    {
        const string Path="Assets/Route/Highway.unity";
        static HighwayStart()
        {
            EditorApplication.delayCall+=OpenIfBlank;
            EditorApplication.playModeStateChanged+=OnPlay;
        }
        static bool Blank()
        {
            var scene=SceneManager.GetActiveScene();
            return scene.IsValid() && scene.isLoaded && scene.path=="" && !scene.isDirty && SceneManager.sceneCount==1;
        }
        static void OpenIfBlank()
        {
            if(!UnityEngine.Application.isBatchMode && !EditorApplication.isPlayingOrWillChangePlaymode && Blank()
                && AssetDatabase.LoadAssetAtPath<SceneAsset>(Path)) EditorSceneManager.OpenScene(Path);
        }
        static void OnPlay(PlayModeStateChange state)
        {
            if(state==PlayModeStateChange.ExitingEditMode && Blank() && !EditorSceneManager.playModeStartScene){
                EditorSceneManager.playModeStartScene=AssetDatabase.LoadAssetAtPath<SceneAsset>(Path);
                SessionState.SetBool("Route.StartedBlank",true);
            }
            if(state==PlayModeStateChange.EnteredEditMode && SessionState.GetBool("Route.StartedBlank",false)){
                EditorSceneManager.playModeStartScene=null;
                SessionState.EraseBool("Route.StartedBlank");
            }
        }
        [MenuItem("Game/Open Highway")]
        static void Open()
        {
            if(!EditorApplication.isPlaying && EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                EditorSceneManager.OpenScene(Path);
        }
    }
}
