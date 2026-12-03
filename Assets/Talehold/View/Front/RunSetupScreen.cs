using System;
using System.Collections.Generic;
using System.Linq;
using Talehold.Data;
using Talehold.Data.Text;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.View.Portraits;
using Talehold.View.Ui;
using UnityEngine;
using UnityEngine.UI;

namespace Talehold.View.Front
{
    /// <summary>
    /// 영주 이름(22.5)과 런 준비(22.6) 화면. 메인 메뉴 덮개 안에서 그린다.
    /// 카드와 시작 관계는 RunSetupModel.Build로 만든 미리보기 세계를 읽기만 한다.
    /// </summary>
    public sealed class RunSetupScreen
    {
        const string BackstoryPrefix = "log.backstory.";

        readonly RectTransform _root;
        readonly SimRunner _runner;
        readonly GameData _data;
        readonly Action _back, _enter;
        readonly RunSetupModel _model;

        RectTransform _namePanel, _setupPanel, _runPanel, _cards, _pairs;
        InputField _nameField, _seedField;
        Text _namePreview, _rerollsText;
        bool _seedOpen;
        (string map, string campaign, ulong seed, string terrain)? _terrainInput;
        RunTerrainPreview _terrain;
        Texture2D _terrainTexture;

        /// <summary>이름 화면의 [오프닝 다시 보기] (22.4). 없으면 단추를 두지 않는다.</summary>
        public Action ReplayOpening;

        public RunSetupScreen(RectTransform root, SimRunner runner, Action back, Action enter, FrontRequest.Setup prefill = null)
        {
            _root = root;
            _runner = runner;
            _data = runner.Data;
            _back = back;
            _enter = enter;
            _model = runner.NewSetup();
            _model.TerrainChoice = "auto";
            _model.Prefill(prefill); // 같은 사람들로 다시·새 판 (22.10)
        }

        Strings S => _data.Strings;

        public void Close()
        {
            if (_namePanel != null) UnityEngine.Object.Destroy(_namePanel.gameObject);
            if (_setupPanel != null) UnityEngine.Object.Destroy(_setupPanel.gameObject);
            _namePanel = _setupPanel = null;
            ReleaseTerrain();
        }

        // ---------- 영주 이름 (22.5) ----------

