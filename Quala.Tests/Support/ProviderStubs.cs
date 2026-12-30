// SPDX-License-Identifier: GPL-3.0-or-later
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Quala.Tests;

sealed class ProviderStub(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
{
    public int Calls { get; private set; }
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        Calls++;
        return Task.FromResult(respond(request));
    }

    public static HttpResponseMessage Translation(string text) => new(HttpStatusCode.OK) {
        Content = JsonContent.Create(new { responseStatus = 200, quotaFinished = false, responseData = new { translatedText = text } })
    };
}

sealed class SimulatedGoogle : HttpMessageHandler
{
    public readonly List<string[]> Calls = [];
    public int RejectCall;
    public bool Timeout;

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
    {
        using var json = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(token));
        var phrases = json.RootElement.GetProperty("q").EnumerateArray().Select(x => x.GetString()!).ToArray();
        Calls.Add(phrases);
        if (Timeout) throw new TaskCanceledException("Timeout");
        if (Calls.Count == RejectCall) return new(HttpStatusCode.ServiceUnavailable);
        return new(HttpStatusCode.OK) {
            Content = JsonContent.Create(new { data = new { translations = phrases.Select(p =>
                new { translatedText = p switch { "NEW GAME" => "Nueva partida", "Continue" => "Continuar", _ => "ES " + p } }) } })
        };
    }
}
