using System.Linq;
using System.Collections.Generic;
using Talehold.Data;
using Talehold.Sim.AI;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Fortress;
using Talehold.Sim.Log;
using Talehold.Sim.Run;

namespace Talehold.Sim.Economy
{
    public sealed class OrderTimberSearchCommand : Command { }
    public sealed class OrderHerbSearchCommand : Command { }
    public sealed class ImproveHaulToolsCommand : Command { }

    /// <summary>채집터 탐색, 창고 입고, 운반 도구 개선 (13.5).</summary>
    public sealed class TimberSearch
    {
        readonly GameData _data;
        readonly TimberSearchDef _def;
        EntryId _cause;
        Tile? _destination;
        Tile? _herbSite;
        Tile? _herbPatch;
        EntryId _timberFact;
        readonly Queue<EntryId> _herbs = new Queue<EntryId>();

        public CharacterId? Worker { get; private set; }
        public int Progress { get; private set; }
        public int Required => SearchingHerbs ? _def.Herbs.Minutes : _def.Minutes;
        public bool SearchingHerbs => _herbSite.HasValue;
        public int HerbStock => _herbs.Count;
        internal IEnumerable<EntryId> HerbLots => _herbs;
        public HerbSearchDef HerbOption => _def.Herbs;
        public int TimberMinutes => _def.Minutes;
        public float TimberChance => _def.Chance;
        public int Stock { get; private set; }
        public bool Improved { get; private set; }
        public bool Returning => _destination.HasValue;
        internal EntryId Cause => _cause;
        internal Tile? Destination => _destination;
        internal Tile? HerbSite => _herbSite;
        internal Tile? HerbPatch => _herbPatch;
        internal EntryId StoredTimberFact => _timberFact;
        public int FoodBonus => Improved ? _def.FoodBonus : 0;
        public int MaterialBonus => Improved ? _def.MaterialBonus : 0;

        public TimberSearch(World world, GameData data)
        {
            _data = data;
            _def = data.Economy.TimberSearch;
            world.Commands.Register<OrderTimberSearchCommand>((w, cmd) =>
            {
                var worker = Candidate(w);
                string error = CheckSearch(w, worker);
                if (error != null) return CommandResult.Reject(error);
                if (w.Outdoor != null && !w.Outdoor.TimberStand(w, worker).HasValue) return CommandResult.Reject("err.outdoor_path");
                Worker = worker.Id;
                RestartWork(w, worker);
                Record(w, "TimberSearchOrdered", worker, w.CommandFact(cmd), CauseKind.Command);
                return CommandResult.Ok();
            });
            world.Commands.Register<ImproveHaulToolsCommand>((w, cmd) =>
            {
                string error = CheckUpgrade(w);
                if (error != null) return CommandResult.Reject(error);
                Stock--;
                Improved = true;
                var previous = _cause;
                Record(w, "HaulToolsImproved", null, w.CommandFact(cmd), CauseKind.Command, 3, _timberFact);
                _timberFact = default;
                if (Worker.HasValue) _cause = previous;
                return CommandResult.Ok();
            });
            world.Commands.Register<OrderHerbSearchCommand>((w, cmd) =>
            {
                var worker = Candidate(w);
                string error = CheckHerbs(w, worker, out var site, out var patch, verifyPath: true);
                if (error != null) return CommandResult.Reject(error);
                Worker = worker.Id;
                _herbSite = site;
                _herbPatch = patch;
                RestartWork(w, worker);
                Record(w, "HerbSearchOrdered", worker, w.CommandFact(cmd), CauseKind.Command);
                return CommandResult.Ok();
            });
        }

