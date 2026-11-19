using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Talehold.Proto.Diorama
{
    /// <summary>
    /// 디오라마 시험의 작은 생활 연출(05 장면의 축소판)과 디버그 키.
    /// 가론이 밭 → 대장간 앞(브론과 한마디) → 식당으로 걸어가 앉아 먹고, 미라가 빵 바구니를 들고 와 건넨다.
    /// 키: 1~8 동작(세 명 모두), Tab 주민 고르기 + Shift+숫자 = 그 주민만, F 연출 다시, X 표정, R 지붕(자동/열림/닫힘),
    ///     T/G 시각 ±1시간, P 성능 측정, F1 도움말.
    /// </summary>
    public sealed class DioramaDirector : MonoBehaviour
    {
        public TextAsset DataJson;
        public DioramaCamera CameraRig;
        public DioramaHud Hud;
        public DioramaSky Sky;
        public DioramaPerf Perf;
        public DioramaResident[] Residents = new DioramaResident[0];
        public DioramaBuilding[] Buildings = new DioramaBuilding[0];
        public Transform Anchors;
        public Transform BasketOnTable;
        public bool AutoPlay = true;

        public DioramaData Data { get; private set; }
        readonly Dictionary<string, Transform> _anchors = new Dictionary<string, Transform>();
        int _selected = -1;
        int _roofMode; // 0 자동, 1 열림, 2 닫힘
        Coroutine _scene;
        Slider _time;
        bool _help = true;

        public void Init()
        {
            Data = DioramaData.Parse(DataJson.text);
            _anchors.Clear();
            if (Anchors != null)
                for (int i = 0; i < Anchors.childCount; i++)
                    _anchors[Anchors.GetChild(i).name] = Anchors.GetChild(i);
            CameraRig.Config = Data.camera;
            for (int i = 0; i < Buildings.Length; i++) Buildings[i].Init(CameraRig, Data.cutaway);
            for (int i = 0; i < Residents.Length; i++) Residents[i].Configure(Data.walkSpeed, Data.turnSpeed, Data.crossFade);
            Hud.Init(CameraRig.Cam != null ? CameraRig.Cam : CameraRig.GetComponent<Camera>());
            Sky.LampsOn = Data.time.lampsOn;
            Sky.LampsOff = Data.time.lampsOff;
        }

        void Start()
        {
            Init();
            Sky.Hour = Data.time.start;
            CameraRig.SetZoomImmediate(CameraRig.DefaultZoom01);
            _time = BuildTimeSlider();
            if (AutoPlay) Restart();
            if (Perf != null && System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-dioramaPerf") >= 0)
                Perf.Begin(this, true);
        }

        public Vector3 At(string anchor) => _anchors.TryGetValue(anchor, out var t) ? t.position : Vector3.zero;
        public Quaternion RotAt(string anchor) => _anchors.TryGetValue(anchor, out var t) ? t.rotation : Quaternion.identity;
        public DioramaResident R(string id)
        {
            for (int i = 0; i < Residents.Length; i++) if (Residents[i].Id == id) return Residents[i];
            return null;
        }

        public void Restart()
        {
            if (_scene != null) StopCoroutine(_scene);
            _scene = StartCoroutine(LifeScene());
        }

        /// <summary>연출 시작 위치(스냅샷도 이 배치를 쓴다).</summary>
        public void PlaceStart()
        {
            var garon = R("garon"); var bron = R("bron"); var mira = R("mira");
            Hud.ClearAll();
            Place(garon, "field_work", "dig");
            Place(bron, "anvil_work", "hammer");
            Place(mira, "hearth_work", "idle");
            garon.PlayArms(""); bron.PlayArms(""); mira.PlayArms("");
            garon.SetExpression(0); bron.SetExpression(0); mira.SetExpression(0);
            if (BasketOnTable != null) BasketOnTable.gameObject.SetActive(false);
        }

        void Place(DioramaResident r, string anchor, string motion)
        {
            r.WalkTo(new Vector3[0]);
            r.transform.SetPositionAndRotation(At(anchor), RotAt(anchor));
            r.PlayBase(motion, true);
        }

        IEnumerator LifeScene()
        {
            var garon = R("garon"); var bron = R("bron"); var mira = R("mira");
            PlaceStart();
            Hud.Motive(garon, 0); // 배고픔
            yield return new WaitForSeconds(4f);
            Hud.Say(garon, "배가 고프네…", 2.5f);
            yield return new WaitForSeconds(2f);
            garon.WalkTo(new[] { At("field_gate"), At("smithy_front") }, "idle", RotAt("smithy_front"));
            while (garon.Moving) yield return null;
            garon.PlayArms("talk");
            Hud.Say(garon, "브론, 밥 먹으러 안 가?", 2.6f);
            yield return new WaitForSeconds(2.6f);
            garon.PlayArms("");
            bron.PlayArms("talk");
            bron.PlayBase("idle");
            Hud.Say(bron, "이것만 두드리고 가지.", 2.4f);
            yield return new WaitForSeconds(2.4f);
            bron.PlayArms("");
            bron.PlayBase("hammer");
            garon.WalkTo(new[] { At("path_mid"), At("canteen_door"), At("canteen_in"), At("garon_seat_front"), At("garon_seat") }, "sit", RotAt("garon_seat"));
            while (garon.Moving) yield return null;
            Hud.Say(garon, "미라, 빵 있어?", 2f);
            yield return new WaitForSeconds(1f);
            mira.PlayArms("carry");
            mira.WalkTo(new[] { At("hearth_front"), At("mira_serve") }, "idle", RotAt("mira_serve"));
            while (mira.Moving) yield return null;
            mira.PlayArms("talk");
            Hud.Say(mira, "갓 구운 빵이야.", 2.6f);
            yield return new WaitForSeconds(1.2f);
            mira.PlayArms("");
            if (BasketOnTable != null) BasketOnTable.gameObject.SetActive(true);
            Hud.Motive(garon, -1);
            garon.SetExpression(1); // 기쁨
            garon.PlayArms("eat");
            yield return new WaitForSeconds(1.6f);
            mira.WalkTo(new[] { At("hearth_front"), At("hearth_work") }, "idle", RotAt("hearth_work"));
            yield return new WaitForSeconds(8f);
            Restart();
        }

        void Update()
        {
            var kb = Keyboard.current;
            if (kb == null) return;
            if (kb.f1Key.wasPressedThisFrame) _help = !_help;
            if (kb.fKey.wasPressedThisFrame) Restart();
            if (kb.tabKey.wasPressedThisFrame) _selected = (_selected + 2) % (Residents.Length + 1) - 1;
            if (kb.xKey.wasPressedThisFrame)
                for (int i = 0; i < Residents.Length; i++) Residents[i].SetExpression((Residents[i].Expression + 1) % Mathf.Max(1, Mathf.Max(Residents[i].Faces.Length, Residents[i].ExpressionParts.Length)));
            if (kb.rKey.wasPressedThisFrame)
            {
                _roofMode = (_roofMode + 1) % 3;
                for (int i = 0; i < Buildings.Length; i++)
                    Buildings[i].ForceOpen = _roofMode == 0 ? (bool?)null : _roofMode == 1;
            }
            if (kb.tKey.wasPressedThisFrame) Sky.Hour = Mathf.Repeat(Sky.Hour + 1f, 24f);
            if (kb.gKey.wasPressedThisFrame) Sky.Hour = Mathf.Repeat(Sky.Hour - 1f, 24f);
            if (_time != null && Mathf.Abs(_time.value - Sky.Hour) > 0.01f && !_draggingTime) _time.SetValueWithoutNotify(Sky.Hour);
            if (kb.pKey.wasPressedThisFrame && Perf != null) Perf.Begin(this, false);
            bool shift = kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed;
            for (int k = 0; k < Data.debugKeys.Count; k++)
            {
                var dk = Data.debugKeys[k];
                if (!DigitPressed(kb, dk.key)) continue;
                if (_scene != null) { StopCoroutine(_scene); _scene = null; }
                for (int i = 0; i < Residents.Length; i++)
                {
                    if (shift && _selected >= 0 && i != _selected) continue;
                    Residents[i].WalkTo(new Vector3[0]);
                    Residents[i].PlayBase(dk.@base, true);
                    Residents[i].PlayArms(dk.arms);
                }
            }
            UpdateStatus();
        }

        bool _draggingTime;

        static bool DigitPressed(Keyboard kb, string key)
        {
            if (key == null || key.Length != 1 || key[0] < '0' || key[0] > '9') return false;
            var k = kb[(Key)((int)Key.Digit1 + (key[0] == '0' ? 9 : key[0] - '1'))];
            return k.wasPressedThisFrame;
        }

        void UpdateStatus()
        {
            if (Hud.Status == null) return;
            string sel = _selected < 0 ? "모두" : Residents[_selected].DisplayName;
            string roof = _roofMode == 0 ? "자동" : _roofMode == 1 ? "열림" : "닫힘";
            int h = (int)Sky.Hour, m = (int)((Sky.Hour - h) * 60);
            Hud.Status.text = $"{h:00}:{m:00}  ·  대상 {sel}  ·  지붕 {roof}  ·  " +
                              (Perf != null ? Perf.StatusLine : "");
            if (Hud.Help != null)
            {
                Hud.Help.enabled = _help;
                if (_help && Hud.Help.text.Length == 0) Hud.Help.text = HelpText();
            }
        }

        string HelpText()
        {
            var sb = new System.Text.StringBuilder();
            sb.Append("Q/E·가운데 끌기 회전  N 북쪽  휠 확대  끌기·WASD 이동\n");
            sb.Append("R 지붕  T/G 시각  X 표정  F 연출 다시  P 성능 측정  F1 도움말\n");
            for (int k = 0; k < Data.debugKeys.Count; k++)
            {
                var dk = Data.debugKeys[k];
                var b = Data.Motion(dk.@base);
                var a = string.IsNullOrEmpty(dk.arms) ? null : Data.Motion(dk.arms);
                sb.Append(dk.key).Append(' ').Append(b != null ? b.label : dk.@base);
                if (a != null) sb.Append('+').Append(a.label);
                sb.Append(k % 4 == 3 ? "\n" : "   ");
            }
            sb.Append("Tab 주민 고르기, Shift+숫자 = 고른 주민만");
            return sb.ToString();
        }

        Slider BuildTimeSlider()
        {
            var res = new DefaultControls.Resources();
            var go = DefaultControls.CreateSlider(res);
            var rt = (RectTransform)go.transform;
            rt.SetParent(Hud.Canvas.transform, false);
            rt.anchorMin = rt.anchorMax = new Vector2(1, 0);
            rt.pivot = new Vector2(1, 0);
            rt.anchoredPosition = new Vector2(-24, 24);
            rt.sizeDelta = new Vector2(320, 24);
            var s = go.GetComponent<Slider>();
            s.minValue = 0;
            s.maxValue = 24;
            s.value = Sky.Hour;
            s.onValueChanged.AddListener(v => { Sky.Hour = v; });
            return s;
        }
    }
}
