using System;
using System.Collections.Generic;
using System.Linq;
using Talehold.Data;
using Talehold.Sim.Core;
using Talehold.Sim.Economy;
using Talehold.Sim.Run;
using Talehold.View.Portraits;
using UnityEngine;
using UnityEngine.UI;

namespace Talehold.View.Ui
{
    public sealed partial class GameHud
    {
        sealed class MarketRow
        {
            public RectTransform Root;
            public string Item;
            public CharacterId Seller;
            public Image Portrait;
            public Text Seal;
            public Text SellerName, Name, Stock, Quantity, Price;
            public Button Minus, Plus, Buy;
            public int Count = 1;
        }

        const int MarketPageSize = 4;
        readonly List<MarketRow> _marketRows = new List<MarketRow>();
        RectTransform _marketCard, _salesPage, _requestPage;
        bool _goodsRequest;
        string _requestedGoods;
        Button _modeButton;
        Text _modeLabel;
        Text _salesTab;
        Text _marketFunds, _marketStatus, _marketPageLabel, _facilityMore, _requestTab;
        Text _areaLabel, _kindLabel, _qtyLabel, _payLabel, _terms, _requestSummary, _postLabel;
        Button _marketPrev, _marketNext, _post, _areaButton, _kindButton, _qtyDown, _qtyUp, _payDown, _payUp;
        bool _marketDetails, _requests;
        int _marketPage, _areaIndex, _kindIndex, _requestQuantity = 1, _requestPrice;
        readonly string[] _kinds = { "any", MapScenery.TreeKind, MapScenery.RockKind };
        Command _boardCommand;
        string _marketReceipt;

        string BoardText(string key, params string[] args) => _data.Strings.Get("board." + key, args);
        static RectTransform BoardBox(RectTransform root, string name, int x, int y, int w,
                                      int h) => UiKit.Rect(name, root).Place(Vector2.up, new Vector2(x, -y), new Vector2(w, h));

        static Text BoardLabel(RectTransform root, string name, int x, int y, int w, int h, int size, bool title = false)
        {
            var text = UiKit.Text(root, name, size, UiTheme.Ink, TextAnchor.MiddleLeft, title ? FontStyle.Bold : FontStyle.Normal);
            text.rectTransform.Place(Vector2.up, new Vector2(x, -y), new Vector2(w, h));
            text.font = UiTheme.TitleFont;
            return text;
        }

        static Button BoardButton(RectTransform root, string name, int x, int y, int w, string caption, Action click, out Text label)
        {
            var button = UiKit.Button(root, name, () => click(), out label, 16);
            button.GetComponent<RectTransform>().Place(Vector2.up, new Vector2(x, -y), new Vector2(w, 36));
            label.text = caption;
            return button;
        }

        static RectTransform Paper(RectTransform root, string name, int x, int y, int w, int h)
        {
            var rect = BoardBox(root, name, x, y, w, h);
            UiKit.Image(rect, "Shadow", UiTheme.PanelPlain, UiTheme.Hex("493123")).rectTransform.Fill(-1, 4, -3, -4);
            UiKit.Image(rect, "Paper", UiTheme.PanelPlain, UiTheme.Hex("F0DFC0")).rectTransform.Fill();
            UiKit.Image(rect, "Brass pin", UiTheme.Circle, UiTheme.Hex("B58642"), false)
                .rectTransform.Place(new Vector2(.5f, 1), new Vector2(0, -3), new Vector2(10, 10));
            return rect;
        }

