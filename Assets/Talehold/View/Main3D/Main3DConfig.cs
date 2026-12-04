using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Talehold.View.Main3D
{
    /// <summary>view3d.json(09 9.0.12): 시설→외관, 동작→클립, 종족→모델, 키, 카메라 수치.</summary>
    [Serializable]
    public sealed class Main3DConfig
    {
        [Serializable] public sealed class Pair { public string key; public string value; }
        [Serializable] public sealed class NumPair { public string key; public float value; }
        [Serializable]
        public sealed class CameraConfig
        {
            public float fov = 30, pitchNear = 32, pitchDefault = 40, pitchFar = 52;
            public float distNear = 9, distDefault = 24, distFar = 60;
            public float zoomStep = 0.12f, zoomLerp = 10f, rotateSpeed = 90f, panSpeed = 0.9f;
            /// <summary>밤 해 세기와 밤 환경광 배율 (09 9.0.2 밤).</summary>
            public float nightSun = 0.55f, nightAmbient = 1.35f;
            /// <summary>부임 장면 (22.7): 성문 바깥 칸 수, 넓게·가까이 볼 확대(0~1), 사람 사이를 옮겨 가는 초.</summary>
            public float prologueGateTiles = 4f, prologueZoomWide = 0.5f, prologueZoomClose = 0f, prologueMoveSeconds = 1.2f;
            /// <summary>인사·소개 때 기본 각도에 더하는 회전(도). 광장 좌판에 가리지 않는 쪽에서 본다.</summary>
            public float prologueIntroYaw = -70f;
        }

        /// <summary>맵 소품 종류 → 모델 후보(좌표 해시로 고름), 높이, 그림자, 울타리처럼 방향을 따를지.</summary>
        [Serializable]
        public sealed class PropRule
        {
            public string kind;
            public string[] models = new string[0];
            public float height = 1f;
            public bool shadows = true;
            public bool alongDir;
        }

        public PropRule[] props = new PropRule[0];
        public PropRule PropOf(string kind)
        {
            foreach (var p in props) if (p.kind == kind) return p;
            return null;
        }

        /// <summary>생활 화면에서 배경 위에 표시하는 부상 단계 이름.</summary>
        public string severeInjuryLabel = "중상", dyingInjuryLabel = "빈사";

        public Pair[] facades = new Pair[0];
        /// <summary>가구 종류 → 모델 ID(09 9.0.12). 없는 종류는 look 상자.</summary>
        public Pair[] furniture = new Pair[0];
        /// <summary>가구 높이 배율(look.size 높이 × 이 값).</summary>
        public float furnitureScale = 1f;
        /// <summary>외관이 건물 칸을 채우는 비율, 가로·세로 배율 차이 상한, 최대 높이(유닛).</summary>
        public float facadeFill = 0.96f, facadeMaxStretch = 1.35f, facadeMaxHeight = 6.5f;
        /// <summary>가구 종류 → 3D 높이(유닛). 없으면 furniture.json look 높이 × furnitureScale(2D 시기 크기).</summary>
        public NumPair[] furnitureHeights = new NumPair[0];
        public float FurnitureHeight(string type, float lookHeight)
        {
            foreach (var h in furnitureHeights) if (h.key == type) return h.value;
            return lookHeight * furnitureScale;
        }
        /// <summary>열린 건물 허리 벽 높이·두께(유닛), 실내가 열리는 확대 정도(0 가까이 ~ 1 멀리, 15.2).</summary>
        public float interiorWallHeight = 0.55f, interiorWallThickness = 0.32f, interiorZoom = 0.3f;
        /// <summary>고른 주민이 나간 뒤 그 건물을 더 열어 두는 실제 시간(초, 15.2). 문턱을 오갈 때 지붕이 깜박이지 않게 한다.</summary>
        public float openLingerSeconds = 1.5f;
        public string defaultFacade = "canteen";

        /// <summary>조립 건물 치수(09 9.0.6 조립 건물 시험, 유닛). 허리 높이는 열린 단면 벽과 같다.</summary>
        [Serializable]
        public sealed class ModularConfig
        {
            public float wallHeight = 2.9f, waistHeight = 0.55f, wallThickness = 0.32f;
            public float foundationHeight = 0.25f, foundationExtra = 0.12f;
            /// <summary>기둥·들보 굵기: 벽 두께보다 굵어야 벽 밖으로 드러난다.</summary>
            public float postSize = 0.42f; public int postEvery = 2;
            /// <summary>지붕 장식 굵기, 문 앞 계단 높이·깊이.</summary>
            public float trimSize = 0.18f, stepHeight = 0.18f, stepDepth = 0.6f;
            public float roofPitch = 0.85f, roofOverhang = 0.45f, annexDrop = 0.6f, roofUvScale = 0.28f;
            /// <summary>창 간격(칸). postEvery와 같으면 기둥 사이 칸마다 창 하나(기둥과 겹치지 않는다).</summary>
            public int windowEvery = 2;
            public float windowSill = 0.9f, windowHeight = 1.15f, doorHeight = 2.0f;
            public float signHeight = 1.7f, signSize = 1.3f, lanternHeight = 1.5f, lanternSize = 0.6f, chimneyHeight = 1.6f;
            /// <summary>문 여닫기(09 9.0.6): 문짝 높이 비율(문틀 대비), 여는 각도(도, 실내 쪽), 여는 거리(칸), 속도(도/초).</summary>
            public float doorLeafScale = 0.86f, doorOpenAngle = 100f, doorOpenRadius = 1.6f, doorSpeed = 240f;
            /// <summary>문 둘레(09 9.0.6): 문 구멍 반폭(문틀 모델 폭의 절반쯤, 유닛), 문 위 인방 들보 높이.</summary>
            public float doorOpeningHalf = 0.46f, lintelHeight = 0.16f;
            /// <summary>평지붕(09 9.0.6 시설별 양식): 판 두께, 둘레 난간 높이, 총안 사이 솟은 돌(merlon) 높이와 간격(칸).</summary>
            public float flatRoofThickness = 0.2f, parapetHeight = 0.55f, merlonHeight = 0.4f;
            public int merlonEvery = 2;
            /// <summary>모퉁이 탑(평지붕 + cornerTowers): 한 변 길이, 난간 위로 더 솟는 높이(유닛).</summary>
            public float towerSize = 1.7f, towerExtra = 1.4f;
            /// <summary>모퉁이 탑 위 깃발 높이(유닛).</summary>
            public float bannerHeight = 2.4f;

            /// <summary>시설 양식의 치수 덮어쓰기를 얹은 복사본(0이면 기본값 그대로).</summary>
            public ModularConfig WithLook(BuildingLook look)
            {
                var c = (ModularConfig)MemberwiseClone();
                if (look == null) return c;
                if (look.wallHeight > 0f) c.wallHeight = look.wallHeight;
                if (look.roofPitch > 0f) c.roofPitch = look.roofPitch;
                if (look.noWindows) c.windowEvery = 0;
                if (look.noTimber) c.postEvery = 0;
                return c;
            }
        }
        public ModularConfig modular = new ModularConfig();

        /// <summary>공사 표시(09 9.0.6 공사, 2026-11-25): 비계·자재 더미·손수레·빈 부지 표지 모델과 높이, 진행 단계 문턱.</summary>
        [Serializable]
        public sealed class ConstructionLook
        {
            public string scaffold = "piece_scaffold", pile = "material_pile", barrow = "cart", sign = "plot_sign";
            public float scaffoldHeight = 3.2f, pileHeight = 0.8f, barrowHeight = 0.7f, signHeight = 1.2f;
            /// <summary>비계를 둘레 칸마다 몇 칸 간격으로 세울지.</summary>
            public int scaffoldEvery = 2;
            /// <summary>새로 짓는 건물이 드러나는 진행 문턱(0~1): [위 벽, 지붕]. 그 전은 기단·허리 아래 벽만.</summary>
            public float[] stages = { 0.35f, 0.75f };
            /// <summary>현장 자재 더미(20.4 3단계): 받은 자재 비율만큼 판재 묶음을 놓고(높이 bundleHeight), 다 받으면 pile 모델 하나.</summary>
            public string bundle = "hand_planks";
            public int bundles = 3;
            public float bundleHeight = 0.22f;
        }
        public ConstructionLook construction = new ConstructionLook();

        /// <summary>손에 든 물건 하나(20.3): 생활 동작 → 모델, 쥐는 곳(right·left·both·shoulder), 크기(가장 긴 변, 유닛), 뼈 기준 위치(유닛)·회전(도).</summary>
        [Serializable]
        public sealed class HeldItem
        {
            public string motion, model, grip = "right";
            /// <summary>든 도구(Character.Tool, 20.3 1b단계)로 고르는 규칙이면 도구 종류. 동작 규칙보다 먼저 본다.</summary>
            public string item;
            /// <summary>뼈에 맞출 점: center(모델 가운데) · pivot(모델 원점 = VARCO 피벗 바닥, 연장의 손잡이 끝).</summary>
            public string anchor = "center";
            /// <summary>쥐는 점: 모델 자기 좌표 범위 안의 비율(0~1, x·y·z). 있으면 anchor 대신 이 점을 손 뼈에 맞춘다(검 손잡이, 망치 자루 끝).</summary>
            public float[] gripAt;
            public bool HasGrip => gripAt != null && gripAt.Length >= 3;
            public float height = 0.3f;
            public float[] offset = { 0f, 0f, 0f };
            public float[] euler = { 0f, 0f, 0f };
            public Vector3 Offset => offset != null && offset.Length >= 3 ? new Vector3(offset[0], offset[1], offset[2]) : Vector3.zero;
            public Vector3 Euler => euler != null && euler.Length >= 3 ? new Vector3(euler[0], euler[1], euler[2]) : Vector3.zero;
            /// <summary>
            /// 양손 연장(삽 자루): 있으면 매 프레임 동작 뒤에 쥐는 점을 grip 손에 두고 axis(모델 축, 쥐는 점 → 날 끝)가
            /// 이 손(left·right)을 지나게 돌린다. face(모델 축)는 주민 앞쪽을 본다. euler는 이때 쓰지 않는다.
            /// </summary>
            public string aimAt;
            /// <summary>한 손 연장(물뿌리개): 있으면 axis를 주민 기준 이 방향(x 오른쪽·y 위·z 앞)으로 돌린다. aimAt보다 뒤.</summary>
            public float[] aimDir;
            /// <summary>물뿌리기 중반의 방향. 시작과 끝에는 aimDir로 돌아간다.</summary>
            public float[] pourDir, spoutAt;
            public bool AimsAtHand => !string.IsNullOrEmpty(aimAt);
            /// <summary>
            /// 주먹 쥐기(검): 사람형 기준 자세에서 잰 엄지·손가락 방향으로, axis(쥐는 점 → 날 끝)를 손가락과 직각인 엄지 쪽으로,
            /// face를 손가락 쪽으로 돌리고 쥐는 점을 손목에서 손가락 쪽으로 palm(유닛)만큼 옮긴다. euler는 쓰지 않는다.
            /// </summary>
            public bool fist;
            public float palm = 0.07f;
            public bool Aims => AimsAtHand || (aimDir != null && aimDir.Length >= 3);
            /// <summary>두 손을 잇는 방향이 몸 옆쪽과 이만큼(코사인) 이상 나란하면 겨누지 않고 한 손 자세(euler)로 든다. 자루가 몸통을 가로지르지 않게.</summary>
            public float aimMaxSide = 0.8f;
            public float[] axis = { 0f, -1f, 0f };
            public float[] face = { 0f, 0f, 1f };
            public Vector3 Axis => axis != null && axis.Length >= 3 ? new Vector3(axis[0], axis[1], axis[2]) : Vector3.down;
            public Vector3 Face => face != null && face.Length >= 3 ? new Vector3(face[0], face[1], face[2]) : Vector3.forward;
        }
        public HeldItem[] heldItems = new HeldItem[0];

        /// <summary>동작의 손 소품 규칙. 없으면 null(매 프레임 부름, 할당 없음).</summary>
        public HeldItem HeldOf(string motion)
        {
            if (motion == null) return null;
            for (int i = 0; i < heldItems.Length; i++) if (heldItems[i].motion == motion) return heldItems[i];
            return null;
        }

        /// <summary>든 도구의 손 소품 규칙(20.3 1b단계). 없으면 null(매 프레임 부름, 할당 없음).</summary>
        public HeldItem HeldOfItem(string item)
        {
            if (item == null) return null;
            for (int i = 0; i < heldItems.Length; i++) if (heldItems[i].item == item) return heldItems[i];
            return null;
        }

        /// <summary>도구 걸이 보기(20.3 1b단계): 도구 종류 → 빈 걸이 모델, 꽂힌 도구 모델·높이, 칸이 퍼지는 폭(걸이 폭 비율), 바닥에서 띄우는 높이.</summary>
        [Serializable]
        public sealed class ToolRackLook
        {
            public string item, empty, model;
            public float height = 0.9f, spread = 0.7f, lift = 0.1f;
        }
        public ToolRackLook[] toolRacks = new ToolRackLook[0];

        /// <summary>산출 더미 보기(20.4 2단계): 시설 → 양에 따라 놓는 모델들(가득이면 전부), 높이, 칸 안에 퍼지는 폭.</summary>
        [Serializable]
        public sealed class PileLook
        {
            public string facility;
            public string[] models = new string[0];
            public float height = 0.5f, spread = 0.8f;
        }
        public PileLook[] piles = new PileLook[0];

        /// <summary>밭 칸 보기(21.5 묶음 2): 상태별 모델, 작물 → 모델, 높이, 새싹 문턱, 최소 크기, 젖은 흙·시든 작물 색.</summary>
        [Serializable]
        public sealed class FarmPlotLook
        {
            public string tilled, sprout, stubble;
            public Pair[] crops = new Pair[0];
            public Pair[] harvestMotions = new Pair[0];
            public string HarvestMotion(string crop, string fallback)
            {
                foreach (var pair in harvestMotions)
                    if (pair.key == crop) return pair.value;
                return fallback;
            }
            public float plotHeight = 0.25f, cropHeight = 0.7f, sproutUntil = 0.25f, minScale = 0.35f;
            /// <summary>땅에 심기(21 밭 칸 보기): 흙 블록은 높이의 plotSink만큼, 작물 모델은 붙은 흙 부분 cropSink만큼 땅에 묻는다.</summary>
            public float plotSink, cropSink;
            /// <summary>
            /// 그리는 방식: block(흙 블록 모델을 놓는다) · terrain(밭 칸 자리의 지형을 상태별로 칠하고 작물만 심는다, 21 밭 칸 보기).
            /// terrain: 작물에 붙은 흙을 다 묻는 cropSinkGround, 새싹·그루터기 칸 모델을 묻어 끝만 내는 tipSink.
            /// </summary>
            public string style = "block";
            public float cropSinkGround = 0.25f, tipSink = 0.8f;
            /// <summary>
            /// style terrain: 밭 칸 자리의 지형을 상태별로 다시 칠한다(원래 땅 질감을 쓰므로 화풍이 같다).
            /// paintLayers = 실행 중에 기존 층(from) 질감에 색(tint)을 곱해 만드는 새 층, paint = 상태 → "층:비중" 목록.
            /// 상태 이름: tilled · wet · sprout · planted · stubble · withered (묵은 땅은 원래 칠).
            /// </summary>
            public PaintLayer[] paintLayers = new PaintLayer[0];
            public PaintState[] paint = new PaintState[0];
            public string[] PaintOf(string state)
            {
                foreach (var p in paint) if (p.state == state) return p.mix;
                return null;
            }
            public string wetTint, witheredTint;
            public string CropModel(string crop)
            {
                foreach (var p in crops) if (p.key == crop) return p.value;
                return null;
            }
        }
        public FarmPlotLook farmPlots;
        /// <summary>
        /// 잠자기(09-resident-motion-3d L4_Sleep): 침구 자리(beds)에 누울 때 sleepPoses 가운데 주민·밤마다 하나를 고르고,
        /// 몸을 침구 길이 방향·가운데에 맞춘다. sleepPoses[0]은 lie 동작의 기본 클립이다.
        /// </summary>
        public string[] sleepPoses = new string[0];
        public string[] beds = new string[0];
        /// <summary>누운 몸통(엉덩이·가슴·머리 뼈) 가운데 가장 낮은 뼈의 높이. 체형이 다른 동작(KayKit)이 떠 보이지 않게 맞춘다.</summary>
        public float bedRest = 0.15f;

        /// <summary>그 밤의 자세: 주민 ID와 밤 번호(정오에 바뀐다)의 해시. 보기만 고르므로 Sim 무작위 스트림을 쓰지 않는다.</summary>
        public string SleepPose(int characterId, long tick)
        {
            if (sleepPoses == null || sleepPoses.Length == 0) return null;
            long night = (tick + 12 * 60) / (24 * 60);
            unchecked
            {
                uint h = (uint)characterId * 2654435761u ^ (uint)night * 40503u;
                h ^= h >> 13; h *= 0x5bd1e995; h ^= h >> 15;
                return sleepPoses[(int)(h % (uint)sleepPoses.Length)];
            }
        }
        [Serializable] public sealed class PaintLayer { public string name, from, tint; }
        [Serializable] public sealed class PaintState { public string state; public string[] mix = new string[0]; }

        /// <summary>
        /// 재고 그릇 보기(21.5 묶음 3): 품목 재고를 장소의 그릇 소품(빈 모델 ↔ 찬 모델)으로 보인다.
        /// 그릇은 작업 지점에서 가까운 순으로 세우고, i번째 그릇은 재고 − i × perHolder로 단계를 고른다.
        /// </summary>
        [Serializable]
        public sealed class StockStep
        {
            public int min;
            public string model;
            /// <summary>그릇 높이에 곱하는 배율(자루 하나처럼 작은 빈 모델).</summary>
            public float heightScale = 1f;
        }
        [Serializable]
        public sealed class StockHolder
        {
            public string kind;
            public StockStep[] steps = new StockStep[0];
        }
        [Serializable]
        public sealed class StockLook
        {
            public string item, place;
            public int perHolder = 10, radius = 3;
            public StockHolder[] holders = new StockHolder[0];
            public StockHolder HolderOf(string kind)
            {
                foreach (var h in holders) if (h.kind == kind) return h;
                return null;
            }
            /// <summary>index번째 그릇이 보일 단계(min 오름차순, 0번 = 빈 모델).</summary>
            public static int StepIndex(StockStep[] steps, int stock, int index, int perHolder)
            {
                int share = stock - index * perHolder, best = 0;
                for (int i = 0; i < steps.Length; i++) if (steps[i].min <= share) best = i;
                return best;
            }
        }
        public StockLook[] stockLooks = new StockLook[0];

        /// <summary>좌판 위 물건 (13.6 장터 단계 16): 빈 노점 모델 위 판매대 칸에 품목 단계별 소품.</summary>
        [Serializable]
        public sealed class StallGoodsStep
        {
            public int min;
            public string model;
            public float height = 0.25f;
        }
        [Serializable]
        public sealed class StallGoodsItem
        {
            public string item;
            public StallGoodsStep[] steps = new StallGoodsStep[0];
        }
        [Serializable]
        public sealed class StallGoodsLook
        {
            public string furniture, emptyModel;
            /// <summary>판매대 윗면 높이(유닛)와 판매대 폭 방향 칸 위치(노점 오른쪽 축, 유닛), 앞뒤 위치.</summary>
            public float counterHeight = 0.9f, depth;
            public float[] slots = new float[0];
            public StallGoodsItem[] items = new StallGoodsItem[0];
        }
        public StallGoodsLook stallGoods;

        /// <summary>가격판 (13.6 장터 단계 16): 가구 위 lift 높이에 글자판, 카메라 줌이 showZoom을 넘으면 숨김.</summary>
        [Serializable]
        public sealed class PriceBoardLook
        {
            public string furniture, item = "food";
            public float lift = 1.7f, showZoom = 0.65f;
        }
        public PriceBoardLook priceBoard;

        public ToolRackLook RackOf(string item)
        {
            if (item == null) return null;
            for (int i = 0; i < toolRacks.Length; i++) if (toolRacks[i].item == item) return toolRacks[i];
            return null;
        }

        /// <summary>조립 건물 재질 한 가지(09 9.0.6 시설별 양식): 원안 폴더 질감 + 색조(RGB 0~1).</summary>
        [Serializable]
        public sealed class ModularMaterial
        {
            public string id;
            public string texture;
            public float[] tint = { 1f, 1f, 1f };
            /// <summary>질감 반복 배율(1 = 1유닛에 한 장, 0.5 = 2유닛에 한 장). 0이면 1.</summary>
            public float uvScale = 1f;
        }
        public ModularMaterial[] modularMaterials = new ModularMaterial[0];

        /// <summary>시설별 겉모습: style "modular"(조립) 또는 "facade"(통짜 외관), 조립일 때 끼울 부품 모델 ID.</summary>
        [Serializable]
        public sealed class BuildingLook
        {
            public string place;
            public string style = "facade";
            public string door, window, chimney, sign, lantern;
            /// <summary>문틀·문짝(둘 다 있으면 문짝이 여닫힌다, 없으면 door 한 덩어리).</summary>
            public string doorFrame, doorLeaf;
            /// <summary>굴뚝을 세울 가구 종류(그 가구 칸 위 지붕). 없으면 굴뚝 없음.</summary>
            public string chimneyOver;
            /// <summary>재질(modularMaterials ID): 허리 아래 벽, 허리 위 벽·박공, 지붕, 목골조·지붕 장식, 기단·계단. 비우면 기본 재질.</summary>
            public string wallLow, wallHigh, roof, timber, foundation;
            /// <summary>지붕 모양: gable(박공, 기본) · flat(평지붕 + 난간·총안).</summary>
            public string roofShape;
            /// <summary>치수 덮어쓰기(0이면 기본), 창 없음, 목골조 없음.</summary>
            public float wallHeight, roofPitch;
            public bool noWindows, noTimber;
            /// <summary>평지붕 건물의 네 모퉁이에 탑을 세운다(성채).</summary>
            public bool cornerTowers;
            /// <summary>모퉁이 탑 중 문 쪽 두 탑 꼭대기에 세울 깃발 부품. 비우면 없음.</summary>
            public string banner;
            public bool FlatRoof => roofShape == "flat";
        }
        public BuildingLook[] buildingLooks = new BuildingLook[0];
        public BuildingLook LookOf(string place)
        {
            foreach (var l in buildingLooks) if (l.place == place) return l;
            return null;
        }
        public bool IsModular(string place) => LookOf(place)?.style == "modular";

        /// <summary>실내 꾸밈(09 9.0.6, View 전용): 장소별 깔개·곁 소품·모서리·벽 소품.</summary>
        [Serializable]
        public sealed class InteriorDecor
        {
            public string place;
            public string rugUnder;
            public float rugMargin = 1.3f;
        }
        /// <summary>자리 없는 가구가 벽에 붙어 있으면 벽 쪽으로 붙이는 거리(유닛, 09 9.0.6).</summary>
        public float decorInset = 0.22f;
        /// <summary>모델별 정면 보정(도). VARCO가 옆을 정면으로 만든 부품(문틀)을 돌린다.</summary>
        public NumPair[] modelYawFix = new NumPair[0];
        public float ModelYawFix(string id)
        {
            foreach (var p in modelYawFix) if (p.key == id) return p.value;
            return 0f;
        }
        public InteriorDecor[] interiorDecor = new InteriorDecor[0];
        public InteriorDecor DecorOf(string place)
        {
            foreach (var d in interiorDecor) if (d.place == place) return d;
            return null;
        }
        /// <summary>가구 종류 → 자리 칸에 놓을 의자 모델.</summary>
        public Pair[] seatModels = new Pair[0];
        Dictionary<string, string> _seatModels;
        public IReadOnlyDictionary<string, string> SeatModels => _seatModels ??= ToMap(seatModels);
        /// <summary>의자가 놓인 가구의 자리에서 바꿔 쓰는 동작(바닥 앉기 → 의자 앉기, 15.3·09 9.0.6).</summary>
        public Pair[] chairClips = new Pair[0];
        Dictionary<string, string> _chairClips;
        public IReadOnlyDictionary<string, string> ChairClips => _chairClips ??= ToMap(chairClips);
        /// <summary>꾸밈 모델 높이(유닛). 없으면 0.7.</summary>
        public NumPair[] decorHeights = new NumPair[0];
        public float DecorHeight(string model)
        {
            foreach (var h in decorHeights) if (h.key == model) return h.value;
            return 0.7f;
        }
        /// <summary>벽 안면 나무 판 두께, 깔개 높이(유닛).</summary>
        public float wainscotThickness = 0.05f, rugLift = 0.045f;
        public Pair[] clips = new Pair[0];
        public string defaultClip = "Idle";
        /// <summary>
        /// 주민 동작 상태(09 9.0.12). VARCO 애니메이션 스튜디오에서 받은 사람 체형 동작을 Motions/{file}.anim으로 둔다.
        /// hold ≥ 0이면 그 정규화 시점에 멈춘 자세(예: 일어서기 첫 장면 = 누운 자세).
        /// </summary>
        [Serializable]
        public sealed class MotionClip
        {
            public string state;
            public string file;
            public string source;
            public bool loop = true;
            public float speed = 1f;
            public float hold = -1f;
            /// <summary>클립 방향 보정(도). 원본이 옆을 보고 달리는 클립(달리기·부상 걸음)을 앞으로 돌린다.</summary>
            public float yaw;
            /// <summary>원본 클립에서 쓸 구간(초). end ≤ 0이면 끝까지(09 9.0.12: 앉아 마시기에서 마시는 구간만).</summary>
            public float start, end;
            /// <summary>구간을 갔다가 되돌아오게 이어 반복한다(손을 입으로 가져갔다 내리기).</summary>
            public bool pingPong;
        }
        public MotionClip[] motionClips = new MotionClip[0];
        /// <summary>모델 앞 방향 보정(도). Humanoid 가져오기 뒤 -Z를 보고 서므로 180.</summary>
        public float modelYaw = 180f;
        public Pair[] species = new Pair[0];
        public string defaultModel = "mira";
        public NumPair[] heights = new NumPair[0];
        public float defaultHeight = 1.7f;
        public int forestMargin = 12;
        public CameraConfig camera = new CameraConfig();
        public float pickRadius = 40f;
        /// <summary>선택 고리 안·바깥 반지름(유닛).</summary>
        public float ringInner = 0.38f, ringOuter = 0.46f;
        /// <summary>고른 시설 바닥 테 폭(유닛).</summary>
        public float frameWidth = 0.18f;
        /// <summary>마우스 올림 강조 색(16진, 07 7.3 마우스 올림 강조).</summary>
        public string hoverColor = "F1E6CB";
        /// <summary>HUD 팔레트 덮어쓰기(UiTheme 색 이름 → 16진).</summary>
        public Pair[] uiTheme = new Pair[0];
        /// <summary>HUD 양식: "estate"(장원: 상아 종이 판·놋쇠 테·남색 띠) 또는 "parchment".</summary>
        public string uiStyle = "estate";
        /// <summary>제목 글꼴(OS 글꼴 이름 차례대로, 명조). 없으면 본문 글꼴.</summary>
        public string[] uiTitleFonts = new string[0];
        public float headHeight = 2f;

        Dictionary<string, string> _facades, _clips, _species, _furniture;
        Dictionary<string, float> _heights;

        public IReadOnlyDictionary<string, string> Facades => _facades ??= ToMap(facades);
        public IReadOnlyDictionary<string, string> Clips => _clips ??= ToMap(clips);
        public IReadOnlyDictionary<string, string> FurnitureModels => _furniture ??= ToMap(furniture);
        public IReadOnlyDictionary<string, string> Species => _species ??= ToMap(species);
        public float HeightOf(string archetype)
        {
            if (_heights == null)
            {
                _heights = new Dictionary<string, float>();
                foreach (var h in heights) _heights[h.key] = h.value;
            }
            return archetype != null && _heights.TryGetValue(archetype, out var v) ? v : defaultHeight;
        }

        static Dictionary<string, string> ToMap(Pair[] pairs)
        {
            var d = new Dictionary<string, string>();
            foreach (var p in pairs) d[p.key] = p.value;
            return d;
        }

        public static Main3DConfig Parse(string json) => JsonUtility.FromJson<Main3DConfig>(json);

        public static Main3DConfig Load()
        {
            string path = Path.Combine(Application.streamingAssetsPath, "Data", "view3d.json");
            return File.Exists(path) ? Parse(File.ReadAllText(path)) : new Main3DConfig();
        }
    }
}
