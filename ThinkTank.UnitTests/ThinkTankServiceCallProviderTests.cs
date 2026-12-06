using System.Net;
using System.Text.Json;
using MindAttic.Legion;
using NUnit.Framework;
using ThinkTank.Core.Models;
using ThinkTank.Core.Services;

namespace ThinkTank.UnitTests;

/// <summary>
/// TT-T3: ThinkTankService.CallProvider's dispatch and auth resolution, driven through a real LegionClient over a
/// stubbed HttpMessageHandler (no network, no LLM API): Claude fallback rerouting, the "no key" refusal, the
/// apiKey / model / maxTokens precedence, malformed override JSON, and a provider failure.
/// </summary>
[TestFixture, NonParallelizable]
public class ThinkTankServiceCallProviderTests
{
    private sealed record Captured(Uri Url, string? ApiKeyHeader, string? BearerToken, JsonElement Body);

    /// <summary>Answers every request with a canned reply for the provider it was sent to, and records it.</summary>
    private sealed class StubHandler : HttpMessageHandler
    {
        public List<Captured> Requests { get; } = [];
        public HttpStatusCode Status { get; set; } = HttpStatusCode.OK;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var body = request.Content is null ? "{}" : await request.Content.ReadAsStringAsync(ct);
            var apiKey = request.Headers.TryGetValues("x-api-key", out var k) ? k.FirstOrDefault() : null;
            Requests.Add(new Captured(request.RequestUri!, apiKey, request.Headers.Authorization?.Parameter, JsonDocument.Parse(body).RootElement.Clone()));

            if (Status != HttpStatusCode.OK)
                return new HttpResponseMessage(Status) { Content = new StringContent("{\"error\":\"nope\"}") };

