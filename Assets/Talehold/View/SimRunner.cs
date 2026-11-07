using System.IO;
using Talehold.Data;
using Talehold.Sim.Core;
using UnityEngine;

namespace Talehold.View
{
    /// <summary>
    /// 실시간으로 시뮬레이션 틱을 돌린다. 프레임과 무관하게 고정 스텝으로 진행한다.
    /// (docs/spec/08-tech-architecture.md 8.4)
    /// </summary>
    public sealed class SimRunner : MonoBehaviour
    {
        [SerializeField] long seed = 12345;
        [Tooltip("한 프레임에 처리할 최대 틱 수. 프레임이 크게 끊겨도 따라잡느라 멈추지 않게 한다.")]
        [SerializeField] int maxTicksPerFrame = 240;

        BalanceDef _balance;
        double _accumulator;
        int _speedIndex;

        public World World { get; private set; }
        public bool Paused { get; set; }

        public int SpeedIndex
        {
            get => _speedIndex;
            set => _speedIndex = Mathf.Clamp(value, 0, _balance.SpeedMultipliers.Length - 1);
        }

        public int SpeedMultiplier => _balance.SpeedMultipliers[_speedIndex];

        void Awake()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            if (!result.IsValid)
            {
                // 데이터 오류가 있으면 런을 시작하지 않는다 (08 8.6). 오류 목록 화면은 W2 이후.
                foreach (var error in result.Errors) Debug.LogError($"[Data] {error}");
                enabled = false;
                return;
            }

            _balance = result.Data.Balance;
            World = new World((ulong)seed, (long)_balance.StartHour * SimClock.MinutesPerHour);
        }

        void Update()
        {
            if (Paused || World == null) return;

            double secondsPerTick = _balance.SecondsPerGameDay / SimClock.MinutesPerDay;
            _accumulator += Time.unscaledDeltaTime * SpeedMultiplier;

            int ticks = 0;
            while (_accumulator >= secondsPerTick && ticks < maxTicksPerFrame)
            {
                World.Tick();
                _accumulator -= secondsPerTick;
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