        void BuildMarketCard(RectTransform root)
        {
            _marketCard = UiKit.Panel(root, "Market").Place(new Vector2(.5f, .5f), Vector2.zero, new Vector2(840, 510));
            var sheet = (RectTransform)UiKit.Inner(_marketCard);
            var timber = Art.ArtRegistry.Current.Tile("floor_wood");
            for (int plank = 0; plank < 4; plank++)
            {
                var wood = BoardBox(sheet, "Wood", 8 + 206 * plank, 8, 206, 494).gameObject.AddComponent<RawImage>();
                wood.texture = timber;
                wood.color = timber != null ? UiTheme.Hex("D7B190") : UiTheme.Hex("885E41");
                wood.raycastTarget = false;
            }
            var header = Paper(sheet, "Sign", 18, 12, 804, 66);
            BoardLabel(header, "Title", 18, 14, 182, 40, 26, true).text = BoardText("title");
            BoardButton(header, "Sales", 208, 17, 128, BoardText("sales"), () => SwitchBoard(false), out _salesTab);
            BoardButton(header, "Requests", 346, 17, 170, "", () => SwitchBoard(true), out _requestTab);
            BoardButton(header, "Details", 615, 17, 108, _data.Strings.Get("market.details"),
                        () =>
                        {
                            _marketDetails = true;
                            Refresh(true);
                        },
                        out _);
            BoardButton(header, "Close", 742, 17, 44, "×", () => SelectFacility(null), out _);

            _salesPage = BoardBox(sheet, "Notices", 20, 88, 800, 332);
            for (int i = 0; i < MarketPageSize; i++)
            {
                var row = new MarketRow { Root = Paper(_salesPage, "Sale notice " + i, (i % 2) * 402, (i / 2) * 165, 392, 155) };
                row.Portrait = UiKit.Image(row.Root, "Portrait", null, Color.white, false);
                row.Portrait.rectTransform.Place(Vector2.up, new Vector2(12, -20), new Vector2(91, 90));
                row.Portrait.preserveAspect = true;
                row.Seal = BoardLabel(row.Root, "Fortress seal", 12, 44, 91, 37, 20, true);
                row.Seal.alignment = TextAnchor.MiddleCenter;
                row.Seal.color = UiTheme.GoldLight;
                row.Seal.text = BoardText("seal");
                row.SellerName = BoardLabel(row.Root, "Seller", 116, 11, 258, 29, 18, true);
                row.Name = BoardLabel(row.Root, "Item", 116, 42, 258, 36, 23, true);
                row.Stock = BoardLabel(row.Root, "Stock", 116, 80, 258, 27, 16);
                row.Minus = BoardButton(row.Root, "Less", 116, 110, 37, "−",
                                        () =>
                                        {
                                            row.Count--;
                                            Refresh(true);
                                        },
                                        out _);
                row.Quantity = BoardLabel(row.Root, "Quantity", 156, 110, 39, 36, 17);
                row.Quantity.alignment = TextAnchor.MiddleCenter;
                row.Plus = BoardButton(row.Root, "More", 198, 110, 37, "+",
                                       () =>
                                       {
                                           row.Count++;
                                           Refresh(true);
                                       },
                                       out _);
                row.Buy = BoardButton(row.Root, "Buy", 244, 110, 135, "",
                                      () => QueueBoard(new OrderStockpileCommand(row.Item, row.Count, row.Seller)), out row.Price);
                _marketRows.Add(row);
            }
            _requestPage = Paper(sheet, "Commission notice", 34, 90, 772, 315);
            BoardLabel(_requestPage, "Heading", 28, 13, 710, 38, 24, true).text = BoardText("request");
            _modeButton = BoardButton(_requestPage, "Commission type", 485, 13, 247, "", () =>
            {
                _goodsRequest = !_goodsRequest;
                _requestPrice = 0;
                Refresh(true);
            }, out _modeLabel);
            _areaButton = BoardButton(_requestPage, "Area", 28, 65, 344, "",
                                      () =>
                                      {
                                          _areaIndex++;
                                          Refresh(true);
                                      },
                                      out _areaLabel);
            _kindButton = BoardButton(_requestPage, "Resource", 388, 65, 344, "",
                                      () =>
                                      {
                                          if (_goodsRequest)
                                          {
                                              var goods = _runner.World.Outdoor.OrderableGoods(_runner.World).ToList();
                                              if (goods.Count > 0) _requestedGoods = goods[(goods.IndexOf(_requestedGoods) + 1) % goods.Count];
                                              _requestPrice = 0;
                                          }
                                          else _kindIndex = (_kindIndex + 1) % _kinds.Length;
                                          Refresh(true);
                                      },
                                      out _kindLabel);
            _qtyLabel = BoardLabel(_requestPage, "Quantity", 30, 117, 220, 40, 20, true);
            _payLabel = BoardLabel(_requestPage, "Unit price", 390, 117, 220, 40, 20, true);
            _qtyDown = BoardButton(_requestPage, "Quantity down", 266, 119, 44, "−",
                                   () =>
                                   {
                                       _requestQuantity--;
                                       Refresh(true);
                                   },
                                   out _);
            _qtyUp = BoardButton(_requestPage, "Quantity up", 324, 119, 44, "+",
                                 () =>
                                 {
                                     _requestQuantity++;
                                     Refresh(true);
                                 },
                                 out _);
            _payDown = BoardButton(_requestPage, "Price down", 626, 119, 44, "−",
                                   () =>
                                   {
                                       _requestPrice--;
                                       Refresh(true);
                                   },
                                   out _);
            _payUp = BoardButton(_requestPage, "Price up", 684, 119, 44, "+",
                                 () =>
                                 {
                                     _requestPrice++;
                                     Refresh(true);
                                 },
                                 out _);
            _terms = BoardLabel(_requestPage, "Terms", 30, 169, 700, 36, 18);
            _requestSummary = BoardLabel(_requestPage, "Progress", 30, 209, 700, 38, 17);
            _post = BoardButton(_requestPage, "Post or cancel", 28, 257, 335, "", PostBoardRequest, out _postLabel);

            var footer = Paper(sheet, "Board footer", 18, 421, 804, 73);
            _marketFunds = BoardLabel(footer, "Funds", 16, 9, 530, 28, 17, true);
            _marketStatus = BoardLabel(footer, "Receipt", 16, 38, 595, 26, 15);
            _marketPrev = BoardButton(footer, "Previous", 621, 22, 40, "‹",
                                      () =>
                                      {
                                          _marketPage--;
                                          Refresh(true);
                                      },
                                      out _);
            _marketPageLabel = BoardLabel(footer, "Page", 670, 22, 58, 36, 17);
            _marketNext = BoardButton(footer, "Next", 740, 22, 40, "›",
                                      () =>
                                      {
                                          _marketPage++;
                                          Refresh(true);
                                      },
                                      out _);
            _marketCard.gameObject.SetActive(false);
        }