            var json = request.RequestUri!.Host.Contains("anthropic")
                ? "{\"content\":[{\"type\":\"text\",\"text\":\"claude says hi\"}]}"
                : "{\"choices\":[{\"message\":{\"content\":\"openai says hi\"}}]}";
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json) };
        }
    }

    private static (ThinkTankService Service, StubHandler Http, List<(string Provider, string Payload, bool IsError)> Events) Wire(
        Action<ThinkTankSettings>? change = null, params (string Provider, string Value)[] keys)
    {
        var http = new StubHandler();
        var settings = TestLamp.Service(change, TestLamp.KeysWith(keys));
        var psychometrics = new PsychometricProfileService(Path.Combine(TestAssemblySetup.VaultRoot, "psy-" + Guid.NewGuid().ToString("N")));
        var service = new ThinkTankService(new LegionClient(new HttpClient(http)), settings, psychometrics);
        var events = new List<(string Provider, string Payload, bool IsError)>();
        service.Diagnostics += (p, payload, err) => events.Add((p, payload, err));
        return (service, http, events);
    }

    private static Task<string> Call(ThinkTankService s, string provider = "openai", string persona = "PERSONA-MARKER",
        string? authOverride = null, int? maxTokens = null)
        => s.CallProvider(provider, persona, authOverride, "a topic", new List<SharedTurn>(), maxTokensOverride: maxTokens);

    private static string SystemText(Captured c)
    {
        if (c.Body.TryGetProperty("system", out var s) && s.ValueKind == JsonValueKind.String) return s.GetString()!;
        return c.Body.GetProperty("messages")[0].GetProperty("content").GetString()!;   // OpenAI-style: system message first
    }

    private static int Tokens(Captured c) =>
        c.Body.TryGetProperty("max_tokens", out var m) ? m.GetInt32() : c.Body.GetProperty("max_completion_tokens").GetInt32();

    // ---- dispatch ---------------------------------------------------------------------------------

    [Test]
    public async Task WithoutFallback_ANonClaudeProviderIsCalledAsItself()
    {
        var (service, http, _) = Wire(null, ("openai", "sk-openai"), ("claude", "sk-ant"));

        var reply = await Call(service);

        Assert.That(reply, Is.EqualTo("openai says hi"));
        Assert.That(http.Requests, Has.Count.EqualTo(1));
        Assert.That(http.Requests[0].Url.Host, Does.Contain("openai"));
        Assert.That(http.Requests[0].BearerToken, Is.EqualTo("sk-openai"));
        Assert.That(SystemText(http.Requests[0]), Does.Contain("PERSONA-MARKER").And.Not.Contain("roleplaying as"));
    }

    [Test]
    public async Task ClaudeFallback_ReroutesANonClaudeProviderToClaudeWithTheWrappedPersona()
    {
        var (service, http, _) = Wire(s => s.ClaudeFallbackMode = true, ("openai", "sk-openai"), ("claude", "sk-ant-vault"));

        var reply = await Call(service, "openai");

        Assert.That(reply, Is.EqualTo("claude says hi"));
        Assert.That(http.Requests, Has.Count.EqualTo(1));
        var req = http.Requests[0];
        Assert.That(req.Url.Host, Does.Contain("anthropic"));
        Assert.That(req.ApiKeyHeader, Is.EqualTo("sk-ant-vault"));
        Assert.That(SystemText(req), Does.Contain(ThinkTankService.WrapPersonaForClaudeFallback("openai", "PERSONA-MARKER")));
        Assert.That(SystemText(req), Does.Contain("roleplaying as ChatGPT (OpenAI)"));
    }

    [Test]
    public async Task ClaudeFallback_DropsThePerTemplateAuthOverride()
    {
        var (service, http, _) = Wire(s => s.ClaudeFallbackMode = true, ("claude", "sk-ant-vault"));
        const string over = "{\"apiKey\":\"sk-openai-override\",\"model\":\"gpt-override\",\"maxTokens\":77}";

        await Call(service, "openai", authOverride: over);

        var req = http.Requests.Single();
        Assert.That(req.ApiKeyHeader, Is.EqualTo("sk-ant-vault"), "the override key points at a non-Claude provider");
        Assert.That(req.Body.GetProperty("model").GetString(), Is.Not.EqualTo("gpt-override"));
        Assert.That(Tokens(req), Is.Not.EqualTo(77));
    }

    [Test]
    public async Task ClaudeFallback_DoesNotRerouteClaudeItselfAndKeepsItsOverride()
    {
        var (service, http, _) = Wire(s => s.ClaudeFallbackMode = true, ("claude", "sk-ant-vault"));
        const string over = "{\"apiKey\":\"sk-ant-override\",\"model\":\"claude-override\"}";

        await Call(service, "claude", authOverride: over);

        var req = http.Requests.Single();
        Assert.That(req.Url.Host, Does.Contain("anthropic"));
        Assert.That(req.ApiKeyHeader, Is.EqualTo("sk-ant-override"));
        Assert.That(req.Body.GetProperty("model").GetString(), Is.EqualTo("claude-override"));
        Assert.That(SystemText(req), Does.Contain("PERSONA-MARKER").And.Not.Contain("roleplaying as"));
    }

    [Test]
    public void UnknownProvider_ThrowsArgumentException()
    {
        var (service, http, _) = Wire(null, ("openai", "sk-openai"));

        Assert.ThrowsAsync<ArgumentException>(() => Call(service, "no-such-provider"));
        Assert.That(http.Requests, Is.Empty);
    }

    // ---- API key ----------------------------------------------------------------------------------

    [Test]
    public void NoKeyAnywhere_ThrowsInvalidOperationExceptionAndSendsNothing()
    {
        var (service, http, _) = Wire(null, ("claude", "sk-ant"));   // no openai key

        var ex = Assert.ThrowsAsync<InvalidOperationException>(() => Call(service, "openai"));

        Assert.That(ex!.Message, Does.Contain("openai"));
        Assert.That(http.Requests, Is.Empty);
    }

    [Test]
    public void ClaudeFallback_WithNoClaudeKey_ThrowsEvenWhenTheOriginalProviderHasOne()
    {
        var (service, http, _) = Wire(s => s.ClaudeFallbackMode = true, ("openai", "sk-openai"));

        var ex = Assert.ThrowsAsync<InvalidOperationException>(() => Call(service, "openai", authOverride: "{\"apiKey\":\"sk-openai-override\"}"));

        Assert.That(ex!.Message, Does.Contain("claude"));
        Assert.That(http.Requests, Is.Empty);
    }

    [Test]
    public async Task OverrideApiKey_WinsOverTheVaultKey()
    {
        var (service, http, _) = Wire(null, ("openai", "sk-vault"));

        await Call(service, authOverride: "{\"apiKey\":\"sk-override\"}");

        Assert.That(http.Requests.Single().BearerToken, Is.EqualTo("sk-override"));
    }

    [Test]
    public async Task BlankOverrideApiKey_FallsBackToTheVaultKey()
    {
        var (service, http, _) = Wire(null, ("openai", "sk-vault"));

        await Call(service, authOverride: "{\"apiKey\":\"   \"}");

        Assert.That(http.Requests.Single().BearerToken, Is.EqualTo("sk-vault"));
    }

    // ---- model ------------------------------------------------------------------------------------

    [Test]
    public async Task Model_OverrideBeatsDiskSetting()
    {
        var (service, http, _) = Wire(s => s.Providers.OpenAI.Model = "disk-model", ("openai", "sk-vault"));

        await Call(service, authOverride: "{\"model\":\"override-model\"}");

        Assert.That(http.Requests.Single().Body.GetProperty("model").GetString(), Is.EqualTo("override-model"));
    }

    [Test]
    public async Task Model_BlankOverrideFallsThroughToTheDiskSetting()
    {
        var (service, http, _) = Wire(s => s.Providers.OpenAI.Model = "disk-model", ("openai", "sk-vault"));

        await Call(service, authOverride: "{\"model\":\"  \"}");

        Assert.That(http.Requests.Single().Body.GetProperty("model").GetString(), Is.EqualTo("disk-model"));
    }

    [Test]
    public async Task Model_BlankDiskSettingFallsThroughToTheCatalogDefault()
    {
        var (service, http, _) = Wire(s => s.Providers.OpenAI.Model = "", ("openai", "sk-vault"));

        await Call(service);

        Assert.That(http.Requests.Single().Body.GetProperty("model").GetString(),
            Is.EqualTo(LlmProviderCatalog.Get("openai")!.DefaultModel));
    }

    // ---- max tokens -------------------------------------------------------------------------------

    [Test]
    public async Task MaxTokens_ParameterBeatsOverrideJsonBeatsDiskBeatsDefault()
    {
        var (service, http, _) = Wire(s => s.Providers.OpenAI.MaxTokens = 700, ("openai", "sk-vault"));

        await Call(service, authOverride: "{\"maxTokens\":600}", maxTokens: 500);
        await Call(service, authOverride: "{\"maxTokens\":600}");
        await Call(service);

        Assert.That(http.Requests.Select(Tokens), Is.EqualTo(new[] { 500, 600, 700 }));
    }

    [Test]
    public async Task MaxTokens_WithNothingSetIs2048()
    {
        var (service, http, _) = Wire(null, ("claude", "sk-ant"));   // the disk setting's own default is 2048

        await Call(service, "claude");

        Assert.That(Tokens(http.Requests.Single()), Is.EqualTo(2048));
    }

    [Test]
    public async Task MaxTokens_IsClampedToTheSpendCap()
    {
        var (service, http, _) = Wire(s => s.MaxTokensPerReply = 1000, ("openai", "sk-vault"));

        await Call(service, maxTokens: 5000);

        Assert.That(Tokens(http.Requests.Single()), Is.EqualTo(1000));
    }

    // ---- malformed override + failure -------------------------------------------------------------

    [Test]
    public async Task MalformedAuthOverride_EmitsAnErrorDiagnosticYetStillFallsBack()
    {
        var (service, http, events) = Wire(s => s.Providers.OpenAI.Model = "disk-model", ("openai", "sk-vault"));

        var reply = await Call(service, authOverride: "{ not json");

        Assert.That(reply, Is.EqualTo("openai says hi"));
        var req = http.Requests.Single();
        Assert.That(req.BearerToken, Is.EqualTo("sk-vault"));
        Assert.That(req.Body.GetProperty("model").GetString(), Is.EqualTo("disk-model"));

        var errors = events.Where(e => e.IsError).ToList();
        Assert.That(errors, Is.Not.Empty);
        Assert.That(errors.Select(e => e.Payload), Has.Some.Contains("malformed auth override"));
        Assert.That(errors.All(e => e.Provider == "openai"));
        Assert.That(events.Last().IsError, Is.False, "the call itself still succeeded");
    }

    [Test]
    public void ProviderFailure_EmitsAnErrorDiagnosticThenRethrows()
    {
        var (service, http, events) = Wire(null, ("openai", "sk-vault"));
        http.Status = HttpStatusCode.BadRequest;

        // An override key skips key failover, so the provider's own exception surfaces.
        var ex = Assert.ThrowsAsync<HttpRequestException>(() => Call(service, authOverride: "{\"apiKey\":\"sk-override\"}"));

        Assert.That(ex, Is.Not.Null);
        var last = events.Last();
        Assert.That(last.IsError, Is.True);
        Assert.That(last.Provider, Is.EqualTo("openai"));
        using var doc = JsonDocument.Parse(last.Payload);
        Assert.That(doc.RootElement.GetProperty("isError").GetBoolean(), Is.True);
        Assert.That(doc.RootElement.GetProperty("error").GetString(), Is.Not.Empty);
    }

    [Test]
    public async Task Success_EmitsANonErrorDiagnosticWithTheReplyText()
    {
        var (service, _, events) = Wire(null, ("openai", "sk-vault"));

        await Call(service);

        Assert.That(events.Last().IsError, Is.False);
        Assert.That(events.Last().Payload, Does.Contain("openai says hi"));
    }
}
