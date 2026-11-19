using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Talehold.Proto.Diorama
{
    /// <summary>
    /// 성능 측정(09 9.0.11 합격 기준 라): 주민 16명(세 명 복제, 색만 다르게) + 적 더미 30명이 걷고 동작하는 상태에서 프레임 시간을 잰다.
    /// 준비 warmup초 뒤 measure초 동안 평균 fps·1% 저점·최저를 재고 파일에 적는다. -dioramaPerf 인자면 재고 끝낸다(개발 빌드용).
    /// </summary>
    public sealed class DioramaPerf : MonoBehaviour
    {
        public GameObject EnemyTemplate;
        public Rect VillageArea = new Rect(3, 6, 22, 10);
        public Rect Board = new Rect(0, 0, 28, 20);

        sealed class Walker
        {
            public DioramaResident r;
            public bool enemy;
            public float timer;
            public uint seed;
        }

        readonly List<Walker> _walkers = new List<Walker>();
        readonly List<float> _frames = new List<float>(4096);
        DioramaDirector _dir;
        bool _running, _quitAfter;
        float _t;
        public string StatusLine { get; private set; } = "P 성능 측정";
        public string Result { get; private set; } = "";

        public void Begin(DioramaDirector dir, bool quitAfter)
        {
            if (_running) return;
            _dir = dir;
            _quitAfter = quitAfter;
            // 모니터 주사율에 묶이지 않은 여유를 재려고 수직 동기화를 끈다
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            Spawn();
            _frames.Clear();
            _t = 0;
            _running = true;
        }

        void Spawn()
        {
            var data = _dir.Data;
            var src = _dir.Residents;
            int extra = Mathf.Max(0, data.perf.residents - src.Length);
            uint seed = 12345;
            for (int i = 0; i < src.Length; i++) _walkers.Add(new Walker { r = src[i], seed = seed += 7919 });
            for (int i = 0; i < extra; i++)
            {
                var proto = src[i % src.Length];
                var go = Instantiate(proto.gameObject, proto.transform.parent);
                go.name = proto.name + "_clone" + i;
                var r = go.GetComponent<DioramaResident>();
                r.Configure(data.walkSpeed, data.turnSpeed, data.crossFade);
                // 색만 다르게: 몸 전체에 옅은 색을 곱한다
                var tint = Color.HSVToRGB((i * 0.13f) % 1f, 0.25f, 1f);
                var mpb = new MaterialPropertyBlock();
                foreach (var smr in go.GetComponentsInChildren<SkinnedMeshRenderer>())
                {
                    smr.GetPropertyBlock(mpb);
                    mpb.SetColor("_BaseColor", tint);
                    smr.SetPropertyBlock(mpb);
                }
                go.transform.position = RandomPoint(VillageArea, ref seed);
                _walkers.Add(new Walker { r = r, seed = seed += 104729 });
            }
            for (int i = 0; i < data.perf.enemies && EnemyTemplate != null; i++)
            {
                var go = Instantiate(EnemyTemplate, EnemyTemplate.transform.parent);
                go.name = "Enemy" + i;
                go.SetActive(true);
                var r = go.GetComponent<DioramaResident>();
                r.Configure(data.walkSpeed * 0.9f, data.turnSpeed, data.crossFade);
                go.transform.position = EdgePoint(ref seed);
                _walkers.Add(new Walker { r = r, enemy = true, seed = seed += 15485863 });
            }
        }

        void Update()
        {
            if (!_running) return;
            float dt = Time.deltaTime;
            for (int i = 0; i < _walkers.Count; i++)
            {
                var w = _walkers[i];
                w.timer -= dt;
                if (w.r.Moving || w.timer > 0) continue;
                // 걷기 ↔ 제자리 동작을 번갈아: 주민은 망치질·괭이질·말하기, 적은 공격
                uint s = w.seed;
                if (Next(ref s) % 2 == 0)
                {
                    var p = w.enemy ? EdgePoint(ref s) : RandomPoint(VillageArea, ref s);
                    w.r.WalkTo(new[] { p }, "idle");
                    w.r.PlayArms(!w.enemy && Next(ref s) % 3 == 0 ? "carry" : "");
                    w.timer = 0.5f;
                }
                else
                {
                    string m = w.enemy ? "attack" : (Next(ref s) % 3) switch { 0 => "hammer", 1 => "dig", _ => "idle" };
                    w.r.PlayBase(m);
                    w.r.PlayArms(!w.enemy && m == "idle" ? "talk" : "");
                    w.timer = 2f + Next(ref s) % 300 / 100f;
                }
                w.seed = s;
            }
            _t += Time.unscaledDeltaTime;
            var perf = _dir.Data.perf;
            if (_t < perf.warmup) { StatusLine = $"측정 준비 {perf.warmup - _t:F1}s (주민 {CountResidents()} · 적 {_walkers.Count - CountResidents()})"; return; }
            if (_t < perf.warmup + perf.measure)
            {
                _frames.Add(Time.unscaledDeltaTime);
                StatusLine = $"측정 중 {perf.warmup + perf.measure - _t:F1}s · 지금 {1f / Mathf.Max(1e-4f, Time.unscaledDeltaTime):F0} fps";
                return;
            }
            if (Result.Length == 0) Finish();
        }

        int CountResidents()
        {
            int n = 0;
            for (int i = 0; i < _walkers.Count; i++) if (!_walkers[i].enemy) n++;
            return n;
        }

        void Finish()
        {
            var sorted = new List<float>(_frames);
            sorted.Sort();
            float sum = 0;
            for (int i = 0; i < sorted.Count; i++) sum += sorted[i];
            float avg = sorted.Count / Mathf.Max(1e-4f, sum);
            int p99 = Mathf.Clamp(Mathf.CeilToInt(sorted.Count * 0.99f) - 1, 0, sorted.Count - 1);
            float low1 = 1f / Mathf.Max(1e-4f, sorted[p99]);
            float min = 1f / Mathf.Max(1e-4f, sorted[sorted.Count - 1]);
            int hitches = 0;
            for (int i = 0; i < sorted.Count; i++) if (sorted[i] > 0.05f) hitches++;
            float median = 1f / Mathf.Max(1e-4f, sorted[sorted.Count / 2]);
            Result = $"주민 {CountResidents()} · 적 {_walkers.Count - CountResidents()} · {Screen.width}x{Screen.height} · " +
                     $"평균 {avg:F1} fps · 중앙값 {median:F1} fps · 1% 저점 {low1:F1} fps · 최저 {min:F1} fps · 50ms 넘는 끊김 {hitches}회 · 프레임 {sorted.Count}개 · " +
                     $"{(Application.isEditor ? "에디터 플레이 모드" : "개발 빌드")} · {SystemInfo.graphicsDeviceName} · {SystemInfo.processorType} · vSync {QualitySettings.vSyncCount}";
            StatusLine = Result;
            Debug.Log("[DioramaPerf] " + Result);
            string path = Application.isEditor ? "Logs/diorama_perf.txt" : Path.Combine(Path.GetDirectoryName(Application.dataPath) ?? ".", "diorama_perf.txt");
            File.AppendAllText(path, System.DateTime.Now.ToString("yyyy-MM-dd HH:mm") + " " + Result + "\n");
            if (_quitAfter)
            {
                // 실행 중 애니메이터가 실제로 도는지 눈으로 확인할 화면 한 장(개발 빌드 옆에 저장)
                ScreenCapture.CaptureScreenshot(Path.Combine(Path.GetDirectoryName(Application.dataPath) ?? ".", "diorama_perf.png"));
                Invoke(nameof(Quit), 1.0f);
            }
        }

        void Quit() { Application.Quit(); }

        static uint Next(ref uint s)
        {
            s ^= s << 13; s ^= s >> 17; s ^= s << 5;
            return s;
        }

        static Vector3 RandomPoint(Rect r, ref uint s)
        {
            float x = r.xMin + Next(ref s) % 1000 / 1000f * r.width;
            float z = r.yMin + Next(ref s) % 1000 / 1000f * r.height;
            return new Vector3(x, 0, z);
        }

        /// <summary>적은 판 가장자리(성벽 밖 자리)를 따라 돈다.</summary>
        Vector3 EdgePoint(ref uint s)
        {
            float u = Next(ref s) % 1000 / 1000f;
            int side = (int)(Next(ref s) % 4);
            float inset = 1.2f;
            switch (side)
            {
                case 0: return new Vector3(Mathf.Lerp(Board.xMin + inset, Board.xMax - inset, u), 0, Board.yMin + inset);
                case 1: return new Vector3(Mathf.Lerp(Board.xMin + inset, Board.xMax - inset, u), 0, Board.yMax - inset);
                case 2: return new Vector3(Board.xMin + inset, 0, Mathf.Lerp(Board.yMin + inset, Board.yMax - inset, u));
                default: return new Vector3(Board.xMax - inset, 0, Mathf.Lerp(Board.yMin + inset, Board.yMax - inset, u));
            }
        }
    }
}
