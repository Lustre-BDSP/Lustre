// Saved multiplayer sessions without the game: the list's file, what a host signs, and its certificate service on 127.0.0.1.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using Udpr.Multiplayer;

namespace UnityEngine
{
    enum RuntimePlatform { LinuxPlayer, WindowsPlayer, WindowsEditor }
    static class Application { public static RuntimePlatform platform => RuntimePlatform.LinuxPlayer; }
    static class Debug { public static string Said = ""; public static void Log(object o) => Said += o + "\n"; public static void LogWarning(object o) => Said += o + "\n"; }
    static class Time { public static float realtimeSinceStartup = 100; }
    static class Mathf { public static float Min(float a, float b) => Math.Min(a, b); }
}
namespace PcPlatform
{
    static class PcPaths { public static string Multiplayer; }
    static class PcStartMenuWords { public static string W(string english, params object[] args) => args.Length > 0 ? string.Format(english, args) : english; }
    static class PcClosing { sealed class None : IDisposable { public void Dispose() { } } public static IDisposable Writing() => new None(); }
}
namespace Udpr.Multiplayer
{
    public static class MpRules
    {
        public struct Policy { public bool Cheats, Boosts; public byte Flags => 0; public static Policy Of(byte flags) => default; }
        public class Value { }
        public static void Write(MpWriter w, bool cheats, List<Value> rules) { }
        public static bool Read(MpReader r, out bool cheats, out List<Value> rules) { cheats = false; rules = null; return true; }
        public static bool Read(MpReader r, out bool cheats, out List<Value> rules, out List<Value> signed) { signed = null; return Read(r, out cheats, out rules); }
    }
    public static class MpContent
    {
        public class Part { }
        public static void Write(MpWriter w, List<Part> parts) { }
        public static bool Read(MpReader r, out List<Part> parts, out bool cut) { parts = null; cut = false; return true; }
    }
    public class MpSession { public const int DefaultPort = 7777; }
}

static class SavedSessionChecks
{
    static void Expect(bool ok, string what) { if (!ok) throw new Exception(what); }
    static byte[] Bytes(int n) => RandomNumberGenerator.GetBytes(n);
    static byte[] Hash(byte[] b) => SHA256.HashData(b);

    static int Main(string[] args)
    {
        string root = args[0];
        MpIdentity a = Identity(root, "a", false), b = Identity(root, "b", false), rsa = Identity(root, "rsa", true);
        TheFile(Path.Combine(root, "sessions.txt"), a, b, rsa);
        foreach (var host in new[] { a, rsa }) { Messages(host, b); Service(host, b); }
        Console.Write("ok");
        return 0;
    }

    static MpIdentity Identity(string root, string name, bool old)
    {
        string file = Path.Combine(root, name + ".key");
        if (old)
        {
            using var k = RSA.Create(2048);
            var p = k.ExportParameters(true);
            File.WriteAllText(file, "udpr-identity-v1 rsa " + string.Join(" ", new[] { p.Modulus, p.Exponent, p.D, p.P, p.Q, p.DP, p.DQ, p.InverseQ }.Select(Convert.ToBase64String)));
        }
        MpIdentity.UseFile(file);
        var id = MpIdentity.Mine;
        Expect(id.KeyType == (old ? MpIdentity.Rsa2048 : MpIdentity.P256), "identity: " + name);
        return id;
    }

    // ------------------------------------------------------------------ the list

