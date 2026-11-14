using System.Collections.Generic;
using Talehold.Data;
using Talehold.Sim.Core;
using Talehold.Sim.Log;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Talehold.View.Info
{
    /// <summary>
    /// 캐릭터 정보창 v1 화면 (07 7.8). 화이트박스: 가운데 IMGUI 창, 탭 3개(개요·관계·인생 기록).
    /// 열면 일시정지하고, 닫으면 열기 전 상태로 되돌린다. Sim 상태는 읽기만 한다.
    /// </summary>
    public sealed class InfoPanel : MonoBehaviour
    {
        public enum Tab { Overview, Relations, Life }

        static readonly Color StarColor = new Color(1f, 0.85f, 0.4f);

        SimRunner _runner;
        GameData _data;
        ResidentInfo _info;
        long _builtTick = -1;
        bool _allLife;
        bool _wasPaused;
        Vector2 _scroll;
        readonly HashSet<int> _expanded = new HashSet<int>();

        public CharacterId? Open { get; private set; }
        public Tab Current { get; set; }
        public ResidentInfo Info => Refresh();

        public void Build(SimRunner runner)
        {
            _runner = runner;
            _data = runner.Data;
        }

        public void Show(CharacterId id)
        {
            if (!Open.HasValue) _wasPaused = _runner.Paused;
            Open = id;
            _runner.Paused = true;
            _builtTick = -1;
            _expanded.Clear();
            _scroll = Vector2.zero;
        }

        public void Close()
        {
            if (!Open.HasValue) return;
            Open = null;
            _info = null;
            _runner.Paused = _wasPaused;
        }

        ResidentInfo Refresh()
        {
            if (!Open.HasValue) return null;
            if (_info == null || _builtTick != _runner.World.Clock.Tick)
            {
                _info = ResidentInfo.Build(_runner.World, _data, Open.Value, _allLife);
                _builtTick = _runner.World.Clock.Tick;
                if (_info == null) Close();
            }
            return _info;
        }

        void Update()
        {
            if (Open.HasValue && Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame) Close();
        }

        void OnGUI()
        {
            var info = Refresh();
            if (info == null) return;
            var s = _data.Strings;
            Ui.UiTheme.ApplyImgui(); // HUD와 같은 색 (07 7.3 W6 UI 2차)

            float w = Mathf.Min(640f, Screen.width - 420f), h = Screen.height * 0.75f;
            var area = new Rect((Screen.width - w) / 2f, WhiteboxBootstrap.TopBarHeight + 10f, w, h);
            GUI.Box(area, GUIContent.none);
            GUILayout.BeginArea(new Rect(area.x + 8f, area.y + 6f, area.width - 16f, area.height - 12f));

            GUILayout.BeginHorizontal();
            GUILayout.Label(info.Header);
            GUILayout.FlexibleSpace();
            if (GUILayout.Button(s.Get("info.close"), GUILayout.Width(60f))) { Close(); GUILayout.EndHorizontal(); GUILayout.EndArea(); return; }
            GUILayout.EndHorizontal();

            var tabs = new[] { s.Get("info.tab.overview"), s.Get("info.tab.relations"), s.Get("info.tab.life") };
            var tab = (Tab)GUILayout.Toolbar((int)Current, tabs);
            if (tab != Current) { Current = tab; _scroll = Vector2.zero; }

            _scroll = GUILayout.BeginScrollView(_scroll);
            switch (Current)
            {
                case Tab.Overview: DrawOverview(info, s); break;
                case Tab.Relations: DrawRelations(info); break;
                case Tab.Life: DrawLife(info, s); break;
            }
            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }

        void DrawOverview(ResidentInfo info, Talehold.Data.Text.Strings s)
        {
            GUILayout.Label(info.Action);
            foreach (var line in info.ActionWhy) GUILayout.Label("   " + line);
            GUILayout.Space(6f);

            GUILayout.Label(info.Mood);
            foreach (var line in info.MoodFactors) GUILayout.Label("   " + line);
            GUILayout.Space(6f);

            if (info.Memories.Count > 0)
            {
                GUILayout.Label(s.Get("info.memories"));
                foreach (var line in info.Memories) GUILayout.Label("   " + line);
                GUILayout.Space(6f);
            }

            foreach (var (label, value) in info.Needs) Bar(label, value, value.ToString("0"));
            GUILayout.Space(6f);

            Bar(info.Loyalty, info.LoyaltyValue, null);
            foreach (var line in info.LoyaltyWhy) GUILayout.Label("   " + line);
            Bar(info.Stress, info.StressValue, null);
            foreach (var line in info.StressWhy) GUILayout.Label("   " + line);
            GUILayout.Space(6f);

            GUILayout.Label(info.Wallet);
            if (info.Arrears != null) GUILayout.Label(info.Arrears);
        }

        static void Bar(string label, float value, string number)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(label, GUILayout.Width(150f));
            var rect = GUILayoutUtility.GetRect(200f, 14f, GUILayout.Width(200f));
            GUI.Box(rect, GUIContent.none);
            var fill = new Rect(rect.x + 1f, rect.y + 1f, (rect.width - 2f) * Mathf.Clamp01(value / 100f), rect.height - 2f);
            GUI.DrawTexture(fill, Texture2D.whiteTexture);
            if (number != null) GUILayout.Label(number, GUILayout.Width(40f));
            GUILayout.EndHorizontal();
        }

        void DrawRelations(ResidentInfo info)
        {
            foreach (var r in info.Relations)
            {
                GUILayout.Label(r.Text + "   " + r.Axes);
                if (r.Recent != null) GUILayout.Label("   " + r.Recent);
            }
        }

        void DrawLife(ResidentInfo info, Talehold.Data.Text.Strings s)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(info.LifeTitle);
            GUILayout.FlexibleSpace();
            bool all = GUILayout.Toggle(_allLife, s.Get("info.life.all"));
            if (all != _allLife) { _allLife = all; _builtTick = -1; }
            GUILayout.EndHorizontal();

            var normal = GUI.contentColor;
            foreach (var line in info.Life)
            {
                string text = s.Get("info.life.line", line.Day.ToString(), line.Text) + (line.Star ? "  " + s.Get("info.life.star") : "");
                GUI.contentColor = line.Star ? StarColor : normal;
                bool open = _expanded.Contains(line.Entry.Value);
                if (GUILayout.Button((open ? "▼ " : "▶ ") + text, GUI.skin.label))
                {
                    if (open) _expanded.Remove(line.Entry.Value);
                    else _expanded.Add(line.Entry.Value);
                }
                GUI.contentColor = normal;
                if (!open) continue;
                if (line.Causes.Count == 0) GUILayout.Label("      " + s.Get("info.cause.none"));
                foreach (var cause in line.Causes) GUILayout.Label("      " + cause.Text);
            }
            GUI.contentColor = normal;
        }
    }
}
