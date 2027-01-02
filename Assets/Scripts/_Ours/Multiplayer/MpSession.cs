#if !SWITCH
// Multiplayer: a session - hosting, joining, the host's approval of joiners (docs/MULTIPLAYER_SECURITY.md: rules 1-4,
// "Host approval", "Session design").
//
// Host: Netcode for GameObjects + Unity Transport over DTLS with a fresh certificate (MpSessionCert), the certificate service
// on port + 1 (MpCertService), optionally the LAN beacon. A joiner's request (MpProtocol.Join, inside DTLS) is checked in this
// order: exact format, protocol version, game content (MpContent), the session rules (MpRules: cheats / boosts allowed, the
// shared world's options), the nonce (issued to this address, single use), the signature (this
// player's key, over this session's certificate hash), the session password (HMAC over the nonce), already here, blocked,
// full - then a known player is admitted and anyone else waits for the host's answer (Prompt: Allow / Deny / Block; 60 s).
// Reasons sent back are a fixed set of words (Reasons) and a joiner shows only those.
// Joiner: fetches the certificate + nonce (port + 1), refuses a certificate that does not match the code / beacon - for a saved session
// (MpSavedSessions) one that the saved host does not sign as its own - signs, and
// connects with DTLS pinned to that certificate.
// Leave() shuts everything down; nothing listens outside a session (rule 1).
using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Threading.Tasks;
using Unity.Collections;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;

namespace Udpr.Multiplayer
{
    public sealed class MpSession : MonoBehaviour
    {
        public enum Phase { Hosting, Resolving, Fetching, Connecting, Joined, Ended }
        public enum Answer { Allow, Deny, Block, Timeout }

        public const ushort DefaultPort = 7777;
        public const float PromptSeconds = 60f;
        const float CheckSeconds = 10f, CooldownSeconds = 60f;
        const int BufferTimeout = 75;                    // NGO's approval wait, both sides: the prompt + margin
        const int MaxPrompts = 3;
        const string MembersMessage = "udpr.members";
        const string YouMessage = "udpr.you";            // (host -> one player, before each member list: the slot that player has in it)
        const string HostMessage = "udpr.host";          // (host -> a player it let in, once: MpProtocol.Welcome)
        const int MaxMembersBytes = 1024;

        /// <summary>The words a host may send as a refusal reason; a joiner shows nothing else.</summary>
        public static readonly string[] Reasons = { "refused", "version", "game", "rules", "password", "full", "busy", "denied", "timeout" };

        public static MpSession Current { get; private set; }

        /// <summary>The value index of a Match option the current session runs under: the host's when it started hosting, a
        /// joiner's when it asked to join (the host admits only equal values). False outside a session (and before a joiner has
        /// asked): the option itself applies. Battle-time code reads this, so an option changed during the session (its row is
        /// locked, PcExtrasOptions) cannot make the two sides of a link battle disagree.</summary>
        public static bool AgreedMatch(string key, out int index)
        {
            index = 0;
            var s = Current;
            if (s == null || s.agreedMatch == null || s.State == Phase.Ended) return false;
            foreach (var v in s.agreedMatch)
                if (v.Key == key) { index = v.Index; return true; }
            return false;
        }

        // the session's Match values began or ended: what reads them once (the visible wild Pokémon's settings) reads them again;
        // the rest reads them at each use (PcGameOptions.EffectiveIndex: Mega Evolution, No levels mode)
        static void MatchValuesChanged()
        {
            try { PcPlatform.PcRoaming.Reload(); }
            catch (Exception e) { Debug.Log("[MpSession] the visible wild Pokémon's settings: " + e.GetType().Name + " " + e.Message); }
        }

        /// <summary>Hosting, or joining / joined: Match options keep the session's values (their rows are locked).</summary>
        public static bool InSession => Current != null && Current.State != Phase.Ended;

        /// <summary>How the last session ended (Ended of the session gone), for the UI and tests.</summary>
        public static string LastEnded { get; private set; }

        /// <summary>With LastEnded "game" or "rules" found before connecting: what differs / what to change, in words.</summary>
        public static List<string> LastDetail { get; private set; } = new List<string>();

        /// <summary>The host's rules (host: this session's; joiner: the host's, from its info reply).</summary>
        public MpRules.Policy Policy { get; private set; }

        /// <summary>(tests: PcTest mpjoin ... tamper=kind) Make this joiner's request wrong on purpose - MpSelfTest.Tamper.</summary>
        public static string TestTamper;

        public Phase State { get; private set; }
        public bool IsHost { get; private set; }
        /// <summary>Why the session ended (one of Reasons, or "left", "host left", "away", "certificate", "unreachable", "port",
        /// "password needed", "address", "other host": not the saved session's), null while it runs.</summary>
        public string Ended { get; private set; }
        /// <summary>The host's join code (address = this machine's LAN address; a host behind a router gives out its public
        /// address with the same port and fingerprint).</summary>
        public string Code { get; private set; }
        public string SessionName { get; private set; }

        public sealed class Member
        {
            public ulong ClientId;
            public string Name;
            public byte[] Look;
            internal string Id;                           // (host only; never sent to other players)
            internal byte[] JoinNonce;                    // (host only: the one of its join request)
        }

        public sealed class Prompt
        {
            public string Id, Name, Address;
            public byte[] Look;
            public float Shown;
            internal ulong ClientId;
            internal byte[] JoinNonce;
            internal NetworkManager.ConnectionApprovalResponse Response;
            public string ShortId => MpIdentity.Short(Id);
        }

        /// <summary>A joiner is waiting for the host's answer (the UI shows it; Answer it).</summary>
        public static event Action<Prompt> PromptAdded;
        /// <summary>The session changed (members, state).</summary>
        public static event Action Changed;

        NetworkManager nm;
        UnityTransport utp;
        MpSessionCert cert;
        MpCertService certService;
        MpBeaconSender beacon;
        byte[] passwordKey;
        List<MpRules.Value> hostMatch;
        List<MpRules.Value> agreedMatch;     // the Match values this session runs under (AgreedMatch)
        int maxPlayers = MpProtocol.MaxPlayers;
        public int MaxPlayers => maxPlayers;
        ushort port;
        readonly Dictionary<ulong, Member> members = new Dictionary<ulong, Member>();
        readonly Dictionary<ulong, Member> admitted = new Dictionary<ulong, Member>();       // approved, not yet connected
        readonly List<Prompt> prompts = new List<Prompt>();
        readonly Dictionary<ulong, float> pendingSeen = new Dictionary<ulong, float>();
        readonly HashSet<ulong> checkedPending = new HashSet<ulong>();
        readonly HashSet<ulong> revoked = new HashSet<ulong>();
        readonly Dictionary<string, float> cooldown = new Dictionary<string, float>();       // address or id -> until
        bool leaving;

