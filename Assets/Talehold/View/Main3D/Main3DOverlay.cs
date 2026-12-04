using System.Collections.Generic;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Economy;
using Talehold.Sim.Run;
using Talehold.View.Bubbles;
using Talehold.View.Ui;
using UnityEngine;
using UnityEngine.UI;

namespace Talehold.View.Main3D
{
    /// <summary>
    /// 3D 위치 위의 말풍선과 선택 주민 이름표(05 5.9, 09 9.0.12 2단계의 첫 판).
    /// 말풍선 목록은 SpeechBubbles가 채우는 BubbleBoard를 그대로 읽는다(Sim 사건 → 말풍선 규칙은 바꾸지 않는다).
    /// </summary>
    public sealed class Main3DOverlay : MonoBehaviour
    {
        sealed class Slot
        {
            public RectTransform Root;
            public Text Title, Body;
        }

        sealed class WalletNotice
        {
            public CharacterId Id;
            public Account Wallet;
            public long Incoming, Outgoing;
            public float Until;
            public Text Label;
            public void OnChange(int delta)
            {
                if (delta > 0) Incoming += delta;
                else Outgoing -= (long)delta;
            }
        }

        readonly List<WalletNotice> _wallets = new List<WalletNotice>();
        const float CoinSeconds = 1.65f;
        Canvas _canvas;
        Main3DResidents _residents;
        BubbleBoard _board;
        World _world;
        readonly List<Slot> _slots = new List<Slot>();
        readonly List<RectTransform> _warns = new List<RectTransform>();
        readonly List<Slot> _injuries = new List<Slot>();
        Slot _name, _hoverName;
        Main3DConfig _config;

        /// <summary>마우스를 올린 주민(07 7.3 마우스 올림 강조): 이름표를 띄운다.</summary>
        public CharacterId? Hovered;

        /// <summary>가격판 글자판을 띄울 세계 위치 (13.6 장터 단계 16). 없으면 null.</summary>
        public System.Func<Vector3?> PriceBoardAt;
        Slot _price;

        /// <summary>머리 위 경고를 띄울 주민(07 7.3 Main3D 1층: 초상화 목록의 경고와 같은 규칙).</summary>
        public System.Func<IEnumerable<CharacterId>> Warned;

        public void Build(World world, Main3DResidents residents, BubbleBoard board, Main3DConfig config)
        {
            _world = world; _residents = residents; _board = board; _config = config;
            _canvas = gameObject.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = -10; // HUD(기본 0) 아래
            gameObject.AddComponent<CanvasScaler>().uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
            foreach (var resident in world.Characters.All)
            {
                var notice = new WalletNotice { Id = resident.Id, Wallet = resident.Wallet };
                notice.Wallet.BalanceChanged += notice.OnChange;
                _wallets.Add(notice);
            }
            _name = MakeSlot("Name", 15, 0);
            _hoverName = MakeSlot("HoverName", 14, 0);
            _price = MakeSlot("PriceBoard", 14, 13);
        }

        /// <summary>가격판 (13.6 장터 단계 16): 오늘 값·기본가 대비 배율, 마우스를 올리면 재고/목표. 카메라가 멀면 숨긴다.</summary>
        void RefreshPriceBoard(Main3DCamera cam, List<Rect> taken)
        {
            var look = _config?.priceBoard;
            var econ = _world.Economy;
            var at = PriceBoardAt?.Invoke();
            bool show = look != null && econ != null && at.HasValue && cam.Zoom01 <= look.showZoom && _world.Run.Phase == RunPhase.Life;
            Vector3 sp = show ? cam.ToScreen(at.Value) : Vector3.zero;
            if (!show || sp.z <= 0f) { _price.Root.gameObject.SetActive(false); return; }
            const float w = 150f, h = 50f, hh = 68f;
            var mouse = UnityEngine.InputSystem.Mouse.current;
            bool hover = mouse != null && new Rect(sp.x - w / 2, sp.y, w, hh).Contains(mouse.position.ReadValue());
            int price = econ.Price(_world, look.item);
            int basePrice = econ.Def.Prices.TryGetValue(look.item, out var bp) ? bp : price;
            string name = look.item == Talehold.Data.ItemIds.Food ? "식량" : look.item;
            var (title, body) = Main3DPlan.PriceBoardText(name, price, basePrice, econ.Market.Stock(look.item), econ.FoodTarget(_world), hover);
            float height = hover ? hh : h;
            _price.Root.sizeDelta = new Vector2(w, height);
            _price.Root.anchoredPosition = new Vector2(sp.x, sp.y);
            _price.Title.text = title;
            _price.Body.text = body;
            _price.Root.gameObject.SetActive(true);
            taken.Add(new Rect(sp.x - w / 2, sp.y, w, height));
        }

