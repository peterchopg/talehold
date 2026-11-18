using System.IO;
using System.Linq;
using Talehold.Data;
using Talehold.Sim.Run;
using Talehold.View.World3D;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>세 단계의 실제 2D 맵 표시를 같은 카메라로 캡처한다.</summary>
public static class TavernFacadePreview
{
    [MenuItem("Talehold/선술집 성장 화면 캡처")]
    public static void Capture()
    {
        var project = Directory.GetParent(Application.dataPath).FullName;
        var loaded = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
        if (!loaded.IsValid)
            throw new System.InvalidOperationException(string.Join("\n", loaded.Errors.Select(e => e.ToString())));
        var data = loaded.Data;
        var world = NewRun.Create(data, 41UL, "first_winter", RunPhase.Life);
        var host = new GameObject("Tavern preview map");
        var cameraObject = new GameObject("Tavern preview camera");
        var target = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGB32);
        var pixels = new Texture2D(1600, 900, TextureFormat.RGBA32, false);
        var previous = RenderTexture.active;
        try
        {
            var view = host.AddComponent<MapView2D>();
            var camera = cameraObject.AddComponent<Camera>();
            camera.orthographic = true;
            camera.orthographicSize = 8f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color32(118, 133, 57, 255);
            if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urp)
                for (int i = 0; i < urp.rendererDataList.Length; i++)
                    if (urp.rendererDataList[i] is UniversalRendererData)
                    {
                        camera.GetUniversalAdditionalCameraData().SetRenderer(i);
                        break;
                    }
            camera.targetTexture = target;
            var output = Path.Combine(project, "docs", "art", "previews");
            Directory.CreateDirectory(output);
            float defaultOrtho = World3dPlan.RenderSize(1600, 900,
                data.Balance.World3d.DefaultScale, data.Balance.World3d.UnitsPerTexel).ortho;
            for (int level = 1; level <= 3; level++)
            {
                int shownLevel = level;
                MapComposer.Compose(world.Map.Def, world.Map.Facilities.Defs,
                    facility => facility.Id == "tavern" ? shownLevel : world.Map.Facilities.Find(facility.Id)?.Level ?? 0);
                view.Rebuild(world.Map.Def, data.Balance.World3d, data.Balance.PlaceholderArt, data.Furniture);
                var building = world.Map.Def.Buildings.First(b => b.Place == "tavern");
                var center = World2dPlan.ToWorld(building.Rect[0] + (building.Rect[2] - 1) * 0.5f,
                    building.Rect[1] + (building.Rect[3] - 1) * 0.5f);
                cameraObject.transform.position = new Vector3(center.x, center.y + (level == 1 ? 1f : 0f), -10f);
                if (level == 1)
                {
                    view.SetCutawayTarget(World2dPlan.ToWorld(building.Rect[0] - 2, building.Rect[1] - 2));
                    camera.Render();
                    RenderTexture.active = target;
                    pixels.ReadPixels(new Rect(0, 0, 1600, 900), 0, 0);
                    pixels.Apply();
                    File.WriteAllBytes(Path.Combine(output, "tavern_cutaway_lv1_closed.png"), pixels.EncodeToPNG());
                    view.SetCutawayTarget(center);
                    camera.Render();
                    pixels.ReadPixels(new Rect(0, 0, 1600, 900), 0, 0);
                    pixels.Apply();
                    File.WriteAllBytes(Path.Combine(output, "tavern_cutaway_lv1_open.png"), pixels.EncodeToPNG());
                    view.SetCutawayTarget(World2dPlan.ToWorld(building.Rect[0] - 2, building.Rect[1] - 2));
                }
                camera.Render();
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, 1600, 900), 0, 0);
                pixels.Apply();
                File.WriteAllBytes(Path.Combine(output, $"tavern_facade_lv{level}.png"), pixels.EncodeToPNG());
                camera.orthographicSize = defaultOrtho;
                camera.Render();
                pixels.ReadPixels(new Rect(0, 0, 1600, 900), 0, 0);
                pixels.Apply();
                File.WriteAllBytes(Path.Combine(output, $"tavern_facade_lv{level}_default.png"), pixels.EncodeToPNG());
                camera.orthographicSize = 8f;
            }
        }
        finally
        {
            RenderTexture.active = previous;
            Object.DestroyImmediate(target);
            Object.DestroyImmediate(pixels);
            Object.DestroyImmediate(cameraObject);
            Object.DestroyImmediate(host);
        }
    }
}