        public IReadOnlyCollection<Member> Members => members.Values;
        /// <summary>A member's slot (the byte other messages name players by). On the host a slot is given per member and stays
        /// distinct for the whole session, also once NGO's client ids pass 254 (a joiner's members are keyed by the slot already).</summary>
        public static byte SlotOf(Member m)
        {
            var s = Current;
            return s != null && s.IsHost ? s.SlotForClient(m.ClientId) : (byte)Math.Min(m.ClientId, 255);
        }

        /// <summary>The wire slot of a connected client (host side; MpWorld, MpChat, MpHeal stamp senders with it). A client the
        /// session does not know keeps the old rule (its id, at most 255) - 255 is never given to a member.</summary>
        public static byte SlotOfClient(ulong client)
        {
            var s = Current;
            return s != null && s.IsHost ? s.SlotForClient(client) : (byte)Math.Min(client, 255);
        }

        const byte NoSlot = 255;
        readonly Dictionary<ulong, byte> slots = new Dictionary<ulong, byte>();        // (host) client id -> wire slot

        byte SlotForClient(ulong client) => slots.TryGetValue(client, out var v) ? v : (byte)Math.Min(client, NoSlot);

        // (host) A client's own id while it is below 255 and free, else the lowest free slot: ids only count up, so an id below
        // 255 is never wanted by a later member, and a member whose id is 255 or more can no longer share a slot with another.
        void AssignSlot(ulong client)
        {
            if (slots.ContainsKey(client)) return;
            if (client < NoSlot && !SlotTaken((byte)client)) { slots[client] = (byte)client; return; }
            for (int i = 0; i < NoSlot; i++)
                if (!SlotTaken((byte)i)) { slots[client] = (byte)i; return; }
            slots[client] = NoSlot;                       // (cannot happen: a session holds at most MpProtocol.MaxPlayers members)
        }

        bool SlotTaken(byte slot)
        {
            foreach (var v in slots.Values) if (v == slot) return true;
            return false;
        }
        /// <summary>This player's own entry (the host's members are keyed by client id, a player's by slot).</summary>
        public bool IsMe(Member m) => nm != null && m.ClientId == (IsHost ? nm.LocalClientId : MySlot);

        // (a player) the slot the host gave this player: its client id up to 254, else what the host says (YouMessage). Until the
        // host has said, the client id (at most 255) is the best guess - the same as the slot while ids stay below 255.
        int mySlot = -1;
        byte MySlot => mySlot >= 0 ? (byte)mySlot : (byte)Math.Min(nm.LocalClientId, 255);

        /// <summary>This player's slot (255: no connection).</summary>
        internal byte OwnSlot => nm != null ? MySlot : (byte)255;

        /// <summary>(host) A member's name, or null (MpRooms: the stations of a room).</summary>
        public string MemberName(ulong client) => members.TryGetValue(client, out var m) ? m.Name : null;
        /// <summary>(host) A member's identity (MpDeal: who a committed deal was with); never sent to other players.</summary>
        internal string MemberIdentity(ulong client) => members.TryGetValue(client, out var m) ? m.Id : null;
        public IReadOnlyList<Prompt> Prompts => prompts;

        // ------------------------------------------------------------------ what both sides agree on

        /// <summary>The game content's id (MpContent): players need the same.</summary>
        public static string GameId => MpContent.GameId;

        static NetworkConfig Config(UnityTransport t) => new NetworkConfig
        {
            NetworkTransport = t,
            ConnectionApproval = true,
            EnableSceneManagement = false,              // (network data never picks a scene - rule 3)
            ClientConnectionBufferTimeout = BufferTimeout,
            PlayerPrefab = null,
        };

        static void Log(string s) => UnityEngine.Debug.Log("[MpSession] " + s);

        // ------------------------------------------------------------------ host

        /// <summary>Hosts a session (tests: the settings made here); null when it runs, else why not.</summary>
        public static string Host(ushort port, string password, string sessionName, bool lan, MpRules.Policy policy = null)
        {
            var hs = new MpHostSettings { Port = port, Name = sessionName ?? "", Lan = lan, Cheats = policy?.Cheats ?? false, Boosts = policy?.Boosts ?? true };
            hs.SetPassword(password);
            return Host(hs);
        }