        public bool IsReturning(CharacterId id) => Worker == id && Returning;
        internal Tile? SearchStand(World w, Character c) => Worker == c.Id && !SearchingHerbs ? w.Outdoor?.TimberStand(w, c) : null;
        public Tile? WorkDestination(CharacterId id) => Worker == id ? _herbSite : null;
        public bool IsSearching(World world, Character c) =>
            Worker == c.Id && !Returning && world.Run.Phase == RunPhase.Life && Eligible(c) &&
            !c.Move.Moving && c.Carrying == null && c.BusyUntilTick <= world.Clock.Tick && c.Activity == Activity.Working &&
            (SearchingHerbs ? c.Position == _herbSite.Value : world.Outdoor == null ||
                (OutdoorGathering.IsExterior(world.Map, c.Position) && world.Map.Def.Trees.Any(p =>
                    OutdoorGathering.IsExterior(world.Map, p.Tile) && System.Math.Abs(p.Tile.X - c.Position.X) + System.Math.Abs(p.Tile.Y - c.Position.Y) == 1))) &&
            c.Action is { Performing: true, Completed: false } a && a.Def.Exec?.Place == ExecPlaces.Workplace &&
            a.Def.Exec.Activity == nameof(Activity.Working);

        public string CheckSearch(World w) => CheckSearch(w, Candidate(w));
        public string CheckHerbs(World w) => CheckHerbs(w, Candidate(w), out _, out _);

        public float HerbChance(World w)
        {
            if (_def.Herbs == null) return 0f;
            if (w.Map.Def.OldGrowth is not { } layout) return _def.Herbs.Chance;
            int available = layout.Herbs.Count(p => OutdoorGathering.HerbAvailable(w, Tile.From(p)));
            return layout.Herbs.Count == 0 ? 0f : _def.Herbs.Chance * available / layout.Herbs.Count;
        }

        internal bool TryChooseHerbs(World w, Character c)
        {
            if (Worker.HasValue || HerbStock > 0 || !w.Characters.Present().Any(patient => patient.Injury >= InjuryLevel.Severe))
                return false;
            if (CheckHerbs(w, c, out var site, out var patch, verifyPath: true, autonomous: true) != null) return false;
            Worker = c.Id;
            _herbSite = site;
            _herbPatch = patch;
            Record(w, "HerbSearchOrdered", c, c.JobChangeFact, CauseKind.Trigger);
            return true;
        }

        string CheckHerbs(World w, Character worker, out Tile? site, out Tile? patch, bool verifyPath = false, bool autonomous = false)
        {
            site = null;
            patch = null;
            if (w.Run.Phase != RunPhase.Life) return "err.wrong_phase";
            if (Worker.HasValue) return "err.timber_busy";
            if (!Store(w).HasValue) return "err.timber_store";
            if (worker == null) return "err.timber_worker";
            var map = w.Map;
            if (_def.Herbs == null) return "err.herb_path";
            if (HerbStock >= _def.Herbs.Capacity) return "err.herb_full";
            if (map.Def.OldGrowth is { } layout)
            {
                var start = worker.Move.NextTile ?? worker.Position;
                foreach (var herb in layout.Herbs.Select(Tile.From))
                {
                    if (w.Outdoor?.Reserved(herb) == true || !OutdoorGathering.HerbAvailable(w, herb)) continue;
                    var stands = map.Grid.IsWalkable(herb) ? new[] { herb } : OutdoorGathering.Stands(map, herb);
                    foreach (var stand in stands)
                    {
                        if (w.Outdoor?.Reserved(stand) == true || !Allowed(herb, stand) || map.Def.Buildings.Any(b => b.Contains(stand)) ||
                            (verifyPath && map.Pathfinder.FindPath(start, stand) == null)) continue;
                        site = stand;
                        patch = herb;
                        return null;
                    }
                }
                return "err.herb_path";
            }
            if (!_def.Herbs.Sites.TryGetValue(map.Def.Id, out var points)) return "err.herb_path";
            foreach (var p in points)
            {
                var t = Tile.From(p);
                if (w.Outdoor?.Reserved(t) == true || !Allowed(t, t) || !map.Grid.IsWalkable(t) || map.Def.Buildings.Any(b => b.Contains(t)) ||
                    (verifyPath && map.Pathfinder.FindPath(worker.Position, t) == null)) continue;
                site = t;
                return null;
            }
            return "err.herb_path";

            bool Allowed(Tile node, Tile stand)
            {
                if (!autonomous) return true;
                if (!OutdoorGathering.IsExterior(map, stand)) return false;
                string preferred = w.Outdoor.PreferredArea;
                return preferred == null || w.Outdoor.Areas.Any(area => area.Id == preferred &&
                    area.Trees.Any(point => Tile.From(point) == node));
            }
        }