        void OnDestroy()
        {
            foreach (var notice in _wallets) notice.Wallet.BalanceChanged -= notice.OnChange;
        }

        void RefreshMoney(Main3DCamera cam, List<Rect> taken)
        {
            float now = Time.unscaledTime;
            foreach (var notice in _wallets)
            {
                if (notice.Incoming != 0 || notice.Outgoing != 0)
                {
                    if (notice.Label == null)
                    {
                        notice.Label = UiKit.Text(transform, "Wallet " + notice.Id.Value, 18, UiTheme.Hex("FFD468"), TextAnchor.MiddleCenter, FontStyle.Bold);
                        var shadow = notice.Label.gameObject.AddComponent<Outline>();
                        shadow.effectColor = UiTheme.Hex("4C311D");
                        shadow.effectDistance = new Vector2(1.5f, -1.5f);
                        var rect = notice.Label.rectTransform;
                        rect.anchorMin = rect.anchorMax = Vector2.zero;
                        rect.pivot = new Vector2(0.5f, 0f);
                    }
                    string income = notice.Incoming > 0 ? "+" + notice.Incoming : "";
                    string expense = notice.Outgoing > 0 ? "−" + notice.Outgoing : "";
                    notice.Label.text = income + (income.Length > 0 && expense.Length > 0 ? "   " : "") + expense + "닢";
                    notice.Incoming = notice.Outgoing = 0;
                    notice.Until = now + CoinSeconds;
                }
                if (notice.Label == null) continue;
                var at = _residents.HeadOf(notice.Id);
                var sp = at.HasValue ? cam.ToScreen(at.Value) : Vector3.back;
                float left = notice.Until - now;
                bool visible = left > 0 && sp.z > 0 && sp.x >= 0 && sp.x <= Screen.width && sp.y >= 0 && sp.y <= Screen.height;
                notice.Label.gameObject.SetActive(visible);
                if (!visible) continue;
                float width = Mathf.Max(55, notice.Label.preferredWidth + 8);
                var box = new Rect(sp.x - width / 2, sp.y + 10 + (CoinSeconds - left) * 14, width, 30);
                for (int i = 0; i < taken.Count; i++)
                    if (box.Overlaps(taken[i])) box.y = taken[i].yMax + 2;
                taken.Add(box);
                var rectTransform = notice.Label.rectTransform;
                rectTransform.sizeDelta = box.size;
                rectTransform.anchoredPosition = new Vector2(box.center.x, box.y);
                notice.Label.canvasRenderer.SetAlpha(Mathf.Clamp01(left / 0.45f));
            }
        }

        Slot MakeSlot(string name, int titleSize, int bodySize)
        {
            var root = UiKit.Rect(name, transform);
            root.anchorMin = root.anchorMax = Vector2.zero;
            root.pivot = new Vector2(0.5f, 0f);
            var bg = UiKit.Image(root, "Bg", UiTheme.Panel, Color.white);
            bg.rectTransform.Fill();
            var title = UiKit.Text(root, "Title", titleSize, UiTheme.Ink, TextAnchor.UpperCenter, FontStyle.Bold);
            title.rectTransform.Fill(8, 4, 8, 4);
            Text body = null;
            if (bodySize > 0)
            {
                body = UiKit.Text(root, "Body", bodySize, UiTheme.Ink, TextAnchor.LowerCenter);
                body.rectTransform.Fill(10, 6, 10, 22);
            }
            root.gameObject.SetActive(false);
            return new Slot { Root = root, Title = title, Body = body };
        }