        /// <summary>Hosts a session with these settings (the Multiplayer menu's); null when it runs, else why not.</summary>
        public static string Host(MpHostSettings settings)
        {
            if (Current != null) return "busy";
            LastDetail = new List<string>();
            ushort port = settings.Port;
            bool lan = settings.Lan;
            if (port < 1024 || port > 65533) return "port";
            if (!MpIdentity.EnsureSaved(out var idWhy)) { LastDetail = new List<string> { idWhy }; return "identity"; }     // (an identity that is not saved would be a new player at the next start)
            var s = Make();
            s.IsHost = true;
            s.port = port;
            s.Policy = settings.Policy;
            s.maxPlayers = Mathf.Clamp(settings.MaxPlayers, MpHostSettings.MinPlayers, MpProtocol.MaxPlayers);
            s.SessionName = MpText.Clean(settings.Name, MpHostSettings.MaxNameChars);
            if (s.SessionName.Length == 0) s.SessionName = MpText.Clean(PlayerName, MpText.MaxName);
            try
            {
                s.cert = MpSessionCert.Create();
                // (the password's salt and key from the settings - the password itself is never kept)
                var salt = settings.HasPassword ? (byte[])settings.PasswordSalt.Clone() : Random(MpProtocol.SaltSize);
                s.passwordKey = settings.HasPassword ? (byte[])settings.PasswordKey.Clone() : null;
                // (the rules are this session's from now on: options changed while hosting do not change them)
                s.hostMatch = MpRules.HostMatch();
                s.agreedMatch = s.hostMatch;
                MatchValuesChanged();
                var info = MpProtocol.Write(new MpProtocol.Info { GameId = GameId, Content = MpContent.Manifest(), Policy = s.Policy, Match = s.hostMatch });
                s.certService = new MpCertService((ushort)(port + 1), s.cert.Der, s.cert.Sha256, salt, s.passwordKey != null, info, MpIdentity.Mine);
                s.utp.UseEncryption = true;
                s.utp.SetServerSecrets(s.cert.CertificatePem, s.cert.PrivateKeyPem);
                s.utp.SetConnectionData(true, "0.0.0.0", port, "0.0.0.0");
                s.nm.ConnectionApprovalCallback = s.Approve;
                if (!s.nm.StartHost()) { s.Finish("port"); return "port"; }
                MpRooms.Attach(s.nm, true);
                MpWorld.Attach(s.nm, true);
                MpWorldAvatars.Install();
                MpChat.Attach(s.nm, true);
                MpDeal.Attach(s.nm, true);
                MpTeam.Attach(s.nm, true);
                MpHeal.Attach(s.nm, true);
                MpEmote.Attach(s.nm, true);
                MpWild.Attach(s.nm, true);
                MpRandomizer.Attach(s.nm, true);
                MpClock.Attach(s.nm, true);
                MpChatBox.Install();
                MpTalk.Install();
                MpJoinNotice.Install();
            }
            catch (SocketException e) { Log("host: " + e.Message); s.Finish("port"); return "port"; }
            s.State = Phase.Hosting;
            s.AssignSlot(s.nm.LocalClientId);
            s.members[s.nm.LocalClientId] = new Member { ClientId = s.nm.LocalClientId, Name = MpText.Clean(PlayerName, MpText.MaxName), Look = PlayerLook, Id = MpIdentity.Mine.Id };
            s.Code = MpJoinCode.Make(LanAddress() ?? "127.0.0.1", port, s.cert.Sha256);
            if (lan && PcPlatform.PcTarget.LanList)
                s.beacon = new MpBeaconSender(s.certService)
                {
                    What = () => new MpProtocol.Beacon
                    {
                        GameId = GameId, SessionName = s.SessionName, Players = (byte)s.members.Count, Max = (byte)s.maxPlayers,
                        Port = s.port, CertSha256 = s.cert.Sha256,
                    }
                };
            Log("hosting on port " + port + ", up to " + s.maxPlayers + " players" + (lan ? ", visible on the LAN" : "") + (s.passwordKey != null ? ", with a password" : "")
                + "; game " + GameId + ", cheats " + (s.Policy.Cheats ? "allowed" : "not allowed") + ", boosts " + (s.Policy.Boosts ? "allowed" : "not allowed")
                + "; certificate " + MpJoinCode.Short(s.cert.Sha256));       // (no addresses in logs - rule 7)
            Changed?.Invoke();
            return null;
        }

        void Approve(NetworkManager.ConnectionApprovalRequest request, NetworkManager.ConnectionApprovalResponse response)
        {
            ulong client = request.ClientNetworkId;
            response.CreatePlayerObject = false;
            response.Pending = false;
            if (client == NetworkManager.ServerClientId) { response.Approved = true; return; }        // (the host itself)
            checkedPending.Add(client);
            string addr = AddressOf(client);
            string why = Check(request.Payload, addr, out var join, out var id);
            if (why != null)
            {
                Log("refused a join: " + why);
                response.Approved = false; response.Reason = why;
                return;
            }
            var member = new Member { ClientId = client, Name = join.Name, Look = join.Look, Id = id, JoinNonce = join.Nonce };
            if (MpKnownPlayers.IsAllowed(id))
            {
                Log("admitted " + join.Name + " (" + MpIdentity.Short(id) + ", known)");
                admitted[client] = member;
                response.Approved = true;
                return;
            }
            float now = Time.realtimeSinceStartup;
            if (prompts.Count >= MaxPrompts || prompts.Exists(p => p.Address == addr) || Cooling(addr, now) || Cooling(id, now))
            {
                Log("refused a join: busy (asking already, or asked just now)");
                response.Approved = false; response.Reason = "busy";
                return;
            }
            var prompt = new Prompt { Id = id, Name = join.Name, Look = join.Look, Address = addr, Shown = now, ClientId = client, JoinNonce = join.Nonce, Response = response };
            prompts.Add(prompt);
            response.Pending = true;
            Log("asking: " + join.Name + " (" + prompt.ShortId + ") wants to join");
            PromptAdded?.Invoke(prompt);
            Changed?.Invoke();
        }

        /// <summary>Null when the request may go on, else the reason (Reasons).</summary>
        string Check(byte[] payload, string addr, out MpProtocol.Join j, out string id)
        {
            id = null;
            j = MpProtocol.ParseJoin(payload, out var version);
            if (j == null) return version != 0 && version != MpProtocol.Version ? "version" : "refused";
            if (j.GameId != GameId) return "game";
            var problems = MpRules.Problems(Policy, hostMatch, j.UsedCheats, j.Rules);
            if (problems.Count > 0) { Log("rules: " + string.Join(", ", problems)); return "rules"; }
            if (addr == null || !certService.Take(addr, j.Nonce)) return "refused";
            if (!MpIdentity.Verify(j.KeyType, j.PublicKey, MpProtocol.SignedPart(j, cert.Sha256), j.Signature)) return "refused";
            if (passwordKey != null)
            {
                byte[] want;
                using (var h = new HMACSHA256(passwordKey)) want = h.ComputeHash(j.Nonce);
                if (!MpProtocol.FixedTimeEquals(want, j.Mac)) return "password";
            }
            id = MpIdentity.IdOf(j.KeyType, j.PublicKey);
            string me = id;
            foreach (var m in members.Values) if (m.Id == me) return "refused";               // (already here)
            foreach (var m in admitted.Values) if (m.Id == me) return "refused";
            if (prompts.Exists(p => p.Id == me)) return "busy";
            if (MpKnownPlayers.IsBlocked(id)) return "denied";
            if (members.Count + admitted.Count + prompts.Count >= maxPlayers) return "full";
            return null;
        }