        void SwitchBoard(bool requests)
        {
            _requests = requests;
            _marketReceipt = null;
            Refresh(true);
        }

        void QueueBoard(Command command)
        {
            if (_boardCommand != null)
                return;
            _boardCommand = command;
            _runner.World.Enqueue(command);
            Refresh(true);
        }

        void PostBoardRequest()
        {
            var outdoor = _runner.World.Outdoor;
            if (outdoor?.Contract?.Active == true)
                QueueBoard(new CancelTimberContractCommand());
            else if (_goodsRequest)
                QueueBoard(new PostTimberContractCommand(OutdoorGathering.MarketOrderArea, _requestQuantity, _requestPrice, _requestedGoods));
            else if (outdoor != null && outdoor.Areas.Count > 0)
                QueueBoard(new PostTimberContractCommand(outdoor.Areas[_areaIndex].Id, _requestQuantity, _requestPrice, _kinds[_kindIndex]));
        }

        void RefreshMarket(World world)
        {
            var canvasRect = ((RectTransform)_marketCard.parent).rect;
            float scale = Mathf.Min(1.35f, (canvasRect.width - 24) / 840, (canvasRect.height - 32) / 510);
            _marketCard.localScale = Vector3.one * Mathf.Max(0.1f, scale);
            var eco = world.Economy;
            var s = _data.Strings;
            if (_boardCommand != null)
            {
                var record = world.Commands.History.LastOrDefault(r => r.Command == _boardCommand);
                if (record.Command != null)
                {
                    _marketReceipt = !record.Result.Accepted ? s.Get(record.Result.ErrorKey)
                                     : _boardCommand is OrderStockpileCommand buy
                                         ? s.Get("market.receipt", Item(buy.Item), buy.Received.ToString())
                                         : s.Get("contract." + world.Outdoor.Contract.Status);
                    _boardCommand = null;
                }
            }
            _marketFunds.text = s.Get("market.funds", eco.Treasury.Balance.ToString());
            _marketStatus.text = _boardCommand != null ? s.Get("market.pending") : _marketReceipt ?? "";
            var contract = world.Outdoor?.Contract;
            _requestTab.text = BoardText("requests") + (contract?.Active == true ? " · " + s.Get("contract." + contract.Status) : "");
            _salesTab.color = !_requests ? UiTheme.Ink : UiTheme.InkMuted;
            _requestTab.color = _requests ? UiTheme.Ink : UiTheme.InkMuted;
            _salesPage.gameObject.SetActive(!_requests);
            _requestPage.gameObject.SetActive(_requests);
            _marketPrev.gameObject.SetActive(false);
            _marketNext.gameObject.SetActive(false);
            _marketPageLabel.text = "";
            if (_requests)
            {
                RefreshRequest(world);
                return;
            }
            var offers = eco.Market.Lots.Where(l => eco.Def.Prices.TryGetValue(l.Item, out int price) && price > 0)
                             .GroupBy(l => (l.Owner, l.Item))
                             .OrderBy(g => g.Key.Owner.Value)
                             .ThenBy(g => g.Key.Item, StringComparer.Ordinal)
                             .ToList();
            int pages = Math.Max(1, (offers.Count + MarketPageSize - 1) / MarketPageSize);
            _marketPage = Mathf.Clamp(_marketPage, 0, pages - 1);
            if (offers.Count == 0 && _boardCommand == null)
                _marketStatus.text = BoardText("empty");
            _marketPrev.gameObject.SetActive(pages > 1);
            _marketNext.gameObject.SetActive(pages > 1);
            _marketPageLabel.text = pages > 1 ? $"{_marketPage+1}/{pages}" : "";
            _marketPrev.interactable = _marketPage > 0;
            _marketNext.interactable = _marketPage + 1 < pages;
            for (int i = 0; i < _marketRows.Count; i++)
            {
                var row = _marketRows[i];
                int index = _marketPage * MarketPageSize + i;
                row.Root.gameObject.SetActive(index < offers.Count);
                if (index >= offers.Count)
                    continue;
                var offer = offers[index];
                var (seller, item) = offer.Key;
                if (row.Seller != seller || row.Item != item)
                    row.Count = 1;
                row.Seller = seller;
                row.Item = item;
                var c = seller == Market.Fortress ? null : world.Characters.Get(seller);
                row.Seal.gameObject.SetActive(c == null);
                row.SellerName.text = c?.Name ?? BoardText("fortress");
                row.Portrait.sprite =
                    c == null ? UiTheme.Medal
                              : Art.ArtRegistry.Current.Portrait(c.ArchetypeId, EmotionIds.Calm) ??
                                    PlaceholderPortrait.Get(_data.Balance.PlaceholderArt, c.ArchetypeId, c.RaceId, c.JobId, EmotionIds.Calm);
                int stock = offer.Sum(l => l.Quantity), unit = eco.Price(world, item);
                int max = Math.Min(stock, eco.Treasury.Balance / unit);
                row.Count = Mathf.Clamp(row.Count, 1, Math.Max(1, max));
                row.Name.text = Item(item);
                row.Stock.text = BoardText("stock", stock.ToString(), unit.ToString(), eco.Stockpile.Count(item).ToString());
                row.Quantity.text = row.Count.ToString();
                row.Minus.interactable = row.Count > 1;
                row.Plus.interactable = row.Count < max;
                row.Buy.interactable = max > 0 && world.Run.Phase == RunPhase.Life && _boardCommand == null;
                row.Price.text = max <= 0 ? s.Get("market.poor") : s.Get("market.buy", ((long)unit * row.Count).ToString());
            }
        }