        string CheckSearch(World w, Character worker)
        {
            if (w.Run.Phase != RunPhase.Life) return "err.wrong_phase";
            if (Improved || Stock > 0) return "err.timber_enough";
            if (Worker.HasValue) return "err.timber_busy";
            if (!Store(w).HasValue) return "err.timber_store";
            return worker == null ? "err.timber_worker" : null;
        }

        public string CheckUpgrade(World w)
        {
            if (w.Run.Phase != RunPhase.Life) return "err.wrong_phase";
            if (Improved) return "err.timber_enough";
            if (Stock <= 0) return "err.timber_missing";
            return !Store(w).HasValue ? "err.timber_store" : null;
        }

        static Tile? Store(World w)
        {
            var store = HaulSystem.StoreOf(w);
            return store.HasValue && w.Map.Facilities.IsOperating(store.Value.facility) &&
                !w.DamagedFacilities.Contains(store.Value.facility) ? store.Value.tile : (Tile?)null;
        }

        Character Candidate(World w) => w.Characters.Present().Where(c => Eligible(c) && w.Outdoor?.WorkOf(c.Id) == null && w.TerrainWork?.Worker != c.Id).OrderBy(c => c.Id.Value).FirstOrDefault();

        bool Eligible(Character c) => c != null && c.Status == CharacterStatus.Active && c.Injury != InjuryLevel.Dying &&
            _data.Job(c.JobId ?? JobKinds.None)?.SearchesTimber == true;

        /// <summary>탐색에 근무 한 분을 사용한 사람을 반환한다.</summary>
        internal CharacterId? Advance(World w)
        {
            if (!Worker.HasValue) return null;
            var c = w.Characters.Get(Worker.Value);
            var store = Store(w);
            if (!Eligible(c) || !store.HasValue ||
                (!Returning && _herbPatch is Tile patch && !OutdoorGathering.HerbAvailable(w, patch)) ||
                (!Returning && _herbSite is Tile work && (!w.Map.Grid.IsWalkable(work) || w.Map.Def.Buildings.Any(b => b.Contains(work)))))
            {
                Stop(w, c, SearchingHerbs ? "HerbSearchInterrupted" : "TimberSearchInterrupted");
                return null;
            }
            if (Returning)
            {
                if (_destination != store || (!c.Move.Moving && c.Position != _destination.Value))
                    Stop(w, c, SearchingHerbs ? "HerbSearchInterrupted" : "TimberSearchInterrupted");
                else if (!c.Move.Moving)
                {
                    bool herbs = SearchingHerbs;
                    var fact = Stop(w, c, herbs ? "HerbStocked" : "TimberStocked", 3);
                    if (herbs) _herbs.Enqueue(fact);
                    else { Stock++; _timberFact = _cause = fact; }
                }
                return null;
            }
            if (_herbSite is Tile target && c.Position != target && !c.Move.Moving &&
                c.Action is { Performing: true, Completed: false } current && current.Def.Exec?.Place == ExecPlaces.Workplace &&
                current.Def.Exec.Activity == nameof(Activity.Working))
            {
                if (w.Map.Pathfinder.FindPath(c.Position, target) == null) Stop(w, c, "HerbSearchInterrupted");
                else RestartWork(w, c);
                return null;
            }
            if (!IsSearching(w, c)) return null;
            if (++Progress < Required) return c.Id;
            if (!w.Rng[RngStream.Events].Chance(SearchingHerbs ? HerbChance(w) : _def.Chance))
            {
                Stop(w, c, SearchingHerbs ? "HerbSearchFailed" : "TimberSearchFailed");
                return c.Id;
            }

            Record(w, SearchingHerbs ? "HerbFound" : "TimberFound", c, _cause, CauseKind.Trigger, 2);
            if (!MovementSystem.StartMove(w, c, store.Value))
            {
                Stop(w, c, SearchingHerbs ? "HerbSearchInterrupted" : "TimberSearchInterrupted");
                return c.Id;
            }
            _destination = store;
            if (c.Action != null) c.Action.Completed = true;
            w.Map.Seats.Release(c.Id);
            c.Activity = Activity.Idle;
            return c.Id;
        }