        /// <summary>The host's answer to a waiting joiner.</summary>
        public void AnswerPrompt(Prompt p, Answer a)
        {
            if (!prompts.Remove(p)) return;
            float now = Time.realtimeSinceStartup;
            switch (a)
            {
                case Answer.Allow:
                    MpKnownPlayers.Allow(p.Id, p.Name);
                    admitted[p.ClientId] = new Member { ClientId = p.ClientId, Name = p.Name, Look = p.Look, Id = p.Id, JoinNonce = p.JoinNonce };
                    p.Response.Approved = true;
                    break;
                case Answer.Block:
                    MpKnownPlayers.Block(p.Id, p.Name);
                    p.Response.Approved = false; p.Response.Reason = "denied";
                    break;
                default:
                    p.Response.Approved = false; p.Response.Reason = a == Answer.Timeout ? "timeout" : "denied";
                    cooldown[p.Address] = cooldown[p.Id] = now + CooldownSeconds;
                    break;
            }
            p.Response.Pending = false;
            Log("answer for " + p.Name + " (" + p.ShortId + "): " + a);
            Changed?.Invoke();
        }

        bool Cooling(string key, float now) => key != null && cooldown.TryGetValue(key, out var until) && until > now;

        string AddressOf(ulong client)
        {
            try
            {
                var ep = utp.GetEndpoint(client);
                if (!ep.IsValid) return null;
                string s = ep.Address;                       // "a.b.c.d:port"
                int colon = s.LastIndexOf(':');
                return colon > 0 ? s.Substring(0, colon) : s;
            }
            catch (Exception) { return null; }
        }

        void HostUpdate()
        {
            float now = Time.realtimeSinceStartup;
            certService?.Poll();
            beacon?.Poll();
            // a prompt nobody answered
            for (int i = prompts.Count - 1; i >= 0; i--)
                if (now - prompts[i].Shown > PromptSeconds) AnswerPrompt(prompts[i], Answer.Timeout);
            // connections waiting for approval: the long wait only for one that passed the checks and is being asked about
            var pending = new List<ulong>(nm.PendingClients.Keys);
            var seenAddr = new Dictionary<string, ulong>();
            foreach (var c in pending)
            {
                if (c == NetworkManager.ServerClientId) continue;
                if (!pendingSeen.ContainsKey(c)) pendingSeen[c] = now;
                bool asked = prompts.Exists(p => p.ClientId == c);
                string addr = asked ? null : AddressOf(c);
                if (!asked && !checkedPending.Contains(c) && now - pendingSeen[c] > CheckSeconds)
                {
                    Log("dropped a connection that sent no join request in " + CheckSeconds + " s");
                    Drop(c);
                    continue;
                }
                if (!asked && addr != null)
                {
                    if (seenAddr.ContainsKey(addr)) { Log("dropped a second waiting connection from one address"); Drop(c); continue; }
                    seenAddr[addr] = c;
                }
            }
            // forget what is gone
            var gone = new List<ulong>();
            foreach (var c in pendingSeen.Keys) if (!nm.PendingClients.ContainsKey(c)) gone.Add(c);
            foreach (var c in gone) { pendingSeen.Remove(c); if (!nm.ConnectedClients.ContainsKey(c)) checkedPending.Remove(c); }
            for (int i = prompts.Count - 1; i >= 0; i--)
                if (!nm.PendingClients.ContainsKey(prompts[i].ClientId))
                {
                    Log(prompts[i].Name + " stopped waiting");
                    prompts.RemoveAt(i);
                    Changed?.Invoke();
                }
            if (cooldown.Count > 256)
            {
                var old = new List<string>();
                foreach (var kv in cooldown) if (kv.Value <= now) old.Add(kv.Key);
                foreach (var k in old) cooldown.Remove(k);
            }
        }

        void Drop(ulong c)
        {
            try { nm.DisconnectClient(c, "refused"); } catch (Exception e) { Log("drop: " + e.Message); }
            pendingSeen.Remove(c); checkedPending.Remove(c);
        }

        void SendMembers()
        {
            if (!IsHost || nm == null || !nm.IsListening) return;
            var w = new MpWriter(MaxMembersBytes).U8(members.Count);
            foreach (var m in members.Values)
                w.U8(SlotForClient(m.ClientId)).Utf8(m.Name, MpProtocol.MaxNameBytes).Raw(m.Look);
            var bytes = w.ToArray();
            var targets = new List<ulong>();
            foreach (var c in nm.ConnectedClientsIds) if (c != NetworkManager.ServerClientId) targets.Add(c);
            if (targets.Count == 0) return;
            // (each player first hears its own slot - the list is the same for all - so it can tell which entry is itself)
            foreach (var c in targets)
                using (var yw = new FastBufferWriter(1, Allocator.Temp))
                {
                    yw.WriteByteSafe(SlotForClient(c));
                    nm.CustomMessagingManager.SendNamedMessage(YouMessage, c, yw, NetworkDelivery.ReliableSequenced);
                }
            using (var fw = new FastBufferWriter(bytes.Length, Allocator.Temp))
            {
                fw.WriteBytesSafe(bytes);
                nm.CustomMessagingManager.SendNamedMessage(MembersMessage, targets, fw, NetworkDelivery.ReliableSequenced);
            }
        }

        // (the player may come back to this host: MpSavedSessions)
        void SendWelcome(Member m)
        {
            var me = MpIdentity.Mine;
            var bytes = MpProtocol.Write(new MpProtocol.Welcome
            {
                KeyType = me.KeyType, PublicKey = me.PublicKey, SessionName = SessionName, Signature = me.Sign(MpProtocol.HostSignedPart(m.JoinNonce, cert.Sha256, null)),
            });
            using (var w = new FastBufferWriter(bytes.Length, Allocator.Temp))
            {
                w.WriteBytesSafe(bytes);
                nm.CustomMessagingManager.SendNamedMessage(HostMessage, m.ClientId, w, NetworkDelivery.ReliableSequenced);
            }
        }

        // ------------------------------------------------------------------ joiner

        MpSavedSessions.Entry expected;  // the saved session (null: joined by code or from the LAN list)
        byte[] askNonce;                 // what its host has to sign
        bool proved; int unproved;       // it did; or how often it was asked in vain since the last certificate reply
        byte[] joinNonce, joinSalt, joinKey;             // of the join request sent: the host's nonce and salt, and the password's key
        bool remember, rememberedKey;    // that key is to be kept; it is a kept one
        string joinHost;
        IPAddress joinIp;
        byte[] joinFingerprint;
        byte[] certHash;                 // (joiner: the host's certificate, checked)
        /// <summary>This session's certificate hash (fresh per hosted session): MpTrade's journal names the session it belongs to.</summary>
        internal byte[] SessionKey => IsHost ? cert?.Sha256 : certHash;          // 16 bytes (code) or 32 (beacon)
        string joinPassword;
        Task<IPAddress[]> resolving;
        Socket fetchSocket;
        float fetchNext; int fetchTries;
        MpProtocol.CertReply gotCert;
        MpProtocol.Info gotInfo;
        bool otherVersion;               // (joiner: the host's service answered with another version's number)
        readonly byte[] fetchBuf = new byte[2048];

