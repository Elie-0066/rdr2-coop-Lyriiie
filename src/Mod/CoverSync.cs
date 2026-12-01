// Cover (bug #44: "cover animations are not sync'd"): a partner behind cover showed standing in the open on our
// screen. Their game sends PoseFlags.InCover (and CoverLeft); their stand-in is put into cover where they are, the
// game's way (TASK_PUT_PED_DIRECTLY_INTO_COVER: it finds the cover at that spot and plays its own crouch or lean),
// and stays there, unsteered, until they leave it. Their shots from cover still show (Gunfire.cs fires from the
// stand-in), but no aim order is given meanwhile: that would pull it out.
using RDR2.Native;
using RDR2Coop.Net;

namespace RDR2Coop.Mod
{
    sealed class CoverSync
    {
        const float Reach = 2.5f;   // further from them than this: put there first
        const int RetryMs = 1500;    // the game didn't take it into cover: ask again, not every frame

        bool _in;
        long _askedMs = -RetryMs;
        static bool _logged;

        // On foot, every tick. True while it's (to be) in cover: no steering, no aim, no emote.
        public bool Show(int ped, PlayerState s, long now)
        {
            bool want = Visuals.Stance && (s.Pose & PoseFlags.InCover) != 0;
            if (!want)
            {
                if (_in) { _in = false; AICOVERPOINT.TASK_EXIT_COVER(ped); }
                return false;
            }
            if (PED.IS_PED_IN_COVER(ped, false, false) || PED.IS_PED_GOING_INTO_COVER(ped)) { _in = true; return true; }
            if (now - _askedMs < RetryMs) return true;
            _askedMs = now;
            var at = CoopScript.ToGame(s.Position);
            if (Peds.Position(ped).DistanceTo(at) > Reach) ENTITY._SET_ENTITY_COORDS_AND_HEADING(ped, at, s.Heading, false, false, false);
            bool left = (s.Pose & PoseFlags.CoverLeft) != 0;
            // (ped, where, no time limit, can peek and aim, blend in at once, no forced facing, face left, no cover point, no entry anim)
            TASK.TASK_PUT_PED_DIRECTLY_INTO_COVER(ped, at, -1, true, 0f, 0, left ? 1UL : 0UL, 0, false, false, 0);
            _in = true;
            if (!_logged) { _logged = true; CoopScript.Log($"a stand-in put into cover where its player is (facing {(left ? "left" : "right")}, #44)"); }
            return true;
        }
    }
}
