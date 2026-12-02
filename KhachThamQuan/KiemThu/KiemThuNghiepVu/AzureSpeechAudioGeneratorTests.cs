using System.Net;
using Microsoft.Extensions.Configuration;
using VisitorGuide.Api.Services;

namespace VisitorGuide.Application.Tests;

public sealed class AzureSpeechAudioGeneratorTests
{
    [Fact]
    public async Task GenerateMp3SendsEscapedSsmlAndReturnsAudio()
    {
        var audioBytes = new byte[] { 0x49, 0x44, 0x33, 1, 2, 3 };
        var handler = new StubHttpMessageHandler((request, body) =>
        {
            Assert.Equal(
                "westus.tts.speech.microsoft.com",
                request.RequestUri!.Host);
            Assert.Equal(
                "test-key",
                request.Headers.GetValues("Ocp-Apim-Subscription-Key").Single());
            Assert.Equal(
                "audio-24khz-48kbitrate-mono-mp3",
                request.Headers.GetValues("X-Microsoft-OutputFormat").Single());
            Assert.Contains("vi-VN-HoaiMyNeural", body);
            Assert.Contains("A &amp; B", body);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new ByteArrayContent(audioBytes)
            };
        });
        var generator = CreateGenerator(handler);

        var result = await generator.GenerateMp3Async(
            "A & B",
            "vi",
            "vi-VN",
            1.2,
            1.0);

        Assert.Equal(audioBytes, result);
    }

    [Fact]
    public async Task GenerateMp3RequiresAzureCredentials()
    {
        var generator = new AzureSpeechAudioGenerator(
            new HttpClient(new StubHttpMessageHandler((_, _) =>
                throw new InvalidOperationException("The Azure endpoint should not be called."))),
            new ConfigurationBuilder().Build());

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            generator.GenerateMp3Async("Xin chào", "vi", "vi-VN", 1.0, 1.0));

        Assert.Contains("Speech__Azure__Key", exception.Message);
        Assert.Contains("Speech__Azure__Region", exception.Message);
    }

    private static AzureSpeechAudioGenerator CreateGenerator(HttpMessageHandler handler)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Speech:Azure:Key"] = "test-key",
                ["Speech:Azure:Region"] = "westus"
            })
            .Build();
        return new AzureSpeechAudioGenerator(new HttpClient(handler), configuration);
    }

    private sealed class StubHttpMessageHandler(
        Func<HttpRequestMessage, string, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            var body = request.Content is null
                ? ""
                : await request.Content.ReadAsStringAsync(cancellationToken);
            return respond(request, body);
        }
    }
}