        /// <summary>Joins by a host's code; null when it started, else why not.</summary>
        public static string JoinCode(string code, string password, bool remember = false)
        {
            if (!MpJoinCode.TryParse(code, out var addr, out var p, out var fp)) return "address";
            return Join(addr, p, fp, password, remember);
        }

        /// <summary>Joins a host heard on the LAN (the beacon's full certificate hash is pinned).</summary>
        public static string Join(MpBeaconBrowser.Host h, string password, bool remember = false) => Join(h.Address.ToString(), h.Beacon.Port, h.Beacon.CertSha256, password, remember);

        /// <summary>Joins the host of a saved session again. Without a password the remembered one is used.</summary>
        public static string Join(MpSavedSessions.Entry e, string password, bool remember = false) => Join(e.Address, e.Port, null, password, remember, e);

        /// <summary>fingerprint: the certificate's; null for a saved session. remember: the password is kept with the session once it has worked.</summary>
        public static string Join(string address, ushort port, byte[] fingerprint, string password, bool remember = false, MpSavedSessions.Entry expected = null)
        {
            if (Current != null) return "busy";
            LastDetail = new List<string>();
            if (expected == null && (fingerprint == null || (fingerprint.Length != MpJoinCode.FingerprintBytes && fingerprint.Length != MpProtocol.HashSize))) return "address";
            if (port < 1024 || port > 65533 || !MpJoinCode.IsAddress(address)) return "address";
            if (!MpIdentity.EnsureSaved(out var idWhy)) { LastDetail = new List<string> { idWhy }; return "identity"; }
            var s = Make();
            s.port = port;
            s.joinHost = address;
            s.joinFingerprint = (byte[])fingerprint?.Clone();
            s.expected = expected;
            s.askNonce = Random(MpProtocol.NonceSize);
            s.remember = remember;
            s.joinPassword = password;
            if (IPAddress.TryParse(address, out var ip) && ip.AddressFamily == AddressFamily.InterNetwork) s.StartFetch(ip);
            else
            {
                s.State = Phase.Resolving;
                s.resolving = Dns.GetHostAddressesAsync(address);
                s.fetchNext = Time.realtimeSinceStartup + 10f;          // (resolving's time limit)
            }
            Log("joining (port " + port + ")");
            Changed?.Invoke();
            return null;
        }

        void StartFetch(IPAddress ip)
        {
            joinIp = ip;
            State = Phase.Fetching;
            fetchSocket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp) { Blocking = false };
            fetchNext = 0f; fetchTries = 0;
        }

        void JoinUpdate()
        {
            float now = Time.realtimeSinceStartup;
            if (State == Phase.Resolving)
            {
                if (resolving.IsCompleted)
                {
                    IPAddress ip = null;
                    if (!resolving.IsFaulted && resolving.Result != null)
                        foreach (var a in resolving.Result) if (a.AddressFamily == AddressFamily.InterNetwork) { ip = a; break; }
                    resolving = null;
                    if (ip == null) { Unreachable(); return; }
                    StartFetch(ip);
                }
                else if (now > fetchNext) { Unreachable(); return; }
                return;
            }
            if (State != Phase.Fetching) return;
            var hostEp = new IPEndPoint(joinIp, port + 1);
            for (int i = 0; i < 8; i++)
            {
                EndPoint from = new IPEndPoint(IPAddress.Any, 0);
                int n;
                try
                {
                    if (fetchSocket.Available <= 0) break;
                    n = fetchSocket.ReceiveFrom(fetchBuf, ref from);
                }
                catch (SocketException) { break; }
                if (!from.Equals(hostEp)) continue;                     // (only the host's service answers)
                if (expected != null && gotCert != null && !proved && MpProtocol.ParseProofReply(fetchBuf, n, askNonce, out var type, out var signature))
                {
                    if (!(proved = type == expected.KeyType && MpIdentity.Verify(type, expected.PublicKey, MpProtocol.HostSignedPart(askNonce, HashOf(gotCert.Cert), gotCert), signature)))
                    {
                        Log("the host there is not the saved one: not connected");
                        LastDetail = new List<string> { PcPlatform.PcStartMenuWords.W("You were not connected. Ask your friend for a new join code.") };
                        Finish("other host");
                        return;
                    }
                }
                if (gotCert == null && (gotCert = MpProtocol.ParseCertReply(fetchBuf, n)) != null && expected != null) { fetchNext = 0f; unproved = 0; }
                otherVersion |= gotCert == null && MpProtocol.IsOtherCertReply(fetchBuf, n);
                gotInfo = gotInfo ?? MpProtocol.ParseInfo(fetchBuf, n);
                if (gotCert != null && gotInfo != null && (expected == null || proved))
                {
                    // (the UDP info is not authenticated - anyone who can see the request can answer for the host - so a mismatch
                    // in it only records what differs; the host's own check over the pinned DTLS connection is the answer)
                    Fits(gotInfo);
                    Connect(gotCert);
                    return;
                }
            }
            if (now >= fetchNext)
            {
                if (fetchTries >= (expected == null ? 5 : 8))
                {
                    if (expected != null && gotCert != null) Finish("busy");        // (somebody is there, and has no time to prove who)
                    else if (otherVersion && gotCert == null) Finish("version");
                    else Unreachable();
                    return;
                }
                if (expected != null && !proved && unproved >= 3) { gotCert = null; askNonce = Random(MpProtocol.NonceSize); unproved = 0; }       // (its nonce may be used up: a new one)
                fetchTries++;
                fetchNext = now + 1f;
                try
                {
                    if (gotCert == null) fetchSocket.SendTo(MpProtocol.CertRequest(), hostEp);
                    if (gotInfo == null) fetchSocket.SendTo(MpProtocol.InfoRequest(), hostEp);
                    if (gotCert != null && expected != null && !proved)
                    {
                        unproved++;
                        fetchSocket.SendTo(MpProtocol.ProofRequest(expected.KeyType, expected.PublicKey, askNonce, gotCert.Nonce), hostEp);
                    }
                }
                catch (SocketException) { }
            }
        }

