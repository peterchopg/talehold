using System.Linq;
using Talehold.View;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[InitializeOnLoad]
static class MixamoFarmProbeTemporary
{
    static MixamoFarmProbeTemporary()
    {
        EditorApplication.delayCall += () =>
        {
            if (!EditorApplication.isPlayingOrWillChangePlaymode)
                EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>("Assets/Scenes/MixamoFarmTemporary.unity");
        };
        EditorApplication.update += Monitor;
        EditorApplication.playModeStateChanged += state =>
        {
            if (state == PlayModeStateChange.EnteredEditMode)
                EditorSceneManager.playModeStartScene = null;
        };
    }

    static float first = -1f;
    static float initialHeight;
    static bool logged;
    static SimRunner runner;
    static void Monitor()
    {
        if (!EditorApplication.isPlaying || logged) return;
        if (runner == null)
        {
            runner = Object.FindFirstObjectByType<SimRunner>();
            if (runner == null || runner.World == null) return;
            runner.SpeedIndex = 2;
        }
        var garon = runner.World.Characters.All.FirstOrDefault(c => c.ArchetypeId == "garon");
        var action = garon?.Action;
        if (action?.FarmTask?.Work != Talehold.Sim.Economy.FarmWork.Plant || !action.Performing || action.Completed) return;
        var root = GameObject.Find($"Resident {garon.Id.Value} {garon.Name}");
        var rig = root?.GetComponentInChildren<Animator>();
        if (rig == null || !rig.GetCurrentAnimatorStateInfo(0).IsName("Base Layer.farm_plant")) return;
        var clip = rig.GetCurrentAnimatorClipInfo(0).FirstOrDefault().clip;
        if (clip?.name != "mixamo.com") return;
        float t = rig.GetFloat("farmPlantProgress");
        float head = rig.GetBoneTransform(HumanBodyBones.Head).position.y;
        if (first < 0f)
        {
            first = t;
            initialHeight = head;
            Debug.Log($"FarmPlantPlayFirst tick={runner.World.Clock.Tick} progress={first:F2} head={head:F2}");
        }
        if (t < first + 0.20f) return;
        Vector3 plotVector = new Vector3(action.FarmTask.Value.Plot.X - garon.Position.X, 0, garon.Position.Y - action.FarmTask.Value.Plot.Y);
        if (plotVector.sqrMagnitude < 0.01f) return;
        Debug.Log($"FarmPlantPlay PASS humanoid={clip.humanMotion} progress={first:F2}->{t:F2} head={initialHeight:F2}->{head:F2} arms={rig.GetLayerWeight(1)} facing={Vector3.Dot(root.transform.forward, plotVector.normalized):F3}");
        logged = true;
        runner.Paused = true;
        var camera = Object.FindFirstObjectByType<Talehold.View.World3D.PixelCamera>();
        if (camera != null) camera.Target = root.transform.position;
    }
}

