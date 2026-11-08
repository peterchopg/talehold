using System.Collections.Generic;
using System.Linq;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Events;
using UnityEngine;

namespace Talehold.View.Events
{
    /// <summary>
    /// 화이트박스 결정 창·알림함 (07 7.6 화이트박스). urgent는 바로 열리고, 상단 바의 [알림함 n]이 request 목록을 연다.
    /// 상태는 ChooseDecision Command로만 바꾼다.
    /// </summary>
    public sealed class DecisionPanel : MonoBehaviour
    {
        SimRunner _runner;
        GameData _data;
        bool _inboxOpen;
        int? _open;

        public void Build(SimRunner runner)
        {
            _runner = runner;
            _data = runner.Data;
        }

        /// <summary>선택지에 대한 주민 반응 미리보기 (3.11 반응 부호): 좋아함·싫어함 이름.</summary>
        public static (List<string> likes, List<string> dislikes) Preview(World world, DecisionChoiceDef choice)
        {
            var likes = new List<string>();
            var dislikes = new List<string>();
            foreach (var c in world.Characters.All.Where(c => c.Status == CharacterStatus.Active).OrderBy(c => c.Id.Value))
            {
                int r = DecisionSystem.Reaction(c, choice);
                if (r > 0) likes.Add(c.Name);
                else if (r < 0) dislikes.Add(c.Name);
            }
            return (likes, dislikes);
        }

        /// <summary>결정 창의 본문 (테스트용으로도 쓴다).</summary>
        public static string Body(World world, GameData data, PendingDecision d)
        {
            var s = data.Strings;
            var text = s.Get(d.Storylet.PromptKey, d.Args);
            if (!d.Urgent)
            {
                long left = System.Math.Max(0, d.ExpiresAt - world.Clock.Tick);
                text += "\n" + s.Get("decision.remaining", (left / SimClock.MinutesPerHour).ToString())
                        + " · " + s.Get("decision.default", s.Get(d.Storylet.ChoiceKey(d.Storylet.Decision.DefaultChoice), d.Args));
            }
            return text;
        }

        void OnGUI()
        {
            if (_runner == null || _runner.World == null) return;
            var world = _runner.World;
            var s = _data.Strings;
            GUI.skin.font = WhiteboxSprites.Font;

            var urgent = world.Decisions.Items.FirstOrDefault(d => d.Urgent);
            if (urgent != null) _open = urgent.Id;

            int count = world.Decisions.Items.Count;
            var inboxRect = new Rect(Screen.width - 10f - 4 * 46f - 120f, 4f, 112f, WhiteboxBootstrap.TopBarHeight - 8f);
            var normal = GUI.backgroundColor;
            if (count > 0) GUI.backgroundColor = new Color(1f, 0.85f, 0.4f);
            if (GUI.Button(inboxRect, s.Get("hud.inbox", count.ToString()))) _inboxOpen = !_inboxOpen;
            GUI.backgroundColor = normal;

            if (_inboxOpen && urgent == null)
            {
                float y = WhiteboxBootstrap.TopBarHeight + 6f;
                foreach (var d in world.Decisions.Inbox)
                {
                    long hours = d.Urgent ? 0 : System.Math.Max(0, d.ExpiresAt - world.Clock.Tick) / SimClock.MinutesPerHour;
                    var label = s.Get(d.Storylet.TextKey, d.Args) + (d.Urgent ? "" : "  · " + s.Get("decision.remaining", hours.ToString()));
                    GUI.contentColor = !d.Urgent && hours < 12 ? new Color(1f, 0.55f, 0.45f) : Color.white; // 12시간 미만 빨강 (7.6)
                    if (GUI.Button(new Rect(inboxRect.x - 240f, y, 352f, 26f), label)) { _open = d.Id; _inboxOpen = false; }
                    GUI.contentColor = Color.white;
                    y += 28f;
                }
            }

            var open = _open.HasValue ? world.Decisions.Get(_open.Value) : null;
            if (open == null) { _open = null; return; }
            Window(world, open);
        }

        void Window(World world, PendingDecision d)
        {
            var s = _data.Strings;
            var dec = d.Storylet.Decision;
            float h = 150f + dec.Choices.Count * 64f;
            var area = new Rect(Screen.width / 2f - 260f, Screen.height / 2f - h / 2f, 520f, h);
            GUI.Box(area, GUIContent.none);
            var wrap = new GUIStyle(GUI.skin.label) { wordWrap = true };
            GUI.Label(new Rect(area.x + 12f, area.y + 10f, area.width - 24f, 80f), Body(world, _data, d), wrap);

            float y = area.y + 96f;
            foreach (var choice in dec.Choices)
            {
                if (GUI.Button(new Rect(area.x + 12f, y, area.width - 24f, 28f), s.Get(d.Storylet.ChoiceKey(choice.Id), d.Args)))
                {
                    world.Enqueue(new ChooseDecisionCommand(d.Id, choice.Id));
                    if (d.Urgent) _runner.Paused = false;
                    _open = null;
                    return;
                }
                var (likes, dislikes) = Preview(world, choice);
                string preview = (likes.Count > 0 ? s.Get("decision.likes", string.Join(", ", likes)) : "")
                                 + (likes.Count > 0 && dislikes.Count > 0 ? "   " : "")
                                 + (dislikes.Count > 0 ? s.Get("decision.dislikes", string.Join(", ", dislikes)) : "");
                GUI.Label(new Rect(area.x + 18f, y + 28f, area.width - 30f, 32f), preview, wrap);
                y += 64f;
            }
            if (!d.Urgent && GUI.Button(new Rect(area.x + area.width - 90f, area.y + area.height - 34f, 80f, 26f), s.Get("decision.close"))) _open = null;
        }
    }
}
