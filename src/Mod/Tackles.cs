// Tackles (bug #21: "tackling a partner or an NPC isn't synced"). Running into someone knocks them over in our own
// game only: a partner's stand-in or a copy of the owner's NPC went down here while the real one stood on in its own
// game. A knock-over we caused is recognised by its look: the stand-in or copy goes limp (this tick, not before)
// while its own game doesn't say so (a partner's pose isn't Ragdoll or Falling; a copy isn't one the mod ragdolled),
// and our player is right next to it, on foot, at a run a moment ago (the tackle itself stops us). Then a partner gets
// a Tackle notice and goes down in their game; a copy's owner gets a Tackle action and its real NPC goes down
// (OwnedWorld.ApplyTackle). Once per target every 3 s.
using System.Collections.Generic;
using RDR2;
using RDR2.Native;
using RDR2Coop.Net;

namespace RDR2Coop.Mod
{
    sealed class Tackles
    {
        const float Reach = 2.5f, RunSpeed = 3f;
        const int OnceEveryMs = 3000, LimpMs = 1500, RanWithinMs = 700;
        readonly Dictionary<int, long> _last = new Dictionary<int, long>();
        readonly HashSet<int> _limp = new HashSet<int>();   // limp last tick: only a new knock-over counts
        long _ranMs = -10000, _gotTackledMs = -10000;

        // Every tick, before the checks: when we last ran on foot.
        public void Track(Ped me, long now)
        {
            if (!me.IsOnMount && !PED.IS_PED_IN_ANY_VEHICLE(me.Handle, false) && ENTITY.GET_ENTITY_SPEED(me.Handle) > RunSpeed) _ranMs = now;
        }

        bool Ran(Ped me, long now) => now - _ranMs < RanWithinMs && !me.IsOnMount && !PED.IS_PED_IN_ANY_VEHICLE(me.Handle, false);

        // True only on the tick `ped` goes limp.
        bool WentLimp(int ped)
        {
            bool limp = PED.IS_PED_RAGDOLL(ped);
            bool was = _limp.Contains(ped);
            if (limp) _limp.Add(ped); else _limp.Remove(ped);
            if (_limp.Count > 256) _limp.RemoveWhere(h => !Peds.Exists(h));
            return limp && !was;
        }

        bool Fresh(int target, long now)
        {
            if (_last.TryGetValue(target, out long t) && now - t < OnceEveryMs) return false;
            if (_last.Count > 64) _last.Clear();
            _last[target] = now;
            return true;
        }

        // Partners' stand-ins, after they were placed this tick.
        public void Partners(ServerLink link, Ped me, IDictionary<byte, Puppet> puppets, System.Func<byte, PlayerState?> stateOf, long now)
        {
            Track(me, now);
            foreach (var kv in puppets)
            {
                var p = kv.Value;
                if (!p.Exists || !WentLimp(p.Handle) || !Visuals.Stance || !Ran(me, now) || p.Position.DistanceTo(me.Position) > Reach) continue;
                var st = stateOf(kv.Key);
                if (st == null || (st.Value.Pose & (PoseFlags.Ragdoll | PoseFlags.Falling)) != 0 || st.Value.Mounted) continue;   // down in their game already, or riding
                if (!Fresh(p.Handle, now)) continue;
                link.SendNotice(kv.Key, NoticeKind.Tackle, "1");
                CoopScript.Log($"tackle: we ran into {link.NameOf(kv.Key)}'s stand-in and knocked it over: told their game (#21)");
            }
        }

        // A partner says they knocked us over.
        public void OnNotice(byte from, ServerLink link, long now)
        {
            if (!Visuals.Stance) return;
            var me = Game.Player.Character;
            if (me == null || !me.Exists() || me.IsDead || me.IsOnMount || PED.IS_PED_IN_ANY_VEHICLE(me.Handle, false)) return;
            if (now - _gotTackledMs < OnceEveryMs || MissionProbe.InMissionScene || Activities.Busy || TableGames.Busy) return;
            _gotTackledMs = now;
            PED.SET_PED_TO_RAGDOLL(me.Handle, LimpMs, LimpMs * 2, 0, false, false, null);
            CoopScript.Log($"tackle: {link.NameOf(from)} knocked us over (#21)");
        }

        // A copy of the owner's NPC, every tick (MirrorWorld): true when we just knocked it over.
        public bool Copy(int copy, long now)
        {
            if (!WentLimp(copy)) return false;
            var me = Game.Player.Character;
            return me != null && Ran(me, now) && Peds.Position(copy).DistanceTo(me.Position) <= Reach && Fresh(copy, now);
        }
    }
}
