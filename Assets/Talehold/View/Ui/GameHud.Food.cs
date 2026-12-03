using System.Collections.Generic;
using Talehold.Data;
using Talehold.Sim.Core;
using Talehold.Sim.Economy;
using Talehold.Sim.Run;
using UnityEngine;
using UnityEngine.UI;

namespace Talehold.View.Ui
{
    /// <summary>
    /// 장원 HUD 식량 판(07 7.3 Main3D 식량 판, 3층): 상단 식량 칸을 누르면 열린다.
    /// 재고(시장·식당·창고) · 지금까지 끼니(방법별) · 배급 손잡이(SetPolicy ration, 13.9).
    /// </summary>
    public sealed partial class GameHud
    {
        RectTransform _foodPanel;
        Text _foodStock, _foodMeals;
        readonly List<(string option, Button button, Text label)> _rationButtons = new List<(string, Button, Text)>();
        bool _foodOpen;
        string _rationPending;
        long _rationPendingTick;

        void BuildFoodPanel(RectTransform root)
        {
            var s = _data.Strings;
            // 상단 식량 칸을 누를 수 있게
            var cell = _food != null ? _food.transform.parent as RectTransform : null;
            if (cell != null)
            {
                var hit = cell.GetComponent<Graphic>(); // 툴팁(HudTip)이 이미 받침 그림을 붙였을 수 있다
                if (hit == null) { var img = cell.gameObject.AddComponent<Image>(); img.color = new Color(0, 0, 0, 0); hit = img; }
                hit.raycastTarget = true;
                var b = cell.gameObject.GetComponent<Button>() ?? cell.gameObject.AddComponent<Button>();
                b.targetGraphic = hit;
                b.onClick.AddListener(() => { _foodOpen = !_foodOpen; Refresh(); });
            }

            const float W = 380f, H = 200f;
            _foodPanel = UiKit.Panel(root, "Food Panel").Place(new Vector2(0, 1), new Vector2(214, -TopBarHeight - 6), new Vector2(W, H));
            var inner = UiKit.Inner(_foodPanel);
            var title = UiKit.Text(inner, "Title", 20, UiTheme.Ink, TextAnchor.MiddleLeft, FontStyle.Bold);
            title.rectTransform.Place(new Vector2(0, 1), new Vector2(16, -12), new Vector2(200, 28));
            title.font = UiTheme.TitleFont;
            title.text = s.Get("hud.food.title");
            UiKit.Button(inner, "Close", () => { _foodOpen = false; Refresh(); }, out var x, 16)
                .GetComponent<RectTransform>().Place(new Vector2(1, 1), new Vector2(-12, -12), new Vector2(28, 28));
            x.text = "✕";

            _foodStock = UiKit.Text(inner, "Stock", 15, UiTheme.Ink);
            _foodStock.rectTransform.Place(new Vector2(0, 1), new Vector2(16, -46), new Vector2(W - 32, 22));
            _foodMeals = UiKit.Text(inner, "Meals", 13, UiTheme.InkMuted);
            _foodMeals.rectTransform.Place(new Vector2(0, 1), new Vector2(16, -70), new Vector2(W - 32, 20));

            var label = UiKit.Text(inner, "Ration", 15, UiTheme.Ink, TextAnchor.MiddleLeft, FontStyle.Bold);
            label.rectTransform.Place(new Vector2(0, 1), new Vector2(16, -102), new Vector2(W - 32, 22));
            label.text = s.Get("hud.food.ration");
            HudTip.On(label, () => s.Get("policy.ration.tip"));

            PolicyDef ration = null;
            foreach (var d in _data.Policies) if (d.Id == PolicyIds.Ration) { ration = d; break; }
            var options = ration?.Options ?? new List<string>();
            float bw = (W - 32 - 8 * (options.Count - 1)) / Mathf.Max(1, options.Count);
            for (int i = 0; i < options.Count; i++)
            {
                string option = options[i];
                var btn = UiKit.Button(inner, "Ration " + option, () => SetRation(option), out var t, 15);
                btn.GetComponent<RectTransform>().Place(new Vector2(0, 1), new Vector2(16 + i * (bw + 8), -132), new Vector2(bw, 40));
                t.text = s.Get("policy.ration." + option);
                HudTip.On(btn.GetComponent<Image>(), () => _runner.World.Run.Phase == RunPhase.Life ? s.Get("policy.ration.tip") : s.Get("hud.food.not_life"));
                _rationButtons.Add((option, btn, t));
            }
            _foodPanel.gameObject.SetActive(false);
        }

        /// <summary>식량 판 열기·닫기(확인 캡처용, 평소에는 식량 칸 클릭).</summary>
        public void ShowFoodPanel(bool open) { _foodOpen = open; Refresh(); }

        void SetRation(string option)
        {
            var w = _runner.World;
            if (w.Run.Phase != RunPhase.Life || w.Policies.Get(PolicyIds.Ration) == option || _rationPending != null) return;
            w.Enqueue(new SetPolicyCommand(PolicyIds.Ration, option));
            _rationPending = option;
            _rationPendingTick = w.Clock.Tick;
            Refresh();
        }

        void RefreshFoodPanel(World world)
        {
            if (_foodPanel == null) return;
            _foodPanel.gameObject.SetActive(_foodOpen);
            if (!_foodOpen) return;
            var s = _data.Strings;
            var eco = world.Economy;
            if (eco != null)
            {
                _foodStock.text = s.Get("hud.food.stock", eco.Market.Stock(ItemIds.Food).ToString(), eco.Canteen.Stock(ItemIds.Meal).ToString(), eco.Stockpile.Food.ToString());
                int M(string method) => eco.MealsByMethod.TryGetValue(method, out var n) ? n : 0;
                _foodMeals.text = s.Get("hud.food.meals", M(MealMethods.Canteen).ToString(), M(MealMethods.Ration).ToString(), M(MealMethods.Raw).ToString(), M(MealMethods.Starve).ToString(), M(MealMethods.Own).ToString());
            }
            string current = world.Policies.Get(PolicyIds.Ration, RationOptions.None);
            if (_rationPending != null && (current == _rationPending || world.Clock.Tick > _rationPendingTick + 1)) _rationPending = null; // 처리됐거나 거절됐다
            bool life = world.Run.Phase == RunPhase.Life;
            foreach (var (option, button, label) in _rationButtons)
            {
                bool on = option == current;
                button.interactable = life && _rationPending == null; // 지금 선택지는 눌러도 아무 일 없다(SetRation이 거른다)
                button.image.color = on ? UiTheme.Navy : (button.interactable ? UiTheme.ParchmentDark : UiTheme.Parchment);
                label.color = on ? UiTheme.BarInk : (button.interactable ? UiTheme.Ink : UiTheme.InkMuted);
            }
        }
    }
}
