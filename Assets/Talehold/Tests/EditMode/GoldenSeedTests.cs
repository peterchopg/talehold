using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.Core;
using Talehold.Sim.Run;
using UnityEngine;

namespace Talehold.Tests
{
    /// <summary>
    /// 결정론 지킴이 (08 8.5, 8.12). 고정 시드 3개 × 10일(idle 봇, first_winter, 생활 단계 시작)의 상태 해시.
    /// 해시가 바뀌면 실패한다. 의도한 변경이면 PR에 이유를 적고 아래 표를 실패 메시지의 새 해시로 갱신한다.
    /// </summary>
    public class GoldenSeedTests
    {
        const int GoldenDays = 10;

        /// <summary>시드 → 10일 뒤 상태 해시.</summary>
        static readonly Dictionary<ulong, string> Golden = new Dictionary<ulong, string>
        {
            // 이야기 확장 2차: 뒷말·편 들기·작업 사고·몰래 먹기·첫서리, injure 효과 (17.11, 2026-11-30)
            // 이야기 확장 1차: 전날 밤의 불안·승리의 잔·장례·은혜 갚기·배움을 청함·솜씨 자랑·시샘·모닥불·수군거림, 선물받음 말 걸기 가산 (17.10, 2026-11-30)
            // 작은 연결 (2026-11-30): 함께 일할 때 대화의 원인 = 배치 명령, 찾아가기를 마치며 위로, 틀어박힘 → 친구의 걱정, 맞수·눈엣가시 기분 (05 5.4, 04 L13·4.15, 03 3.9)
            // 함께 일할 때 잡담·가르침·마찰 확률이 호감·존경·앙금을 따른다 (05 5.4, 18.5 '고정 판정', 2026-11-30)
            // 언쟁·폭발이 번질 확률 × (1 + 둘 사이 앙금 강도/100) (05 5.3, 18.5 '번짐 확률 고정', 2026-11-30). 시드 1·2는 10일 안에 번짐 판정이 없어 그대로
            // 태업 사실의 원인에 직무 대신 고른 결정의 원인(없으면 직무 배치 명령)을 건다 (04 4.9, 18.5 실측 '원인 없음 94%', 2026-11-30)
            // 조용한 친절·곳간 걱정·잔치 제안에 근거 사실을 문으로 (17.8, 18.5 사전·점검 '근거 약한 문', 2026-11-30). 시드 1·2는 10일 안에 닿지 않아 그대로
            // 친구의 스트레스 90·빈털터리 사실이 걱정을 키운다 (04 4.15, 18.5 사전·점검 '끝나는 사건', 2026-11-30)
            // 언쟁 해결 30%도 성공 판정 보정·받는 쪽 성격을 받는다 (05 5.3, 18.5 사전·점검 '고정 판정', 2026-11-30)
            // 좋아하는 일을 함(열정 직무 근무 중 +8)·친구가 죽음(−25, 10일) 기분 요인을 붙이고 애도의 기분 −10을 뺀다 (03 3.8·3.9, 18.5 사전·점검, 2026-11-30)
            // 밭고랑 윗줄 y 10→11, 밭 울타리가 밭고랑을 감싼다 (21.5 묶음 2, 2026-11-26)
            // 울타리 벽·마주쳐 비키기 (15, 21.5 묶음 1, 2026-11-26)
            // 수확 더미와 나르기: 수확은 밭 곁 더미에, 주민이 시장으로 나른다 (20.4 2단계, 2026-11-26). 시드 1은 농부가 없어 그대로
            // 훈련장 무기 걸이 (39,53)→(40,54)·상자 (49,54)→(48,54): 배치 편집으로 옮김 (09 9.0.12, 2026-11-26)
            // 도구 꺼내기·돌려놓기: 훈련장 걸이에서 검을 꺼내 들고 돌려놓는다 (20.3 1b단계, 2026-11-26)
            // 치료 거리 1.5칸 (04 단계 9b 화면 손질, 2026-11-24)
            // 치료 (04 단계 9b, 2026-11-24): 빈사는 쓰러져 기다림, 중상 사망 판정
            // 자기 식량 먹기·식량 남음 할인 (2026-11-24)
            // 굶주림 (2026-11-24): 잠든 동안 배고픔 ×0.5, 장사꾼 생활비 남기기, 빈털터리 사실
            // 새 상호작용 대사 (돕기·폭발·화해·사과, 2026-11-24): 대사 고르기가 무작위를 쓴다
            // 앞선 대화에 따른 선택, 원인 기록, 갈등의 사교 효과와 말풍선 화자가 바뀐다 (05 5.3·5.9).
            // 사과의 화제와 말투를 이전 가해 사실에 맞춰 조합하고 기록한다 (05 5.9).
            // 가까운 생활 상호작용에서 관찰 주민별 부상·회복을 사실로 남긴다 (05 5.3.3).
            // 위 세 줄의 해시는 Unity 밖(.NET)에서 구해 Unity 실행과 달랐다. Unity EditMode 실행 값으로 고친다 (2026-11-25).
            // 거절당한 시도자 사교 −5, 성공한 잡담의 즐거운 대화 +5 (05 5.3, 2026-11-25)
            // 거절당한 시도자→상대 호감 −2, 성격 배수 (05 5.3, 2026-11-25)
            // 관계별 사교 회복, 친구 수 기분 요인 (03 3.9·05 5.3, 2026-11-25)
            // 신뢰 길: 성공한 잡담 신뢰 +1, 함께 일한 6시간마다 신뢰 +1 (05 5.1·5.4, 2026-11-25)
            // 곁에 있기만 해도: 친구와 같은 곳에서 먹고 쉬고 일하면 사교 +1/친구/시간, 최대 +3 (05 5.4, 2026-11-25)
            // 아는 사이까지 확장: 친구 +2, 호감 0 이상인 아는 사이 +0.5, 최대 +4 (05 5.4, 2026-11-25)
            // 같은 일터로 인정: 직무 행동 중이면 일감 사이를 걸어도 함께 일한다 (05 5.4, 2026-11-25)
            // 손님도 곁으로 인정: 일하는 사람과 4칸 안에서 먹거나 쉬는 사람은 서로 곁 (05 5.4, 2026-11-25)
            // 곁은 공간으로: 행동 장소(시설)가 같으면 곁, 걷거나 제자리면 4칸 (05 5.4, 2026-11-25)
            // 직무 일과표: 요리사는 손님 끼니 때, 선술집 주인은 저녁에 일한다 (02 2.4, 13.4, 2026-11-25)
            // 시설별 실내 꾸밈(길 지키기·밀도 상한)과 사람을 피하는 우회 탐색 상한 (15.3, 2026-11-25)
            // 야외 장소: 실내 작업장 곁 소품을 빼고 시장·훈련장 곁 소품을 바꿈, 마당에 나무 없음 (09 9.0.6, 2026-11-25)
            // 장터 1: 노점 상인·손님 자리, 16시 좌판 주인과 저녁 장(L17), 근무 시작 재료 장보기(L18), 노점 날식량 끼니 (13.6, 2026-11-27)
            // 장터 보기: 노점을 옆으로 돌림(상인 서·손님 동)·가격판 가구 칸 (13.6, 2026-11-27 단계 16)
            // 넓은 광장 장터: 부지 11×10·노점 3/6/8·성 안 나무 0.02·시장 재고 그릇을 가구로 (13.6, 2026-11-27 단계 16b)
            // 짓는 자리와 일자리 단계 2: 시작 시설 4개(성·시장·숙소·식당), 일터 없는 시작 직무 → 기본 일, 짓는 자리 나무 베기, 빈 시설 곁 소품 없음 (23.4, 16.6, 2026-12-01)
            // 짓는 자리와 일자리 단계 3: 잠긴 시설 일곱과 열림 판정(런 시작·06:00) (23.5, 2026-12-01)
            // 빈 야외 부지의 울타리·경로 제거와 검술 도구 대기(23 야외 시설, 04 L2·L14).
            // 성밖 채집 근무: 실제 경로 이동, 벌목·채석, 발견물과 입고가 10일 상태를 바꾼다.
            // 병목에서의 양보와 일터 자리 선택으로 10일 동안의 주민 동선과 작업 시각이 달라진다.
            // 일상 채집 자재가 채집꾼 소유로 시장에 위탁되면서 재고·거래와 주민 행동이 달라진다.
            // 여러 채집꾼의 독립 경로·위탁 재고와 통행 양보를 반영한 10일 상태.
            // Canteen portions, full farm and harvestable fruit (2026-12-03).
            // Autonomous job petitions and edible fruit change the ten-day economy.
            // 성 밖 채집 근무도 함께 일하기에 든다(같은 구역끼리): 함께 일한 시간·정시 잡담·신뢰가 다시 쌓인다 (05 5.4, 2026-12-05)
            // 위 줄의 시드 1·3은 32비트 Mono(mono.exe)로 구해 Unity 실행과 달랐다. Unity EditMode 실행 값으로 고친다 (2026-12-05).
            // 스토리렛 장부(발생 기록·마지막 발생·배역 쿨다운)가 World의 상태가 되어 상태 해시에 든다 (08 8.5, 2026-12-05).
            // 판의 진행은 그대로다(헤드리스 6시드 × 10일 결과가 해시 칸만 다르다). Unity EditMode 실행 값이다.
            // 성주의 짬과 자리 뼈대: 상태 해시 끝에 lord·occasions·reserved-seats·promises 줄이 붙고, 짬이 차는 06:00마다 AttentionRefilled 사실이 남는다 (24.3·24.14 단계 1a, 2026-12-05)
            // 함께 먹는 자리: 같은 식탁에 앉은 둘의 밥상머리 이야기·마찰 판정이 Social 스트림을 더 뽑는다, 친구 없음 요인은 9일째부터 (05 5.4, 03 3.9, 2026-12-05)
            // 위 두 줄을 합친 값이다. Unity EditMode 실행 값이다(Unity 밖 빠른 고리 값과 같다).
            [1] = "d73454bb08be527e",
            [2] = "ea2f3ddde41a1a1c",
            [3] = "7830b63b7c88f3f3",
        };

