using System.IO;
using Talehold.Data;
using Talehold.Sim.Core;
using Talehold.Sim.Run;
using UnityEngine;

namespace Talehold.View
{
    /// <summary>
    /// 실시간으로 시뮬레이션 틱을 돌린다. 프레임과 무관하게 고정 스텝으로 진행한다.
    /// (docs/spec/08-tech-architecture.md 8.4)
    /// </summary>
    [DefaultExecutionOrder(-100)]
    public sealed class SimRunner : MonoBehaviour
    {
        [SerializeField] long seed = 12345;
        [SerializeField] string mapId = "first_winter";
        [Tooltip("붙일 캠페인(웨이브 일정). 비우면 웨이브가 오지 않는다. 발표용 데모는 demo.")]
        [SerializeField] string campaignId = "first_winter";
        [Tooltip("부관 튜토리얼 가이드 사건 (07 7.13).")]
        [SerializeField] bool tutorial = true;
        [Tooltip("프롤로그 화면이 생기기 전까지는 생활 단계에서 바로 시작한다.")]
        [SerializeField] RunPhase startPhase = RunPhase.Life;
        [Tooltip("한 프레임에 처리할 최대 틱 수. 프레임이 크게 끊겨도 따라잡느라 멈추지 않게 한다.")]
        [SerializeField] int maxTicksPerFrame = 240;

        double _accumulator;
        int _speedIndex;

        public GameData Data { get; private set; }
        public World World { get; private set; }
        public bool Paused { get; set; }

        public int SpeedIndex
        {
            get => _speedIndex;
            set => _speedIndex = Mathf.Clamp(value, 0, Data.Balance.SpeedMultipliers.Length - 1);
        }

        public int SpeedMultiplier => Data.Balance.SpeedMultipliers[_speedIndex];

        /// <summary>생활: 1틱 = 게임 1분(하루 90초) · 전투: 1틱 = 전투 1스텝(0.05초) (08 8.4).</summary>
        double SecondsPerTick => World != null && World.Run.Phase == RunPhase.Battle && World.Battle != null
            ? World.Battle.Balance.StepSeconds
            : Data.Balance.SecondsPerGameDay / SimClock.MinutesPerDay;

        /// <summary>다음 틱까지 진행한 비율(0~1). View가 틱 사이를 보간할 때 쓴다.</summary>
        public float TickAlpha => World == null ? 0f : Mathf.Clamp01((float)(_accumulator / SecondsPerTick));

        void Awake() => Begin();

        /// <summary>데이터를 읽고 새 런을 만든다. 에디터 도구도 이것을 직접 부른다.</summary>
        public bool Begin()
        {
            if (World != null) return true;

            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            if (!result.IsValid)
            {
                // 데이터 오류가 있으면 런을 시작하지 않는다 (08 8.6). 오류 목록 화면은 이후 작업.
                foreach (var error in result.Errors) Debug.LogError($"[Data] {error}");
                enabled = false;
                return false;
            }

            Data = result.Data;
            var campaign = string.IsNullOrEmpty(campaignId) ? null : Data.Campaign(campaignId);
            ulong runSeed = campaign?.Seed ?? (ulong)seed; // 데모는 캠페인의 고정 시드 (02 2.11)
            World = NewRun.Create(Data, runSeed, campaign?.Map ?? mapId, startPhase, campaign?.Id, new RunOptions { Tutorial = tutorial });
            return true;
        }

        void Update()
        {
            if (Paused || World == null) return;

            _accumulator += Time.unscaledDeltaTime * SpeedMultiplier;

            int ticks = 0;
            while (_accumulator >= SecondsPerTick && ticks < maxTicksPerFrame)
            {
                World.Tick();
                _accumulator -= SecondsPerTick;
                ticks++;

                // Sim이 자동 일시정지를 요청하면 그 틱까지만 처리하고 멈춘다 (07 7.7).
                if (World.RequestsPause)
                {
                    Paused = true;
                    _accumulator = 0;
                    return;
                }
            }

            if (ticks == maxTicksPerFrame) _accumulator = 0;
        }
    }
}