        RectTransform MakeWarn()
        {
            var img = UiKit.Image(transform, "Warn", UiTheme.Circle, UiTheme.Alert, false);
            var r = img.rectTransform;
            r.anchorMin = r.anchorMax = Vector2.zero;
            r.pivot = new Vector2(0.5f, 0f);
            r.sizeDelta = new Vector2(24, 24);
            var outline = img.gameObject.AddComponent<Outline>();
            outline.effectColor = Color.white;
            outline.effectDistance = new Vector2(1.5f, -1.5f);
            var t = UiKit.Text(r, "!", 16, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);
            t.rectTransform.Fill();
            t.text = "!";
            return r;
        }

        bool HasBubble(CharacterId id)
        {
            foreach (var b in _board.Active) if (b.Speaker == id) return true;
            return false;
        }

        void RefreshInjuries(Main3DCamera cam, CharacterId? selected, List<Rect> taken, bool visible)
        {
            int used = 0;
            if (visible)
                foreach (var resident in _world.Characters.All)
                {
                    var label = Main3DPlan.InjuryBadgeLabel(resident.Injury, _config);
                    if (string.IsNullOrEmpty(label)) continue;
                    var at = resident.Injury == InjuryLevel.Dying
                        ? _residents.PositionOf(resident.Id) + Vector3.up * 0.35f
                        : _residents.HeadOf(resident.Id);
                    if (!at.HasValue) continue;
                    var screen = cam.ToScreen(at.Value);
                    if (screen.z <= 0f) continue;

                    float w = label.Length * 14f + 16f;
                    const float height = 24f;
                    float y = screen.y + 4f;
                    if (resident.Injury != InjuryLevel.Dying &&
                        (resident.Id == selected || resident.Id == Hovered)) y += 28f;
                    var rect = new Rect(screen.x - w / 2, y, w, height);
                    // 말풍선과 같은 화면 공간을 써서 표식이 대사를 덮지 않게 한다.
                    for (int i = 0; i < taken.Count;)
                    {
                        if (!taken[i].Overlaps(rect)) { i++; continue; }
                        rect.y = taken[i].yMax + 3f;
                        i = 0;
                    }
                    taken.Add(rect);

                    if (used >= _injuries.Count)
                    {
                        var slot = MakeSlot("Injury" + used, 14, 0);
                        slot.Title.color = UiTheme.Alert;
                        _injuries.Add(slot);
                    }
                    var badge = _injuries[used++];
                    badge.Title.text = label;
                    badge.Root.sizeDelta = new Vector2(w, height);
                    badge.Root.anchoredPosition = new Vector2(rect.center.x, rect.y);
                    badge.Root.gameObject.SetActive(true);
                }
            for (int i = used; i < _injuries.Count; i++) _injuries[i].Root.gameObject.SetActive(false);
        }