        EntryId Stop(World w, Character c, string kind, int importance = 1)
        {
            if (Returning && c != null && c.Move.Destination == _destination) c.Move.Clear();
            if (SearchingHerbs && c != null) RestartWork(w, c);
            Record(w, kind, c, _cause, CauseKind.Trigger, importance);
            var fact = _cause;
            Worker = null;
            Progress = 0;
            _destination = null;
            _herbSite = null;
            _herbPatch = null;
            _cause = _timberFact;
            return fact;
        }

        static void RestartWork(World w, Character c)
        {
            if (c.Action is not { Completed: false } action || action.Def.Exec?.Place != ExecPlaces.Workplace ||
                action.Def.Exec.Activity != nameof(Activity.Working)) return;
            action.Completed = true;
            c.Move.Clear();
            w.Map.Seats.Release(c.Id);
            c.Activity = Activity.Idle;
        }

        internal void InspectGatheredLoad(World w, Character c, string kind, EntryId delivery)
        {
            var settings = _data.Economy.OutdoorGathering;
            bool timber = kind == MapScenery.TreeKind;
            if (timber ? Improved || Stock > 0 || Worker.HasValue : _def.Herbs == null || HerbStock >= _def.Herbs.Capacity ||
                (SearchingHerbs && HerbStock + 1 >= _def.Herbs.Capacity)) return;
            if (!w.Rng[RngStream.Events].Chance(timber ? settings.SoundTimberChance : settings.RockHerbChance)) return;
            var fact = w.Log.Record(w.Clock.Tick, LogType.Economy, timber ? "OutdoorSoundTimber" : "OutdoorRockHerb", 2,
                new[] { c.Id }, new[] { new CauseCandidate(delivery, CauseKind.Trigger, 1f) },
                textKey: timber ? "log.economy.OutdoorSoundTimber" : "log.economy.OutdoorRockHerb", textArgs: c.Name).Id;
            if (timber) { Stock++; _timberFact = _cause = fact; }
            else _herbs.Enqueue(fact);
        }

        internal bool UseHerb(World w, Character healer, Character patient)
        {
            if (_herbs.Count == 0) return false;
            var source = _herbs.Dequeue();
            w.Log.Record(w.Clock.Tick, LogType.Economy, "HerbUsed", 2, new[] { healer.Id, patient.Id },
                new[] { new CauseCandidate(source, CauseKind.Trigger, 1f), new CauseCandidate(patient.InjuryFact, CauseKind.Condition, 1f) },
                textKey: "log.economy.HerbUsed", textArgs: new[] { healer.Name, patient.Name });
            return true;
        }

        void Record(World w, string kind, Character c, EntryId cause, CauseKind causeKind, int importance = 1, EntryId material = default)
        {
            var causes = new System.Collections.Generic.List<CauseCandidate> { new CauseCandidate(cause, causeKind, 1f) };
            if (material.IsValid) causes.Add(new CauseCandidate(material, CauseKind.Condition, 1f));
            var entry = w.Log.Record(w.Clock.Tick, LogType.Economy, kind, importance,
                c == null ? null : new[] { c.Id }, causes,
                textKey: "log.economy." + kind, textArgs: c?.Name ?? "");
            _cause = entry.Id;
        }
    }
}