        /// <summary>Whether this game fits the host's content and rules, by the host's UDP info (advisory: not authenticated). What
        /// differs goes to LastDetail; the session goes on to connect, where the host's own check decides ("game" / "rules").</summary>
        bool Fits(MpProtocol.Info info)
        {
            Policy = info.Policy;
            if (TestTamper == "noprecheck") return true;          // (tests: the host's own check)
            if (info.GameId != GameId)
            {
                LastDetail = MpContent.Differences(info.Content, MpContent.Manifest(), info.ContentCut);
                Log("the host's game content seems to differ (unauthenticated info): " + string.Join("; ", info.Content) + (info.ContentCut ? " ..." : "") + " | here: " + string.Join("; ", MpContent.Manifest()));
                return false;
            }
            var problems = MpRules.Problems(info.Policy, info.Match, PcPlatform.PcGameOptions.CheatsUsedThisRun, MpRules.Mine(out _));
            if (problems.Count > 0)
            {
                LastDetail = problems.ConvertAll(k => MpRules.Describe(k, info.Match));
                Log("outside the host's rules, by its unauthenticated info: " + string.Join("; ", problems));
                return false;
            }
            return true;
        }

        void Unreachable()
        {
            if (expected != null) LastDetail = new List<string> { PcPlatform.PcStartMenuWords.W("If the host has a new address, choose the session and then \"{0}\".", PcPlatform.PcStartMenuWords.W("Change address")) };
            Finish("unreachable");
        }

        static byte[] HashOf(byte[] cert) { using (var sha = SHA256.Create()) return sha.ComputeHash(cert); }

        void Connect(MpProtocol.CertReply reply)
        {
            byte[] hash = HashOf(reply.Cert);
            bool match = expected != null ? proved : joinFingerprint.Length == MpProtocol.HashSize ? MpProtocol.FixedTimeEquals(joinFingerprint, hash) : MpJoinCode.Matches(joinFingerprint, hash);
            if (!match) { Log("the host's certificate does not match the code"); Finish("certificate"); return; }
            certHash = hash;
            joinNonce = reply.Nonce; joinSalt = reply.Salt;
            byte[] mac = null;
            if (reply.Password)
            {
                if (!string.IsNullOrEmpty(joinPassword)) joinKey = MpHostSettings.KeyOf(joinPassword, reply.Salt);
                else if (expected != null && expected.PasswordKey != null && MpProtocol.FixedTimeEquals(expected.PasswordSalt, reply.Salt)) { joinKey = expected.PasswordKey; rememberedKey = true; }
                if (joinKey == null)
                {
                    if (expected != null) MpSavedSessions.AskPassword(expected.Id);         // (none kept, or the host has set a new one since)
                    Finish("password needed");
                    return;
                }
                using (var h = new HMACSHA256(joinKey)) mac = h.ComputeHash(reply.Nonce);
            }
            joinPassword = null;
            var me = MpIdentity.Mine;
            var j = new MpProtocol.Join
            {
                ProtocolVersion = MpProtocol.Version, GameId = GameId, Name = JoinName(), Look = PlayerLook,
                Rules = MpRules.Mine(out bool usedCheats), UsedCheats = usedCheats,
                KeyType = me.KeyType, PublicKey = me.PublicKey, Nonce = reply.Nonce, Mac = mac,
            };
            // (the Match values sent are the ones the host checks against its own: admitted, they are the session's)
            agreedMatch = j.Rules.FindAll(v => PcPlatform.PcGameOptions.Find(v.Key)?.Mp == PcPlatform.PcGameOptions.MpRule.Match);
            MatchValuesChanged();
            j.Signature = me.Sign(MpProtocol.SignedPart(j, hash));
            byte[] payload = MpProtocol.Write(j);
            if (!string.IsNullOrEmpty(TestTamper) && TestTamper != "noprecheck") payload = MpSelfTest.Tamper(TestTamper, j, hash, me);
            try { fetchSocket.Close(); } catch (Exception) { }
            fetchSocket = null;
            utp.UseEncryption = true;
            utp.SetClientSecrets(MpSessionCert.CommonName, MpSessionCert.CertificatePemOf(reply.Cert));
            utp.SetConnectionData(true, joinIp.ToString(), port);
            nm.NetworkConfig.ConnectionData = payload;
            if (!nm.StartClient()) { Finish("unreachable"); return; }
            nm.CustomMessagingManager.RegisterNamedMessageHandler(MembersMessage, OnMembers);
            nm.CustomMessagingManager.RegisterNamedMessageHandler(YouMessage, OnYou);
            nm.CustomMessagingManager.RegisterNamedMessageHandler(HostMessage, OnWelcome);
            MpRooms.Attach(nm, false);
            MpWorld.Attach(nm, false);
            MpWorldAvatars.Install();
            MpChat.Attach(nm, false);
            MpDeal.Attach(nm, false);
            MpTeam.Attach(nm, false);
            MpHeal.Attach(nm, false);
            MpEmote.Attach(nm, false);
            MpWild.Attach(nm, false);
            MpRandomizer.Attach(nm, false);
            MpClock.Attach(nm, false);
            MpChatBox.Install();
            MpTalk.Install();
            State = Phase.Connecting;
            Log("certificate matches; connecting (waits for the host's answer if this is the first time)");
            Changed?.Invoke();
        }

        void OnYou(ulong sender, FastBufferReader reader)
        {
            if (sender != NetworkManager.ServerClientId || reader.Length - reader.Position != 1) return;
            reader.ReadByteSafe(out byte slot);
            if (slot == NoSlot) return;                    // (255 is never given to a member)
            mySlot = slot;
        }

        // The host's identity, once: this session goes to the saved ones.
        void OnWelcome(ulong sender, FastBufferReader reader)
        {
            int len = reader.Length - reader.Position;
            if (sender != NetworkManager.ServerClientId || joinNonce == null || len <= 0 || len > MpProtocol.MaxWelcomeBytes) return;
            var data = new byte[len];
            reader.ReadBytesSafe(ref data, len);
            var m = MpProtocol.ParseWelcome(data, joinNonce, certHash);
            joinNonce = null;
            if (m == null || expected != null && MpIdentity.IdOf(m.KeyType, m.PublicKey) != expected.Id) { Log("the host's identity does not check out: the session is not saved"); return; }
            MpSavedSessions.Joined(m.KeyType, m.PublicKey, joinHost, port, m.SessionName, joinSalt, joinKey, remember);
            joinKey = null;
            Changed?.Invoke();
        }

