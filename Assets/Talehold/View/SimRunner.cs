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

        [Tooltip("저장이 있으면 시작할 때 이어한다 (메인 메뉴의 \"이어하기\" 전까지, 08 8.8).")]
        [SerializeField] bool resume = true;
        [Tooltip("자동 저장 (02 2.9: 매일 06:00 · 경보 · 전투 보고서 확인 뒤 · 종료 시).")]
        [SerializeField] bool autosave = true;

        [InspectorName("전체 주민 미리보기")]
        [Tooltip("에디터 플레이에서 모든 종족의 주민을 배치한다. 기존 저장은 보존한다.")]
        [SerializeField] bool previewAllResidents;
        bool PreviewCast => Application.isEditor && previewAllResidents;

        double _accumulator;
        double _playSeconds;
        RunPhase _lastPhase;
        long _lastSaveClock = -1;

        /// <summary>시작할 때의 알림(이어하기·불러오기 실패). 없으면 null.</summary>
        public string StartMessage { get; private set; }
        int _speedIndex;

        public GameData Data { get; private set; }
        public World World { get; private set; }
        /// <summary>플레이어의 일시정지(Space·Ⅱ)와 Sim 자동 일시정지.</summary>
        public bool Paused { get; set; }

        readonly System.Collections.Generic.HashSet<string> _holds = new System.Collections.Generic.HashSet<string>();

        /// <summary>창이 열린 동안 시간을 붙든다. 창마다 제 이름으로 붙들고 놓는다 (07 창이 붙드는 멈춤).</summary>
        public void Hold(string who, bool on)
        {
            if (on) _holds.Add(who);
            else _holds.Remove(who);
        }

        public bool Held => _holds.Count > 0 && Front.GameSettings.Current.pauseOnPanels; // 설정에서 끌 수 있다 (07 7.14)

        /// <summary>지금 시간이 멈췄나: 플레이어 일시정지 또는 창의 붙들기.</summary>
        public bool Stopped => Paused || Held;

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

        /// <summary>이번 판이 플레이어의 첫 판인가 (22.7 주민 소개). 프로필 수를 올리기 전 값. 이어하기면 끝낸 판 없이 시작한 판이 하나뿐일 때.</summary>
        public bool FirstRun { get; private set; }

        /// <summary>메뉴의 이어하기로 들어왔나 (22.9 지난 이야기 카드).</summary>
        public bool Resumed { get; private set; }

        /// <summary>시작 화면(22)이 세계를 만들 때까지 기다린다: 데이터만 읽고 런은 만들지 않는다.</summary>
        public bool DeferStart { get; private set; }

        /// <summary>새 판이 쓸 맵 (메뉴 배경, 22.3).</summary>
        public string StartMapId => (string.IsNullOrEmpty(campaignId) || Data?.Campaign(campaignId) == null) ? mapId : Data.Campaign(campaignId).Map;

        /// <summary>미리보기·에디터 도구가 아니면 시작 화면을 쓸 수 있다.</summary>
        public bool CanUseFrontEnd => !PreviewCast;

        void Awake()
        {
            var boot = GetComponent<Main3D.Main3DBootstrap>();
            if (boot != null && boot.WantsFrontEnd && CanUseFrontEnd)
            {
                DeferStart = true;
                LoadData();
                return;
            }
            Begin();
        }

        /// <summary>데이터만 읽는다 (22: 메뉴 동안). 이미 읽었으면 그대로.</summary>
        public bool LoadData()
        {
            if (Data != null) return true;
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            if (!result.IsValid)
            {
                // 데이터 오류가 있으면 런을 시작하지 않는다 (08 8.6). 오류 목록 화면은 이후 작업.
                foreach (var error in result.Errors) Debug.LogError($"[Data] {error}");
                enabled = false;
                return false;
            }
            Data = result.Data;
            Front.GameSettings.Init(Data.Balance.Settings); // 설정 기본값·범위 (07 7.14)
            Front.GameSettings.Current.Apply();
            return true;
        }

        /// <summary>데이터를 읽고 새 런을 만든다(저장이 있고 resume이면 이어한다). 에디터 도구도 이것을 직접 부른다.</summary>
        public bool Begin()
        {
            if (World != null) return true;
            if (!LoadData()) return false;
            if (!PreviewCast && resume && Save.SaveService.Exists && Continue()) return true;
            return StartNew();
        }

        /// <summary>메인 메뉴의 이어하기 (22.3): 저장을 다시 돌린다. 안 되면 false와 StartMessage.</summary>
        public bool Continue()
        {
            if (World != null) return true;
            if (!LoadData() || !Save.SaveService.Exists) return false;
            TryResume();
            if (World == null) return false;
            FirstRun = Front.PlayerProfile.Load(Front.PlayerProfile.DefaultPath).runsStarted <= 1;
            Resumed = true;
            WatchFacts();
            _lastPhase = World.Run.Phase;
            _lastSaveClock = World.Clock.Tick;
            DeferStart = false;
            return true;
        }

        /// <summary>새 런 (시작 화면을 쓰지 않을 때·에디터 도구): 인스펙터 기본값. 시작 화면은 StartRun을 부른다.</summary>
        public bool StartNew()
        {
            if (World != null) return true;
            if (!LoadData()) return false;
            var campaign = string.IsNullOrEmpty(campaignId) ? null : Data.Campaign(campaignId);
            ulong runSeed = campaign?.Seed ?? (ulong)seed; // 데모는 캠페인의 고정 시드 (02 2.11)
            var profile = PreviewCast ? null : Front.PlayerProfile.Load(Front.PlayerProfile.DefaultPath);
            bool tutorialOn = tutorial && (profile?.TutorialByDefault ?? true);
            return Enter(() => NewRun.Create(Data, runSeed, campaign?.Map ?? mapId, startPhase, campaign?.Id, new RunOptions { Tutorial = tutorialOn, PreviewAllResidents = PreviewCast }), profile);
        }

        /// <summary>
        /// 런 준비의 처음 값 (22.6): 인스펙터 캠페인, 새 시드, 온보딩은 프로필 기본값(22.10, 07 7.13).
        /// 인스펙터의 tutorial은 전체 스위치다.
        /// </summary>
        public Front.RunSetupModel NewSetup()
        {
            if (!LoadData()) return null;
            var profile = Front.PlayerProfile.Load(Front.PlayerProfile.DefaultPath);
            return new Front.RunSetupModel(Data, campaignId, FreshSeed(), tutorial && profile.TutorialByDefault) { FallbackMap = mapId };
        }

        /// <summary>새 판의 시드 (22.6): View가 시계로 정한다. Sim 밖이라 플레이어가 적어 넣은 시드와 같은 입력 취급이다.</summary>
        public static ulong FreshSeed() => (ulong)(System.DateTime.UtcNow.Ticks % 1000000000L);

        /// <summary>[부임한다] (= StartRun, 07 7.11): 런 준비가 미리본 것과 같은 인자로 세계를 만든다. 이전 저장은 지운다(슬롯 하나, 02 2.9).</summary>
        public bool StartRun(Front.RunSetupModel setup)
        {
            if (World != null) return true;
            if (setup == null || !LoadData()) return false;
            return Enter(() => setup.Build(RunPhase.Prologue), Front.PlayerProfile.Load(Front.PlayerProfile.DefaultPath)); // 부임 장면부터 (22.7)
        }

        bool Enter(System.Func<World> create, Front.PlayerProfile profile)
        {
            if (DeferStart && autosave && Save.SaveService.Exists) Save.SaveService.Delete();
            DeferStart = false;
            World = create();
            FirstRun = profile?.IsFirstRun ?? false;
            if (profile != null) { profile.RunStarted(); profile.Save(Front.PlayerProfile.DefaultPath); } // 프로필 (22.10)
            WatchFacts();
            _lastPhase = World.Run.Phase;
            return true;
        }

        /// <summary>
        /// 중요도별 자동 일시정지 (07 7.7, 7.14): 생활에서 설정한 중요도 이상 사실이 기록되면 멈춘다.
        /// 중요도 slowDownImportance 이상이면 설정과 무관하게 1×로 떨어뜨린다.
        /// </summary>
        void WatchFacts()
        {
            if (PreviewCast || World == null) return;
            var world = World;
            world.Log.Recorded += e =>
            {
                if (world != World || world.Run.Phase != RunPhase.Life) return;
                if (e.Importance >= Data.Balance.Settings.SlowDownImportance) SpeedIndex = 0;
                if (Front.GameSettings.Current.PausesOn(e.Importance)) Paused = true;
            };
        }

        /// <summary>저장을 다시 돌려 이어한다 (08 8.8 구현 규칙). 안 되면 알리고 새 런.</summary>
        void TryResume()
        {
            try
            {
                var save = Save.SaveService.Read();
                World = Talehold.Sim.Save.SaveBuilder.Load(Data, save);
                _playSeconds = save.PlaySeconds;
                StartMessage = Data.Strings.Get("save.resumed", save.Day.ToString());
            }
            catch (Talehold.Sim.Save.SaveLoadException e)
            {
                World = null;
                StartMessage = Data.Strings.Get(e.ErrorKey);
                Debug.LogWarning($"[Save] {e.Message}");
            }
            catch (System.IO.InvalidDataException e)
            {
                World = null;
                StartMessage = Data.Strings.Get("err.save_corrupt");
                Debug.LogWarning($"[Save] {e.Message}");
            }
            if (StartMessage != null) Debug.Log("[Save] " + StartMessage);
        }

        /// <summary>지금 상태를 저장한다. 저장할 수 없으면 경고만.</summary>
        public void SaveNow()
        {
            if (PreviewCast || World == null || World.Setup == null) return;
            try
            {
                Save.SaveService.Write(Talehold.Sim.Save.SaveBuilder.Build(World, Data, _playSeconds));
                _lastSaveClock = World.Clock.Tick;
            }
            catch (System.Exception e)
            {
                Debug.LogWarning($"[Save] 저장 실패: {e.Message}");
            }
        }

        /// <summary>자동 저장 시점 (02 2.9)과 런 종료 시 저장 삭제. 틱마다.</summary>
        void AfterTick()
        {
            if (PreviewCast) return;
            var phase = World.Run.Phase;
            if (phase == RunPhase.Over && _lastPhase != RunPhase.Over) // 판이 끝났다 → 프로필에 한 줄 (22.10)
            {
                var profile = Front.PlayerProfile.Load(Front.PlayerProfile.DefaultPath);
                profile.RunFinished(Front.PlayerProfile.Summarize(World, Data));
                profile.Save(Front.PlayerProfile.DefaultPath);
            }
            if (autosave && phase == RunPhase.Over && _lastPhase != RunPhase.Over) Save.SaveService.Delete(); // 연대기 확인 → 저장 삭제
            else if (autosave)
            {
                bool due = (phase == RunPhase.WaveAlert && _lastPhase != RunPhase.WaveAlert)
                           || (_lastPhase == RunPhase.BattleResult && phase != RunPhase.BattleResult)
                           || (World.Clock.MinuteOfDay == 6 * SimClock.MinutesPerHour && World.Clock.Tick != _lastSaveClock);
                if (due) SaveNow();
            }
            _lastPhase = phase;
        }

        void OnApplicationQuit()
        {
            if (autosave && World != null && World.Run.Phase != RunPhase.Over) SaveNow(); // 종료 시 저장 (02 2.9)
        }

        void Update()
        {
            if (Stopped || World == null) return;

            _accumulator += Time.unscaledDeltaTime * SpeedMultiplier;
            _playSeconds += Time.unscaledDeltaTime;

            int ticks = 0;
            while (_accumulator >= SecondsPerTick && ticks < maxTicksPerFrame)
            {
                World.Tick();
                AfterTick();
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
