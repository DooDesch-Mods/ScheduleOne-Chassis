using System.Collections.Generic;
using DooDesch;
#if IL2CPP
using Il2CppScheduleOne.UI;
#else
using ScheduleOne.UI;
#endif

namespace Chassis.Net
{
    /// <summary>
    /// Whether everyone in a co-op session runs the same Chassis. A client asks the host for the current state with its own
    /// version until the host answers with <c>hello</c>; a side that hears nothing, or another version, is told on screen.
    /// Without this a missing or older Chassis only shows as cars that behave differently for each player.
    /// </summary>
    internal static class Peers
    {
        private const float AskEvery = 5f;
        private const int Asks = 3;
        /// <summary>A joining player may still be loading; the host waits this long before it says that nothing came.</summary>
        private const float SilentSeconds = 60f;

        private static int _asked;
        private static float _next;
        private static bool _answered, _told;
        /// <summary>Host: players by net id, with the time they were first seen; those that need no more waiting are in <see cref="_known"/>.</summary>
        private static readonly Dictionary<int, float> _since = new Dictionary<int, float>();
        private static readonly HashSet<int> _known = new HashSet<int>(), _here = new HashSet<int>();

        internal static void Tick()
        {
            float now = Time.unscaledTime;
            if (now < _next || Player.Local == null || GameQuestManager.Instance == null) return;
            if (ChassisNet.IsHost) { _next = now + 1f; Silent(now); return; }
            if (_told || (_answered && _asked == 0)) return;
            _next = now + AskEvery;
            if (_asked < Asks && !_answered)
            {
                _asked++;
                ChassisNet.ToHost("req.sync", Vehicles.Fleet.MyCode(), ModVersion.Current, Ids.Of(Player.Local).ToString(System.Globalization.CultureInfo.InvariantCulture));
                return;
            }
            // Its state came, or nothing at all, but no hello.
            Older(L10n.T("The host"));
        }

        /// <summary>Client: the host sent its owner records, which every version answers a request with.</summary>
        internal static void HostAnswered() => _answered = true;

        /// <summary>Client: the host's version, sent ahead of the state.</summary>
        internal static void OnHello(string version)
        {
            if (ChassisNet.IsHost) return;
            _answered = true;
            _asked = 0;
            if (!_told && version != ModVersion.Current) Differs(L10n.T("The host"), version);
        }

        /// <summary>Host: a client asked for the state. Versions before this one send neither theirs nor their player.</summary>
        internal static void HostHello(string code, string version, string player)
        {
            ChassisNet.ToAll("hello", ModVersion.Current);
            Player p = int.TryParse(player, out int id) ? Ids.PlayerById(id) : ByCode(code);
            if (p != null && !_known.Add(Ids.Of(p))) return;
            string name = p != null ? p.PlayerName : code;
            if (version.Length == 0) Older(name);
            else if (version != ModVersion.Current) Differs(name, version);
        }

        private static Player ByCode(string code)
        {
            var list = Player.PlayerList;
            for (int i = 0; list != null && i < list.Count; i++)
                if (list[i] != null && !list[i].IsLocalPlayer && list[i].PlayerCode == code) return list[i];
            return null;
        }

        private static void Silent(float now)
        {
            var list = Player.PlayerList;
            _here.Clear();
            for (int i = 0; list != null && i < list.Count; i++)
            {
                var p = list[i];
                if (p == null || p.IsLocalPlayer) continue;
                int id = Ids.Of(p);
                _here.Add(id);
                if (id < 0 || _known.Contains(id)) continue;
                if (!_since.TryGetValue(id, out float since)) { _since[id] = now; continue; }
                if (now - since < SilentSeconds) continue;
                _known.Add(id);
                Older(p.PlayerName);
            }
            // The next player to join may get the id of one who left.
            _known.IntersectWith(_here);
            foreach (int id in new List<int>(_since.Keys)) if (!_here.Contains(id)) _since.Remove(id);
        }

        private static void Older(string who) => Tell(L10n.T("Co-op: {0} has no Chassis or an older version. Cars will not match between you.", who));

        private static void Differs(string who, string version) =>
            Tell(L10n.T("Co-op: {0} has Chassis {1}, you have {2}. Everyone needs the same version.", who, version, ModVersion.Current));

        private static void Tell(string text)
        {
            _told = true;
            Core.Log.Warning("[Net] " + text);
            var hints = Singleton<HintDisplay>.InstanceExists ? Singleton<HintDisplay>.Instance : null;
            if (hints != null) hints.ShowHint(text, 10f, null);
        }

        internal static void Reset()
        {
            _asked = 0;
            _next = 0f;
            _answered = _told = false;
            _since.Clear();
            _known.Clear();
        }
    }
}