        void OnMembers(ulong sender, FastBufferReader reader)
        {
            if (sender != NetworkManager.ServerClientId) return;
            int len = reader.Length - reader.Position;
            if (len <= 0 || len > MaxMembersBytes) { Log("members: bad size " + len); return; }
            var data = new byte[len];
            reader.ReadBytesSafe(ref data, len);
            var r = new MpReader(data);
            if (!r.U8(out var count) || count > MpProtocol.MaxPlayers) return;
            var list = new Dictionary<ulong, Member>();
            for (int i = 0; i < count; i++)
            {
                if (!r.U8(out var slot) || !r.Utf8(MpProtocol.MaxNameBytes, out var name) || !r.Bytes(4, 4, out var look)) return;
                list[slot] = new Member { ClientId = slot, Name = MpText.Clean(name, MpText.MaxName), Look = look };
            }
            if (!r.End()) return;
            // the feed: who came and went (not on the first list - this player just joined)
            if (members.Count > 0)
            {
                foreach (var kv in list) if (!members.ContainsKey(kv.Key) && kv.Key != MySlot) MpChat.Joined(kv.Value.Name);
                foreach (var kv in members) if (!list.ContainsKey(kv.Key)) { MpChat.Left(kv.Value.Name); MpChat.Forget((byte)kv.Key); }
            }
            members.Clear();
            foreach (var kv in list) members[kv.Key] = kv.Value;
            MpWorld.MembersChanged();
            Log("members: " + string.Join(", ", new List<Member>(members.Values).ConvertAll(m => m.Name)));
            Changed?.Invoke();
        }

        // ------------------------------------------------------------------ both

        // ------------------------------------------------------------------ this game stood still for a while
        // A phone's game in the background, a computer asleep, a long load. What the others sent meanwhile arrives in one go: the hosts' limits per
        // second then count for the time missed as well (Behind). After the transport's own timeout the others have long given this
        // game up, but its transport would wait that time once more, with nobody there: it ends here at once.

        static double lastFrame, paused;
        static DateTime pausedAt;
        static float behind, behindUntil;

        static double Clock => System.Diagnostics.Stopwatch.GetTimestamp() / (double)System.Diagnostics.Stopwatch.Frequency;

        /// <summary>The seconds this game stood still, while it catches up on them; else 0.</summary>
        internal static float Behind
        {
            get
            {
                double gap = Math.Max(Clock - lastFrame, paused);                   // (frames are handled before Update)
                if (gap > 1d) return (float)Math.Min(gap, 60d);
                return Time.realtimeSinceStartup < behindUntil ? behind : 0f;
            }
        }

        // (that clock can stand still with a sleeping phone: the time of day too, but only here, where no change of the clock looks like a pause)
        void OnApplicationPause(bool now)
        {
            if (now) pausedAt = DateTime.UtcNow;
            else if (pausedAt != default) { paused = Math.Max(0d, (DateTime.UtcNow - pausedAt).TotalSeconds); pausedAt = default; }
        }

        internal static void StartClock() { lastFrame = Clock; paused = 0d; pausedAt = default; behindUntil = 0f; }

        /// <summary>True: the session is over.</summary>
        bool CatchUp()
        {
            double gap = Math.Max(Clock - lastFrame, paused);
            lastFrame = Clock; paused = 0d;
            if (gap <= 1d) return false;
            behind = (float)Math.Min(gap, 60d);
            behindUntil = Time.realtimeSinceStartup + 2f;
            if (gap * 1000d < utp.DisconnectTimeoutMS) return false;
            Log("stood still for " + (int)gap + " s: the connections are gone");
            if (!IsHost) { Finish("away"); return true; }
            foreach (ulong c in new List<ulong>(nm.ConnectedClientsIds))
                if (c != NetworkManager.ServerClientId)
                    try { nm.DisconnectClient(c); } catch (Exception e) { Log("disconnect: " + e.GetType().Name); }
            return false;
        }

        static MpSession Make()
        {
            StartClock();
            var go = new GameObject("MpSession");
            DontDestroyOnLoad(go);
            var s = go.AddComponent<MpSession>();
            s.utp = go.AddComponent<UnityTransport>();
            s.nm = go.AddComponent<NetworkManager>();
            s.nm.MessageReceiveFilter = s.PermitMessage;
            s.nm.NetworkConfig = Config(s.utp);
            s.nm.OnClientConnectedCallback += s.OnConnected;
            s.nm.OnClientDisconnectCallback += s.OnDisconnected;
            Current = s;
            return s;
        }

        internal void RevokeBlockedMember(string identity)
        {
            if (!IsHost || nm == null || !nm.IsListening) return;
            ulong client = NetworkManager.ServerClientId;
            foreach (var member in members.Values)
            {
                if (member.ClientId == NetworkManager.ServerClientId || member.Id != identity) continue;
                client = member.ClientId;
                break;
            }
            if (client == NetworkManager.ServerClientId || !revoked.Add(client)) return;
            // Stop accepting traffic before starting the transport disconnect.
            try { nm.DisconnectClient(client, "denied"); }
            catch (Exception ex) { Log("blocked member disconnect: " + ex.Message); }
        }

        // Lustre replicates state with named messages and keeps NGO approval pending
        // until the host accepts the peer. Neither end uses NGO network objects or RPCs.
        bool PermitMessage(ulong sender, Type messageType, int length)
        {
            string name = messageType.FullName;
            if (nm.IsServer)
            {
                if (sender == NetworkManager.ServerClientId) return true;
                if (name == "Unity.Netcode.ConnectionRequestMessage")
                    return length <= 8192 && !nm.ConnectedClients.ContainsKey(sender);
                if (revoked.Contains(sender) || !nm.ConnectedClients.ContainsKey(sender)) return false;
                return name == "Unity.Netcode.NamedMessage" && length >= 8 && length <= 8192 ||
                       name == "Unity.Netcode.AnticipationCounterSyncPingMessage" && length <= 32;
            }

            if (sender != NetworkManager.ServerClientId) return false;
            switch (name)
            {
                case "Unity.Netcode.ConnectionApprovedMessage":
                    return !nm.IsConnectedClient && length <= 65536;
                case "Unity.Netcode.DisconnectReasonMessage":
                case "Unity.Netcode.ClientConnectedMessage":
                case "Unity.Netcode.ClientDisconnectedMessage":
                    return length <= 8192;
                case "Unity.Netcode.NamedMessage":
                    return nm.IsConnectedClient && length >= 8 && length <= 8192;
                case "Unity.Netcode.TimeSyncMessage":
                case "Unity.Netcode.AnticipationCounterSyncPongMessage":
                    return length <= 32;
                default:
                    return false;
            }
        }