        static GameData _data;

        [OneTimeSetUp]
        public void LoadData()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            _data = result.Data;
        }

        [Test]
        public void Golden_TenDayHashesUnchanged([Values(1UL, 2UL, 3UL)] ulong seed)
        {
            var m = HeadlessRun.Run(_data, seed, GoldenDays, new IdleBot());
            Assert.AreEqual(Golden[seed], m.StateHash,
                $"시드 {seed}의 10일 상태 해시가 바뀌었다. 의도한 변경이면 PR에 이유를 적고 GoldenSeedTests 표를 \"{m.StateHash}\"로 갱신한다 (08 8.12).");
        }

        [Test]
        public void Determinism_SameSeedSameHash()
        {
            var a = HeadlessRun.Run(_data, 7UL, 2, new IdleBot());
            var b = HeadlessRun.Run(_data, 7UL, 2, new IdleBot());
            Assert.AreEqual(a.StateHash, b.StateHash);
            Assert.AreNotEqual(a.StateHash, HeadlessRun.Run(_data, 8UL, 2, new IdleBot()).StateHash, "시드가 다르면 다르다");
        }

        [Test]
        public void Hash_SeesSmallStateChanges()
        {
            var w = HeadlessRun.Create(_data, 1UL);
            string before = StateHasher.HashText(w);
            w.Characters.All[0].Needs[0] -= 0.0001f;
            Assert.AreNotEqual(before, StateHasher.HashText(w), "실수는 비트 그대로 해시한다");
            Assert.AreEqual(0xaf63dc4c8601ec8cUL, StateHasher.Fnv1a64(new[] { (byte)'a' }), "FNV-1a 64 표준 값");
        }

        [Test]
        public void Headless_MetricsAndReportsAreConsistent()
        {
            var runs = new[] { HeadlessRun.Run(_data, 1UL, 1, Bots.Create("idle", _data)), HeadlessRun.Run(_data, 2UL, 1, Bots.Create("basic", _data)) };
            foreach (var r in runs)
            {
                Assert.AreEqual(1.0, r.ActionMinutes.Keys.Sum(k => r.ActionShare(k)), 1e-9, "행동 비율 합 = 1");
                Assert.AreEqual(r.Residents * (long)SimClock.MinutesPerDay, r.ActionMinutes.Values.Sum(), "모든 주민·분을 센다");
                Assert.AreEqual("Life", r.FinalPhase);
            }
            string csv = HeadlessRun.Csv(runs);
            Assert.AreEqual(3, csv.Trim().Split('\n').Length, "머리글 + 시드 2줄");
            StringAssert.StartsWith("seed,bot,days", csv);
            StringAssert.Contains("share_L1_Work", csv);
            StringAssert.Contains("| 평균 스트레스 |", HeadlessRun.Summary(runs));
            Assert.Throws<System.ArgumentException>(() => Bots.Create("genius", _data));
        }
    }
}
