using System.Collections.Generic;
using System.Linq;
using Talehold.Data;
using Talehold.Sim.Core;
using Talehold.Sim.Economy;
using Talehold.Sim.Fortress;
using Talehold.View.Ui;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Talehold.View.Fortress
{
    /// <summary>
    /// 시설 보드 (16.11 구현 규칙 단계 9a): HUD 명령 [시설] 또는 B로 열고, 열면 시간이 멈춘다(직무 보드와 같다).
    /// 시설마다 레벨·공사 진행·다음 단계 비용과 [짓기]/[강화]를 보여 주고, 누르면 OrderBuild·OrderUpgrade를 보낸다.
    /// </summary>
    public sealed class FacilityBoardPanel : MonoBehaviour
    {
        const float Width = 900f, Pad = 18f, HeaderHeight = 52f, StatusHeight = 30f, Gap = 6f;
        const float RowPreferred = 48f, RowMin = 30f, ButtonWidth = 96f, ScreenMargin = 104f;
        const float TimberHeight = 34f;

        SimRunner _runner;
        GameData _data;
        RectTransform _root, _panel;
        string _sig;
        bool _open;
        string _contractArea;
        int _quantity, _unitPrice;
        string _error;
        string _placementId;
        bool _placementBuild;
        bool _placementMove;
        Tile? _anchor;
        bool _placementBlocked;
        /// <summary>비축 구매 버튼 한 번에 사는 자재 수.</summary>
        const int BuyBatch = 10;
        public System.Action<IReadOnlyList<Tile>, bool> PlacementPreview { private get; set; }
        public System.Func<Tile> PlacementCenter { private get; set; }
        public System.Action<Tile> FocusPlacement { private get; set; }
        public bool InPlacement => _placementId != null;
        readonly List<Command> _sent = new List<Command>();

        public bool IsOpen => _open;

        public void Build(SimRunner runner)
        {
            _runner = runner;
            _data = runner.Data;
        }

        public void Mount(RectTransform root)
        {
            _root = root;
            Refresh();
        }

        public void Toggle()
        {
            if (_open) Close();
            else Open();
        }

        void Open()
        {
            _open = true;
            _runner.Hold("facilities", true);
            _error = null;
            Refresh();
        }

        void Close()
        {
            ClearPlacement();
            _contractArea = null;
            _open = false;
            _runner.Hold("facilities", false);
            Refresh();
        }

        void Update()
        {
            var keyboard = Keyboard.current;
            if (keyboard != null && _runner != null)
            {
                if (keyboard.bKey.wasPressedThisFrame) Toggle();
                if (_open && keyboard.escapeKey.wasPressedThisFrame)
                {
                    if (_contractArea != null) _contractArea = null;
                    else if (_placementId != null) ClearPlacement();
                    else Close();
                }
            }
            Refresh();
        }

        /// <summary>보낸 명령의 결과: 거절되면 사유를 보여 준다.</summary>
        void Collect(World world)
        {
            if (_sent.Count == 0) return;
            foreach (var r in world.Commands.History.Reverse().Take(64))
            {
                if (!_sent.Contains(r.Command)) continue;
                _sent.Remove(r.Command);
                if (!r.Result.Accepted) _error = _data.Strings.Get(r.Result.ErrorKey);
            }
        }

        public void Refresh()
        {
            var world = _runner?.World;
            if (world == null || _root == null) return;
            Collect(world);
            if (!_open) { Remove(); return; }
            if (_contractArea != null)
            {
                string contractSig = $"contract/{world.Clock.Tick}/{_contractArea}/{_quantity}/{_unitPrice}/{_error}/{_sent.Count}";
                if (_sig != contractSig || _panel == null)
                {
                    Remove();
                    _panel = BuildContractPanel(world);
                    _sig = contractSig;
                }
                return;
            }
            var (warehouse, market) = FacilityBoardModel.MaterialStock(world);
            string stock = _data.Strings.Get("facilities.material_stock", warehouse.ToString(), market.ToString());
            if (_placementId != null)
            {
                string neighbors = NeighborLine(world);
                string placementSig = "placement|" + _error + "|" + stock + "|" + neighbors
                    + "|" + world.Economy?.Treasury.Balance + "|" + world.Economy?.Price(world, ItemIds.Material);
                if (_panel != null && _sig == placementSig) return;
                Remove();
                _panel = BuildPlacementPanel(world, stock, neighbors);
                _sig = placementSig;
                return;
            }

            var rows = FacilityBoardModel.Rows(world, _data);
            string status = _error ?? (_sent.Count > 0 ? _data.Strings.Get("facilities.sent") : _data.Strings.Get("facilities.hint"));
            string sig = FacilityBoardModel.Signature(rows, status) + "|" + Mathf.RoundToInt(_root.rect.height) + "|" + stock;
            if (world.Farm != null) sig += "|" + ShownFarmPreference(world) + "|" + FarmInfo(world);
            var contract = world.Outdoor?.Contract;
            if (contract != null) sig += $"|{contract.AreaId}/{contract.Status}/{contract.Delivered}";
            var timber = world.Timber;
            if (timber != null) sig += "|" + TimberStatus(world) + "|" + TimberError(world)
                + "|" + timber.CheckHerbs(world) + "|" + timber.HerbStock + "|" + timber.HerbChance(world);
            if (world.Outdoor != null)
                foreach (var area in world.Outdoor.Areas)
                    sig += "|" + world.Outdoor.RemainingInArea(world, area.Id) + "|" + world.Outdoor.Check(world, area.Id)
                        + "|" + world.Outdoor.PreferredArea + "|" + world.Outdoor.AreaId + "|" + world.Outdoor.Trips.Count;
            if (world.TerrainWork is { } region)
                sig += "|" + region.Stage + "|" + region.Current + "|" + region.Progress + "|" + region.WindHigh
                    + "|" + region.WaterHigh + "|" + region.DockBuilt + "|" + region.AnchorageFound + "|" + region.Surveyed
                    + "|" + region.Reinforced + "|" + region.CaveClosed + "|" + region.FordGoodsRemaining;
            if (world.Economy != null) sig += "|m" + world.Economy.Market.Stock(ItemIds.Material) + "/" + world.Economy.Stockpile.Material; // 비축 구매 버튼
            if (sig == _sig && _panel != null) return;
            Remove();
            _panel = BuildPanel(world, rows, status, _error != null, stock);
            _sig = sig;
        }

        void Remove()
        {
            _sig = null;
            if (_panel == null) return;
            _panel.gameObject.SetActive(false);
            if (Application.isPlaying) Destroy(_panel.gameObject);
            else DestroyImmediate(_panel.gameObject);
            _panel = null;
        }

        static RectTransform Top(RectTransform r, float x, float y, float w, float h)
        {
            r.anchorMin = r.anchorMax = r.pivot = new Vector2(0, 1);
            r.anchoredPosition = new Vector2(x, -y);
            r.sizeDelta = new Vector2(w, h);
            return r;
        }

        RectTransform BuildPanel(World world, List<FacilityRow> rows, string status, bool statusBad, string stock)
        {
            var s = _data.Strings;
            float fixedHeight = HeaderHeight + Gap + StatusHeight + Gap + Pad * 2f
                + (world.Timber != null ? TimberHeight + Gap : 0);
            var workAreas = world.Outdoor?.Areas;
            if (workAreas != null) fixedHeight += workAreas.Count * (TimberHeight + Gap);
            if (world.TerrainWork != null) fixedHeight += (TimberHeight + Gap) * 2;
            float available = Mathf.Max(0f, _root.rect.height - ScreenMargin - fixedHeight);
            float rowHeight = Jobs.JobBoardModel.RowHeight(rows.Count, available, RowPreferred, RowMin);
            float height = fixedHeight + rows.Count * rowHeight;

            var panel = UiKit.Panel(_root, "Facility Board").Place(new Vector2(0.5f, 0.5f), new Vector2(0, -ScreenMargin / 4f), new Vector2(Width, height));
            var inner = UiKit.Inner(panel);
            var head = UiKit.Header(inner, s.Get("facilities.title"), s.Get("facilities.icon"), "hud_material");
            UiKit.Button(head, "Close", Close, out var closeLabel, 16)
                .GetComponent<RectTransform>().Place(new Vector2(1, 0.5f), new Vector2(-8, 0), new Vector2(84, 30));
            closeLabel.text = s.Get("jobs.close");
            // 비축 구매 (13.9 OrderStockpile, 23.10 단계 10): 시장의 자재를 한 번에 BuyBatch만큼(있는 만큼) 사서 창고로
            int market = world.Economy?.Market.Stock(ItemIds.Material) ?? 0;
            int batch = Mathf.Min(BuyBatch, market);
            var buy = UiKit.Button(head, "BuyMaterial", () => { if (batch > 0) Order(world, new OrderStockpileCommand(ItemIds.Material, batch)); }, out var buyLabel, 15);
            buy.GetComponent<RectTransform>().Place(new Vector2(1, 0.5f), new Vector2(-100, 0), new Vector2(220, 30));
            buyLabel.text = batch > 0 ? s.Get("facilities.buy_material", batch.ToString(), (batch * world.Economy.Price(world, ItemIds.Material)).ToString()) : s.Get("facilities.buy_material_none");
            buy.interactable = batch > 0 && StockpileOrders.Check(world, ItemIds.Material, batch) == null;

            float w = Width - Pad * 2f;
            float y = HeaderHeight + Gap;
            var statusText = UiKit.Text(inner, "Status", 16, statusBad ? UiTheme.Bad : UiTheme.InkMuted, TextAnchor.MiddleLeft, FontStyle.Bold);
            Top(statusText.rectTransform, Pad, y, w - 270, StatusHeight);
            statusText.text = status;
            var stockText = UiKit.Text(inner, "Material stock", 15, UiTheme.Ink, TextAnchor.MiddleRight);
            Top(stockText.rectTransform, Pad + w - 260, y, 260, StatusHeight);
            stockText.text = stock;
            y += StatusHeight + Gap;

            if (world.Timber is TimberSearch timber)
            {
                var strip = UiKit.Image(inner, "Timber", UiTheme.PanelPlain, UiTheme.ParchmentDark).rectTransform;
                Top(strip, Pad, y, w, TimberHeight);
                var detail = UiKit.Text(strip, "Timber status", 15, UiTheme.Ink);
                Top(detail.rectTransform, 10f, 0f, w - 365f, TimberHeight);
                detail.text = TimberStatus(world);
                bool pending = _sent.Any(cmd => cmd is OrderTimberSearchCommand || cmd is OrderHerbSearchCommand || cmd is ImproveHaulToolsCommand);
                if (!timber.Improved && !timber.Worker.HasValue)
                {
                    bool improve = timber.Stock > 0;
                    string blocked = TimberError(world);
                    var button = UiKit.Button(strip, "Timber action", () =>
                    {
                        if (improve) Order(world, new ImproveHaulToolsCommand());
                        else Order(world, new OrderTimberSearchCommand());
                    }, out var label, 14);
                    Top(button.GetComponent<RectTransform>(), w - 345f, 3f, 168f, 28f);
                    label.text = s.Get(improve ? "facilities.timber_improve" : "facilities.timber_near");
                    button.interactable = blocked == null && !pending;
                    HudTip.On(button, () => blocked != null ? s.Get(blocked) : improve ? s.Get("facilities.timber_improve_tip")
                        : s.Get("facilities.timber_near_tip", timber.TimberMinutes.ToString(), timber.TimberChance.ToString("P0")));
                }
                if (timber.HerbOption is HerbSearchDef herbs && !timber.Worker.HasValue)
                {
                    string blocked = timber.CheckHerbs(world);
                    var button = UiKit.Button(strip, "Herb search", () => Order(world, new OrderHerbSearchCommand()), out var label, 14);
                    Top(button.GetComponent<RectTransform>(), w - 175f, 3f, 168f, 28f);
                    label.text = s.Get("facilities.herb_far");
                    button.interactable = blocked == null && !pending;
                    HudTip.On(button, () => blocked != null ? s.Get(blocked)
                        : s.Get("facilities.herb_far_tip", herbs.Minutes.ToString(), timber.HerbChance(world).ToString("P0"),
                            (1f - herbs.TreatmentFactor).ToString("P0")));
                }
                y += TimberHeight + Gap;
            }

            if (world.TerrainWork != null)
            {
                BuildTerrainOrders(inner, world, y, w);
                y += (TimberHeight + Gap) * 2;
            }
            if (workAreas != null)
                foreach (var area in workAreas)
                {
                    BuildForestRow(inner, world, area, y, w);
                    y += TimberHeight + Gap;
                }

            for (int i = 0; i < rows.Count; i++)
            {
                BuildRow(inner, world, rows[i], Pad, y, w, rowHeight - 4f, i);
                y += rowHeight;
            }
            return panel;
        }

        void BuildTerrainOrders(Transform parent, World world, float y, float width)
        {
            var work = world.TerrainWork;
            var s = _data.Strings;
            var region = world.Map.Def.Terrain.Id;
            var strip = UiKit.Image(parent, "Region work", UiTheme.PanelPlain, UiTheme.ParchmentDark).rectTransform;
            Top(strip, Pad, y, width, TimberHeight * 2 + Gap);
            var title = UiKit.Text(strip, "Work status", 16, UiTheme.Ink, TextAnchor.MiddleLeft);
            Top(title.rectTransform, 10, 0, width - 20, TimberHeight);
            string state = region switch
            {
                "coast" => s.Get(work.WindHigh ? "terrain.ui.wind" : "terrain.ui.calm") + " · "
                    + s.Get(work.AnchorageFound ? "terrain.ui.found" : work.DockBuilt ? "terrain.ui.built" : "terrain.ui.unbuilt"),
                "cave" => s.Get(work.CaveClosed ? "terrain.ui.closed" : work.Reinforced ? "terrain.ui.braced"
                    : work.Surveyed ? "terrain.ui.surveyed" : "terrain.ui.unknown"),
                _ => s.Get(work.WaterHigh ? "terrain.ui.highwater" : "terrain.ui.lowwater") + " · "
                    + s.Get("terrain.ui.cargo", work.FordGoodsRemaining.ToString())
            };
            if (work.Surveyed) state += " · " + s.Get("terrain.ui.ore", work.CaveMaterialRemaining.ToString());
            var change = work.NextWindChange(world) ?? work.NextWaterChange(world);
            if (change.HasValue)
                state += " · " + s.Get(region == "coast" ? "terrain.ui.windChange" : "terrain.ui.waterChange",
                    (change.Value - world.Clock.Tick).ToString());
            if (work.Current.HasValue)
                state += " · " + s.Get("terrain.ui.job." + work.Current.Value) + " / " + s.Get("terrain.ui.stage." + work.Stage);
            title.text = s.Get("front.setup.terrain." + region) + "   " + state;
            float slot = (width - 12) / Mathf.Max(1, work.Options.Count);
            int i = 0;
            foreach (var job in work.Options)
            {
                var blocked = work.Check(world, job);
                var button = UiKit.Button(strip, job.ToString(), () => Order(world, new OrderTerrainWorkCommand(job)), out var label, 16);
                Top(button.GetComponent<RectTransform>(), 6 + i++ * slot, TimberHeight, slot - 6, TimberHeight - 2);
                label.text = s.Get(work.CaveClosed && job == TerrainJob.ReinforceCave ? "terrain.ui.repair" : "terrain.ui.job." + job);
                int cost = work.CostOf(job);
                if (cost > 0) label.text += " · " + s.Get("terrain.ui.cost", cost.ToString());
                button.interactable = blocked == null && !_sent.Any(cmd => cmd is OrderTerrainWorkCommand);
                HudTip.On(button, () => blocked != null ? s.Get(blocked) : s.Get("terrain.ui.minutes", work.MinutesOf(job).ToString()));
            }
        }

        void BuildForestRow(Transform parent, World world, OldGrowthWorkAreaDef area, float y, float width)
        {
            var s = _data.Strings;
            var outdoor = world.Outdoor;
            var strip = UiKit.Image(parent, "Forest work area", UiTheme.PanelPlain, UiTheme.ParchmentDark).rectTransform;
            Top(strip, Pad, y, width, TimberHeight);
            var text = UiKit.Text(strip, "Work area status", 15, UiTheme.Ink, TextAnchor.MiddleLeft);
            Top(text.rectTransform, 10f, 0f, width - 325f, TimberHeight);
            string name = s.Get("outdoor.area." + area.Id);
            int risk = outdoor.HerbsAtRisk(world, area.Id);
            string description = world.Map.Def.OldGrowth?.Areas.Contains(area) != true ? s.Get("outdoor.mixed") : s.Get(risk > 0 ? "outdoor.herb_risk" : "outdoor.herb_safe", risk.ToString());
            text.text = s.Get("outdoor.area_stock", name, outdoor.RemainingInArea(world, area.Id).ToString(), description);
            var button = UiKit.Button(strip, "Preferred area", () => Order(world, new SetGatherAreaCommand(area.Id)), out var label, 14);
            Top(button.GetComponent<RectTransform>(), width - 175f, 3f, 168f, 28f);
            label.text = s.Get(outdoor.PreferredArea == area.Id ? "contract.preferred" : "contract.prefer");
            button.interactable = outdoor.RemainingInArea(world, area.Id) > 0 && world.Run.Phase == Talehold.Sim.Run.RunPhase.Life
                && outdoor.PreferredArea != area.Id && !_sent.Any(cmd => cmd is SetGatherAreaCommand);
            var contract = outdoor.Contract;
            bool showContract = contract != null && contract.AreaId == area.Id;
            var inspect = UiKit.Button(strip, "Timber contract", () => OpenContract(world, area.Id), out var caption, 14);
            Top(inspect.GetComponent<RectTransform>(), width - 315f, 3f, 136f, 28f);
            caption.text = showContract ? s.Get("contract." + contract.Status) : s.Get("contract.title");
            inspect.interactable = showContract || contract?.Active != true;

        }

        public void OpenContract(World world, string areaId)
        {
            _contractArea = world.Outdoor.Contract?.Active == true ? world.Outdoor.Contract.AreaId : areaId;
            _quantity = Mathf.Max(1, Mathf.Min(BuyBatch, world.Outdoor.RemainingTimberInArea(world, _contractArea)));
            _unitPrice = Mathf.Max(1, world.Economy.Price(world, ItemIds.Material));
            Open();
        }

        RectTransform BuildContractPanel(World world)
        {
            var s = _data.Strings;
            var outdoor = world.Outdoor;
            var c = outdoor.Contract;
            var panel = UiKit.Panel(_root, "Timber contract").Place(new Vector2(.5f, .5f), Vector2.zero, new Vector2(650, 274));
            var inner = UiKit.Inner(panel);
            bool marketOrder = c?.Active == true && c.AreaId == OutdoorGathering.MarketOrderArea;
            string subject = marketOrder ? (s.Has("item." + c.Kind) ? s.Get("item." + c.Kind) : c.Kind)
                : c?.Active == true ? s.Get("board." + c.Kind) : s.Get("contract.title");
            string location = marketOrder ? s.Get("board.title") : s.Get("outdoor.area." + _contractArea);
            UiKit.Header(inner, subject + " · " + location, s.Get("facilities.icon"), "hud_material");

            void Line(string message, int y)
            {
                var label = UiKit.Text(inner, "Terms", 16, UiTheme.Ink, TextAnchor.MiddleLeft);
                Top(label.rectTransform, 18, y, 610, 33);
                label.text = message;
            }
            Button Action(string caption, float x, float y, float width, System.Action click)
            {
                var button = UiKit.Button(inner, caption, () => click(), out var label, 15);
                Top(button.GetComponent<RectTransform>(), x, y, width, 30);
                label.text = caption;
                return button;
            }

            Action(s.Get("jobs.close"), 544, 10, 82, Close);
            bool pending = _sent.Any(cmd => cmd is PostTimberContractCommand || cmd is CancelTimberContractCommand);
            if (c?.Active == true)
            {
                string worker = c.Worker.HasValue ? world.Characters.Get(c.Worker.Value)?.Name : null;
                Line(s.Get("contract.progress", worker ?? s.Get("contract.Waiting"), c.Delivered.ToString(), c.Quantity.ToString()), 62);
                string reason = pending && _runner.Stopped ? "contract.resume" : outdoor.ContractWaitingReason(world);
                int? minutes = outdoor.MinutesToContractDropoff(world);
                Line(reason != null ? s.Get(reason) : minutes.HasValue ? s.Get("contract.arrival", minutes.Value.ToString()) :
                    s.Get(outdoor.Returning ? "contract.return" : "contract.work"), 102);
                Line(s.Get("contract.held", c.UnitPrice.ToString(), c.Escrow.ToString()), 144);
                Action(s.Get("contract.cancel"), 20, 205, 192, () => Order(world, new CancelTimberContractCommand())).interactable = !pending;
                return panel;
            }

            int timber = outdoor.RemainingTimberInArea(world, _contractArea);
            Line(s.Get("contract.quantity", _quantity.ToString(), timber.ToString()), 62);
            Line(s.Get("contract.offer", _unitPrice.ToString(), world.Economy.Price(world, ItemIds.Material).ToString()), 102);
            void Step(int y, bool quantity)
            {
                var minus = Action("−", 530, y, 42, () => { if (quantity) _quantity--; else _unitPrice--; Refresh(); });
                minus.interactable = !pending && (quantity ? _quantity : _unitPrice) > 1;
                var plus = Action("+", 580, y, 42, () => { if (quantity) _quantity++; else _unitPrice++; Refresh(); });
                plus.interactable = !pending && (quantity ? _quantity < timber : _unitPrice < world.Economy.Treasury.Balance);
            }
            Step(62, true);
            Step(102, false);
            Line(s.Get("contract.deposit", ((long)_unitPrice * _quantity).ToString(), world.Economy.Treasury.Balance.ToString()), 144);
            string blocked = outdoor.CheckContract(world, _contractArea, _quantity, _unitPrice);
            Line(_error ?? (pending ? s.Get(_runner.Stopped ? "contract.resume" : "facilities.sent") : blocked != null ? s.Get(blocked) :
                c?.AreaId == _contractArea ? s.Get("contract.last", s.Get("contract." + c.Status), c.Delivered.ToString()) : s.Get("contract.on_arrival")), 182);
            if (c?.FailureReason != null && c.AreaId == _contractArea)
            {
                var reason = UiKit.Text(inner, "Previous interruption", 14, UiTheme.Bad, TextAnchor.MiddleLeft);
                Top(reason.rectTransform, 224, 223, 400, 30);
                reason.text = s.Get(c.FailureReason);
            }
            Action(s.Get("contract.post"), 20, 223, 192,
                () => Order(world, new PostTimberContractCommand(_contractArea, _quantity, _unitPrice))).interactable = !pending && blocked == null;
            return panel;
        }

        string TimberError(World world) => world.Timber.Stock > 0
            ? world.Timber.CheckUpgrade(world) : world.Timber.CheckSearch(world);

        string TimberStatus(World world)
        {
            var timber = world.Timber;
            var s = _data.Strings;
            string herbStock = timber.HerbOption != null ? " · " + s.Get("facilities.herb_stock", timber.HerbStock.ToString(),
                timber.HerbOption.Capacity.ToString()) : "";
            if (timber.Worker.HasValue && timber.SearchingHerbs)
            {
                string explorer = world.Characters.Get(timber.Worker.Value)?.Name ?? "";
                return timber.Returning ? s.Get("facilities.herb_return", explorer)
                    : s.Get("facilities.herb_progress", explorer, timber.Progress.ToString(), timber.Required.ToString());
            }
            if (timber.Worker.HasValue)
            {
                string worker = world.Characters.Get(timber.Worker.Value)?.Name ?? "";
                return timber.Returning ? s.Get("facilities.timber_return", worker)
                    : s.Get("facilities.timber_progress", worker, timber.Progress.ToString(), timber.Required.ToString());
            }
            if (timber.Improved)
                return s.Get("facilities.timber_improved", world.Haul.Capacity(world, ItemIds.Food).ToString(),
                    world.Haul.Capacity(world, ItemIds.Material).ToString()) + herbStock;
            return s.Get("facilities.timber_stock", timber.Stock.ToString()) + herbStock;
        }

        void BuildRow(Transform parent, World world, FacilityRow row, float x, float y, float w, float h, int index)
        {
            var s = _data.Strings;
            var band = UiKit.Image(parent, "Row " + row.Def.Id, UiTheme.PanelPlain, index % 2 == 0 ? UiTheme.ParchmentDark : new Color(0.93f, 0.88f, 0.76f));
            Top(band.rectTransform, x, y, w, h);
            var t = band.transform;

            var name = UiKit.Text(t, "Name", 18, UiTheme.Ink, TextAnchor.MiddleLeft, FontStyle.Bold);
            Top(name.rectTransform, 12f, 0f, 180f, h);
            name.text = FacilityOrders.PlaceName(_data, row.Def.Id);

            var level = UiKit.Text(t, "Level", 15, UiTheme.Ink, TextAnchor.MiddleLeft);
            Top(level.rectTransform, 196f, 0f, 150f, h);
            level.text = row.Level == 0 ? s.Get("facilities.unbuilt") : s.Get("facilities.level", row.Level.ToString(), row.MaxLevel.ToString());

            if (row.Building != null)
            {
                float detailsWidth = w - 366f;
                level.text = s.Get("facilities.building", row.Building.Value.ToString(), row.Progress.ToString());
                var details = UiKit.Text(t, "Construction Details", 13, UiTheme.Ink, TextAnchor.MiddleLeft);
                details.lineSpacing = 0.9f;
                details.text = row.WorkSummary;
                Top(details.rectTransform, 350f, 0f, detailsWidth, h - 3f);

                var track = UiKit.Image(t, "Construction Progress", null, UiTheme.Parchment);
                Top(track.rectTransform, 350f, h - 3f, detailsWidth, 2f);
                var fill = UiKit.Image(track.transform, "Completed Work", null, UiTheme.Gold);
                Top(fill.rectTransform, 0f, 0f, detailsWidth * row.Progress / 100f, 2f);
                return;
            }

            var info = UiKit.Text(t, "Info", 14, UiTheme.InkMuted, TextAnchor.MiddleLeft);
            Top(info.rectTransform, 350f, 0f, w - 350f - 2f * ButtonWidth - 28f, h);
            info.text = Info(row);
            if (world.Farm != null && row.Def.Id == world.Farm.Place && row.Level > 0) // 짓기 전에는 비용을 보인다
            {
                var farm = world.Farm;
                string preferred = ShownFarmPreference(world);
                string[] choices = new[] { "" }.Concat(farm.Seeds.Keys).ToArray();
                int next = (System.Array.IndexOf(choices, preferred) + 1) % choices.Length;
                level.rectTransform.sizeDelta = new Vector2(61f, h);
                var policy = UiKit.Button(t, "CropPreference",
                    () => Order(world, new SetFarmPreferenceCommand(choices[next])), out var policyLabel, 14);
                policyLabel.text = s.Get(preferred == "" ? "farm.policy.auto" : "farm.crop." + preferred);
                Top(policy.GetComponent<RectTransform>(), 262f, (h - 26f) / 2f, 79f, 26f);
                info.text = FarmInfo(world);
            }

            var entry = world.Map.Facilities.Find(row.Def.Id);
            float bh = Mathf.Min(30f, h - 6f);
            if (PlacementPreview != null && ConstructionSite.CanRelocate(world.Map, entry))
            {
                var move = UiKit.Button(t, "Move", () => StartMove(world, entry), out var moveLabel, 16);
                moveLabel.text = s.Get("facilities.move");
                float right = row.Build.HasValue ? 2f * ButtonWidth + 16f : ButtonWidth + 8f;
                Top(move.GetComponent<RectTransform>(), w - right, (h - bh) / 2f, ButtonWidth, bh);
            }
            if (row.Build == null) return;
            bool build = row.Build.Value;
            var button = UiKit.Button(t, "Order", () => PreviewOrder(world, row, build), out var label, 16);
            button.GetComponent<Image>().color = row.Blocked == null ? UiTheme.Gold : UiTheme.Parchment;
            button.interactable = row.Blocked == null || (PlacementPreview != null && row.Blocked != "err.facility_locked");
            label.text = s.Get(build && PlacementCenter != null && row.Def.PlotValid
                ? "facilities.place" : build ? "facilities.build" : "facilities.upgrade");
            Top(button.GetComponent<RectTransform>(), w - ButtonWidth - 8f, (h - bh) / 2f, ButtonWidth, bh);
        }

        string FarmInfo(World world)
        {
            var farm = world.Farm;
            var seedStock = string.Join(" / ", farm.Seeds.Select(pair =>
                _data.Strings.Get("farm.crop." + pair.Key) + " " + pair.Value));
            int ripe = farm.Plots.Values.Count(p => p.Soil == FarmSoil.Planted && farm.GrowthFraction(world, p) >= 1f);
            return _data.Strings.Get("farm.ui.status", seedStock, ripe.ToString());
        }

        string ShownFarmPreference(World world) =>
            _sent.OfType<SetFarmPreferenceCommand>().LastOrDefault()?.Crop ?? world.Farm.PreferredCrop;

        void PreviewOrder(World world, FacilityRow row, bool build)
        {
            var entry = world.Map.Facilities.Find(row.Def.Id);
            var shape = ConstructionSite.ShapeRect(entry.Def, entry.Level + 1);
            var tiles = ConstructionSite.PlacementTiles(entry, entry.Level + 1).ToArray();
            if (PlacementPreview == null || tiles.Length == 0)
            {
                if (row.Blocked == null) Order(world, row.Def.Id, build);
                else { _error = row.Blocked; Refresh(); }
                return;
            }
            _placementId = row.Def.Id;
            _placementBuild = build;
            _placementMove = false;
            _anchor = build && shape != null && shape.Length == 4 && PlacementCenter != null
                ? CenteredAnchor(PlacementCenter(), shape) : (Tile?)null;
            if (!_anchor.HasValue)
                FocusPlacement?.Invoke(new Tile((tiles.Min(t => t.X) + tiles.Max(t => t.X)) / 2,
                    (tiles.Min(t => t.Y) + tiles.Max(t => t.Y)) / 2));
            UpdatePlacement(world);
            Refresh();
        }

        void StartMove(World world, FacilityLevels.Entry entry)
        {
            var r = MapComposer.ShiftRect(ConstructionSite.ShapeRect(entry.Def, entry.Level), entry.Offset); // 건물 없는 시설은 부지 견본
            _placementId = entry.Def.Id;
            _placementBuild = false;
            _placementMove = true;
            _anchor = new Tile(r[0], r[1]);
            FocusPlacement?.Invoke(new Tile(r[0] + (r[2] - 1) / 2, r[1] + (r[3] - 1) / 2));
            UpdatePlacement(world);
            Refresh();
        }

        static Tile CenteredAnchor(Tile center, int[] shape) =>
            new Tile(center.X - (shape[2] - 1) / 2, center.Y - (shape[3] - 1) / 2);

        public void PointPlacement(Tile center, bool pointerMoved, bool confirm)
        {
            var world = _runner.World;
            var entry = world.Map.Facilities.Find(_placementId);
            if (_anchor.HasValue && (pointerMoved || confirm))
            {
                var anchor = CenteredAnchor(center, ConstructionSite.ShapeRect(entry.Def, entry.Level + (_placementMove ? 0 : 1)));
                if (anchor != _anchor.Value)
                {
                    _anchor = anchor;
                    UpdatePlacement(world);
                    Refresh();
                }
            }
            if (confirm) ConfirmPlacement(world);
        }

        void UpdatePlacement(World world)
        {
            var entry = world.Map.Facilities.Find(_placementId);
            int target = entry.Level + (_placementMove ? 0 : 1);
            _error = _placementMove ? FacilityOrders.CheckMove(world, _placementId, _anchor.Value)
                : FacilityOrders.Check(world, _placementId, _placementBuild, _anchor);
            bool placementError = _error == ConstructionSite.PlacementError || _error == ConstructionSite.OutsideBuildAreaError || _error == ConstructionSite.CutsPathError;
            _placementBlocked = placementError || (_error != "err.same_location" && ConstructionSite.Obstructed(world.Map, entry, target, _anchor));
            if (_placementBlocked && !placementError) _error = ConstructionSite.PlacementError; // 짓는 땅·길 사유는 그대로 보인다
            // 기준 칸이 있으면 다 키운 모양 전체를 보인다(짓는 땅·다른 시설과의 겹침이 그 모양으로 판정되므로, 23.3 화면)
            var preview = _anchor.HasValue
                ? ConstructionSite.FinalFootprint(entry.Def, ConstructionSite.OffsetFor(ConstructionSite.ShapeRect(entry.Def, target), _anchor.Value))
                : ConstructionSite.PlacementTiles(entry, target, _anchor);
            PlacementPreview?.Invoke(preview.ToArray(), _placementBlocked);
        }

        void ClearPlacement()
        {
            if (_placementId == null) return;
            _placementId = null;
            _anchor = null;
            _error = null;
            PlacementPreview?.Invoke(null, false);
        }

        RectTransform BuildPlacementPanel(World world, string stock, string neighbors)
        {
            var facility = world.Map.Facilities.Find(_placementId);
            var nextCost = facility.Def.Level(facility.Level + 1)?.Cost;
            var (silver, material) = _placementMove ? FacilityOrders.MoveCost(facility.Def)
                : (nextCost?.Silver ?? 0, nextCost?.Material ?? 0);
            var purchase = _error == "err.no_material" ? FacilityBoardModel.MaterialPurchase(world, material) : default;
            var panel = UiKit.Panel(_root, "Confirm placement").Place(
                new Vector2(0.5f, 0f), new Vector2(0f, 118f), new Vector2(680f, 152f));
            var inner = UiKit.Inner(panel);
            var s = _data.Strings;
            bool choosePosition = _error == null || _error == "err.same_location";
            var status = UiKit.Text(inner, "Placement status", 16, choosePosition ? UiTheme.Ink : UiTheme.Bad,
                TextAnchor.MiddleCenter, FontStyle.Bold);
            status.rectTransform.Place(new Vector2(0.5f, 0.5f), new Vector2(0f, 54f), new Vector2(640f, 26f));
            var materials = UiKit.Text(inner, "Placement materials", 15, UiTheme.Ink, TextAnchor.MiddleCenter);
            materials.rectTransform.Place(new Vector2(0.5f, 0.5f), new Vector2(0f, 29f), new Vector2(640f, 22f));
            materials.text = s.Get("facilities.material_required", material.ToString(), stock);
            var near = UiKit.Text(inner, "Placement neighbors", 14, UiTheme.InkMuted, TextAnchor.MiddleCenter);
            near.rectTransform.Place(new Vector2(0.5f, 0.5f), new Vector2(0f, 5f), new Vector2(640f, 22f));
            near.text = neighbors;
            status.text = choosePosition
                ? s.Get(_anchor.HasValue ? "facilities.free_placement" : "facilities.placement", FacilityOrders.PlaceName(_data, _placementId))
                : s.Get(_error);
            if (purchase.Blocked != null) status.text += " " + s.Get(purchase.Blocked);
            bool buy = purchase.Quantity > 0;
            if (buy && purchase.Price + silver > world.Economy.Treasury.Balance)
                status.text += " " + s.Get("facilities.material_purchase_funds");
            var action = UiKit.Button(inner, "Confirm", () =>
            {
                if (!buy) { ConfirmPlacement(world); return; }
                ClearPlacement();
                Order(world, new OrderStockpileCommand(ItemIds.Material, purchase.Quantity));
                Close();
            }, out var confirm, 16);
            action.GetComponent<RectTransform>().Place(new Vector2(0.5f, 0.5f), new Vector2(115f, -29f), new Vector2(210f, 34f));
            action.interactable = buy || _error == null;
            confirm.text = buy ? s.Get("facilities.buy_shortage", purchase.Quantity.ToString(), purchase.Price.ToString())
                : s.Get(_placementMove ? "facilities.move" : _placementBuild ? "facilities.build" : "facilities.upgrade");
            UiKit.Button(inner, "Cancel", () => { ClearPlacement(); Refresh(); }, out var cancel, 16)
                .GetComponent<RectTransform>().Place(new Vector2(0.5f, 0.5f), new Vector2(-85f, -29f), new Vector2(150f, 34f));
            cancel.text = s.Get("jobs.close");
            return panel;
        }

        string NeighborLine(World world)
        {
            var s = _data.Strings;
            var entry = world.Map.Facilities.Find(_placementId);
            if (entry == null || !_anchor.HasValue) return "";
            int target = entry.Level + (_placementMove ? 0 : 1);
            var shape = ConstructionSite.ShapeRect(entry.Def, target);
            var rect = new[] { _anchor.Value.X, _anchor.Value.Y, shape[2], shape[3] };
            var names = FacilityBoardModel.NeighborsAt(world, _data, _placementId, rect).Select(id => FacilityOrders.PlaceName(_data, id)).ToList();
            return names.Count == 0 ? s.Get("facilities.no_neighbors") : s.Get("facilities.neighbors", string.Join(" · ", names));
        }

        void ConfirmPlacement(World world)
        {
            UpdatePlacement(world);
            if (_error != null) { Refresh(); return; }
            Command command = _placementMove ? new OrderMoveFacilityCommand(_placementId, _anchor.Value) :
                _placementBuild ? (Command)new OrderBuildCommand(_placementId, _anchor) : new OrderUpgradeCommand(_placementId);
            ClearPlacement();
            Order(world, command);
            Close();
        }

        string Info(FacilityRow row)
        {
            var s = _data.Strings;
            if (row.Build == null)
                return s.Get(row.Level >= row.MaxLevel ? "facilities.max" : "facilities.demand");
            var c = row.NextCost;
            string cost = s.Get("facilities.cost", c.Silver.ToString(), c.Material.ToString(), c.Work.ToString());
            if (row.Blocked == "err.facility_locked") return FacilityBoardModel.UnlockText(_data, row.Def) ?? s.Get(row.Blocked); // 23.5 조건은 보인다
            return row.Blocked == null ? cost : cost + " · " + s.Get(row.Blocked);
        }

        void Order(World world, string id, bool build)
        {
            Command cmd = build ? (Command)new OrderBuildCommand(id) : new OrderUpgradeCommand(id);
            Order(world, cmd);
        }

        void Order(World world, Command cmd)
        {
            world.Enqueue(cmd);
            _sent.Add(cmd);
            _error = null;
            Refresh();
        }

        /// <summary>에디터 스냅샷 도구: 보드를 연다.</summary>
        public void OpenForSnapshot()
        {
            if (!_open) Open();
            Refresh();
        }
    }
}
