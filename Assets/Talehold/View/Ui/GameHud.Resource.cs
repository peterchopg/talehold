using Talehold.Data;
using Talehold.Sim.Core;
using Talehold.Sim.Economy;
using Talehold.Sim.Run;
using UnityEngine;
using UnityEngine.UI;

namespace Talehold.View.Ui
{
    /// <summary>
    /// 장원 HUD 2층 자원 카드(07 7.3 Main3D 2층 자원): 나무·바위를 누르면 주민·시설 카드와 같은 자리·같은 틀.
    /// 이름 · 치우면 얻는 자재 · 한 줄 설명 · [치우기]. W6의 아래 가운데 자원 판은 Main(도트)에서만 쓴다.
    /// </summary>
    public sealed partial class GameHud
    {
        const float ResourceCardH = 300f;

        RectTransform _rCard, _rWarn;
        Text _rGlyph, _rName, _rSub, _rDesc, _rWarnText, _rClearLabel;
        Button _rClear, _rContract;

        void BuildResourceCard(RectTransform root)
        {
            _rCard = UiKit.Panel(root, "Resource Card").Place(new Vector2(1, 0), new Vector2(-12, 12), new Vector2(CardW, ResourceCardH));
            var inner = UiKit.Inner(_rCard);

            var frame = UiKit.Image(inner, "Emblem", UiTheme.Circle, UiTheme.IconTint(UiTheme.IconMaterial), false).rectTransform;
            frame.anchorMin = frame.anchorMax = new Vector2(0.5f, 1);
            frame.pivot = new Vector2(0.5f, 0.5f);
            frame.anchoredPosition = new Vector2(0, 6);
            frame.sizeDelta = new Vector2(104, 104);
            _rGlyph = UiKit.Text(frame, "Glyph", 42, UiTheme.GoldLight, TextAnchor.MiddleCenter, FontStyle.Bold);
            _rGlyph.rectTransform.Fill();
            UiKit.Image(frame, "Ring", UiTheme.Ring, Color.white, false).rectTransform.Fill(-4, -4, -4, -4);

            UiKit.Button(inner, "Close", () => SelectScenery(null), out var x, 16)
                .GetComponent<RectTransform>().Place(new Vector2(1, 1), new Vector2(-12, -12), new Vector2(28, 28));
            x.text = "✕";

            _rName = UiKit.Text(inner, "Name", 26, UiTheme.Ink, TextAnchor.MiddleCenter, FontStyle.Bold);
            _rName.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0, -CardTop + 4), new Vector2(CardW - 40, 34));
            _rSub = UiKit.Text(inner, "Sub", 15, UiTheme.InkMuted, TextAnchor.MiddleCenter);
            _rSub.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0, -CardTop - 30), new Vector2(CardW - 40, 22));

            var desc = UiKit.Image(inner, "Desc", UiTheme.PanelPlain, UiTheme.ParchmentDark).rectTransform;
            desc.Place(new Vector2(0.5f, 1), new Vector2(0, -CardTop - 58), new Vector2(CardW - 36, 48));
            _rDesc = UiKit.Text(desc, "Text", 14, UiTheme.Ink);
            _rDesc.rectTransform.Fill(12, 2, 12, 2);

            _rWarn = UiKit.Image(inner, "Warn", UiTheme.PanelPlain, new Color(UiTheme.Bad.r, UiTheme.Bad.g, UiTheme.Bad.b, 0.12f)).rectTransform;
            _rWarn.Place(new Vector2(0.5f, 1), new Vector2(0, -CardTop - 114), new Vector2(CardW - 36, 36));
            UiKit.Image(_rWarn, "Stripe", UiTheme.Bar, UiTheme.Bad).rectTransform.Place(new Vector2(0, 0.5f), Vector2.zero, new Vector2(4, 36));
            _rWarnText = UiKit.Text(_rWarn, "Text", 14, UiTheme.Ink);
            _rWarnText.rectTransform.Fill(12, 2, 10, 2);

            _rClear = UiKit.Button(inner, "Clear", RemoveScenery, out _rClearLabel, 16);
            _rClear.GetComponent<RectTransform>().Place(new Vector2(0.5f, 0), new Vector2(0, 18), new Vector2(CardW - 36, 38));
            _rContract = UiKit.Button(inner, "Timber contract", OpenSceneryContract, out var contractLabel, 16);
            _rContract.GetComponent<RectTransform>().Place(new Vector2(0.5f, 0), new Vector2(0, 60), new Vector2(CardW - 36, 38));
            contractLabel.text = _data.Strings.Get("contract.title");
            _rClearLabel.font = UiTheme.TitleFont;
            _rCard.gameObject.SetActive(false);
        }

        void RefreshResourceCard(World world)
        {
            if (_sceneryPending is Tile pending && world.Map?.ResourceAt(pending) == null) _sceneryPending = null;
            string kind = _sceneryTile is Tile tile ? world.Map?.ResourceAt(tile) : null;
            if (kind == null || _markers.Selected.HasValue || _facility != null || _facilities?.IsOpen == true)
            {
                if (_sceneryTile.HasValue && (kind == null || _markers.Selected.HasValue)) { _sceneryTile = null; OnScenerySelection?.Invoke(null); } // 치워졌거나 주민을 고르면 풀린다
                _rCard.gameObject.SetActive(false);
                return;
            }
            var s = _data.Strings;
            string name = s.Get("scenery." + kind);
            int amount = _data.Economy.ClearingMaterial(kind);
            _rGlyph.text = name.Substring(0, 1);
            _rName.text = name;
            _rSub.text = s.Get("scenery.yield", amount.ToString());
            var resource = _sceneryTile.Value;
            string descKey = OutdoorGathering.HerbAvailable(world, resource) ? "scenery.outdoor_herb_risk" : "scenery.desc." + kind;
            _rDesc.text = s.Has(descKey) ? s.Get(descKey) : "";

            var outdoor = world.Outdoor;
            bool outside = outdoor != null && Talehold.Sim.Economy.OutdoorGathering.IsExterior(world.Map, resource);
            var work = outside ? outdoor.WorkAt(resource) : null;
            bool assigned = work != null;
            bool life = world.Run.Phase == RunPhase.Life;
            string warning = !life ? "scenery.not_life" : outside && !assigned ? outdoor.Check(world, resource) : null;
            bool offer = outside && life && _facilities != null && outdoor.ContractAreaFor(world, resource) != null;
            _rContract.gameObject.SetActive(offer);
            _rWarn.gameObject.SetActive(warning != null);
            if (warning != null) _rWarnText.text = s.Get(warning);
            bool waiting = _sceneryPending == _sceneryTile;
            _rClear.interactable = warning == null && !waiting && !assigned;
            if (assigned)
                _rClearLabel.text = work.Progress == 0 ? s.Get("hud.work.outdoor_travel")
                    : s.Get("scenery.outdoor_progress", work.Progress.ToString(), outdoor.RequiredFor(work).ToString());
            else
                _rClearLabel.text = waiting ? s.Get("scenery.queued") : outside ? s.Get("scenery.outdoor_" + kind)
                    : s.Get("scenery.clear", amount.ToString());
            _rClear.image.color = _rClear.interactable ? UiTheme.Navy : UiTheme.ParchmentDark;
            _rClearLabel.color = _rClear.interactable ? UiTheme.BarInk : UiTheme.InkMuted;
            _rCard.sizeDelta = new Vector2(CardW, ResourceCardH - (warning == null ? 44 : 0) + (offer ? 42 : 0));
            _rCard.gameObject.SetActive(true);
        }
    }
}
