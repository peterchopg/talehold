using System;
using UnityEditor;
using UnityEngine;

namespace Talehold.Tools.Editor
{
    /// <summary>
    /// 3D 디오라마 시험(09 9.0.11)의 KayKit·VARCO 모델 가져오기 규칙.
    /// 모든 모델은 공통 색상표 재질을 코드에서 입히므로 내장 재질을 쓰지 않는다.
    /// 캐릭터와 동작은 KayKit Rig_Medium 한 뼈대를 쓰므로 Generic 리그로 클립을 함께 쓴다.
    /// </summary>
    public sealed class DioramaImport : AssetPostprocessor
    {
        public const string Root = "Assets/Art3D/";
        const string GaronModel = Root + "Settlers/Garon.fbx";
        const string FarmPlantClip = Root + "Settlers/Mixamo/FarmPlant.fbx";

        // 반복하는 동작 클립(이름에 들어 있으면 loop). 그 밖은 한 번 재생.
        static readonly string[] LoopWords = { "Idle", "Walk", "Run", "Sit_Chair_Idle", "Sit_Floor_Idle", "Hammer", "Chop", "Dig", "Saw", "Hold", "Carry", "Cheer", "Wave", "Talk", "Eat", "Lie_Idle", "Push", "Pull", "Fishing", "Working", "Interact", "Use_Item", "Seat" };

        void OnPreprocessModel()
        {
            if (!assetPath.StartsWith(Root, StringComparison.Ordinal)) return;
            var imp = (ModelImporter)assetImporter;
            imp.materialImportMode = ModelImporterMaterialImportMode.None;
            imp.importCameras = false;
            imp.importLights = false;
            imp.importBlendShapes = false;
            // VARCO 3D FBX는 Z 위 축으로 나온다: 축 변환을 구워 Y 위로 세운다
            if (assetPath.Contains("/Props/") || assetPath.Contains("/Trial2/")) imp.bakeAxisConversion = true;
            if (IsSettlementHumanoid(assetPath))
            {
                imp.animationType = ModelImporterAnimationType.Human;
                imp.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                imp.importAnimation = true;
                imp.optimizeGameObjects = false;
                return;
            }
            bool character = assetPath.Contains("/Characters/");
            bool anim = assetPath.Contains("/Animations/");
            if ((character || anim) && assetPath.Contains("/Trial2/") && !assetPath.Contains("_unrigged"))
            {
                // VARCO AI 리깅: 사람형 뼈대(Hips·Spine·Neck·Head…) → Humanoid로 클립을 공유한다(09 9.0.5)
                imp.animationType = ModelImporterAnimationType.Human;
                imp.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                imp.importAnimation = true;
                imp.optimizeGameObjects = false;
            }
            else if (character || anim)
            {
                imp.animationType = ModelImporterAnimationType.Generic;
                imp.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                imp.importAnimation = anim;
                imp.optimizeGameObjects = false;
            }
            else
            {
                imp.animationType = ModelImporterAnimationType.None;
                imp.importAnimation = false;
            }
        }

        static bool IsSettlementHumanoid(string path) =>
            path == GaronModel || path == FarmPlantClip ||
            (path.StartsWith(Root + "Settlers/Rig_Medium_", StringComparison.Ordinal) &&
             path.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase));

        void OnPreprocessAnimation()
        {
            if (assetPath == FarmPlantClip)
            {
                var importer = (ModelImporter)assetImporter;
                var takes = importer.defaultClipAnimations;
                foreach (var take in takes)
                {
                    take.loopTime = false;
                    take.lockRootPositionXZ = true;
                    take.lockRootRotation = true;
                }
                if (takes.Length > 0) importer.clipAnimations = takes;
                return;
            }
            if (assetPath == GaronModel)
            {
                var importer = (ModelImporter)assetImporter;
                var takes = importer.defaultClipAnimations;
                foreach (var take in takes)
                    if (take.name == "Take 001") take.loopTime = true;
                if (takes.Length > 0) importer.clipAnimations = takes;
                return;
            }
            if (!assetPath.StartsWith(Root, StringComparison.Ordinal) || !(assetPath.Contains("/Animations/") || (assetPath.Contains("/Trial2/") && assetPath.Contains("/Characters/")))) return;
            var imp = (ModelImporter)assetImporter;
            var clips = imp.defaultClipAnimations;
            if (clips == null || clips.Length == 0) return;
            for (int i = 0; i < clips.Length; i++)
            {
                bool loop = false;
                foreach (var w in LoopWords)
                    if (clips[i].name.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0) { loop = true; break; }
                clips[i].loopTime = loop;
                clips[i].lockRootRotation = true;
                clips[i].lockRootHeightY = true;
                clips[i].lockRootPositionXZ = true;
                clips[i].keepOriginalOrientation = true;
                clips[i].keepOriginalPositionY = true;
                clips[i].keepOriginalPositionXZ = true;
            }
            imp.clipAnimations = clips;
        }

        void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith(Root, StringComparison.Ordinal)) return;
            var imp = (TextureImporter)assetImporter;
            // 색상표·그라디언트 아틀라스: 번짐 없이, 압축 없이
            imp.textureCompression = TextureImporterCompression.Uncompressed;
            imp.mipmapEnabled = !assetPath.Contains("/Palette/");
            imp.filterMode = assetPath.Contains("/Palette/") ? FilterMode.Point : FilterMode.Bilinear;
            imp.wrapMode = assetPath.Contains("/Ground/") ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
            if (assetPath.Contains("/Ground/")) imp.textureCompression = TextureImporterCompression.CompressedHQ;
            if (assetPath.Contains("/UI/")) { imp.textureType = TextureImporterType.Sprite; imp.alphaIsTransparency = true; }
        }
    }
}
