using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using VisitorGuide.Api.Controllers;
using VisitorGuide.Api.Services;

namespace VisitorGuide.Application.Tests;

public sealed class QrTargetsTests
{
    [Fact]
    public void GetQrTargetsUsesConfiguredPublicBaseUrl()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["PublicBaseUrl"] = "https://example.test/visitor?old=query#fragment"
            })
            .Build();
        var controller = new AdminDiaDiemController(
            null!,
            null!,
            new TestWebHostEnvironment(),
            null!);

        var result = Assert.IsType<OkObjectResult>(controller.GetQrTargets(null!, configuration));
        using var payload = JsonDocument.Parse(JsonSerializer.Serialize(result.Value));

        Assert.Equal(
            "https://example.test/visitor/",
            payload.RootElement.GetProperty("targets")[0].GetProperty("url").GetString());
    }

    [Fact]
    public async Task UploadedVoiceAudioIsStoredInUploadsFolderAndCanBeDeleted()
    {
        var webRoot = Path.Combine(Path.GetTempPath(), $"visitor-guide-audio-{Guid.NewGuid():N}");
        Directory.CreateDirectory(webRoot);
        try
        {
            var environment = new TestWebHostEnvironment { WebRootPath = webRoot };
            var controller = new AdminDiaDiemController(null!, null!, environment, null!);
            var audioBytes = new byte[] { 1, 2, 3, 4 };
            using var stream = new MemoryStream(audioBytes);
            var file = new FormFile(stream, 0, audioBytes.Length, "file", "narration.mp3");

            var result = Assert.IsType<OkObjectResult>(
                await controller.UploadVoiceAudio(file, CancellationToken.None));
            using var payload = JsonDocument.Parse(JsonSerializer.Serialize(result.Value));
            var audioUrl = payload.RootElement.GetProperty("audioUrl").GetString()!;
            var storedPath = Path.Combine(webRoot, "audio", "uploads", Path.GetFileName(audioUrl));

            Assert.StartsWith("/audio/uploads/", audioUrl, StringComparison.Ordinal);
            Assert.Equal(audioBytes, await File.ReadAllBytesAsync(storedPath));
            Assert.IsType<NoContentResult>(controller.DeleteVoiceAudio(audioUrl));
            Assert.False(File.Exists(storedPath));
        }
        finally
        {
            Directory.Delete(webRoot, recursive: true);
        }
    }

    private sealed class TestWebHostEnvironment : IWebHostEnvironment
    {
        public string ApplicationName { get; set; } = "Tests";
        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
        public string WebRootPath { get; set; } = Path.GetTempPath();
        public string EnvironmentName { get; set; } = "Development";
        public string ContentRootPath { get; set; } = Path.GetTempPath();
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
