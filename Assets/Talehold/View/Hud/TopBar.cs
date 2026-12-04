using System.Collections.Generic;
using Talehold.Data;
using Talehold.Sim.Core;

namespace Talehold.View.Hud
{
    /// <summary>상단 바 칸 하나: 보이는 글자와 툴팁.</summary>
    public readonly struct TopBarCell
    {
        public readonly string Text;
        public readonly string Tooltip;

        public TopBarCell(string text, string tooltip = null)
        {
            Text = text;
            Tooltip = tooltip;
        }
    }

    /// <summary>속도 버튼 하나. Index는 -1이면 일시정지, 그 밖은 balance.speedMultipliers 순번.</summary>
    public readonly struct SpeedButton
    {
        public readonly int Index;
        public readonly string Text;
        public readonly bool Current;

        public SpeedButton(int index, string text, bool current)
        {
            Index = index;
            Text = text;
            Current = current;
        }
    }

    /// <summary>
    /// 상단 바 (07 7.3 구현 규칙). 순수 C#. Sim 상태를 읽어 칸 글자를 만든다.
    /// </summary>
    public sealed class TopBar
    {
        public const int PauseIndex = -1;

        public TopBarCell Date { get; private set; }
        public TopBarCell Silver { get; private set; }
        public TopBarCell Food { get; private set; }
        public TopBarCell Material { get; private set; }
        /// <summary>다음 웨이브 D-n hh:mm, 툴팁은 정찰 보고 (07 7.3). 웨이브가 없으면 비어 있다.</summary>
        public TopBarCell Wave { get; private set; }
        public IReadOnlyList<SpeedButton> Speeds { get; private set; } = new SpeedButton[0];

        public static TopBar Build(World world, GameData data, bool paused, int speedIndex)
        {
            var s = data.Strings;
            var clock = world.Clock;
            var bar = new TopBar
            {
                Date = new TopBarCell(s.Get("hud.date", clock.Day.ToString(), $"{clock.Hour:00}:{clock.Minute:00}", s.Get(SeasonKey(data, clock.Day)))),
            };

            var eco = world.Economy;
            if (eco != null)
            {
                bar.Silver = new TopBarCell(s.Get("hud.silver", eco.Treasury.Balance.ToString()), s.Get("hud.silver.tooltip"));
                bar.Food = Stock(s, "hud.food", eco.Stockpile.Food, eco.Market.Stock(ItemIds.Food));
                var (warehouse, market) = Fortress.FacilityBoardModel.MaterialStock(world);
                bar.Material = new TopBarCell(s.Get("hud.material", warehouse.ToString()),
                    s.Get("hud.stock.tooltip", warehouse.ToString(), market.ToString()));
            }

            var next = world.Run.NextWaveTick;
            if (next.HasValue)
            {
                long day = next.Value / SimClock.MinutesPerDay + 1;
                long minute = next.Value % SimClock.MinutesPerDay;
                var plan = System.Linq.Enumerable.FirstOrDefault(world.Waves, w => !w.Fought && w.Tick == next.Value);
                bar.Wave = new TopBarCell(s.Get("hud.wave", (day - clock.Day).ToString(), $"{minute / 60:00}:{minute % 60:00}"),
                    plan == null ? null : Battle.PhasePanel.ReportText(world, data, plan));
            }
            else if (world.Waves.Count > 0) bar.Wave = new TopBarCell(s.Get("hud.wave.none"));

            var multipliers = data.Balance.SpeedMultipliers;
            var speeds = new List<SpeedButton> { new SpeedButton(PauseIndex, s.Get("hud.pause"), paused) };
            for (int i = 0; i < multipliers.Length; i++)
                speeds.Add(new SpeedButton(i, s.Get("hud.speed", multipliers[i].ToString()), !paused && i == speedIndex));
            bar.Speeds = speeds;
            return bar;
        }

        static TopBarCell Stock(Talehold.Data.Text.Strings s, string key, int stockpile, int market) =>
            new TopBarCell(s.Get(key, (stockpile + market).ToString()), s.Get("hud.stock.tooltip", stockpile.ToString(), market.ToString()));

        /// <summary>그날의 계절 이름 키(13.5 구간). 마지막 구간 뒤는 마지막 구간.</summary>
        public static string SeasonKey(GameData data, int day)
        {
            var seasons = data.Economy?.Production?.Seasons;
            if (seasons == null || seasons.Count == 0) return null;
            foreach (var x in seasons)
                if (day >= x.FromDay && day <= x.ToDay) return x.LabelKey;
            return seasons[seasons.Count - 1].LabelKey;
        }
    }
}