        void OnConnected(ulong client)
        {
            if (IsHost)
            {
                if (admitted.TryGetValue(client, out var m)) { admitted.Remove(client); AssignSlot(client); members[client] = m; }
                checkedPending.Remove(client);
                if (m != null) Log(m.Name + " joined (" + members.Count + " here)");
                SendMembers();
                if (m != null) SendWelcome(m);
                if (m != null) { MpWorld.MemberIn(client); MpChat.Joined(m.Name); MpRandomizer.MemberIn(client); MpClock.MemberIn(client); }
            }
            else if (client == nm.LocalClientId)
            {
                State = Phase.Joined;
                LastDetail = new List<string>();           // (the host took us: what the unauthenticated info said does not count)
                Log("joined");
            }
            Changed?.Invoke();
        }

        void OnDisconnected(ulong client)
        {
            if (IsHost)
            {
                revoked.Remove(client);
                admitted.Remove(client);
                checkedPending.Remove(client);
                MpRooms.ClientGone(client);
                MpWorld.ClientGone(client);
                MpDeal.ClientGone(client);
                MpTeam.ClientGone(client);
                MpEmote.ClientGone(client);
                MpWild.ClientGone(client);
                if (members.TryGetValue(client, out var m))
                {
                    MpChat.Forget(SlotForClient(client));   // (a mute was of that player: the slot may go to the next member)
                    members.Remove(client); Log(m.Name + " left"); SendMembers(); MpChat.Left(m.Name);
                    MpWorld.MembersChanged();               // (its slot may go to the next member: nothing of it stays behind)
                }
                slots.Remove(client);
                Changed?.Invoke();
                return;
            }
            if (leaving) return;
            // (the host's reason, if it is one of ours - never its text as such)
            string reason = nm.DisconnectReason;
            // ("refused" once this player was in: the host dropped the connection for what came over it - MpWorld, MpRooms, MpChat, MpDeal, MpHeal)
            string why = State == Phase.Joined && reason == "refused" ? "dropped" : Array.IndexOf(Reasons, reason) >= 0 ? reason : State == Phase.Joined ? "host left" : "refused";
            Log("disconnected: " + why);
            if (why == "password" && rememberedKey) MpSavedSessions.AskPassword(expected.Id);
            Finish(why);
        }

        void Update()
        {
            if (State == Phase.Ended || CatchUp()) return;
            if (IsHost) HostUpdate(); else JoinUpdate();
            MpDeal.Tick();
            MpTeam.Tick();
            MpClock.Tick();
            MpWild.Tick();
        }

        /// <summary>Leaves (or stops hosting); every socket of the session is closed.</summary>
        public static void Leave()
        {
            if (Current != null) Current.Finish("left");
        }

        void Finish(string why)
        {
            if (State == Phase.Ended) return;
            leaving = true;
            bool told = State == Phase.Joined && why != "left";       // (over without this player's doing: said in the field too)
            Ended = why;
            LastEnded = why;
            State = Phase.Ended;
            Log("ended: " + why);
            slots.Clear();
            MpRooms.Reset();
            MpWorld.Reset();
            MpWorldAvatars.Uninstall();
            MpChat.Ended();
            MpDeal.Reset();
            MpTeam.Reset();
            MpHeal.Reset();
            MpEmote.Reset(); MpWild.Reset();
            MpRandomizer.Reset();
            MpClock.Reset();
            MpChatBox.Uninstall(told ? PcPlatform.PcMultiplayerScreen.Reason(why) : null);
            MpLooks.Reset();
            foreach (var p in prompts) { p.Response.Approved = false; p.Response.Pending = false; p.Response.Reason = "refused"; }
            prompts.Clear();
            try { if (nm != null && (nm.IsListening || nm.ShutdownInProgress)) nm.Shutdown(true); } catch (Exception e) { Log("shutdown: " + e.Message); }
            certService?.Dispose(); certService = null;
            beacon?.Dispose(); beacon = null;
            try { fetchSocket?.Close(); } catch (Exception) { }
            fetchSocket = null;
            passwordKey = null; joinPassword = null; joinKey = null;
            if (Current == this) Current = null;
            if (agreedMatch != null) { agreedMatch = null; MatchValuesChanged(); }
            Changed?.Invoke();
            Destroy(gameObject, 0.5f);           // (after NGO's shutdown has run)
        }

        void OnDestroy()
        {
            if (State != Phase.Ended) Finish("left");
        }

        void OnApplicationQuit() => Finish("left");

        // ------------------------------------------------------------------ this player

        static string PlayerName
        {
            get
            {
                try { return string.IsNullOrEmpty(PlayerWork.userName) ? "Player" : PlayerWork.userName; }
                catch (Exception) { return "Player"; }
            }
        }

        static string JoinName()
        {
            var n = MpText.Clean(PlayerName, MpText.MaxName);
            return n.Length > 0 ? n : "Player";
        }

        static byte[] PlayerLook
        {
            get
            {
                try { return new byte[] { (byte)(PlayerWork.playerSex ? 1 : 0), (byte)PlayerWork.playerFashion, 0, 0 }; }
                catch (Exception) { return new byte[4]; }
            }
        }

        static byte[] Random(int n)
        {
            var b = new byte[n];
            using (var r = RandomNumberGenerator.Create()) r.GetBytes(b);
            return b;
        }

        /// <summary>This machine's LAN address (the first up, non-loopback IPv4 interface), or null.</summary>
        static string LanAddress()
        {
            try
            {
                foreach (var ni in System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != System.Net.NetworkInformation.OperationalStatus.Up
                        || ni.NetworkInterfaceType == System.Net.NetworkInformation.NetworkInterfaceType.Loopback) continue;
                    foreach (var ua in ni.GetIPProperties().UnicastAddresses)
                        if (ua.Address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(ua.Address))
                            return ua.Address.ToString();
                }
            }
            catch (Exception) { }
            return null;
        }
    }
}
#endif