        public void Refresh(Main3DCamera cam, CharacterId? selected)
        {
            int used = 0;
            var taken = new List<Rect>();
            // 만료·상한 정리(05 5.9): 카메라에 가까운 화자 먼저
            var active = _board.Update(Time.unscaledTime, id =>
            {
                var at = _residents.PositionOf(id);
                return at.HasValue ? (at.Value - cam.Target).sqrMagnitude : float.MaxValue;
            }, id => _residents.PositionOf(id).HasValue);
            foreach (var b in active)
            {
                var head = _residents.HeadOf(b.Speaker);
                if (!head.HasValue) continue;
                var sp = cam.ToScreen(head.Value);
                if (sp.z <= 0) continue;
                if (used >= _slots.Count) _slots.Add(MakeSlot("Bubble" + used, 13, 15));
                var s = _slots[used++];
                string title = b.Title ?? "";
                string text = b.Text ?? "";
                float w = Mathf.Clamp(Mathf.Max(title.Length * 13f, text.Length * 15f) + 28f, 90f, 320f);
                float h = string.IsNullOrEmpty(text) ? 30f : (text.Length * 15f > 292f ? 72f : 54f);
                var r = new Rect(sp.x - w / 2, sp.y, w, h);
                // 겹치면 위로 쌓는다
                for (int guard = 0; guard < 6 && taken.Exists(t => t.Overlaps(r)); guard++) r.y += h + 4f;
                taken.Add(r);
                s.Root.sizeDelta = new Vector2(w, h);
                s.Root.anchoredPosition = new Vector2(r.center.x, r.y);
                s.Title.text = title;
                s.Body.text = text;
                s.Root.gameObject.SetActive(true);
            }
            for (int i = used; i < _slots.Count; i++) _slots[i].Root.gameObject.SetActive(false);

            bool showInjuries = _world.Run.Phase == RunPhase.Life;
            RefreshPriceBoard(cam, taken);
            RefreshInjuries(cam, selected, taken, showInjuries);
            RefreshMoney(cam, taken);

            // 고른 주민과 말풍선이 있는 주민의 경고는 기존대로 감춘다.
            int warnUsed = 0;
            if (Warned != null)
                foreach (var id in Warned())
                {
                    if (id == selected || HasBubble(id)) continue;
                    var resident = _world.Characters.Get(id);
                    var injuryLabel = showInjuries && resident != null ? Main3DPlan.InjuryBadgeLabel(resident.Injury, _config) : null;
                    var head = _residents.HeadOf(id);
                    if (!head.HasValue) continue;
                    var sp = cam.ToScreen(head.Value);
                    if (sp.z <= 0) continue;
                    if (warnUsed >= _warns.Count) _warns.Add(MakeWarn());
                    var w = _warns[warnUsed++];
                    float offset = string.IsNullOrEmpty(injuryLabel) ? 0f : injuryLabel.Length * 7f + 23f;
                    w.anchoredPosition = new Vector2(sp.x + offset, sp.y + 6f);
                    w.gameObject.SetActive(true);
                }
            for (int i = warnUsed; i < _warns.Count; i++) _warns[i].gameObject.SetActive(false);

            _hoverName.Root.gameObject.SetActive(false);
            if (Hovered.HasValue && Hovered != selected && !HasBubble(Hovered.Value))
            {
                var head = _residents.HeadOf(Hovered.Value);
                var c = _world.Characters.Get(Hovered.Value);
                if (head.HasValue && c != null)
                {
                    var sp = cam.ToScreen(head.Value);
                    if (sp.z > 0)
                    {
                        _hoverName.Title.text = c.Name;
                        _hoverName.Root.sizeDelta = new Vector2(c.Name.Length * 14f + 24f, 26f);
                        _hoverName.Root.anchoredPosition = new Vector2(sp.x, sp.y);
                        _hoverName.Root.gameObject.SetActive(true);
                    }
                }
            }

            _name.Root.gameObject.SetActive(false);
            if (selected.HasValue && !HasBubble(selected.Value))
            {
                var head = _residents.HeadOf(selected.Value);
                var c = _world.Characters.Get(selected.Value);
                if (head.HasValue && c != null)
                {
                    var sp = cam.ToScreen(head.Value);
                    if (sp.z > 0)
                    {
                        _name.Title.text = c.Name;
                        _name.Root.sizeDelta = new Vector2(c.Name.Length * 15f + 26f, 28f);
                        _name.Root.anchoredPosition = new Vector2(sp.x, sp.y);
                        _name.Root.gameObject.SetActive(true);
                    }
                }
            }
        }
    }
}
