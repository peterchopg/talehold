using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Talehold.Data;
using Talehold.Sim.Core;
using Talehold.Sim.Characters;
using Talehold.Sim.Economy;
using Talehold.Sim.Fortress;
using Talehold.Sim.Run;
using Talehold.View.Fortress;
using Talehold.View.Portraits;
using UnityEngine;
using UnityEngine.UI;

namespace Talehold.View.Ui
{
    /// <summary>
    /// 장원 HUD 2층 시설 카드(07 7.3 Main3D 2층 시설): 주민 카드와 같은 자리·같은 틀.
    /// 이름·단계 · 하는 일 · 생산 사슬(또는 효과) · 일꾼 얼굴 · 경고 한 줄 · [강화] [일꾼 배치] [자세히] · 효과 요약.
    /// </summary>
    public sealed partial class GameHud
    {
        const int MaxFacilityFaces = 4;

        string _facility;
        Tile? _farmTile;
        string _fChainTip;
        RectTransform _fCard, _fWarn, _fFaceRow;
        Text _fGlyph, _fName, _fSub, _fDesc, _fChain, _fWorkers, _fWarnText, _fFoot, _fOrderLabel;
        Button _fOrder;
        readonly List<(RectTransform root, Image face)> _fFaces = new List<(RectTransform, Image)>();
        readonly List<CharacterId> _fFaceIds = new List<CharacterId>();

        /// <summary>고른 시설 ID가 바뀌면 부른다(3D 바닥 테).</summary>
        public System.Action<string> OnFacilitySelection;
        public string SelectedFacility => _facility;

        /// <summary>시설을 고른다(null이면 푼다). 주민·자원 선택은 풀린다.</summary>
        public void SelectFacility(string id) => SelectFacility(id, null);

        public void SelectFacility(string id, Tile? farmTile)
        {
            if (id != null && _runner.World.Map?.Facilities.Find(id) == null) id = null;
            if (id != null) { _markers.Selected = null; SelectScenery(null); }
            bool changed = _facility != id;
            if (!changed && _farmTile == farmTile) return;
            _farmTile = id == null ? null : farmTile;
            _facility = id;
            if (changed) { _marketDetails = false; _marketPage = 0; OnFacilitySelection?.Invoke(id); }
            Refresh(true);
        }