        void RefreshRequest(World world)
        {
            var s = _data.Strings;
            var outdoor = world.Outdoor;
            var c = outdoor?.Contract;
            bool active = c?.Active == true;
            bool areas = outdoor != null && outdoor.Areas.Count > 0;
            bool goodsOrder = active ? c.AreaId == OutdoorGathering.MarketOrderArea : _goodsRequest;
            bool edit = outdoor != null && (goodsOrder || areas) && !active && _boardCommand == null && world.Run.Phase == RunPhase.Life;
            if (areas)
                _areaIndex %= (outdoor.Areas.Count);
            string area = active ? c.AreaId : areas ? outdoor.Areas[_areaIndex].Id : null;
            if (goodsOrder && !active)
            {
                var goods = outdoor.OrderableGoods(world).ToList();
                if (!goods.Contains(_requestedGoods)) _requestedGoods = goods.FirstOrDefault();
            }
            if (goodsOrder) area = OutdoorGathering.MarketOrderArea;
            string kind = active ? c.Kind : goodsOrder ? _requestedGoods : _kinds[_kindIndex];
            int available = goodsOrder ? Math.Max(1, world.Economy.Treasury.Balance) : area == null ? 0 : outdoor.AvailableForContract(world, area, kind);
            int balance = world.Economy.Treasury.Balance;
            if (_requestPrice == 0)
                _requestPrice = world.Economy.Price(world, goodsOrder && kind != null ? kind : ItemIds.Material);
            _requestQuantity = Mathf.Clamp(_requestQuantity, 1, Math.Max(1, available));
            int qty = active ? c.Quantity : _requestQuantity, price = active ? c.UnitPrice : _requestPrice;
            _modeLabel.text = BoardText(goodsOrder ? "mode_goods" : "mode_field");
            _modeButton.interactable = edit;
            _areaLabel.text = goodsOrder ? BoardText("market_source") : BoardText("area", area == null ? "—" : s.Get("outdoor.area." + area));
            _kindLabel.text = goodsOrder ? BoardText("goods", kind == null ? "—" : Item(kind)) : BoardText("kind", BoardText(kind));
            _areaButton.interactable = edit && !goodsOrder && outdoor.Areas.Count > 1;
            _kindButton.interactable = edit;
            _qtyLabel.text = BoardText("quantity", qty.ToString());
            _payLabel.text = BoardText("unit", price.ToString());
            _qtyDown.interactable = edit && qty > 1;
            _qtyUp.interactable = edit && qty < available;
            _payDown.interactable = edit && price > 1;
            _payUp.interactable = edit && price < balance;
            _terms.text = active ? s.Get("contract.held", price.ToString(), c.Escrow.ToString())
                                 : s.Get("contract.deposit", ((long)qty * price).ToString(), balance.ToString());
            string blocked = outdoor != null && (areas || goodsOrder) ? outdoor.CheckContract(world, area, qty, price, kind) : "err.outdoor_empty";
            string worker = active && c.Worker.HasValue ? world.Characters.Get(c.Worker.Value)?.Name : null;
            _requestSummary.text = active
                                       ? s.Get("contract.progress", worker ?? s.Get("contract.Waiting"), c.Delivered.ToString(), qty.ToString())
                                   : blocked != null ? s.Get(blocked)
                                   : c != null       ? s.Get("contract.last", s.Get("contract." + c.Status), c.Delivered.ToString())
                                                     : s.Get(goodsOrder ? "board.goods_terms" : "contract.on_arrival");
            string why = active ? outdoor.ContractWaitingReason(world) : null;
            if (why != null)
                _requestSummary.text += " · " + s.Get(why);
            _postLabel.text = s.Get(active ? "contract.cancel" : "contract.post");
            _post.interactable = _boardCommand == null && (active ? outdoor.CheckCancelContract(world) == null : edit && blocked == null);
        }
    }
}
