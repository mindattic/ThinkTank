using System.Net;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using MindAttic.Legion;
using MindAttic.Legion.Providers;
using NUnit.Framework;
using ThinkTank.Core.Models;
using ThinkTank.Core.Services;

namespace ThinkTank.UnitTests;

/// <summary>
/// TT-T8: <see cref="VotingService.VoteAsync"/> (config refresh from live settings, forwarding to Legion) and
/// <see cref="VotingService.MapToVoterProfilesWithPsychometrics"/> (brief + raw profile for scored personas,
/// unchanged mapping for unscored ones). Legion runs over a stub HTTP handler, so nothing is sent anywhere.
/// </summary>
[TestFixture]
public class VotingServiceVoteTests
{
    private const string Reply = """{"content":[{"type":"text","text":"{\"decision\":\"Yes\",\"reasoning\":\"ok\",\"confidence\":7}"}]}""";

    private sealed class CapturingHandler : HttpMessageHandler
    {
        public List<(string? ApiKey, string Body)> Requests { get; } = new();

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(ct);
            string? key = request.Headers.TryGetValues("x-api-key", out var v) ? v.FirstOrDefault() : null;
            lock (Requests) Requests.Add((key, body));
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(Reply, Encoding.UTF8, "application/json")
            };
        }
    }

    private sealed class Rig
    {
        public required VotingService Sut { get; init; }
        public required VotingConfiguration Config { get; init; }
        public required CapturingHandler Handler { get; init; }
        public required MindAttic.Vault.Credentials.NamedKeyStore Keys { get; init; }
    }

    private static Rig Build(Action<ThinkTankSettings>? change = null, PsychometricProfileService? psy = null)
    {
        var keys = TestLamp.KeyStore();
        var settings = TestLamp.Service(change, TestLamp.Keys(keys));
        var config = new VotingConfiguration { UseSharedCredentials = false };
        var handler = new CapturingHandler();
        var provider = new LlmVotingProvider(new HttpClient(handler), config);
        var llm = new LlmVotingService(provider, config, NullLogger<LlmVotingService>.Instance);
        var sut = new VotingService(llm, settings, config,
            psy ?? new PsychometricProfileService(new PersonaStore(NewTempStore())));
        return new Rig { Sut = sut, Config = config, Handler = handler, Keys = keys };
    }

    private static string NewTempStore() =>
        Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "tt-vote-psy-" + Guid.NewGuid().ToString("N"))).FullName;

    private static ChatParticipant Seat(string id = "p1", string provider = "claude", string name = "Skeptic",
        string personality = "Doubt every premise.", string? auth = null, string template = "t1")
        => new(id, template, provider, name, personality, auth);

    private static readonly List<string> YesNo = new() { "Yes", "No" };

    private static PsychometricProfile Profile(string personaId) => new(
        PersonaId: personaId,
        Ocean: new OceanScores(85, 30, 18, 75, 25),
        Hexaco: new HexacoScores(82, 35, 30, 70, 60, 85),
        Mbti: new MbtiResult("INTJ", 25, 25, 75, 75),
        Enneagram: new EnneagramResult(5, 6, "Head"),
        Disc: new DiscResult(40, 30, 55, 72, "C"),
        AdministeredByProvider: "claude",
        AdministeredByModel: "claude-opus-4-8",
        InstrumentSetVersion: "1.0.0",
        ScoredAtUtc: DateTime.UtcNow);

    // -- VoteAsync: config refresh ------------------------------------------------

    [Test]
    public async Task VoteAsync_KeyAddedAfterConstruction_BecomesVisible()
    {
        var rig = Build();
        await rig.Sut.VoteAsync(new[] { Seat() }, "Q?", "", YesNo, Quorum.SimpleMajority);
        Assert.That(rig.Config.ApiKeys, Does.Not.ContainKey("claude"));

        rig.Keys.Add("claude", "late", "sk-late-key");
        await rig.Sut.VoteAsync(new[] { Seat() }, "Q?", "", YesNo, Quorum.SimpleMajority);

        Assert.That(rig.Config.ApiKeys["claude"], Is.EqualTo("sk-late-key"));
        Assert.That(rig.Handler.Requests.Last().ApiKey, Is.EqualTo("sk-late-key"));
    }

    [Test]
    public async Task VoteAsync_ProvidersWithoutKey_AreOmittedFromApiKeys()
    {
        var rig = Build();
        rig.Keys.Add("claude", "k", "sk-claude");

        await rig.Sut.VoteAsync(new[] { Seat() }, "Q?", "", YesNo, Quorum.SimpleMajority);

        Assert.That(rig.Config.ApiKeys.Keys, Is.EquivalentTo(new[] { "claude" }));
    }

    [Test]
    public async Task VoteAsync_RefreshReplacesStaleEntries()
    {
        var rig = Build();
        rig.Config.ApiKeys["claude"] = "stale";
        rig.Config.ApiKeys["bogus"] = "stale";
        rig.Config.ModelOverrides["bogus"] = "stale-model";

        await rig.Sut.VoteAsync(new[] { Seat() }, "Q?", "", YesNo, Quorum.SimpleMajority);

        Assert.Multiple(() =>
        {
            Assert.That(rig.Config.ApiKeys, Is.Empty);
            Assert.That(rig.Config.ModelOverrides, Does.Not.ContainKey("bogus"));
        });
    }

    [Test]
    public async Task VoteAsync_ModelOverrides_OnlyForProvidersWithAModel()
    {
        var rig = Build(s =>
        {
            s.Providers.Claude.Model = "claude-test-model";
            s.Providers.Gemini.Model = "";
        });

        await rig.Sut.VoteAsync(new[] { Seat() }, "Q?", "", YesNo, Quorum.SimpleMajority);

        Assert.Multiple(() =>
        {
            Assert.That(rig.Config.ModelOverrides["claude"], Is.EqualTo("claude-test-model"));
            Assert.That(rig.Config.ModelOverrides, Does.Not.ContainKey("gemini"));
        });
    }

    [Test]
    public async Task VoteAsync_AwkwardModelText_DoesNotThrow()
    {
        // The provider JSON is built by the settings service, so a model id full of JSON metacharacters must
        // still round-trip through the refresh without breaking the vote.
        var model = "we\"ird\\modelé";
        var rig = Build(s => s.Providers.Claude.Model = model);

        await rig.Sut.VoteAsync(new[] { Seat() }, "Q?", "", YesNo, Quorum.SimpleMajority);

        Assert.That(rig.Config.ModelOverrides["claude"], Is.EqualTo(model));
    }

    [Test]
    public async Task VoteAsync_MalformedParticipantAuthJson_DoesNotThrow()
    {
        var rig = Build();
        rig.Keys.Add("claude", "k", "sk-claude");

        var result = await rig.Sut.VoteAsync(new[] { Seat(auth: "{not json") }, "Q?", "", YesNo, Quorum.SimpleMajority);

        Assert.That(result.IndividualVotes, Has.Count.EqualTo(1));
        Assert.That(rig.Handler.Requests.First().ApiKey, Is.EqualTo("sk-claude"));
    }

    // -- VoteAsync: forwarding ----------------------------------------------------

    [Test]
    public async Task VoteAsync_ForwardsQuestionContextOptionsAndOneVotePerSeat()
    {
        var rig = Build();
        rig.Keys.Add("claude", "k", "sk-claude");
        var seats = new[] { Seat("p1", name: "A"), Seat("p2", name: "B") };

        var result = await rig.Sut.VoteAsync(seats, "Ship it on Friday?", "Release notes ready.",
            new List<string> { "Ship", "Hold" }, Quorum.SimpleMajority);

        Assert.Multiple(() =>
        {
            Assert.That(result.IndividualVotes, Has.Count.EqualTo(2));
            var voterBodies = rig.Handler.Requests.Select(r => r.Body).Where(b => b.Contains("Ship it on Friday?")).ToList();
            Assert.That(voterBodies, Has.Count.GreaterThanOrEqualTo(2));
            Assert.That(voterBodies.All(b => b.Contains("Release notes ready.") && b.Contains("Ship") && b.Contains("Hold")), Is.True);
        });
    }

    [Test]
    public async Task VoteAsync_ReturnsLegionResultForQuorum()
    {
        var rig = Build();
        rig.Keys.Add("claude", "k", "sk-claude");

        var result = await rig.Sut.VoteAsync(new[] { Seat() }, "Q?", "", YesNo, Quorum.SimpleMajority);

        Assert.That(result.QuorumReached, Is.True);
    }

    // -- MapToVoterProfilesWithPsychometrics --------------------------------------

    [Test]
    public void MapWithPsychometrics_ScoredPersona_AppendsBriefAndSetsProfile()
    {
        var store = new PersonaStore(NewTempStore());
        store.SaveAssessment("persona-0001", runId: 1, profile: Profile("persona-0001"));
        var rig = Build(psy: new PsychometricProfileService(store));
        var seat = Seat(template: "legion-persona-0001", personality: "Doubt every premise.", auth: "{\"apiKey\":\"sk-x\",\"model\":\"m1\"}");

        var voter = rig.Sut.MapToVoterProfilesWithPsychometrics(new[] { seat }).Single();

        Assert.Multiple(() =>
        {
            Assert.That(voter.Psychometrics, Is.Not.Null);
            Assert.That(voter.Psychometrics!.Mbti.Type, Is.EqualTo("INTJ"));
            var brief = PsychometricNarrator.Describe(voter.Psychometrics);
            Assert.That(brief, Is.Not.Empty);
            Assert.That(voter.PersonalityMarkdown, Is.EqualTo("Doubt every premise." + brief));
            Assert.That(voter.ApiKeyOverride, Is.EqualTo("sk-x"));
            Assert.That(voter.ModelOverride, Is.EqualTo("m1"));
            Assert.That(voter.VoterId, Is.EqualTo(seat.ParticipantId));
        });
    }

    [Test]
    public void MapWithPsychometrics_ExplicitPersonaId_IsUsed()
    {
        var store = new PersonaStore(NewTempStore());
        store.SaveAssessment("persona-0042", runId: 1, profile: Profile("persona-0042"));
        var rig = Build(psy: new PsychometricProfileService(store));
        var seat = Seat(template: "hand-made") with { PersonaId = "persona-0042" };

        var voter = rig.Sut.MapToVoterProfilesWithPsychometrics(new[] { seat }).Single();

        Assert.That(voter.Psychometrics, Is.Not.Null);
    }

    [Test]
    public void MapWithPsychometrics_UnscoredPersonas_MatchPlainMapping()
    {
        var rig = Build();
        var seats = new[]
        {
            Seat("p1", template: "legion-unknown-persona", auth: "{\"model\":\"m\"}"),
            Seat("p2", template: "hand-made", provider: "openai", name: "Pat", personality: "Be kind."),
        };

        var withPsy = rig.Sut.MapToVoterProfilesWithPsychometrics(seats);
        var plain = VotingService.MapToVoterProfiles(seats);

        Assert.That(withPsy, Has.Count.EqualTo(plain.Count));
        for (var i = 0; i < plain.Count; i++)
        {
            Assert.Multiple(() =>
            {
                Assert.That(withPsy[i].VoterId, Is.EqualTo(plain[i].VoterId));
                Assert.That(withPsy[i].Name, Is.EqualTo(plain[i].Name));
                Assert.That(withPsy[i].ProviderId, Is.EqualTo(plain[i].ProviderId));
                Assert.That(withPsy[i].PersonalityMarkdown, Is.EqualTo(plain[i].PersonalityMarkdown));
                Assert.That(withPsy[i].ApiKeyOverride, Is.EqualTo(plain[i].ApiKeyOverride));
                Assert.That(withPsy[i].ModelOverride, Is.EqualTo(plain[i].ModelOverride));
                Assert.That(withPsy[i].Psychometrics, Is.Null);
            });
        }
    }
}
