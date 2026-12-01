// Loads put on a partner's horse (bug #15: "pelts and NPCs put on a partner's horse aren't shown"). Their horse in
// our game is their stand-in's (Puppet.HorseHandle, ridden or waiting), so a carcass, a body or a big pelt we stow on
// it stayed in our game alone: they never saw it, and couldn't sell it. Now, once a second, whatever the game carries
// on a partner's stand-in horse that isn't our own copy of their load (Carrying.Copies) goes to them as a HorseLoad
// notice (its model) and is taken off here; their game puts the same thing on their real horse (the one they ride,
// or the one they last rode within 30 m), the game's own carry, so it's theirs: their state then sends it back to
// everyone as their horse's load (Carrying.cs), as any other. Small pelts stowed as items aren't things in the world,
// so they aren't caught here yet. A failure stops this feature only.
using System;
using System.Collections.Generic;
using System.Globalization;
using RDR2;
using RDR2.Native;
using RDR2Coop.Net;

namespace RDR2Coop.Mod
{
    sealed class HorseLoads
    {
        const int ScanMs = 1000, MaxPerMinute = 10;
        const float OwnHorseReach = 30f;
        long _scanMs;
        bool _broken;
        readonly Queue<long> _sentTimes = new Queue<long>();
        readonly Queue<(byte from, uint model)> _incoming = new Queue<(byte, uint)>();

        // Every tick. puppets: partners' stand-ins here.
        public void Tick(ServerLink link, IDictionary<byte, Puppet> puppets, long now)
        {
            if (_broken || !Visuals.Carrying) return;
            try
            {
                while (_incoming.Count > 0) { var (from, model) = _incoming.Dequeue(); PutOnOurHorse(from, model, link); }
                if (now - _scanMs < ScanMs) return;
                _scanMs = now;
                foreach (var kv in puppets) Scan(kv.Key, kv.Value, link, now);
            }
            catch (Exception e) { _broken = true; CoopScript.Log("horse loads: stopped after an error: " + e.Message); }
        }

        unsafe void Scan(byte owner, Puppet p, ServerLink link, long now)
        {
            int horse = p.HorseHandle;
            if (!Peds.Exists(horse) || !PED.IS_PED_CARRYING_SOMETHING(horse)) return;
            var found = new List<int>();
            int set = ITEMSET.CREATE_ITEMSET(true);
            try
            {
                PED.FIND_ALL_ATTACHED_CARRIABLE_ENTITIES(horse, set);
                int n = Math.Min(ITEMSET.GET_ITEMSET_SIZE(set), 8);
                for (int i = 0; i < n; i++)
                {
                    int e = MISC._GET_ENTITY_FROM_ITEM(ITEMSET.GET_INDEXED_ITEM_IN_ITEMSET(i, set));
                    if (e != 0 && ENTITY.DOES_ENTITY_EXIST(e) && !Carrying.Copies.Contains(e)) found.Add(e);   // our copy of their own load stays
                }
            }
            finally { if (ITEMSET.IS_ITEMSET_VALID(set)) ITEMSET.DESTROY_ITEMSET(set); }
            foreach (int e in found)
            {
                while (_sentTimes.Count > 0 && now - _sentTimes.Peek() > 60000) _sentTimes.Dequeue();
                if (_sentTimes.Count >= MaxPerMinute) return;
                _sentTimes.Enqueue(now);
                uint model = ENTITY.GET_ENTITY_MODEL(e);
                link.SendNotice(owner, NoticeKind.HorseLoad, model.ToString(CultureInfo.InvariantCulture));
                int h = e;
                ENTITY._DELETE_CARRIABLE(&h);   // theirs now: it comes back as their horse's load
                if (ENTITY.DOES_ENTITY_EXIST(e)) Entity.FromHandle(e)?.Delete();
                CoopScript.Log($"horse loads: {model:X8} put on {link.NameOf(owner)}'s horse here: sent to their game (#15)");
            }
        }

        // From the network (inside ServerLink.Poll): made on the tick.
        public void OnNotice(byte from, string text)
        {
            if (!Visuals.Carrying || _incoming.Count >= 8) return;
            if (uint.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out uint model) && model != 0) _incoming.Enqueue((from, model));
        }

        unsafe void PutOnOurHorse(byte from, uint model, ServerLink link)
        {
            var me = Game.Player.Character;
            int horse = me.IsOnMount && me.CurrentMount != null ? me.CurrentMount.Handle : PED._GET_LAST_MOUNT(me.Handle);
            if (!Peds.Exists(horse) || ENTITY.IS_ENTITY_DEAD(horse) || Peds.Position(horse).DistanceTo(me.Position) > OwnHorseReach)
            {
                CoopScript.Log($"horse loads: {link.NameOf(from)} put {model:X8} on our horse, but it isn't near us: dropped");
                return;
            }
            // Only what the game itself carries: a person or an animal, or a carriable object no bigger than a bison's pelt.
            bool ped = STREAMING.IS_MODEL_A_PED(model);
            if (!new Model(model).IsInCdImage || STREAMING.IS_MODEL_A_VEHICLE(model) || (!ped && !ENTITY._IS_CARRIABLE_MODEL(model)))
            {
                CoopScript.Log($"horse loads: {model:X8} from {link.NameOf(from)} isn't something a horse carries: dropped");
                return;
            }
            if (!Peds.Load(model)) { CoopScript.Log($"horse loads: model {model:X8} didn't load: dropped"); return; }
            var at = Peds.Position(horse);
            int e;
            if (ped)
            {
                e = PED.CREATE_PED(model, at, 0f, false, false, false, false);
                if (e != 0)
                {
                    PED._SET_RANDOM_OUTFIT_VARIATION(e, true);
                    ENTITY.SET_ENTITY_HEALTH(e, 0, 0);   // a carcass or a body
                }
            }
            else
            {
                e = OBJECT.CREATE_OBJECT(model, at, false, false, true, false, true);
                if (e != 0) TASK._MAKE_OBJECT_CARRIABLE(e);
            }
            STREAMING.SET_MODEL_AS_NO_LONGER_NEEDED(model);
            if (e == 0) { CoopScript.Log($"horse loads: couldn't make {model:X8}"); return; }
            uint config = ENTITY._GET_OPTIMAL_CARRY_CONFIG(e, 0);
            if (config != 0) TASK.TASK_CARRIABLE(e, config, horse, 0, 0);
            CoopScript.Log($"horse loads: {link.NameOf(from)} put {model:X8} on our horse{(config == 0 ? " (the game has no carry config for it: left beside the horse)" : "")} (#15)");
            CoopScript.Say($"Co-op: {link.NameOf(from)} put something on your horse");
        }
    }
}
