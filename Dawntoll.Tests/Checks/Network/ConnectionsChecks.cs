using Dawntoll.Core.Simulation.Game;
using Dawntoll.Tests;
using Dawntoll.Core.Multiplayer;
using Dawntoll.Core.Networking;
using Dawntoll.Core.Simulation;
using Dawntoll.Core.Simulation.Voyages;
using Dawntoll.Core.World;
using Dawntoll.Core.World.Actors;
using Dawntoll.Core.World.Landscape;
using System.Text.Json;

using static Dawntoll.Tests.CheckSuite;

namespace Dawntoll.Tests.Checks.Network;

internal static class ConnectionsChecks
{
    public static void Register()
    {
        Check("typed links round trip across project domains", () =>
        {
            var id = Guid.NewGuid().ToString();
            var token = SignalCodec.Encode(new("offer", "v=0\r\na=ice-ufrag:пример🌅\r\n"), id);
            Assert(token.StartsWith("invite="));
            var link = SignalCodec.Link(token, "https://example.org/DawntollWeb/?ignored=1#old");
            var decoded = SignalCodec.Decode(link, "offer");
            Assert(decoded.SessionId == id && decoded.Sdp.Contains("пример🌅"));
            Assert(!link.Contains("ignored"));
        });

        Check("server invitations share only the public room and enforce secure endpoints", () =>
        {
            var route = SignalRoute.Create("127.0.0.1:5182", false);
            Assert(route.Endpoint == "ws://127.0.0.1:5182/signal");
            Assert(SignalRoute.Address("signal.example", true).AbsoluteUri == "wss://signal.example/signal");
            Assert(SignalRoute.Address("https://signal.example/custom", true).AbsoluteUri == "wss://signal.example/custom");
            Assert(SignalRoute.Address("[::1]:5182", false).Port == 5182);
            Reject("SERVER_TLS", () => SignalRoute.Address("ws://signal.example", true));
            Reject("SERVER_ADDRESS", () => SignalRoute.Address("ftp://signal.example", false));
            var offer = SignalCodec.Decode(route.Invitation(Guid.NewGuid(), 2), "offer");
            var guestRoute = SignalRoute.From(offer, false);
            Assert(guestRoute == (route with { HostKey = null }) && !offer.Sdp.Contains(route.HostKey!));
        });

        Check("legacy invitations report an incompatible version", () =>
        {
            var legacy = "JchNCoMwEAbQu3zrDCStvwMeoHfIJk0mQRCVxAoi3r2Ib_lO7GCjUKSUcZk_AQxtXu-qblrqevelygehLmpDz97pAxS2YxUwlhglQ6GEFYx90Dbb2Q2jF_rF7BJPkpw_7sX1Bw";
            Reject("SIGNAL_VERSION", () => SignalCodec.Decode(legacy));
        });

        Check("wrong types, changed labels and corrupt links are distinct", () =>
        {
            var id = Guid.NewGuid().ToString();
            var offer = SignalCodec.Encode(new("offer", "offer"), id);
            var answer = SignalCodec.Encode(new("answer", "answer"), id);
            Assert(answer.StartsWith("answer="));
            Reject("SIGNAL_WRONG_TYPE", () => SignalCodec.Decode(offer, "answer"));
            Reject("SIGNAL_WRONG_TYPE", () => SignalCodec.Decode(answer, "offer"));
            Reject("SIGNAL_LABEL_MISMATCH", () => SignalCodec.Decode(offer.Replace("invite=", "answer=")));
            Reject("SIGNAL_CORRUPT", () => SignalCodec.Decode("bad-link"));
            Reject("SIGNAL_FORMAT_INVALID", () => SignalCodec.Decode("not a link"));
            Reject("SIGNAL_TOO_LARGE", () => SignalCodec.Decode(new string('a', 24001)));
            var large = SignalCodec.Encode(new("offer", new string('a', 30000)), id);
            Reject("SIGNAL_CORRUPT", () => SignalCodec.Decode(large));
            Assert(SignalCodec.Decode(offer[7..]).Type == "offer");
        });

        Check("chat accepts plain text within its size limit", () =>
        {
            Assert(ChatProtocol.IsValid("<b>Привет</b>"));
            Assert(!ChatProtocol.IsValid(null) && !ChatProtocol.IsValid(" "));
            Assert(ChatProtocol.IsValid(new string('x', 1000)) && !ChatProtocol.IsValid(new string('x', 1001)));
        });

        foreach (var shared in new[] { false, true })
        {
            CheckSuite.Checks.Add(($"six participants, {(shared ? "shared" : "personal")} invitations and authenticated return", async () =>
            {
                var peers = new List<FakePeer>();
                FakePeer Factory() { var peer = new FakePeer(); peers.Add(peer); return peer; }
                await using var host = new CrewLobby(Factory);
                host.Create(6, shared);
                var guests = new List<CrewLobby>();
                var exchanges = new List<(string Answer, FakePeer[] Candidates)>();
                var offers = new List<FakePeer>();
                string? link = null;
                for (var i = 0; i < 5; i++)
                {
                    if (!shared || link == null)
                    {
                        peers.Clear();
                        link = await host.InviteAsync();
                        offers.AddRange(peers);
                    }
                    peers.Clear();
                    var guest = new CrewLobby(Factory);
                    guests.Add(guest);
                    var answer = await guest.JoinAsync(link);
                    exchanges.Add((answer, peers.ToArray()));
                }
                foreach (var exchange in exchanges.AsEnumerable().Reverse())
                {
                    await host.AcceptAsync(exchange.Answer);
                    var selected = offers.Single(peer => peer.Accepted > 0 && peer.Other == null);
                    var index = shared ? offers.IndexOf(selected) : 0;
                    selected.Connect(exchange.Candidates[index]);
                }
                Assert(host.Members.Count() == 6 && guests.All(g => g.Members.Count() == 6));
                await RejectAsync("ANSWER_ALREADY_ACCEPTED", () => host.AcceptAsync(exchanges[0].Answer));
                await host.ProbeAsync();
                Assert(host.Members.Single(m => m.Name == host.LocalName.Id).PingMs == 0);
                Assert(host.Members.All(m => m.PingMs >= 0));
                Assert(guests.All(g => g.Members.SequenceEqual(host.Members)));
                await guests[1].ReportInputAsync(true);
                Assert(guests.All(g => g.Members.Single(m => m.Name == guests[1].LocalName.Id).Gamepad));
                var messages = new List<ChatMessage>();
                guests[1].MessageReceived += messages.Add;
                await guests[0].SendAsync("Привет");
                Assert(messages.Single().Author == guests[0].LocalName.Name);
                await host.StartAsync();
                Assert(guests.All(g => g.Started));
                await RejectAsync("GAME_STARTED", () => host.AcceptAsync(exchanges[0].Answer));
                var saved = CrewLobby.Load(guests[0].Save())!;
                await host.TickAsync();
                var previousGuests = guests.Select(g => CrewLobby.Load(g.Save())!).ToArray();
                var originalHost = CrewLobby.Load(host.Save())!;
                Assert(CrewLobby.Load((originalHost with { Passes = originalHost.Passes.Skip(1).ToArray() }).ToJson()) == null);
                var damaged = System.Text.Json.Nodes.JsonNode.Parse(guests[0].Save()!)!;
                damaged["world"] = "broken";
                Assert(CrewLobby.Load(damaged.ToJsonString())?.Passes.Single().Secret == saved.Passes.Single().Secret);
                var wrongMode = CrewLobby.Read(SignalCodec.Decode(exchanges[0].Answer)) with { Shared = !shared };
                var malformed = SignalCodec.Encode(new("answer", JsonSerializer.Serialize(wrongMode, new JsonSerializerOptions(JsonSerializerDefaults.Web))), host.Id.ToString());
                try { await host.AcceptAsync(malformed); throw new Exception("Mixed invitation modes accepted"); }
                catch (ConnectionException failure) { Assert(failure.Code is "SIGNAL_DATA_INVALID" or "SESSION_MISMATCH"); }
                await host.ResetAsync();
                host.RestoreHost(originalHost);
                peers.Clear();
                var badInvite = await host.ReturnInviteAsync(saved.Name);
                var rejecting = peers.Single();
                await using var impostor = new CrewLobby(Factory);
                var wrongSecret = saved with { Passes = [new(saved.Name, new string('0', 64))] };
                await host.AcceptAsync(await impostor.JoinAsync(badInvite, wrongSecret));
                rejecting.Connect(peers.Last());
                Assert(host.Members.Count() == 1 && !impostor.Started);
                peers.Clear();
                var invitation = await host.ReturnInviteAsync(saved.Name);
                var sender = peers.Single();
                await using var returned = new CrewLobby(Factory);
                await host.AcceptAsync(await returned.JoinAsync(invitation, saved));
                sender.Connect(peers.Last());
                Assert(!returned.Started && returned.LocalName.Id == saved.Name && !host.CanStart);
                await RejectAsync("CREW_INCOMPLETE", host.StartAsync);
                await RejectAsync("ORIGINAL_CREW_REQUIRED", () => host.InviteAsync());
                await host.TickAsync();
                Assert(host.Game!.State.Tick == originalHost.World!.Tick);
                var rejoined = new List<CrewLobby> { returned };
                foreach (var member in previousGuests.Skip(1))
                {
                    peers.Clear();
                    var invite = await host.ReturnInviteAsync(member.Name);
                    var offerPeer = peers.Single();
                    var guest = new CrewLobby(Factory);
                    await host.AcceptAsync(await guest.JoinAsync(invite, member));
                    offerPeer.Connect(peers.Last());
                    rejoined.Add(guest);
                }
                Assert(host.CanStart && rejoined.All(g => !g.Started));
                await host.StartAsync();
                Assert(rejoined.All(g => g.Started && g.Id == originalHost.Crew && g.StartedAt == originalHost.StartedAt
                    && g.Game!.State.Players.SequenceEqual(originalHost.World.Players) && g.Game.State.Tick == originalHost.World.Tick));
                foreach (var member in rejoined.Skip(1)) await member.DisposeAsync();
                foreach (var guest in guests) await guest.DisposeAsync();
            }
            ));
        }

        CheckSuite.Checks.Add(("solo saves and restores a playable world without a transport", async () =>
        {
            await using var solo = new CrewLobby(() => throw new Exception("Unexpected network transport"));
            await solo.StartSoloAsync();
            await solo.OrderAsync(new(100, 0, 90, false, false));
            await solo.TickAsync();
            var saved = CrewLobby.Load(solo.Save())!;
            await solo.ResetAsync();
            solo.RestoreHost(saved);
            Assert(solo.Game!.State.Seed == saved.World!.Seed);
            Assert(solo.Solo && solo.Started && solo.Id == saved.Crew && solo.StartedAt == saved.StartedAt);
            Assert(solo.Game!.State.Players.Single() == saved.World!.Players.Single());
            await solo.TickAsync();
            Assert(solo.Game.State.Tick == saved.World.Tick + 1);
            await solo.ResetAsync();
            await solo.StartSoloAsync();
            Assert(solo.Id != saved.Crew && solo.Game.State.Tick == 0);
        }
        ));
    }
}