        void BuildFacilityCard(RectTransform root)
        {
            var s = _data.Strings;
            _fCard = UiKit.Panel(root, "Facility Card").Place(new Vector2(1, 0), new Vector2(-12, 12), new Vector2(CardW, CardH));
            var inner = UiKit.Inner(_fCard);

            var frame = UiKit.Image(inner, "Emblem", UiTheme.Circle, UiTheme.Navy, false).rectTransform;
            frame.anchorMin = frame.anchorMax = new Vector2(0.5f, 1);
            frame.pivot = new Vector2(0.5f, 0.5f);
            frame.anchoredPosition = new Vector2(0, 6);
            frame.sizeDelta = new Vector2(116, 116);
            _fGlyph = UiKit.Text(frame, "Glyph", 46, UiTheme.GoldLight, TextAnchor.MiddleCenter, FontStyle.Bold);
            _fGlyph.rectTransform.Fill();
            UiKit.Image(frame, "Ring", UiTheme.Ring, Color.white, false).rectTransform.Fill(-4, -4, -4, -4);

            UiKit.Button(inner, "Close", () => SelectFacility(null), out var x, 16)
                .GetComponent<RectTransform>().Place(new Vector2(1, 1), new Vector2(-12, -12), new Vector2(28, 28));
            x.text = "✕";

            _fName = UiKit.Text(inner, "Name", 26, UiTheme.Ink, TextAnchor.MiddleCenter, FontStyle.Bold);
            _fName.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0, -CardTop), new Vector2(CardW - 40, 34));
            _fSub = UiKit.Text(inner, "Sub", 14, UiTheme.InkMuted, TextAnchor.MiddleCenter);
            _fSub.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0, -CardTop - 34), new Vector2(CardW - 40, 22));

            var desc = UiKit.Image(inner, "Desc", UiTheme.PanelPlain, UiTheme.ParchmentDark).rectTransform;
            desc.Place(new Vector2(0.5f, 1), new Vector2(0, -CardTop - 62), new Vector2(CardW - 36, 48));
            _fDesc = UiKit.Text(desc, "Text", 14, UiTheme.Ink);
            _fDesc.rectTransform.Fill(12, 2, 12, 2);

            _fChain = UiKit.Text(inner, "Chain", 17, UiTheme.Ink, TextAnchor.MiddleCenter, FontStyle.Bold);
            _fChain.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0, -CardTop - 118), new Vector2(CardW - 40, 30));
            _fChain.font = UiTheme.TitleFont;
            HudTip.On(_fChain, () => _fChainTip);
            UiKit.Image(inner, "Rule", UiTheme.Rule, Color.white, false).rectTransform
                .Place(new Vector2(0.5f, 1), new Vector2(0, -CardTop - 152), new Vector2(CardW - 60, 4));

            _fWorkers = UiKit.Text(inner, "Workers", 14, UiTheme.Ink);
            _fWorkers.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0, -CardTop - 160), new Vector2(CardW - 40, 22));
            _fFaceRow = UiKit.Rect("Faces", inner).Place(new Vector2(0.5f, 1), new Vector2(0, -CardTop - 186), new Vector2(CardW - 40, 36));
            for (int i = 0; i < MaxFacilityFaces; i++)
            {
                int index = i;
                var ring = UiKit.Image(_fFaceRow, "Face " + i, UiTheme.Circle, UiTheme.BorderLight, false);
                ring.raycastTarget = true;
                var r = ring.rectTransform.Place(new Vector2(0, 0.5f), new Vector2(i * 44, 0), new Vector2(36, 36));
                var b = ring.gameObject.AddComponent<Button>();
                b.targetGraphic = ring;
                b.onClick.AddListener(() => { if (index < _fFaceIds.Count) _portraits.Click(_fFaceIds[index]); });
                var back = UiKit.Image(r, "Back", UiTheme.Circle, UiTheme.ParchmentDark, false);
                back.rectTransform.Fill(3, 3, 3, 3);
                var face = UiKit.Image(back.transform, "Face", null, Color.white, false);
                face.rectTransform.Fill(1, 1, 1, 1);
                face.preserveAspect = true;
                HudTip.On(ring, () => index < _fFaceIds.Count ? _runner.World.Characters.Get(_fFaceIds[index])?.Name : null);
                _fFaces.Add((r, face));
            }

            _fWarn = UiKit.Image(inner, "Warn", UiTheme.PanelPlain, new Color(UiTheme.Bad.r, UiTheme.Bad.g, UiTheme.Bad.b, 0.12f)).rectTransform;
            _fWarn.Place(new Vector2(0.5f, 1), new Vector2(0, -CardTop - 232), new Vector2(CardW - 36, 40));
            UiKit.Image(_fWarn, "Stripe", UiTheme.Bar, UiTheme.Bad).rectTransform.Place(new Vector2(0, 0.5f), Vector2.zero, new Vector2(4, 40));
            _fWarnText = UiKit.Text(_fWarn, "Text", 14, UiTheme.Ink);
            _fWarnText.rectTransform.Fill(12, 2, 10, 2);

            float bw = (CardW - 36 - 16) / 3f;
            _fOrder = UiKit.Button(inner, "Order", OrderFacility, out _fOrderLabel, 13);
            _fOrderLabel.lineSpacing = 0.9f; // "강화" 아래 줄에 비용
            _fOrder.GetComponent<RectTransform>().Place(new Vector2(0, 0), new Vector2(18, 40), new Vector2(bw, 34));
            _fOrderLabel.font = UiTheme.TitleFont;
            HudTip.On(_fOrder, OrderTip);
            var jobs = UiKit.Button(inner, "Workers", () => _jobs.Toggle(), out var jobsLabel, 15);
            jobs.GetComponent<RectTransform>().Place(new Vector2(0, 0), new Vector2(18 + bw + 8, 40), new Vector2(bw, 34));
            jobsLabel.text = s.Get("hud.fac.workers_btn");
            jobsLabel.font = UiTheme.TitleFont;
            var more = UiKit.Button(inner, "More", () =>
            {
                if (_marketDetails) { _marketDetails = false; Refresh(true); }
                else _facilities?.Toggle();
            }, out _facilityMore, 15);
            more.GetComponent<RectTransform>().Place(new Vector2(0, 0), new Vector2(18 + 2 * (bw + 8), 40), new Vector2(bw, 34));
            _facilityMore.font = UiTheme.TitleFont;

            _fFoot = UiKit.Text(inner, "Foot", 13, UiTheme.InkMuted, TextAnchor.MiddleCenter);
            _fFoot.rectTransform.Place(new Vector2(0.5f, 0), new Vector2(0, 12), new Vector2(CardW - 40, 22));
            BuildMarketCard(root);
            _fCard.gameObject.SetActive(false);
        }

        void RefreshFacilityCard(World world)
        {
            if (_markers.Selected.HasValue && _facility != null) { _facility = null; _farmTile = null; OnFacilitySelection?.Invoke(null); }
            var entry = _facility == null ? null : world.Map?.Facilities.Find(_facility);
            bool market = entry != null && entry.Level > 0 && entry.Def.Id == world.Economy?.Def.Stalls.Place;
            _marketCard.gameObject.SetActive(market && !_marketDetails);
            _fCard.gameObject.SetActive(entry != null && (!market || _marketDetails));
            if (market && !_marketDetails) { RefreshMarket(world); return; }
            if (entry == null) return;
            var s = _data.Strings;
            var row = FacilityBoardModel.Rows(world, _data).FirstOrDefault(r => r.Def.Id == entry.Def.Id);
            _facilityMore.text = s.Get(market ? "market.shop" : "hud.card.more");
            string name = FacilityOrders.PlaceName(_data, entry.Def.Id);
            _fGlyph.text = name.Substring(0, 1);
            _fName.text = name;
            string level = row?.Building != null ? s.Get("facilities.building", row.Building.Value.ToString(), row.Progress.ToString())
                : entry.Level <= 0 ? s.Get("facilities.unbuilt") : s.Get("facilities.level", entry.Level.ToString(), entry.Def.Levels.Count.ToString());
            _fSub.text = entry.Def.Growth == FacilityGrowths.Demand ? level + " · " + s.Get("facilities.demand") : level;
            string descKey = "facility.desc." + entry.Def.Id;
            _fDesc.text = s.Has(descKey) ? s.Get(descKey) : "";

            // 생산 사슬: 이 시설이 일터인 직무의 산출. 없으면 효과.
            var jobs = _data.Jobs.Where(j => j.Workplace == entry.Def.Id).OrderBy(j => j.Id, System.StringComparer.Ordinal).ToList();
            var output = jobs.Select(j => j.Output).FirstOrDefault(o => o != null);
            string effects = EffectsText(entry.Def, entry.Level);
            _fChain.text = output == null ? effects
                : output.Input != null ? s.Get("hud.fac.chain", output.AlternateInput == null ? Item(output.Input) : Item(output.Input) + " / " + Item(output.AlternateInput), Item(output.Item), output.PerHour.ToString("0.#", CultureInfo.InvariantCulture))
                : s.Get("hud.fac.chain_free", Item(output.Item), output.PerHour.ToString("0.#", CultureInfo.InvariantCulture));

            // 일꾼: 그 직무를 가진 주민 · 지금 건물 안에 있는 수
            var area = FacilityArea?.Invoke(entry.Def.Id);
            var present = world.Characters.Present().ToList();
            var workers = present.Where(c => c.JobId != null && jobs.Any(j => j.Id == c.JobId)).OrderBy(c => c.Id.Value).ToList();
            _fChainTip = null;
            if (entry.Level > 0 && world.Farm?.Place == entry.Def.Id)
                RefreshFarmStatus(world, world.Farm);
            else if (entry.Level > 0 && output != null && !output.RequiresOrder && world.Production != null)
            {
                _fChainTip = s.Get("hud.work.production_base", _fChain.text);
                _fChain.text = s.Get("hud.work.production_idle");
                if (world.Run.Phase == RunPhase.Life && world.Options.TestWorkTicks == 0)
                {
                    float total = 0f;
                    foreach (var worker in workers)
                    {
                        var job = world.Production.OutputJob(world, worker);
                        if (job?.Output.Item == output.Item && worker.Status == CharacterStatus.Active && worker.Activity == Activity.Working)
                            total += world.Production.CurrentRate(world, worker, job).Rate;
                    }
                    if (total > 0f) _fChain.text = s.Get("hud.work.rate", Item(output.Item), Factor(total));
                }
            }
            else if (output?.RequiresOrder == true)
                _fChain.text = s.Get("hud.work.production_order");
            int inside = area.HasValue ? present.Count(c => area.Value.Contains(new Vector2Int(c.Position.X, c.Position.Y))) : 0;
            _fWorkers.text = jobs.Count > 0 ? s.Get("hud.fac.workers", workers.Count.ToString(), inside.ToString()) : s.Get("hud.fac.no_workers_job", inside.ToString());
            _fFaceIds.Clear();
            for (int i = 0; i < _fFaces.Count; i++)
            {
                var c = i < workers.Count ? workers[i] : null;
                _fFaces[i].root.gameObject.SetActive(c != null);
                if (c == null) continue;
                _fFaceIds.Add(c.Id);
                var emotion = _portraits.Rows.FirstOrDefault(r => r.Id == c.Id)?.Emotion ?? EmotionIds.Calm;
                _fFaces[i].face.sprite = Art.ArtRegistry.Current.Portrait(c.ArchetypeId, emotion)
                    ?? PlaceholderPortrait.Get(_data.Balance.PlaceholderArt, c.ArchetypeId, c.RaceId, c.JobId, emotion);
                _fFaces[i].face.enabled = _fFaces[i].face.sprite != null;
            }
            bool hasFaces = workers.Count > 0;
            _fFaceRow.gameObject.SetActive(hasFaces);

            // 경고 한 줄
            string warn = row?.Building != null ? row.WorkSummary
                : world.DamagedFacilities.Contains(entry.Def.Id) ? s.Get("hud.fac.warn.damaged")
                : row?.Blocked != null && row.NextCost != null ? s.Get(row.Blocked) // 막힌 강화·짓기의 이유: 회색 단추 바로 위 (07 시설 카드)
                : jobs.Count > 0 && workers.Count == 0 && entry.Level > 0 ? s.Get("hud.fac.warn.no_workers")
                : entry.TurnedAwayCount > 0 ? s.Get("hud.fac.warn.turned_away", entry.TurnedAwayCount.ToString())
                : null;
            _fWarn.gameObject.SetActive(warn != null);
            if (warn != null) _fWarnText.text = warn;
            float shift = (hasFaces ? 0 : 40) + (warn != null ? 0 : 50);
            _fWarn.anchoredPosition = new Vector2(0, -CardTop - 232 + (hasFaces ? 0 : 40));

            // 강화·짓기
            if (row?.Build != null && row.NextCost != null)
            {
                string cost = s.Get("hud.fac.cost", row.NextCost.Silver.ToString(), row.NextCost.Material.ToString());
                _fOrderLabel.text = s.Get(row.Build.Value ? "hud.fac.build" : "hud.fac.upgrade", cost);
                _fOrder.interactable = row.Blocked == null && row.Building == null;
                _fOrder.image.color = _fOrder.interactable ? UiTheme.Navy : UiTheme.ParchmentDark;
                _fOrderLabel.color = _fOrder.interactable ? UiTheme.BarInk : UiTheme.InkMuted;
            }
            else
            {
                _fOrderLabel.text = s.Get("hud.fac.max");
                _fOrder.interactable = false;
                _fOrder.image.color = UiTheme.ParchmentDark;
                _fOrderLabel.color = UiTheme.InkMuted;
            }
            _fFoot.text = output == null || effects == s.Get("hud.fac.no_effects") ? "" : effects;
            if (entry.Level > 0 && output?.Item == ItemIds.Meal && world.Economy != null)
                _fFoot.text = s.Get("hud.fac.canteen_stock", world.Economy.Canteen.Stock(ItemIds.Meal).ToString(), world.Economy.Price(world, ItemIds.Meal).ToString());
            if (entry.Level > 0 && entry.Def.Id == _data.Balance.Treatment.Place && world.Timber?.HerbOption != null)
                _fFoot.text = s.Get("facilities.herb_stock", world.Timber.HerbStock.ToString(), world.Timber.HerbOption.Capacity.ToString());
            if (row?.Building == null && entry.Def.Demand is FacilityDemandDef demand)
            {
                if (entry.BusyDays > 0)
                    _fFoot.text = s.Get("hud.work.demand_grow", entry.BusyDays.ToString(), demand.GrowDays.ToString());
                else if (entry.QuietDays > 0)
                    _fFoot.text = s.Get("hud.work.demand_shrink", entry.QuietDays.ToString(), demand.ShrinkDays.ToString());
            }
            _fCard.sizeDelta = new Vector2(CardW, CardH - shift);
        }

        void RefreshFarmStatus(World world, FarmSystem farm)
        {
            var s = _data.Strings;
            int growing = 0, dry = 0, ripe = 0;
            foreach (var p in farm.Plots.Values)
            {
                if (p.Soil != FarmSoil.Planted) continue;
                if (farm.GrowthFraction(world, p) >= 1f) ripe++;
                else if (p.Moisture <= 0) dry++;
                else growing++;
            }
            string summary = s.Get("hud.work.farm_overview", growing.ToString(), dry.ToString(), ripe.ToString());
            _fChain.text = summary;
            if (_farmTile is not Tile tile) return;
            var plot = farm.PlotAt(world, tile);
            if (plot == null) return;
            _fChainTip = summary;
            if (plot.Soil != FarmSoil.Planted)
            {
                _fChain.text = s.Get("hud.work.plot." + plot.Soil);
                return;
            }

            string crop = s.Get("farm.crop." + plot.Crop);
            int required = farm.GrowthMinutes(world, plot);
            _fChain.text = s.Get("hud.work.plot_growth", crop, plot.Growth.ToString(), required.ToString());
            _fDesc.text = plot.Growth >= required
                ? s.Get(world.Haul?.Full(world, farm.Place) == true ? "hud.work.plot_pile_full" : "hud.work.plot_ready")
                : plot.Moisture <= 0 ? s.Get("hud.work.plot_dry") : s.Get("hud.work.plot_water", plot.Moisture.ToString());
        }

        /// <summary>
        /// 공사가 멈춘 이유 한 토막 (07 시설 카드 경고 한 줄): 차례 기다림 · 건설 직무 없음 · 자재 덜 닿음. 없으면 "".
        /// 건설 직무는 jobs.json builds로 고른다(직무 ID로 분기하지 않는다).
        /// </summary>
        public static string StallWhy(World world, GameData data, string facility)
        {
            var queue = world.Map?.Facilities?.Queue;
            if (queue == null || queue.Count == 0) return "";
            var s = data.Strings;
            int index = -1;
            for (int i = 0; i < queue.Count; i++) if (queue[i].Def.Id == facility) { index = i; break; }
            if (index < 0) return "";
            if (index > 0) return " · " + s.Get("hud.fac.why.queued", index.ToString());
            var site = queue[0];
            bool builders = world.Characters.Present().Any(c => c.Status == Talehold.Sim.Characters.CharacterStatus.Active
                && data.Jobs.Any(j => j.Builds && j.Id == c.JobId));
            if (!builders) return " · " + s.Get("hud.fac.why.no_builders", string.Join("·", data.Jobs.Where(j => j.Builds).Select(j => j.Name)));
            if (site.MaterialNeeded > site.MaterialDelivered)
                return " · " + s.Get("hud.fac.why.material", site.MaterialDelivered.ToString(), site.MaterialNeeded.ToString());
            return "";
        }

            /// <summary>
        /// 효과가 없는 단계의 쓰임: 앉는 자리가 있는 가구 수와 다음 단계의 수 ("허수아비 5→8개"). 없으면 null (07 시설 카드 효과 줄).
        /// </summary>
        public static string FurnitureText(GameData data, FacilityDef def, int levelNo)
        {
            var now = def.Level(levelNo);
            if (now == null) return null;
            var next = def.Level(levelNo + 1);
            var order = new List<string>();
            foreach (var f in now.Furniture.Concat(next?.Furniture ?? Enumerable.Empty<FacilityFurnitureDef>()))
                if (!order.Contains(f.Type) && (data.Furniture.Find(d => d.Id == f.Type)?.Seats.Count ?? 0) > 0) order.Add(f.Type);
            if (order.Count == 0) return null;
            var s = data.Strings;
            var parts = new List<string>();
            foreach (var type in order)
            {
                string name = data.Furniture.Find(d => d.Id == type)?.Name ?? type;
                int a = now.Furniture.Count(f => f.Type == type), b = next?.Furniture.Count(f => f.Type == type) ?? a;
                parts.Add(b != a ? s.Get("hud.fac.furniture.next", name, a.ToString(), b.ToString()) : s.Get("hud.fac.furniture.item", name, a.ToString()));
            }
            return string.Join(" · ", parts);
        }

        /// <summary>장소 → 3D 건물 칸 사각형(부트스트랩이 디오라마에서 넘긴다). 지금 안에 있는 사람 수를 센다.</summary>
        public System.Func<string, RectInt?> FacilityArea;

        string Item(string id) => _data.Strings.Has("item." + id) ? _data.Strings.Get("item." + id) : id;

        string EffectsText(FacilityDef def, int levelNo)
        {
            var s = _data.Strings;
            var level = def.Level(levelNo);
            if (level == null || level.Effects.Count == 0) return FurnitureText(_data, def, levelNo) ?? s.Get("hud.fac.no_effects");
            var parts = new List<string>();
            foreach (var kv in level.Effects.OrderBy(k => k.Key, System.StringComparer.Ordinal))
            {
                string key = "facility.effect." + kv.Key;
                if (s.Has(key)) parts.Add(s.Get(key, kv.Value.ToString("0.##", CultureInfo.InvariantCulture)));
            }
            return parts.Count == 0 ? s.Get("hud.fac.no_effects") : string.Join(" · ", parts);
        }

        void OrderFacility()
        {
            if (_facility == null) return;
            var row = FacilityBoardModel.Rows(_runner.World).FirstOrDefault(r => r.Def.Id == _facility);
            if (row?.Build == null || row.Blocked != null) return;
            _runner.World.Enqueue(row.Build.Value ? (Command)new OrderBuildCommand(_facility) : new OrderUpgradeCommand(_facility));
            Refresh(true);
        }

        string OrderTip()
        {
            if (_facility == null) return null;
            var row = FacilityBoardModel.Rows(_runner.World).FirstOrDefault(r => r.Def.Id == _facility);
            if (row?.NextCost == null) return null;
            var s = _data.Strings;
            string cost = s.Get("facilities.cost", row.NextCost.Silver.ToString(), row.NextCost.Material.ToString(), row.NextCost.Work.ToString());
            return row.Blocked == null ? cost : cost + "\n" + s.Get(row.Blocked);
        }
    }
}
