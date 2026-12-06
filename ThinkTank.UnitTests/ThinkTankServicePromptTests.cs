using System.Net;
using System.Text;
using System.Text.Json;
using MindAttic.Legion;
using NUnit.Framework;
using ThinkTank.Core.Models;
using ThinkTank.Core.Services;

namespace ThinkTank.UnitTests;

/// <summary>
/// TT-T4: how <see cref="ThinkTankService.CallProvider"/> turns the shared history into the outgoing request:
/// the opening turn, speaker tagging and self-recognition, the system prompt (persona, topic), the context
/// limit and its diagnostics event, and the response-length instruction. Read from the Anthropic request
/// the stubbed HTTP handler captures (the private BuildPrompt/ResolveMaxContextTurns run for real).
/// </summary>
[TestFixture, NonParallelizable]
public class ThinkTankServicePromptTests
{
    private const string DefaultFraming =
        "You are in a live roundtable with other AI systems. Read what they said and respond directly. Be conversational. 2-3 sentences max.";

    private sealed class CaptureHandler : HttpMessageHandler
    {
        public List<string> Bodies { get; } = new();

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Bodies.Add(request.Content is null ? "" : await request.Content.ReadAsStringAsync(ct));
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"content":[{"type":"text","text":"ok"}]}""", Encoding.UTF8, "application/json"),
            };
        }
    }

    private sealed record Sent(string System, List<(string Role, string Text)> Messages);

    private static (ThinkTankService Service, CaptureHandler Http, List<string> Events) Wire(Action<ThinkTankSettings>? change = null)
    {
        var settings = TestLamp.Service(change, TestLamp.KeysWith(("claude", "sk-ant")));
        var http = new CaptureHandler();
        var psychometrics = new PsychometricProfileService(Path.Combine(TestAssemblySetup.VaultRoot, "psy-" + Guid.NewGuid().ToString("N")));
        var svc = new ThinkTankService(new LegionClient(new HttpClient(http)), settings, psychometrics);
        var events = new List<string>();
        svc.Diagnostics += (_, payload, _) =>
        {
            using var doc = JsonDocument.Parse(payload);
            events.Add(doc.RootElement.TryGetProperty("text", out var t) && t.ValueKind == JsonValueKind.String ? t.GetString()! : "");
        };
        return (svc, http, events);
    }

    private static Sent Parse(string body)
    {
        using var doc = JsonDocument.Parse(body);
        var root = doc.RootElement;
        var system = root.TryGetProperty("system", out var s) && s.ValueKind == JsonValueKind.String ? s.GetString()! : "";
        var messages = new List<(string Role, string Text)>();
        foreach (var m in root.GetProperty("messages").EnumerateArray())
        {
            var content = m.GetProperty("content");
            var text = content.ValueKind == JsonValueKind.String
                ? content.GetString()!
                : string.Concat(content.EnumerateArray().Select(p => p.GetProperty("text").GetString()));
            messages.Add((m.GetProperty("role").GetString()!, text));
        }
        return new Sent(system, messages);
    }

    private static SharedTurn Turn(string modelId, string name, string text) => new() { ModelId = modelId, ModelName = name, Text = text };

    private static async Task<Sent> Send(Func<ThinkTankService, Task<string>> call, ThinkTankService svc, CaptureHandler http)
    {
        await call(svc);
        return Parse(http.Bodies.Single());
    }

    [Test]
    public async Task EmptyHistory_IsOneUserTurnAskingForOpeningThoughts()
    {
        var (svc, http, _) = Wire();
        var sent = await Send(s => s.CallProvider("claude", "persona", null, "Cats", new List<SharedTurn>()), svc, http);

        Assert.That(sent.Messages, Has.Count.EqualTo(1));
        Assert.That(sent.Messages[0].Role, Is.EqualTo("user"));
        Assert.That(sent.Messages[0].Text, Is.EqualTo("The topic is: \"Cats\". Please give your opening thoughts."));
    }

    [Test]
    public async Task OwnTurnsAreAssistant_OthersAreUserTaggedWithTheirName()
    {
        var (svc, http, _) = Wire();
        var history = new List<SharedTurn>
        {
            Turn("openai", "ChatGPT", "first"),
            Turn("claude", "Claude", "second"),
            Turn("openai", "ChatGPT", "third"),
        };
        var sent = await Send(s => s.CallProvider("claude", "persona", null, "t", history), svc, http);

        Assert.That(sent.Messages, Is.EqualTo(new[]
        {
            ("user", "[ChatGPT]: first"),
            ("assistant", "second"),
            ("user", "[ChatGPT]: third"),
        }));
    }

    [Test]
    public async Task SpeakerId_WinsOverProviderId_ForSelfRecognition()
    {
        var (svc, http, _) = Wire();
        var history = new List<SharedTurn>
        {
            Turn("p-1", "Ann", "mine"),
            Turn("claude", "Claude", "the provider id, but not the speaker"),
        };
        var sent = await Send(s => s.CallProvider("claude", "persona", null, "t", history, speakerId: "p-1"), svc, http);

        Assert.That(sent.Messages[0], Is.EqualTo(("assistant", "mine")));
        Assert.That(sent.Messages[1], Is.EqualTo(("user", "[Claude]: the provider id, but not the speaker")));
    }

    [Test]
    public async Task ClaudeFallback_StillRecognisesTheOriginalParticipant()
    {
        var (svc, http, _) = Wire(s => s.ClaudeFallbackMode = true);
        var history = new List<SharedTurn> { Turn("p-9", "Gus", "what I said"), Turn("p-2", "Zed", "what Zed said") };
        var sent = await Send(s => s.CallProvider("openai", "persona", null, "t", history, speakerId: "p-9"), svc, http);

        Assert.That(sent.Messages[0], Is.EqualTo(("assistant", "what I said")));
        Assert.That(sent.Messages[1], Is.EqualTo(("user", "[Zed]: what Zed said")));
        Assert.That(sent.System, Does.Contain("roleplaying as ChatGPT (OpenAI)"), "it went out through Claude's fallback wrapper");
    }

    [Test]
    public async Task WithoutSpeakerId_ProviderIdIsTheSpeaker()
    {
        var (svc, http, _) = Wire();
        var history = new List<SharedTurn> { Turn("claude", "Claude", "mine"), Turn("openai", "ChatGPT", "theirs") };
        var sent = await Send(s => s.CallProvider("claude", "persona", null, "t", history), svc, http);

        Assert.That(sent.Messages[0].Role, Is.EqualTo("assistant"));
        Assert.That(sent.Messages[1].Role, Is.EqualTo("user"));
    }

    [Test]
    public async Task TrailingOwnTurn_AppendsPleaseContinue()
    {
        var (svc, http, _) = Wire();
        var history = new List<SharedTurn> { Turn("openai", "ChatGPT", "hi"), Turn("claude", "Claude", "hello") };
        var sent = await Send(s => s.CallProvider("claude", "persona", null, "t", history), svc, http);

        Assert.That(sent.Messages.Last(), Is.EqualTo(("user", "Please continue the discussion.")));
        Assert.That(sent.Messages, Has.Count.EqualTo(3));
    }

    [Test]
    public async Task TrailingOtherTurn_AddsNoContinueNudge()
    {
        var (svc, http, _) = Wire();
        var history = new List<SharedTurn> { Turn("claude", "Claude", "hello"), Turn("openai", "ChatGPT", "hi") };
        var sent = await Send(s => s.CallProvider("claude", "persona", null, "t", history), svc, http);

        Assert.That(sent.Messages, Has.Count.EqualTo(2));
        Assert.That(sent.Messages.Select(m => m.Text), Has.None.EqualTo("Please continue the discussion."));
    }

    [TestCase("")]
    [TestCase("   ")]
    public async Task BlankPersona_UsesTheDefaultRoundtableFraming(string persona)
    {
        var (svc, http, _) = Wire();
        var sent = await Send(s => s.CallProvider("claude", persona, null, "Cats", new List<SharedTurn>()), svc, http);

        Assert.That(sent.System, Does.StartWith(DefaultFraming));
    }

    [Test]
    public async Task Persona_ReplacesTheDefaultFraming()
    {
        var (svc, http, _) = Wire();
        var sent = await Send(s => s.CallProvider("claude", "You are a pirate.", null, "Cats", new List<SharedTurn>()), svc, http);

        Assert.That(sent.System, Does.StartWith("You are a pirate."));
        Assert.That(sent.System, Does.Not.Contain(DefaultFraming));
    }

    [Test]
    public async Task Topic_IsEmbeddedInTheSystemPrompt()
    {
        var (svc, http, _) = Wire();
        var sent = await Send(s => s.CallProvider("claude", "persona", null, "Is water wet?", new List<SharedTurn>()), svc, http);

        Assert.That(sent.System, Does.Contain("Topic: \"Is water wet?\""));
    }

    [TestCase(0)]
    [TestCase(1)]
    [TestCase(2)]
    public async Task ContextLimitBelowTwo_ClampsToTwo(int configured)
    {
        var (svc, http, events) = Wire(s => s.GlobalMaxContextTurns = configured);
        var history = Enumerable.Range(0, 5).Select(i => Turn("openai", "ChatGPT", $"turn {i}")).ToList();
        var sent = await Send(s => s.CallProvider("claude", "persona", null, "t", history), svc, http);

        Assert.That(sent.Messages.Select(m => m.Text), Is.EqualTo(new[] { "[ChatGPT]: turn 3", "[ChatGPT]: turn 4" }));
        Assert.That(events, Has.Some.EqualTo("context truncated: 5 turns → 2"));
    }

    [Test]
    public async Task HistoryOverTheLimit_EmitsContextTruncatedAndKeepsTheLastTurns()
    {
        var (svc, http, events) = Wire(s => s.GlobalMaxContextTurns = 3);
        var history = Enumerable.Range(0, 6).Select(i => Turn("openai", "ChatGPT", $"turn {i}")).ToList();
        var sent = await Send(s => s.CallProvider("claude", "persona", null, "t", history), svc, http);

        Assert.That(events, Has.Some.EqualTo("context truncated: 6 turns → 3"));
        Assert.That(sent.Messages.Select(m => m.Text), Is.EqualTo(new[] { "[ChatGPT]: turn 3", "[ChatGPT]: turn 4", "[ChatGPT]: turn 5" }));
    }

    [Test]
    public async Task HistoryWithinTheLimit_EmitsNoTruncationEvent()
    {
        var (svc, http, events) = Wire(s => s.GlobalMaxContextTurns = 3);
        var history = Enumerable.Range(0, 3).Select(i => Turn("openai", "ChatGPT", $"turn {i}")).ToList();
        await Send(s => s.CallProvider("claude", "persona", null, "t", history), svc, http);

        Assert.That(events, Has.None.Contains("context truncated"));
    }

    [TestCase("concise")]
    [TestCase("balanced")]
    [TestCase("detailed")]
    public async Task ResponseLength_AppendsThePresetInstruction(string preset)
    {
        var (svc, http, _) = Wire();
        var sent = await Send(s => s.CallProvider("claude", "persona", null, "t", new List<SharedTurn>(), responseLength: preset), svc, http);

        Assert.That(sent.System, Does.EndWith(ResponseLengthPreset.InstructionFor(preset)));
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("  ")]
    public async Task NullOrBlankResponseLength_LeavesThePromptUnchanged(string? responseLength)
    {
        var (svc, http, _) = Wire();
        var sent = await Send(s => s.CallProvider("claude", "persona", null, "Cats", new List<SharedTurn>(), responseLength: responseLength), svc, http);

        Assert.That(sent.System, Is.EqualTo("persona\n\nTopic: \"Cats\""));
    }
}