        public void ShowName()
        {
            Close();
            _namePanel = UiKit.Panel(_root, "Lord Name").Place(new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(760, 460));
            var inner = UiKit.Inner(_namePanel);
            var head = UiKit.Text(inner, "Head", 44, UiTheme.Ink, TextAnchor.MiddleCenter, FontStyle.Bold);
            head.font = UiTheme.TitleFont;
            head.text = S.Get("front.lord.head");
            head.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0, -56), new Vector2(680, 70));
            var ask = UiKit.Text(inner, "Ask", 22, UiTheme.Ink, TextAnchor.MiddleCenter);
            ask.text = S.Get("front.lord.ask");
            ask.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0, -118), new Vector2(680, 40));

            _nameField = Field(inner, "Name Field", 30, _model.LordName == RunSetupModel.DefaultLordName(_data) ? "" : _model.LordName,
                RunSetupModel.DefaultLordName(_data));
            _nameField.characterLimit = _data.Balance.Front.LordNameMax;
            ((RectTransform)_nameField.transform).Place(new Vector2(0.5f, 1), new Vector2(0, -192), new Vector2(460, 66));
            _nameField.onValueChanged.AddListener(v => _namePreview.text = RunSetupModel.TitlePreview(_data, v));
            _nameField.onEndEdit.AddListener(_ => { if (UnityEngine.InputSystem.Keyboard.current?.enterKey.wasPressedThisFrame ?? false) NameNext(); });

            _namePreview = UiKit.Text(inner, "Preview", 26, UiTheme.Gold, TextAnchor.MiddleCenter, FontStyle.Bold);
            _namePreview.text = RunSetupModel.TitlePreview(_data, _nameField.text);
            _namePreview.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0, -264), new Vector2(680, 44));
            var rule = UiKit.Text(inner, "Rule", 17, UiTheme.InkMuted, TextAnchor.MiddleCenter);
            rule.text = S.Get("front.lord.rule", _data.Balance.Front.LordNameMax.ToString());
            rule.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0, -304), new Vector2(680, 30));

            Btn(inner, S.Get("front.back"), _back, new Vector2(-150, 52), new Vector2(240, 54));
            Btn(inner, S.Get("front.next"), NameNext, new Vector2(150, 52), new Vector2(240, 54));
            if (ReplayOpening != null)
            {
                var replay = Btn(_namePanel, S.Get("front.opening.replay"), ReplayOpening, new Vector2(0, -36), new Vector2(240, 44), new Vector2(0.5f, 0), 18);
                ((RectTransform)replay.transform).pivot = new Vector2(0.5f, 1); // 판 아래에 매단다
            }
            _nameField.ActivateInputField();
        }

        void NameNext()
        {
            if (_nameField == null) return;
            _model.SetLordName(_nameField.text);
            ShowSetup();
        }

        // ---------- 런 준비 (22.6) ----------

        public void ShowSetup()
        {
            Close();
            _setupPanel = UiKit.Rect("Run Setup", _root).Fill();

            var people = UiKit.Panel(_setupPanel, "People").Place(new Vector2(0.5f, 0.5f), new Vector2(-250, 40), new Vector2(1340, 900));
            var inner = UiKit.Inner(people);
            var head = UiKit.Text(inner, "Head", 38, UiTheme.Ink, TextAnchor.MiddleLeft, FontStyle.Bold);
            head.font = UiTheme.TitleFont;
            head.text = S.Get("front.setup.head") + "  ·  " + RunSetupModel.FortressName(_data, _model.LordName);
            head.rectTransform.Place(new Vector2(0, 1), new Vector2(30, -18), new Vector2(1000, 60));
            var ask = UiKit.Text(inner, "Ask", 20, UiTheme.InkMuted, TextAnchor.MiddleLeft);
            ask.text = S.Get("front.setup.ask");
            ask.rectTransform.Place(new Vector2(0, 1), new Vector2(30, -80), new Vector2(1000, 32));
            _rerollsText = UiKit.Text(inner, "Rerolls", 20, UiTheme.Ink, TextAnchor.MiddleRight, FontStyle.Bold);
            _rerollsText.rectTransform.Place(new Vector2(1, 1), new Vector2(-30, -80), new Vector2(260, 32));

            _cards = UiKit.Rect("Cards", inner).Place(new Vector2(0.5f, 1), new Vector2(0, -124), new Vector2(1280, 580));
            _pairs = UiKit.Rect("Pairs", inner).Place(new Vector2(0.5f, 0), new Vector2(0, 16), new Vector2(1280, 150));

            _runPanel = UiKit.Panel(_setupPanel, "This Run").Place(new Vector2(0.5f, 0.5f), new Vector2(700, 40), new Vector2(440, 900));

            Btn(_setupPanel, S.Get("front.back"), ShowName, new Vector2(-560, -470), new Vector2(240, 58), new Vector2(0.5f, 0.5f));
            Btn(_setupPanel, S.Get("front.setup.start"), Start, new Vector2(700, -470), new Vector2(400, 64), new Vector2(0.5f, 0.5f), 28);

            Refresh();
        }

        void Refresh()
        {
            var world = _model.Build(Talehold.Sim.Run.RunPhase.Prologue); // 미리보기: 읽기만 (22.6 구현 규칙)
            _rerollsText.text = S.Get("front.setup.rerolls", _model.RerollsLeft.ToString(), _data.Balance.Generation.StartingRerolls.ToString());

            UiKit.Clear(_cards);
            var pairs = RunSetupModel.StartingPairs(world);
            var residents = world.Characters.All.OrderBy(c => c.Id.Value).ToList();
            for (int k = 0; k < residents.Count; k++)
                CardView(world, residents[k], k, pairs);

            UiKit.Clear(_pairs);
            var title = UiKit.Text(_pairs, "Pairs Head", 20, UiTheme.Ink, TextAnchor.UpperLeft, FontStyle.Bold);
            title.text = S.Get("front.setup.pairs");
            title.rectTransform.Place(new Vector2(0, 1), Vector2.zero, new Vector2(1280, 28));
            float y = -34;
            if (pairs.Count == 0) Line(_pairs, S.Get("front.setup.pairs.none"), ref y);
            foreach (var p in pairs)
            {
                // 부관 귀띔이 있으면 그것만(사연 문장을 다시 말한다), 없으면 사연 문장 (22.6)
                Line(_pairs, RunSetupModel.Hint(_data, world, p) ?? S.Get(p.TextKey, Name(world, p.A), Name(world, p.B)), ref y);
            }

            var terrainInput = (_model.Map, _model.CampaignId, _model.RunSeed, _model.SelectedTerrain);
            if (!_terrainInput.HasValue || _terrainInput.Value != terrainInput)
            {
                ReleaseTerrain();
                _terrainInput = terrainInput;
                _terrain = _model.PreviewTerrain(world);
                if (_terrain != null) _terrainTexture = RunSetupMap.Texture(world.Map, _terrain);
            }
            BuildRunPanel();
        }

        void ReleaseTerrain()
        {
            if (_terrainTexture != null)
            {
                if (Application.isPlaying) UnityEngine.Object.Destroy(_terrainTexture);
                else UnityEngine.Object.DestroyImmediate(_terrainTexture);
            }
            _terrainTexture = null;
            _terrain = null;
            _terrainInput = null;
        }

        void CardView(World world, Character c, int index, List<(CharacterId A, CharacterId B, string TextKey)> pairs)
        {
            const float w = 305, h = 280;
            int col = index % 4, row = index / 4;
            var card = UiKit.Image(_cards, "Card " + c.Name, UiTheme.ButtonFace, UiTheme.Parchment).rectTransform;
            card.Place(new Vector2(0, 1), new Vector2(col * (w + 20), -row * (h + 16)), new Vector2(w, h));

            var face = UiKit.Image(card, "Face", Art.ArtRegistry.Current.Portrait(c.ArchetypeId, EmotionIds.Calm)
                ?? PlaceholderPortrait.Get(_data.Balance.PlaceholderArt, c.ArchetypeId, c.RaceId, c.JobId, EmotionIds.Calm), Color.white, false);
            face.preserveAspect = true;
            face.rectTransform.Place(new Vector2(0, 1), new Vector2(14, -14), new Vector2(104, 104));

            var name = UiKit.Text(card, "Name", 26, UiTheme.Ink, TextAnchor.MiddleLeft, FontStyle.Bold);
            name.text = c.Name;
            name.rectTransform.Place(new Vector2(0, 1), new Vector2(130, -14), new Vector2(165, 36));
            string race = _data.Races.Find(r => r.Id == c.RaceId)?.Name ?? c.RaceId;
            string age = _data.Ages.Find(a => a.Id == c.AgeId)?.Name ?? c.AgeId;
            string job = c.JobId == null ? S.Get("info.no_job") : _data.Job(c.JobId)?.Name ?? c.JobId;
            string original = RunSetupModel.OriginalJobIfReplaced(_data, c);
            if (original != null) job = S.Get("front.setup.card.replaced", job, _data.Job(original)?.Name ?? original); // 일터가 없어 기본 일로 시작 (02 2.5)
            var meta = UiKit.Text(card, "Meta", 16, UiTheme.InkMuted, TextAnchor.UpperLeft);
            meta.text = S.Get("front.setup.card.meta", race, age, job) + "\n" + S.Get("front.setup.card.potential", S.Get("front.potential." + c.Potential));
            meta.rectTransform.Place(new Vector2(0, 1), new Vector2(130, -54), new Vector2(165, 64));
            meta.resizeTextForBestFit = true; meta.resizeTextMinSize = 11; meta.resizeTextMaxSize = 16; // "선술집 주인"처럼 긴 직무명이 줄을 밀지 않게
            meta.horizontalOverflow = HorizontalWrapMode.Wrap;

            var traits = UiKit.Text(card, "Traits", 17, UiTheme.Ink, TextAnchor.UpperLeft);
            traits.text = string.Join(" · ", c.Traits.Select(t => _data.Traits.Find(d => d.Id == t)?.Name ?? t));
            traits.rectTransform.Place(new Vector2(0, 1), new Vector2(14, -128), new Vector2(w - 28, 44));

            var ties = pairs.Where(p => p.A == c.Id || p.B == c.Id)
                .Select(p => S.Get("front.setup.pair." + Template(p.TextKey)) + ": " + Name(world, p.A == c.Id ? p.B : p.A)).ToList();
            var opens = RunSetupModel.Unlocks(_data, world, c.Id);
            if (opens.Count > 0) // 이 사람이 여는 시설 (22.6, 23.5)
                ties.Add("<color=#" + ColorUtility.ToHtmlStringRGB(UiTheme.Ink) + ">" + S.Get("front.setup.card.unlocks", string.Join(" · ", opens)) + "</color>");
            var tie = UiKit.Text(card, "Ties", 16, UiTheme.Bad, TextAnchor.UpperLeft, FontStyle.Bold);
            tie.text = string.Join("\n", ties);
            tie.resizeTextForBestFit = true; tie.resizeTextMinSize = 11; tie.resizeTextMaxSize = 16;
            tie.rectTransform.Place(new Vector2(0, 1), new Vector2(14, -176), new Vector2(w - 28, 40));

            var b = Btn(card, S.Get("front.setup.reroll"), () => { if (_model.Reroll(index)) Refresh(); }, new Vector2(0, 12), new Vector2(w - 40, 40), new Vector2(0.5f, 0), 18);
            b.interactable = _model.RerollsLeft > 0;
        }

        void BuildRunPanel()
        {
            var inner = UiKit.Inner(_runPanel);
            UiKit.Clear(inner);
            var head = UiKit.Text(inner, "Head", 32, UiTheme.Ink, TextAnchor.MiddleCenter, FontStyle.Bold);
            head.font = UiTheme.TitleFont;
            head.text = S.Get("front.setup.run");
            head.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0, -20), new Vector2(400, 48));
            var campaign = UiKit.Text(inner, "Campaign", 18, UiTheme.Ink, TextAnchor.MiddleLeft, FontStyle.Bold);
            campaign.text = S.Get("front.setup.campaign");
            campaign.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0, -70), new Vector2(380, 24));
            var top = new Vector2(0.5f, 1);
            var campaigns = new[] { "first_winter", "demo" }.Where(id => _data.Campaign(id) != null).ToArray();
            for (int i = 0; i < campaigns.Length; i++)
            {
                string id = campaigns[i];
                string text = (id == _model.CampaignId ? "● " : "○ ") + S.Get("front.setup.campaign." + id);
                float x = campaigns.Length == 1 ? 0 : i == 0 ? -96 : 96;
                Btn(inner, text, () => { _model.SetCampaign(id); Refresh(); }, new Vector2(x, -96), new Vector2(184, 40), top, 17);
            }
            var diff = Btn(inner, S.Get("front.setup.difficulty"), null, new Vector2(-96, -144), new Vector2(184, 40), top, 15);
            diff.interactable = false; // 06 6.5 표시는 전투 쪽 작업 (22.6 구현 규칙)
            Btn(inner, S.Get(_model.Tutorial ? "front.setup.tutorial.on" : "front.setup.tutorial.off"), () => { _model.Tutorial = !_model.Tutorial; BuildRunPanel(); },
                new Vector2(96, -144), new Vector2(184, 40), top, 17);

            if (_model.SeedLocked)
            {
                var seed = UiKit.Text(inner, "Seed", 16, UiTheme.InkMuted, TextAnchor.MiddleCenter);
                seed.text = S.Get("front.setup.seed", _model.RunSeed.ToString()) + "  ·  " + S.Get("front.setup.seed.locked");
                seed.rectTransform.Place(top, new Vector2(0, -191), new Vector2(380, 40));
            }
            else if (!_seedOpen)
            {
                Btn(inner, S.Get("front.setup.seed.show"), () => { _seedOpen = true; BuildRunPanel(); },
                    new Vector2(0, -191), new Vector2(376, 40), top, 17);
            }
            else
            {
                _seedField = Field(inner, "Seed Field", 19, _model.Seed.ToString(), "");
                _seedField.contentType = InputField.ContentType.IntegerNumber;
                ((RectTransform)_seedField.transform).Place(top, new Vector2(-66, -191), new Vector2(244, 40));
                _seedField.onEndEdit.AddListener(v =>
                {
                    if (!ulong.TryParse(v, out var seed)) { _seedField.SetTextWithoutNotify(_model.Seed.ToString()); return; }
                    if (seed == _model.Seed) return;
                    _model.SetSeed(seed);
                    Refresh();
                });
                Btn(inner, S.Get("front.setup.seed.new"), () => { _model.SetSeed(SimRunner.FreshSeed()); Refresh(); },
                    new Vector2(126, -191), new Vector2(124, 40), top, 17);
            }

            var choices = new[] { "auto" }.Concat(_model.TerrainChoices).Concat(new[] { "fixed" }).ToArray();
            if (choices.Length > 2)
            {
                int index = Array.IndexOf(choices, _model.TerrainChoice);
                void Cycle(int direction)
                {
                    _model.TerrainChoice = choices[(index + direction + choices.Length) % choices.Length];
                    Refresh();
                }
                Btn(inner, "◀", () => Cycle(-1), new Vector2(-162, -239), new Vector2(52, 40), top, 17);
                Btn(inner, "▶", () => Cycle(1), new Vector2(162, -239), new Vector2(52, 40), top, 17);
                var name = UiKit.Text(inner, "Terrain selection", 19, UiTheme.Ink, TextAnchor.MiddleCenter, FontStyle.Bold);
                name.text = (_model.TerrainChoice == "auto" ? S.Get("terrain.ui.auto") + " · " : "")
                    + S.Get("front.setup.terrain." + (_model.SelectedTerrain ?? "fixed"));
                name.rectTransform.Place(top, new Vector2(0, -239), new Vector2(262, 40));
            }

            if (_terrainTexture != null) DrawTerrain(inner);
        }

        void DrawTerrain(Transform inner)
        {
            var top = new Vector2(0.5f, 1);
            var heading = UiKit.Text(inner, "Estate Map Title", 22, UiTheme.Ink, TextAnchor.MiddleCenter, FontStyle.Bold);
            heading.text = S.Get(_model.SelectedTerrain == "old_growth" ? "front.setup.terrain.title" : "terrain.ui.map");
            heading.rectTransform.Place(top, new Vector2(0, -291), new Vector2(380, 32));

            const float mapWidth = 380, mapHeight = 342;
            float scale = Mathf.Min(mapWidth / _terrainTexture.width, mapHeight / _terrainTexture.height);
            var mapSize = new Vector2(_terrainTexture.width, _terrainTexture.height) * scale;
            var map = UiKit.Rect("Estate Map", inner).Place(top,
                new Vector2(0, -326 - (mapHeight - mapSize.y) * 0.5f), mapSize).gameObject.AddComponent<RawImage>();
            map.texture = _terrainTexture;
            map.raycastTarget = false;

            var key = UiKit.Text(inner, "Map Key", 16, UiTheme.InkMuted, TextAnchor.MiddleCenter);
            key.text = S.Get(_model.SelectedTerrain == "old_growth" ? "front.setup.terrain.key" : "terrain.ui.key");
            key.rectTransform.Place(top, new Vector2(0, -671), new Vector2(380, 27));

            for (int i = 0; i < _terrain.Routes.Count; i++)
            {
                var route = _terrain.Routes[i];
                float y = -704 - i * 31;
                Color color = RunSetupMap.RouteColor(i);
                var row = UiKit.Rect("Route " + route.Id, inner).Place(top, new Vector2(0, y), new Vector2(380, 29));
                if (i == 0)
                    UiKit.Image(row, "Solid Route", null, color, false).rectTransform
                        .Place(new Vector2(0, 0.5f), new Vector2(0, 0), new Vector2(32, 3));
                else
                    for (int dash = 0; dash < 3; dash++)
                        UiKit.Image(row, "Dashed Route", null, color, false).rectTransform
                            .Place(new Vector2(0, 0.5f), new Vector2(dash * 12, 0), new Vector2(8, 3));

                var caption = UiKit.Text(row, "Distance and Passage", 17, color, TextAnchor.MiddleLeft, FontStyle.Bold);
                caption.text = route.Passable
                    ? S.Get("front.setup.terrain.distance", AreaName(route), Distance(route.RoundTripTiles.Value))
                    : S.Get("front.setup.terrain.blocked", AreaName(route));
                caption.rectTransform.Fill(42, 0, 0, 0);
            }

            var accessible = _terrain.Routes.Where(r => r.Passable).OrderBy(r => r.RoundTripTiles.Value).ToArray();
            if (accessible.Length != 2) return;
            var near = accessible[0];
            var far = accessible[1];
            float difference = far.RoundTripTiles.Value - near.RoundTripTiles.Value;
            var summary = UiKit.Text(inner, "Estate Summary", 17, UiTheme.Ink, TextAnchor.UpperLeft);
            summary.text = _model.SelectedTerrain != "old_growth" ? S.Get("terrain.ui.hint." + _model.SelectedTerrain) : Mathf.Approximately(difference, 0)
                ? S.Get("front.setup.terrain.equal")
                : S.Get("front.setup.terrain.summary", AreaName(near), AreaName(far), Distance(difference));
            summary.rectTransform.Place(top, new Vector2(0, -778), new Vector2(380, 68));
        }

        string AreaName(RunTerrainRoute route) => S.Get("outdoor.area." + route.Id);

        static string Distance(float value) => value.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);

        void Start()
        {
            if (_runner.StartRun(_model)) { Close(); _enter(); }
        }

        // ---------- 부품 ----------

        static string Template(string textKey) =>
            textKey != null && textKey.StartsWith(BackstoryPrefix, StringComparison.Ordinal) ? textKey.Substring(BackstoryPrefix.Length) : textKey;

        static string Name(World world, CharacterId id) => world.Characters.Get(id)?.Name ?? "-";

        static void Line(Transform parent, string text, ref float y)
        {
            var t = UiKit.Text(parent, "Line", 18, UiTheme.Ink, TextAnchor.UpperLeft);
            t.text = text;
            t.rectTransform.Place(new Vector2(0, 1), new Vector2(0, y), new Vector2(1280, 30));
            y -= 32;
        }

        static Button Btn(Transform parent, string text, Action click, Vector2 pos, Vector2 size, Vector2? anchor = null, int fontSize = 22)
        {
            var b = UiKit.Button(parent, "Button " + text, click, out var label, fontSize);
            label.text = text;
            ((RectTransform)b.transform).Place(anchor ?? new Vector2(0.5f, 0), pos, size);
            return b;
        }

        static InputField Field(Transform parent, string name, int fontSize, string value, string placeholder)
        {
            var bg = UiKit.Image(parent, name, UiTheme.ButtonFace, Color.white);
            bg.raycastTarget = true;
            var text = UiKit.Text(bg.transform, "Text", fontSize, UiTheme.Ink, TextAnchor.MiddleCenter);
            text.supportRichText = false;
            text.rectTransform.Fill(12, 4, 12, 4);
            var hint = UiKit.Text(bg.transform, "Placeholder", fontSize, UiTheme.InkMuted, TextAnchor.MiddleCenter, FontStyle.Italic);
            hint.text = placeholder;
            hint.rectTransform.Fill(12, 4, 12, 4);
            var field = bg.gameObject.AddComponent<InputField>();
            field.textComponent = text;
            field.placeholder = hint;
            field.targetGraphic = bg;
            field.lineType = InputField.LineType.SingleLine;
            field.text = value;
            return field;
        }
    }
}
