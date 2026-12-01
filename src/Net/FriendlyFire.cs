// Friendly fire (fork, [Gameplay] FriendlyFire, co-op menu): players can hurt each other. The host decides for the
// whole session and says so in a notice every few seconds (everyone plays by the same rule, and a newcomer learns it
// within ResendMs); a guest's own setting only counts once they host. A shot (or punch, or fire) of ours that lands on
// a partner's stand-in is a hit for that partner's game, sent as a Hit with EntityId Target; their game applies it to
// their character (going down instead of dying, as with NPCs' hits). Older versions read Target as an NPC id they
// don't have, and drop it.
namespace RDR2Coop.Net
{
    public sealed class FriendlyFireRule
    {
        /// <summary>Hit.EntityId for a player's hit on our character (0 is an NPC's, any other id is one of our NPCs).</summary>
        public const ushort Target = ushort.MaxValue;
        public const int ResendMs = 5000;

        public static string Text(bool on) => on ? "on" : "off";
        public static bool? Parse(string text)
        {
            switch ((text ?? "").Trim())
            {
                case "on": return true;
                case "off": return false;
                default: return null;
            }
        }

        bool _mine;
        bool? _hostSays;
        byte _host;
        long _sentMs = long.MinValue;
        bool _sendNow;

        /// <summary>Our own setting: the rule while we host.</summary>
        public bool Mine => _mine;
        public void SetMine(bool on) { if (on != _mine) { _mine = on; _sendNow = true; } }

        /// <summary>The session's rule: ours when we host, else the host's last word (off until it comes).</summary>
        public bool On(bool iAmHost) => iAmHost ? _mine : _hostSays == true;

        /// <summary>A new host (or none): their word is unknown until their notice; when we host, ours goes out at once.</summary>
        public void HostIs(byte host)
        {
            if (host == _host) return;
            _host = host;
            _hostSays = null;
            _sendNow = true;
        }

        /// <summary>The host's notice. True when it changed the rule (say so on screen).</summary>
        public bool OnNotice(byte from, string text)
        {
            if (from != _host) return false;   // only the host's word counts
            var said = Parse(text);
            if (!said.HasValue) return false;
            bool was = _hostSays == true;
            bool known = _hostSays.HasValue;
            _hostSays = said;
            return said.Value != was && (known || said.Value);   // the first word only matters when it switches it on
        }

        /// <summary>Host only: whether the notice is due now (on a change, then every ResendMs).</summary>
        public bool Due(long now)
        {
            if (!_sendNow && now - _sentMs < ResendMs) return false;
            _sendNow = false;
            _sentMs = now;
            return true;
        }
    }
}
