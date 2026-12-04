using System.Collections.Generic;
using Talehold.Data;
using Talehold.View.Portraits;
using UnityEngine;

namespace Talehold.View.BattleProto.Trial
{
    /// <summary>
    /// 시험의 장 전투 화면의 필살기 컷신 연결(시험삼아): 시뮬의 SkillCasts(육성한 주민의 능력 발동)를 세어,
    /// 그 인물의 UltimateEvery번째 발동마다 필살기 컷신을 띄운다. 컷신 동안 전투는 CutInSlowMo배(0이면 멈춤)이고 카메라가 시전자에게 당겨진다.
    /// 너무 잦지 않게 컷신 사이는 전투 시간 CutInGap초 이상. 결과에는 영향 없음(보여 주기만).
    /// </summary>
    public sealed partial class TrialScreen
    {
        SkillCutIn _cutIn;
        TrialSim _castSim;
        int _castSeen;
        float _lastCutIn = -999f;
        readonly Dictionary<int, int> _unitCasts = new Dictionary<int, int>();
        TrialUnit _ultUnit;

        /// <summary>필살기 컷신 중(부대 지도전이 교전 진행을 멈출 때도 본다).</summary>
        public bool CutInActive => _cutIn != null && _cutIn.Active;
        public float CutInSlowMo => _cfg != null ? _cfg.CutInSlowMo : 1f;

        void UpdateCutIns()
        {
            if (_sim == null) return;
            if (_sim != _castSim) // 새 전투
            {
                _castSim = _sim;
                _castSeen = _sim.SkillCasts.Count; // 이전 기록은 띄우지 않는다
                _lastCutIn = -999f;
                _unitCasts.Clear();
                _ultUnit = null;
                if (_cutIn != null) _cutIn.Clear();
            }
            if (!CutInActive) _ultUnit = null;
            var casts = _sim.SkillCasts;
            if (!_cfg.CutInEnabled || _phase != Phase.Fight) { _castSeen = casts.Count; return; }
            while (_castSeen < casts.Count)
            {
                var c = casts[_castSeen++];
                if (c.Unit == null) continue;
                _unitCasts.TryGetValue(c.Unit.Id, out int n);
                _unitCasts[c.Unit.Id] = ++n;
                if (n % Mathf.Max(1, _cfg.UltimateEvery) != 0) continue; // 이번 발동은 필살기가 아니다
                if (!c.Unit.Alive || CutInActive) continue;
                if (c.Time - _lastCutIn < _cfg.CutInGap) continue;
                var member = _watchMember != null ? _watchMember(c.Unit) : _state?.MemberOf(c.Unit);
                if (member == null || member.Recruit) continue; // 육성한 주민만
                _lastCutIn = c.Time;
                if (_cutIn == null) _cutIn = SkillCutIn.Create(_root);
                _ultUnit = c.Unit;
                _cutIn.Play(new SkillCutIn.Shot
                {
                    Portrait = PortraitOf(member),
                    Name = $"{member.Name} · {_cfg.Classes.Find(k => k.Id == c.Unit.Class?.Id)?.Name ?? ""} Lv{c.Unit.Level}",
                    Skill = _cfg.SkillName(c.Ability, c.Unit.Variant),
                    Shout = Shout(c.Ability, c.Time),
                }, _cfg.CutInSeconds);
                break; // 한 프레임에 하나
            }
        }

        /// <summary>컷신 동안 카메라가 비출 시전자 위치(진행 10~85% 사이). 없으면 null.</summary>
        Vector3? UltimateFocus()
        {
            if (_ultUnit == null || !CutInActive) return null;
            float p = _cutIn.Progress;
            if (p < 0.02f || p > 0.85f) return null;
            return _figs.TryGetValue(_ultUnit.Id, out var f) && f.Root != null ? f.Root.position : (Vector3?)null;
        }

        Sprite PortraitOf(TrialMember m)
        {
            if (m?.ArchetypeId == null) return null;
            return Art.ArtRegistry.Current?.Portrait(m.ArchetypeId, EmotionIds.Anger)
                   ?? PlaceholderPortrait.Get(_data.Balance.PlaceholderArt, m.ArchetypeId, m.RaceId, null, EmotionIds.Anger);
        }

        /// <summary>외침: 대사 트리거 "cutin_능력", 없으면 "cutin". 고르기는 시각 해시(그리기만, 결과와 무관).</summary>
        string Shout(string ability, float time)
        {
            var def = _cfg.Lines.Find(l => l.Trigger == "cutin_" + ability) ?? _cfg.Lines.Find(l => l.Trigger == "cutin");
            if (def == null || def.Lines.Count == 0) return "간다!";
            int i = (int)(((uint)(time * 1000f) * 7919u) % (uint)def.Lines.Count);
            return def.Lines[i];
        }
    }
}