    static void TheFile(string file, MpIdentity a, MpIdentity b, MpIdentity rsa)
    {
        void Again() => MpSavedSessions.UseFile(file);
        void Join(MpIdentity host, string address, byte[] salt = null, byte[] key = null, bool remember = false, string name = "Secret room") =>
            MpSavedSessions.Joined(host.KeyType, host.PublicKey, address, 7801, name, salt ?? new byte[16], key, remember);
        Again();
        Expect(MpSavedSessions.All.Count == 0 && !File.Exists(file), "list: empty, and no file made by looking");
        byte[] salt = Bytes(16), key = MpHostSettings.KeyOf("correct horse", salt);
        Join(a, "Friend.Example");
        Join(rsa, "192.0.2.7", salt, key);
        Join(b, "192.0.2.8", salt, key, true, "B <b>\u202e room");
        Again();
        var all = MpSavedSessions.All;
        Expect(all.Select(e => e.Id).SequenceEqual(new[] { b.Id, rsa.Id, a.Id }), "list: the last joined first");
        Expect(all[0].Name == "B <b> room" && all[0].Address == "192.0.2.8" && all[0].Port == 7801 && all[0].PasswordKey.SequenceEqual(key) && all[0].PasswordSalt.SequenceEqual(salt), "list: read back");
        Expect(all[1].AsksPassword && all[1].PasswordKey == null && all[1].PublicKey.SequenceEqual(rsa.PublicKey), "list: a password that is not to be remembered is not");
        Expect(!all[2].AsksPassword && all[2].Address == "friend.example", "list: no password");
        string text = File.ReadAllText(file);
        Expect(!text.Contains("correct horse") && File.GetUnixFileMode(file) == (UnixFileMode.UserRead | UnixFileMode.UserWrite), "list: no password text, and the owner's only");

        MpSavedSessions.SetFavourite(a.Id, true);
        Again();
        Expect(MpSavedSessions.All[0].Id == a.Id && MpSavedSessions.All[1].Id == b.Id, "list: favourites on top");
        Join(b, "198.51.100.1", salt, key);
        Again();
        Expect(MpSavedSessions.Find(b.Id).Address == "198.51.100.1" && MpSavedSessions.Find(b.Id).PasswordKey != null, "list: one entry a host, its new address, and the remembered password stays while it works");
        Join(b, "198.51.100.1", Bytes(16), Bytes(32));
        Expect(MpSavedSessions.Find(b.Id).PasswordKey == null && MpSavedSessions.Find(b.Id).AsksPassword, "list: not when another one was typed");
        Join(b, "198.51.100.1", salt, key, true);
        MpSavedSessions.AskPassword(b.Id);
        Again();
        Expect(MpSavedSessions.Find(b.Id).PasswordKey == null && MpSavedSessions.Find(b.Id).PasswordSalt == null && MpSavedSessions.Find(b.Id).AsksPassword, "list: a refused password is thrown away");
        Expect(MpSavedSessions.TryAddress(" Host.Example:7900/ABCDE ", out var address, out var port) && address == "host.example" && port == 7900, "list: an address, out of a code");
        foreach (string wrong in new[] { null, "", "host", "host:", "host:80", "host:70000", ":7777", "a b:7777", "host:77 77", "-x:7777", "[::1]:7777" })
            Expect(!MpSavedSessions.TryAddress(wrong, out _, out _), "list: no address: " + wrong);
        MpSavedSessions.SetAddress(b.Id, address, port);
        MpSavedSessions.Forget(rsa.Id);
        Again();
        Expect(MpSavedSessions.Find(b.Id).Address == "host.example" && MpSavedSessions.Find(b.Id).Port == 7900 && MpSavedSessions.Find(rsa.Id) == null && MpSavedSessions.All.Count == 2, "list: another address; forgotten");

        // a newer version's words and lines stay
        text = File.ReadAllText(file);
        File.WriteAllText(file, text.Replace(" pw=asked", " pw=asked colour=blue more") + "group later on\nsession key=9:AAAA at=x:1 date=2026-01-01 fav=0 name= pw=-\n");
        Again();
        MpSavedSessions.SetFavourite(b.Id, true);
        text = File.ReadAllText(file);
        Expect(MpSavedSessions.All.Count == 2 && text.Contains(" pw=asked colour=blue more\n") && text.Contains("\ngroup later on\nsession key=9:AAAA"), "list: unknown words and lines stay");

        // limits: ten that are no favourites
        for (int i = 0; i < 45; i++)
        {
            var key2 = Bytes(65); key2[0] = 4;
            MpSavedSessions.Joined(MpIdentity.P256, key2, "h" + i + ".example", 7777, "n", new byte[16], null, false);
            if (i < 40) Expect(MpSavedSessions.SetFavourite(MpIdentity.IdOf(MpIdentity.P256, key2), true) == i < 28, "list: 30 favourites at most (" + i + ")");
        }
        Again();
        Expect(MpSavedSessions.All.Count(e => e.Favourite) == 30 && MpSavedSessions.All.Count == 40 && MpSavedSessions.All[30].Address == "h44.example" && MpSavedSessions.Find(a.Id) != null, "list: the ten last ones, and every favourite");

        // two windows: each change is made to what the file says now
        string before = File.ReadAllText(file);
        MpSavedSessions.Forget(b.Id);
        File.WriteAllText(file, before);
        MpSavedSessions.Forget(a.Id);
        Expect(MpSavedSessions.Find(b.Id) != null && MpSavedSessions.Find(a.Id) == null, "list: another window's change is not undone");

        // a newer file, one that cannot be opened: left alone. A damaged one: put aside
        string newer = File.ReadAllText(file).Replace("version 1\n", "version 2\n");
        File.WriteAllText(file, newer);
        Again();
        Join(a, "x.example");
        Expect(MpSavedSessions.Problem.Contains("newer version") && File.ReadAllText(file) == newer, "list: a newer one is not written over");
        File.SetUnixFileMode(file, 0);
        Again();
        Join(a, "x.example");
        File.SetUnixFileMode(file, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        Expect(MpSavedSessions.Problem.Contains("cannot be read") && File.ReadAllText(file) == newer, "list: nor one that cannot be opened");
        foreach (string damaged in new[] { "", "\0\0\0\0", "version x\nsession", "session key=1:AAAA\n", new string('x', 300000) })
        {
            File.WriteAllText(file, damaged);
            foreach (string old in Directory.GetFiles(Path.GetDirectoryName(file), "sessions.txt.unread-*")) File.Delete(old);
            Again();
            Join(a, "x.example");
            Expect(MpSavedSessions.Problem == null && MpSavedSessions.All.Count == 1 && File.ReadAllText(Directory.GetFiles(Path.GetDirectoryName(file), "sessions.txt.unread-*").Single()) == damaged, "list: a damaged one is kept beside the new one");
        }
        foreach (string secret in new[] { "example", "192.0.2", "198.51", "Secret", "room" }) Expect(!UnityEngine.Debug.Said.Contains(secret), "list: not in the log: " + secret);
    }

    // ------------------------------------------------------------------ what a host signs

    static void Messages(MpIdentity host, MpIdentity other)
    {
        byte[] nonce = Bytes(32), cert = Bytes(32);
        var reply = new MpProtocol.CertReply { Password = true, Nonce = Bytes(32), Salt = Bytes(16) };
        byte[] signed = MpProtocol.HostSignedPart(nonce, cert, reply), signature = host.Sign(signed), answer = MpProtocol.ProofReply(nonce, host.KeyType, signature);
        bool Good(byte[] n, byte[] c, MpProtocol.CertReply r, byte[] s, MpIdentity by = null) => MpIdentity.Verify(host.KeyType, (by ?? host).PublicKey, MpProtocol.HostSignedPart(n, c, r), s);
        Expect(MpProtocol.ParseProofReply(answer, answer.Length, nonce, out var type, out var got) && type == host.KeyType && Good(nonce, cert, reply, got), "proof: good");
        Expect(answer.Length <= 300 && !MpProtocol.ParseProofReply(answer, answer.Length, Bytes(32), out _, out _), "proof: short, and only for its own nonce");
        Expect(!Good(Bytes(32), cert, reply, signature) && !Good(nonce, Bytes(32), reply, signature), "proof: another nonce, another certificate");
        Expect(!Good(nonce, cert, new MpProtocol.CertReply { Password = false, Nonce = reply.Nonce, Salt = reply.Salt }, signature) &&
               !Good(nonce, cert, new MpProtocol.CertReply { Password = true, Nonce = reply.Nonce, Salt = Bytes(16) }, signature) &&
               !Good(nonce, cert, new MpProtocol.CertReply { Password = true, Nonce = Bytes(32), Salt = reply.Salt }, signature), "proof: password flag, salt and the host's nonce are signed too");
        if (host.KeyType == other.KeyType) Expect(!Good(nonce, cert, reply, signature, other) && !Good(nonce, cert, reply, other.Sign(signed)), "proof: another identity");
        var forged = (byte[])signature.Clone(); forged[7] ^= 1;
        Expect(!Good(nonce, cert, reply, forged) && !Good(nonce, cert, reply, new byte[signature.Length]) && !Good(nonce, cert, reply, null), "proof: forged");
        // one key, three kinds of signature: none is good for another
        var join = new MpProtocol.Join { ProtocolVersion = MpProtocol.Version, GameId = "vanilla", Name = "Luna", Look = new byte[4], KeyType = host.KeyType, PublicKey = host.PublicKey, Nonce = nonce };
        byte[] joinPart = MpProtocol.SignedPart(join, cert), welcomePart = MpProtocol.HostSignedPart(nonce, cert, null);
        Expect(!Good(nonce, cert, reply, host.Sign(joinPart)) && !Good(nonce, cert, reply, host.Sign(welcomePart)) && !Good(nonce, cert, null, host.Sign(joinPart)) && !Good(nonce, cert, null, signature) &&
               !MpIdentity.Verify(host.KeyType, host.PublicKey, joinPart, signature) && !MpIdentity.Verify(host.KeyType, host.PublicKey, joinPart, host.Sign(welcomePart)), "proof: a signature for another purpose");
        byte[] no = MpProtocol.ProofReply(nonce, 0, null);
        Expect(MpProtocol.ParseProofReply(no, no.Length, nonce, out type, out got) && type == 0 && got == null, "proof: another host's answer");

        var welcome = MpProtocol.Write(new MpProtocol.Welcome { KeyType = host.KeyType, PublicKey = host.PublicKey, SessionName = "Luna's room", Signature = host.Sign(welcomePart) });
        Expect(MpProtocol.ParseWelcome(welcome, nonce, cert)?.SessionName == "Luna's room", "welcome: good");
        Expect(MpProtocol.ParseWelcome(welcome, Bytes(32), cert) == null && MpProtocol.ParseWelcome(welcome, nonce, Bytes(32)) == null, "welcome: of another join or session");
        var claimed = MpProtocol.Write(new MpProtocol.Welcome { KeyType = other.KeyType, PublicKey = other.PublicKey, SessionName = "x", Signature = other.KeyType == host.KeyType ? host.Sign(welcomePart) : new byte[64] });
        Expect(MpProtocol.ParseWelcome(claimed, nonce, cert) == null, "welcome: somebody else's key");

        byte[] request = MpProtocol.ProofRequest(host.KeyType, host.PublicKey, nonce, reply.Nonce);
        Expect(request.Length == MpProtocol.CertRequestSize && MpProtocol.ParseProofRequest(request, request.Length, out var asked, out var given, out var mark) && asked.SequenceEqual(nonce) &&
               given.SequenceEqual(reply.Nonce) && mark.SequenceEqual(MpProtocol.HostMark(host.KeyType, host.PublicKey, nonce, reply.Nonce)), "request: good");
        Expect(!MpProtocol.IsCertRequest(request, request.Length) && !MpProtocol.IsInfoRequest(request, request.Length), "request: no other one");
        // cut off, longer, of version 6, and any byte changed: refused or not good, and nothing throws
        foreach (var (what, message, parse) in new (string, byte[], Func<byte[], int, bool>)[] {
            ("proof", answer, (d, n) => MpProtocol.ParseProofReply(d, n, nonce, out var t, out var s) && MpIdentity.Verify(t, host.PublicKey, signed, s)),
            ("welcome", welcome, (d, n) => MpProtocol.ParseWelcome(d.Take(n).ToArray(), nonce, cert) != null),
            ("request", request, (d, n) => MpProtocol.ParseProofRequest(d, n, out _, out _, out _)) })
        {
            for (int n = 0; n < message.Length; n++) Expect(!parse(message, n), what + ": cut off at " + n);
            foreach (int more in new[] { 1, 100, 1500 }) Expect(!parse(message.Concat(new byte[more]).ToArray(), message.Length + more), what + ": " + more + " too long");
            if (what == "welcome") continue;
            var old = (byte[])message.Clone(); old[4] = 6;
            Expect(!parse(old, old.Length), what + ": version 6");
            for (int i = 0; i < (what == "proof" ? answer.Length : 6); i++) { var d = (byte[])message.Clone(); d[i] ^= 0x41; Expect(!parse(d, d.Length), what + ": byte " + i + " changed"); }
        }
    }

    // ------------------------------------------------------------------ the certificate service

    static void Service(MpIdentity host, MpIdentity other)
    {
        var session = MpSessionCert.Create();
        using var probe = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
        probe.Bind(new IPEndPoint(IPAddress.Loopback, 0));
        ushort port = (ushort)((IPEndPoint)probe.LocalEndPoint).Port;
        probe.Close();
        byte[] salt = Bytes(16);
        using var service = new MpCertService(port, session.Der, session.Sha256, salt, true, new byte[40], host);
        using var player = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp) { ReceiveTimeout = 300 };
        player.Bind(new IPEndPoint(IPAddress.Loopback, 0));
        using var elsewhere = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp) { ReceiveTimeout = 300 };
        elsewhere.Bind(new IPEndPoint(IPAddress.Parse("127.0.0.2"), 0));
        var buffer = new byte[4096];
        byte[] Ask(byte[] request, Socket from = null)
        {
            from ??= player;
            from.SendTo(request, new IPEndPoint(IPAddress.Loopback, port));
            System.Threading.Thread.Sleep(20);
            service.Poll();
            try { int n = from.Receive(buffer); Expect(n <= request.Length, "service: no answer longer than its question"); return buffer.AsSpan(0, n).ToArray(); }
            catch (SocketException) { return null; }
        }
        byte[] first = Ask(MpProtocol.CertRequest());
        var reply = MpProtocol.ParseCertReply(first, first.Length);
        Expect(reply.Cert.SequenceEqual(session.Der) && reply.Salt.SequenceEqual(salt) && reply.Password, "service: the certificate");
        byte[] nonce = Bytes(32), request = MpProtocol.ProofRequest(host.KeyType, host.PublicKey, nonce, reply.Nonce);
        bool Proved(byte[] d) => d != null && MpProtocol.ParseProofReply(d, d.Length, nonce, out var type, out var signature) && type == host.KeyType &&
            MpIdentity.Verify(type, host.PublicKey, MpProtocol.HostSignedPart(nonce, Hash(reply.Cert), reply), signature);
        Expect(Proved(Ask(request)), "service: the host proves itself");
        Expect(Ask(request, elsewhere) == null, "service: not to another address that sends the same request");
        byte[] stranger = Ask(MpProtocol.ProofRequest(other.KeyType, other.PublicKey, nonce, reply.Nonce));
        Expect(MpProtocol.ParseProofReply(stranger, stranger.Length, nonce, out var none, out _) && none == 0, "service: asked for another host");
        Expect(Ask(MpProtocol.ProofRequest(host.KeyType, host.PublicKey, nonce, Bytes(32))) == null, "service: a nonce it did not give out, for instance seen at another host");
        for (int i = 0; i < 3; i++) Expect(Proved(Ask(request)), "service: four in a second (" + i + ")");
        Expect(Ask(request) == null, "service: not a fifth");
        UnityEngine.Time.realtimeSinceStartup += 5;
        Expect(Proved(Ask(request)), "service: again later");
        Expect(service.Take("127.0.0.1", reply.Nonce) && !service.Take("127.0.0.1", reply.Nonce) && Ask(request) == null, "service: the nonce is still good for one join, and then for nothing");
        UnityEngine.Time.realtimeSinceStartup += 100;
    }
}
